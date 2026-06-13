using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProceduralLab.Terrain
{
    // GPU Density Field → CPU Marching Cubes
    //
    // Pipeline:
    //   GPU  GPUDensityField.compute::GenerateDensity
    //          → RWStructuredBuffer<float> (flat 3-D array, density > 0 = solid)
    //   CPU  MarchingCubes() extracts the isosurface (density = 0)
    //          with smooth normals from the density gradient
    //   GPU  Unity uploads the result to a Mesh and renders it
    //
    // Domain warping (_WarpStrength > 0) distorts the noise space with a
    // second noise pass, producing organic cave-like overhangs rather than
    // a smooth terrain hill.
    [AddComponentMenu("ProceduralLab/GPU Density Field Controller")]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class GPUDensityController : MonoBehaviour
    {
        [Header("Compute")]
        [SerializeField] ComputeShader computeShader;
        [SerializeField] Material      surfaceMaterial;

        [Header("Volume")]
        [Tooltip("Voxels per axis.  Total voxels = Dim^3.  Keep ≤ 64 for real-time.")]
        [Range(8, 64)]
        [SerializeField] int   dim          = 32;
        [Tooltip("World-space size of one voxel.")]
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
        [Tooltip("Strength of domain warp (0 = smooth FBM, 1+ = organic folds).")]
        [Range(0f, 2f)]
        [SerializeField] float warpStrength = 0.4f;

        [Header("Animation")]
        [Range(0f, 4f)]
        [SerializeField] float animSpeed    = 0f;

        // ── Runtime ───────────────────────────────────────────────────────────
        MeshFilter   _filter;
        MeshRenderer _renderer;
        Mesh         _mesh;

        ComputeBuffer _densityBuf;
        int           _kernelGen;
        int           _builtDim = -1;
        float[]       _density;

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
                Debug.LogError("[GPUDensity] Assign GPUDensityField.compute.", this);
                enabled = false;
                return;
            }

            _renderer.sharedMaterial = surfaceMaterial != null
                ? surfaceMaterial
                : MakeFallbackMaterial();

            _kernelGen = computeShader.FindKernel("GenerateDensity");

            EnsureBuffer();
            Generate();
        }

        void Update()
        {
            if (animSpeed > 0.001f) { Generate(); return; }

            string snap = $"{dim}|{cellSize}|{noiseScale}|{octaves}|{lacunarity:F3}|{persistence:F3}|{seed}|{vertBias:F2}|{warpStrength:F2}";
            if (snap == _snapshot) return;
            _snapshot = snap;
            EnsureBuffer();
            Generate();
        }

        [ContextMenu("Regenerate")]
        public void Regenerate() { EnsureBuffer(); Generate(); }

        void OnDestroy()
        {
            _densityBuf?.Release();
            if (_mesh != null) Destroy(_mesh);
        }

        // ── Buffer management ─────────────────────────────────────────────────

        void EnsureBuffer()
        {
            if (_builtDim == dim) return;
            _builtDim = dim;

            _densityBuf?.Release();
            _densityBuf = new ComputeBuffer(dim * dim * dim, sizeof(float));
            _density    = new float[dim * dim * dim];

            if (_mesh != null) Destroy(_mesh);
            _mesh = new Mesh { name = "GPUDensity" };
            if (dim > 40) _mesh.indexFormat = IndexFormat.UInt32;  // 64^3 may exceed 65k verts
            _filter.sharedMesh = _mesh;
        }

        // ── Generate: GPU dispatch → CPU readback → CPU MC → Mesh ─────────────

        void Generate()
        {
            DispatchDensity();
            _densityBuf.GetData(_density);
            MarchingCubes();
        }

        void DispatchDensity()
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

            computeShader.SetBuffer(_kernelGen, "_DensityBuf", _densityBuf);

            int g = Mathf.CeilToInt(dim / 4f);
            computeShader.Dispatch(_kernelGen, g, g, g);
        }

        // ── CPU Marching Cubes ────────────────────────────────────────────────
        //
        // Uses the standard Lorensen & Cline tables from MarchingCubesTables.
        // Smooth normals are approximated from the density gradient (finite
        // differences on the flat buffer) rather than per-face cross products,
        // giving a smooth appearance without a separate normal-smoothing pass.

        readonly List<Vector3> _verts   = new(4096);
        readonly List<Vector3> _normals = new(4096);
        readonly List<Color>   _colors  = new(4096);
        readonly List<int>     _tris    = new(8192);

        void MarchingCubes()
        {
            _verts.Clear(); _normals.Clear(); _colors.Clear(); _tris.Clear();

            int d = dim;
            for (int z = 0; z < d - 1; z++)
            for (int y = 0; y < d - 1; y++)
            for (int x = 0; x < d - 1; x++)
                ProcessVoxel(x, y, z);

            _mesh.Clear();
            _mesh.SetVertices(_verts);
            _mesh.SetNormals(_normals);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_tris, 0);
            _mesh.RecalculateBounds();
        }

        void ProcessVoxel(int x, int y, int z)
        {
            // Sample density at each of the 8 cube corners.
            float[] c = new float[8];
            for (int i = 0; i < 8; i++)
            {
                int cx = x + MarchingCubesTables.CornerOffset[i, 0];
                int cy = y + MarchingCubesTables.CornerOffset[i, 1];
                int cz = z + MarchingCubesTables.CornerOffset[i, 2];
                c[i] = D(cx, cy, cz);
            }

            // Build the case index: bit i set if corner i is solid (density > 0).
            int caseIdx = 0;
            for (int i = 0; i < 8; i++)
                if (c[i] > 0f) caseIdx |= (1 << i);

            int edgeMask = MarchingCubesTables.EdgeTable[caseIdx];
            if (edgeMask == 0) return;

            // Interpolate a vertex on each intersected edge.
            Vector3[] edgeVerts  = new Vector3[12];
            Vector3[] edgeNorms  = new Vector3[12];
            for (int e = 0; e < 12; e++)
            {
                if ((edgeMask & (1 << e)) == 0) continue;

                int a = MarchingCubesTables.EdgePairs[e, 0];
                int b = MarchingCubesTables.EdgePairs[e, 1];

                int ax = x + MarchingCubesTables.CornerOffset[a, 0];
                int ay = y + MarchingCubesTables.CornerOffset[a, 1];
                int az = z + MarchingCubesTables.CornerOffset[a, 2];
                int bx = x + MarchingCubesTables.CornerOffset[b, 0];
                int by = y + MarchingCubesTables.CornerOffset[b, 1];
                int bz = z + MarchingCubesTables.CornerOffset[b, 2];

                float da = c[a], db = c[b];
                float t  = Mathf.Abs(da) < 1e-6f && Mathf.Abs(db) < 1e-6f
                         ? 0.5f : da / (da - db);
                t = Mathf.Clamp01(t);

                edgeVerts[e] = Vector3.Lerp(
                    new Vector3(ax, ay, az) * cellSize,
                    new Vector3(bx, by, bz) * cellSize, t);

                // Smooth normal: gradient of density field via finite differences.
                edgeNorms[e] = -Gradient(
                    Mathf.RoundToInt(Mathf.Lerp(ax, bx, t)),
                    Mathf.RoundToInt(Mathf.Lerp(ay, by, t)),
                    Mathf.RoundToInt(Mathf.Lerp(az, bz, t)));
            }

            // Emit triangles from the tri table.
            for (int t = 0; MarchingCubesTables.TriTable[caseIdx, t] != -1; t += 3)
            {
                int e0 = MarchingCubesTables.TriTable[caseIdx, t    ];
                int e1 = MarchingCubesTables.TriTable[caseIdx, t + 1];
                int e2 = MarchingCubesTables.TriTable[caseIdx, t + 2];

                int base_ = _verts.Count;
                _verts.Add(edgeVerts[e0]); _verts.Add(edgeVerts[e1]); _verts.Add(edgeVerts[e2]);
                _normals.Add(edgeNorms[e0]); _normals.Add(edgeNorms[e1]); _normals.Add(edgeNorms[e2]);

                // Height-based biome color (Y in voxel space normalised to [0,1]).
                float yt = edgeVerts[e0].y / ((dim - 1) * cellSize);
                Color col = HeightColor(yt);
                _colors.Add(col); _colors.Add(col); _colors.Add(col);

                _tris.Add(base_); _tris.Add(base_ + 2); _tris.Add(base_ + 1);
            }
        }

        // Density at voxel (x,y,z), clamped to volume boundary.
        float D(int x, int y, int z)
        {
            x = Mathf.Clamp(x, 0, dim - 1);
            y = Mathf.Clamp(y, 0, dim - 1);
            z = Mathf.Clamp(z, 0, dim - 1);
            return _density[x + y * dim + z * dim * dim];
        }

        // Density gradient via central differences — used for smooth normals.
        Vector3 Gradient(int x, int y, int z)
        {
            float gx = D(x + 1, y, z) - D(x - 1, y, z);
            float gy = D(x, y + 1, z) - D(x, y - 1, z);
            float gz = D(x, y, z + 1) - D(x, y, z - 1);
            var   v  = new Vector3(gx, gy, gz);
            return v.sqrMagnitude > 1e-10f ? v.normalized : Vector3.up;
        }

        static Color HeightColor(float t)
        {
            if (t < 0.10f) return new Color(0.05f, 0.15f, 0.45f);
            if (t < 0.18f) return new Color(0.15f, 0.35f, 0.65f);
            if (t < 0.25f) return new Color(0.85f, 0.80f, 0.55f);
            if (t < 0.55f) return new Color(0.30f, 0.60f, 0.20f);
            if (t < 0.75f) return new Color(0.50f, 0.40f, 0.30f);
            return new Color(0.90f, 0.92f, 0.95f);
        }

        static Material MakeFallbackMaterial()
        {
            var s = Shader.Find("ProceduralLab/TerrainVertexColor")
                 ?? Shader.Find("Universal Render Pipeline/Lit");
            return new Material(s) { name = "GPUDensity_Fallback" };
        }
    }
}
