#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Object = UnityEngine.Object;

namespace BladeTrail.Editors
{
    // The archer's equipment is authored here: the short bow and arrow meshes, the bow
    // prefab with its grab and string parts, its place on the camp rack and three sounds.
    [InitializeOnLoad]
    public static class TrailBowBuilder
    {
        const string Gear = "Assets/BladeTrail/Equipment/";
        const string Own = "Assets/Archer/Equipment/";
        const string Meshes = Own + "Bow.asset";
        const string Prefab = Own + "Bow.prefab";
        const string Rack = Gear + "CampEquipmentRack.prefab";
        const string Cord = Own + "Bowstring.mat";
        const string Sounds = "Assets/Archer/Resources/TrailSounds/";
        const int Oak = 0, Leather = 1, Brass = 2, Stone = 3;
        // Where the limbs leave the grip, and the string groove measured from there.
        const float Joint = .10f;
        // The arrow leaves through a brass collar set in the grip: its height above the middle of the
        // grip, the bore that just clears the nock, and the collar's radius and half length.
        const float Shelf = .035f, Bore = .0058f, Collar = .016f, CollarHalf = .0195f;
        // Raised whenever the shapes here change, so that a bow from an older build is made again.
        const int Build = 2;
        static readonly Vector3 Tip = new Vector3(0, .465f, -.15f);
        static readonly string[] Clips = { "Draw", "Loose", "Arrow" };
        static bool running;

