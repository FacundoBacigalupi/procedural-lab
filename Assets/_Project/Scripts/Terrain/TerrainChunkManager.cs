using System.Collections.Generic;
using UnityEngine;

namespace ProceduralLab.Terrain
{
    // Streams terrain chunks around a viewer using an object pool.
    //
    // _active  — chunks currently assigned to a coord (visible or in-range).
    // _pool    — idle chunks waiting to be reused (no coord, no mesh, inactive GO).
    //
    // When the viewer crosses a chunk boundary:
    //   • Out-of-range chunks are returned to the pool (mesh freed, GO hidden).
    //   • New in-range coords rent a chunk from the pool and generate lazily.
    //
    // No GameObject is ever Destroyed during runtime streaming — only on Regenerate()
    // is the pool itself discarded and rebuilt (settings may have changed structurally).
    public class TerrainChunkManager : MonoBehaviour
    {
        [Header("Viewer")]
        [Tooltip("Assign the Camera or Player transform to stream chunks around it.")]
        [SerializeField] private Transform viewer;

        [Header("Settings")]
        [SerializeField] private ChunkedTerrainSettings settings = new ChunkedTerrainSettings();

        [Tooltip("Assign a Material asset to override the auto-created one (e.g. TerrainBlend with textures). Leave empty to use TerrainVertexColor.")]
        [SerializeField] private Material terrainMaterialOverride;

        [Tooltip("Regenerate automatically whenever a setting changes in the Inspector.")]
        [SerializeField] private bool autoRegenerate = true;

        // ── Runtime state ─────────────────────────────────────────────────────────
        private readonly Dictionary<ChunkCoord, TerrainChunk> _active = new();
        private ChunkPool  _pool;
        private ChunkCoord _lastViewerChunk;
        private bool       _firstUpdate = true;
        private string     _settingsSnapshot;
        private Material   _terrainMaterial;
        private bool       _ownsMaterial;
        private Material   _waterMaterial;
        private Texture2D  _compositeHeightMap;
        private GameObject _waterPlane;

        // ── Debug info (read-only, visible in Inspector via script) ───────────────
        [Header("Pool Stats (read-only)")]
        [SerializeField] private int _debugActiveChunks;
        [SerializeField] private int _debugPoolAvailable;
        [SerializeField] private int _debugTotalCreated;

        private void Start()
        {
            _terrainMaterial = CreateTerrainMaterial();
            CreateWaterPlane();
            InitPool();
            Regenerate();
        }

        private void Update()
        {
            if (viewer == null) return;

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

            ChunkCoord current = WorldToChunkCoord(viewer.position);
            if (_firstUpdate || !current.Equals(_lastViewerChunk))
            {
                _lastViewerChunk = current;
                _firstUpdate     = false;
                UpdateVisibleChunks();
            }

            RefreshDebugStats();
        }

        [ContextMenu("Center Island on Viewer")]
        public void CenterIslandOnViewer()
        {
            if (viewer == null) { Debug.LogWarning("[TerrainChunkManager] Assign a Viewer first."); return; }
            settings.islandCenter = new Vector2(viewer.position.x, viewer.position.z);
            Regenerate();
        }

        // Applies a heightmap brush across all active chunks that overlap the brush circle.
        public void BrushAt(Vector3 worldPos, float radius, float strength)
        {
            float ws  = settings.ChunkWorldSize;
            int minCX = Mathf.FloorToInt((worldPos.x - radius) / ws);
            int maxCX = Mathf.FloorToInt((worldPos.x + radius) / ws);
            int minCZ = Mathf.FloorToInt((worldPos.z - radius) / ws);
            int maxCZ = Mathf.FloorToInt((worldPos.z + radius) / ws);

            for (int cz = minCZ; cz <= maxCZ; cz++)
            for (int cx = minCX; cx <= maxCX; cx++)
            {
                if (_active.TryGetValue(new ChunkCoord(cx, cz), out var chunk))
                    chunk.BrushAt(worldPos, radius, strength);
            }

            UploadCompositeHeightMap();
        }

