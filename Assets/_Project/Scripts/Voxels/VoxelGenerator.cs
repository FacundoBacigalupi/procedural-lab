using UnityEngine;
using ProceduralLab.Noise;

namespace ProceduralLab.Voxels
{
    // Fills a 3D bool array: true = solid voxel, false = air.
    // Uses a 2D heightmap for the surface and two multiplied Perlin samples for caves.
    public static class VoxelGenerator
    {
        public static bool[,,] Generate(VoxelSettings s)
        {
            var map = new bool[s.width, s.height, s.depth];

            // 2D heightmap drives the terrain surface.
            float[,] heightMap = NoiseGenerator.GenerateNoiseMap(s.width, s.depth, s.surfaceNoise);

            // Offset shifts Perlin samples to a unique region per seed.
            float caveOff = new System.Random(s.caveSeed).Next(10000);

            for (int x = 0; x < s.width; x++)
            {
                for (int z = 0; z < s.depth; z++)
                {
                    // Convert normalised noise [0,1] to a surface Y index.
                    int surfaceY = Mathf.Clamp(
                        Mathf.RoundToInt(heightMap[x, z] * s.height * s.surfaceLevel),
                        1, s.height - 1);

                    for (int y = 0; y < s.height; y++)
                    {
                        if (y > surfaceY) continue; // above surface → air

                        // Carve caves below the surface (skip bottom 2 rows so nothing floats).
                        if (s.useCaves && y > 1 && y < surfaceY - 1)
                        {
                            // Approximate 3D cave noise using two 2D Perlin slices.
                            // Multiplying them produces blob-like voids: low only where both are low.
                            float n1 = Mathf.PerlinNoise(x / s.caveScale + caveOff,
                                                          y / s.caveScale + caveOff);
                            float n2 = Mathf.PerlinNoise(y / s.caveScale + caveOff + 31.41f,
                                                          z / s.caveScale + caveOff);
                            if (n1 * n2 < s.caveThreshold) continue; // carved → stays false
                        }

                        map[x, y, z] = true;
                    }
                }
            }

            return map;
        }
    }
}
