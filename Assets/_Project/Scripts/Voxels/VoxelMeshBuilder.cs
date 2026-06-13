using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProceduralLab.Voxels
{
    // Converts a 3D voxel map into a mesh.
    // Only generates faces that border an air cell (no hidden internal faces).
    public static class VoxelMeshBuilder
    {
        // 4 vertex offsets per face. Winding produces outward normals via RecalculateNormals.
        static readonly Vector3[][] s_faceVerts =
        {
            // Top    (+Y)
            new[]{ new Vector3(0,1,0), new Vector3(0,1,1), new Vector3(1,1,1), new Vector3(1,1,0) },
            // Bottom (-Y)
            new[]{ new Vector3(0,0,0), new Vector3(1,0,0), new Vector3(1,0,1), new Vector3(0,0,1) },
            // Right  (+X)
            new[]{ new Vector3(1,0,0), new Vector3(1,1,0), new Vector3(1,1,1), new Vector3(1,0,1) },
            // Left   (-X)
            new[]{ new Vector3(0,0,0), new Vector3(0,0,1), new Vector3(0,1,1), new Vector3(0,1,0) },
            // Front  (+Z)
            new[]{ new Vector3(0,0,1), new Vector3(1,0,1), new Vector3(1,1,1), new Vector3(0,1,1) },
            // Back   (-Z)
            new[]{ new Vector3(0,0,0), new Vector3(0,1,0), new Vector3(1,1,0), new Vector3(1,0,0) },
        };

        static readonly Vector3Int[] s_faceDirs =
        {
            Vector3Int.up, Vector3Int.down,
            Vector3Int.right, Vector3Int.left,
            new Vector3Int(0,0,1), new Vector3Int(0,0,-1),
        };

        // Per-face brightness for a simple directional shading without a real light pass.
        static readonly float[] s_brightness = { 1.0f, 0.4f, 0.7f, 0.7f, 0.85f, 0.85f };

        public static Mesh Build(bool[,,] map, VoxelSettings s)
        {
            var verts  = new List<Vector3>();
            var tris   = new List<int>();
            var colors = new List<Color>();

            int w = s.width, h = s.height, d = s.depth;

            for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
            for (int z = 0; z < d; z++)
            {
                if (!map[x, y, z]) continue;

                Color baseColor = HeightColor((float)y / h);

                for (int f = 0; f < 6; f++)
                {
                    var nb = new Vector3Int(x, y, z) + s_faceDirs[f];
                    bool exposed = nb.x < 0 || nb.x >= w
                                || nb.y < 0 || nb.y >= h
                                || nb.z < 0 || nb.z >= d
                                || !map[nb.x, nb.y, nb.z];
                    if (!exposed) continue;

                    int baseIdx = verts.Count;
                    var pos = new Vector3(x, y, z);
                    foreach (var offset in s_faceVerts[f])
                        verts.Add(pos + offset);

                    tris.Add(baseIdx);     tris.Add(baseIdx + 1); tris.Add(baseIdx + 2);
                    tris.Add(baseIdx);     tris.Add(baseIdx + 2); tris.Add(baseIdx + 3);

                    Color c = baseColor * s_brightness[f];
                    c.a = 1f;
                    colors.Add(c); colors.Add(c); colors.Add(c); colors.Add(c);
                }
            }

            var mesh = new Mesh { name = "VoxelMesh" };
            if (verts.Count > 65535)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.SetColors(colors);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Same height-based palette as the terrain phases for visual consistency.
        static Color HeightColor(float t)
        {
            if (t < 0.10f) return new Color(0.05f, 0.15f, 0.45f); // deep water
            if (t < 0.18f) return new Color(0.15f, 0.35f, 0.65f); // shallow water
            if (t < 0.25f) return new Color(0.85f, 0.80f, 0.55f); // sand
            if (t < 0.55f) return new Color(0.30f, 0.60f, 0.20f); // grass
            if (t < 0.75f) return new Color(0.50f, 0.40f, 0.30f); // rock
            return             new Color(0.90f, 0.92f, 0.95f);    // snow
        }
    }
}
