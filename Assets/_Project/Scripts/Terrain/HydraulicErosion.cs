using UnityEngine;

namespace ProceduralLab.Terrain
{
    // Particle-based hydraulic erosion (Beyer 2016).
    //
    // Each simulated droplet:
    //   1. Starts at a random position and flows downhill.
    //   2. Picks up sediment proportional to its speed × water volume.
    //   3. Deposits sediment when slowing down or going uphill.
    //   4. Slowly evaporates until it dies.
    //
    // The result is river valleys, alluvial fans, and smoothed peaks — all
    // emerging from a simple local rule applied thousands of times.
    public static class HydraulicErosion
    {
        struct Gradient { public float height, gx, gy; }

        public static void Erode(float[,] heightMap, HydraulicErosionSettings s, int seed = 0)
        {
            int mapW = heightMap.GetLength(0);
            int mapD = heightMap.GetLength(1);

            // Work on a flat array — random access is faster without 2D indexing.
            float[] map = Flatten(heightMap, mapW, mapD);

            // Precompute per-node erosion brushes (weighted disk of radius r).
            // Spreading erosion across a brush prevents single-pixel pits.
            int[][] brushIdx;
            float[][] brushW;
            BuildBrushes(mapW, mapD, s.erosionRadius, out brushIdx, out brushW);

            var rng = new System.Random(seed);

            for (int drop = 0; drop < s.numDroplets; drop++)
            {
                // Spawn droplet at random interior position.
                float px = (float)(rng.NextDouble() * (mapW - 2));
                float py = (float)(rng.NextDouble() * (mapD - 2));
                float dx = 0f, dy = 0f;
                float speed    = s.initialSpeed;
                float water    = s.initialWaterVolume;
                float sediment = 0f;

                for (int life = 0; life < s.maxLifetime; life++)
                {
                    int nx = (int)px;
                    int ny = (int)py;
                    float ox = px - nx;
                    float oy = py - ny;

                    Gradient g = SampleGradient(map, mapW, px, py);

                    // Blend old direction with gradient (inertia prevents jitter).
                    dx = dx * s.inertia - g.gx * (1f - s.inertia);
                    dy = dy * s.inertia - g.gy * (1f - s.inertia);

                    float mag = Mathf.Sqrt(dx * dx + dy * dy);
                    if (mag < 1e-6f)
                    {
                        // Flat area: random nudge so the droplet doesn't get stuck.
                        dx = (float)(rng.NextDouble() * 2.0 - 1.0);
                        dy = (float)(rng.NextDouble() * 2.0 - 1.0);
                        mag = Mathf.Sqrt(dx * dx + dy * dy);
                    }
                    dx /= mag;
                    dy /= mag;

                    float newPx = px + dx;
                    float newPy = py + dy;

                    // Kill droplet if it leaves the map.
                    if (newPx < 0 || newPx >= mapW - 1 || newPy < 0 || newPy >= mapD - 1)
                        break;

                    float newHeight = SampleGradient(map, mapW, newPx, newPy).height;
                    float dh        = newHeight - g.height;

                    // How much sediment this droplet can carry at its current state.
                    float capacity = Mathf.Max(
                        -dh * speed * water * s.sedimentCapacityFactor,
                        s.minSedimentCapacity);

                    if (sediment > capacity || dh > 0f)
                    {
                        // ── Deposit ───────────────────────────────────────────────
                        // Going uphill OR over capacity: drop some sediment.
                        // When going uphill, cap deposit at the height change so we
                        // don't fill the valley more than necessary.
                        float deposit = (dh > 0f)
                            ? Mathf.Min(dh, sediment)
                            : (sediment - capacity) * s.depositSpeed;
                        sediment -= deposit;

                        // Bilinear distribution keeps deposits smooth.
                        int i = ny * mapW + nx;
                        map[i]            += deposit * (1f - ox) * (1f - oy);
                        map[i + 1]        += deposit * ox        * (1f - oy);
                        map[i + mapW]     += deposit * (1f - ox) * oy;
                        map[i + mapW + 1] += deposit * ox        * oy;
                    }
                    else
                    {
                        // ── Erode ─────────────────────────────────────────────────
                        // Under capacity: pick up material.
                        // Cap at |dh| so we can't carve deeper than the step height.
                        float erode = Mathf.Min((capacity - sediment) * s.erodeSpeed, -dh);
                        sediment += erode;

                        // Spread erosion across the precomputed brush for smooth craters.
                        int node    = ny * mapW + nx;
                        int[]   idx = brushIdx[node];
                        float[] wts = brushW[node];
                        for (int k = 0; k < idx.Length; k++)
                            map[idx[k]] = Mathf.Max(0f, map[idx[k]] - erode * wts[k]);
                    }

                    // Droplet accelerates downhill and decelerates uphill.
                    speed = Mathf.Sqrt(Mathf.Max(0f, speed * speed + dh * s.gravity));

                    // Evaporate some water each step.
                    water *= (1f - s.evaporateSpeed);

                    px = newPx;
                    py = newPy;
                }
            }

            Unflatten(map, heightMap, mapW, mapD);
        }

