using UnityEngine;

namespace ProceduralLab.Voxels
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider))]
    public class VoxelTerrain : MonoBehaviour
    {
        [SerializeField] private VoxelSettings settings = new VoxelSettings();

        [Header("Auto Regenerate")]
        [Tooltip("Regenerate automatically whenever a setting changes in the Inspector.")]
        [SerializeField] private bool autoRegenerate = true;

        private MeshFilter   _filter;
        private MeshCollider _collider;
        private string       _settingsSnapshot;
        private bool[,,]     _map; // persistent voxel state — modified by interactions

        private void Start()
        {
            _filter   = GetComponent<MeshFilter>();
            _collider = GetComponent<MeshCollider>();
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
            if (_filter   == null) _filter   = GetComponent<MeshFilter>();
            if (_collider == null) _collider = GetComponent<MeshCollider>();
            EnsureMaterial();

            _map = VoxelGenerator.Generate(settings);
            RebuildMesh();
            _settingsSnapshot = JsonUtility.ToJson(settings);
        }

        [ContextMenu("Random Seed")]
        public void RandomSeed()
        {
            settings.surfaceNoise.seed = Random.Range(0, int.MaxValue);
            settings.caveSeed          = Random.Range(0, int.MaxValue);
            Generate();
        }

        // ── Public voxel API used by VoxelInteraction ─────────────────────────

        public bool InBounds(int x, int y, int z) =>
            _map != null
            && x >= 0 && x < _map.GetLength(0)
            && y >= 0 && y < _map.GetLength(1)
            && z >= 0 && z < _map.GetLength(2);

        public bool IsSolid(int x, int y, int z) => InBounds(x, y, z) && _map[x, y, z];

        public void RemoveVoxel(int x, int y, int z)
        {
            if (!InBounds(x, y, z) || !_map[x, y, z]) return;
            _map[x, y, z] = false;
            RebuildMesh();
        }

        public void PlaceVoxel(int x, int y, int z)
        {
            if (!InBounds(x, y, z) || _map[x, y, z]) return;
            _map[x, y, z] = true;
            RebuildMesh();
        }

        // ── Private helpers ───────────────────────────────────────────────────

        private void RebuildMesh()
        {
            Mesh mesh = VoxelMeshBuilder.Build(_map, settings);
            _filter.sharedMesh = mesh;

            // MeshCollider must have sharedMesh set to null first to force a refresh.
            _collider.sharedMesh = null;
            _collider.sharedMesh = mesh;
        }

        private void EnsureMaterial()
        {
            var mr = GetComponent<MeshRenderer>();
            if (mr.sharedMaterial != null && mr.sharedMaterial.name == "VoxelTerrain_Runtime") return;
            var shader = Shader.Find("ProceduralLab/TerrainVertexColor")
                      ?? Shader.Find("Universal Render Pipeline/Lit");
            mr.sharedMaterial = new Material(shader) { name = "VoxelTerrain_Runtime" };
        }
    }
}
