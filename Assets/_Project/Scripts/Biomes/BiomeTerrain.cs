using System.Collections;
using System.Threading.Tasks;
using UnityEngine;
using ProceduralLab.Noise;
using ProceduralLab.Terrain;

namespace ProceduralLab.Biomes
{
    public enum DebugView { Biome, Height, Temperature, Humidity, Slope }

    // Generates a terrain mesh colored by biome rules.
    // Uses three independent noise maps: height, temperature, and humidity.
    // Temperature is also reduced at high altitude to simulate real-world lapse rate.
    [RequireComponent(typeof(MeshFilter))]
    [RequireComponent(typeof(MeshRenderer))]
    [RequireComponent(typeof(MeshCollider))]
    public class BiomeTerrain : MonoBehaviour
    {
        [Header("Terrain")]
        [SerializeField] private TerrainSettings terrainSettings = new TerrainSettings();

        [Header("Temperature Noise")]
        [SerializeField] private NoiseSettings temperatureNoise = new NoiseSettings { seed = 1000, scale = 120f, octaves = 3 };

        [Header("Humidity Noise")]
        [SerializeField] private NoiseSettings humidityNoise = new NoiseSettings { seed = 2000, scale = 100f, octaves = 3 };

        [Header("Altitude Cooling")]
        [Tooltip("How much altitude reduces temperature. 1 = peaks are always cold.")]
        [Range(0f, 1f)]
        [SerializeField] private float altitudeCooling = 0.6f;

        [Header("Biomes")]
        [SerializeField] private BiomeDefinition[] biomes;

        [Tooltip("Width of the transition band between biomes (0 = hard edges).")]
        [Range(0f, 0.15f)]
        [SerializeField] private float biomeBlendZone = 0.04f;

        [Header("Debug")]
        [SerializeField] private DebugView debugView = DebugView.Biome;

        [Header("Erosion")]
        [SerializeField] private bool enableErosion = false;
        [SerializeField] private HydraulicErosionSettings erosionSettings = new HydraulicErosionSettings();

        [Header("Object Scatter")]
        [SerializeField] private ScatterLayer[] scatterLayers;

        [Header("Options")]
        [SerializeField] private bool autoRegenerate = false;

        private MeshFilter   _meshFilter;
        private MeshRenderer _meshRenderer;
        private MeshCollider _terrainCollider;
        private GameObject   _waterPlane;
        private Material     _waterMaterial;
        private Texture2D    _heightMapTex;
        private Transform    _scatterRoot;
        private bool         _generating;
        private bool         _brushLock;  // true while brush has unsaved edits — suppresses autoRegenerate
        private float[,]     _heightMap;  // last generated height data — mutated by brush
        private Color[,]     _colorMap;   // last generated color data — reused on brush rebuild

        private void Awake()
        {
            _meshFilter       = GetComponent<MeshFilter>();
            _meshRenderer     = GetComponent<MeshRenderer>();
            _terrainCollider  = GetComponent<MeshCollider>();
        }

        private void Start()
        {
            if (biomes == null || biomes.Length == 0)
                biomes = BiomeMapGenerator.CreateDefaultBiomes();

            Generate();
        }

        private void Update()
        {
            if (autoRegenerate && !_generating && !_brushLock)
                Generate();
        }

        [ContextMenu("Generate")]
        public void Generate()
        {
            if (_generating) return;
            _brushLock = false; // manual regenerate discards brush edits

            // In play mode with erosion: run the heavy part on a background thread
            // so Unity stays responsive. Edit mode runs synchronously.
            if (Application.isPlaying && enableErosion)
                StartCoroutine(GenerateAsync());
            else
                GenerateSync();
        }

        [ContextMenu("Random Seed")]
        public void RandomSeed()
        {
            terrainSettings.noiseSettings.seed = Random.Range(0, 100000);
            temperatureNoise.seed              = Random.Range(0, 100000);
            humidityNoise.seed                 = Random.Range(0, 100000);
            Generate();
        }

        // ── Sync path (edit mode, or play mode without erosion) ──────────────────

        private void GenerateSync()
        {
            _generating = true;
            var maps = BuildMaps();
            if (enableErosion)
                HydraulicErosion.Erode(maps.height, erosionSettings,
                    terrainSettings.noiseSettings.seed);
            ApplyToScene(maps);
            _generating = false;
        }

        // ── Async path (play mode + erosion) ─────────────────────────────────────

