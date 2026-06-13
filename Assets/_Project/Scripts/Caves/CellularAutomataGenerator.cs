using System.Collections.Generic;
using UnityEngine;

namespace ProceduralLab.Caves
{
    // Result of a connected cave generation pass.
    public struct CaveResult
    {
        public bool[,]     map;   // true = wall, false = floor
        public Vector2Int  start; // leftmost floor cell in main region
        public Vector2Int  exit;  // rightmost floor cell in main region
    }

    // Generates a 2D boolean cave map using cellular automata.
    // true  = wall (solid rock)
    // false = floor (open space)
    public static class CellularAutomataGenerator
    {
        // Basic CA pass — no connectivity guarantees.
        public static bool[,] GenerateMap(CaveSettings settings)
        {
            int w = settings.width;
            int h = settings.height;
            bool[,] map = new bool[w, h];

            System.Random rng = new System.Random(settings.seed);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    map[x, y] = (x == 0 || x == w - 1 || y == 0 || y == h - 1)
                        ? true
                        : rng.NextDouble() < settings.fillPercent;

            for (int i = 0; i < settings.smoothIterations; i++)
                map = SmoothStep(map, w, h, settings.neighborThreshold);

            return map;
        }

        // Full pipeline: CA → remove tiny regions → connect rooms → place start/exit.
        public static CaveResult GenerateConnected(CaveSettings settings)
        {
            bool[,] map = GenerateMap(settings);
            int w = settings.width, h = settings.height;

            // ── Find floor regions via BFS ────────────────────────────────────
            bool[,] visited = new bool[w, h];
            var regions = new List<List<Vector2Int>>();

            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (!map[x, y] && !visited[x, y])
                        regions.Add(BfsRegion(map, visited, x, y, w, h));

            // ── Remove patches below minRegionSize ────────────────────────────
            var valid = new List<List<Vector2Int>>();
            foreach (var region in regions)
            {
                if (region.Count < settings.minRegionSize)
                    foreach (var c in region) map[c.x, c.y] = true;
                else
                    valid.Add(region);
            }

            if (valid.Count == 0)
            {
                var fallback = new Vector2Int(1, 1);
                return new CaveResult { map = map, start = fallback, exit = fallback };
            }

            // Sort largest-first; index 0 = main room.
            valid.Sort((a, b) => b.Count.CompareTo(a.Count));
            var main = valid[0];

            // ── Connect all non-main rooms to main ────────────────────────────
            if (settings.connectRooms)
            {
                for (int i = 1; i < valid.Count; i++)
                {
                    (Vector2Int pA, Vector2Int pB) = FindClosestPoints(main, valid[i]);
                    CarvePassage(map, pA, pB, settings.passageRadius, w, h);
                    main.AddRange(valid[i]); // merge so later rooms route through this one
                }
            }

            // ── Place start (leftmost) and exit (rightmost) in main room ──────
            Vector2Int start = main[0], exit = main[0];
            foreach (var c in main)
            {
                if (c.x < start.x) start = c;
                if (c.x > exit.x)  exit  = c;
            }

            return new CaveResult { map = map, start = start, exit = exit };
        }

        // ── Private helpers ───────────────────────────────────────────────────

        static bool[,] SmoothStep(bool[,] map, int w, int h, int threshold)
        {
            bool[,] next = new bool[w, h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (x == 0 || x == w - 1 || y == 0 || y == h - 1) { next[x, y] = true; continue; }
                    int walls = CountWallNeighbors(map, x, y, w, h);
                    next[x, y] = walls >= threshold;
                }
            return next;
        }

        static int CountWallNeighbors(bool[,] map, int cx, int cy, int w, int h)
        {
            int count = 0;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = cx + dx, ny = cy + dy;
                    count += (nx < 0 || nx >= w || ny < 0 || ny >= h) ? 1
                           : (map[nx, ny] ? 1 : 0);
                }
            return count;
        }

        // 4-connected BFS flood-fill; marks visited and returns all cells in the region.
        static List<Vector2Int> BfsRegion(bool[,] map, bool[,] visited,
                                           int startX, int startY, int w, int h)
        {
            var region = new List<Vector2Int>();
            var queue  = new Queue<Vector2Int>();
            visited[startX, startY] = true;
            queue.Enqueue(new Vector2Int(startX, startY));

            int[] dx = { 0, 0, 1, -1 };
            int[] dy = { 1, -1, 0, 0 };

            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                region.Add(cur);
                for (int d = 0; d < 4; d++)
                {
                    int nx = cur.x + dx[d], ny = cur.y + dy[d];
                    if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                    if (visited[nx, ny] || map[nx, ny]) continue;
                    visited[nx, ny] = true;
                    queue.Enqueue(new Vector2Int(nx, ny));
                }
            }
            return region;
        }

        // Samples up to 64 candidates from each region to keep cost manageable
        // for large rooms, then finds the closest pair between the two samples.
        static (Vector2Int, Vector2Int) FindClosestPoints(List<Vector2Int> a, List<Vector2Int> b)
        {
            Vector2Int bestA = a[0], bestB = b[0];
            float bestSq = float.MaxValue;

            int stepA = Mathf.Max(1, a.Count / 64);
            int stepB = Mathf.Max(1, b.Count / 64);

            for (int ia = 0; ia < a.Count; ia += stepA)
                for (int ib = 0; ib < b.Count; ib += stepB)
                {
                    float sq = (float)(a[ia] - b[ib]).sqrMagnitude;
                    if (sq < bestSq) { bestSq = sq; bestA = a[ia]; bestB = b[ib]; }
                }

            return (bestA, bestB);
        }

        // Carves a circular-radius tunnel along the Bresenham line from a to b.
        static void CarvePassage(bool[,] map, Vector2Int a, Vector2Int b, int radius, int w, int h)
        {
            foreach (var pt in BresenhamLine(a.x, a.y, b.x, b.y))
                for (int dy = -radius; dy <= radius; dy++)
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        if (dx * dx + dy * dy > radius * radius) continue;
                        int nx = pt.x + dx, ny = pt.y + dy;
                        if (nx > 0 && nx < w - 1 && ny > 0 && ny < h - 1)
                            map[nx, ny] = false;
                    }
        }

        // Bresenham's line algorithm — yields every integer cell on the segment.
        static IEnumerable<Vector2Int> BresenhamLine(int x0, int y0, int x1, int y1)
        {
            bool steep = Mathf.Abs(y1 - y0) > Mathf.Abs(x1 - x0);
            if (steep)   { Swap(ref x0, ref y0); Swap(ref x1, ref y1); }
            if (x0 > x1) { Swap(ref x0, ref x1); Swap(ref y0, ref y1); }

            int dx = x1 - x0, dy = Mathf.Abs(y1 - y0);
            int err = dx / 2, yStep = y0 < y1 ? 1 : -1, y = y0;

            for (int x = x0; x <= x1; x++)
            {
                yield return steep ? new Vector2Int(y, x) : new Vector2Int(x, y);
                err -= dy;
                if (err < 0) { y += yStep; err += dx; }
            }
        }

        static void Swap(ref int a, ref int b) { int t = a; a = b; b = t; }
    }
}
