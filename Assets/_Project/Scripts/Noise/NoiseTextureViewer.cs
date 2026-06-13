using UnityEngine;

namespace ProceduralLab.Noise
{
    // Generates a noise texture and displays it on a quad in the scene.
    // Attach to a GameObject that has a MeshRenderer with any material.
    // Tweak settings in the Inspector and press Generate (or enable Auto Regenerate).
    public class NoiseTextureViewer : MonoBehaviour
    {
        [Header("Map Size")]
        [Range(16, 512)]
        [SerializeField] private int width  = 256;
        [Range(16, 512)]
        [SerializeField] private int height = 256;

        [Header("Noise")]
        [SerializeField] private NoiseSettings noiseSettings = new NoiseSettings();

        [Header("Options")]
        [SerializeField] private bool autoRegenerate = false;

        private MeshRenderer _renderer;
        private Texture2D    _texture;

        private void Awake()
        {
            _renderer = GetComponent<MeshRenderer>();
        }

        private void Start()
        {
            Generate();
        }

        private void Update()
        {
            if (autoRegenerate)
                Generate();
        }

        // Call this from the Inspector context menu or a UI button.
        [ContextMenu("Generate")]
        public void Generate()
        {
            float[,] map = NoiseGenerator.GenerateNoiseMap(width, height, noiseSettings);
            ApplyTexture(NoiseGenerator.NoiseMapToTexture(map));
        }

        // Assigns a fresh random seed and regenerates.
        [ContextMenu("Random Seed")]
        public void RandomSeed()
        {
            noiseSettings.seed = Random.Range(0, 100000);
            Generate();
        }

        private void ApplyTexture(Texture2D tex)
        {
            if (_texture != null)
                Destroy(_texture);

            _texture = tex;

            if (_renderer != null && _renderer.sharedMaterial != null)
                _renderer.material.mainTexture = _texture;
        }
    }
}
