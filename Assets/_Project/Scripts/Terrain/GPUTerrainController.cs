using UnityEngine;
using UnityEngine.Rendering;

namespace ProceduralLab.Terrain
{
    // GPU Heightmap → Mesh
    //
    // Dispatches GPUTerrainCompute.compute to generate a full terrain mesh on
    // the GPU (heightmap via FBM, then vertices + normals + colors in parallel),
    // then reads the results back to a Unity Mesh each frame (or on change).
    //
    // Bottleneck is the GPU→CPU readback via GetData.  For resolution ≤ 256
    // the stall is < 2 ms on a modern GPU.  AsyncGPUReadback would eliminate
    // it at the cost of one frame of latency.
    [AddComponentMenu("ProceduralLab/GPU Terrain Controller")]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class GPUTerrainController : MonoBehaviour
    {
        [Header("Compute")]
        [SerializeField] ComputeShader computeShader;
        [Tooltip("Leave empty to use TerrainVertexColor if available, else URP Lit.")]
        [SerializeField] Material      terrainMaterial;

        [Header("Terrain")]
        [Tooltip("Quads per side.  Vertices = (resolution+1)^2.")]
        [Range(8, 256)]
        [SerializeField] int   resolution   = 128;
        [Tooltip("World-space size of one quad.")]
        [Range(0.05f, 5f)]
        [SerializeField] float meshScale    = 0.5f;
        [Tooltip("World-space height when noise = 1.")]
        [Range(1f, 100f)]
        [SerializeField] float heightMul    = 12f;

        [Header("Noise")]
        [Tooltip("Approximate world-space size of the largest terrain features.")]
        [Range(1f, 500f)]
        [SerializeField] float noiseScale   = 80f;
        [Range(1, 8)]
        [SerializeField] int   octaves      = 6;
        [Range(1f, 4f)]
        [SerializeField] float lacunarity   = 2f;
        [Range(0.1f, 1f)]
        [SerializeField] float persistence  = 0.5f;
        [Range(0, 9999)]
        [SerializeField] int   seed         = 42;

        [Header("Animation")]
        [Tooltip("Drift speed of the noise origin.  0 = static.")]
        [Range(0f, 4f)]
        [SerializeField] float animSpeed    = 0f;

        [Header("Collider")]
        [Tooltip("Update MeshCollider after each generate (slow for animated terrain).")]
        [SerializeField] bool  updateCollider = false;

        // ── Runtime ───────────────────────────────────────────────────────────
        MeshFilter    _filter;
        MeshRenderer  _renderer;
        MeshCollider  _collider;
        Mesh          _mesh;

        ComputeBuffer _vertBuf;
        ComputeBuffer _normBuf;
        ComputeBuffer _colBuf;
        RenderTexture _heightmapRT;

        int   _kernelHM, _kernelVerts;
        int   _builtResolution = -1;
        int[] _indices;
        bool  _needsFullRebuild = true;

        string _snapshot;

        void Awake()
        {
            _filter   = GetComponent<MeshFilter>();
            _renderer = GetComponent<MeshRenderer>();
            _collider = GetComponent<MeshCollider>();
        }

        void Start()
        {
            if (computeShader == null)
            {
                Debug.LogError("[GPUTerrain] No ComputeShader assigned.", this);
                enabled = false;
                return;
            }

            _renderer.sharedMaterial = terrainMaterial != null
                ? terrainMaterial
                : MakeFallbackMaterial();

            _kernelHM    = computeShader.FindKernel("GenerateHeightmap");
            _kernelVerts = computeShader.FindKernel("GenerateVertices");

            EnsureBuffers();
            Dispatch();
        }

        void Update()
        {
            if (animSpeed > 0.001f)
            {
                Dispatch();
                return;
            }

            // Auto-regenerate when Inspector values change (edit-mode friendly).
            string snap = $"{resolution}|{meshScale}|{heightMul}|{noiseScale}|{octaves}|{lacunarity:F3}|{persistence:F3}|{seed}";
            if (snap == _snapshot) return;
            _snapshot = snap;

            EnsureBuffers();
            Dispatch();
        }

        [ContextMenu("Regenerate")]
        public void Regenerate()
        {
            EnsureBuffers();
            Dispatch();
        }

        void OnDestroy()
        {
            _vertBuf?.Release();
            _normBuf?.Release();
            _colBuf?.Release();
            _heightmapRT?.Release();
            if (_mesh != null) Destroy(_mesh);
        }

        // ── Buffer management ─────────────────────────────────────────────────

        // Reallocates GPU buffers and the CPU index array when resolution changes.
        void EnsureBuffers()
        {
            if (_builtResolution == resolution) return;
            _builtResolution = resolution;

            int n     = resolution + 1;   // vertices per side
            int count = n * n;

            _vertBuf?.Release();
            _normBuf?.Release();
            _colBuf?.Release();
            _heightmapRT?.Release();

            _vertBuf     = new ComputeBuffer(count, 12);  // float3
            _normBuf     = new ComputeBuffer(count, 12);  // float3
            _colBuf      = new ComputeBuffer(count, 16);  // float4 (rgba)

            _heightmapRT = new RenderTexture(n, n, 0, RenderTextureFormat.RFloat)
            {
                enableRandomWrite = true
            };
            _heightmapRT.Create();

            // Index buffer — computed on CPU, uploaded once, reused every frame.
            int quads = resolution * resolution;
            _indices  = new int[quads * 6];
            int t = 0;
            for (int z = 0; z < resolution; z++)
            for (int x = 0; x < resolution; x++)
            {
                int bl = z * n + x;
                _indices[t++] = bl;       _indices[t++] = bl + n;     _indices[t++] = bl + 1;
                _indices[t++] = bl + 1;   _indices[t++] = bl + n;     _indices[t++] = bl + n + 1;
            }

            if (_mesh != null) Destroy(_mesh);
            _mesh                  = new Mesh { name = "GPUTerrain" };
            _mesh.indexFormat      = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            _filter.sharedMesh     = _mesh;
            _needsFullRebuild      = true;  // next Dispatch must call SetTriangles
        }

        // ── GPU dispatch + readback ───────────────────────────────────────────

        void Dispatch()
        {
            int n  = resolution + 1;
            int gx = Mathf.CeilToInt(n / 8f);
            int gy = Mathf.CeilToInt(n / 8f);

            SetComputeParams(n);

            // ── Pass 0: heightmap ─────────────────────────────────────────────
            computeShader.SetTexture(_kernelHM, "_Heightmap", _heightmapRT);
            computeShader.Dispatch(_kernelHM, gx, gy, 1);

            // ── Pass 1: vertices, normals, colors ─────────────────────────────
            // The GPU pipeline inserts a UAV barrier between Dispatch calls so
            // the heightmap write from Pass 0 is fully visible here.
            computeShader.SetTexture(_kernelVerts, "_Heightmap",  _heightmapRT);
            computeShader.SetBuffer (_kernelVerts, "_VertexBuf",  _vertBuf);
            computeShader.SetBuffer (_kernelVerts, "_NormalBuf",  _normBuf);
            computeShader.SetBuffer (_kernelVerts, "_ColorBuf",   _colBuf);
            computeShader.Dispatch(_kernelVerts, gx, gy, 1);

            // ── CPU readback ──────────────────────────────────────────────────
            // GetData stalls until the GPU finishes the dispatch.
            // At resolution 128 (~2 MB) this is < 1 ms on a modern GPU.
            // At resolution 256 (~8 MB) consider AsyncGPUReadback instead.
            int      count   = n * n;
            var      verts   = new Vector3[count];
            var      normals = new Vector3[count];
            var      colors  = new Color[count];

            _vertBuf.GetData(verts);
            _normBuf.GetData(normals);
            _colBuf.GetData(colors);   // Color (float rgba) matches float4 stride

            // ── Mesh upload ───────────────────────────────────────────────────
            if (_needsFullRebuild)
            {
                // First build after a resolution change: set topology and triangles.
                _mesh.Clear();
                _mesh.SetVertices(verts);
                _mesh.SetNormals(normals);
                _mesh.SetColors(colors);
                _mesh.SetTriangles(_indices, 0);
                _needsFullRebuild = false;
            }
            else
            {
                // Animation frames: only update vertex data, skip costly SetTriangles.
                _mesh.SetVertices(verts);
                _mesh.SetNormals(normals);
                _mesh.SetColors(colors);
            }

            _mesh.RecalculateBounds();

            if (updateCollider && _collider != null)
                _collider.sharedMesh = _mesh;
        }

        // Pushes all parameters to the compute shader (shared by both kernels).
        void SetComputeParams(int n)
        {
            computeShader.SetInt  ("_Width",       n);
            computeShader.SetInt  ("_Height",      n);
            computeShader.SetFloat("_MeshScale",   meshScale);
            computeShader.SetFloat("_HeightMul",   heightMul);
            computeShader.SetFloat("_NoiseFreq",   1f / Mathf.Max(noiseScale, 0.01f));
            computeShader.SetFloat("_Lacunarity",  lacunarity);
            computeShader.SetFloat("_Persistence", persistence);
            computeShader.SetInt  ("_Octaves",     octaves);
            // Seed-derived offsets place each seed in a unique region of noise space.
            computeShader.SetFloat("_OffsetX",     seed * 73.13f);
            computeShader.SetFloat("_OffsetZ",     seed * 137.71f);
            computeShader.SetFloat("_AnimTime",    Time.time * animSpeed);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        static Material MakeFallbackMaterial()
        {
            var shader = Shader.Find("ProceduralLab/TerrainVertexColor")
                      ?? Shader.Find("Universal Render Pipeline/Lit");
            return new Material(shader) { name = "GPUTerrain_Fallback" };
        }
    }
}