        private IEnumerator GenerateAsync()
        {
            _generating = true;

            Maps maps = BuildMaps();

            // Clone heightMap so the background thread owns its own copy while the
            // main thread is free to do other work.
            var task = Task.Run(() =>
                HydraulicErosion.Erode(maps.height, erosionSettings,
                    terrainSettings.noiseSettings.seed));

            // Yield every frame until erosion finishes — Unity keeps running normally.
            yield return new WaitUntil(() => task.IsCompleted);

            if (task.IsFaulted)
            {
                Debug.LogError("[BiomeTerrain] Erosion failed: " + task.Exception);
                _generating = false;
                yield break;
            }

            ApplyToScene(maps);
            _generating = false;
        }

        // ── Shared pipeline ───────────────────────────────────────────────────────

        // Builds all float maps. Thread-safe — no Unity API calls.
        private Maps BuildMaps()
        {
            int w = terrainSettings.width  + 1;
            int d = terrainSettings.depth  + 1;

            float[,] heightMap      = NoiseGenerator.GenerateNoiseMap(w, d, terrainSettings.noiseSettings);
            float[,] temperatureMap = NoiseGenerator.GenerateNoiseMap(w, d, temperatureNoise);
            float[,] humidityMap    = NoiseGenerator.GenerateNoiseMap(w, d, humidityNoise);

            if (terrainSettings.enableFalloff)
                FalloffGenerator.Apply(heightMap,
                    terrainSettings.falloffStart, terrainSettings.falloffEnd,
                    terrainSettings.squareFalloff);

            return new Maps(heightMap, temperatureMap, humidityMap);
        }

        // Builds the mesh and updates scene objects. Must run on the main thread.
        private void ApplyToScene(Maps maps)
        {
            float[,] heightMap      = maps.height;
            float[,] temperatureMap = maps.temperature;
            float[,] humidityMap    = maps.humidity;
            _heightMap = heightMap; // persist for brush editing
            int w = heightMap.GetLength(0);
            int d = heightMap.GetLength(1);

            for (int z = 0; z < d; z++)
                for (int x = 0; x < w; x++)
                    temperatureMap[x, z] = Mathf.Clamp01(
                        temperatureMap[x, z] - heightMap[x, z] * altitudeCooling);

            float[,] slopeMap = SlopeUtility.CalculateSlopeMap(
                heightMap, terrainSettings.heightMultiplier, terrainSettings.meshScale);

            Color[,] colorMap = debugView switch
            {
                DebugView.Height      => BiomeMapGenerator.MapToGrayscale(heightMap),
                DebugView.Temperature => BiomeMapGenerator.MapToTemperatureColors(temperatureMap),
                DebugView.Humidity    => BiomeMapGenerator.MapToHumidityColors(humidityMap),
                DebugView.Slope       => BiomeMapGenerator.MapToGrayscale(slopeMap),
                _                     => BiomeMapGenerator.GenerateBiomeColors(
                                             heightMap, temperatureMap, humidityMap, slopeMap,
                                             biomes, Color.magenta, biomeBlendZone)
            };

            _colorMap = colorMap; // persist for brush rebuild

            Mesh mesh = TerrainMeshGenerator.GenerateMeshWithColors(heightMap, terrainSettings, colorMap);
            _meshFilter.sharedMesh = mesh;
            RefreshCollider(mesh);

            EnsureMaterial();
            UpdateWaterPlane(heightMap);
            UpdateScatter(heightMap);
        }

        // ── Brush API ─────────────────────────────────────────────────────────────

        // Raises or lowers the heightmap in a smooth circular region.
        // worldPos  — world-space hit point on the terrain surface
        // radius    — brush radius in world units
        // strength  — height change per call (positive = raise, negative = lower)
        public void BrushAt(Vector3 worldPos, float radius, float strength)
        {
            if (_heightMap == null || _colorMap == null) return;

            int   w        = _heightMap.GetLength(0);
            int   d        = _heightMap.GetLength(1);
            float terrainW = terrainSettings.width * terrainSettings.meshScale;
            float terrainD = terrainSettings.depth * terrainSettings.meshScale;

            Vector3 local = worldPos - transform.position;
            float nx = local.x / terrainW;
            float nz = local.z / terrainD;

            int cx = Mathf.RoundToInt(nx * (w - 1));
            int cz = Mathf.RoundToInt(nz * (d - 1));

            float cellRadius = radius * (w - 1) / terrainW;
            int   ri         = Mathf.CeilToInt(cellRadius);

            for (int dz = -ri; dz <= ri; dz++)
            for (int dx = -ri; dx <= ri; dx++)
            {
                int ix = cx + dx, iz = cz + dz;
                if (ix < 0 || ix >= w || iz < 0 || iz >= d) continue;

                float dist = Mathf.Sqrt(dx * dx + dz * dz);
                if (dist > cellRadius) continue;

                float falloff = 1f - dist / cellRadius;
                falloff *= falloff;
                _heightMap[ix, iz] = Mathf.Clamp01(_heightMap[ix, iz] + strength * falloff);
            }

            _brushLock = true;

            // Rebuild mesh only — skip full biome/water/scatter pipeline.
            Mesh mesh = TerrainMeshGenerator.GenerateMeshWithColors(_heightMap, terrainSettings, _colorMap);
            _meshFilter.sharedMesh = mesh;

            if (_waterMaterial != null)
            {
                float tw = terrainSettings.width  * terrainSettings.meshScale;
                float td = terrainSettings.depth  * terrainSettings.meshScale;
                UploadHeightMap(_heightMap, tw, td);
            }
        }