        // Returns all active chunks to the pool and rebuilds from the current viewer position.
        [ContextMenu("Regenerate")]
        public void Regenerate()
        {
            ReturnAllToPool();

            _firstUpdate      = true;
            _settingsSnapshot = JsonUtility.ToJson(settings);

            if (viewer != null)
                _lastViewerChunk = WorldToChunkCoord(viewer.position);

            UpdateVisibleChunks();
        }

        private void OnDestroy()
        {
            ReturnAllToPool();
            _pool?.DestroyAll();
            if (_ownsMaterial && _terrainMaterial != null)
                Destroy(_terrainMaterial);
            if (_waterMaterial     != null) Destroy(_waterMaterial);
            if (_compositeHeightMap != null) Destroy(_compositeHeightMap);
        }

        // ── Chunk streaming ───────────────────────────────────────────────────────

        private void UpdateVisibleChunks()
        {
            int vd = settings.viewDistance;

            var needed = new HashSet<ChunkCoord>();
            for (int z = -vd; z <= vd; z++)
                for (int x = -vd; x <= vd; x++)
                    needed.Add(new ChunkCoord(_lastViewerChunk.x + x, _lastViewerChunk.z + z));

            var toReturn = new List<ChunkCoord>();
            foreach (var kvp in _active)
                if (!needed.Contains(kvp.Key))
                    toReturn.Add(kvp.Key);

            foreach (var coord in toReturn)
            {
                _pool.Return(_active[coord]);
                _active.Remove(coord);
            }

            // Rent / activate in-range chunks at the correct LOD level.
            foreach (var coord in needed)
            {
                int chebDist = Mathf.Max(
                    Mathf.Abs(coord.x - _lastViewerChunk.x),
                    Mathf.Abs(coord.z - _lastViewerChunk.z));

                if (!_active.TryGetValue(coord, out var chunk))
                {
                    chunk = _pool.Rent(coord, settings);
                    _active[coord] = chunk;
                }

                // Apply LOD before SetVisible so new chunks generate at the right resolution.
                chunk.ApplyLOD(chebDist, settings);
                chunk.SetVisible(true);
            }

            UploadCompositeHeightMap();
        }

        // ── Water heightmap composite ─────────────────────────────────────────────

        // Assembles all active chunks' heightmaps into one texture and uploads it
        // to the ProceduralWater shader so shoreline foam knows where the terrain is.
        private void UploadCompositeHeightMap()
        {
            if (_waterMaterial == null
                || !_waterMaterial.HasProperty("_TerrainHeightMap")
                || _active.Count == 0) return;

            int minCX = int.MaxValue, maxCX = int.MinValue;
            int minCZ = int.MaxValue, maxCZ = int.MinValue;
            foreach (var coord in _active.Keys)
            {
                if (coord.x < minCX) minCX = coord.x;
                if (coord.x > maxCX) maxCX = coord.x;
                if (coord.z < minCZ) minCZ = coord.z;
                if (coord.z > maxCZ) maxCZ = coord.z;
            }

            int cs   = settings.chunkSize;
            int texW = (maxCX - minCX + 1) * cs + 1;
            int texH = (maxCZ - minCZ + 1) * cs + 1;

            if (_compositeHeightMap == null
                || _compositeHeightMap.width  != texW
                || _compositeHeightMap.height != texH)
            {
                if (_compositeHeightMap != null) Destroy(_compositeHeightMap);
                _compositeHeightMap = new Texture2D(texW, texH, TextureFormat.RFloat, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode   = TextureWrapMode.Clamp
                };
            }

            Color[] pixels = new Color[texW * texH];
            foreach (var kvp in _active)
            {
                float[,] hm = kvp.Value.HeightMap;
                if (hm == null) continue;

                int ox = (kvp.Key.x - minCX) * cs;
                int oz = (kvp.Key.z - minCZ) * cs;
                int hw = hm.GetLength(0);
                int hd = hm.GetLength(1);

                for (int z = 0; z < hd; z++)
                for (int x = 0; x < hw; x++)
                {
                    int px = ox + x, pz = oz + z;
                    if (px < texW && pz < texH)
                        pixels[pz * texW + px] = new Color(hm[x, z], 0, 0, 1);
                }
            }

            _compositeHeightMap.SetPixels(pixels);
            _compositeHeightMap.Apply();

            float ws      = settings.ChunkWorldSize;
            float originX = minCX * ws;
            float originZ = minCZ * ws;
            float totalW  = (maxCX - minCX + 1) * ws;
            float totalD  = (maxCZ - minCZ + 1) * ws;

            _waterMaterial.SetTexture("_TerrainHeightMap", _compositeHeightMap);
            _waterMaterial.SetVector("_TerrainBounds",
                new Vector4(originX, originZ, totalW, totalD));
            _waterMaterial.SetFloat("_TerrainHeightMul", settings.heightMultiplier);
            _waterMaterial.SetFloat("_TerrainOriginY",   transform.position.y);
        }