        static TrailBowBuilder()
        {
            EditorApplication.delayCall += EnsureReady;
            // Scripts that change during play are only loaded on the way in, when nothing can be built.
            EditorApplication.playModeStateChanged += change =>
            {
                if (change == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += EnsureReady;
            };
        }

        public static void EnsureReady()
        {
            if (running || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += EnsureReady;
                return;
            }
            var rack = AssetDatabase.LoadAssetAtPath<GameObject>(Rack);
            var made = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            bool ready = made && rack && rack.GetComponentInChildren<CampBow>(true);
            ready = ready && made.GetComponent<CampBow>() && made.GetComponent<CampBow>().build == Build;
            foreach (var clip in Clips) ready &= File.Exists(Sounds + clip + ".wav");
            if (!ready) Rebuild();
        }

        [MenuItem("Tools/Blade Trail/Rebuild Bow")]
        public static void Rebuild()
        {
            if (running || EditorApplication.isPlayingOrWillChangePlaymode) return;
            running = true;
            try
            {
                var riser = Store(Riser());
                var limb = Store(Limb());
                var arrow = Store(Arrow());
                Store(HunterRiser()); Store(HunterLimb()); Store(PurifierRiser()); Store(PurifierLimb());
                AssetDatabase.SaveAssets();
                var bow = Assemble(riser, limb, arrow);
                Hang(bow);
                Voice();
                AssetDatabase.SaveAssets();
                Debug.Log("Blade Trail | 활, 화살, 진열대 배치와 음원 3개 준비 완료");
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Debug.LogError("Blade Trail | 오류를 해결하고 Tools > Blade Trail > Rebuild Bow 를 다시 실행하세요.");
            }
            finally { running = false; }
        }

        // ---- meshes -------------------------------------------------------------------

        sealed class Pen
        {
            readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
            readonly List<Vector2> coords = new List<Vector2>();
            readonly List<int>[] faces;
            public Pen(int parts) { faces = new List<int>[parts]; for (int i = 0; i < parts; i++) faces[i] = new List<int>(); }

            // An elliptical section around c. The seam is doubled so the wrap of a texture closes.
            public int Ring(Vector3 c, Vector3 across, Vector3 through, float a, float b, float along, int sides)
            {
                int first = points.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float t = i * Mathf.PI * 2 / sides, x = Mathf.Cos(t), y = Mathf.Sin(t);
                    points.Add(c + across * (a * x) + through * (b * y));
                    normals.Add((across * (x * b) + through * (y * a)).normalized);
                    coords.Add(new Vector2(i * 2f / sides, along));
                }
                return first;
            }

            // Unity's front face is clockwise; pick the winding from the normals instead of the caller.
            void Face(int a, int b, int c, int part)
            {
                Vector3 facing = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
                if (Vector3.Dot(facing, normals[a] + normals[b] + normals[c]) < 0) { int swap = b; b = c; c = swap; }
                faces[part].Add(a); faces[part].Add(b); faces[part].Add(c);
            }

            public void Join(int lower, int upper, int part, int sides)
            {
                for (int i = 0; i < sides; i++)
                {
                    Face(lower + i, upper + i, lower + i + 1, part);
                    Face(lower + i + 1, upper + i, upper + i + 1, part);
                }
            }

            public void Cap(int ring, Vector3 outward, int part, int sides)
            {
                int first = points.Count;
                Vector3 centre = Vector3.zero;
                for (int i = 0; i < sides; i++) centre += points[ring + i];
                centre /= sides;
                for (int i = 0; i <= sides; i++)
                {
                    points.Add(points[ring + i]); normals.Add(outward);
                    coords.Add(new Vector2(.5f, .5f) + (Vector2)(points[ring + i] - centre) * 20);
                }
                int hub = points.Count;
                points.Add(centre); normals.Add(outward); coords.Add(new Vector2(.5f, .5f));
                for (int i = 0; i < sides; i++) Face(hub, first + i, first + i + 1, part);
            }

            // A straight piece between two stations, optionally closed at both ends.
            public void Tube(Vector3 from, Vector3 to, float a0, float b0, float a1, float b1,
                Vector3 across, Vector3 through, int part, int sides, bool closed)
            {
                float length = Vector3.Distance(from, to) * 6;
                int lower = Ring(from, across, through, a0, b0, 0, sides);
                int upper = Ring(to, across, through, a1, b1, length, sides);
                Join(lower, upper, part, sides);
                if (!closed) return;
                Vector3 axis = (to - from).normalized;
                Cap(lower, -axis, part, sides); Cap(upper, axis, part, sides);
            }

            // A sleeve with a hole down its middle: the outside, the lining and a flat face at each end.
            public void Sleeve(Vector3 from, Vector3 to, float outer, float inner, Vector3 across, Vector3 through, int part, int lining, int sides)
            {
                Vector3 axis = (to - from).normalized;
                Tube(from, to, outer, outer, outer, outer, across, through, part, sides, false);
                int near = Ring(from, across, through, inner, inner, 0, sides);
                int far = Ring(to, across, through, inner, inner, Vector3.Distance(from, to) * 6, sides);
                for (int i = near; i < points.Count; i++) normals[i] = -normals[i];
                Join(near, far, lining, sides);
                for (int end = 0; end < 2; end++)
                {
                    Vector3 at = end == 0 ? from : to;
                    int rim = Ring(at, across, through, outer, outer, 0, sides);
                    int lip = Ring(at, across, through, inner, inner, (outer - inner) * 6, sides);
                    for (int i = rim; i < points.Count; i++) normals[i] = end == 0 ? -axis : axis;
                    Join(rim, lip, part, sides);
                }
            }

            // A thin flat face seen from both sides.
            public void Blade(Vector3[] outline, Vector3 normal, int part)
            {
                for (int side = 0; side < 2; side++)
                {
                    int first = points.Count;
                    foreach (var p in outline)
                    {
                        points.Add(p); normals.Add(side == 0 ? normal : -normal);
                        coords.Add(new Vector2(p.z * 8, p.magnitude * 8));
                    }
                    for (int i = 1; i < outline.Length - 1; i++) Face(first, first + i, first + i + 1, part);
                }
            }

            // A round wire along a line of points, as thick at each as asked, closed at both ends.
            public void Wire(IList<Vector3> line, Func<int, float> radius, int part, int sides)
            {
                Vector3 across = Vector3.zero; int last = -1; float run = 0;
                for (int i = 0; i < line.Count; i++)
                {
                    Vector3 along = (line[Mathf.Min(line.Count - 1, i + 1)] - line[Mathf.Max(0, i - 1)]).normalized;
                    // The section is carried along the wire without twisting.
                    if (i == 0) across = Vector3.Cross(along, Mathf.Abs(along.y) < .9f ? Vector3.up : Vector3.right).normalized;
                    else across = (across - along * Vector3.Dot(across, along)).normalized;
                    Vector3 through = Vector3.Cross(along, across);
                    if (i > 0) run += Vector3.Distance(line[i - 1], line[i]);
                    float r = radius(i);
                    int ring = Ring(line[i], across, through, r, r, run * 6, sides);
                    if (last >= 0) Join(last, ring, part, sides); else Cap(ring, -along, part, sides);
                    if (i == line.Count - 1) Cap(ring, along, part, sides);
                    last = ring;
                }
            }

            // A thin plate between two edges of as many points each, facing[i] the way it faces at each
            // pair. It is `thick` through, closed round its rim, and its faces are rounded a little
            // towards the edges so that it catches the light as worked metal does.
            public void Leaf(Vector3[] a, Vector3[] b, Vector3[] facing, float thick, int part)
            {
                int rows = a.Length;
                for (int side = -1; side <= 1; side += 2)
                {
                    int first = points.Count;
                    for (int i = 0; i < rows; i++)
                    {
                        Vector3 face = facing[i] * side, spread = a[i] - b[i];
                        spread = spread.sqrMagnitude > 1e-8f ? spread / spread.magnitude : Vector3.zero;
                        float v = rows > 1 ? (float)i / (rows - 1) : 0;
                        points.Add(a[i] + face * (thick * .5f)); normals.Add((face + spread * .45f).normalized); coords.Add(new Vector2(0, v));
                        points.Add(b[i] + face * (thick * .5f)); normals.Add((face - spread * .45f).normalized); coords.Add(new Vector2(1, v));
                    }
                    for (int i = 0; i < rows - 1; i++)
                    {
                        int k = first + i * 2;
                        Face(k, k + 1, k + 2, part); Face(k + 1, k + 3, k + 2, part);
                    }
                }
                for (int edge = 0; edge < 2; edge++)
                {
                    var line = edge == 0 ? a : b; var other = edge == 0 ? b : a;
                    int first = points.Count;
                    for (int i = 0; i < rows; i++)
                    {
                        Vector3 away = line[i] - other[i];
                        // Where the two edges meet in a point the rim faces on along the edge.
                        if (away.sqrMagnitude < 1e-8f) away = line[i] - line[i == 0 ? 1 : i - 1];
                        away -= facing[i] * Vector3.Dot(away, facing[i]);
                        away = away.sqrMagnitude > 1e-14f ? away / away.magnitude : facing[i];
                        float v = rows > 1 ? (float)i / (rows - 1) : 0;
                        points.Add(line[i] + facing[i] * (thick * .5f)); normals.Add(away); coords.Add(new Vector2(0, v));
                        points.Add(line[i] - facing[i] * (thick * .5f)); normals.Add(away); coords.Add(new Vector2(.1f, v));
                    }
                    for (int i = 0; i < rows - 1; i++)
                    {
                        int k = first + i * 2;
                        Face(k, k + 1, k + 2, part); Face(k + 1, k + 3, k + 2, part);
                    }
                }
            }

            public void Gem(Vector3 centre, Vector3 size, int part)
            {
                Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
                for (int x = -1; x <= 1; x += 2) for (int y = -1; y <= 1; y += 2) for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 facet = Vector3.Scale(new Vector3(x, y, z), new Vector3(1 / size.x, 1 / size.y, 1 / size.z)).normalized;
                    int first = points.Count;
                    for (int i = 0; i < 3; i++)
                    {
                        float sign = i == 0 ? x : i == 1 ? y : z;
                        points.Add(centre + Vector3.Scale(axes[i] * sign, size));
                        normals.Add(facet); coords.Add(new Vector2(i * .5f, i == 1 ? 1 : 0));
                    }
                    Face(first, first + 1, first + 2, part);
                }
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetUVs(0, coords);
                mesh.subMeshCount = faces.Length;
                for (int i = 0; i < faces.Length; i++) mesh.SetTriangles(faces[i], i);
                mesh.RecalculateBounds(); mesh.RecalculateTangents();
                return mesh;
            }
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }

