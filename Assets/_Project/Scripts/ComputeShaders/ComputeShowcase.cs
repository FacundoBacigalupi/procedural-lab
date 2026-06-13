using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace ProceduralLab.ComputeShaders
{
    // Phase 10 — Compute Shaders showcase.
    //
    // Demonstrates two GPU compute patterns side by side:
    //
    //   LEFT  — Noise Texture
    //     A RWTexture2D is written by NoiseCompute.compute (one dispatch,
    //     (W/8) × (H/8) × 1 thread groups, each thread = one texel).
    //     Result shown on a flat plane via a material's main texture.
    //
    //   RIGHT — Particle Simulation
    //     A RWStructuredBuffer<GPUParticle> is initialised by CSInit, then
    //     updated every frame by CSUpdate (ceil(count/64) groups, 64 threads
    //     each = one particle per thread).
    //     After dispatch, GetData copies results to CPU so DrawMeshInstanced
    //     can render a sphere per particle — no extra rendering shader needed.
    //
    // autoRegenerate recreates both demos when any setting changes in the Inspector.
    [AddComponentMenu("ProceduralLab/Compute Showcase")]
    public class ComputeShowcase : MonoBehaviour
    {
        // ── Struct must match GPUParticle in ParticleCompute.compute exactly ──
        [StructLayout(LayoutKind.Sequential)]
        struct GPUParticle
        {
            public Vector3 position; // 12 bytes, offset 0
            public float   life;     //  4 bytes, offset 12
            public Vector3 velocity; // 12 bytes, offset 16
            public float   maxLife;  //  4 bytes, offset 28
            public Vector4 color;    // 16 bytes, offset 32
        }                            // total 48 bytes → stride passed to ComputeBuffer

        // ──────────────────────────────────────────────────────────────────────
        // Settings
        // ──────────────────────────────────────────────────────────────────────

        [Serializable]
        public class ShowcaseSettings
        {
            [Header("Noise Texture")]
            [Range(64, 512)]  public int   noiseResolution = 256;
            [Range(1f, 20f)]  public float noiseScale      = 4f;
            [Range(1, 8)]     public int   noiseOctaves    = 6;
            [Range(0f, 1f)]   public float noisePersistence= 0.5f;
            [Range(1f, 4f)]   public float noiseLacunarity = 2f;
            public int noiseSeed = 0;

            [Header("Particles")]
            [Tooltip("Must be a multiple of 64 (one thread-group row).")]
            [Range(64, 1024)] public int   particleCount      = 512;
            [Range(0.5f, 8f)] public float spawnRadius        = 3f;
            [Range(0f, 20f)]  public float attractorStrength  = 8f;
            [Range(0.5f, 5f)] public float attractorRadius    = 2f;
            [Range(0.2f, 3f)] public float attractorSpeed     = 1f;
            [Range(0.90f, 1f)]public float damping            = 0.97f;
            [Range(2f, 15f)]  public float maxLife            = 6f;
            [Range(0.02f, 0.4f)] public float particleSize   = 0.12f;
            public int particleSeed = 0;
            public Color primaryColor   = new Color(0.30f, 0.60f, 1.00f);
            public Color secondaryColor = new Color(1.00f, 0.40f, 0.10f);
        }

        [SerializeField] private ShowcaseSettings settings = new ShowcaseSettings();

        [Header("Compute Shaders (assign in Inspector)")]
        [SerializeField] private ComputeShader noiseCompute;
        [SerializeField] private ComputeShader particleCompute;

        [Header("Auto Regenerate")]
        [SerializeField] private bool autoRegenerate = true;

        // ──────────────────────────────────────────────────────────────────────
        // Runtime state
        // ──────────────────────────────────────────────────────────────────────

        private string        _settingsSnapshot;

        // Noise demo
        private RenderTexture _noiseTex;
        private Material      _noiseMaterial;

        // Particle demo
        private ComputeBuffer  _particleBuffer;
        private GPUParticle[]  _particleCPU;
        private Matrix4x4[]    _particleMatrices;
        private Vector4[]      _particleColors;
        private Mesh           _particleMesh;
        private Material       _particleMaterial;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private MaterialPropertyBlock _mpb;

        // Particle offset in world space (right side of the demo).
        private static readonly Vector3 ParticleOffset = new Vector3(14f, 0f, 0f);

        // ──────────────────────────────────────────────────────────────────────
        // MonoBehaviour
        // ──────────────────────────────────────────────────────────────────────

        private void Start() => CreateScene();

        private void Update()
        {
            if (autoRegenerate)
            {
                string snap = JsonUtility.ToJson(settings);
                if (snap != _settingsSnapshot) { _settingsSnapshot = snap; CreateScene(); return; }
            }

            StepParticles();
            DrawParticles();
        }

        private void OnDestroy() => ReleaseBuffers();

        // ──────────────────────────────────────────────────────────────────────
        // Scene creation
        // ──────────────────────────────────────────────────────────────────────

        [ContextMenu("Regenerate")]
        public void CreateScene()
        {
            ReleaseBuffers();

            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                if (Application.isPlaying) Destroy(transform.GetChild(i).gameObject);
                else                       DestroyImmediate(transform.GetChild(i).gameObject);
            }

            SetupNoiseDemo();
            SetupParticleDemo();

            _settingsSnapshot = JsonUtility.ToJson(settings);
        }

        // ──────────────────────────────────────────────────────────────────────
        // Noise Texture Demo
        // ──────────────────────────────────────────────────────────────────────

        private void SetupNoiseDemo()
        {
            int res = settings.noiseResolution;

            // RenderTexture that the compute shader writes into.
            _noiseTex = new RenderTexture(res, res, 0, RenderTextureFormat.ARGB32)
            {
                enableRandomWrite = true,
                filterMode = FilterMode.Bilinear,
                name       = "NoiseRT"
            };
            _noiseTex.Create();

            DispatchNoise();

            // Plane to display the texture — positioned on the left side.
            var go = GameObject.CreatePrimitive(PrimitiveType.Plane);
            go.name = "Noise Texture Plane";
            go.transform.SetParent(transform);
            go.transform.localPosition = new Vector3(-8f, 0f, 0f);
            go.transform.localScale    = new Vector3(1f, 1f, 1f);

            var mr     = go.GetComponent<MeshRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Unlit")
                      ?? Shader.Find("Unlit/Texture");
            _noiseMaterial = new Material(shader) { name = "NoiseTex_Runtime" };
            _noiseMaterial.mainTexture = _noiseTex;
            mr.sharedMaterial = _noiseMaterial;
        }

        private void DispatchNoise()
        {
            if (noiseCompute == null || _noiseTex == null) return;

            int kernel = noiseCompute.FindKernel("CSNoise");
            noiseCompute.SetTexture(kernel, "_Result",       _noiseTex);
            noiseCompute.SetInt   ("_Width",                 settings.noiseResolution);
            noiseCompute.SetInt   ("_Height",                settings.noiseResolution);
            noiseCompute.SetFloat ("_Scale",                 settings.noiseScale);
            noiseCompute.SetInt   ("_Octaves",               settings.noiseOctaves);
            noiseCompute.SetFloat ("_Persistence",           settings.noisePersistence);
            noiseCompute.SetFloat ("_Lacunarity",            settings.noiseLacunarity);
            noiseCompute.SetInt   ("_Seed",                  settings.noiseSeed);

            // Each thread group covers 8×8 texels; dispatch enough groups to cover the texture.
            int groups = Mathf.CeilToInt(settings.noiseResolution / 8f);
            noiseCompute.Dispatch(kernel, groups, groups, 1);
        }

        // ──────────────────────────────────────────────────────────────────────
        // Particle Demo
        // ──────────────────────────────────────────────────────────────────────

        private void SetupParticleDemo()
        {
            if (particleCompute == null) return;

            int count = settings.particleCount;

            // GPU-resident buffer — stride must match the C# struct size (48 bytes).
            _particleBuffer   = new ComputeBuffer(count, 48);
            _particleCPU      = new GPUParticle[count];
            _particleMatrices = new Matrix4x4[count];
            _particleColors   = new Vector4[count];
            _mpb              = new MaterialPropertyBlock();

            // Dispatch CSInit to fill the buffer with random initial state.
            int initKernel = particleCompute.FindKernel("CSInit");
            particleCompute.SetBuffer(initKernel, "_Particles",     _particleBuffer);
            particleCompute.SetInt   ("_ParticleCount",             count);
            particleCompute.SetInt   ("_Seed",                      settings.particleSeed);
            particleCompute.SetFloat ("_SpawnRadius",               settings.spawnRadius);
            particleCompute.SetFloat ("_MaxLife",                   settings.maxLife);
            particleCompute.SetVector("_PrimaryColor",   settings.primaryColor);
            particleCompute.SetVector("_SecondaryColor", settings.secondaryColor);
            particleCompute.Dispatch(initKernel, Mathf.CeilToInt(count / 64f), 1, 1);

            // Sphere mesh for rendering particles (small, looks the same from all angles).
            var temp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _particleMesh = temp.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) Destroy(temp); else DestroyImmediate(temp);

            var shader = Shader.Find("Universal Render Pipeline/Lit")
                      ?? Shader.Find("Standard");
            _particleMaterial = new Material(shader) { name = "Particle_Runtime" };
            _particleMaterial.enableInstancing = true;
            _particleMaterial.SetFloat("_Metallic",   0f);
            _particleMaterial.SetFloat("_Smoothness", 0.6f);
        }

        // ──────────────────────────────────────────────────────────────────────
        // Per-frame particle update and draw
        // ──────────────────────────────────────────────────────────────────────

        private void StepParticles()
        {
            if (particleCompute == null || _particleBuffer == null) return;

            int updateKernel = particleCompute.FindKernel("CSUpdate");
            particleCompute.SetBuffer(updateKernel, "_Particles",        _particleBuffer);
            particleCompute.SetInt   ("_ParticleCount",                  settings.particleCount);
            particleCompute.SetFloat ("_DeltaTime",                      Time.deltaTime);
            particleCompute.SetFloat ("_Time",                           Time.time);
            particleCompute.SetFloat ("_AttractorStrength",              settings.attractorStrength);
            particleCompute.SetFloat ("_AttractorRadius",                settings.attractorRadius);
            particleCompute.SetFloat ("_AttractorSpeed",                 settings.attractorSpeed);
            particleCompute.SetFloat ("_Damping",                        settings.damping);
            particleCompute.SetFloat ("_MaxLife",                        settings.maxLife);
            particleCompute.SetFloat ("_SpawnRadius",                    settings.spawnRadius);
            particleCompute.SetVector("_PrimaryColor",   settings.primaryColor);
            particleCompute.SetVector("_SecondaryColor", settings.secondaryColor);
            particleCompute.Dispatch(updateKernel, Mathf.CeilToInt(settings.particleCount / 64f), 1, 1);

            // Read back positions so the CPU can build instance transforms.
            // GetData is a GPU→CPU sync point — acceptable for a learning demo,
            // but in production you'd keep everything on the GPU via DrawProceduralIndirect.
            _particleBuffer.GetData(_particleCPU);
        }

        private void DrawParticles()
        {
            if (_particleMesh == null || _particleMaterial == null) return;

            int count = settings.particleCount;
            float size = settings.particleSize;

            for (int i = 0; i < count; i++)
            {
                ref GPUParticle p = ref _particleCPU[i];
                // Scale by life fraction so particles shrink as they age.
                float s = size * p.color.w; // alpha = life/maxLife
                _particleMatrices[i] = Matrix4x4.TRS(
                    p.position + ParticleOffset,
                    Quaternion.identity,
                    new Vector3(s, s, s));
                _particleColors[i] = new Vector4(p.color.x, p.color.y, p.color.z, 1f);
            }

            // Per-instance colour via MaterialPropertyBlock.
            _mpb.SetVectorArray(BaseColor, _particleColors);
            Graphics.DrawMeshInstanced(
                _particleMesh, 0, _particleMaterial,
                _particleMatrices, count, _mpb);
        }

        // ──────────────────────────────────────────────────────────────────────

        private void ReleaseBuffers()
        {
            _particleBuffer?.Release();
            _particleBuffer = null;

            if (_noiseTex != null)
            {
                _noiseTex.Release();
                Destroy(_noiseTex);
                _noiseTex = null;
            }
            if (_noiseMaterial != null)   { Destroy(_noiseMaterial);   _noiseMaterial   = null; }
            if (_particleMaterial != null) { Destroy(_particleMaterial); _particleMaterial = null; }
        }

        private void OnGUI()
        {
            GUI.Label(new Rect(10, 10, 500, 22), "Phase 10 — Compute Shaders  |  Left: GPU Noise Texture  |  Right: GPU Particle Simulation");
        }
    }
}
