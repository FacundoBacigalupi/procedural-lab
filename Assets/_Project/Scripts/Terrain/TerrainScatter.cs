using UnityEngine;
using ProceduralLab.Noise;

namespace ProceduralLab.Terrain
{
    public static class TerrainScatter
    {
        public static void Scatter(
            float[,]        heightMap,
            TerrainSettings settings,
            ScatterLayer[]  layers,
            Transform       scatterRoot,
            int             baseSeed)
        {
            ClearChildren(scatterRoot);
            if (layers == null || layers.Length == 0) return;

            int   mapW   = heightMap.GetLength(0);
            int   mapD   = heightMap.GetLength(1);
            float worldW = settings.width  * settings.meshScale;
            float worldD = settings.depth  * settings.meshScale;

            for (int li = 0; li < layers.Length; li++)
            {
                ScatterLayer layer = layers[li];
                if (layer.prefab == null) continue;

                // Guard against zero-initialized NoiseSettings (Unity serialization quirk).
                var ns = layer.noiseSettings;
                if (ns.scale   <= 0f) ns.scale   = 80f;
                if (ns.octaves <= 0)  ns.octaves  = 2;
                float[,] mask = NoiseGenerator.GenerateNoiseMap(mapW, mapD, ns);

                var   rng  = new System.Random(baseSeed + li * 7919);
                float step = Mathf.Max(0.25f, layer.gridSpacing);

                for (float wz = 0; wz < worldD; wz += step)
                {
                    for (float wx = 0; wx < worldW; wx += step)
                    {
                        float jx = (float)(rng.NextDouble() - 0.5) * step * layer.jitter;
                        float jz = (float)(rng.NextDouble() - 0.5) * step * layer.jitter;
                        float fx = Mathf.Clamp(wx + jx, 0f, worldW - 0.01f);
                        float fz = Mathf.Clamp(wz + jz, 0f, worldD - 0.01f);

                        float nx = fx / worldW;
                        float nz = fz / worldD;

                        float heightNorm = SampleBilinear(heightMap, mapW, mapD, nx, nz);
                        if (heightNorm < layer.minHeight || heightNorm > layer.maxHeight) continue;

                        float slope = SampleSlope(heightMap, mapW, mapD, nx, nz,
                                                  settings.heightMultiplier, settings.meshScale);
                        if (slope > layer.maxSlope) continue;

                        float noiseVal = SampleBilinear(mask, mapW, mapD, nx, nz);
                        if (noiseVal < layer.threshold) continue;

                        float   worldY   = heightNorm * settings.heightMultiplier;
                        Vector3 worldPos = scatterRoot.position + new Vector3(fx, worldY, fz);

                        float scale = Mathf.Lerp(layer.scaleRange.x, layer.scaleRange.y,
                                                 (float)rng.NextDouble());
                        float yRot = (float)(rng.NextDouble() * 360.0);

                        var obj = Object.Instantiate(layer.prefab,
                                                     worldPos,
                                                     Quaternion.Euler(0f, yRot, 0f),
                                                     scatterRoot);
                        obj.transform.localScale = Vector3.one * scale;
                        obj.name = layer.label;
                    }
                }
            }
        }

        // ── Helpers ───────────────────────────────────────────────────────────────

        static float SampleBilinear(float[,] map, int w, int d, float nx, float nz)
        {
            float fx = nx * (w - 1);
            float fz = nz * (d - 1);
            int   xi = Mathf.Clamp((int)fx, 0, w - 2);
            int   zi = Mathf.Clamp((int)fz, 0, d - 2);
            float u  = fx - xi;
            float v  = fz - zi;
            return map[xi,   zi  ] * (1-u) * (1-v)
                 + map[xi+1, zi  ] * u     * (1-v)
                 + map[xi,   zi+1] * (1-u) * v
                 + map[xi+1, zi+1] * u     * v;
        }

        static float SampleSlope(float[,] map, int w, int d,
                                  float nx, float nz,
                                  float heightMul, float meshScale)
        {
            int xi = Mathf.Clamp((int)(nx * (w - 1)), 1, w - 2);
            int zi = Mathf.Clamp((int)(nz * (d - 1)), 1, d - 2);
            float dx = (map[xi+1, zi] - map[xi-1, zi]) * heightMul / (2f * meshScale);
            float dz = (map[xi, zi+1] - map[xi, zi-1]) * heightMul / (2f * meshScale);
            return 1f - new Vector3(-dx, 1f, -dz).normalized.y;
        }

        static void ClearChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                var child = t.GetChild(i).gameObject;
                if (Application.isPlaying)
                    Object.Destroy(child);
                else
                    Object.DestroyImmediate(child);
            }
        }
    }
}
