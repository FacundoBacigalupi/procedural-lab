using UnityEngine;
using ProceduralLab.Noise;

namespace ProceduralLab.MarchingCubes
{
    // Builds a 3D float density field.
    // Negative density = solid (inside), positive = air (outside).
    // The surface is where density == isoLevel (default 0).
    // Convention matches Paul Bourke's tables: config bit set when value < isoLevel.
    public static class MCDensityGenerator
    {
        public static float[,,] Generate(MCSettings s)
        {
            int w = s.width + 1, h = s.height + 1, d = s.depth + 1;
            var field = new float[w, h, d];

            // One extra row/col so the marching cube grid covers the full volume.
            float[,] heightMap = NoiseGenerator.GenerateNoiseMap(w, d, s.surfaceNoise);

            float caveOff = new System.Random(s.caveSeed).Next(10000);

            for (int x = 0; x < w; x++)
            for (int z = 0; z < d; z++)
            {
                // Clamp surfaceY away from the chunk boundaries so no triangles are
                // generated at y=0 or y=height where the density field has no context.
                float surfaceY = Mathf.Clamp(
                    heightMap[x, z] * s.height * s.surfaceLevel,
                    2f, s.height - 2f);

                for (int y = 0; y < h; y++)
                {
                    // y - surfaceY: negative below surface (solid), positive above (air).
                    float density = y - surfaceY;

                    // Require at least 4 voxels of solid above so caves never reach the surface.
                    // n1*n2 created isolated small blobs → flying triangles.
                    // A single sample with y mixed in at two different rates creates
                    // connected tube-like passages instead of isolated pockets.
                    if (s.useCaves && y > 2 && y < surfaceY - 4)
                    {
                        float caveNoise = Mathf.PerlinNoise(
                            x / s.caveScale + caveOff + y * 0.17f,
                            z / s.caveScale + caveOff + y * 0.11f);

                        if (caveNoise < s.caveThreshold)
                        {
                            float t      = 1f - caveNoise / s.caveThreshold;
                            float target = s.isoLevel + Mathf.Abs(density - s.isoLevel) + 1f;
                            density      = Mathf.Lerp(density, target, t);
                        }
                    }

                    field[x, y, z] = density;
                }
            }

            return field;
        }
    }
}
