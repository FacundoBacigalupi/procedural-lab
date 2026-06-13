using UnityEngine;

namespace ProceduralLab.Noise
{
    [System.Serializable]
    public class NoiseSettings
    {
        [Tooltip("Seed used to offset the noise sample position. Same seed = same result.")]
        public int seed = 0;

        // Scale controls how zoomed-in the noise appears.
        // Large scale = zoomed out (big smooth features).
        // Small scale = zoomed in (fine detail).
        [Range(1f, 500f)]
        public float scale = 50f;

        // Octaves stack multiple layers of noise on top of each other.
        // Each octave adds smaller, finer detail to the result.
        [Range(1, 8)]
        public int octaves = 4;

        // Persistence controls how much each octave contributes to the total.
        // 0.5 means each octave has half the amplitude of the previous one.
        [Range(0f, 1f)]
        public float persistence = 0.5f;

        // Lacunarity controls the frequency multiplier between octaves.
        // 2.0 means each octave samples the noise at twice the frequency.
        [Range(1f, 4f)]
        public float lacunarity = 2f;

        public Vector2 offset = Vector2.zero;

        [Header("Domain Warping")]
        [Tooltip("Warp sample coordinates using a secondary FBM pass — produces organic, river-like shapes.")]
        public bool enableWarp = false;
        [Tooltip("How strongly the warp displaces the sample position (world units).")]
        [Range(0f, 4f)] public float warpStrength = 1f;
        [Tooltip("Octaves used for the warp FBM. More = finer warp detail, but 2x cost per extra octave.")]
        [Range(1, 4)] public int warpOctaves = 2;
    }
}
