using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProceduralLab.Terrain
{
    // Chunked GPU Marching Cubes — streaming infinite volume.
    //
    //   • The world is subdivided into axis-aligned chunks.
    //   • Each frame, chunks within a spherical XZ + band Y radius are kept
    //     alive; chunks outside that radius are pooled (mesh cleared, GO hidden).
    //   • Newly visible chunks are queued and generated at most N per frame,
    //     closest-first, so the nearest terrain always loads first.
    //
    // GPUMarchingCubes.compute is reused per-chunk with a different
    // _OffsetX/Y/Z so all chunks sample the same continuous noise field.
    //
    // Seamless boundaries:
    //   Adjacent chunks share a 1-voxel-wide overlap: chunk stride in world
    //   space is (chunkDim-1)*cellSize, not chunkDim*cellSize.  This makes
    //   boundary voxel corners sample the same world-space density from both
    //   sides, producing a continuous surface with no visible seam.
    //
    // Object pooling:
    //   Chunk GameObjects (MeshFilter + MeshRenderer + Mesh) are recycled via
    //   a Stack<ChunkEntry> so allocation cost is paid only once per slot in
    //   the maximum live set.

    [AddComponentMenu("ProceduralLab/GPU Chunked MC Manager")]
    public class GPUChunkedMCManager : MonoBehaviour
    {
        [Header("Compute")]
        [SerializeField] ComputeShader computeShader;
        [Tooltip("Leave empty to use TerrainVertexColor if present, else URP Lit.")]
        [SerializeField] Material surfaceMaterial;
        [Tooltip("The camera or player transform used to determine which chunks to stream.")]
        [SerializeField] Transform viewer;

        [Header("Chunks")]
        [Tooltip("Voxels per chunk per axis.  Surface quality vs generation cost.")]
        [Range(8, 64)]
        [SerializeField] int chunkDim = 32;
        [Tooltip("World-space size of one voxel.  chunkDim × cellSize = chunk world footprint.")]
        [Range(0.1f, 5f)]
        [SerializeField] float cellSize = 0.5f;
        [Tooltip("Load radius in chunks around the viewer in the XZ plane.")]
        [Range(1, 12)]
        [SerializeField] int streamRadius = 5;
        [Tooltip("Load radius in chunks above and below the viewer.")]
        [Range(0, 4)]
        [SerializeField] int streamRadiusY = 1;
        [Tooltip("Max chunks generated per frame.  Higher = faster load, more frame spikes.")]
        [Range(1, 8)]
        [SerializeField] int chunksPerFrame = 2;

        [Header("Noise")]
        [Range(1f, 200f)]
        [SerializeField] float noiseScale   = 8f;
        [Range(1, 8)]
        [SerializeField] int   octaves      = 5;
        [Range(1f, 4f)]
        [SerializeField] float lacunarity   = 2f;
        [Range(0.1f, 1f)]
        [SerializeField] float persistence  = 0.5f;
        [Range(0, 9999)]
        [SerializeField] int   seed         = 0;

        [Header("Shape")]
        [Range(0f, 2f)]
        [SerializeField] float vertBias     = 0.6f;
        [Range(0f, 2f)]
        [SerializeField] float warpStrength = 0.4f;

        // ── MCTriangle — mirrors GPUMarchingCubes.compute (7 × float3 = 84 bytes) ──
        [StructLayout(LayoutKind.Sequential)]
        struct MCTriangle
        {
            public Vector3 a, b, c;
            public Vector3 na, nb, nc;
            public Vector3 color;
        }

        // ── Chunk lifecycle ───────────────────────────────────────────────────────
        class ChunkEntry
        {
            public GameObject  go;
            public MeshFilter  filter;
            public Mesh        mesh;
        }

        // coord → active entry (null means "slot reserved, not yet generated")
        readonly Dictionary<Vector3Int, ChunkEntry> _chunks  = new();
        readonly Queue<Vector3Int>                  _queue   = new();
        readonly HashSet<Vector3Int>                _queued  = new();  // dedup guard
        readonly Stack<ChunkEntry>                  _pool    = new();  // recycled GOs

        // ── Shared GPU buffers (reused for every chunk, generated one at a time) ──
        ComputeBuffer _densityBuf;
        ComputeBuffer _triangleBuf;
        ComputeBuffer _countBuf;
        ComputeBuffer _edgeTableBuf;
        ComputeBuffer _triTableBuf;

        int _kernelDensity, _kernelMC;
        int _triStride;
        int _builtDim = -1;

        Vector3Int _prevViewerChunk = new(int.MaxValue, 0, int.MaxValue);

        // ── Init ──────────────────────────────────────────────────────────────────

        void Start()
        {
            if (computeShader == null)
            {
                Debug.LogError("[ChunkedMC] Assign GPUMarchingCubes.compute.", this);
                enabled = false;
                return;
            }

            if (viewer == null) viewer = UnityEngine.Camera.main?.transform;
            if (viewer == null)
            {
                Debug.LogError("[ChunkedMC] No viewer Transform assigned and no Main Camera found.", this);
                enabled = false;
                return;
            }

            _kernelDensity = computeShader.FindKernel("GenerateDensity");
            _kernelMC      = computeShader.FindKernel("ExtractSurface");
            _triStride     = Marshal.SizeOf<MCTriangle>();   // 84

            UploadMCTables();
            _countBuf = new ComputeBuffer(1, sizeof(int), ComputeBufferType.Raw);
            EnsureSharedBuffers();
        }

        // ── Per-frame streaming ───────────────────────────────────────────────────

        void Update()
        {
            EnsureSharedBuffers();   // handles runtime chunkDim change

            Vector3Int viewerChunk = WorldToChunk(viewer.position);
            if (viewerChunk != _prevViewerChunk)
            {
                _prevViewerChunk = viewerChunk;
                UpdateVisibleSet(viewerChunk);
            }

            // Generate up to chunksPerFrame from the queue.
            int generated = 0;
            while (_queue.Count > 0 && generated < chunksPerFrame)
            {
                Vector3Int coord = _queue.Dequeue();
                _queued.Remove(coord);
                // May have been unloaded between enqueue and now — skip if so.
                if (_chunks.ContainsKey(coord))
                    GenerateChunk(coord);
                generated++;
            }
        }

        void OnDestroy()
        {
            _densityBuf?.Release();
            _triangleBuf?.Release();
            _countBuf?.Release();
            _edgeTableBuf?.Release();
            _triTableBuf?.Release();
        }

        // ── Visible-set management ────────────────────────────────────────────────
        //
        // Called whenever the viewer crosses a chunk boundary.

        void UpdateVisibleSet(Vector3Int center)
        {
            // 1 — Compute the desired set (circular XZ footprint, full Y band).
            var desired = new HashSet<Vector3Int>();
            int r = streamRadius, ry = streamRadiusY;
            for (int y = center.y - ry; y <= center.y + ry; y++)
            for (int z = center.z - r;  z <= center.z + r;  z++)
            for (int x = center.x - r;  x <= center.x + r;  x++)
            {
                int dx = x - center.x, dz = z - center.z;
                if (dx * dx + dz * dz <= r * r)
                    desired.Add(new Vector3Int(x, y, z));
            }

            // 2 — Unload chunks no longer in the desired set.
            var toRemove = new List<Vector3Int>();
            foreach (var kv in _chunks)
            {
                if (!desired.Contains(kv.Key))
                {
                    ReturnToPool(kv.Value);
                    toRemove.Add(kv.Key);
                }
            }
            foreach (var k in toRemove) _chunks.Remove(k);

            // 3 — Enqueue new chunks, sorted closest-first so nearby terrain loads first.
            var newCoords = new List<Vector3Int>();
            foreach (var coord in desired)
                if (!_chunks.ContainsKey(coord))
                    newCoords.Add(coord);

            newCoords.Sort((a, b) =>
            {
                int da = (a - center).sqrMagnitude;
                int db = (b - center).sqrMagnitude;
                return da.CompareTo(db);
            });

            foreach (var coord in newCoords)
            {
                _chunks[coord] = null;   // reserve slot; prevents double-enqueue
                if (_queued.Add(coord))  // HashSet.Add returns false if already present
                    _queue.Enqueue(coord);
            }
        }

        // ── Chunk generation ──────────────────────────────────────────────────────
        //
        // Dispatches density + MC kernels with the world offset for this chunk,
        // reads back only the triangles that were written, uploads to a Mesh.

        void GenerateChunk(Vector3Int coord)
        {
            // Chunk stride = (chunkDim-1)*cellSize so adjacent chunks share their
            // boundary voxel column, giving a seamless continuous surface.
            float stride = (chunkDim - 1) * cellSize;
            float ox = coord.x * stride + seed * 73.13f;
            float oy = coord.y * stride + seed * 41.57f;
            float oz = coord.z * stride + seed * 137.71f;

            SetParams(ox, oy, oz);

            // Pass 0: density
            computeShader.SetBuffer(_kernelDensity, "_DensityBuf", _densityBuf);
            int gd = Mathf.CeilToInt(chunkDim / 4f);
            computeShader.Dispatch(_kernelDensity, gd, gd, gd);

            // Pass 1: GPU MC — append triangles
            _triangleBuf.SetCounterValue(0);
            computeShader.SetBuffer(_kernelMC, "_DensityBuf",  _densityBuf);
            computeShader.SetBuffer(_kernelMC, "_EdgeTable",   _edgeTableBuf);
            computeShader.SetBuffer(_kernelMC, "_TriTable",    _triTableBuf);
            computeShader.SetBuffer(_kernelMC, "_TriangleBuf", _triangleBuf);
            int gm = Mathf.CeilToInt((chunkDim - 1) / 4f);
            computeShader.Dispatch(_kernelMC, gm, gm, gm);

            // CopyCount: read the GPU's append counter without full GetData.
            ComputeBuffer.CopyCount(_triangleBuf, _countBuf, 0);
            var countArr = new int[1];
            _countBuf.GetData(countArr);
            int triCount = countArr[0];

            // Acquire or create a chunk entry and position it in the world.
            ChunkEntry entry = AcquireEntry(coord, stride);
            entry.mesh.Clear();

            if (triCount > 0)
            {
                var triData = new MCTriangle[triCount];
                _triangleBuf.GetData(triData, 0, 0, triCount);
                UploadMesh(triData, triCount, entry.mesh);
                entry.go.SetActive(true);
            }
            else
            {
                // Empty chunk (all air or all solid) — keep GO hidden in pool-ready state.
                entry.go.SetActive(false);
            }

            _chunks[coord] = entry;
        }

        // ── Mesh assembly ─────────────────────────────────────────────────────────

        static void UploadMesh(MCTriangle[] triData, int triCount, Mesh mesh)
        {
            int vc      = triCount * 3;
            var verts   = new Vector3[vc];
            var normals = new Vector3[vc];
            var colors  = new Color[vc];
            var indices = new int[vc];

            for (int i = 0; i < triCount; i++)
            {
                int b = i * 3;
                verts[b  ] = triData[i].a;  verts[b+1] = triData[i].b;  verts[b+2] = triData[i].c;
                normals[b] = triData[i].na; normals[b+1] = triData[i].nb; normals[b+2] = triData[i].nc;
                var col = new Color(triData[i].color.x, triData[i].color.y, triData[i].color.z);
                colors[b] = colors[b+1] = colors[b+2] = col;
                indices[b] = b; indices[b+1] = b+1; indices[b+2] = b+2;
            }

            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateBounds();
        }

        // ── Object pool ───────────────────────────────────────────────────────────

        ChunkEntry AcquireEntry(Vector3Int coord, float stride)
        {
            ChunkEntry entry;
            if (_pool.Count > 0)
            {
                entry = _pool.Pop();
            }
            else
            {
                var go = new GameObject("MC_Chunk");
                go.transform.SetParent(transform, false);

                var mf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = surfaceMaterial != null
                    ? surfaceMaterial
                    : MakeFallbackMaterial();

                var mesh = new Mesh { name = "MCChunk", indexFormat = IndexFormat.UInt32 };
                mf.sharedMesh = mesh;
                entry = new ChunkEntry { go = go, filter = mf, mesh = mesh };
            }

            entry.go.transform.localPosition = new Vector3(coord.x, coord.y, coord.z) * stride;
            return entry;
        }

        void ReturnToPool(ChunkEntry entry)
        {
            if (entry == null) return;
            entry.go.SetActive(false);
            entry.mesh.Clear();
            _pool.Push(entry);
        }

        // ── Shared GPU buffers ────────────────────────────────────────────────────

        void EnsureSharedBuffers()
        {
            if (_builtDim == chunkDim) return;
            _builtDim = chunkDim;

            _densityBuf?.Release();
            _densityBuf = new ComputeBuffer(chunkDim * chunkDim * chunkDim, sizeof(float));

            int maxTris = (chunkDim - 1) * (chunkDim - 1) * (chunkDim - 1) * 5;
            _triangleBuf?.Release();
            _triangleBuf = new ComputeBuffer(maxTris, _triStride, ComputeBufferType.Append);
        }

        void UploadMCTables()
        {
            _edgeTableBuf = new ComputeBuffer(256, sizeof(int));
            _edgeTableBuf.SetData(MarchingCubesTables.EdgeTable);

            var flat = new int[256 * 16];
            for (int i = 0; i < 256; i++)
                for (int j = 0; j < 16; j++)
                    flat[i * 16 + j] = MarchingCubesTables.TriTable[i, j];
            _triTableBuf = new ComputeBuffer(256 * 16, sizeof(int));
            _triTableBuf.SetData(flat);
        }

        // ── Compute parameters ────────────────────────────────────────────────────

        void SetParams(float ox, float oy, float oz)
        {
            computeShader.SetInt  ("_DimX",         chunkDim);
            computeShader.SetInt  ("_DimY",         chunkDim);
            computeShader.SetInt  ("_DimZ",         chunkDim);
            computeShader.SetFloat("_CellSize",     cellSize);
            computeShader.SetFloat("_NoiseFreq",    1f / Mathf.Max(noiseScale, 0.01f));
            computeShader.SetFloat("_Lacunarity",   lacunarity);
            computeShader.SetFloat("_Persistence",  persistence);
            computeShader.SetInt  ("_Octaves",      octaves);
            computeShader.SetFloat("_OffsetX",      ox);
            computeShader.SetFloat("_OffsetY",      oy);
            computeShader.SetFloat("_OffsetZ",      oz);
            computeShader.SetFloat("_AnimTime",     0f);   // streaming terrain is static
            computeShader.SetFloat("_WarpStrength", warpStrength);
            computeShader.SetFloat("_VertBias",     vertBias);
        }

        // ── Coordinate helpers ────────────────────────────────────────────────────

        Vector3Int WorldToChunk(Vector3 pos)
        {
            float stride = (chunkDim - 1) * cellSize;
            return new Vector3Int(
                Mathf.FloorToInt(pos.x / stride),
                Mathf.FloorToInt(pos.y / stride),
                Mathf.FloorToInt(pos.z / stride));
        }

        // ── Debug HUD ─────────────────────────────────────────────────────────────

        void OnGUI()
        {
            GUI.Label(new Rect(10, 10, 280, 20), $"Active chunks : {_chunks.Count}");
            GUI.Label(new Rect(10, 28, 280, 20), $"Queue         : {_queue.Count}");
            GUI.Label(new Rect(10, 46, 280, 20), $"Pool          : {_pool.Count}");
        }

        // ── Gizmos ────────────────────────────────────────────────────────────────

        void OnDrawGizmosSelected()
        {
            if (viewer == null) return;
            float stride   = (chunkDim - 1) * cellSize;
            Vector3Int ctr = WorldToChunk(viewer.position);

            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.12f);
            int r = streamRadius, ry = streamRadiusY;
            for (int y = ctr.y - ry; y <= ctr.y + ry; y++)
            for (int z = ctr.z - r;  z <= ctr.z + r;  z++)
            for (int x = ctr.x - r;  x <= ctr.x + r;  x++)
            {
                int dx = x - ctr.x, dz = z - ctr.z;
                if (dx * dx + dz * dz > r * r) continue;
                Vector3 center = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) * stride;
                Gizmos.DrawWireCube(center, Vector3.one * stride);
            }
        }

        // ── Helpers ───────────────────────────────────────────────────────────────

        static Material MakeFallbackMaterial()
        {
            var s = Shader.Find("ProceduralLab/TerrainVertexColor")
                 ?? Shader.Find("Universal Render Pipeline/Lit");
            return new Material(s) { name = "ChunkedMC_Fallback" };
        }
    }
}