        // The grip: a leather wrap between two oak shoulders, bound and capped in brass.
        static Mesh Riser()
        {
            const int sides = 14;
            var pen = new Pen(4);
            Vector3 x = Vector3.right, z = Vector3.forward;
            Func<float, Vector3> centre = y => new Vector3(0, y, .008f * Mathf.Cos(Mathf.PI * y / (Joint * 2)));
            Func<float, float> wide = y => Mathf.Lerp(.0145f, .019f, Ease((Mathf.Abs(y) - .045f) / .055f));
            Func<float, float> deep = y => Mathf.Lerp(.018f, .0125f, Ease((Mathf.Abs(y) - .045f) / .055f));
            Action<float, float, int, int> run = (from, to, steps, part) =>
            {
                int last = -1;
                for (int i = 0; i <= steps; i++)
                {
                    float y = Mathf.Lerp(from, to, (float)i / steps);
                    int ring = pen.Ring(centre(y), x, z, wide(y), deep(y), y * 6, sides);
                    if (last >= 0) pen.Join(last, ring, part, sides);
                    last = ring;
                }
            };
            // The grip stops inside the collar on either side of the bore, so the hole is clear. The
            // bore is lined dark, so that it reads as a hole against the brass even seen from above.
            float gap = Bore + .0005f;
            run(-.045f, Shelf - gap, 6, Leather);
            run(Shelf + gap, .045f, 1, Leather);
            run(.045f, Joint, 5, Oak);
            run(-Joint, -.045f, 5, Oak);
            foreach (float sign in new[] { -1f, 1f })
            {
                Action<float, float, float> band = (from, to, proud) =>
                    pen.Tube(centre(sign * from), centre(sign * to), wide(from) + proud, deep(from) + proud,
                        wide(to) + proud, deep(to) + proud, x, z, Brass, sides, true);
                // Above the hand the collar takes the place of the inner band.
                if (sign < 0) band(.040f, .054f, .0022f);
                band(.087f, .105f, .0026f);
            }
            pen.Sleeve(centre(Shelf) - z * CollarHalf, centre(Shelf) + z * CollarHalf, Collar, Bore, x, Vector3.up, Brass, Leather, 20);
            pen.Gem(centre(.071f) + z * (deep(.071f) + .0005f), new Vector3(.0058f, .0105f, .0042f), Stone);
            return pen.Build("Bow");
        }

        // The middle of one limb from the joint to its tip, and how far along it each point lies.
        static List<Vector3> LimbLine(out float[] travelled, out float total)
        {
            const int steps = 7;
            Vector2[] path =
            {
                new Vector2(0, 0), new Vector2(.12f, -.035f), new Vector2(.26f, -.095f),
                new Vector2(.37f, -.150f), new Vector2(.435f, -.166f), new Vector2(.478f, -.140f)
            };
            var line = new List<Vector3>();
            for (int i = 0; i < path.Length - 1; i++)
            {
                Vector2 a = path[Mathf.Max(0, i - 1)], b = path[i], c = path[i + 1], d = path[Mathf.Min(path.Length - 1, i + 2)];
                for (int s = 0; s < steps; s++)
                {
                    float t = (float)s / steps;
                    Vector2 p = .5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
                    line.Add(new Vector3(0, p.x, p.y));
                }
            }
            line.Add(new Vector3(0, path[path.Length - 1].x, path[path.Length - 1].y));
            total = 0;
            travelled = new float[line.Count];
            for (int i = 1; i < line.Count; i++) travelled[i] = total += Vector3.Distance(line[i - 1], line[i]);
            return line;
        }

        // One limb, drawn upwards from the joint. The lower limb is its mirror image.
        static Mesh Limb()
        {
            const int sides = 12;
            float total; float[] travelled;
            var line = LimbLine(out travelled, out total);

            var pen = new Pen(3);
            int last = -1, tipFrom = -1;
            for (int i = 0; i < line.Count; i++)
            {
                float t = travelled[i] / total;
                Vector3 along = (line[Mathf.Min(line.Count - 1, i + 1)] - line[Mathf.Max(0, i - 1)]).normalized;
                Vector3 through = new Vector3(0, -along.z, along.y);
                float wide = Mathf.Lerp(.019f, .0105f, Mathf.Pow(t, 1.2f)), deep = Mathf.Lerp(.0115f, .0056f, t);
                bool brass = t > .9f;
                if (brass && tipFrom < 0)
                {
                    // The nock is a separate brass sleeve, proud of the wood and closed at both ends.
                    pen.Join(last, pen.Ring(line[i], Vector3.right, through, wide, deep, travelled[i] * 6, sides), Oak, sides);
                    tipFrom = pen.Ring(line[i], Vector3.right, through, wide + .0016f, deep + .0016f, travelled[i] * 6, sides);
                    pen.Cap(tipFrom, -along, Brass, sides);
                    last = tipFrom;
                    continue;
                }
                float proud = brass ? .0016f : 0;
                if (i == line.Count - 1) { wide *= .62f; deep *= .8f; }
                int ring = pen.Ring(line[i], Vector3.right, through, wide + proud, deep + proud, travelled[i] * 6, sides);
                if (last >= 0) pen.Join(last, ring, brass ? Brass : Oak, sides);
                if (i == line.Count - 1) pen.Cap(ring, along, Brass, sides);
                last = ring;
            }
            return pen.Build("BowLimb");
        }

