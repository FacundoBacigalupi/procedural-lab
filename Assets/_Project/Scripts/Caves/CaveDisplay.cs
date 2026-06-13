using UnityEngine;

namespace ProceduralLab.Caves
{
    // Attach to a Quad. Displays a cellular-automata cave map as a texture.
    [RequireComponent(typeof(MeshRenderer))]
    public class CaveDisplay : MonoBehaviour
    {
        [SerializeField] private CaveSettings settings = new CaveSettings();

        [Header("Colors")]
        [SerializeField] private Color wallColor  = Color.black;
        [SerializeField] private Color floorColor = Color.white;

        [Header("Auto Regenerate")]
        [Tooltip("Regenerate automatically whenever a setting changes in the Inspector.")]
        [SerializeField] private bool autoRegenerate = true;

        private MeshRenderer _renderer;
        private Texture2D    _texture;
        private string       _settingsSnapshot;

        private void Start()
        {
            _renderer = GetComponent<MeshRenderer>();
            EnsureMaterial();
            Generate();
        }

        private void Update()
        {
            if (!autoRegenerate) return;
            string snapshot = JsonUtility.ToJson(settings) + wallColor + floorColor;
            if (snapshot != _settingsSnapshot)
            {
                _settingsSnapshot = snapshot;
                Generate();
            }
        }

        [ContextMenu("Generate")]
        public void Generate()
        {
            if (_renderer == null) _renderer = GetComponent<MeshRenderer>();
            EnsureMaterial();

            bool[,] map = CellularAutomataGenerator.GenerateMap(settings);
            _texture = MapToTexture(map, settings.width, settings.height);
            _renderer.sharedMaterial.mainTexture = _texture;

            _settingsSnapshot = JsonUtility.ToJson(settings) + wallColor + floorColor;
        }

        [ContextMenu("Random Seed")]
        public void RandomSeed()
        {
            settings.seed = Random.Range(0, int.MaxValue);
            Generate();
        }

        private Texture2D MapToTexture(bool[,] map, int w, int h)
        {
            var tex = new Texture2D(w, h)
            {
                filterMode = FilterMode.Point,
                wrapMode   = TextureWrapMode.Clamp
            };

            Color[] pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    pixels[y * w + x] = map[x, y] ? wallColor : floorColor;

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private void EnsureMaterial()
        {
            if (_renderer.sharedMaterial == null || _renderer.sharedMaterial.name != "Cave_Runtime")
            {
                var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"))
                {
                    name = "Cave_Runtime"
                };
                _renderer.sharedMaterial = mat;
            }
        }
    }
}
