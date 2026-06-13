using UnityEngine;
using ProceduralLab.Noise;

namespace ProceduralLab.Terrain
{
    // Defines one type of object to scatter over the terrain.
    // Multiple layers can be stacked (trees, rocks, bushes, etc.).
    [System.Serializable]
    public class ScatterLayer
    {
        public string     label       = "Layer";
        public GameObject prefab;

        [Header("Noise Mask")]
        [Tooltip("Controls WHERE objects appear. Different seeds produce different clusters.")]
        public NoiseSettings noiseSettings = new NoiseSettings { scale = 80f, octaves = 2 };
        [Range(0f, 1f)]
        [Tooltip("Noise value above which an object can spawn. Higher = sparser patches.")]
        public float threshold = 0.55f;

        [Header("Placement")]
        [Tooltip("World-space distance between grid cells. Smaller = denser.")]
        public float gridSpacing = 2f;
        [Range(0f, 1f)]
        [Tooltip("Random offset within each cell. 0 = rigid grid, 1 = fully random.")]
        public float jitter = 0.7f;

        [Header("Height and Slope Filter")]
        [Range(0f, 1f)] public float minHeight = 0.35f;
        [Range(0f, 1f)] public float maxHeight = 0.80f;
        [Range(0f, 1f)]
        [Tooltip("Objects will not spawn on slopes steeper than this. 0 = flat only, 1 = any slope.")]
        public float maxSlope = 0.30f;

        [Header("Scale")]
        public Vector2 scaleRange = new Vector2(0.8f, 1.2f);
    }
}