        // Nock at the origin, point along +Z. Parts: shaft, head, fletching, nock.
        static Mesh Arrow()
        {
            const int sides = 8;
            var pen = new Pen(4);
            Vector3 x = Vector3.right, y = Vector3.up, z = Vector3.forward;
            pen.Tube(z * .008f, z * .692f, .0042f, .0042f, .0042f, .0042f, x, y, 0, sides, false);
            pen.Tube(z * -.004f, z * .013f, .0054f, .0054f, .0054f, .0054f, x, y, 3, sides, true);
            int neck = pen.Ring(z * .686f, x, y, .0046f, .0046f, 0, sides);
            int barb = pen.Ring(z * .700f, x, y, .0115f, .0062f, .1f, sides);
            int point = pen.Ring(z * .752f, x, y, .0006f, .0006f, .5f, sides);
            pen.Join(neck, barb, 1, sides); pen.Join(barb, point, 1, sides);
            pen.Cap(neck, -z, 1, sides);
            for (int i = 0; i < 3; i++)
            {
                var turn = Quaternion.Euler(0, 0, 90 + i * 120);
                Vector3 up = turn * y, flat = turn * x;
                pen.Blade(new[]
                {
                    up * .0038f + z * .030f, up * .0275f + z * .024f, up * .0225f + z * .098f, up * .0038f + z * .142f
                }, flat, 2);
            }
            return pen.Build("Arrow");
        }

        // ---- fittings ------------------------------------------------------------------

        // What the smith works onto the bow, grade by grade. Each is a mesh of its own that lies exactly
        // on the riser or on one limb and is hung on that part, so it bends with the limb as the string is
        // drawn. The hunter's bow is bound with wound brass wire and tipped with antler; the bow of
        // cleansing is laced in gold, winged at the roots of its limbs, and carries a crescent at each tip
        // and small lit stones. The archer sees the bow from behind and edge on, so what is added shows from
        // there: it lies on the belly and stands out to the sides, and none of it is thick.
        struct Station { public Vector3 at, along, through; public float wide, deep; }

        sealed class LimbShape
        {
            readonly List<Vector3> line; readonly float[] travelled; readonly float total;
            public LimbShape() { line = LimbLine(out travelled, out total); }
            public float Length => total;
            // The limb at t of the way from the joint (0) to the tip (1): its middle, the way it runs, the
            // way out through its back, and half its width and half its depth there.
            public Station At(float t)
            {
                t = Mathf.Clamp01(t);
                float d = t * total; int i = 1;
                while (i < line.Count - 1 && travelled[i] < d) i++;
                float k = Mathf.InverseLerp(travelled[i - 1], travelled[i], d);
                Vector3 along = Vector3.Slerp(Tangent(i - 1), Tangent(i), k).normalized;
                return new Station
                {
                    at = Vector3.Lerp(line[i - 1], line[i], k), along = along, through = new Vector3(0, -along.z, along.y),
                    wide = Mathf.Lerp(.019f, .0105f, Mathf.Pow(t, 1.2f)), deep = Mathf.Lerp(.0115f, .0056f, t)
                };
            }
            Vector3 Tangent(int i) { return (line[Mathf.Min(line.Count - 1, i + 1)] - line[Mathf.Max(0, i - 1)]).normalized; }
        }

        // Wire wound round the limb from one place on it to another, seated a little into the wood.
        static void Coil(Pen pen, LimbShape limb, float from, float to, float turns, float wire, float phase, int part)
        {
            int steps = Mathf.CeilToInt(Mathf.Abs(turns) * 16);
            var path = new List<Vector3>();
            for (int i = 0; i <= steps; i++)
            {
                float k = (float)i / steps;
                var s = limb.At(Mathf.Lerp(from, to, k));
                float a = phase + turns * k * Mathf.PI * 2;
                path.Add(s.at + Vector3.right * ((s.wide + wire * .7f) * Mathf.Cos(a)) + s.through * ((s.deep + wire * .7f) * Mathf.Sin(a)));
            }
            pen.Wire(path, i => wire, part, 5);
        }

        // A plate lying on the belly (face -1) or the back (1) of the limb, half as wide at each place as asked.
        static void Inlay(Pen pen, LimbShape limb, float from, float to, Func<float, float> half, int face, float proud, float thick, int rows, int part)
        {
            Vector3[] a = new Vector3[rows], b = new Vector3[rows], n = new Vector3[rows];
            for (int i = 0; i < rows; i++)
            {
                float k = (float)i / (rows - 1);
                var s = limb.At(Mathf.Lerp(from, to, k));
                Vector3 mid = s.at + s.through * (face * (s.deep + proud));
                a[i] = mid + Vector3.right * half(k); b[i] = mid - Vector3.right * half(k); n[i] = s.through * face;
            }
            pen.Leaf(a, b, n, thick, part);
        }

