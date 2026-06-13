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

        [Header("Noise")]
        public NoiseSettings noiseSettings = new NoiseSettings();
    }
}
