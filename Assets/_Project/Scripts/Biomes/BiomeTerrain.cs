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

        [Header("Debug")]
        [SerializeField] private DebugView debugView = DebugView.Biome;

        [Header("Options")]
        [SerializeField] private bool autoRegenerate = false;

        private MeshFilter   _meshFilter;
        private MeshRenderer _meshRenderer;
        private GameObject   _waterPlane;

        private void Awake()
        {
            _meshFilter   = GetComponent<MeshFilter>();
            _meshRenderer = GetComponent<MeshRenderer>();
        }

        private void Start()
        {
            if (biomes == null || biomes.Length == 0)
                biomes = BiomeMapGenerator.CreateDefaultBiomes();

            Generate();
        }

        private void Update()
        {
            if (autoRegenerate)
                Generate();
        }

        [ContextMenu("Generate")]
        public void Generate()
        {
            int w = terrainSettings.width  + 1;
            int d = terrainSettings.depth  + 1;

            // --- Generate the three input maps ---
            float[,] heightMap      = NoiseGenerator.GenerateNoiseMap(w, d, terrainSettings.noiseSettings);
            float[,] temperatureMap = NoiseGenerator.GenerateNoiseMap(w, d, temperatureNoise);
            float[,] humidityMap    = NoiseGenerator.GenerateNoiseMap(w, d, humidityNoise);

            // Apply altitude cooling: high terrain is always colder regardless of the noise.
            for (int z = 0; z < d; z++)
                for (int x = 0; x < w; x++)
                    temperatureMap[x, z] = Mathf.Clamp01(
                        temperatureMap[x, z] - heightMap[x, z] * altitudeCooling);

            float[,] slopeMap = SlopeUtility.CalculateSlopeMap(
                heightMap,
                terrainSettings.heightMultiplier,
                terrainSettings.meshScale);

            // --- Pick colors based on debug view ---
            Color[,] colorMap = debugView switch
            {
                DebugView.Height      => BiomeMapGenerator.MapToGrayscale(heightMap),
                DebugView.Temperature => BiomeMapGenerator.MapToTemperatureColors(temperatureMap),
                DebugView.Humidity    => BiomeMapGenerator.MapToHumidityColors(humidityMap),
                DebugView.Slope       => BiomeMapGenerator.MapToGrayscale(slopeMap),
                _                     => BiomeMapGenerator.GenerateBiomeColors(
                                             heightMap, temperatureMap, humidityMap, slopeMap,
                                             biomes, Color.magenta)
            };

            // --- Build mesh with biome colors as vertex colors ---
            Mesh mesh = TerrainMeshGenerator.GenerateMeshWithColors(heightMap, terrainSettings, colorMap);
            _meshFilter.sharedMesh = mesh;

            EnsureMaterial();
            UpdateWaterPlane(heightMap);
        }

        [ContextMenu("Random Seed")]
        public void RandomSeed()
        {
            terrainSettings.noiseSettings.seed = Random.Range(0, 100000);
            temperatureNoise.seed              = Random.Range(0, 100000);
            humidityNoise.seed                 = Random.Range(0, 100000);
            Generate();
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
                var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Water_Runtime" };
                mat.color = new Color(0.10f, 0.30f, 0.80f, 0.70f);
                mat.SetFloat("_Surface", 1);
                mat.renderQueue = 3000;
                _waterPlane.GetComponent<MeshRenderer>().sharedMaterial = mat;
            }

            float terrainW = terrainSettings.width * terrainSettings.meshScale;
            float terrainD = terrainSettings.depth * terrainSettings.meshScale;
            _waterPlane.transform.localScale    = new Vector3(terrainW / 10f, 1f, terrainD / 10f);
            float waterY = terrainSettings.waterLevel * terrainSettings.heightMultiplier;
            _waterPlane.transform.localPosition = new Vector3(terrainW * 0.5f, waterY, terrainD * 0.5f);
        }
    }
}
