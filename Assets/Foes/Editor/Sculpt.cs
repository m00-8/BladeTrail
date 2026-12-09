using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail.Foes
{
    // Sculpting from distance fields: shapes are blended and carved as solids, then skinned with a dense,
    // smooth-shaded mesh (surface nets). Occlusion from the field itself goes into vertex alpha.
    public static class Sculpt
    {
        public delegate float Field(Vector3 p);
        // Colour of the surface at p with normal n, and which material it belongs to.
        public delegate Color Paint(Vector3 p, Vector3 n, out int material);

        // ---------------------------------------------------------------- solids

        public static float Sphere(Vector3 p, Vector3 c, float r) => (p - c).magnitude - r;
        public static float Ell(Vector3 p, Vector3 c, Vector3 r)
        {
            Vector3 q = p - c;
            float k = new Vector3(q.x / r.x, q.y / r.y, q.z / r.z).magnitude;
            return (k - 1) * Mathf.Min(r.x, Mathf.Min(r.y, r.z));
        }
        public static float Box(Vector3 p, Vector3 c, Vector3 half, float round)
        {
            Vector3 q = p - c;
            q = new Vector3(Mathf.Abs(q.x) - half.x + round, Mathf.Abs(q.y) - half.y + round, Mathf.Abs(q.z) - half.z + round);
            float outside = new Vector3(Mathf.Max(q.x, 0), Mathf.Max(q.y, 0), Mathf.Max(q.z, 0)).magnitude;
            return outside + Mathf.Min(Mathf.Max(q.x, Mathf.Max(q.y, q.z)), 0) - round;
        }
        // A capsule whose radius runs from ra at a to rb at b.
        public static float Cap(Vector3 p, Vector3 a, Vector3 b, float ra, float rb)
        {
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - a - ab * t).magnitude - Mathf.Lerp(ra, rb, t);
        }
        public static float Cap(Vector3 p, Vector3 a, Vector3 b, float r) => Cap(p, a, b, r, r);
        public static float Smin(float a, float b, float k)
        {
            float h = Mathf.Max(k - Mathf.Abs(a - b), 0) / k;
            return Mathf.Min(a, b) - h * h * k * .25f;
        }
        public static float Triangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            Vector2 e0 = b - a, e1 = c - b, e2 = a - c, v0 = p - a, v1 = p - b, v2 = p - c;
            Vector2 q0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / e0.sqrMagnitude);
            Vector2 q1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / e1.sqrMagnitude);
            Vector2 q2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / e2.sqrMagnitude);
            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            float d = Mathf.Min(q0.sqrMagnitude, Mathf.Min(q1.sqrMagnitude, q2.sqrMagnitude));
            float side = Mathf.Min(s * (v0.x * e0.y - v0.y * e0.x), Mathf.Min(s * (v1.x * e1.y - v1.y * e1.x), s * (v2.x * e2.y - v2.y * e2.x)));
            return -Mathf.Sqrt(d) * Mathf.Sign(side);
        }

        // ---------------------------------------------------------------- noise

        public static float Hash(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)z * 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xffffff) / 16777216f;
            }
        }
        public static float Noise(Vector3 p)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float fx = p.x - x, fy = p.y - y, fz = p.z - z;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
            float a = Mathf.Lerp(Mathf.Lerp(Hash(x, y, z), Hash(x + 1, y, z), fx), Mathf.Lerp(Hash(x, y + 1, z), Hash(x + 1, y + 1, z), fx), fy);
            float b = Mathf.Lerp(Mathf.Lerp(Hash(x, y, z + 1), Hash(x + 1, y, z + 1), fx), Mathf.Lerp(Hash(x, y + 1, z + 1), Hash(x + 1, y + 1, z + 1), fx), fy);
            return Mathf.Lerp(a, b, fz);
        }
        public static float Fbm(Vector3 p, int octaves)
        {
            float sum = 0, weight = .5f, total = 0;
            for (int i = 0; i < octaves; i++) { sum += Noise(p) * weight; total += weight; p = p * 2.03f + new Vector3(17.1f, 9.2f, 5.7f); weight *= .5f; }
            return sum / total;
        }
        // Distances to the nearest and second nearest cell point, and a random number that belongs to the nearest cell.
        public static void Cells(Vector3 p, out float f1, out float f2, out float id)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            f1 = f2 = 9; id = 0;
            for (int k = -1; k <= 1; k++) for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
            {
                int cx = x + i, cy = y + j, cz = z + k;
                var point = new Vector3(cx + Hash(cx, cy, cz), cy + Hash(cx + 31, cy + 7, cz), cz + Hash(cx, cy + 13, cz + 57));
                float d = (point - p).magnitude;
                if (d < f1) { f2 = f1; f1 = d; id = Hash(cx + 5, cy + 3, cz + 11); }
                else if (d < f2) f2 = d;
            }
        }
        // Hewn rock: plates that stand a little proud or shy of each other, grooves between them, and a rough grain.
        // Returns what to add to a distance; groove is 1 on the lines between plates.
        public static float Rock(Vector3 p, float scale, float depth, out float groove)
        {
            Cells(p * scale, out float f1, out float f2, out float id);
            groove = Mathf.Clamp01(1 - (f2 - f1) / .14f);
            float grain = Fbm(p * scale * 2.6f, 3) - .5f;
            return ((id - .5f) * .55f + groove * groove * .5f - grain * .5f) * depth;
        }

        // ---------------------------------------------------------------- skin

        static readonly int[,] corner = { { 0, 0, 0 }, { 1, 0, 0 }, { 0, 1, 0 }, { 1, 1, 0 }, { 0, 0, 1 }, { 1, 0, 1 }, { 0, 1, 1 }, { 1, 1, 1 } };
        static readonly int[,] edge = { { 0, 1 }, { 2, 3 }, { 4, 5 }, { 6, 7 }, { 0, 2 }, { 1, 3 }, { 4, 6 }, { 5, 7 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 } };

        // occlusion is how far along the normal to look for nearby surface; 0 leaves the alpha at 1.
        public static Mesh Build(string name, Vector3 min, Vector3 max, float cell, Vector3 pivot, Field field, Paint paint, int materials, float occlusion)
        {
            int nx = Mathf.CeilToInt((max.x - min.x) / cell) + 1, ny = Mathf.CeilToInt((max.y - min.y) / cell) + 1, nz = Mathf.CeilToInt((max.z - min.z) / cell) + 1;
            var value = new float[nx * ny * nz];
            // Away from the surface only the sign matters. The field is read first on a lattice Coarse
            // cells apart, and exactly only where the surface may pass; elsewhere the lattice is blended.
            const int Coarse = 4;
            int mx = (nx - 1) / Coarse + 2, my = (ny - 1) / Coarse + 2, mz = (nz - 1) / Coarse + 2;
            var rough = new float[mx * my * mz];
            for (int z = 0; z < mz; z++) for (int y = 0; y < my; y++) for (int x = 0; x < mx; x++)
                rough[(z * my + y) * mx + x] = field(min + new Vector3(x, y, z) * (cell * Coarse));
            float band = cell * Coarse * 2.5f;
            for (int z = 0; z < nz; z++)
            {
                int iz = z / Coarse; float tz = (z - iz * Coarse) / (float)Coarse;
                for (int y = 0; y < ny; y++)
                {
                    int iy = y / Coarse; float ty = (y - iy * Coarse) / (float)Coarse;
                    for (int x = 0; x < nx; x++)
                    {
                        int ix = x / Coarse; float tx = (x - ix * Coarse) / (float)Coarse;
                        int o = (iz * my + iy) * mx + ix, sy = mx, sz = mx * my;
                        float a = Mathf.Lerp(Mathf.Lerp(rough[o], rough[o + 1], tx), Mathf.Lerp(rough[o + sy], rough[o + sy + 1], tx), ty);
                        float b = Mathf.Lerp(Mathf.Lerp(rough[o + sz], rough[o + sz + 1], tx), Mathf.Lerp(rough[o + sz + sy], rough[o + sz + sy + 1], tx), ty);
                        float blend = Mathf.Lerp(a, b, tz);
                        value[(z * ny + y) * nx + x] = Mathf.Abs(blend) > band ? blend : field(min + new Vector3(x, y, z) * cell);
                    }
                }
            }
            int cx = nx - 1, cy = ny - 1, cz = nz - 1;
            var vertexOf = new int[cx * cy * cz];
            var points = new List<Vector3>(60000);
            var at = new float[8];
            for (int z = 0; z < cz; z++) for (int y = 0; y < cy; y++) for (int x = 0; x < cx; x++)
            {
                int inside = 0;
                for (int i = 0; i < 8; i++)
                {
                    at[i] = value[((z + corner[i, 2]) * ny + y + corner[i, 1]) * nx + x + corner[i, 0]];
                    if (at[i] < 0) inside++;
                }
                int slot = (z * cy + y) * cx + x;
                if (inside == 0 || inside == 8) { vertexOf[slot] = -1; continue; }
                Vector3 sum = Vector3.zero; int crossings = 0;
                for (int e = 0; e < 12; e++)
                {
                    int a = edge[e, 0], b = edge[e, 1];
                    if ((at[a] < 0) == (at[b] < 0)) continue;
                    float t = at[a] / (at[a] - at[b]);
                    sum += Vector3.Lerp(new Vector3(corner[a, 0], corner[a, 1], corner[a, 2]), new Vector3(corner[b, 0], corner[b, 1], corner[b, 2]), t);
                    crossings++;
                }
                vertexOf[slot] = points.Count;
                points.Add(min + (new Vector3(x, y, z) + sum / crossings) * cell);
            }

            var triangles = new List<int>[materials];
            for (int i = 0; i < materials; i++) triangles[i] = new List<int>(60000);
            float eps = cell * .5f;
            System.Func<Vector3, Vector3> gradient = p => new Vector3(
                field(p + Vector3.right * eps) - field(p - Vector3.right * eps),
                field(p + Vector3.up * eps) - field(p - Vector3.up * eps),
                field(p + Vector3.forward * eps) - field(p - Vector3.forward * eps)).normalized;
            System.Action<int, int, int, int> quad = (a, b, c, d) =>
            {
                if (a < 0 || b < 0 || c < 0 || d < 0) return;
                Vector3 centre = (points[a] + points[b] + points[c] + points[d]) * .25f;
                Vector3 n = gradient(centre);
                Vector3 face = Vector3.Cross(points[b] - points[a], points[c] - points[a]) + Vector3.Cross(points[c] - points[a], points[d] - points[a]);
                if (Vector3.Dot(face, n) < 0) { int swap = b; b = d; d = swap; }
                paint(centre, n, out int m);
                var list = triangles[Mathf.Clamp(m, 0, materials - 1)];
                list.Add(a); list.Add(b); list.Add(c); list.Add(a); list.Add(c); list.Add(d);
            };
            System.Func<int, int, int, int> cellAt = (x, y, z) => vertexOf[(z * cy + y) * cx + x];
            for (int z = 1; z < cz; z++) for (int y = 1; y < cy; y++) for (int x = 0; x < cx; x++)
                if ((value[(z * ny + y) * nx + x] < 0) != (value[(z * ny + y) * nx + x + 1] < 0))
                    quad(cellAt(x, y - 1, z - 1), cellAt(x, y, z - 1), cellAt(x, y, z), cellAt(x, y - 1, z));
            for (int z = 1; z < cz; z++) for (int y = 0; y < cy; y++) for (int x = 1; x < cx; x++)
                if ((value[(z * ny + y) * nx + x] < 0) != (value[(z * ny + y + 1) * nx + x] < 0))
                    quad(cellAt(x - 1, y, z - 1), cellAt(x, y, z - 1), cellAt(x, y, z), cellAt(x - 1, y, z));
            for (int z = 0; z < cz; z++) for (int y = 1; y < cy; y++) for (int x = 1; x < cx; x++)
                if ((value[(z * ny + y) * nx + x] < 0) != (value[((z + 1) * ny + y) * nx + x] < 0))
                    quad(cellAt(x - 1, y - 1, z), cellAt(x, y - 1, z), cellAt(x, y, z), cellAt(x - 1, y, z));

            int count = points.Count;
            var normals = new Vector3[count]; var colours = new Color32[count]; var uv = new Vector2[count]; var local = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                Vector3 p = points[i], n = gradient(p);
                normals[i] = n;
                Color c = paint(p, n, out _);
                float open = occlusion > 0 ? Mathf.Clamp01(field(p + n * occlusion) / occlusion) : 1;
                c.a = Mathf.Lerp(.28f, 1f, open * open);
                colours[i] = c;
                float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                uv[i] = ax > ay && ax > az ? new Vector2(p.z, p.y) : ay > az ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y);
                local[i] = p - pivot;
            }
            var mesh = new Mesh { name = name };
            if (count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = local; mesh.normals = normals; mesh.colors32 = colours; mesh.uv = uv;
            mesh.subMeshCount = materials;
            for (int i = 0; i < materials; i++) mesh.SetTriangles(triangles[i], i);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }
    }
}
