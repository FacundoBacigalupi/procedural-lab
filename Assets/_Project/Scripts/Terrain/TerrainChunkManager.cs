using System.Collections.Generic;
using UnityEngine;

namespace ProceduralLab.Terrain
{
    // Streams terrain chunks around a viewer.
    // Chunks within viewDistance are loaded (generated + shown).
    // Chunks outside are hidden (kept in memory so they don't regenerate when revisited).
    public class TerrainChunkManager : MonoBehaviour
    {
        [Header("Viewer")]
        [Tooltip("Assign the Camera or Player transform to stream chunks around it.")]
        [SerializeField] private Transform viewer;

        [Header("Settings")]
        [SerializeField] private ChunkedTerrainSettings settings = new ChunkedTerrainSettings();

        [Tooltip("Regenerate automatically whenever a setting changes in the Inspector.")]
        [SerializeField] private bool autoRegenerate = true;

        // All chunks that have ever been created, keyed by coordinate.
        private readonly Dictionary<ChunkCoord, TerrainChunk> _chunks = new();
        private ChunkCoord _lastViewerChunk;
        private bool       _firstUpdate = true;
        private string     _settingsSnapshot;

        private Material   _terrainMaterial;
        private GameObject _waterPlane;

        private void Start()
        {
            _terrainMaterial = CreateTerrainMaterial();
            CreateWaterPlane();
            Regenerate();
        }

        private void Update()
        {
            if (viewer == null) return;

            // Regenerate whenever any Inspector setting changes (only when autoRegenerate is on).
            if (autoRegenerate)
            {
                string snapshot = JsonUtility.ToJson(settings);
                if (snapshot != _settingsSnapshot)
                {
                    _settingsSnapshot = snapshot;
                    Regenerate();
                    return;
                }
            }

            ChunkCoord currentChunk = WorldToChunkCoord(viewer.position);

            // Only refresh the chunk grid when the viewer crosses a chunk boundary.
            if (_firstUpdate || !currentChunk.Equals(_lastViewerChunk))
            {
                _lastViewerChunk = currentChunk;
                _firstUpdate     = false;
                UpdateVisibleChunks();
            }
        }

        // Destroys all existing chunks and regenerates from scratch.
        // Use this after changing any setting in the Inspector.
        [ContextMenu("Regenerate")]
        public void Regenerate()
        {
            foreach (var chunk in _chunks.Values)
                chunk.Destroy();
            _chunks.Clear();
            _firstUpdate = true;
            _settingsSnapshot = JsonUtility.ToJson(settings);

            if (viewer != null)
                _lastViewerChunk = WorldToChunkCoord(viewer.position);

            UpdateVisibleChunks();
        }

        private void UpdateVisibleChunks()
        {
            // Hide all currently visible chunks; we'll re-show the ones still in range.
            foreach (var chunk in _chunks.Values)
                chunk.SetVisible(false);

            int vd = settings.viewDistance;

            for (int z = -vd; z <= vd; z++)
            {
                for (int x = -vd; x <= vd; x++)
                {
                    var coord = new ChunkCoord(_lastViewerChunk.x + x, _lastViewerChunk.z + z);

                    if (!_chunks.TryGetValue(coord, out var chunk))
                    {
                        chunk = new TerrainChunk(coord, settings, transform, _terrainMaterial);
                        _chunks[coord] = chunk;
                    }

                    chunk.SetVisible(true);
                }
            }
        }

        private ChunkCoord WorldToChunkCoord(Vector3 worldPos)
        {
            float ws = settings.ChunkWorldSize;
            return new ChunkCoord(
                Mathf.FloorToInt(worldPos.x / ws),
                Mathf.FloorToInt(worldPos.z / ws)
            );
        }

        private Material CreateTerrainMaterial()
        {
            var shader = Shader.Find("ProceduralLab/TerrainVertexColor")
                      ?? Shader.Find("Universal Render Pipeline/Lit");
            return new Material(shader) { name = "ChunkedTerrain_Runtime" };
        }

        private void CreateWaterPlane()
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

        private void Update_WaterPosition()
        {
            if (_waterPlane == null || viewer == null) return;
            float waterY = settings.waterLevel * settings.heightMultiplier;
            _waterPlane.transform.position = new Vector3(viewer.position.x, waterY, viewer.position.z);

            // Recalculate scale every frame so it always matches current viewDistance and chunkSize.
            int totalChunks = settings.viewDistance * 2 + 1;
            float size = totalChunks * settings.ChunkWorldSize;
            _waterPlane.transform.localScale = new Vector3(size / 10f, 1f, size / 10f);
        }

        private void LateUpdate() => Update_WaterPosition();

        // Draw chunk boundaries in the Scene view for debugging.
        private void OnDrawGizmos()
        {
            if (settings == null || !settings.showDebugBounds) return;

            Gizmos.color = new Color(0f, 1f, 0.5f, 0.4f);
            foreach (var chunk in _chunks.Values)
            {
                if (!chunk.IsVisible) continue;
                Bounds b = chunk.GetBounds();
                Gizmos.DrawWireCube(b.center, b.size);
            }

            // Highlight the viewer's current chunk.
            if (viewer != null)
            {
                Gizmos.color = Color.yellow;
                ChunkCoord vc = WorldToChunkCoord(viewer.position);
                float ws = settings.ChunkWorldSize;
                var center = new Vector3(
                    vc.x * ws + ws * 0.5f,
                    settings.heightMultiplier * 0.5f,
                    vc.z * ws + ws * 0.5f);
                Gizmos.DrawWireCube(center, new Vector3(ws, settings.heightMultiplier, ws));
            }
        }
    }
}