        // ── Helpers ───────────────────────────────────────────────────────────────

        // Bilinear sample of height + finite-difference gradient at continuous position.
        static Gradient SampleGradient(float[] map, int mapW, float x, float y)
        {
            int xi = (int)x;
            int yi = (int)y;
            float u = x - xi;
            float v = y - yi;

            int i   = yi * mapW + xi;
            float h00 = map[i];
            float h10 = map[i + 1];
            float h01 = map[i + mapW];
            float h11 = map[i + mapW + 1];

            return new Gradient
            {
                height = h00 * (1-u)*(1-v) + h10 * u*(1-v) + h01 * (1-u)*v + h11 * u*v,
                gx     = (h10 - h00) * (1-v) + (h11 - h01) * v,
                gy     = (h01 - h00) * (1-u) + (h11 - h10) * u,
            };
        }

        // Precompute per-node erosion brushes.
        // Each brush is a list of (flatIndex, normalizedWeight) pairs for all
        // map cells within `radius` of that node.
        static void BuildBrushes(int mapW, int mapD, int radius,
                                  out int[][]   idxOut,
                                  out float[][] wOut)
        {
            int total    = mapW * mapD;
            int maxBrush = (2 * radius + 1) * (2 * radius + 1);
            idxOut = new int[total][];
            wOut   = new float[total][];

            int[]   tmpIdx = new int[maxBrush];
            float[] tmpW   = new float[maxBrush];

            for (int y = 0; y < mapD; y++)
            {
                for (int x = 0; x < mapW; x++)
                {
                    int count     = 0;
                    float wTotal  = 0f;

                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        for (int dx = -radius; dx <= radius; dx++)
                        {
                            float dist = Mathf.Sqrt(dx * dx + dy * dy);
                            if (dist > radius) continue;

                            int bx = x + dx, by = y + dy;
                            if (bx < 0 || bx >= mapW || by < 0 || by >= mapD) continue;

                            float weight   = 1f - dist / radius;
                            tmpIdx[count]  = by * mapW + bx;
                            tmpW[count]    = weight;
                            wTotal        += weight;
                            count++;
                        }
                    }

                    int node    = y * mapW + x;
                    idxOut[node] = new int[count];
                    wOut[node]   = new float[count];
                    for (int k = 0; k < count; k++)
                    {
                        idxOut[node][k] = tmpIdx[k];
                        wOut[node][k]   = tmpW[k] / wTotal; // normalize
                    }
                }
            }
        }

        // Flatten float[x,z] → float[z*w+x] for linear access.
        static float[] Flatten(float[,] map, int w, int d)
        {
            float[] flat = new float[w * d];
            for (int y = 0; y < d; y++)
                for (int x = 0; x < w; x++)
                    flat[y * w + x] = map[x, y];
            return flat;
        }

        static void Unflatten(float[] flat, float[,] map, int w, int d)
        {
            for (int y = 0; y < d; y++)
                for (int x = 0; x < w; x++)
                    map[x, y] = flat[y * w + x];
        }
    }
}