        // A feather of thin metal standing out from the side of the limb: rooted on its edge between two
        // places and swept on along it to a point, layered over the one before it. Towards its point it
        // leans back, away from the string, so the wing shows from the side of the bow as well as from behind.
        static void Feather(Pen pen, LimbShape limb, int side, float root0, float root1, float tipOut, float tipAt, float layer, float lean, int part)
        {
            const int rows = 9;
            Vector3[] a = new Vector3[rows], b = new Vector3[rows], n = new Vector3[rows];
            for (int i = 0; i < rows; i++)
            {
                float k = (float)i / (rows - 1);
                // The inner edge leaves the limb late and runs straight for the point; the outer one
                // swells out first, as the edge of a feather does.
                var inner = limb.At(Mathf.Lerp(root1, tipAt, k)); var outer = limb.At(Mathf.Lerp(root0, tipAt, Mathf.Pow(k, 1.25f)));
                float inX = Mathf.Lerp(inner.wide * .7f, tipOut, Mathf.Pow(k, 1.9f)), outX = Mathf.Lerp(outer.wide * .7f, tipOut, Mathf.Pow(k, .62f));
                a[i] = inner.at + Vector3.right * (side * inX) + inner.through * (layer + lean * Mathf.Pow(k, 1.6f));
                b[i] = outer.at + Vector3.right * (side * outX) + outer.through * (layer + lean * Mathf.Pow(k, 1.6f) * (i == rows - 1 ? 1 : 1.25f));
                // It faces out through the back, turned a little outward as it leans.
                n[i] = (Vector3.Slerp(inner.through, outer.through, .5f) - Vector3.right * (side * lean * 9f * k)).normalized;
            }
            pen.Leaf(a, b, n, .0011f, part);
        }

