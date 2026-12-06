using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    // Solid shapes gathered into one mesh, one submesh for each material that was used.
    // Every shape carries texture coordinates, so the mesh can wear a grain and a normal map.
    internal sealed class TrailKit
    {
        readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
        readonly List<Vector2> coords = new List<Vector2>();
        readonly List<int>[] faces;
        public TrailKit(int materials) { faces = new List<int>[materials]; for (int i = 0; i < materials; i++) faces[i] = new List<int>(); }

        void Add(Vector3 p, Vector3 n, float u, float v) { points.Add(p); normals.Add(n); coords.Add(new Vector2(u, v)); }

        // A round bar from a to b, closed at both ends.
        public void Tube(Vector3 a, Vector3 b, float ra, float rb, int sides, int material)
        {
            Vector3 axis = (b - a).normalized;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.right).normalized, w = Vector3.Cross(axis, u);
            var list = faces[material];
            int wall = points.Count;
            float round = Mathf.Max(1, Mathf.Round(Mathf.PI * (ra + rb) / .12f)), run = (b - a).magnitude / .12f;
            // A cone's wall leans along its axis.
            float slope = (ra - rb) / Mathf.Max(.0001f, (b - a).magnitude);
            for (int i = 0; i <= sides; i++)
            {
                float angle = i * Mathf.PI * 2f / sides;
                Vector3 r = u * Mathf.Cos(angle) + w * Mathf.Sin(angle), n = (r + axis * slope).normalized;
                Add(a + r * ra, n, i * round / sides, 0); Add(b + r * rb, n, i * round / sides, run);
            }
            for (int i = 0; i < sides; i++)
            {
                int k = wall + i * 2;
                list.Add(k); list.Add(k + 2); list.Add(k + 1); list.Add(k + 1); list.Add(k + 2); list.Add(k + 3);
            }
            for (int end = 0; end < 2; end++)
            {
                Vector3 centre = end == 0 ? a : b, n = end == 0 ? -axis : axis; float radius = end == 0 ? ra : rb;
                int hub = points.Count;
                Add(centre, n, .5f, .5f);
                for (int i = 0; i <= sides; i++)
                {
                    float angle = i * Mathf.PI * 2f / sides, c = Mathf.Cos(angle), s = Mathf.Sin(angle);
                    Add(centre + (u * c + w * s) * radius, n, .5f + c * radius / .12f, .5f + s * radius / .12f);
                }
                for (int i = 1; i <= sides; i++)
                {
                    list.Add(hub);
                    if (end == 0) { list.Add(hub + i + 1); list.Add(hub + i); }
                    else { list.Add(hub + i); list.Add(hub + i + 1); }
                }
            }
        }

        // Round bar along a line of points, with a ball of the same bar at every corner.
        public void Path(IList<Vector3> line, bool closed, float thick, int sides, int material)
        {
            int count = closed ? line.Count : line.Count - 1;
            for (int i = 0; i < count; i++) Tube(line[i], line[(i + 1) % line.Count], thick, thick, sides, material);
        }

        // A hoop of round bar about the axis.
        public void Ring(Vector3 centre, Vector3 axis, float radius, float thick, int links, int material, int sides = 8)
        {
            axis.Normalize();
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.right).normalized, w = Vector3.Cross(axis, u);
            var line = new Vector3[links];
            for (int i = 0; i < links; i++)
            {
                float a = i * Mathf.PI * 2f / links;
                line[i] = centre + (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * radius;
            }
            Path(line, true, thick, sides, material);
        }

        // A smooth sheet between two rows of points that run along +X, facing -Z.
        // The texture repeats every 1/tile metres along it and runs from v0 on the upper row to v1 on the lower.
        public void Strip(Vector3[] upper, Vector3[] lower, int material, float tile = 8f, float v0 = 0f, float v1 = 1f)
        {
            int k = points.Count, n = upper.Length;
            float run = 0;
            for (int i = 0; i < n; i++)
            {
                if (i > 0) run += (upper[i] - upper[i - 1]).magnitude;
                Vector3 along = upper[Mathf.Min(i + 1, n - 1)] - upper[Mathf.Max(i - 1, 0)];
                Vector3 normal = Vector3.Cross(along.normalized, (lower[i] - upper[i]).normalized).normalized;
                Add(upper[i], normal, run * tile, v0); Add(lower[i], normal, run * tile, v1);
            }
            var list = faces[material];
            for (int i = 0; i < n - 1; i++)
            {
                int a = k + i * 2;
                list.Add(a); list.Add(a + 2); list.Add(a + 1); list.Add(a + 2); list.Add(a + 3); list.Add(a + 1);
            }
        }

        // A smooth skin over rows of points, facing away from the point inside it.
        // closed: every row runs right round and meets itself.
        public void Grid(Vector3[][] rows, bool closed, int material, Vector3 inside, float tileU = 8f, float tileV = 8f)
        {
            int n = rows.Length, m = rows[0].Length, cols = closed ? m + 1 : m, k = points.Count;
            var facing = new Vector3[n, m];
            float away = 0;
            for (int r = 0; r < n; r++) for (int c = 0; c < m; c++)
            {
                Vector3 across = rows[r][closed ? (c + 1) % m : Mathf.Min(c + 1, m - 1)] - rows[r][closed ? (c + m - 1) % m : Mathf.Max(c - 1, 0)];
                Vector3 along = rows[Mathf.Min(r + 1, n - 1)][c] - rows[Mathf.Max(r - 1, 0)][c];
                facing[r, c] = Vector3.Cross(across.normalized, along.normalized).normalized;
                away += Vector3.Dot(facing[r, c], rows[r][c] - inside);
            }
            bool flip = away < 0;
            float v = 0;
            for (int r = 0; r < n; r++)
            {
                if (r > 0) v += (rows[r][m / 4] - rows[r - 1][m / 4]).magnitude;
                float u = 0;
                for (int c = 0; c < cols; c++)
                {
                    int at = c % m;
                    if (c > 0) u += (rows[r][at] - rows[r][c - 1]).magnitude;
                    Add(rows[r][at], flip ? -facing[r, at] : facing[r, at], u * tileU, v * tileV);
                }
            }
            var list = faces[material];
            for (int r = 0; r < n - 1; r++) for (int c = 0; c < cols - 1; c++)
            {
                int a = k + r * cols + c, b = a + 1, d = a + cols, e = d + 1;
                if (flip) { list.Add(a); list.Add(d); list.Add(b); list.Add(b); list.Add(d); list.Add(e); }
                else { list.Add(a); list.Add(b); list.Add(d); list.Add(b); list.Add(e); list.Add(d); }
            }
        }

        public void Slab(Vector3 centre, Quaternion turn, Vector3 size, int material)
        {
            Vector3 x = turn * Vector3.right * (size.x * .5f), y = turn * Vector3.up * (size.y * .5f), z = turn * Vector3.forward * (size.z * .5f);
            Face(centre + x, z, y, material); Face(centre - x, y, z, material);
            Face(centre + y, x, z, material); Face(centre - y, z, x, material);
            Face(centre + z, y, x, material); Face(centre - z, x, y, material);
        }

        // Faces along cross(v, u).
        void Face(Vector3 centre, Vector3 u, Vector3 v, int material)
        {
            int k = points.Count;
            // Small faces: the cross of two short edges is too short to normalise.
            Vector3 n = Vector3.Cross(v.normalized, u.normalized).normalized;
            float w = u.magnitude / .06f, h = v.magnitude / .06f;
            Add(centre - u - v, n, 0, 0); Add(centre - u + v, n, 0, h); Add(centre + u + v, n, w, h); Add(centre + u - v, n, w, 0);
            var list = faces[material];
            list.Add(k); list.Add(k + 1); list.Add(k + 2); list.Add(k); list.Add(k + 2); list.Add(k + 3);
        }

        // Only the materials that were used get a submesh; worn lists them in the same order.
        public Mesh Bake(string name, Material[] all, out Material[] worn)
        {
            var mesh = new Mesh { name = name };
            if (points.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetUVs(0, coords);
            var used = new List<Material>();
            for (int i = 0; i < faces.Length; i++) if (faces[i].Count > 0) used.Add(all[i]);
            mesh.subMeshCount = used.Count;
            for (int i = 0, slot = 0; i < faces.Length; i++) if (faces[i].Count > 0) mesh.SetTriangles(faces[i], slot++);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            worn = used.ToArray();
            return mesh;
        }
    }
}
