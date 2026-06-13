using UnityEngine;
using ProceduralLab.Noise;

namespace ProceduralLab.Terrain
{
    [RequireComponent(typeof(MeshFilter))]
    [RequireComponent(typeof(MeshRenderer))]
    public class GeneratedTerrain : MonoBehaviour
    {
        [SerializeField] private TerrainSettings settings = new TerrainSettings();

        [Header("Options")]
        [SerializeField] private bool autoRegenerate = false;

        [Header("Water")]
        [SerializeField] private bool  showWater  = true;
        [SerializeField] private Color waterColor = new Color(0.10f, 0.30f, 0.80f, 0.70f);

        private MeshFilter   _meshFilter;
        private MeshRenderer _meshRenderer;
        private GameObject   _waterPlane;
        private Material     _waterMaterial;
        private Texture2D    _heightMapTex;
        private string       _settingsSnapshot;

        private void Awake()
        {
            _meshFilter   = GetComponent<MeshFilter>();
            _meshRenderer = GetComponent<MeshRenderer>();
        }

        private void Start()  => Generate();

        private void Update()
        {
            if (!autoRegenerate) return;
            string snap = JsonUtility.ToJson(settings);
            if (snap != _settingsSnapshot) { _settingsSnapshot = snap; Generate(); }
        }

        private void OnDestroy()
        {
            if (_waterMaterial != null) Destroy(_waterMaterial);
            if (_heightMapTex  != null) Destroy(_heightMapTex);
        }

        [ContextMenu("Generate")]
        public void Generate()
        {
            float[,] heightMap = NoiseGenerator.GenerateNoiseMap(
                settings.width + 1,
                settings.depth + 1,
                settings.noiseSettings
            );

            if (settings.enableFalloff)
                FalloffGenerator.Apply(heightMap,
                    settings.falloffStart, settings.falloffEnd, settings.squareFalloff);

            Mesh mesh = TerrainMeshGenerator.GenerateMesh(heightMap, settings);
            _meshFilter.sharedMesh = mesh;

            EnsureMaterial();
            UpdateWaterPlane(heightMap);
            _settingsSnapshot = JsonUtility.ToJson(settings);
        }

        [ContextMenu("Random Seed")]
        public void RandomSeed()
        {
            settings.noiseSettings.seed = Random.Range(0, 100000);
            Generate();
        }

        private void EnsureMaterial()
        {
            if (_meshRenderer.sharedMaterial != null &&
                _meshRenderer.sharedMaterial.name != "Default-Material")
                return;

            Shader shader = Shader.Find("ProceduralLab/TerrainVertexColor");
            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Lit");
                Debug.LogWarning("[GeneratedTerrain] TerrainVertexColor shader not found. Using URP/Lit fallback.");
            }

            _meshRenderer.sharedMaterial = new Material(shader) { name = "TerrainVertexColor_Runtime" };
        }

        private void UpdateWaterPlane(float[,] heightMap)
        {
            if (!showWater)
            {
                if (_waterPlane != null) _waterPlane.SetActive(false);
                return;
            }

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

            _waterPlane.SetActive(true);

            float terrainW = settings.width  * settings.meshScale;
            float terrainD = settings.depth  * settings.meshScale;
            _waterPlane.transform.localScale    = new Vector3(terrainW / 10f, 1f, terrainD / 10f);
            float waterY = settings.waterLevel * settings.heightMultiplier;
            _waterPlane.transform.localPosition = new Vector3(terrainW * 0.5f, waterY, terrainD * 0.5f);

            UploadHeightMap(heightMap, terrainW, terrainD);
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
            _waterMaterial.SetFloat("_TerrainHeightMul", settings.heightMultiplier);
            _waterMaterial.SetFloat("_TerrainOriginY",   origin.y);
        }
    }
}
