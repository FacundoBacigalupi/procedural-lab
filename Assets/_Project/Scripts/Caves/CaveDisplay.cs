using UnityEngine;

namespace ProceduralLab.Caves
{
    // Attach to a Quad. Displays a cellular-automata cave map as a texture.
    // Green marker = start (leftmost floor cell in the main region).
    // Red   marker = exit  (rightmost floor cell in the main region).
    [RequireComponent(typeof(MeshRenderer))]
    public class CaveDisplay : MonoBehaviour
    {
        [SerializeField] private CaveSettings settings = new CaveSettings();

        [Header("Colors")]
        [SerializeField] private Color wallColor  = Color.black;
        [SerializeField] private Color floorColor = Color.white;
        [SerializeField] private Color startColor = Color.green;
        [SerializeField] private Color exitColor  = Color.red;

        [Header("Marker")]
        [Tooltip("Radius in pixels of the start / exit markers drawn on the texture.")]
        [Range(1, 10)]
        [SerializeField] private int markerRadius = 3;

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

            CaveResult result = CellularAutomataGenerator.GenerateConnected(settings);

            _texture = MapToTexture(result.map, settings.width, settings.height);
            DrawMarker(_texture, result.start, startColor);
            DrawMarker(_texture, result.exit,  exitColor);
            _texture.Apply();

            _renderer.sharedMaterial.mainTexture = _texture;
            _settingsSnapshot = JsonUtility.ToJson(settings) + wallColor + floorColor;
        }

        [ContextMenu("Random Seed")]
        public void RandomSeed()
        {
            settings.seed = Random.Range(0, int.MaxValue);
            Generate();
        }

        // ── Helpers ───────────────────────────────────────────────────────────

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
            // Apply is called after markers are drawn.
            return tex;
        }

        private void DrawMarker(Texture2D tex, Vector2Int center, Color color)
        {
            int w = tex.width, h = tex.height;
            for (int dy = -markerRadius; dy <= markerRadius; dy++)
                for (int dx = -markerRadius; dx <= markerRadius; dx++)
                {
                    if (dx * dx + dy * dy > markerRadius * markerRadius) continue;
                    int px = center.x + dx, py = center.y + dy;
                    if (px >= 0 && px < w && py >= 0 && py < h)
                        tex.SetPixel(px, py, color);
                }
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
