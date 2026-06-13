using UnityEngine;

namespace ProceduralLab.Caves
{
    // Generates a 2D boolean cave map using cellular automata.
    // true  = wall (solid rock)
    // false = floor (open space)
    public static class CellularAutomataGenerator
    {
        public static bool[,] GenerateMap(CaveSettings settings)
        {
            int w = settings.width;
            int h = settings.height;
            bool[,] map = new bool[w, h];

            // --- Step 1: random fill ---
            System.Random rng = new System.Random(settings.seed);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    // Force a solid border around the map.
                    if (x == 0 || x == w - 1 || y == 0 || y == h - 1)
                        map[x, y] = true;
                    else
                        map[x, y] = rng.NextDouble() < settings.fillPercent;
                }
            }

            // --- Step 2: smooth ---
            for (int i = 0; i < settings.smoothIterations; i++)
                map = SmoothStep(map, w, h, settings.neighborThreshold);

            return map;
        }

        private static bool[,] SmoothStep(bool[,] map, int w, int h, int threshold)
        {
            bool[,] next = new bool[w, h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    // Border stays solid.
                    if (x == 0 || x == w - 1 || y == 0 || y == h - 1)
                    {
                        next[x, y] = true;
                        continue;
                    }

                    int wallCount = CountWallNeighbors(map, x, y, w, h);
                    // Classic CA rule: >= threshold walls → become wall, < threshold → become floor.
                    next[x, y] = wallCount >= threshold;
                }
            }
            return next;
        }

        // Counts wall cells in the 8-cell Moore neighborhood.
        // Out-of-bounds positions are treated as walls so borders stay solid.
        private static int CountWallNeighbors(bool[,] map, int cx, int cy, int w, int h)
        {
            int count = 0;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = cx + dx;
                    int ny = cy + dy;
                    if (nx < 0 || nx >= w || ny < 0 || ny >= h)
                        count++;          // out-of-bounds = wall
                    else if (map[nx, ny])
                        count++;
                }
            }
            return count;
        }
    }
}
