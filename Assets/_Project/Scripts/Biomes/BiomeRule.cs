using UnityEngine;

namespace ProceduralLab.Biomes
{
    // Conditions that must be met for a biome to match a given terrain sample.
    // All four values (height, temperature, humidity, slope) are normalized [0, 1].
    [System.Serializable]
    public class BiomeRule
    {
        [Range(0f, 1f)] public float minHeight      = 0f;
        [Range(0f, 1f)] public float maxHeight      = 1f;
        [Range(0f, 1f)] public float minTemperature = 0f;
        [Range(0f, 1f)] public float maxTemperature = 1f;
        [Range(0f, 1f)] public float minHumidity    = 0f;
        [Range(0f, 1f)] public float maxHumidity    = 1f;
        [Range(0f, 1f)] public float minSlope       = 0f;
        [Range(0f, 1f)] public float maxSlope       = 1f;

        public bool Matches(float height, float temperature, float humidity, float slope)
        {
            return height      >= minHeight      && height      <= maxHeight
                && temperature >= minTemperature && temperature <= maxTemperature
                && humidity    >= minHumidity    && humidity    <= maxHumidity
                && slope       >= minSlope       && slope       <= maxSlope;
        }

        // Returns how strongly this biome matches, 0-1, with smooth ramps of width
        // `blend` around each boundary. Boundaries at 0 or 1 are treated as open
        // (no ramp), so unconstrained dimensions always contribute full strength.
        public float Strength(float height, float temperature, float humidity, float slope, float blend)
        {
            return Dim(height,      minHeight,      maxHeight,      blend)
                 * Dim(temperature, minTemperature, maxTemperature, blend)
                 * Dim(humidity,    minHumidity,    maxHumidity,    blend)
                 * Dim(slope,       minSlope,       maxSlope,       blend);
        }

        private static float Dim(float v, float lo, float hi, float b)
        {
            float lower = (lo > 0f) ? Smoothstep(lo - b, lo + b, v) : 1f;
            float upper = (hi < 1f) ? Smoothstep(hi + b, hi - b, v) : 1f;
            return lower * upper;
        }

        // HLSL-style smoothstep: returns 0 when x <= edge0, 1 when x >= edge1.
        // Works with reversed edges (edge0 > edge1) for upper-bound checks.
        private static float Smoothstep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
