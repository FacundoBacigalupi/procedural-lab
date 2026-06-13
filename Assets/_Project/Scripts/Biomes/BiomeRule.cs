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
    }
}
