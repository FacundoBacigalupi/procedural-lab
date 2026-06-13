using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProceduralLab.MarchingCubes
{
    // Converts a 3D density field into a smooth mesh using the Marching Cubes algorithm.
    // Each unit cube of 8 corners is tested: corners with density > isoLevel are "inside".
    // The 256 possible configurations are resolved via lookup tables to generate triangles
    // that approximate the isosurface passing through the cube.
    public static class MCMeshGenerator
    {
        // Corner offsets of a unit cube (index order matches the standard MC convention).
        static readonly Vector3[] s_corners =
        {
            new Vector3(0,0,0), new Vector3(1,0,0),
            new Vector3(1,0,1), new Vector3(0,0,1),
            new Vector3(0,1,0), new Vector3(1,1,0),
            new Vector3(1,1,1), new Vector3(0,1,1),
        };

        // Each edge connects two corners: edge i connects s_corners[edgePairs[i,0]] to s_corners[edgePairs[i,1]].
        static readonly int[,] s_edgePairs =
        {
            {0,1},{1,2},{2,3},{3,0},
            {4,5},{5,6},{6,7},{7,4},
            {0,4},{1,5},{2,6},{3,7},
        };

        public static Mesh Generate(float[,,] field, MCSettings s)
        {
            var verts  = new List<Vector3>();
            var tris   = new List<int>();
            var colors = new List<Color>();

            int w = s.width, h = s.height, d = s.depth;

            for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
            for (int z = 0; z < d; z++)
            {
                // Sample density at all 8 corners of this cube.
                float[] corner = new float[8];
                for (int i = 0; i < 8; i++)
                {
                    int cx = x + (int)s_corners[i].x;
                    int cy = y + (int)s_corners[i].y;
                    int cz = z + (int)s_corners[i].z;
                    corner[i] = field[cx, cy, cz];
                }

                // Build the 8-bit config index: bit i = 1 if corner i is inside (below iso).
                int config = 0;
                for (int i = 0; i < 8; i++)
                    if (corner[i] < s.isoLevel) config |= (1 << i);

                int edgeMask = MCTables.EdgeTable[config];
                if (edgeMask == 0) continue; // fully inside or fully outside

                // For each of the 12 edges flagged in edgeMask, compute the interpolated vertex.
                var edgeVerts = new Vector3[12];
                for (int e = 0; e < 12; e++)
                {
                    if ((edgeMask & (1 << e)) == 0) continue;

                    int a = s_edgePairs[e, 0];
                    int b = s_edgePairs[e, 1];

                    // Linear interpolation along the edge to find where density == isoLevel.
                    // Guard against near-zero denominator (both corners at isoLevel) to avoid
                    // degenerate vertices placed exactly at cube corners, which produce flying triangles.
                    float dA = corner[a], dB = corner[b];
                    float denom = dB - dA;
                    float t = Mathf.Abs(denom) < 0.0001f
                        ? 0.5f
                        : Mathf.Clamp((s.isoLevel - dA) / denom, 0.001f, 0.999f);
                    edgeVerts[e] = new Vector3(x, y, z)
                                 + Vector3.Lerp(s_corners[a], s_corners[b], t);
                }

                // Emit triangles using the triangle table (groups of 3 edge indices, -1 = end).
                for (int t2 = 0; t2 < 15; t2 += 3)
                {
                    if (MCTables.TriTable[config, t2] < 0) break;

                    for (int k = 0; k < 3; k++)
                    {
                        int edgeIdx = MCTables.TriTable[config, t2 + k];
                        Vector3 v = edgeVerts[edgeIdx];
                        tris.Add(verts.Count);
                        verts.Add(v);
                        colors.Add(HeightColor(v.y / h));
                    }
                }
            }

            var mesh = new Mesh { name = "MCMesh" };
            if (verts.Count > 65535)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.SetColors(colors);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Color HeightColor(float t)
        {
            if (t < 0.10f) return new Color(0.05f, 0.15f, 0.45f);
            if (t < 0.18f) return new Color(0.15f, 0.35f, 0.65f);
            if (t < 0.25f) return new Color(0.85f, 0.80f, 0.55f);
            if (t < 0.55f) return new Color(0.30f, 0.60f, 0.20f);
            if (t < 0.75f) return new Color(0.50f, 0.40f, 0.30f);
            return             new Color(0.90f, 0.92f, 0.95f);
        }
    }
}
