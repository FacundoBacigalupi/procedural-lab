using UnityEngine;

namespace ProceduralLab.Noise
{
    // Generates a 2D noise map using Fractional Brownian Motion (FBM).
    // FBM layers multiple Perlin noise samples (octaves) at increasing frequencies
    // and decreasing amplitudes to produce natural-looking results.
    public static class NoiseGenerator
    {
        // Returns a 2D float array where every value is in [0, 1] after normalization.
        public static float[,] GenerateNoiseMap(int width, int height, NoiseSettings settings)
        {
            float[,] map = new float[width, height];

            // Use the seed to create per-octave offsets so each octave samples a different
            // region of the noise space, avoiding repetitive patterns when lacunarity is 2.
            System.Random rng = new System.Random(settings.seed);
            Vector2[] octaveOffsets = new Vector2[settings.octaves];
            for (int i = 0; i < settings.octaves; i++)
            {
                float ox = rng.Next(-100000, 100000) + settings.offset.x;
                float oy = rng.Next(-100000, 100000) + settings.offset.y;
                octaveOffsets[i] = new Vector2(ox, oy);
            }

            float maxValue = float.MinValue;
            float minValue = float.MaxValue;

            float halfW = width  * 0.5f;
            float halfH = height * 0.5f;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float amplitude  = 1f;
                    float frequency  = 1f;
                    float noiseValue = 0f;

                    for (int o = 0; o < settings.octaves; o++)
                    {
                        // Center the sample around the origin so zooming in/out is symmetric.
                        float sampleX = (x - halfW) / settings.scale * frequency + octaveOffsets[o].x;
                        float sampleY = (y - halfH) / settings.scale * frequency + octaveOffsets[o].y;

                        // Mathf.PerlinNoise returns [0, 1]; remap to [-1, 1] so octaves cancel out
                        // rather than always adding positively.
                        float perlin = Mathf.PerlinNoise(sampleX, sampleY) * 2f - 1f;

                        noiseValue += perlin * amplitude;

                        // Each successive octave: amplitude shrinks by persistence (e.g. 0.5),
                        // frequency grows by lacunarity (e.g. 2.0).
                        amplitude *= settings.persistence;
                        frequency *= settings.lacunarity;
                    }

                    map[x, y] = noiseValue;

                    if (noiseValue > maxValue) maxValue = noiseValue;
                    if (noiseValue < minValue) minValue = noiseValue;
                }
            }

            // Normalize to [0, 1] so the full grayscale range is always used.
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    map[x, y] = Mathf.InverseLerp(minValue, maxValue, map[x, y]);

            return map;
        }

        // World-space variant used by chunked terrain (Phase 4+).
        // Does NOT center the sample — uses absolute world coordinates so adjacent
        // chunks sample a continuous region of noise space and produce seamless seams.
        // Normalizes using the theoretical FBM amplitude range instead of per-chunk
        // min/max, so height values are consistent across all chunks.
        public static float[,] GenerateNoiseMapWorld(int width, int height, NoiseSettings settings, Vector2 worldOffset)
        {
            float[,] map = new float[width, height];

            System.Random rng = new System.Random(settings.seed);
            Vector2[] octaveOffsets = new Vector2[settings.octaves];
            for (int i = 0; i < settings.octaves; i++)
            {
                float ox = rng.Next(-100000, 100000) + settings.offset.x;
                float oy = rng.Next(-100000, 100000) + settings.offset.y;
                octaveOffsets[i] = new Vector2(ox, oy);
            }

            // Compute the maximum possible FBM amplitude so normalization is
            // identical for every chunk regardless of its local min/max.
            float maxAmplitude = 0f, amp = 1f;
            for (int o = 0; o < settings.octaves; o++) { maxAmplitude += amp; amp *= settings.persistence; }

            for (int z = 0; z < height; z++)
            {
                for (int x = 0; x < width; x++)
                {
                    float amplitude = 1f, frequency = 1f, noiseValue = 0f;
                    for (int o = 0; o < settings.octaves; o++)
                    {
                        float sampleX = (worldOffset.x + x) / settings.scale * frequency + octaveOffsets[o].x;
                        float sampleY = (worldOffset.y + z) / settings.scale * frequency + octaveOffsets[o].y;
                        noiseValue += (Mathf.PerlinNoise(sampleX, sampleY) * 2f - 1f) * amplitude;
                        amplitude  *= settings.persistence;
                        frequency  *= settings.lacunarity;
                    }
                    // Map from [-maxAmplitude, +maxAmplitude] to [0, 1].
                    map[x, z] = Mathf.Clamp01((noiseValue + maxAmplitude) / (2f * maxAmplitude));
                }
            }
            return map;
        }

        // Converts a float[,] noise map to a grayscale Texture2D.
        public static Texture2D NoiseMapToTexture(float[,] map)
        {
            int width  = map.GetLength(0);
            int height = map.GetLength(1);

            Texture2D tex = new Texture2D(width, height)
            {
                filterMode = FilterMode.Point,
                wrapMode    = TextureWrapMode.Clamp
            };

            Color[] pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    float v = map[x, y];
                    pixels[y * width + x] = new Color(v, v, v);
                }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }
    }
}
