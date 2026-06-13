using UnityEngine;

namespace ProceduralLab.Terrain
{
    // Builds a Unity Mesh from a 2D heightmap.
    // The mesh lives on the XZ plane; height (Y) comes from the noise values.
    public static class TerrainMeshGenerator
    {
        public static Mesh GenerateMesh(float[,] heightMap, TerrainSettings settings)
        {
            int w = heightMap.GetLength(0);
            int d = heightMap.GetLength(1);

            // One vertex per grid point.
            Vector3[] vertices = new Vector3[w * d];
            Vector2[] uvs      = new Vector2[w * d];
            Color[]   colors   = new Color[w * d];

            // Each quad is two triangles — (w-1)*(d-1) quads, 6 indices each.
            int[] triangles = new int[(w - 1) * (d - 1) * 6];

            for (int z = 0; z < d; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    int   i      = z * w + x;
                    float height = heightMap[x, z];

                    vertices[i] = new Vector3(
                        x * settings.meshScale,
                        height * settings.heightMultiplier,
                        z * settings.meshScale
                    );

                    // UV maps [0,1] across the full terrain for future texture use.
                    uvs[i] = new Vector2((float)x / (w - 1), (float)z / (d - 1));

                    colors[i] = SampleColor(height, settings);
                }
            }

            // Build triangles.
            // For each quad at (x, z), we create two triangles:
            //   a---c
            //   |  /|    tri1: a, b, c
            //   | / |    tri2: c, b, d
            //   b---d
            int ti = 0;
            for (int z = 0; z < d - 1; z++)
            {
                for (int x = 0; x < w - 1; x++)
                {
                    int a = z       * w + x;
                    int b = (z + 1) * w + x;
                    int c = z       * w + x + 1;
                    int dd = (z + 1) * w + x + 1;

                    triangles[ti++] = a;
                    triangles[ti++] = b;
                    triangles[ti++] = c;

                    triangles[ti++] = c;
                    triangles[ti++] = b;
                    triangles[ti++] = dd;
                }
            }

            Mesh mesh = new Mesh { name = "GeneratedTerrain" };

            // Switch to 32-bit indices for terrains larger than 65535 vertices.
            if (vertices.Length > 65535)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

            mesh.vertices  = vertices;
            mesh.triangles = triangles;
            mesh.uv        = uvs;
            mesh.colors    = colors;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            return mesh;
        }

        // Variant used by Phase 3+: accepts an externally computed color map (biomes, debug views).
        public static Mesh GenerateMeshWithColors(float[,] heightMap, TerrainSettings settings, Color[,] colorMap)
        {
            int w = heightMap.GetLength(0);
            int d = heightMap.GetLength(1);

            Vector3[] vertices  = new Vector3[w * d];
            Vector2[] uvs       = new Vector2[w * d];
            Color[]   colors    = new Color[w * d];
            int[]     triangles = new int[(w - 1) * (d - 1) * 6];

            for (int z = 0; z < d; z++)
                for (int x = 0; x < w; x++)
                {
                    int i = z * w + x;
                    vertices[i] = new Vector3(x * settings.meshScale, heightMap[x, z] * settings.heightMultiplier, z * settings.meshScale);
                    uvs[i]      = new Vector2((float)x / (w - 1), (float)z / (d - 1));
                    colors[i]   = colorMap[x, z];
                }

            int ti = 0;
            for (int z = 0; z < d - 1; z++)
                for (int x = 0; x < w - 1; x++)
                {
                    int a = z * w + x, b = (z + 1) * w + x, c = z * w + x + 1, dd = (z + 1) * w + x + 1;
                    triangles[ti++] = a; triangles[ti++] = b; triangles[ti++] = c;
                    triangles[ti++] = c; triangles[ti++] = b; triangles[ti++] = dd;
                }

            Mesh mesh = new Mesh { name = "GeneratedTerrain" };
            if (vertices.Length > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = vertices; mesh.triangles = triangles; mesh.uv = uvs; mesh.colors = colors;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        // Returns the color for a given normalized height value using the rule list.
        private static Color SampleColor(float height, TerrainSettings settings)
        {
            if (settings == null) return Color.white;

            foreach (var rule in DefaultRules)
                if (height <= rule.maxHeight)
                    return rule.color;

            return Color.white;
        }

        // Default color bands: deep water → shallow water → sand → grass → rock → snow.
        public static readonly HeightColorRule[] DefaultRules =
        {
            new HeightColorRule { label = "DeepWater",    color = new Color(0.10f, 0.20f, 0.60f), maxHeight = 0.30f },
            new HeightColorRule { label = "ShallowWater", color = new Color(0.15f, 0.40f, 0.75f), maxHeight = 0.40f },
            new HeightColorRule { label = "Sand",         color = new Color(0.85f, 0.80f, 0.55f), maxHeight = 0.45f },
            new HeightColorRule { label = "Grass",        color = new Color(0.25f, 0.60f, 0.20f), maxHeight = 0.65f },
            new HeightColorRule { label = "Rock",         color = new Color(0.45f, 0.38f, 0.28f), maxHeight = 0.82f },
            new HeightColorRule { label = "Snow",         color = new Color(0.92f, 0.95f, 1.00f), maxHeight = 1.00f },
        };
    }
}
