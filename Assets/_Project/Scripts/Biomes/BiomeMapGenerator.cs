using UnityEngine;

namespace ProceduralLab.Biomes
{
    public static class BiomeMapGenerator
    {
        // Returns a color map blended across all biomes weighted by how well each one
        // matches at that point. blendZone controls the width of the transition band
        // around each rule boundary (0 = hard edges, ~0.04 = soft blending).
        public static Color[,] GenerateBiomeColors(
            float[,]          heightMap,
            float[,]          temperatureMap,
            float[,]          humidityMap,
            float[,]          slopeMap,
            BiomeDefinition[] biomes,
            Color             fallback,
            float             blendZone = 0f)
        {
            int w = heightMap.GetLength(0);
            int d = heightMap.GetLength(1);
            Color[,] colors  = new Color[w, d];
            float[]  weights = new float[biomes.Length];

            for (int z = 0; z < d; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    float h   = heightMap[x, z];
                    float t   = temperatureMap[x, z];
                    float hum = humidityMap[x, z];
                    float slp = slopeMap[x, z];

                    // Hard-edge fallback when blending is off.
                    if (blendZone <= 0f)
                    {
                        colors[x, z] = fallback;
                        foreach (var biome in biomes)
                        {
                            if (biome.rule.Matches(h, t, hum, slp))
                            {
                                colors[x, z] = biome.color;
                                break;
                            }
                        }
                        continue;
                    }

                    float total = 0f;
                    for (int i = 0; i < biomes.Length; i++)
                    {
                        weights[i] = biomes[i].rule.Strength(h, t, hum, slp, blendZone);
                        total += weights[i];
                    }

                    if (total < 1e-6f) { colors[x, z] = fallback; continue; }

                    Color c = Color.black;
                    for (int i = 0; i < biomes.Length; i++)
                        c += biomes[i].color * (weights[i] / total);
                    c.a = 1f;
                    colors[x, z] = c;
                }
            }

            return colors;
        }

        // Converts a float[,] map to a grayscale Color[,] for debug display.
        public static Color[,] MapToGrayscale(float[,] map)
        {
            int w = map.GetLength(0);
            int d = map.GetLength(1);
            Color[,] colors = new Color[w, d];
            for (int z = 0; z < d; z++)
                for (int x = 0; x < w; x++)
                    colors[x, z] = new Color(map[x, z], map[x, z], map[x, z]);
            return colors;
        }

        // Temperature debug: blue (cold) → red (hot).
        public static Color[,] MapToTemperatureColors(float[,] map)
        {
            int w = map.GetLength(0);
            int d = map.GetLength(1);
            Color[,] colors = new Color[w, d];
            for (int z = 0; z < d; z++)
                for (int x = 0; x < w; x++)
                    colors[x, z] = Color.Lerp(new Color(0.1f, 0.2f, 0.9f), new Color(0.9f, 0.2f, 0.1f), map[x, z]);
            return colors;
        }

        // Humidity debug: sandy (dry) → deep blue (wet).
        public static Color[,] MapToHumidityColors(float[,] map)
        {
            int w = map.GetLength(0);
            int d = map.GetLength(1);
            Color[,] colors = new Color[w, d];
            for (int z = 0; z < d; z++)
                for (int x = 0; x < w; x++)
                    colors[x, z] = Color.Lerp(new Color(0.85f, 0.80f, 0.55f), new Color(0.05f, 0.25f, 0.70f), map[x, z]);
            return colors;
        }

        // Default biome set ordered from highest to lowest priority.
        // Evaluated top-to-bottom; first match wins.
        public static BiomeDefinition[] CreateDefaultBiomes() => new BiomeDefinition[]
        {
            // Water — matched by height alone, checked first.
            new BiomeDefinition { name = "Deep Water",    color = new Color(0.08f, 0.15f, 0.55f), rule = new BiomeRule { maxHeight = 0.30f } },
            new BiomeDefinition { name = "Shallow Water", color = new Color(0.12f, 0.38f, 0.75f), rule = new BiomeRule { maxHeight = 0.40f } },

            // Snow peaks and rocky slopes — checked before land biomes.
            new BiomeDefinition { name = "Snow Peak",  color = new Color(0.92f, 0.95f, 1.00f), rule = new BiomeRule { minHeight = 0.82f } },
            new BiomeDefinition { name = "Rocky Slope",color = new Color(0.45f, 0.38f, 0.28f), rule = new BiomeRule { minSlope  = 0.55f } },

            // Beach — narrow band just above water.
            new BiomeDefinition { name = "Beach", color = new Color(0.85f, 0.80f, 0.55f), rule = new BiomeRule { minHeight = 0.38f, maxHeight = 0.46f } },

            // Hot biomes (high temperature).
            new BiomeDefinition { name = "Desert",          color = new Color(0.90f, 0.78f, 0.40f), rule = new BiomeRule { minHeight = 0.40f, minTemperature = 0.65f, maxHumidity    = 0.35f } },
            new BiomeDefinition { name = "Savanna",         color = new Color(0.75f, 0.72f, 0.30f), rule = new BiomeRule { minHeight = 0.40f, minTemperature = 0.55f, maxHumidity    = 0.55f } },
            new BiomeDefinition { name = "Tropical Forest", color = new Color(0.10f, 0.55f, 0.10f), rule = new BiomeRule { minHeight = 0.40f, minTemperature = 0.55f, minHumidity    = 0.55f } },

            // Temperate biomes.
            new BiomeDefinition { name = "Forest",    color = new Color(0.18f, 0.50f, 0.15f), rule = new BiomeRule { minHeight = 0.40f, minTemperature = 0.30f, maxTemperature = 0.65f, minHumidity = 0.45f } },
            new BiomeDefinition { name = "Grassland", color = new Color(0.40f, 0.72f, 0.22f), rule = new BiomeRule { minHeight = 0.40f, minTemperature = 0.30f, maxTemperature = 0.65f } },

            // Cold biomes.
            new BiomeDefinition { name = "Taiga",  color = new Color(0.20f, 0.45f, 0.28f), rule = new BiomeRule { minHeight = 0.40f, maxTemperature = 0.35f, minHumidity = 0.35f } },
            new BiomeDefinition { name = "Tundra", color = new Color(0.65f, 0.72f, 0.60f), rule = new BiomeRule { minHeight = 0.40f, maxTemperature = 0.35f } },
        };
    }
}
