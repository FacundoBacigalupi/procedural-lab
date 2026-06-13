using UnityEngine;
using ProceduralLab.Noise;

namespace ProceduralLab.Terrain
{
    // Orchestrates terrain generation: noise → mesh → colors → water plane.
    // Requires a MeshFilter and MeshRenderer on the same GameObject.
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

        private void Awake()
        {
            _meshFilter   = GetComponent<MeshFilter>();
            _meshRenderer = GetComponent<MeshRenderer>();
        }

        private void Start()
        {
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
            float[,] heightMap = NoiseGenerator.GenerateNoiseMap(
                settings.width + 1,
                settings.depth + 1,
                settings.noiseSettings
            );

            Mesh mesh = TerrainMeshGenerator.GenerateMesh(heightMap, settings);
            _meshFilter.sharedMesh = mesh;

            EnsureMaterial();
            UpdateWaterPlane();
        }

        [ContextMenu("Random Seed")]
        public void RandomSeed()
        {
            settings.noiseSettings.seed = Random.Range(0, 100000);
            Generate();
        }

        // Creates a runtime material using the vertex-color shader.
        // If a material is already assigned in the Inspector this is skipped.
        private void EnsureMaterial()
        {
            if (_meshRenderer.sharedMaterial != null &&
                _meshRenderer.sharedMaterial.name != "Default-Material")
                return;

            Shader shader = Shader.Find("ProceduralLab/TerrainVertexColor");
            if (shader == null)
            {
                // Fallback: use any URP lit shader so the mesh is at least visible.
                shader = Shader.Find("Universal Render Pipeline/Lit");
                Debug.LogWarning("[GeneratedTerrain] TerrainVertexColor shader not found. Using URP/Lit fallback.");
            }

            _meshRenderer.sharedMaterial = new Material(shader) { name = "TerrainVertexColor_Runtime" };
        }

        // Creates or repositions a flat water plane at the normalized water level.
        private void UpdateWaterPlane()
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

                var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"))
                {
                    name = "Water_Runtime"
                };
                mat.color = waterColor;
                // Enable transparency
                mat.SetFloat("_Surface", 1);
                mat.SetFloat("_Blend", 0);
                mat.renderQueue = 3000;
                _waterPlane.GetComponent<MeshRenderer>().sharedMaterial = mat;
            }

            _waterPlane.SetActive(true);

            // The built-in Plane primitive is 10x10 units. Scale it to cover the terrain.
            float terrainW = settings.width * settings.meshScale;
            float terrainD = settings.depth * settings.meshScale;
            _waterPlane.transform.localScale = new Vector3(terrainW / 10f, 1f, terrainD / 10f);

            // Center the plane over the terrain.
            float waterY = settings.waterLevel * settings.heightMultiplier;
            _waterPlane.transform.localPosition = new Vector3(terrainW * 0.5f, waterY, terrainD * 0.5f);
        }
    }
}
