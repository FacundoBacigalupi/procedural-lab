using UnityEngine;

namespace ProceduralLab.MarchingCubes
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class MCTerrain : MonoBehaviour
    {
        [SerializeField] private MCSettings settings = new MCSettings();

        [Header("Auto Regenerate")]
        [Tooltip("Regenerate automatically whenever a setting changes in the Inspector.")]
        [SerializeField] private bool autoRegenerate = true;

        private MeshFilter _filter;
        private string     _settingsSnapshot;

        private void Start()
        {
            _filter = GetComponent<MeshFilter>();
            EnsureMaterial();
            Generate();
        }

        private void Update()
        {
            if (!autoRegenerate) return;
            string snapshot = JsonUtility.ToJson(settings);
            if (snapshot != _settingsSnapshot)
            {
                _settingsSnapshot = snapshot;
                Generate();
            }
        }

        [ContextMenu("Generate")]
        public void Generate()
        {
            if (_filter == null) _filter = GetComponent<MeshFilter>();
            EnsureMaterial();

            float[,,] field    = MCDensityGenerator.Generate(settings);
            _filter.sharedMesh = MCMeshGenerator.Generate(field, settings);

            _settingsSnapshot = JsonUtility.ToJson(settings);
        }

        [ContextMenu("Random Seed")]
        public void RandomSeed()
        {
            settings.surfaceNoise.seed = Random.Range(0, int.MaxValue);
            settings.caveSeed          = Random.Range(0, int.MaxValue);
            Generate();
        }

        private void EnsureMaterial()
        {
            var mr = GetComponent<MeshRenderer>();
            if (mr.sharedMaterial != null && mr.sharedMaterial.name == "MCTerrain_Runtime") return;
            var shader = Shader.Find("ProceduralLab/TerrainVertexColor")
                      ?? Shader.Find("Universal Render Pipeline/Lit");
            mr.sharedMaterial = new Material(shader) { name = "MCTerrain_Runtime" };
        }
    }
}
