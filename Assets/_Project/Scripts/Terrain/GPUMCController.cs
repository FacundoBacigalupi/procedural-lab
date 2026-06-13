using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProceduralLab.Terrain
{
    // GPU Marching Cubes — full MC pipeline on the GPU.
    //
    // Pipeline:
    //   GPU  GenerateDensity   — FBM + domain warp → RWStructuredBuffer<float>
    //   GPU  ExtractSurface    — MC lookup + edge interpolation + gradient normals
    //                           → AppendStructuredBuffer<MCTriangle>
    //   CPU  ComputeBuffer.CopyCount  — reads the GPU-managed triangle counter
    //   CPU  GetData(triCount)        — reads only the triangles that were written
    //   CPU  Mesh upload              — no MC algorithm on CPU at all
    //
    // The AppendStructuredBuffer is pre-allocated to the theoretical worst case
    // (5 triangles per voxel) but only the used portion is read back, so the
    // CPU readback scales with actual surface area, not volume.

    [AddComponentMenu("ProceduralLab/GPU Marching Cubes Controller")]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class GPUMCController : MonoBehaviour
    {
        [Header("Compute")]
        [SerializeField] ComputeShader computeShader;
        [Tooltip("Leave empty to use TerrainVertexColor if present, else URP Lit.")]
        [SerializeField] Material      surfaceMaterial;

        [Header("Volume")]
        [Tooltip("Voxels per axis.  Total voxels = Dim³.  Keep ≤ 64 for real-time.")]
        [Range(8, 64)]
        [SerializeField] int   dim          = 32;
        [Tooltip("World-space size of one voxel cell.")]
        [Range(0.1f, 5f)]
        [SerializeField] float cellSize     = 0.5f;

        [Header("Noise")]
        [Tooltip("Approximate world-space size of the largest features.")]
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
        [Tooltip("0 = uniform caves.  1 = terrain-like grounded surface.")]
        [Range(0f, 2f)]
        [SerializeField] float vertBias     = 0.6f;
        [Tooltip("Strength of domain warp.  0 = smooth FBM, 1+ = organic folds.")]
        [Range(0f, 2f)]
        [SerializeField] float warpStrength = 0.4f;

        [Header("Animation")]
        [Range(0f, 4f)]
        [SerializeField] float animSpeed    = 0f;

        // ── MCTriangle must exactly mirror the HLSL struct in GPUMarchingCubes.compute.
        //    float3 in a structured buffer = 12 bytes (no padding to float4).
        //    7 × float3 = 84 bytes per triangle.
        [StructLayout(LayoutKind.Sequential)]
        struct MCTriangle
        {
            public Vector3 a, b, c;        // vertex positions
            public Vector3 na, nb, nc;     // per-vertex smooth normals
            public Vector3 color;          // height-based biome RGB
        }

        // ── Runtime ───────────────────────────────────────────────────────────
        MeshFilter   _filter;
        MeshRenderer _renderer;
        Mesh         _mesh;

        ComputeBuffer _densityBuf;
        ComputeBuffer _triangleBuf;   // Append type — GPU writes, counter auto-increments
        ComputeBuffer _countBuf;      // Raw type  — receives CopyCount result
        ComputeBuffer _edgeTableBuf;
        ComputeBuffer _triTableBuf;

        int  _kernelDensity, _kernelMC;
        int  _builtDim     = -1;
        int  _triStride;

        string _snapshot;

        void Awake()
        {
            _filter   = GetComponent<MeshFilter>();
            _renderer = GetComponent<MeshRenderer>();
        }

        void Start()
        {
            if (computeShader == null)
            {
                Debug.LogError("[GPUMC] Assign GPUMarchingCubes.compute.", this);
                enabled = false;
                return;
            }

            _renderer.sharedMaterial = surfaceMaterial != null
                ? surfaceMaterial
                : MakeFallbackMaterial();

            _kernelDensity = computeShader.FindKernel("GenerateDensity");
            _kernelMC      = computeShader.FindKernel("ExtractSurface");
            _triStride     = Marshal.SizeOf<MCTriangle>();  // == 84

            UploadMCTables();

            // 1-element raw buffer used only as the destination for CopyCount.
            _countBuf = new ComputeBuffer(1, sizeof(int), ComputeBufferType.Raw);

            EnsureBuffers();
            Generate();
        }

        void Update()
        {
            if (animSpeed > 0.001f) { Generate(); return; }

            string snap = $"{dim}|{cellSize}|{noiseScale}|{octaves}|{lacunarity:F3}|{persistence:F3}|{seed}|{vertBias:F2}|{warpStrength:F2}";
            if (snap == _snapshot) return;
            _snapshot = snap;
            EnsureBuffers();
            Generate();
        }

        [ContextMenu("Regenerate")]
        public void Regenerate() { EnsureBuffers(); Generate(); }

        void OnDestroy()
        {
            _densityBuf?.Release();
            _triangleBuf?.Release();
            _countBuf?.Release();
            _edgeTableBuf?.Release();
            _triTableBuf?.Release();
            if (_mesh != null) Destroy(_mesh);
        }

        // ── One-time upload of MC lookup tables to the GPU ────────────────────

        void UploadMCTables()
        {
            // EdgeTable[256] — bitmask of which edges are crossed for each case
            _edgeTableBuf = new ComputeBuffer(256, sizeof(int));
            _edgeTableBuf.SetData(MarchingCubesTables.EdgeTable);

            // TriTable[256,16] — flatten to 1D for StructuredBuffer
            var flat = new int[256 * 16];
            for (int i = 0; i < 256; i++)
                for (int j = 0; j < 16; j++)
                    flat[i * 16 + j] = MarchingCubesTables.TriTable[i, j];
            _triTableBuf = new ComputeBuffer(256 * 16, sizeof(int));
            _triTableBuf.SetData(flat);
        }

        // ── Buffer management (reallocated only when dim changes) ─────────────

        void EnsureBuffers()
        {
            if (_builtDim == dim) return;
            _builtDim = dim;

            _densityBuf?.Release();
            _densityBuf = new ComputeBuffer(dim * dim * dim, sizeof(float));

            // Worst-case: every voxel produces 5 triangles (never exceeded in practice).
            int maxTris = (dim - 1) * (dim - 1) * (dim - 1) * 5;
            _triangleBuf?.Release();
            _triangleBuf = new ComputeBuffer(maxTris, _triStride, ComputeBufferType.Append);

            if (_mesh != null) Destroy(_mesh);
            _mesh = new Mesh { name = "GPUMC_Mesh" };
            if (maxTris * 3 > 65535) _mesh.indexFormat = IndexFormat.UInt32;
            _filter.sharedMesh = _mesh;
        }

        // ── Two-kernel GPU dispatch + minimal CPU readback ────────────────────

        void Generate()
        {
            // Pass 0: fill density buffer
            SetParams();
            computeShader.SetBuffer(_kernelDensity, "_DensityBuf", _densityBuf);
            int gd = Mathf.CeilToInt(dim / 4f);
            computeShader.Dispatch(_kernelDensity, gd, gd, gd);

            // Pass 1: GPU marching cubes — appends triangles into _triangleBuf
            // ResetCounterValue resets the Append counter so triangles from the
            // previous frame don't accumulate.
            _triangleBuf.SetCounterValue(0);
            computeShader.SetBuffer(_kernelMC, "_DensityBuf",  _densityBuf);
            computeShader.SetBuffer(_kernelMC, "_EdgeTable",   _edgeTableBuf);
            computeShader.SetBuffer(_kernelMC, "_TriTable",    _triTableBuf);
            computeShader.SetBuffer(_kernelMC, "_TriangleBuf", _triangleBuf);
            int gm = Mathf.CeilToInt((dim - 1) / 4f);
            computeShader.Dispatch(_kernelMC, gm, gm, gm);

            // CopyCount transfers the GPU-managed append counter to _countBuf.
            // This avoids a full GetData of the entire buffer just to learn its size.
            ComputeBuffer.CopyCount(_triangleBuf, _countBuf, 0);
            var countArr = new int[1];
            _countBuf.GetData(countArr);
            int triCount = countArr[0];
            if (triCount == 0) return;

            // Read back only the triangles that were actually appended.
            var triData = new MCTriangle[triCount];
            _triangleBuf.GetData(triData, 0, 0, triCount);

            UploadMesh(triData, triCount);
        }

        void SetParams()
        {
            computeShader.SetInt  ("_DimX",         dim);
            computeShader.SetInt  ("_DimY",         dim);
            computeShader.SetInt  ("_DimZ",         dim);
            computeShader.SetFloat("_CellSize",     cellSize);
            computeShader.SetFloat("_NoiseFreq",    1f / Mathf.Max(noiseScale, 0.01f));
            computeShader.SetFloat("_Lacunarity",   lacunarity);
            computeShader.SetFloat("_Persistence",  persistence);
            computeShader.SetInt  ("_Octaves",      octaves);
            computeShader.SetFloat("_OffsetX",      seed * 73.13f);
            computeShader.SetFloat("_OffsetY",      seed * 41.57f);
            computeShader.SetFloat("_OffsetZ",      seed * 137.71f);
            computeShader.SetFloat("_AnimTime",     Time.time * animSpeed);
            computeShader.SetFloat("_WarpStrength", warpStrength);
            computeShader.SetFloat("_VertBias",     vertBias);
        }

        // ── Mesh assembly — no MC math here, pure data unpacking ─────────────

        void UploadMesh(MCTriangle[] triData, int triCount)
        {
            int vertCount = triCount * 3;
            var verts   = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var colors  = new Color[vertCount];
            var indices = new int[vertCount];

            for (int i = 0; i < triCount; i++)
            {
                int b = i * 3;
                verts[b  ] = triData[i].a;  verts[b+1] = triData[i].b;  verts[b+2] = triData[i].c;
                normals[b] = triData[i].na; normals[b+1] = triData[i].nb; normals[b+2] = triData[i].nc;

                var col = new Color(triData[i].color.x, triData[i].color.y, triData[i].color.z);
                colors[b] = colors[b+1] = colors[b+2] = col;

                indices[b] = b; indices[b+1] = b+1; indices[b+2] = b+2;
            }

            _mesh.Clear();
            _mesh.SetVertices(verts);
            _mesh.SetNormals(normals);
            _mesh.SetColors(colors);
            _mesh.SetTriangles(indices, 0);
            _mesh.RecalculateBounds();
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        static Material MakeFallbackMaterial()
        {
            var s = Shader.Find("ProceduralLab/TerrainVertexColor")
                 ?? Shader.Find("Universal Render Pipeline/Lit");
            return new Material(s) { name = "GPUMC_Fallback" };
        }
    }
}
