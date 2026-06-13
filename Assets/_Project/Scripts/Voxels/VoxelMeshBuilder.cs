using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProceduralLab.Voxels
{
    // Converts a 3D voxel map into a mesh using greedy meshing.
    //
    // Greedy meshing (vs naive per-face):
    //   For each of the 6 face directions, iterate every slice perpendicular to that
    //   direction. Within each slice build a 2D mask of exposed face colours. Then
    //   sweep the mask and merge adjacent cells that share the same colour into the
    //   largest possible rectangle, emitting one quad per rectangle instead of one
    //   per cell. On typical terrain this reduces face count by 10-50×.
    //
    // Coordinate axes:
    //   normalAxis  — the axis perpendicular to the face (the slice axis)
    //   uAxis / vAxis — the two axes within the slice plane
    //
    //   fi  na  nd  ua  va   description
    //    0   1  +1   0   2   Top    (+Y)
    //    1   1  -1   0   2   Bottom (-Y)
    //    2   0  +1   2   1   Right  (+X)
    //    3   0  -1   2   1   Left   (-X)
    //    4   2  +1   0   1   Front  (+Z)
    //    5   2  -1   0   1   Back   (-Z)
    public static class VoxelMeshBuilder
    {
        // Axis layout per face direction.
        static readonly int[] s_na    = { 1, 1, 0, 0, 2, 2 };
        static readonly int[] s_nd    = { 1,-1, 1,-1, 1,-1 };
        static readonly int[] s_ua    = { 0, 0, 2, 2, 0, 0 };
        static readonly int[] s_va    = { 2, 2, 1, 1, 1, 1 };
        // Per-face ambient-occlusion-style brightness for cheap directional shading.
        static readonly float[] s_bright = { 1.00f, 0.40f, 0.70f, 0.70f, 0.85f, 0.85f };
        // Winding differs per face so outward normals are correct after RecalculateNormals.
        // flip=false: (u,v),(u,v+h),(u+w,v+h),(u+w,v)
        // flip=true:  (u,v),(u+w,v),(u+w,v+h),(u,v+h)
        static readonly bool[] s_flip = { false, true, false, true, true, false };

        public static Mesh Build(bool[,,] map, VoxelSettings s)
        {
            int W = s.width, H = s.height, D = s.depth;
            int[] dim = { W, H, D };

            var verts  = new List<Vector3>();
            var tris   = new List<int>();
            var colors = new List<Color>();

            // Reusable per-slice buffers (allocated once, reused across slices).
            // Maximum slice size is max(W*H, W*D, H*D).
            int maxU = Mathf.Max(W, D);
            int maxV = Mathf.Max(H, D);
            var mask = new Color?[maxU, maxV];
            var done = new bool[maxU,  maxV];

            for (int fi = 0; fi < 6; fi++)
            {
                int na = s_na[fi], nd = s_nd[fi];
                int ua = s_ua[fi], va = s_va[fi];
                float bright = s_bright[fi];
                bool  flip   = s_flip[fi];

                int sliceCount = dim[na];
                int uCount     = dim[ua];
                int vCount     = dim[va];

                for (int sl = 0; sl < sliceCount; sl++)
                {
                    // ── Build mask ───────────────────────────────────────────────
                    for (int u = 0; u < uCount; u++)
                    for (int v = 0; v < vCount; v++)
                    {
                        int x = Coord(na, ua, va, sl, u, v, 0);
                        int y = Coord(na, ua, va, sl, u, v, 1);
                        int z = Coord(na, ua, va, sl, u, v, 2);

                        if (!map[x, y, z]) { mask[u, v] = null; continue; }

                        // Is the neighbour in the face direction air (or out of bounds)?
                        int nx = x + (na == 0 ? nd : 0);
                        int ny = y + (na == 1 ? nd : 0);
                        int nz = z + (na == 2 ? nd : 0);
                        bool exposed = nx < 0 || nx >= W
                                    || ny < 0 || ny >= H
                                    || nz < 0 || nz >= D
                                    || !map[nx, ny, nz];

                        if (!exposed) { mask[u, v] = null; continue; }

                        Color c = HeightColor((float)y / H) * bright;
                        c.a = 1f;
                        mask[u, v] = c;
                        done[u, v] = false;
                    }

                    // ── Greedy sweep ─────────────────────────────────────────────
                    for (int u = 0; u < uCount; u++)
                    for (int v = 0; v < vCount; v++)
                    {
                        if (!mask[u, v].HasValue || done[u, v]) continue;

                        Color col = mask[u, v].Value;

                        // Extend along U.
                        int w = 1;
                        while (u + w < uCount
                            && mask[u+w, v].HasValue
                            && mask[u+w, v].Value == col
                            && !done[u+w, v])
                            w++;

                        // Extend along V — all w cells in the new row must match.
                        int h = 1;
                        while (v + h < vCount)
                        {
                            bool ok = true;
                            for (int du = 0; du < w && ok; du++)
                                ok = mask[u+du, v+h].HasValue
                                  && mask[u+du, v+h].Value == col
                                  && !done[u+du, v+h];
                            if (!ok) break;
                            h++;
                        }

                        // Mark rectangle as processed.
                        for (int du = 0; du < w; du++)
                        for (int dv = 0; dv < h; dv++)
                            done[u+du, v+dv] = true;

                        // Emit one quad for the entire w×h rectangle.
                        EmitQuad(verts, tris, colors, na, ua, va, nd, flip,
                                 sl, u, v, w, h, col);
                    }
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

        // ── Helpers ───────────────────────────────────────────────────────────────

        // Maps slice/u/v coords back to the world (x,y,z) component for the given axis.
        static int Coord(int na, int ua, int va, int sl, int u, int v, int axis)
        {
            if (axis == na) return sl;
            if (axis == ua) return u;
            return v; // axis == va
        }

        static Vector3 MakeVert(int na, int ua, int va, float slOff, float uOff, float vOff)
        {
            float[] c = { 0f, 0f, 0f };
            c[na] = slOff;
            c[ua] = uOff;
            c[va] = vOff;
            return new Vector3(c[0], c[1], c[2]);
        }

        // Appends 4 vertices, 6 indices, and 4 colours for a greedy-merged rectangle.
        static void EmitQuad(
            List<Vector3> verts, List<int> tris, List<Color> colors,
            int na, int ua, int va, int nd, bool flip,
            int sl, int u, int v, int w, int h, Color col)
        {
            // The face plane sits at sl+1 for positive normals, sl for negative.
            float slOff = sl + (nd > 0 ? 1f : 0f);

            Vector3 p0, p1, p2, p3;
            if (!flip)
            {
                // (u,v) → (u,v+h) → (u+w,v+h) → (u+w,v)
                p0 = MakeVert(na, ua, va, slOff, u,   v);
                p1 = MakeVert(na, ua, va, slOff, u,   v+h);
                p2 = MakeVert(na, ua, va, slOff, u+w, v+h);
                p3 = MakeVert(na, ua, va, slOff, u+w, v);
            }
            else
            {
                // (u,v) → (u+w,v) → (u+w,v+h) → (u,v+h)
                p0 = MakeVert(na, ua, va, slOff, u,   v);
                p1 = MakeVert(na, ua, va, slOff, u+w, v);
                p2 = MakeVert(na, ua, va, slOff, u+w, v+h);
                p3 = MakeVert(na, ua, va, slOff, u,   v+h);
            }

            int bi = verts.Count;
            verts.Add(p0); verts.Add(p1); verts.Add(p2); verts.Add(p3);
            tris.Add(bi); tris.Add(bi+1); tris.Add(bi+2);
            tris.Add(bi); tris.Add(bi+2); tris.Add(bi+3);
            colors.Add(col); colors.Add(col); colors.Add(col); colors.Add(col);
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
