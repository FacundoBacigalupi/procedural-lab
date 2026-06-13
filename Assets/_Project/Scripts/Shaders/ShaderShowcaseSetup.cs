using System;
using UnityEngine;
using UnityEngine.Rendering;
using ProceduralLab.Noise;

namespace ProceduralLab.Shaders
{
    // Phase 8 – Procedural Shaders demo scene.
    // Creates three preview objects at runtime:
    //   1. Water plane  – ProceduralLab/ProceduralWater  (animated transparency + fresnel)
    //   2. Lava plane   – ProceduralLab/ProceduralLava   (animated emission + crust)
    //   3. Terrain mesh – ProceduralLab/TerrainBlend     (height+slope colour from world pos)
    //
    // Key difference from earlier phases:
    //   TerrainVertexColor bakes colours into vertex data on the CPU.
    //   TerrainBlend computes colours in the fragment shader from world position/normal,
    //   so ANY mesh looks correct without rebaking — purely shader-driven generation.
    [AddComponentMenu("ProceduralLab/Shader Showcase Setup")]
    public class ShaderShowcaseSetup : MonoBehaviour
    {
        [Serializable]
        public class ShowcaseSettings
        {
            [Range(4f, 15f)] public float spacing        = 8f;
            [Range(2f, 8f)]  public float planeScale     = 5f;
            [Range(8, 64)]   public int   terrainRes     = 32;
            [Range(1f, 20f)] public float terrainHeight  = 5f;
            public NoiseSettings terrainNoise = new NoiseSettings();
        }

        [SerializeField] private ShowcaseSettings settings = new ShowcaseSettings();

        [Header("Auto Regenerate")]
        [Tooltip("Recreate scene objects automatically when any setting changes.")]
        [SerializeField] private bool autoRegenerate = true;

        private string _settingsSnapshot;

        private void Start()
        {
            CreateScene();
        }

        private void Update()
        {
            if (!autoRegenerate) return;
            string snapshot = JsonUtility.ToJson(settings);
            if (snapshot != _settingsSnapshot) { _settingsSnapshot = snapshot; CreateScene(); }
        }

        [ContextMenu("Regenerate")]
        public void CreateScene()
        {
            // Destroy previous demo children.
            for (int i = transform.childCount - 1; i >= 0; i--)
                DestroyImmediate(transform.GetChild(i).gameObject);

            float s = settings.spacing;
            CreateWaterDemo(new Vector3(-s, 0, 0));
            CreateLavaDemo (new Vector3( 0, 0, 0));
            CreateTerrainBlendDemo(new Vector3( s, 0, 0));

            _settingsSnapshot = JsonUtility.ToJson(settings);
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // Demo builders
        // ──────────────────────────────────────────────────────────────────────────────

        private void CreateWaterDemo(Vector3 position)
        {
            var go = CreatePlane("Water Demo", position);
            var mr = go.GetComponent<MeshRenderer>();

            var shader = Shader.Find("ProceduralLab/ProceduralWater")
                      ?? Shader.Find("Universal Render Pipeline/Lit");
            mr.sharedMaterial = new Material(shader) { name = "Water_Runtime" };
        }

        private void CreateLavaDemo(Vector3 position)
        {
            var go = CreatePlane("Lava Demo", position);
            var mr = go.GetComponent<MeshRenderer>();

            var shader = Shader.Find("ProceduralLab/ProceduralLava")
                      ?? Shader.Find("Universal Render Pipeline/Lit");
            mr.sharedMaterial = new Material(shader) { name = "Lava_Runtime" };
        }

        private void CreateTerrainBlendDemo(Vector3 position)
        {
            var go     = new GameObject("TerrainBlend Demo");
            go.transform.SetParent(transform);
            go.transform.localPosition = position;

            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();

            mf.sharedMesh = BuildTerrainMesh();

            float heightMax = settings.terrainHeight;

            var shader = Shader.Find("ProceduralLab/TerrainBlend")
                      ?? Shader.Find("Universal Render Pipeline/Lit");
            var mat = new Material(shader) { name = "TerrainBlend_Runtime" };
            mat.SetFloat("_HeightMin", 0f);
            mat.SetFloat("_HeightMax", heightMax);
            mr.sharedMaterial = mat;
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // Mesh helpers
        // ──────────────────────────────────────────────────────────────────────────────

        private GameObject CreatePlane(string name, Vector3 localPosition)
        {
            // Unity's built-in Plane is 10×10 with 10×10 quads; scale it down.
            var go = GameObject.CreatePrimitive(PrimitiveType.Plane);
            go.name = name;
            go.transform.SetParent(transform);
            go.transform.localPosition = localPosition;

            float ps = settings.planeScale;
            go.transform.localScale = new Vector3(ps * 0.1f, 1f, ps * 0.1f);
            return go;
        }

        // Builds a heightmap mesh whose Y range spans [0, terrainHeight],
        // allowing the TerrainBlend shader to display all four biome bands.
        private Mesh BuildTerrainMesh()
        {
            int  res = settings.terrainRes;
            int  vRes = res + 1;
            float sz  = settings.planeScale;
            float h   = settings.terrainHeight;

            float[,] map = NoiseGenerator.GenerateNoiseMap(vRes, vRes, settings.terrainNoise);

            var verts  = new Vector3[vRes * vRes];
            var uv     = new Vector2[vRes * vRes];
            var tris   = new int[res * res * 6];

            for (int z = 0; z < vRes; z++)
            for (int x = 0; x < vRes; x++)
            {
                int i = z * vRes + x;
                verts[i] = new Vector3(
                    (x / (float)res - 0.5f) * sz,
                     map[x, z] * h,
                    (z / (float)res - 0.5f) * sz);
                uv[i] = new Vector2(x / (float)res, z / (float)res);
            }

            int t = 0;
            for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                int bl = z * vRes + x, br = bl + 1;
                int tl = bl + vRes,    tr = tl + 1;
                tris[t++] = bl; tris[t++] = tl; tris[t++] = tr;
                tris[t++] = bl; tris[t++] = tr; tris[t++] = br;
            }

            var mesh = new Mesh { name = "TerrainBlendMesh" };
            if (verts.Length > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void OnGUI()
        {
            float s = settings.spacing;
            // Approximate screen positions for labels (world → screen).
            DrawLabel("Water\n(ProceduralWater)", new Vector3(-s, settings.planeScale * 0.1f, 0));
            DrawLabel("Lava\n(ProceduralLava)",   new Vector3( 0, settings.planeScale * 0.1f, 0));
            DrawLabel("Terrain\n(TerrainBlend)",  new Vector3( s, settings.terrainHeight + 1f, 0));
        }

        private void DrawLabel(string text, Vector3 worldPos)
        {
            if (UnityEngine.Camera.main == null) return;
            Vector3 screen = UnityEngine.Camera.main.WorldToScreenPoint(worldPos + transform.position);
            if (screen.z < 0) return;
            var rect = new Rect(screen.x - 60, Screen.height - screen.y - 20, 120, 40);
            GUI.Label(rect, text);
        }
    }
}