        private void RefreshCollider(Mesh mesh)
        {
            if (_terrainCollider == null) return;
            _terrainCollider.sharedMesh = null;
            _terrainCollider.sharedMesh = mesh;
        }

        // ── Unity scene helpers ───────────────────────────────────────────────────

        private void OnDestroy()
        {
            if (_waterMaterial != null) Destroy(_waterMaterial);
            if (_heightMapTex  != null) Destroy(_heightMapTex);
        }

        private void EnsureMaterial()
        {
            if (_meshRenderer.sharedMaterial != null &&
                _meshRenderer.sharedMaterial.name != "Default-Material")
                return;

            Shader shader = Shader.Find("ProceduralLab/TerrainVertexColor")
                         ?? Shader.Find("Universal Render Pipeline/Lit");
            _meshRenderer.sharedMaterial = new Material(shader) { name = "BiomeTerrain_Runtime" };
        }

        private void UpdateWaterPlane(float[,] heightMap)
        {
            if (_waterPlane == null)
            {
                _waterPlane = GameObject.CreatePrimitive(PrimitiveType.Plane);
                _waterPlane.name = "WaterPlane";
                _waterPlane.transform.SetParent(transform);
                Destroy(_waterPlane.GetComponent<Collider>());
                var waterShader = Shader.Find("ProceduralLab/ProceduralWater")
                               ?? Shader.Find("Universal Render Pipeline/Lit");
                _waterMaterial = new Material(waterShader) { name = "Water_Runtime" };
                _waterPlane.GetComponent<MeshRenderer>().sharedMaterial = _waterMaterial;
            }

            float terrainW = terrainSettings.width  * terrainSettings.meshScale;
            float terrainD = terrainSettings.depth  * terrainSettings.meshScale;
            _waterPlane.transform.localScale    = new Vector3(terrainW / 10f, 1f, terrainD / 10f);
            float waterY = terrainSettings.waterLevel * terrainSettings.heightMultiplier;
            _waterPlane.transform.localPosition = new Vector3(terrainW * 0.5f, waterY, terrainD * 0.5f);

            UploadHeightMap(heightMap, terrainW, terrainD);
        }

        private void UpdateScatter(float[,] heightMap)
        {
            if (_scatterRoot == null)
            {
                var go = new GameObject("_Scatter");
                go.transform.SetParent(transform);
                go.transform.localPosition = Vector3.zero;
                _scatterRoot = go.transform;
            }
            TerrainScatter.Scatter(heightMap, terrainSettings, scatterLayers,
                                   _scatterRoot, terrainSettings.noiseSettings.seed);
        }

        private void UploadHeightMap(float[,] heightMap, float terrainW, float terrainD)
        {
            int w = heightMap.GetLength(0);
            int d = heightMap.GetLength(1);

            if (_heightMapTex == null || _heightMapTex.width != w || _heightMapTex.height != d)
            {
                if (_heightMapTex != null) Destroy(_heightMapTex);
                _heightMapTex = new Texture2D(w, d, TextureFormat.RFloat, false)
                    { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            }

            Color[] pixels = new Color[w * d];
            for (int z = 0; z < d; z++)
                for (int x = 0; x < w; x++)
                    pixels[z * w + x] = new Color(heightMap[x, z], 0, 0, 1);
            _heightMapTex.SetPixels(pixels);
            _heightMapTex.Apply();

            Vector3 origin = transform.position;
            _waterMaterial.SetTexture("_TerrainHeightMap", _heightMapTex);
            _waterMaterial.SetVector("_TerrainBounds",
                new Vector4(origin.x, origin.z, terrainW, terrainD));
            _waterMaterial.SetFloat("_TerrainHeightMul", terrainSettings.heightMultiplier);
            _waterMaterial.SetFloat("_TerrainOriginY",   origin.y);
        }

        // ── Data container ────────────────────────────────────────────────────────

        private readonly struct Maps
        {
            public readonly float[,] height;
            public readonly float[,] temperature;
            public readonly float[,] humidity;
            public Maps(float[,] h, float[,] t, float[,] hum) { height = h; temperature = t; humidity = hum; }
        }
    }
}
