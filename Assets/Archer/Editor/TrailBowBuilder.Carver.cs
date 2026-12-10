#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail.Editors
{
    public static partial class TrailBowBuilder
    {
        // The tool the bow of cleansing is cut with. Where the Pen above draws plain tubes, this one skins
        // any grid of points and works the normals out from the surface itself, so a moulding, a taper or a
        // curl is lit as it is shaped; a crease can be left along the grid either way. Every point carries a
        // colour as well, which the bow's own shaders read: on gold it is the shade in a hollow, on crystal
        // how brightly it is lit and how far along the limb it lies, on a feather its shade and how near the
        // tip it is.
        sealed class Carver
        {
            readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
            readonly List<Vector2> coords = new List<Vector2>();
            readonly List<Color> inks = new List<Color>();
            readonly List<int>[] faces;
            public Color Ink = Color.white;

            public Carver(int parts) { faces = new List<int>[parts]; for (int i = 0; i < parts; i++) faces[i] = new List<int>(); }
            // A direction made a unit long. Vector3.normalized gives nothing at all for anything shorter than a
            // hundredth of a millimetre, which the product of two edges of a fine wire or a small stone is.
            static Vector3 Unit(Vector3 v)
            {
                double m = Math.Sqrt((double)v.x * v.x + (double)v.y * v.y + (double)v.z * v.z);
                return m > 0 ? new Vector3((float)(v.x / m), (float)(v.y / m), (float)(v.z / m)) : Vector3.zero;
            }

            public int Triangles { get { int n = 0; foreach (var f in faces) n += f.Count / 3; return n; } }

            public int Add(Vector3 p, Vector3 n, Vector2 uv) { return Add(p, n, uv, Ink); }
            public int Add(Vector3 p, Vector3 n, Vector2 uv, Color ink)
            {
                points.Add(p); normals.Add(n); coords.Add(uv); inks.Add(ink);
                return points.Count - 1;
            }

            // Unity's front face is clockwise; the winding is picked from the normals.
            public void Tri(int a, int b, int c, int part)
            {
                Vector3 facing = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
                if (facing.sqrMagnitude < 1e-22f) return;
                if (Vector3.Dot(facing, normals[a] + normals[b] + normals[c]) < 0) { int swap = b; b = c; c = swap; }
                faces[part].Add(a); faces[part].Add(b); faces[part].Add(c);
            }

            // A flat face of its own, turned away from `inside`.
            public void Facet(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, int part)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-22f) return;
                n = Unit(n);
                if (Vector3.Dot(n, (a + b + c) / 3 - inside) < 0) n = -n;
                int i = Add(a, n, new Vector2(0, 0)), j = Add(b, n, new Vector2(1, 0)), k = Add(c, n, new Vector2(.5f, 1));
                Tri(i, j, k, part);
            }

            public void Facet(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside, int part)
            {
                Vector3 n = Vector3.Cross(c - a, d - b);
                if (n.sqrMagnitude < 1e-22f) return;
                n = Unit(n);
                if (Vector3.Dot(n, (a + b + c + d) / 4 - inside) < 0) n = -n;
                int i = Add(a, n, new Vector2(0, 0)), j = Add(b, n, new Vector2(1, 0)), k = Add(c, n, new Vector2(1, 1)), l = Add(d, n, new Vector2(0, 1));
                Tri(i, j, k, part); Tri(i, k, l, part);
            }

            // ---- the skin ----------------------------------------------------------------

            // A grid of points made into a surface: rings[i][j], closed round each ring when `around`.
            // Normals come from the surface. A ring listed in sharpRow, or a column in sharpCol, is a crease.
            // A closed skin faces away from its own middle, taken over the whole of it so that a flat end
            // or a hollow in its section faces the right way too, and inwards when `flip` (a lining); an
            // open sheet faces the way its grid winds, turned over when `flip`.
            public void Skin(Vector3[][] rings, bool around, int part, bool capStart = false, bool capEnd = false,
                bool[] sharpCol = null, bool[] sharpRow = null, bool flip = false,
                Func<int, int, Color> ink = null, Func<int, int, Vector2> uv = null)
            {
                int rows = rings.Length, cols = rings[0].Length;
                if (rows < 2 || cols < 2) return;
                int across = around ? cols : cols - 1;
                var sum = new Dictionary<long, Vector3>();
                Func<int, int, int, int, long> key = (r, c, cs, rs) => ((long)r * 4096 + c) * 4 + cs * 2 + rs;
                Func<int, int, int, int, long> corner = (r, c, i, j) =>
                    key(r, c, sharpCol != null && sharpCol[c] && c == j ? 1 : 0, sharpRow != null && sharpRow[r] && r == i ? 1 : 0);
                var middles = new Vector3[rows];
                for (int i = 0; i < rows; i++) { Vector3 m = Vector3.zero; foreach (var p in rings[i]) m += p; middles[i] = m / cols; }
                var facing = new Vector3[rows - 1, across];
                double lean = 0;
                for (int i = 0; i < rows - 1; i++)
                    for (int j = 0; j < across; j++)
                    {
                        int j1 = (j + 1) % cols;
                        Vector3 a = rings[i][j], b = rings[i][j1], c = rings[i + 1][j1], d = rings[i + 1][j];
                        Vector3 n = Vector3.Cross(c - a, d - b);
                        facing[i, j] = n;
                        if (around) lean += Vector3.Dot(n, (a + b + c + d) * .25f - (middles[i] + middles[i + 1]) * .5f);
                    }
                bool over = around ? (lean < 0) != flip : flip;
                for (int i = 0; i < rows - 1; i++)
                    for (int j = 0; j < across; j++)
                    {
                        int j1 = (j + 1) % cols;
                        Vector3 n = over ? -facing[i, j] : facing[i, j];
                        foreach (long k in new[] { corner(i, j, i, j), corner(i, j1, i, j), corner(i + 1, j1, i, j), corner(i + 1, j, i, j) })
                        {
                            Vector3 had; sum.TryGetValue(k, out had); sum[k] = had + n;
                        }
                    }
                var made = new Dictionary<long, int>();
                Func<int, int, int, int, int> vertex = (r, c, i, j) =>
                {
                    long k = corner(r, c, i, j); int index;
                    if (made.TryGetValue(k, out index)) return index;
                    Vector3 n = sum[k];
                    if (n.sqrMagnitude < 1e-24f) n = around ? rings[r][c] - middles[r] : Vector3.up;
                    index = Add(rings[r][c], Unit(n), uv != null ? uv(r, c) : new Vector2((float)c / cols, (float)r / (rows - 1)), ink != null ? ink(r, c) : Ink);
                    made[k] = index;
                    return index;
                };
                for (int i = 0; i < rows - 1; i++)
                    for (int j = 0; j < across; j++)
                    {
                        int j1 = (j + 1) % cols;
                        int a = vertex(i, j, i, j), b = vertex(i, j1, i, j), c = vertex(i + 1, j1, i, j), d = vertex(i + 1, j, i, j);
                        Tri(a, b, c, part); Tri(a, c, d, part);
                    }
                if (!around) return;
                if (capStart) Cap(rings[0], (middles[0] - middles[1]).normalized, part, ink != null ? ink(0, 0) : Ink);
                if (capEnd) Cap(rings[rows - 1], (middles[rows - 1] - middles[rows - 2]).normalized, part, ink != null ? ink(rows - 1, 0) : Ink);
            }

            public void Cap(Vector3[] ring, Vector3 outward, int part, Color ink)
            {
                Vector3 middle = Vector3.zero;
                foreach (var p in ring) middle += p;
                middle /= ring.Length;
                int first = points.Count;
                foreach (var p in ring) Add(p, outward, new Vector2(.5f, .5f), ink);
                int hub = Add(middle, outward, new Vector2(.5f, .5f), ink);
                for (int i = 0; i < ring.Length; i++) Tri(hub, first + i, first + (i + 1) % ring.Length, part);
            }

            // ---- shapes made with it -------------------------------------------------------

            public static Vector3[] Loop(Vector3 at, Vector3 u, Vector3 v, float a, float b, int sides, float turn = 0)
            {
                var ring = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float t = turn + i * Mathf.PI * 2 / sides;
                    ring[i] = at + u * (a * Mathf.Cos(t)) + v * (b * Mathf.Sin(t));
                }
                return ring;
            }

            public static Vector3[] Section(Vector3 at, Vector3 u, Vector3 v, Vector2[] shape, float su, float sv)
            {
                var ring = new Vector3[shape.Length];
                for (int i = 0; i < shape.Length; i++) ring[i] = at + u * (shape[i].x * su) + v * (shape[i].y * sv);
                return ring;
            }

            // The section's own axes carried along a line of points without twisting.
            public static void Carry(IList<Vector3> line, Vector3 hint, out Vector3[] along, out Vector3[] u, out Vector3[] v)
            {
                int n = line.Count;
                along = new Vector3[n]; u = new Vector3[n]; v = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    Vector3 t = line[Mathf.Min(n - 1, i + 1)] - line[Mathf.Max(0, i - 1)];
                    along[i] = t.sqrMagnitude > 1e-20f ? t.normalized : (i > 0 ? along[i - 1] : Vector3.up);
                    Vector3 from = i == 0 ? hint : u[i - 1];
                    Vector3 across = from - along[i] * Vector3.Dot(from, along[i]);
                    if (across.sqrMagnitude < 1e-12f) across = Vector3.Cross(along[i], Mathf.Abs(along[i].y) < .9f ? Vector3.up : Vector3.right);
                    u[i] = across.normalized;
                    v[i] = Vector3.Cross(along[i], u[i]);
                }
            }

            public static float[] Travelled(IList<Vector3> line)
            {
                var d = new float[line.Count];
                for (int i = 1; i < line.Count; i++) d[i] = d[i - 1] + Vector3.Distance(line[i - 1], line[i]);
                return d;
            }

            // A round wire along a line, as thick at each part of the way (0 to 1) as asked.
            public void Wire(IList<Vector3> line, Func<float, float> radius, int sides, int part, Vector3 hint = default(Vector3), bool caps = true)
            {
                if (line.Count < 2) return;
                Vector3[] along, u, v;
                Carry(line, hint == default(Vector3) ? Vector3.right : hint, out along, out u, out v);
                var run = Travelled(line); float total = Mathf.Max(1e-6f, run[line.Count - 1]);
                var rings = new Vector3[line.Count][];
                for (int i = 0; i < line.Count; i++)
                {
                    float r = Mathf.Max(.00002f, radius(run[i] / total));
                    rings[i] = Loop(line[i], u[i], v[i], r, r, sides);
                }
                Skin(rings, true, part, caps, caps);
            }

            // A section of any shape carried along a line: section x lies along `u`, y along `v`.
            public void Sweep(IList<Vector3> line, Vector3 hint, Vector2[] shape, Func<float, float> scale, int part, bool[] sharp = null, bool caps = true, bool loop = false)
            {
                Vector3[] along, u, v;
                Carry(line, hint, out along, out u, out v);
                var run = Travelled(line); float total = Mathf.Max(1e-6f, run[line.Count - 1]);
                int n = line.Count + (loop ? 1 : 0);
                var rings = new Vector3[n][];
                for (int i = 0; i < n; i++)
                {
                    int k = i % line.Count;
                    float s = scale != null ? scale(run[k] / total) : 1;
                    rings[i] = Section(line[k], u[k], v[k], shape, s, s);
                }
                Skin(rings, true, part, caps && !loop, caps && !loop, sharp);
            }

            // A section carried round a flat curve: section x points to the curve's own left (inwards on a
            // ring drawn anticlockwise about `axis`), y along `axis`. The curve closes when `loop`.
            public void Mould(IList<Vector3> line, Vector3 axis, Vector2[] shape, Func<float, float> scale, int part, bool[] sharp = null, bool loop = false, bool caps = true)
            {
                int count = line.Count, n = count + (loop ? 1 : 0);
                var run = Travelled(line); float total = Mathf.Max(1e-6f, run[count - 1]);
                var rings = new Vector3[n][];
                for (int i = 0; i < n; i++)
                {
                    int k = i % count;
                    Vector3 next = line[loop ? (k + 1) % count : Mathf.Min(count - 1, k + 1)], last = line[loop ? (k + count - 1) % count : Mathf.Max(0, k - 1)];
                    Vector3 along = (next - last).normalized, inward = Vector3.Cross(axis, along).normalized;
                    float s = scale != null ? scale(run[k] / total) : 1;
                    rings[i] = Section(line[k], inward, axis, shape, s, s);
                }
                Skin(rings, true, part, caps && !loop, caps && !loop, sharp);
            }

            // Turned on a lathe about `axis` through `origin`: profile x is the radius, y the height.
            // Two profile points in the same place leave a crease.
            public void Lathe(Vector3 origin, Vector3 axis, Vector3 u, IList<Vector2> profile, int sides, int part, bool capStart = false, bool capEnd = false, float squash = 1)
            {
                Vector3 v = Vector3.Cross(axis, u).normalized;
                var kept = new List<Vector2>(); var sharp = new List<bool>();
                for (int i = 0; i < profile.Count; i++)
                {
                    if (i > 0 && (profile[i] - profile[i - 1]).sqrMagnitude < 1e-14f) { sharp[sharp.Count - 1] = true; continue; }
                    kept.Add(profile[i]); sharp.Add(false);
                }
                var rings = new Vector3[kept.Count][];
                for (int i = 0; i < kept.Count; i++) rings[i] = Loop(origin + axis * kept[i].y, u, v, Mathf.Max(.00002f, kept[i].x), Mathf.Max(.00002f, kept[i].x) * squash, sides);
                Skin(rings, true, part, capStart, capEnd, null, sharp.ToArray());
            }

            // A string of small beads along a line, `pitch` apart.
            public void Beads(IList<Vector3> line, float radius, float pitch, int part, Vector3 hint = default(Vector3), bool loop = false)
            {
                var even = Evenly(line, pitch * .5f, loop, 2);
                if (even.Count < 3) return;
                Vector3[] along, u, v;
                Carry(even, hint == default(Vector3) ? Vector3.right : hint, out along, out u, out v);
                int n = even.Count + (loop ? 1 : 0);
                var rings = new Vector3[n][];
                for (int i = 0; i < n; i++)
                {
                    int k = i % even.Count;
                    float r = radius * (i % 2 == 1 ? 1 : .42f);
                    rings[i] = Loop(even[k], u[k], v[k], r, r, 6);
                }
                Skin(rings, true, part, !loop, !loop);
            }

            // A ball.
            public void Ball(Vector3 at, float radius, int part, int sides = 8, int bands = 5)
            {
                var rings = new Vector3[bands + 1][];
                for (int i = 0; i <= bands; i++)
                {
                    float a = Mathf.PI * i / bands, r = Mathf.Max(.00002f, radius * Mathf.Sin(a));
                    rings[i] = Loop(at - Vector3.up * (radius * Mathf.Cos(a)), Vector3.right, Vector3.forward, r, r, sides);
                }
                Skin(rings, true, part);
            }

            // A cut stone: a girdle of `sides` points with a point above and below it, every face flat.
            public void Stone(Vector3 at, Vector3 axis, Vector3 u, float radius, float above, float below, int sides, int part, float squash = 1, float table = 0)
            {
                Vector3 v = Vector3.Cross(axis, u).normalized;
                var girdle = Loop(at, u, v, radius, radius * squash, sides);
                Vector3 top = at + axis * above, bottom = at - axis * below;
                for (int i = 0; i < sides; i++)
                {
                    Vector3 a = girdle[i], b = girdle[(i + 1) % sides];
                    if (table > 0)
                    {
                        // The crown is cut off flat: a table with a facet down to each side of the girdle.
                        Vector3 ta = Vector3.Lerp(top, a, table), tb = Vector3.Lerp(top, b, table);
                        ta += axis * Vector3.Dot(top - ta, axis); tb += axis * Vector3.Dot(top - tb, axis);
                        Facet(a, b, tb, ta, at, part);
                        Facet(ta, tb, top, at, part);
                    }
                    else Facet(a, b, top, at, part);
                    Facet(b, a, bottom, at, part);
                }
            }

            // A star of four rays cut from a stone or beaten from a plate: flat in the plane of `up` and
            // `right`, highest at its middle, every face flat. The rays reach `tall` up and down and
            // `broad` to the sides; `waist` is how far out the notches between them lie.
            public void Star(Vector3 at, Vector3 up, Vector3 right, float tall, float broad, float waist, float thick, int part, float down = -1)
            {
                Vector3 n = Vector3.Cross(right, up).normalized;
                if (down < 0) down = tall;
                Vector3[] tips = { at + up * tall, at + right * broad, at - up * down, at - right * broad };
                Vector3[] notch = new Vector3[4];
                for (int i = 0; i < 4; i++)
                {
                    Vector3 a = (tips[i] - at).normalized, b = (tips[(i + 1) % 4] - at).normalized;
                    notch[i] = at + (a + b).normalized * waist;
                }
                foreach (float side in new[] { 1f, -1f })
                {
                    Vector3 crown = at + n * (thick * side);
                    for (int i = 0; i < 4; i++)
                    {
                        Facet(crown, tips[i], notch[i], at, part);
                        Facet(crown, notch[i], tips[(i + 1) % 4], at, part);
                    }
                }
            }

            // One ray by itself: a thin blade from a base to a point, ridged down the middle of both faces.
            public void Spike(Vector3 from, Vector3 to, Vector3 face, float half, float ridge, int part)
            {
                Vector3 along = (to - from).normalized, side = Vector3.Cross(face, along).normalized;
                Vector3 l = from - side * half, r = from + side * half, middle = (from + to) * .5f;
                foreach (float s in new[] { 1f, -1f })
                {
                    Vector3 crest = from + face * (ridge * s);
                    Facet(l, crest, to, middle, part);
                    Facet(crest, r, to, middle, part);
                    Facet(l, r, crest, from + along * .0001f, part);
                }
            }

            // A thin plate between two edges of as many points each, facing[i] the way it faces at each
            // pair, closed round its rim and a little rounded towards its edges.
            public void Leaf(Vector3[] a, Vector3[] b, Vector3[] facing, float thick, int part, Func<int, Color> ink = null)
            {
                int rows = a.Length;
                for (int side = -1; side <= 1; side += 2)
                {
                    int first = points.Count;
                    for (int i = 0; i < rows; i++)
                    {
                        Vector3 face = facing[i] * side, spread = a[i] - b[i];
                        spread = spread.sqrMagnitude > 1e-10f ? spread / spread.magnitude : Vector3.zero;
                        float v = rows > 1 ? (float)i / (rows - 1) : 0;
                        Color c = ink != null ? ink(i) : Ink;
                        Add(a[i] + face * (thick * .5f), (face + spread * .5f).normalized, new Vector2(0, v), c);
                        Add(b[i] + face * (thick * .5f), (face - spread * .5f).normalized, new Vector2(1, v), c);
                    }
                    for (int i = 0; i < rows - 1; i++)
                    {
                        int k = first + i * 2;
                        Tri(k, k + 1, k + 2, part); Tri(k + 1, k + 3, k + 2, part);
                    }
                }
                for (int edge = 0; edge < 2; edge++)
                {
                    var line = edge == 0 ? a : b; var other = edge == 0 ? b : a;
                    int first = points.Count;
                    for (int i = 0; i < rows; i++)
                    {
                        Vector3 away = line[i] - other[i];
                        if (away.sqrMagnitude < 1e-10f) away = line[i] - line[i == 0 ? 1 : i - 1];
                        away -= facing[i] * Vector3.Dot(away, facing[i]);
                        away = away.sqrMagnitude > 1e-16f ? away / away.magnitude : facing[i];
                        float v = rows > 1 ? (float)i / (rows - 1) : 0;
                        Color c = ink != null ? ink(i) : Ink;
                        Add(line[i] + facing[i] * (thick * .5f), away, new Vector2(0, v), c);
                        Add(line[i] - facing[i] * (thick * .5f), away, new Vector2(.1f, v), c);
                    }
                    for (int i = 0; i < rows - 1; i++)
                    {
                        int k = first + i * 2;
                        Tri(k, k + 1, k + 2, part); Tri(k + 1, k + 3, k + 2, part);
                    }
                }
            }

            public Mesh Build(string name)
            {
                int bad = 0;
                foreach (var p in points) if (float.IsNaN(p.x + p.y + p.z) || float.IsInfinity(p.x + p.y + p.z)) bad++;
                if (bad > 0) Debug.LogError("Blade Trail | " + name + ": " + bad + " points of the mesh are not numbers.");
                var mesh = new Mesh { name = name };
                if (points.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetUVs(0, coords); mesh.SetColors(inks);
                mesh.subMeshCount = faces.Length;
                for (int i = 0; i < faces.Length; i++) mesh.SetTriangles(faces[i], i);
                mesh.RecalculateBounds(); mesh.RecalculateTangents();
                return mesh;
            }
        }

        // ---- lines to carry things along --------------------------------------------------

        // Points `step` apart along a line, as near as an even division of it allows; the number of gaps
        // is made a multiple of `multiple`.
        static List<Vector3> Evenly(IList<Vector3> line, float step, bool loop = false, int multiple = 1)
        {
            var from = new List<Vector3>(line);
            if (loop) from.Add(line[0]);
            float total = 0;
            for (int i = 1; i < from.Count; i++) total += Vector3.Distance(from[i - 1], from[i]);
            int count = Mathf.Max(2, Mathf.RoundToInt(total / step));
            if (count % multiple != 0) count += multiple - count % multiple;
            var even = new List<Vector3>();
            float gap = total / count, before = 0; int at = 1;
            for (int k = 0; k < (loop ? count : count + 1); k++)
            {
                float want = k * gap;
                while (at < from.Count - 1 && before + Vector3.Distance(from[at - 1], from[at]) < want) { before += Vector3.Distance(from[at - 1], from[at]); at++; }
                float span = Vector3.Distance(from[at - 1], from[at]);
                even.Add(Vector3.Lerp(from[at - 1], from[at], span > 1e-9f ? Mathf.Clamp01((want - before) / span) : 0));
            }
            return even;
        }

        static List<Vector3> Curve(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int steps)
        {
            var line = new List<Vector3>();
            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps, s = 1 - t;
                line.Add(a * (s * s * s) + b * (3 * s * s * t) + c * (3 * s * t * t) + d * (t * t * t));
            }
            return line;
        }

        // Part of a circle about `centre` in the plane of u and v, from one angle to another in degrees.
        static List<Vector3> Arc(Vector3 centre, Vector3 u, Vector3 v, float radius, float from, float to, int steps)
        {
            var line = new List<Vector3>();
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(from, to, (float)i / steps) * Mathf.Deg2Rad;
                line.Add(centre + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * radius);
            }
            return line;
        }

        // A scroll: it leaves `start` along `heading` and curls round `axis` ever tighter, `turns` times
        // round, its first bend `size` in radius and its last `tight` of that.
        static List<Vector3> Scroll(Vector3 start, Vector3 heading, Vector3 axis, float size, float turns, float tight = .14f, int steps = 40)
        {
            var line = new List<Vector3> { start };
            Vector3 at = start, way = heading.normalized;
            float total = turns * Mathf.PI * 2, turned = 0;
            for (int i = 0; i < steps; i++)
            {
                float k = (i + .5f) / steps, radius = size * Mathf.Lerp(1, tight, Mathf.Pow(k, .8f)), angle = total / steps;
                way = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, axis) * way;
                at += way * (radius * angle);
                turned += angle;
                line.Add(at);
            }
            return line;
        }

        static List<Vector3> Joined(params IList<Vector3>[] lines)
        {
            var all = new List<Vector3>();
            foreach (var line in lines)
                foreach (var p in line)
                    if (all.Count == 0 || (all[all.Count - 1] - p).sqrMagnitude > 1e-12f) all.Add(p);
            return all;
        }

        static Vector2[] Round(int sides, float a = 1, float b = 1)
        {
            var shape = new Vector2[sides];
            for (int i = 0; i < sides; i++) { float t = i * Mathf.PI * 2 / sides; shape[i] = new Vector2(a * Mathf.Cos(t), b * Mathf.Sin(t)); }
            return shape;
        }
    }
}
#endif