        // ── Pool helpers ──────────────────────────────────────────────────────────

        private void InitPool()
        {
            int side    = settings.viewDistance * 2 + 1;
            int preWarm = side * side + 8;
            _pool = new ChunkPool(transform, _terrainMaterial, preWarm);
        }

        private void ReturnAllToPool()
        {
            foreach (var chunk in _active.Values)
                _pool?.Return(chunk);
            _active.Clear();
        }

        // ── Scene helpers ─────────────────────────────────────────────────────────

        private ChunkCoord WorldToChunkCoord(Vector3 worldPos)
        {
            float ws = settings.ChunkWorldSize;
            return new ChunkCoord(
                Mathf.FloorToInt(worldPos.x / ws),
                Mathf.FloorToInt(worldPos.z / ws));
        }

        private Material CreateTerrainMaterial()
        {
            if (terrainMaterialOverride != null)
            {
                _ownsMaterial = false;
                return terrainMaterialOverride;
            }
            _ownsMaterial = true;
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

            var waterShader = Shader.Find("ProceduralLab/ProceduralWater");
            if (waterShader != null)
            {
                _waterMaterial = new Material(waterShader) { name = "Water_Runtime" };
            }
            else
            {
                _waterMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Water_Runtime" };
                _waterMaterial.color = new Color(0.10f, 0.30f, 0.80f, 0.70f);
                _waterMaterial.SetFloat("_Surface", 1);
                _waterMaterial.renderQueue = 3000;
            }
            _waterPlane.GetComponent<MeshRenderer>().sharedMaterial = _waterMaterial;
        }

        private void Update_WaterPosition()
        {
            if (_waterPlane == null || viewer == null) return;
            float waterY = settings.waterLevel * settings.heightMultiplier;
            _waterPlane.transform.position = new Vector3(viewer.position.x, waterY, viewer.position.z);
            int   totalChunks = settings.viewDistance * 2 + 1;
            float size        = totalChunks * settings.ChunkWorldSize;
            _waterPlane.transform.localScale = new Vector3(size / 10f, 1f, size / 10f);
        }

        private void LateUpdate() => Update_WaterPosition();

        private void RefreshDebugStats()
        {
            if (_pool == null) return;
            _debugActiveChunks  = _active.Count;
            _debugPoolAvailable = _pool.Available;
            _debugTotalCreated  = _pool.Created;
        }

        private void OnDrawGizmos()
        {
            if (settings == null || !settings.showDebugBounds) return;

            Gizmos.color = new Color(0f, 1f, 0.5f, 0.4f);
            foreach (var chunk in _active.Values)
            {
                if (!chunk.IsVisible) continue;
                Bounds b = chunk.GetBounds();
                Gizmos.DrawWireCube(b.center, b.size);
            }

            if (viewer != null)
            {
                Gizmos.color = Color.yellow;
                ChunkCoord vc = WorldToChunkCoord(viewer.position);
                float ws = settings.ChunkWorldSize;
                var center = new Vector3(vc.x * ws + ws * 0.5f,
                                         settings.heightMultiplier * 0.5f,
                                         vc.z * ws + ws * 0.5f);
                Gizmos.DrawWireCube(center, new Vector3(ws, settings.heightMultiplier, ws));
            }
        }
    }
}
