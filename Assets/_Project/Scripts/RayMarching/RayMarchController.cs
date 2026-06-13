using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProceduralLab.RayMarching
{
    // Ray Marching — walk-around SDF renderer.
    //
    // Creates a large enclosing sphere.  The camera lives inside it.
    // The RayMarch shader renders on the inner face, casting rays from
    // _WorldSpaceCameraPos through each world-space fragment — so flying
    // around gives a fully 3D experience.
    //
    // Tip: use "Position Camera" context menu to reset to the default view.
    [AddComponentMenu("ProceduralLab/Ray March Controller")]
    public class RayMarchController : MonoBehaviour
    {
        [Serializable]
        public class RayMarchSettings
        {
            [Tooltip("0=Sphere  1=Box  2=Torus  3=SmoothUnion  4=Subtraction  5=Intersection  6=Repetition  7=Mandelbulb  8=MengerSponge")]
            [Range(0, 8)]     public int   sceneMode   = 3;

            [Tooltip("GPU ray march iterations per pixel.")]
            [Range(8, 256)]   public int   maxSteps    = 128;

            [Range(0.0001f, 0.02f)] public float epsilon    = 0.001f;

            [Tooltip("Merge radius for Smooth Union (mode 3).")]
            [Range(0.1f, 3f)] public float smoothK     = 0.8f;

            [Range(0f, 3f)]   public float animSpeed   = 0.3f;
            [Range(0f, 0.3f)] public float fogDensity  = 0.03f;

            public Color primaryColor    = new Color(0.30f, 0.60f, 1.00f);
            public Color secondaryColor  = new Color(1.00f, 0.40f, 0.10f);
            public Color backgroundColor = new Color(0.04f, 0.04f, 0.12f);

            [Header("Fractal")]
            [Tooltip("Mandelbulb power (mode 7). 8 = classic, 2 = blob, 12 = spiky.")]
            [Range(2f, 12f)]  public float fractalPower = 8f;
            [Tooltip("Menger sponge iteration depth (mode 8). 3 = classic, 4-5 = very detailed.")]
            [Range(1f, 5f)]   public float fractalIter  = 3f;

            [Header("Volumetric Fog")]
            [Tooltip("Master strength. 0 = disabled (no GPU cost).")]
            [Range(0f, 1f)]   public float volFog       = 0f;
            [Tooltip("Ray-march steps through the density field. Higher = smoother but slower.")]
            [Range(4, 64)]    public int   volFogSteps  = 24;
            [Tooltip("Global density multiplier.")]
            [Range(0f, 10f)]  public float volFogDensity  = 1.5f;
            [Tooltip("World Y below which fog is densest (fog rises above this).")]
            [Range(-5f, 10f)] public float volFogHeight   = 0f;
            [Tooltip("How fast fog thins with altitude above the base height.")]
            [Range(0.01f, 5f)] public float volFogFalloff = 0.5f;
            [Tooltip("3-D noise frequency. Smaller = larger wisps.")]
            [Range(0.01f, 2f)] public float volFogScale  = 0.15f;
            [Tooltip("Color of the in-scattered fog light.")]
            public Color volFogColor = new Color(0.80f, 0.85f, 0.90f);
        }

        [SerializeField] private RayMarchSettings settings = new RayMarchSettings();

        [Header("Auto Regenerate")]
        [SerializeField] private bool autoRegenerate = true;

        private string   _settingsSnapshot;
        private Material _material;

        static readonly string[] s_modeNames =
        {
            "Sphere", "Box", "Torus",
            "Smooth Union", "Subtraction", "Intersection", "Repetition",
            "Mandelbulb", "Menger Sponge"
        };

        private void Start() => CreateScene();

        private void Update()
        {
            if (!autoRegenerate) return;
            string snap = JsonUtility.ToJson(settings);
            if (snap != _settingsSnapshot) { _settingsSnapshot = snap; CreateScene(); }
        }

        [ContextMenu("Regenerate")]
        public void CreateScene()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                if (Application.isPlaying) Destroy(transform.GetChild(i).gameObject);
                else                       DestroyImmediate(transform.GetChild(i).gameObject);
            }

            // Large sphere — camera stays inside, shader renders on the inner face.
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "RayMarch World";
            go.transform.SetParent(transform);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale    = Vector3.one * 800f;

            // No physics, no shadow casting — it's purely a visual volume.
            if (go.TryGetComponent<SphereCollider>(out var col))
            {
                if (Application.isPlaying) Destroy(col); else DestroyImmediate(col);
            }
            var mr = go.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows    = false;

            var shader = Shader.Find("ProceduralLab/RayMarch")
                      ?? Shader.Find("Universal Render Pipeline/Lit");
            _material = new Material(shader) { name = "RayMarch_Runtime" };
            ApplySettings();
            mr.sharedMaterial = _material;

            _settingsSnapshot = JsonUtility.ToJson(settings);
        }

        [ContextMenu("Next Scene Mode")]
        public void NextSceneMode()
        {
            settings.sceneMode = (settings.sceneMode + 1) % s_modeNames.Length;
            CreateScene();
        }

        // Resets the main camera to a clear view of the SDF scene.
        // The scene is centred at the world origin; this puts you 5 units away.
        [ContextMenu("Position Camera")]
        public void PositionCamera()
        {
            var cam = UnityEngine.Camera.main;
            if (cam == null) { Debug.LogWarning("No main camera found."); return; }
            cam.transform.position = new Vector3(0f, 2f, -5f);
            cam.transform.LookAt(Vector3.zero);
        }

        private void ApplySettings()
        {
            if (_material == null) return;
            _material.SetFloat("_SceneMode",       settings.sceneMode);
            _material.SetFloat("_MaxSteps",         settings.maxSteps);
            _material.SetFloat("_Epsilon",          settings.epsilon);
            _material.SetFloat("_SmoothK",          settings.smoothK);
            _material.SetFloat("_AnimSpeed",        settings.animSpeed);
            _material.SetFloat("_FogDensity",       settings.fogDensity);
            _material.SetColor("_PrimaryColor",     settings.primaryColor);
            _material.SetColor("_SecondaryColor",   settings.secondaryColor);
            _material.SetColor("_BackgroundColor",  settings.backgroundColor);
            _material.SetFloat("_FractalPower",     settings.fractalPower);
            _material.SetFloat("_FractalIter",      settings.fractalIter);
            _material.SetFloat("_VolFog",           settings.volFog);
            _material.SetFloat("_VolFogSteps",      settings.volFogSteps);
            _material.SetFloat("_VolFogDensity",    settings.volFogDensity);
            _material.SetFloat("_VolFogHeight",     settings.volFogHeight);
            _material.SetFloat("_VolFogFalloff",    settings.volFogFalloff);
            _material.SetFloat("_VolFogScale",      settings.volFogScale);
            _material.SetColor("_VolFogColor",      settings.volFogColor);
        }

        private void OnGUI()
        {
            int mode = Mathf.Clamp(settings.sceneMode, 0, s_modeNames.Length - 1);
            GUI.Label(new Rect(10, 10, 550, 22), $"Ray Marching  |  Mode {mode}: {s_modeNames[mode]}");
            GUI.Label(new Rect(10, 30, 700, 22), "0 Sphere · 1 Box · 2 Torus · 3 SmoothUnion · 4 Subtraction · 5 Intersection · 6 Repetition · 7 Mandelbulb · 8 MengerSponge");
        }
    }
}
