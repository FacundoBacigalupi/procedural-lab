using UnityEngine;

namespace ProceduralLab.Terrain
{
    // Computes a normalized slope map from a heightmap.
    // Slope is derived from the steepest height difference among the 4 cardinal neighbors,
    // then normalized to [0, 1] across the whole map.
    public static class SlopeUtility
    {
        public static float[,] CalculateSlopeMap(float[,] heightMap, float heightMultiplier, float meshScale)
        {
            int w = heightMap.GetLength(0);
            int d = heightMap.GetLength(1);

            float[,] slopes = new float[w, d];
            float maxSlope = 0f;

            for (int z = 0; z < d; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    float h = heightMap[x, z] * heightMultiplier;

                    // Sample the four cardinal neighbors, clamping at the edges.
                    float left  = heightMap[Mathf.Max(x - 1, 0),     z] * heightMultiplier;
                    float right = heightMap[Mathf.Min(x + 1, w - 1), z] * heightMultiplier;
                    float down  = heightMap[x, Mathf.Max(z - 1, 0)]     * heightMultiplier;
                    float up    = heightMap[x, Mathf.Min(z + 1, d - 1)] * heightMultiplier;

                    // Steepest rise over run among the four directions.
                    float dx = (right - left) / (2f * meshScale);
                    float dz = (up    - down) / (2f * meshScale);
                    float slope = Mathf.Sqrt(dx * dx + dz * dz);

                    slopes[x, z] = slope;
                    if (slope > maxSlope) maxSlope = slope;
                }
            }

            // Normalize so the steepest point in the map is 1.0.
            if (maxSlope > 0f)
                for (int z = 0; z < d; z++)
                    for (int x = 0; x < w; x++)
                        slopes[x, z] /= maxSlope;

            return slopes;
        }
    }
}
