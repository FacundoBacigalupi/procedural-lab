using UnityEngine;
using ProceduralLab.Noise;

namespace ProceduralLab.Terrain
{
    [System.Serializable]
    public class TerrainSettings
    {
        [Header("Map Size")]
        [Tooltip("Number of quads per side. Vertices = (size+1)^2. Keep <= 256 for smooth performance.")]
        [Range(2, 256)]
        public int width = 128;
        [Range(2, 256)]
        public int depth = 128;

        [Header("Height")]
        [Tooltip("World-space distance between vertices on the XZ plane.")]
        [Range(0.1f, 10f)]
        public float meshScale = 1f;

        [Tooltip("Multiplies the normalized noise value to set peak elevation.")]
        [Range(1f, 100f)]
        public float heightMultiplier = 8f;

        [Header("Water")]
        [Tooltip("Normalized height [0,1] at which the water plane sits.")]
        [Range(0f, 1f)]
        public float waterLevel = 0.4f;

        [Header("Island Falloff")]
        [Tooltip("Pull terrain edges to zero to create an island surrounded by water.")]
        public bool  enableFalloff = false;
        [Tooltip("Normalized distance from center where falloff begins (0=center, 1=edge).")]
        [Range(0f, 0.9f)] public float falloffStart = 0.40f;
        [Tooltip("Normalized distance where terrain reaches zero.")]
        [Range(0.1f, 1.5f)] public float falloffEnd = 0.90f;
        [Tooltip("Square falloff produces a rectangular island; radial produces a circular one.")]
        public bool  squareFalloff = false;

        [Header("Noise")]
        public NoiseSettings noiseSettings = new NoiseSettings();
    }
}