        // The hunter's bow. Parts: brass, antler.
        static Mesh HunterLimb()
        {
            const int Metal = 0, Horn = 1;
            var limb = new LimbShape();
            var pen = new Pen(2);
            // Brass wire wound tight in three places.
            foreach (float from in new[] { .12f, .38f, .64f }) Coil(pen, limb, from, from + .036f, 4.5f, .0011f, 0, Metal);
            // A leaf of brass let into the root of the limb, belly and back.
            foreach (int face in new[] { -1, 1 })
                Inlay(pen, limb, .012f, .1f, k => .0068f * Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.PI * Mathf.Pow(k, .8f))), .75f), face, .0002f, .0012f, 9, Metal);
            // The tip is sheathed in antler, which ends in a nock curled back away from the string.
            const int sides = 10;
            int last = -1;
            for (int i = 0; i <= 6; i++)
            {
                float t = Mathf.Lerp(.86f, 1f, i / 6f);
                var s = limb.At(t);
                float swell = .0026f + .0012f * Mathf.Sin(Mathf.PI * i / 6f);
                int ring = pen.Ring(s.at, Vector3.right, s.through, s.wide + swell, s.deep + swell, t * limb.Length * 6, sides);
                if (last >= 0) pen.Join(last, ring, Horn, sides); else pen.Cap(ring, -s.along, Horn, sides);
                last = ring;
            }
            var end = limb.At(1);
            const float bend = .024f;
            Vector3 hub = end.at + end.through * bend;
            for (int i = 1; i <= 8; i++)
            {
                float k = i / 8f, a = k * 125f * Mathf.Deg2Rad;
                Vector3 outward = -end.through * Mathf.Cos(a) + end.along * Mathf.Sin(a), along = end.through * Mathf.Sin(a) + end.along * Mathf.Cos(a);
                float thin = Mathf.Pow(1 - k, .8f);
                // Turned the same way round as the sheath's own rings, so the two join without a twist.
                int ring = pen.Ring(hub + outward * bend, Vector3.right, -outward, Mathf.Max(.0007f, (end.wide + .0026f) * thin), Mathf.Max(.0007f, (end.deep + .0026f) * thin),
                    (limb.Length + bend * a) * 6, sides);
                pen.Join(last, ring, Horn, sides);
                if (i == 8) pen.Cap(ring, along, Horn, sides);
                last = ring;
            }
            return pen.Build("HunterLimb");
        }

        // The riser's own line, as Riser() draws it.
        static Vector3 RiserMiddle(float y) { return new Vector3(0, y, .008f * Mathf.Cos(Mathf.PI * y / (Joint * 2))); }
        static float RiserWide(float y) { return Mathf.Lerp(.0145f, .019f, Ease((Mathf.Abs(y) - .045f) / .055f)); }
        static float RiserDeep(float y) { return Mathf.Lerp(.018f, .0125f, Ease((Mathf.Abs(y) - .045f) / .055f)); }

        // A slender leaf laid on one cheek of the riser's shoulder, from one height to another.
        static void Cheek(Pen pen, float from, float to, int side, float half, int part)
        {
            const int rows = 9;
            Vector3[] a = new Vector3[rows], b = new Vector3[rows], n = new Vector3[rows];
            for (int i = 0; i < rows; i++)
            {
                float k = (float)i / (rows - 1), y = Mathf.Lerp(from, to, k), h = half * Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.PI * k)), .7f);
                Vector3 mid = RiserMiddle(y) + Vector3.right * (side * (RiserWide(y) * .95f + .0008f));
                a[i] = mid + Vector3.forward * h; b[i] = mid - Vector3.forward * h; n[i] = Vector3.right * side;
            }
            pen.Leaf(a, b, n, .0012f, part);
        }

        // A star of four thin rays laid on the belly (face -1) or the back (1) of the riser round a stone.
        static void Star(Pen pen, float y, int face, float tall, float broad, int metal, int stone)
        {
            const int rows = 7;
            for (int ray = 0; ray < 2; ray++)
            {
                Vector3[] a = new Vector3[rows], b = new Vector3[rows], n = new Vector3[rows];
                for (int i = 0; i < rows; i++)
                {
                    float k = i / (rows - 1f) * 2 - 1, thin = .0024f * Mathf.Pow(1 - Mathf.Abs(k), .8f);
                    // Upright it runs along the riser; across, it follows the round of it.
                    float yy = y + (ray == 0 ? k * tall : 0), x = ray == 0 ? 0 : k * broad;
                    float wide = RiserWide(yy), deep = RiserDeep(yy);
                    Func<float, float, Vector3> on = (px, py) =>
                    {
                        float w = RiserWide(py), d = RiserDeep(py), r = Mathf.Clamp(px / w, -.98f, .98f);
                        return RiserMiddle(py) + new Vector3(px, 0, face * (d * Mathf.Sqrt(1 - r * r) + .0009f));
                    };
                    a[i] = ray == 0 ? on(thin, yy) : on(x, yy + thin);
                    b[i] = ray == 0 ? on(-thin, yy) : on(x, yy - thin);
                    float round = Mathf.Clamp(x / wide, -.98f, .98f);
                    n[i] = new Vector3(round * deep, 0, face * Mathf.Sqrt(1 - round * round) * wide).normalized;
                }
                pen.Leaf(a, b, n, .0011f, metal);
            }
            pen.Gem(RiserMiddle(y) + Vector3.forward * (face * (RiserDeep(y) + .0014f)), new Vector3(.0042f, .0066f, .003f), stone);
        }

        // Parts: brass, garnet.
        static Mesh HunterRiser()
        {
            const int Metal = 0, Stone = 1;
            var pen = new Pen(2);
            foreach (int end in new[] { -1, 1 })
            {
                foreach (int side in new[] { -1, 1 }) Cheek(pen, end * .052f, end * .098f, side, .0052f, Metal);
                // A garnet on the belly of each shoulder, where the archer sees it.
                pen.Gem(RiserMiddle(end * .074f) - Vector3.forward * (RiserDeep(end * .074f) + .0012f), new Vector3(.0036f, .0062f, .0028f), Stone);
            }
            return pen.Build("HunterRiser");
        }

        // The bow of cleansing. Parts: gold, lit stone, lit inlay.
        static Mesh PurifierLimb()
        {
            const int Gold = 0, Stone = 1, Glow = 2;
            const float from = .05f, to = .84f, turns = 3;
            var limb = new LimbShape();
            var pen = new Pen(3);
            // Two gold wires laced round the limb against each other. They cross on the back and on the
            // belly by turns, and a stone is set at every crossing.
            Coil(pen, limb, from, to, turns, .0013f, Mathf.PI * .5f, Gold);
            Coil(pen, limb, from, to, -turns, .0013f, Mathf.PI * .5f, Gold);
            for (int i = 1; i < turns * 2; i++)
            {
                var s = limb.At(Mathf.Lerp(from, to, i / (turns * 2)));
                int face = i % 2 == 0 ? 1 : -1;
                pen.Gem(s.at + s.through * (face * (s.deep + .0016f)), new Vector3(.003f, .0052f, .0022f), Stone);
            }
            // A hairline of light let into the belly and the back, under the lacing.
            foreach (int face in new[] { -1, 1 }) Inlay(pen, limb, from, to, k => .0011f, face, .0002f, .0006f, 28, Glow);
            // Three feathers to either side at the root of the limb, the shortest standing out furthest.
            foreach (int side in new[] { -1, 1 })
            {
                Feather(pen, limb, side, .0f, .04f, .04f, .115f, -.0013f, .03f, Gold);
                Feather(pen, limb, side, .02f, .065f, .037f, .19f, 0, .024f, Gold);
                Feather(pen, limb, side, .04f, .09f, .03f, .27f, .0013f, .016f, Gold);
            }
            // A crescent cradled on the tip, horns outward, with a stone in its hollow.
            var tip = limb.At(1);
            Vector3 hub = tip.at + tip.along * .011f, hollow = hub + tip.along * .007f;
            const float outer = .019f, inner = .0145f;
            const int rows = 25;
            Vector3[] a = new Vector3[rows], b = new Vector3[rows], n = new Vector3[rows];
            for (int i = 0; i < rows; i++)
            {
                float k = (float)i / (rows - 1);
                // From one horn round under the hub to the other: the two circles meet at the horns.
                float wide = Mathf.Lerp(131.3f, 408.7f, k) * Mathf.Deg2Rad, close = Mathf.Lerp(149.9f, 390.1f, k) * Mathf.Deg2Rad;
                a[i] = hub + (Vector3.right * Mathf.Cos(wide) + tip.along * Mathf.Sin(wide)) * outer;
                b[i] = hollow + (Vector3.right * Mathf.Cos(close) + tip.along * Mathf.Sin(close)) * inner;
                n[i] = tip.through;
            }
            // The horns come to a point.
            a[0] = b[0] = (a[0] + b[0]) * .5f; a[rows - 1] = b[rows - 1] = (a[rows - 1] + b[rows - 1]) * .5f;
            pen.Leaf(a, b, n, .0013f, Gold);
            pen.Gem(hub + tip.along * .005f, new Vector3(.0034f, .0056f, .0026f), Stone);
            return pen.Build("PurifierLimb");
        }

        static Mesh PurifierRiser()
        {
            const int Gold = 0, Stone = 1, Glow = 2;
            var pen = new Pen(3);
            Vector3 x = Vector3.right, z = Vector3.forward;
            foreach (int end in new[] { -1, 1 })
            {
                // A star round a lit stone on the belly of each shoulder, and one on the back of the lower
                // shoulder to match the stone the bow has always worn on the upper.
                Star(pen, end * .074f, -1, .021f, .0125f, Gold, Stone);
                if (end < 0) Star(pen, end * .071f, 1, .019f, .0115f, Gold, Stone);
                else
                    foreach (int ray in new[] { -1, 1 })
                        Inlay2(pen, .071f + ray * .0125f, .071f + ray * .03f, Gold);
                // A gold leaf on either cheek with a line of light down it.
                foreach (int side in new[] { -1, 1 })
                {
                    Cheek(pen, end * .05f, end * .099f, side, .0058f, Gold);
                    pen.Gem(RiserMiddle(end * .0745f) + x * (side * (RiserWide(end * .0745f) * .95f + .0022f)), new Vector3(.0022f, .0052f, .003f), Stone);
                }
                // Two hairlines of light round the shoulder.
                foreach (float y in new[] { .0605f, .0835f })
                    pen.Tube(RiserMiddle(end * (y - .0008f)), RiserMiddle(end * (y + .0008f)), RiserWide(y) + .0005f, RiserDeep(y) + .0005f,
                        RiserWide(y) + .0005f, RiserDeep(y) + .0005f, x, z, Glow, 14, false);
            }
            return pen.Build("PurifierRiser");
        }

        // A thin upright ray on the back of the riser, from one height to another.
        static void Inlay2(Pen pen, float from, float to, int part)
        {
            const int rows = 5;
            Vector3[] a = new Vector3[rows], b = new Vector3[rows], n = new Vector3[rows];
            for (int i = 0; i < rows; i++)
            {
                float k = (float)i / (rows - 1), y = Mathf.Lerp(from, to, k), thin = .0022f * (1 - k);
                Vector3 mid = RiserMiddle(y) + Vector3.forward * (RiserDeep(y) + .0009f);
                a[i] = mid + Vector3.right * thin; b[i] = mid - Vector3.right * thin; n[i] = Vector3.forward;
            }
            pen.Leaf(a, b, n, .0011f, part);
        }

        // The fittings are kept beside the bow's own meshes. Making them again changes nothing else: the
        // bow prefab and the camp rack are left as they are.
        [MenuItem("Tools/Blade Trail/Rebuild Bow Fittings")]
        public static void RebuildFittings()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            Store(HunterRiser()); Store(HunterLimb()); Store(PurifierRiser()); Store(PurifierLimb());
            AssetDatabase.SaveAssets();
            Debug.Log("Blade Trail | 활 장식 4종 준비 완료");
        }

        // Keeps the object, and with it every reference to it, when the shape is rebuilt.
        static Mesh Store(Mesh built)
        {
            Mesh kept = null;
            foreach (var item in AssetDatabase.LoadAllAssetsAtPath(Meshes))
                if (item is Mesh mesh && mesh.name == built.name) kept = mesh;
            if (kept)
            {
                EditorUtility.CopySerialized(built, kept);
                kept.name = built.name;
                EditorUtility.SetDirty(kept);
                Object.DestroyImmediate(built);
                return kept;
            }
            if (!AssetDatabase.LoadMainAssetAtPath(Meshes)) AssetDatabase.CreateAsset(built, Meshes);
            else AssetDatabase.AddObjectToAsset(built, Meshes);
            return built;
        }

        // ---- prefab -------------------------------------------------------------------

        static Material Skin(string name)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(Gear + name + ".mat");
            if (!material) throw new FileNotFoundException(Gear + name + ".mat");
            return material;
        }

        static GameObject Part(string name, Transform parent, Mesh mesh, params Material[] skins)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            if (!mesh) return go;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = skins;
            return go;
        }

        static GameObject Assemble(Mesh riser, Mesh limb, Mesh arrow)
        {
            Material oak = Skin("Oiled oak"), leather = Skin("Wrapped leather"), brass = Skin("Engraved brass"),
                stone = Skin("Moonstone"), steel = Skin("Polished steel");
            var cord = AssetDatabase.LoadAssetAtPath<Material>(Cord);
            if (!cord)
            {
                cord = new Material(Shader.Find("Unlit/Color")) { color = new Color(.83f, .77f, .62f) };
                AssetDatabase.CreateAsset(cord, Cord);
            }

            var root = new GameObject("Bow");
            try
            {
                var anchor = Part("GripAnchor", root.transform, null);
                var pivot = Part("BowVisual", root.transform, null).transform;
                var grip = Part("Riser", pivot, riser, oak, leather, brass, stone);
                var upper = Part("UpperLimb", pivot, limb, oak, leather, brass).transform;
                var lower = Part("LowerLimb", pivot, limb, oak, leather, brass).transform;
                upper.localPosition = new Vector3(0, Joint, 0);
                lower.localPosition = new Vector3(0, -Joint, 0);
                lower.localScale = new Vector3(1, -1, 1);

                const float brace = .15f, shelf = Shelf;
                Vector3 top = upper.localPosition + Tip, nock = new Vector3(0, shelf, -brace);
                var line = Part("String", pivot, null).AddComponent<LineRenderer>();
                line.useWorldSpace = false;
                line.sharedMaterial = cord;
                line.widthMultiplier = .0036f;
                line.positionCount = 3;
                line.SetPositions(new[] { top, nock, new Vector3(top.x, -top.y, top.z) });
                line.numCornerVertices = 2;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;

                var shaft = Part("Arrow", pivot, arrow, oak, steel, stone, brass);
                shaft.transform.localPosition = nock;
                shaft.SetActive(false);

                var body = root.AddComponent<Rigidbody>();
                body.isKinematic = true; body.useGravity = false;
                var touch = root.AddComponent<SphereCollider>();
                touch.radius = .09f;

                // The rack behaviour is shared with the sword: resting, highlight and recovery.
                var rest = root.AddComponent<CampSword>();
                rest.equipmentId = "camp-bow";
                rest.job = JobId.Archer;
                rest.displayName = "활";
                rest.visualRoot = pivot;
                rest.mainGrip = anchor.transform;
                rest.pickupDistance = 1.65f;
                rest.highlightBand = grip.GetComponent<Renderer>();
                rest.highlightMaterialIndex = Brass;

                var bow = root.AddComponent<CampBow>();
                bow.pivot = pivot; bow.upperLimb = upper; bow.lowerLimb = lower;
                bow.arrow = shaft.transform; bow.bowString = line;
                bow.limbTip = Tip; bow.braceHeight = brace; bow.shelf = shelf; bow.arrowPass = Bore; bow.build = Build;

                // Left disabled like the sword's. TrailXR enables it once a headset drives the rig.
                var grab = root.AddComponent<XRGrabInteractable>();
                grab.colliders.Add(touch);
                grab.interactionLayers = 1;
                grab.selectMode = InteractableSelectMode.Single;
                grab.attachTransform = anchor.transform;
                grab.useDynamicAttach = false;
                grab.throwOnDetach = false;
                grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
                grab.enabled = false;

                var saved = PrefabUtility.SaveAsPrefabAsset(root, Prefab);
                if (!saved) throw new IOException("프리팹 생성 실패 " + Prefab);
                return saved;
            }
            finally { Object.DestroyImmediate(root); }
        }

        // The middle slot of the camp rack. The bow shows its profile, string towards the sword.
        static void Hang(GameObject bow)
        {
            var rack = PrefabUtility.LoadPrefabContents(Rack);
            try
            {
                var slot = rack.transform.Find("ArcherSlot");
                if (!slot) throw new InvalidDataException("ArcherSlot");
                // MountainPass references the nested components by their prefab instance ID.
                var existing = slot.GetComponentInChildren<CampBow>(true);
                var hung = existing ? existing.gameObject : (GameObject)PrefabUtility.InstantiatePrefab(bow, slot);
                hung.name = "Bow";
                hung.transform.localPosition = new Vector3(.07f, .02f, 0);
                hung.transform.localRotation = Quaternion.Euler(0, 0, -7) * Quaternion.Euler(0, 90, 0);
                PrefabUtility.SaveAsPrefabAsset(rack, Rack);
            }
            finally { PrefabUtility.UnloadPrefabContents(rack); }
        }

        // ---- sounds -------------------------------------------------------------------

        const int Rate = 32000;

        static void Voice()
        {
            var noise = new System.Random(7);
            Func<float> hiss = () => (float)(noise.NextDouble() * 2 - 1);
            // Wood and sinew taking the strain: slow stick-slip ticks that climb in pitch.
            Write("Draw", .52f, t =>
            {
                float rate = 46 + 78 * t, phase = (rate * t) % 1f;
                float tick = Mathf.Exp(-phase * 9) * Mathf.Sin(2 * Mathf.PI * (410 + 260 * t) * t);
                return (tick * .42f + hiss() * .05f) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / .52f)) * .8f;
            });
            // The string snapping home, with the air the arrow pushes aside.
            float low = 0;
            Write("Loose", .42f, t =>
            {
                float pitch = 168 + 60 * Mathf.Exp(-t * 30);
                float twang = Mathf.Sin(2 * Mathf.PI * pitch * t) * .6f + Mathf.Sin(2 * Mathf.PI * pitch * 2.02f * t) * .25f
                    + Mathf.Sin(2 * Mathf.PI * pitch * 3.1f * t) * .12f;
                float raw = hiss();
                low += (raw - low) * .35f;
                return twang * Mathf.Exp(-t * 13) * .7f + (raw - low) * Mathf.Exp(-t * 20) * .32f;
            });
            // A dull knock as the point goes in, and the shaft ringing on after it.
            Write("Arrow", .3f, t =>
                Mathf.Sin(2 * Mathf.PI * 118 * t) * Mathf.Exp(-t * 34) * .75f
                + Mathf.Sin(2 * Mathf.PI * 520 * t) * Mathf.Exp(-t * 48) * .22f
                + hiss() * Mathf.Exp(-t * 190) * .4f);
        }

        static void Write(string name, float seconds, Func<float, float> wave)
        {
            string path = Sounds + name + ".wav";
            if (File.Exists(path)) return;
            int count = Mathf.RoundToInt(seconds * Rate);
            using (var file = new BinaryWriter(File.Create(path)))
            {
                file.Write(new[] { 'R', 'I', 'F', 'F' }); file.Write(36 + count * 2);
                file.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' }); file.Write(16);
                file.Write((short)1); file.Write((short)1); file.Write(Rate); file.Write(Rate * 2);
                file.Write((short)2); file.Write((short)16);
                file.Write(new[] { 'd', 'a', 't', 'a' }); file.Write(count * 2);
                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / Rate;
                    // A short fade at both ends keeps the clip free of clicks.
                    float edge = Mathf.Clamp01(i / 64f) * Mathf.Clamp01((count - 1 - i) / 320f);
                    file.Write((short)Mathf.RoundToInt(Mathf.Clamp(wave(t) * edge, -1, 1) * 32000));
                }
            }
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is AudioImporter importer && !importer.forceToMono)
            {
                importer.forceToMono = true;
                importer.SaveAndReimport();
            }
        }
    }
}
#endif
