using UnityEngine;

namespace ProceduralLab.Terrain
{
    // Applies a radial or square falloff mask to a heightmap so terrain
    // drops to zero at the edges — creating an island surrounded by ocean.
    public static class FalloffGenerator
    {
        // Single-map terrain (Phases 2 & 3).
        // Coordinates are normalized: dist=0 at map center, dist=1 at the inscribed-circle edge.
        // start, end: falloff ramp in normalized distance units.
        public static void Apply(float[,] map, float start, float end, bool square)
        {
            int w = map.GetLength(0);
            int d = map.GetLength(1);

            for (int z = 0; z < d; z++)
            for (int x = 0; x < w; x++)
            {
                float nx   = (float)x / (w - 1);
                float nz   = (float)z / (d - 1);
                float dist = square
                    ? Mathf.Max(Mathf.Abs(nx - 0.5f), Mathf.Abs(nz - 0.5f)) * 2f
                    : Mathf.Sqrt((nx - 0.5f) * (nx - 0.5f) + (nz - 0.5f) * (nz - 0.5f)) * 2f;

                map[x, z] *= 1f - Mathf.SmoothStep(start, end, dist);
            }
        }

        // Chunked terrain variant.
        // Uses world-space distance from the world origin so the island shape is
        // consistent across all chunks regardless of which chunk is being generated.
        // chunkWorldOrigin: world-space XZ position of this chunk's (0,0) vertex.
        // islandRadius: world units from origin where falloff begins.
        // falloffWidth: world units over which terrain drops from full height to zero.
        public static void ApplyWorld(float[,] map, Vector2 chunkWorldOrigin, float meshScale,
                                       float islandRadius, float falloffWidth, bool square,
                                       Vector2 islandCenter = default)
        {
            int w = map.GetLength(0);
            int d = map.GetLength(1);
            float outer = islandRadius + falloffWidth;

            for (int z = 0; z < d; z++)
            for (int x = 0; x < w; x++)
            {
                float wx   = chunkWorldOrigin.x + x * meshScale - islandCenter.x;
                float wz   = chunkWorldOrigin.y + z * meshScale - islandCenter.y;
                float dist = square
                    ? Mathf.Max(Mathf.Abs(wx), Mathf.Abs(wz))
                    : Mathf.Sqrt(wx * wx + wz * wz);

                map[x, z] *= 1f - Mathf.SmoothStep(islandRadius, outer, dist);
            }
        }
    }
}
