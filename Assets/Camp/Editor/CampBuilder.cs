using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail.Editors
{
    // Builds the camp's two shops, the smithy and the potion stall, each with its keeper, keeps the
    // loose yard pieces of the old baked camp mesh, and dresses the yard between them.
    // Tools > Blade Trail > Rebuild Camp runs all of it again.
    public static partial class CampBuilder
    {
        const string Source = "Assets/Warrior/Valley/Meshes/CampCanopies.asset";
        const string Valley = "Assets/Warrior/Valley/Materials/";
        const string Gear = "Assets/BladeTrail/Equipment/";
        const string Bows = "Assets/Archer/Equipment/";
        const string Meshes = "Assets/Camp/Meshes/";
        const string Smithy = "Assets/Camp/Forge/";
        static readonly string[] Baked =
            { "Cloth", "Ember", "Glass", "Gold", "Iron", "Leaf", "Leather", "Oak", "Roof", "Slate", "Stone", "StitchedCloth" };

        static readonly Vector3 BlueAt = new Vector3(-8.3f, 0, 4.5f), RedAt = new Vector3(-8.4f, 0, 12.4f),
            LodgeAt = new Vector3(9.2f, 0, 6.6f);
        static readonly string[] Parts = { "BlueTent", "RedTent", "Lodge", "CampYard" };
        static readonly Vector3[] Pivots = { BlueAt, RedAt, LodgeAt, Vector3.zero };

        [MenuItem("Tools/Blade Trail/Rebuild Camp")]
        public static void Rebuild()
        {
            Folder("Assets", "Camp"); Folder("Assets/Camp", "Meshes"); Folder("Assets/Camp", "Forge");
            Folder("Assets/Camp/Forge", "Materials"); Folder("Assets/Camp", "Apothecary");
            var parts = Split();
            var forge = BuildForge();
            Place(parts, forge, BuildApothecary());
            AssetDatabase.SaveAssets();
            Debug.Log("Blade Trail: smithy and potion stall rebuilt and placed in the camp.");
        }

        static void Folder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
        }

        static T Keep<T>(T fresh, string path) where T : Object
        {
            var old = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!old) { AssetDatabase.CreateAsset(fresh, path); return fresh; }
            string name = fresh.name;
            EditorUtility.CopySerialized(fresh, old);
            old.name = name;
            EditorUtility.SetDirty(old);
            Object.DestroyImmediate(fresh);
            return old;
        }

        // ---------------------------------------------------------------- split

        struct Piece { public Mesh mesh; public Material[] materials; }

        // Cloth 0, Ember 1, Glass 2, Gold 3, Iron 4, Leaf 5, Leather 6, Oak 7 ... in the baked order.
        const int Furniture = 1 << 1 | 1 << 2 | 1 << 4 | 1 << 6 | 1 << 7;
        static int Group(Bounds b, int materials)
        {
            var c = new Vector2(b.center.x, b.center.z);
            if (Vector2.Distance(c, new Vector2(4.16f, 3.1f)) < .75f) return 3;      // the lamp post by the road
            if (c.x >= 4.45f) return 2;
            if (Vector2.Distance(c, new Vector2(BlueAt.x, BlueAt.z)) < 3.6f) return 0;
            float red = Vector2.Distance(c, new Vector2(RedAt.x, RedAt.z));
            if (red < 2.6f)
            {
                // The potion barrels, the crate and their lantern make room for the smith.
                // Rugs and the floor stay; hoops and lids lying on them go with the barrels.
                bool furniture = (materials & ~Furniture) == 0 && b.size.x < 2f;
                bool low = b.max.y < 1.75f && (b.max.y > .12f || furniture);
                if (low && (red < 1.9f || (red < 2.08f && furniture))) return -1;
                // The painted contact shadows that lay under them.
                if (materials == 1 && b.max.y <= .12f && Mathf.Max(b.size.x, b.size.z) < 1.2f && red < 2.08f) return -1;
                return 1;
            }
            return 3;
        }

        static Piece[] Split()
        {
            var source = AssetDatabase.LoadAssetAtPath<Mesh>(Source);
            if (!source) throw new System.InvalidOperationException("Missing " + Source);
            var v = source.vertices; var nrm = source.normals; var tan = source.tangents;
            var col = source.colors32; var uv = source.uv;
            int n = v.Length;
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Join(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }

            var weld = new Dictionary<long, int>(n);
            for (int i = 0; i < n; i++)
            {
                long kx = (long)Mathf.Round(v[i].x * 500f) + 100000, ky = (long)Mathf.Round(v[i].y * 500f) + 100000,
                    kz = (long)Mathf.Round(v[i].z * 500f) + 100000;
                long key = (kx * 1000000L + ky) * 1000000L + kz;
                if (weld.TryGetValue(key, out int other)) Join(i, other); else weld[key] = i;
            }
            var triangles = new int[source.subMeshCount][];
            for (int s = 0; s < triangles.Length; s++)
            {
                var t = triangles[s] = source.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3) { Join(t[i], t[i + 1]); Join(t[i + 1], t[i + 2]); }
            }
            var made = new int[n];
            for (int s = 0; s < triangles.Length; s++) foreach (int i in triangles[s]) made[i] = 1 << s;
            var masks = new Dictionary<int, int>();
            var bounds = new Dictionary<int, Bounds>();
            for (int i = 0; i < n; i++)
            {
                int r = Find(i);
                if (bounds.TryGetValue(r, out var b)) { b.Encapsulate(v[i]); bounds[r] = b; }
                else bounds[r] = new Bounds(v[i], Vector3.zero);
                masks.TryGetValue(r, out int mask); masks[r] = mask | made[i];
            }
            var group = new Dictionary<int, int>(bounds.Count);
            foreach (var kv in bounds) group[kv.Key] = Group(kv.Value, masks[kv.Key]);

            var pieces = new Piece[Parts.Length];
            for (int g = 0; g < Parts.Length; g++)
            {
                var map = new Dictionary<int, int>();
                var pv = new List<Vector3>(); var pn = new List<Vector3>(); var pt = new List<Vector4>();
                var pc = new List<Color32>(); var pu = new List<Vector2>();
                var subs = new List<int[]>(); var mats = new List<Material>();
                for (int s = 0; s < triangles.Length; s++)
                {
                    var t = triangles[s]; var list = new List<int>();
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        if (group[Find(t[i])] != g) continue;
                        for (int k = 0; k < 3; k++)
                        {
                            int old = t[i + k];
                            if (!map.TryGetValue(old, out int now))
                            {
                                now = pv.Count; map[old] = now;
                                pv.Add(v[old] - Pivots[g]);
                                if (nrm.Length == n) pn.Add(nrm[old]);
                                if (tan.Length == n) pt.Add(tan[old]);
                                if (col.Length == n) pc.Add(col[old]);
                                if (uv.Length == n) pu.Add(uv[old]);
                            }
                            list.Add(now);
                        }
                    }
                    if (list.Count == 0) continue;
                    subs.Add(list.ToArray());
                    mats.Add(AssetDatabase.LoadAssetAtPath<Material>(Valley + Baked[s] + ".mat"));
                }
                var mesh = new Mesh { name = Parts[g], indexFormat = pv.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(pv);
                if (pn.Count > 0) mesh.SetNormals(pn);
                if (pt.Count > 0) mesh.SetTangents(pt);
                if (pc.Count > 0) mesh.SetColors(pc);
                if (pu.Count > 0) mesh.SetUVs(0, pu);
                mesh.subMeshCount = subs.Count;
                for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s, false);
                mesh.RecalculateBounds();
                pieces[g] = new Piece { mesh = Keep(mesh, Meshes + Parts[g] + ".asset"), materials = mats.ToArray() };
            }
            return pieces;
        }

        // ---------------------------------------------------------------- shapes

        sealed class Shape
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<Color32> tint = new List<Color32>();
            readonly List<int>[] tris;
            readonly Color32[] tints;
            public Shape(Color32[] colours) { tints = colours; tris = new List<int>[colours.Length]; for (int i = 0; i < tris.Length; i++) tris[i] = new List<int>(); }

            static Vector2 Planar(Vector3 p, Vector3 normal)
            {
                float ax = Mathf.Abs(normal.x), ay = Mathf.Abs(normal.y), az = Mathf.Abs(normal.z);
                return ay >= ax && ay >= az ? new Vector2(p.x, p.z) : ax >= az ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
            }

            // Corners in ring order and in final space. The winding follows the normals given.
            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, int mat)
            {
                Vector3 face = Vector3.Cross(b - a, c - a) + Vector3.Cross(c - a, d - a);
                if (face.sqrMagnitude < 1e-14f) return;
                if (Vector3.Dot(face, na + nb + nc + nd) < 0)
                {
                    var p = b; b = d; d = p; var q = nb; nb = nd; nd = q; face = -face;
                }
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                n.Add(na); n.Add(nb); n.Add(nc); n.Add(nd);
                for (int k = 0; k < 4; k++) tint.Add(tints[mat]);
                face.Normalize();
                uv.Add(Planar(a, face)); uv.Add(Planar(b, face)); uv.Add(Planar(c, face)); uv.Add(Planar(d, face));
                var t = tris[mat];
                t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }

            void Flat(Matrix4x4 m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside, int mat)
            {
                a = m.MultiplyPoint3x4(a); b = m.MultiplyPoint3x4(b); c = m.MultiplyPoint3x4(c); d = m.MultiplyPoint3x4(d);
                inside = m.MultiplyPoint3x4(inside);
                Vector3 normal = (Vector3.Cross(b - a, c - a) + Vector3.Cross(c - a, d - a)).normalized;
                if (Vector3.Dot(normal, (a + b + c + d) * .25f - inside) < 0) normal = -normal;
                Face(a, b, c, d, normal, normal, normal, normal, mat);
            }

            // A box, or a tapered block when the top differs from the bottom. Half sizes on x and z.
            public void Block(Matrix4x4 m, float y0, Vector2 bottom, float y1, Vector2 top, int mat)
            {
                var p = new Vector3[8];
                for (int i = 0; i < 4; i++)
                {
                    float sx = i == 0 || i == 3 ? -1 : 1, sz = i < 2 ? -1 : 1;
                    p[i] = new Vector3(sx * bottom.x, y0, sz * bottom.y);
                    p[i + 4] = new Vector3(sx * top.x, y1, sz * top.y);
                }
                var inside = new Vector3(0, (y0 + y1) * .5f, 0);
                Flat(m, p[0], p[1], p[2], p[3], inside, mat);
                Flat(m, p[4], p[5], p[6], p[7], inside, mat);
                for (int i = 0; i < 4; i++)
                {
                    int j = (i + 1) % 4;
                    Flat(m, p[i], p[j], p[j + 4], p[i + 4], inside, mat);
                }
            }

            public void Box(Matrix4x4 m, Vector3 centre, Vector3 size, int mat)
            {
                var half = new Vector2(size.x * .5f, size.z * .5f);
                Block(m * Matrix4x4.Translate(new Vector3(centre.x, 0, centre.z)), centre.y - size.y * .5f, half, centre.y + size.y * .5f, half, mat);
            }

            public void Box(Matrix4x4 m, Vector3 centre, Vector3 size, Vector3 euler, int mat)
            {
                Box(m * Matrix4x4.TRS(centre, Quaternion.Euler(euler), Vector3.one), Vector3.zero, size, mat);
            }

            // Turned around local +Y. The profile is (radius, height) pairs walked so that the outside is on its right.
            public void Lathe(Matrix4x4 m, float[] profile, int segments, int mat)
            {
                int rings = profile.Length / 2;
                for (int j = 0; j + 1 < rings; j++)
                {
                    float r0 = profile[j * 2], y0 = profile[j * 2 + 1], r1 = profile[j * 2 + 2], y1 = profile[j * 2 + 3];
                    var slope = new Vector2(y1 - y0, r0 - r1);
                    if (slope.sqrMagnitude < 1e-12f) continue;
                    slope.Normalize();
                    for (int i = 0; i < segments; i++)
                    {
                        float a0 = i * Mathf.PI * 2 / segments, a1 = (i + 1) * Mathf.PI * 2 / segments;
                        var d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)); var d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                        Vector3 n0 = m.MultiplyVector(d0 * slope.x + Vector3.up * slope.y).normalized;
                        Vector3 n1 = m.MultiplyVector(d1 * slope.x + Vector3.up * slope.y).normalized;
                        Face(m.MultiplyPoint3x4(d0 * r0 + Vector3.up * y0), m.MultiplyPoint3x4(d1 * r0 + Vector3.up * y0),
                            m.MultiplyPoint3x4(d1 * r1 + Vector3.up * y1), m.MultiplyPoint3x4(d0 * r1 + Vector3.up * y1),
                            n0, n1, n1, n0, mat);
                    }
                }
            }

            public Mesh Bake(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetColors(tint);
                var used = new List<int>();
                for (int i = 0; i < tris.Length; i++) if (tris[i].Count > 0) used.Add(i);
                mesh.subMeshCount = used.Count;
                for (int i = 0; i < used.Count; i++) mesh.SetTriangles(tris[used[i]], i, false);
                mesh.RecalculateBounds(); mesh.RecalculateTangents();
                Used = used.ToArray();
                return mesh;
            }
            public int[] Used;
        }

        static Matrix4x4 At(float x, float y, float z, float yaw = 0)
        {
            return Matrix4x4.TRS(new Vector3(x, y, z), Quaternion.Euler(0, yaw, 0), Vector3.one);
        }

        // ---------------------------------------------------------------- smithy

        // Shop frame: +Z points out through the open front towards the customer, +X runs along the front.
        const int Oak = 0, Iron = 1, Stone = 2, Ember = 3, Leather = 4, Gold = 5, Tile = 6, Dark = 7, Flame = 8, Steel = 9, Banner = 10;
        static readonly string[] ForgeMaterials = { "Oak", "Iron", "Stone", "Ember", "Leather", "Gold", "Roof", "Oak", "Ember", "Iron", "Cloth" };
        // The valley shader takes its base colour from the vertices and shade from their alpha, as the baked camp does.
        static readonly Color32[] ForgeTints =
        {
            new Color32(131, 82, 48, 220), new Color32(44, 46, 49, 215), new Color32(148, 139, 121, 225),
            new Color32(244, 112, 40, 235), new Color32(99, 46, 38, 215), new Color32(203, 152, 78, 220),
            new Color32(128, 50, 38, 225), new Color32(74, 46, 30, 215),
            new Color32(255, 214, 110, 255), new Color32(168, 174, 184, 235), new Color32(150, 36, 34, 228)
        };
        // Half the width and half the depth of the smithy, and where it stands in the camp.
        const float SmithW = 3.2f, SmithD = 2.4f;
        static readonly Vector3 SmithAt = new Vector3(8.6f, 0, 6.6f);
        const float SmithYaw = -90f;
        static readonly float[] WareX = { -2.4f, -1.74f, 1.74f, 2.4f };
        const float RackZ = SmithD - .04f;

        static void Barrel(Shape s, Matrix4x4 m, float scale = 1)
        {
            float k = scale;
            s.Lathe(m, new[] { 0, 0, .24f * k, 0, .3f * k, .22f * k, .31f * k, .42f * k, .3f * k, .62f * k, .24f * k, .84f * k, .2f * k, .84f * k, .2f * k, .8f * k, 0, .8f * k }, 14, Oak);
            s.Lathe(m, new[] { .262f * k, .1f * k, .272f * k, .105f * k, .28f * k, .15f * k, .272f * k, .155f * k }, 14, Iron);
            s.Lathe(m, new[] { .272f * k, .68f * k, .28f * k, .685f * k, .27f * k, .73f * k, .262f * k, .735f * k }, 14, Iron);
        }

        static Mesh ForgeMesh(out int[] used)
        {
            var s = new Shape(ForgeTints);
            var m = Matrix4x4.identity;
            float W = SmithW, D = SmithD;

            // Stone floor, back wall, and side walls that drop to a sill towards the front.
            s.Box(m, new Vector3(0, .06f, 0), new Vector3(W * 2 + .3f, .12f, D * 2 + .3f), Stone);
            s.Box(m, new Vector3(0, 1.4f, -D + .15f), new Vector3(W * 2, 2.56f, .3f), Stone);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (W - .15f);
                s.Box(m, new Vector3(x, 1.4f, -1.3f), new Vector3(.3f, 2.56f, 1.9f), Stone);
                s.Box(m, new Vector3(x, .56f, .97f), new Vector3(.3f, .88f, 2.64f), Stone);
                s.Box(m, new Vector3(x, 1.03f, .97f), new Vector3(.4f, .06f, 2.7f), Dark);
                s.Box(m, new Vector3(x, 1.9f, -.3f), new Vector3(.18f, 1.6f, .18f), Oak);
            }
            // Courses on the back wall, so the stone does not read as one slab.
            for (int i = 0; i < 4; i++)
                s.Box(m, new Vector3(0, .6f + i * .58f, -D + .31f), new Vector3(W * 2 - .7f, .035f, .02f), Dark);

            // Timber frame across the front: four posts on stone feet, a tie beam, and braces.
            float[] posts = { -3.05f, -1.07f, 1.07f, 3.05f };
            foreach (float x in posts)
            {
                s.Block(At(x, 0, D - .1f), .12f, new Vector2(.17f, .17f), .34f, new Vector2(.12f, .12f), Stone);
                s.Box(m, new Vector3(x, 1.49f, D - .1f), new Vector3(.2f, 2.3f, .2f), Oak);
            }
            s.Box(m, new Vector3(0, 2.74f, D - .1f), new Vector3(W * 2 + .3f, .2f, .24f), Dark);
            s.Box(m, new Vector3(0, 2.74f, -D + .15f), new Vector3(W * 2 + .3f, .2f, .24f), Dark);
            for (int side = -1; side <= 1; side += 2)
                s.Box(m, new Vector3(side * (W - .1f), 2.74f, 0), new Vector3(.24f, .2f, D * 2), Dark);
            foreach (float x in posts)
                for (int side = -1; side <= 1; side += 2)
                {
                    if (Mathf.Abs(x + side * .3f) > W) continue;
                    s.Box(m, new Vector3(x + side * .27f, 2.38f, D - .1f), new Vector3(.62f, .09f, .1f), new Vector3(0, 0, side * 45), Oak);
                }

            // Tiled roof with a ridge along the front, planked gables, and rafter ends under the eaves.
            const float ridge = 4.1f, eave = 2.76f, reach = 2.98f;
            float pitch = Mathf.Atan2(ridge - eave, reach) * Mathf.Rad2Deg, slope = Mathf.Sqrt(reach * reach + (ridge - eave) * (ridge - eave));
            for (int side = -1; side <= 1; side += 2)
            {
                s.Box(m, new Vector3(0, (ridge + eave) * .5f + .06f, side * reach * .5f), new Vector3(W * 2 + 1f, .09f, slope + .1f), new Vector3(side * pitch, 0, 0), Tile);
                // Battens across the tiles.
                for (int i = 1; i < 6; i++)
                {
                    float t = i / 6f;
                    s.Box(m, new Vector3(0, Mathf.Lerp(ridge, eave, t) + .13f, side * reach * t), new Vector3(W * 2 + 1.04f, .035f, .07f), new Vector3(side * pitch, 0, 0), Leather);
                }
                for (float x = -3.3f; x <= 3.31f; x += .825f)
                    s.Box(m, new Vector3(x, eave, side * (reach - .32f)), new Vector3(.09f, .11f, .7f), new Vector3(side * pitch, 0, 0), Dark);
                s.Block(At(side * (W - .02f), 0, 0), 2.84f, new Vector2(.06f, D + .05f), ridge - .06f, new Vector2(.06f, .04f), Oak);
            }
            s.Box(m, new Vector3(0, ridge + .12f, 0), new Vector3(W * 2 + 1.06f, .1f, .26f), Dark);

            // The hearth at the back left: a stone bed of coals under an iron hood and a stone stack.
            var h = At(-1.95f, 0, -1.45f);
            s.Box(h, new Vector3(0, .52f, 0), new Vector3(1.7f, .8f, 1.3f), Stone);
            s.Box(h, new Vector3(0, .96f, .62f), new Vector3(1.7f, .14f, .12f), Stone);
            s.Box(h, new Vector3(-.79f, .96f, 0), new Vector3(.12f, .14f, 1.3f), Stone);
            s.Box(h, new Vector3(.79f, .96f, 0), new Vector3(.12f, .14f, 1.3f), Stone);
            s.Box(h, new Vector3(0, .93f, -.03f), new Vector3(1.46f, .08f, 1.16f), Ember);
            var rng = new System.Random(4127);
            for (int i = 0; i < 22; i++)
            {
                float x = (float)rng.NextDouble() * 1.2f - .6f, z = (float)rng.NextDouble() * .9f - .5f;
                var turn = new Vector3((float)rng.NextDouble() * 50 - 25, (float)rng.NextDouble() * 180, (float)rng.NextDouble() * 50 - 25);
                float size = .08f + (float)rng.NextDouble() * .07f;
                s.Box(h, new Vector3(x, .985f, z), new Vector3(size, size * .7f, size * .9f), turn, i % 3 == 0 ? Ember : Iron);
            }
            for (int sx = -1; sx <= 1; sx += 2)
                s.Box(h, new Vector3(sx * .78f, 1.3f, .58f), new Vector3(.04f, .56f, .04f), Iron);
            s.Box(h, new Vector3(0, 1.6f, 0), new Vector3(1.76f, .06f, 1.36f), Iron);
            s.Block(h, 1.63f, new Vector2(.86f, .66f), 2.5f, new Vector2(.38f, .36f), Iron);
            s.Box(h, new Vector3(0, 3.75f, -.1f), new Vector3(.8f, 2.6f, .76f), Stone);
            s.Box(h, new Vector3(0, 5.09f, -.1f), new Vector3(.96f, .1f, .92f), Dark);
            s.Box(h, new Vector3(0, 5.2f, -.1f), new Vector3(.7f, .12f, .66f), Stone);
            // Bellows beside the bed.
            var bellows = h * Matrix4x4.Translate(new Vector3(1.22f, .78f, -.1f));
            s.Block(bellows * Matrix4x4.Rotate(Quaternion.Euler(0, 0, 90)), -.3f, new Vector2(.05f, .08f), .3f, new Vector2(.2f, .3f), Leather);
            s.Box(bellows, new Vector3(.32f, 0, 0), new Vector3(.05f, .46f, .66f), Oak);
            s.Box(bellows, new Vector3(.12f, -.5f, 0), new Vector3(.5f, .56f, .1f), Oak);
            // Split logs stacked against the side wall.
            for (int i = 0; i < 7; i++)
                s.Box(m, new Vector3(-2.85f + (i % 4) * .19f + (i / 4) * .1f, .22f + (i / 4) * .18f, .25f), new Vector3(.17f, .17f, .78f), new Vector3(0, (i * 37) % 9 - 4, (i * 53) % 40), i % 2 == 0 ? Oak : Dark);

            // The anvil on its stump, hammer left on the face.
            var a = At(-.45f, .12f, -.25f, 24);
            s.Lathe(a, new[] { 0, 0, .27f, 0, .285f, .44f, .26f, .46f, 0, .46f }, 16, Oak);
            s.Lathe(a, new[] { .279f, .29f, .292f, .3f, .293f, .35f, .284f, .36f }, 16, Iron);
            s.Box(a, new Vector3(0, .495f, 0), new Vector3(.2f, .07f, .36f), Iron);
            s.Block(a, .53f, new Vector2(.085f, .15f), .63f, new Vector2(.05f, .09f), Iron);
            s.Box(a, new Vector3(0, .69f, 0), new Vector3(.15f, .12f, .44f), Iron);
            s.Box(a, new Vector3(0, .715f, -.27f), new Vector3(.13f, .07f, .1f), Iron);
            s.Lathe(a * Matrix4x4.TRS(new Vector3(0, .695f, .22f), Quaternion.Euler(90, 0, 0), Vector3.one),
                new[] { .055f, 0, .042f, .12f, .014f, .25f, 0, .262f }, 10, Iron);
            var hammer = a * Matrix4x4.TRS(new Vector3(.005f, .768f, -.03f), Quaternion.Euler(0, 38, 0), Vector3.one);
            s.Box(hammer, new Vector3(0, 0, -.03f), new Vector3(.026f, .026f, .3f), Oak);
            s.Box(hammer, new Vector3(0, 0, .13f), new Vector3(.11f, .05f, .05f), Iron);

            // The quench bucket.
            var q = At(-1.05f, .12f, .3f);
            s.Lathe(q, new[] { 0, 0, .2f, 0, .232f, .37f, .212f, .37f, .192f, .05f, 0, .05f }, 16, Oak);
            s.Lathe(q, new[] { .205f, .06f, .214f, .065f, .217f, .1f, .21f, .105f }, 16, Iron);
            s.Lathe(q, new[] { .225f, .26f, .234f, .265f, .237f, .3f, .23f, .305f }, 16, Iron);
            s.Lathe(q, new[] { .21f, .31f, 0, .31f }, 16, Iron);

            // The workbench along the back right, with the tools of the trade above it.
            var bench = At(1.55f, .12f, -1.82f);
            s.Box(bench, new Vector3(0, .84f, 0), new Vector3(2.5f, .09f, .66f), Oak);
            for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2)
                s.Box(bench, new Vector3(sx * 1.13f, .4f, sz * .25f), new Vector3(.1f, .8f, .1f), Dark);
            s.Box(bench, new Vector3(0, .22f, 0), new Vector3(2.3f, .05f, .5f), Dark);
            s.Box(bench, new Vector3(-.5f, .9f, .05f), new Vector3(.95f, .014f, .07f), new Vector3(0, 14, 0), Iron);
            s.Box(bench, new Vector3(-.97f, .9f, .17f), new Vector3(.04f, .03f, .2f), new Vector3(0, 14, 0), Gold);
            s.Block(bench * At(.35f, .885f, .08f, 15), 0, new Vector2(.1f, .045f), .05f, new Vector2(.085f, .03f), Gold);
            s.Block(bench * At(.6f, .885f, -.06f, -8), 0, new Vector2(.1f, .045f), .05f, new Vector2(.085f, .03f), Iron);
            s.Block(bench * At(.52f, .935f, .02f, 40), 0, new Vector2(.1f, .045f), .05f, new Vector2(.085f, .03f), Iron);
            s.Lathe(bench * At(.98f, .885f, 0), new[] { 0, 0, .13f, 0, .15f, .1f, .1f, .2f, .04f, .23f, 0, .235f }, 12, Iron);
            s.Box(bench, new Vector3(0, 1.62f, -.27f), new Vector3(2.4f, .07f, .05f), Dark);
            for (int i = 0; i < 5; i++)
            {
                float x = -.95f + i * .42f;
                s.Box(bench, new Vector3(x, 1.4f, -.24f), new Vector3(.028f, .42f, .028f), Oak);
                if (i % 2 == 0) s.Box(bench, new Vector3(x, 1.16f, -.24f), new Vector3(.14f, .07f, .06f), Iron);
                else
                {
                    s.Box(bench, new Vector3(x - .03f, 1.17f, -.24f), new Vector3(.02f, .3f, .02f), new Vector3(0, 0, 7), Iron);
                    s.Box(bench, new Vector3(x + .03f, 1.17f, -.24f), new Vector3(.02f, .3f, .02f), new Vector3(0, 0, -7), Iron);
                }
            }
            // A round shield on the wall over the anvil.
            var wall = Matrix4x4.TRS(new Vector3(-.35f, 1.95f, -D + .31f), Quaternion.Euler(90, 0, 0), Vector3.one);
            s.Lathe(wall, new[] { 0, 0, .4f, 0, .42f, .03f, .38f, .05f, .12f, .075f }, 18, Leather);
            s.Lathe(wall, new[] { .385f, .045f, .425f, .05f, .425f, .07f, .385f, .075f }, 18, Iron);
            s.Lathe(wall, new[] { .12f, .07f, .1f, .12f, .04f, .15f, 0, .155f }, 12, Gold);

            // The grindstone.
            var grind = At(2.25f, .12f, -.2f);
            for (int sz = -1; sz <= 1; sz += 2)
            {
                s.Box(grind, new Vector3(-.3f, .36f, sz * .16f), new Vector3(.07f, .76f, .06f), new Vector3(0, 0, -12), Dark);
                s.Box(grind, new Vector3(.3f, .36f, sz * .16f), new Vector3(.07f, .76f, .06f), new Vector3(0, 0, 12), Dark);
                s.Box(grind, new Vector3(0, .7f, sz * .16f), new Vector3(.66f, .06f, .06f), Dark);
            }
            s.Lathe(grind * Matrix4x4.TRS(new Vector3(0, .72f, -.07f), Quaternion.Euler(90, 0, 0), Vector3.one), new[] { 0, 0, .36f, 0, .37f, .02f, .37f, .12f, .36f, .14f, 0, .14f }, 20, Stone);
            s.Box(grind, new Vector3(0, .72f, 0), new Vector3(.035f, .035f, .5f), Iron);
            s.Box(grind, new Vector3(0, .62f, .27f), new Vector3(.035f, .22f, .035f), Iron);
            Barrel(s, At(2.62f, .12f, .75f));
            Barrel(s, At(2.55f, .12f, 1.5f), .82f);
            // Bar stock standing in the barrel.
            for (int i = 0; i < 4; i++)
                s.Box(m, new Vector3(2.55f + i * .06f, 1.25f, .72f + i * .03f), new Vector3(.028f, 1.2f, .028f), new Vector3(i * 4 - 6, 0, i * 3 - 4), Iron);

            // The counter in the middle bay, where the smith serves.
            s.Box(m, new Vector3(0, .56f, D - .12f), new Vector3(1.9f, .88f, .46f), Oak);
            for (int i = 0; i < 5; i++)
                s.Box(m, new Vector3(-.76f + i * .38f, .56f, D + .115f), new Vector3(.03f, .84f, .02f), Dark);
            s.Box(m, new Vector3(0, 1.04f, D - .12f), new Vector3(2.06f, .08f, .66f), Dark);
            s.Lathe(At(.68f, 1.08f, D - .14f), new[] { 0, 0, .07f, 0, .07f, .02f, .05f, .03f, .05f, .16f, .075f, .18f, .02f, .22f, 0, .22f }, 8, Iron);
            s.Box(m, new Vector3(.68f, 1.185f, D - .14f), new Vector3(.07f, .11f, .07f), Ember);
            s.Block(At(-.62f, 1.08f, D - .1f, 20), 0, new Vector2(.11f, .05f), .055f, new Vector2(.095f, .035f), Gold);
            s.Block(At(-.4f, 1.08f, D - .2f, -12), 0, new Vector2(.11f, .05f), .055f, new Vector2(.095f, .035f), Iron);

            // Display rails in the two side bays: swords on one side of the smith, bows on the other.
            for (int side = -1; side <= 1; side += 2)
            {
                s.Box(m, new Vector3(side * 2.06f, 1.71f, RackZ + .02f), new Vector3(1.78f, .09f, .06f), Dark);
                s.Box(m, new Vector3(side * 2.06f, .42f, RackZ + .02f), new Vector3(1.78f, .07f, .06f), Dark);
                s.Box(m, new Vector3(side * 2.06f, .25f, D - .1f), new Vector3(1.78f, .26f, .12f), Stone);
            }
            foreach (float x in WareX) s.Box(m, new Vector3(x, 1.71f, RackZ + .08f), new Vector3(.024f, .024f, .09f), Iron);

            // The sign over the counter: a gold blade on a dark board, hung on two chains.
            for (int side = -1; side <= 1; side += 2)
                s.Box(m, new Vector3(side * .46f, 2.56f, D + .08f), new Vector3(.02f, .18f, .02f), Iron);
            s.Box(m, new Vector3(0, 2.26f, D + .08f), new Vector3(1.2f, .44f, .05f), Dark);
            s.Box(m, new Vector3(0, 2.26f, D + .08f), new Vector3(1.26f, .05f, .07f), Iron);
            s.Box(m, new Vector3(.07f, 2.26f, D + .12f), new Vector3(.66f, .06f, .02f), Gold);
            s.Block(Matrix4x4.TRS(new Vector3(.4f, 2.26f, D + .12f), Quaternion.Euler(0, 0, -90), Vector3.one), 0, new Vector2(.03f, .01f), .12f, new Vector2(.002f, .01f), Gold);
            s.Box(m, new Vector3(-.26f, 2.26f, D + .12f), new Vector3(.045f, .24f, .025f), Gold);
            s.Box(m, new Vector3(-.36f, 2.26f, D + .12f), new Vector3(.16f, .045f, .025f), Leather);
            s.Box(m, new Vector3(-.455f, 2.26f, D + .12f), new Vector3(.05f, .07f, .03f), Gold);
            // Lanterns on the outer posts.
            for (int side = -1; side <= 1; side += 2)
            {
                var lantern = At(side * 3.05f, 2.0f, D + .14f);
                s.Box(lantern, new Vector3(0, .2f, -.08f), new Vector3(.03f, .03f, .2f), Iron);
                s.Box(lantern, new Vector3(0, 0, 0), new Vector3(.12f, .18f, .12f), Ember);
                s.Box(lantern, new Vector3(0, .1f, 0), new Vector3(.16f, .025f, .16f), Iron);
                s.Box(lantern, new Vector3(0, -.1f, 0), new Vector3(.14f, .025f, .14f), Iron);
                s.Block(lantern, .11f, new Vector2(.08f, .08f), .19f, new Vector2(.01f, .01f), Iron);
            }
            DressForge(s);
            var mesh = s.Bake("Forge");
            used = s.Used;
            return mesh;
        }

        static Mesh CordMesh()
        {
            var s = new Shape(new[] { new Color32(255, 255, 255, 255) });
            s.Box(Matrix4x4.identity, new Vector3(0, 0, -.15f), new Vector3(.005f, 1.13f, .005f), 0);
            return s.Bake("BowCord");
        }

        // What the keepers wear and carry. Origins: the hat's brim line, the hammer's grip.
        static Mesh SmithCap(out int[] used)
        {
            var s = new Shape(ForgeTints);
            s.Lathe(Matrix4x4.identity, new[] { .118f, 0, .124f, .05f, .112f, .1f, .07f, .135f, 0, .145f }, 14, Leather);
            s.Lathe(Matrix4x4.identity, new[] { .121f, .004f, .129f, .008f, .129f, .034f, .123f, .038f }, 14, Iron);
            s.Lathe(Matrix4x4.Translate(new Vector3(0, .028f, .124f)), new[] { 0, -.012f, .014f, -.008f, .014f, .008f, 0, .012f }, 8, Gold);
            var mesh = s.Bake("SmithCap"); used = s.Used; return mesh;
        }

        static Mesh SmithHammer(out int[] used)
        {
            var s = new Shape(ForgeTints);
            var m = Matrix4x4.identity;
            s.Box(m, new Vector3(0, -.19f, 0), new Vector3(.03f, .46f, .03f), Oak);
            s.Box(m, new Vector3(0, -.4f, 0), new Vector3(.085f, .1f, .2f), Iron);
            s.Box(m, new Vector3(0, -.4f, 0), new Vector3(.095f, .04f, .08f), Gold);
            var mesh = s.Bake("SmithHammer"); used = s.Used; return mesh;
        }

        static Material[] Pick(string[] names, int[] used)
        {
            var list = new Material[used.Length];
            for (int i = 0; i < used.Length; i++) list[i] = Load(Valley + names[used[i]] + ".mat");
            return list;
        }

        static Material Tint(string name, string from, Color color, Color emission, float gloss = -1)
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>(from);
            var fresh = new Material(source) { name = name };
            if (fresh.HasProperty("_Color")) fresh.color = color;
            if (gloss >= 0 && fresh.HasProperty("_Glossiness")) fresh.SetFloat("_Glossiness", gloss);
            if (emission.maxColorComponent > 0 && fresh.HasProperty("_EmissionColor"))
            {
                fresh.EnableKeyword("_EMISSION");
                fresh.SetColor("_EmissionColor", emission);
                fresh.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            return Keep(fresh, Smithy + "Materials/" + name + ".mat");
        }

        static Material Load(string path)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) throw new System.InvalidOperationException("Missing " + path);
            return m;
        }

        static GameObject Part(string name, Transform parent, Mesh mesh, Material[] materials)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = materials;
            return go;
        }

        static Light Lamp(string name, Transform parent, Vector3 at, Color colour, float intensity, float range)
        {
            var lamp = new GameObject(name);
            lamp.transform.SetParent(parent, false);
            lamp.transform.localPosition = at;
            var light = lamp.AddComponent<Light>();
            light.type = LightType.Point; light.color = colour; light.intensity = intensity; light.range = range;
            light.shadows = LightShadows.None;
            return light;
        }

        static GameObject BuildForge()
        {
            var forgeMesh = ForgeMesh(out int[] used);
            var cord = CordMesh();
            var cap = SmithCap(out int[] capUsed);
            var maul = SmithHammer(out int[] maulUsed);
            string library = Smithy + "Forge.asset";
            AssetDatabase.DeleteAsset(library);
            AssetDatabase.CreateAsset(forgeMesh, library);
            AssetDatabase.AddObjectToAsset(cord, library);
            AssetDatabase.AddObjectToAsset(cap, library);
            AssetDatabase.AddObjectToAsset(maul, library);


            // Camp weapon looks, slot by slot, and the two forged grades laid over them.
            Material blued = Load(Gear + "Blued steel.mat"), brass = Load(Gear + "Engraved brass.mat"),
                leather = Load(Gear + "Wrapped leather.mat"), oak = Load(Gear + "Oiled oak.mat");
            var tempered = Tint("Tempered steel", Gear + "Polished steel.mat", new Color(1f, .93f, .82f), Color.black, .86f);
            var garnet = Tint("Garnet", Gear + "Moonstone.mat", new Color(.85f, .12f, .14f), new Color(.9f, .1f, .08f));
            var darkIron = Tint("Black iron", Gear + "Blued steel.mat", new Color(.3f, .3f, .34f), Color.black);
            var yew = Tint("Red yew", Gear + "Oiled oak.mat", new Color(.86f, .42f, .3f), Color.black);
            var star = Tint("Star steel", Gear + "Polished steel.mat", new Color(.62f, .88f, 1f), new Color(.1f, .42f, .62f), .92f);
            var sun = Tint("Sun gold", Gear + "Engraved brass.mat", new Color(1f, .86f, .42f), new Color(.3f, .2f, .03f), .9f);
            var gem = Tint("Star gem", Gear + "Moonstone.mat", new Color(.4f, .95f, 1f), new Color(.3f, 1.3f, 1.5f));
            var moonwood = Tint("Moonwood", Gear + "Oiled oak.mat", new Color(.74f, .86f, .96f), new Color(.03f, .1f, .14f));
            var cordMaterial = Load(Bows + "Bowstring.mat");

            Mesh sword = null, riser = BowMesh("Bow"), limb = BowMesh("BowLimb");
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Gear + "Sword.asset")) if (o is Mesh m && m.name == "Sword") sword = m;
            if (!sword || !riser || !limb) throw new System.InvalidOperationException("Sword or bow meshes are missing.");

            var root = new GameObject("Forge");
            var forge = root.AddComponent<CampForge>();
            Part("ForgeVisual", root.transform, forgeMesh, Pick(ForgeMaterials, used));
            forge.glow = Lamp("Hearth glow", root.transform, new Vector3(-1.95f, 1.4f, -1.2f), new Color(1f, .52f, .2f), 2.6f, 6f);
            ForgeFire(root.transform);
            Lamp("Counter lantern", root.transform, new Vector3(0, 2.25f, 1.7f), new Color(1f, .78f, .5f), 1.1f, 4.2f);

            var smith = new GameObject("Smith").AddComponent<CampKeeper>();
            smith.transform.SetParent(root.transform, false);
            // Set down behind the anvil, where the hammering is done; the counter is where customers are met.
            smith.transform.localPosition = new Vector3(-.65f, .12f, -.98f);
            smith.title = "대장장이"; smith.line = "걸려 있는 무기에 손을 대면 살 수 있습니다";
            smith.tint = new Color(.82f, .62f, .52f); smith.build = 1.14f; smith.stature = 1.04f;
            smith.hat = cap; smith.hatMaterials = Pick(ForgeMaterials, capUsed); smith.hatLift = .085f;
            smith.tool = maul; smith.toolMaterials = Pick(ForgeMaterials, maulUsed);
            // Left alone, the smith stands behind the anvil and hammers; sparks fly from its face.
            SmithGarb(smith, library);
            smith.craft = CampKeeper.Craft.Hammer;
            smith.serveSpot = new Vector3(0, .12f, 1.3f); smith.serveTurn = 0;
            smith.detour = true; smith.via = new Vector3(.5f, .12f, -.55f);
            // The middle of the anvil's face: the hammer and the bar are brought exactly here.
            var face = new GameObject("Anvil face").transform;
            face.SetParent(root.transform, false); face.localPosition = new Vector3(-.45f, .87f, -.25f);
            smith.anvil = face;
            smith.strike = Emit("Anvil sparks", root.transform, new Vector3(-.45f, .9f, -.25f), flameLook, 0, .55f, 3.2f, .045f,
                new Color(1f, .62f, .2f), new Color(1f, .95f, .65f), 55, .04f, -1.1f, .3f, 60);

            var shelf = new GameObject("Wares").transform;
            shelf.SetParent(root.transform, false);
            shelf.localPosition = new Vector3(0, 0, RackZ);

            // slots: steel, blued steel, brass, leather, moonstone, oak
            var sword1 = new[] { tempered, darkIron, brass, leather, garnet, oak };
            var sword2 = new[] { star, blued, sun, leather, gem, oak };
            var wares = new List<CampForge.Ware>();
            wares.Add(SwordWare(shelf, WareX[0], "강철 장검", 1, 80, 125, sword, sword1));
            wares.Add(SwordWare(shelf, WareX[1], "별빛 검", 2, 220, 160, sword, sword2));
            // riser: oak, leather, brass, moonstone   limb: oak, leather, brass
            wares.Add(BowWare(shelf, WareX[2], "사냥꾼의 활", 1, 80, 125, riser, limb, cord, yew, leather, brass, garnet, cordMaterial));
            wares.Add(BowWare(shelf, WareX[3], "정화의 활", 2, 220, 160, riser, limb, cord, moonwood, leather, sun, gem, cordMaterial));
            Fit(wares[2].node.Find("Bow"), 1); Fit(wares[3].node.Find("Bow"), 2);
            // The star sword is made with what the golems and the succubi leave. The bow of cleansing is what
            // wakes the seal the succubus queen lies under, so it cannot wait for her: it takes what the
            // slimes and the golems leave.
            wares[1].cores = wares[3].cores = 2; wares[1].gems = 1; wares[3].jelly = 3;
            forge.wares = wares.ToArray();

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, Smithy + "Forge.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static CampForge.Ware SwordWare(Transform shelf, float x, string title, int tier, int price, int edge, Mesh mesh, Material[] look)
        {
            var node = new GameObject(title).transform;
            node.SetParent(shelf, false);
            node.localPosition = new Vector3(x, 1.02f, .13f);
            // Hung point down from the guard: the grip is the mesh origin and the blade runs along +Y.
            var visual = Part("Sword", node, mesh, look).transform;
            visual.localPosition = new Vector3(0, .42f, 0);
            visual.localRotation = Quaternion.Euler(0, 0, 180);
            return new CampForge.Ware { title = title, role = WarriorRun.Role.Swordsman, tier = tier, price = price, edge = edge, node = node, length = 1.2f };
        }

        static CampForge.Ware BowWare(Transform shelf, float x, string title, int tier, int price, int edge, Mesh riser, Mesh limb, Mesh cord,
            Material wood, Material wrap, Material metal, Material jewel, Material cordMaterial)
        {
            var node = new GameObject(title).transform;
            node.SetParent(shelf, false);
            node.localPosition = new Vector3(x, 1.07f, .13f);
            // Seen from the side, with the string towards the next ware.
            var visual = new GameObject("Bow").transform;
            visual.SetParent(node, false);
            visual.localRotation = Quaternion.Euler(0, 90, 0);
            Part("Riser", visual, riser, new[] { wood, wrap, metal, jewel });
            var limbs = new[] { wood, wrap, metal };
            Part("UpperLimb", visual, limb, limbs).transform.localPosition = new Vector3(0, .1f, 0);
            var lower = Part("LowerLimb", visual, limb, limbs).transform;
            lower.localPosition = new Vector3(0, -.1f, 0); lower.localScale = new Vector3(1, -1, 1);
            Part("Cord", visual, cord, new[] { cordMaterial });
            return new CampForge.Ware { title = title, role = WarriorRun.Role.Archer, tier = tier, price = price, edge = edge, node = node, length = 1.1f };
        }

        static Mesh BowMesh(string name)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Bows + "Bow.asset")) if (o is Mesh m && m.name == name) return m;
            return null;
        }

        // What each forged grade of bow wears over the camp bow (TrailBowBuilder's fittings), and the colour
        // of its string. A fitting is a child called Trim of the part it lies on; whoever has the bow made
        // gets the same ones on the bow in hand (CampForge.Dress).
        const string Trim = "Trim";
        static void Fit(Transform bow, int grade)
        {
            if (!bow) throw new System.InvalidOperationException("A bow on the smith's rack is missing.");
            Mesh onRiser = BowMesh(grade == 1 ? "HunterRiser" : "PurifierRiser"), onLimb = BowMesh(grade == 1 ? "HunterLimb" : "PurifierLimb");
            if (!onRiser || !onLimb) throw new System.InvalidOperationException("Bow fittings are missing: run Tools > Blade Trail > Rebuild Bow Fittings first.");
            Material[] riserLook, limbLook; Material cord;
            // The bow of cleansing has a grip and limbs of its own as well, in place of the camp bow's, and
            // its lower limb wears wings of its own.
            Mesh grip = null, blade = null, onLow = grade == 1 ? null : BowMesh("PurifierLimbLow"); Material[] gripLook = null, bladeLook = null;
            if (grade == 1)
            {
                var brass = Load(Gear + "Engraved brass.mat");
                var garnet = Tint("Garnet", Gear + "Moonstone.mat", new Color(.85f, .12f, .14f), new Color(.9f, .1f, .08f));
                var antler = Tint("Antler", Gear + "Oiled oak.mat", new Color(1f, .94f, .8f), Color.black, .5f);
                riserLook = new[] { brass, garnet }; limbLook = new[] { brass, antler };
                cord = Tint("Waxed cord", Bows + "Bowstring.mat", new Color(.93f, .8f, .52f), Color.black);
            }
            else
            {
                // Its own gold, crystal, stones and feathers (TrailBowBuilder.Relic). Riser: white, crystal,
                // gold, stone. Limb: feather, crystal, gold, stone. The gold is third on the riser, where the
                // rack looks for the band it lights.
                const string Relic = Bows + "Relic/Relic ";
                Material gold = Load(Relic + "gold.mat"), crystal = Load(Relic + "crystal.mat"), gem = Load(Relic + "gem.mat");
                grip = BowMesh("PurifierGrip"); blade = BowMesh("PurifierBlade");
                if (!grip || !blade) throw new System.InvalidOperationException("The bow of cleansing is missing: run Tools > Blade Trail > Rebuild Bow Fittings first.");
                riserLook = gripLook = new[] { Load(Relic + "wrap.mat"), crystal, gold, gem };
                limbLook = bladeLook = new[] { Load(Relic + "feather.mat"), crystal, gold, gem };
                cord = Load(Relic + "cord.mat");
            }
            foreach (string part in new[] { "Riser", "UpperLimb", "LowerLimb" })
            {
                var on = bow.Find(part);
                if (!on) continue;
                for (int i = on.childCount - 1; i >= 0; i--) if (on.GetChild(i).name == Trim) Object.DestroyImmediate(on.GetChild(i).gameObject);
                if (grip)
                {
                    on.GetComponent<MeshFilter>().sharedMesh = part == "Riser" ? grip : blade;
                    on.GetComponent<MeshRenderer>().sharedMaterials = part == "Riser" ? gripLook : bladeLook;
                }
                Part(Trim, on, part == "Riser" ? onRiser : part == "LowerLimb" && onLow ? onLow : onLimb, part == "Riser" ? riserLook : limbLook);
            }
            var hung = bow.Find("Cord");
            if (hung && hung.GetComponent<MeshRenderer>()) hung.GetComponent<MeshRenderer>().sharedMaterials = new[] { cord };
        }

        // Puts the fittings on the two bows of the smithy as it stands, without building the camp again.
        [MenuItem("Tools/Blade Trail/Refit Forge Bows")]
        public static void RefitBows()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            string path = Smithy + "Forge.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var forge = root.GetComponent<CampForge>();
                if (!forge) throw new System.InvalidOperationException("Forge.prefab has no CampForge.");
                int done = 0;
                foreach (var ware in forge.wares)
                {
                    if (ware.role != WarriorRun.Role.Archer || ware.arrows > 0 || !ware.node) continue;
                    Fit(ware.node.Find("Bow"), ware.tier);
                    done++;
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
                AssetDatabase.SaveAssets();
                Debug.Log("Blade Trail: fittings put on " + done + " bows of the smithy.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // ---------------------------------------------------------------- apothecary

        const string Potions = "Assets/Camp/Apothecary/";
        const int Wood = 0, Teal = 1, Brass = 2, Cream = 3, Rock = 4, Red = 5, Blue = 6, Green = 7, Herb = 8, Black = 9, Walnut = 10, Purple = 11, Amber = 12, Paper = 13;
        static readonly string[] StallMaterials = { "Oak", "Cloth", "Gold", "StitchedCloth", "Stone", "Glass", "Glass", "Glass", "Leaf", "Iron", "Oak", "Glass", "Glass", "StitchedCloth" };
        static readonly Color32[] StallTints =
        {
            new Color32(131, 82, 48, 225), new Color32(22, 84, 96, 230), new Color32(216, 164, 79, 230), new Color32(222, 205, 170, 230),
            new Color32(148, 139, 121, 225), new Color32(214, 44, 52, 240), new Color32(52, 118, 226, 240), new Color32(64, 190, 110, 240),
            new Color32(78, 122, 58, 225), new Color32(44, 46, 49, 215), new Color32(74, 46, 30, 215),
            new Color32(156, 74, 214, 240), new Color32(244, 164, 44, 240), new Color32(240, 230, 204, 235)
        };
        const float StallW = 2.2f, StallD = 1.7f;
        static readonly Vector3 StallAt = new Vector3(-8.6f, 0, 4.5f);
        const float StallYaw = 90f;
        const float CounterZ = StallD - .12f;
        // Where the price cards lean on the counter.
        const float CardY = 1.105f, CardZ = CounterZ + .275f, CardTilt = -24f;
        // Six wares stand in a row along the counter, set out from the customer's left to right.
        static readonly float[] FlaskX = { 1.14f, .76f, .38f, 0, -.38f, -.76f, -1.14f };

        // Bottles are not baked into the stall: each spot gets the belt vial's own model, in the colour of its liquid.
        struct VialSpot { public Matrix4x4 at; public int liquid; public float scale; }
        static readonly System.Collections.Generic.List<VialSpot> vialSpots = new System.Collections.Generic.List<VialSpot>();
        const string VialPath = "Assets/Warrior/Valley/Meshes/Vial.asset";
        const float VialHalf = .0825f;
        static readonly string[] VialMaterials = { "Ember", "Glass", "Gold", "Iron", "Leather" };

        static void Bottle(Shape s, Matrix4x4 m, int liquid, float k = 1)
        {
            vialSpots.Add(new VialSpot { at = m, liquid = liquid, scale = k * 1.75f });
        }

        // The belt vial with its moonwater turned to another colour: the glass and the glowing core are
        // recoloured, the fittings kept.
        static Mesh TintedVial(string name, Color tone)
        {
            var source = AssetDatabase.LoadAssetAtPath<Mesh>(VialPath);
            if (!source) throw new System.InvalidOperationException("Missing " + VialPath);
            var mesh = Object.Instantiate(source);
            mesh.name = name;
            var colours = mesh.colors32;
            var done = new bool[colours.Length];
            for (int sub = 0; sub < 2 && sub < mesh.subMeshCount; sub++)
                foreach (int i in mesh.GetTriangles(sub))
                {
                    if (done[i]) continue;
                    done[i] = true;
                    var c = colours[i];
                    float bright = Mathf.Max(c.g, c.b), dim = c.r;
                    colours[i] = new Color32(Channel(tone.r, bright, dim), Channel(tone.g, bright, dim), Channel(tone.b, bright, dim), c.a);
                }
            mesh.colors32 = colours;
            return Keep(mesh, Potions + name + ".asset");
        }
        static byte Channel(float tone, float bright, float dim)
        {
            return (byte)Mathf.Min(255, tone * bright * 1.04f + (1 - tone) * dim * .44f);
        }

        static void Jar(Shape s, Matrix4x4 m, int body, float k = 1)
        {
            s.Lathe(m, new[] { 0, 0, .07f * k, 0, .085f * k, .04f * k, .085f * k, .15f * k, .06f * k, .18f * k, .06f * k, .2f * k, 0, .2f * k }, 10, body);
            s.Lathe(m, new[] { .068f * k, .2f * k, .068f * k, .225f * k, 0, .23f * k }, 10, Walnut);
        }

        static Mesh StallMesh(out int[] used)
        {
            var s = new Shape(StallTints);
            var m = Matrix4x4.identity;
            float W = StallW, D = StallD;
            vialSpots.Clear();

            // Plank floor, plank back wall, and low side panels.
            s.Box(m, new Vector3(0, .06f, 0), new Vector3(W * 2 + .2f, .12f, D * 2 + .2f), Walnut);
            for (int i = 0; i < 9; i++)
                s.Box(m, new Vector3(-W + .25f + i * .49f, 1.36f, -D + .06f), new Vector3(.46f, 2.48f, .06f), i % 2 == 0 ? Wood : Walnut);
            for (int side = -1; side <= 1; side += 2)
            {
                s.Box(m, new Vector3(side * (W - .05f), .62f, -.1f), new Vector3(.06f, 1.0f, D * 2 - .4f), Wood);
                s.Box(m, new Vector3(side * (W - .05f), 1.14f, -.1f), new Vector3(.12f, .05f, D * 2 - .3f), Walnut);
                for (int sz = -1; sz <= 1; sz += 2)
                    s.Box(m, new Vector3(side * (W - .08f), 1.42f, sz * (D - .08f)), new Vector3(.15f, 2.6f, .15f), Walnut);
            }
            s.Box(m, new Vector3(0, 2.66f, D - .08f), new Vector3(W * 2 + .1f, .14f, .16f), Walnut);
            s.Box(m, new Vector3(0, 2.66f, -D + .08f), new Vector3(W * 2 + .1f, .14f, .16f), Walnut);

            // Three shelves of stock on the back wall, a colour to a shelf: red at the bottom, blue above
            // it, and the two elixirs turn about along the top.
            for (int row = 0; row < 3; row++)
            {
                float y = .98f + row * .52f;
                s.Box(m, new Vector3(0, y, -D + .26f), new Vector3(W * 2 - .5f, .045f, .34f), Wood);
                for (int side = -1; side <= 1; side += 2)
                    s.Box(m, new Vector3(side * 1.6f, y - .1f, -D + .2f), new Vector3(.04f, .16f, .2f), Walnut);
                for (int i = 0; i < 9; i++)
                    Bottle(s, At(-1.36f + i * .34f, y + .0225f, -D + .26f), row == 0 ? Red : row == 1 ? Blue : i % 2 == 0 ? Green : Amber, .95f);
            }

            // The striped awning: a short slope to the back, a long one out over the customer.
            const float ridgeY = 3.34f, ridgeZ = -.25f, backY = 2.74f, frontY = 2.72f;
            float backZ = -D - .25f, frontZ = D + .75f;
            for (int i = 0; i < 9; i++)
            {
                float wide = (W * 2 + .44f) / 9f, x = -W - .22f + (i + .5f) * wide;
                int cloth = i % 2 == 0 ? Teal : Cream;
                float len = Mathf.Sqrt((ridgeZ - backZ) * (ridgeZ - backZ) + (ridgeY - backY) * (ridgeY - backY));
                float tilt = Mathf.Atan2(ridgeY - backY, ridgeZ - backZ) * Mathf.Rad2Deg;
                s.Box(m, new Vector3(x, (ridgeY + backY) * .5f, (ridgeZ + backZ) * .5f), new Vector3(wide + .004f, .03f, len), new Vector3(-tilt, 0, 0), cloth);
                len = Mathf.Sqrt((frontZ - ridgeZ) * (frontZ - ridgeZ) + (ridgeY - frontY) * (ridgeY - frontY));
                tilt = Mathf.Atan2(ridgeY - frontY, frontZ - ridgeZ) * Mathf.Rad2Deg;
                s.Box(m, new Vector3(x, (ridgeY + frontY) * .5f, (ridgeZ + frontZ) * .5f), new Vector3(wide + .004f, .03f, len), new Vector3(tilt, 0, 0), cloth);
                // The valance: one pointed tab under each stripe.
                s.Block(At(x, 0, frontZ - .01f), frontY - .3f, new Vector2(.02f, .012f), frontY, new Vector2(wide * .5f, .012f), cloth == Teal ? Cream : Teal);
                s.Lathe(At(x, frontY - .34f, frontZ - .01f), new[] { 0, 0, .028f, .028f, 0, .056f }, 6, Brass);
            }
            s.Box(m, new Vector3(0, ridgeY - .05f, ridgeZ), new Vector3(W * 2 + .3f, .09f, .09f), Walnut);
            for (int side = -1; side <= 1; side += 2)
            {
                // Poles that carry the awning out past the counter, and the king posts under the ridge.
                s.Box(m, new Vector3(side * (W + .1f), 1.39f, frontZ - .12f), new Vector3(.09f, 2.66f, .09f), Walnut);
                s.Lathe(At(side * (W + .1f), 2.72f, frontZ - .12f), new[] { .04f, 0, .06f, .05f, .03f, .11f, 0, .12f }, 8, Brass);
                s.Box(m, new Vector3(side * (W - .08f), 3.0f, ridgeZ), new Vector3(.1f, .6f, .1f), Walnut);
                s.Box(m, new Vector3(side * (W + .1f), frontY - .05f, (frontZ + D) * .5f - .1f), new Vector3(.07f, .07f, frontZ - D), Walnut);
            }
            s.Box(m, new Vector3(0, frontY - .05f, frontZ - .12f), new Vector3(W * 2 + .3f, .07f, .07f), Walnut);

            // The counter, with its runner and the two trays the wares stand on.
            s.Box(m, new Vector3(0, .54f, CounterZ), new Vector3(2.9f, .84f, .5f), Wood);
            for (int i = 0; i < 7; i++)
                s.Box(m, new Vector3(-1.26f + i * .42f, .54f, CounterZ + .255f), new Vector3(.03f, .8f, .02f), Walnut);
            s.Box(m, new Vector3(0, 1.0f, CounterZ), new Vector3(3.06f, .08f, .7f), Walnut);
            s.Box(m, new Vector3(0, 1.045f, CounterZ), new Vector3(2.6f, .012f, .72f), Teal);
            s.Box(m, new Vector3(0, .93f, CounterZ + .356f), new Vector3(2.6f, .22f, .012f), Teal);
            s.Box(m, new Vector3(0, .815f, CounterZ + .358f), new Vector3(2.6f, .028f, .014f), Brass);
            for (int i = 0; i < FlaskX.Length; i++)
            {
                // A brass tray for each ware, and its price card leaning in front, edged in the colour
                // of the ware. The price is written on it in the prefab.
                float x = FlaskX[i];
                s.Lathe(At(x, 1.051f, CounterZ + .06f), new[] { .12f, 0, .127f, .014f, .085f, .02f, 0, .02f }, 14, Brass);
                s.Box(m, new Vector3(x, CardY, CardZ), new Vector3(.2f, .11f, .008f), new Vector3(CardTilt, 0, 0), Paper);
                s.Box(m, new Vector3(x, CardY + .046f, CardZ - .0205f), new Vector3(.2f, .016f, .012f), new Vector3(CardTilt, 0, 0), i < 2 ? Red : i < 4 ? Blue : i == 4 ? Amber : i == 5 ? Green : Brass);
            }
            // Mortar and pestle at the end of the counter.
            var mortar = At(-1.42f, 1.04f, CounterZ - .2f);
            s.Lathe(mortar, new[] { 0, 0, .07f, 0, .11f, .1f, .095f, .1f, .06f, .03f, 0, .03f }, 12, Rock);
            s.Box(mortar, new Vector3(.03f, .13f, 0), new Vector3(.03f, .2f, .03f), new Vector3(0, 0, -28), Rock);

            // The cauldron, simmering on its coals.
            var pot = At(-1.38f, .12f, .15f);
            s.Lathe(pot, new[] { 0, .2f, .2f, .2f, .36f, .34f, .4f, .52f, .34f, .7f, .38f, .74f, .34f, .76f, .3f, .7f, 0, .7f }, 16, Black);
            s.Lathe(pot, new[] { .31f, .705f, 0, .705f }, 16, Green);
            for (int i = 0; i < 3; i++)
            {
                float a = i * 120 * Mathf.Deg2Rad + .5f;
                s.Box(pot, new Vector3(Mathf.Cos(a) * .27f, .12f, Mathf.Sin(a) * .27f), new Vector3(.05f, .26f, .05f), Black);
            }
            for (int i = 0; i < 6; i++)
                s.Box(pot, new Vector3(Mathf.Cos(i * 1.1f) * .13f, .04f, Mathf.Sin(i * 1.1f) * .13f), new Vector3(.09f, .06f, .08f), new Vector3(i * 20, i * 50, 0), i % 2 == 0 ? Brass : Black);

            // A crate of empties and a cask of spring water on the other side.
            var crate = At(1.45f, .12f, -.15f, 12);
            s.Box(crate, new Vector3(0, .24f, 0), new Vector3(.62f, .48f, .5f), Wood);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                s.Box(crate, new Vector3(sx * .29f, .24f, .255f), new Vector3(.06f, .5f, .02f), Walnut);
                s.Box(crate, new Vector3(sx * .29f, .24f, -.255f), new Vector3(.06f, .5f, .02f), Walnut);
            }
            for (int i = 0; i < 5; i++) Bottle(s, crate * At(-.2f + (i % 3) * .2f, .48f, -.1f + (i / 3) * .2f), i % 2 == 0 ? Blue : Red, .7f);
            var cask = At(1.55f, .12f, .65f);
            s.Lathe(cask, new[] { 0, 0, .2f, 0, .25f, .2f, .26f, .36f, .25f, .52f, .2f, .7f, .17f, .7f, .17f, .67f, 0, .67f }, 12, Wood);
            s.Lathe(cask, new[] { .222f, .09f, .232f, .095f, .238f, .14f, .23f, .145f }, 12, Black);
            s.Lathe(cask, new[] { .236f, .56f, .244f, .565f, .236f, .6f, .228f, .605f }, 12, Black);

            // The sign: a red flask on a pale board.
            float signZ = frontZ - .1f;
            for (int side = -1; side <= 1; side += 2)
                s.Box(m, new Vector3(side * .34f, 2.55f, signZ), new Vector3(.018f, .2f, .018f), Black);
            s.Box(m, new Vector3(0, 2.2f, signZ), new Vector3(.9f, .52f, .045f), Cream);
            s.Box(m, new Vector3(0, 2.2f, signZ), new Vector3(.96f, .58f, .03f), Walnut);
            s.Lathe(Matrix4x4.TRS(new Vector3(0, 2.13f, signZ + .03f), Quaternion.Euler(90, 0, 0), Vector3.one), new[] { 0, 0, .13f, 0, .13f, .012f, 0, .012f }, 14, Red);
            s.Box(m, new Vector3(0, 2.3f, signZ + .036f), new Vector3(.07f, .12f, .012f), Red);
            s.Box(m, new Vector3(0, 2.375f, signZ + .036f), new Vector3(.11f, .03f, .014f), Brass);
            DressStall(s, frontZ);
            var mesh = s.Bake("PotionStand");
            used = s.Used;
            return mesh;
        }

        static Mesh FlaskMesh(string name, Color32 liquid, out int[] used)
        {
            var s = new Shape(new[] { liquid, new Color32(150, 104, 62, 235), new Color32(216, 164, 79, 230) });
            var m = Matrix4x4.identity;
            s.Lathe(m, new[] { 0, 0, .05f, 0, .078f, .03f, .088f, .09f, .072f, .15f, .032f, .195f, .027f, .25f, .035f, .262f, .035f, .277f, 0, .277f }, 14, 0);
            s.Lathe(m, new[] { .033f, .198f, .039f, .203f, .039f, .217f, .033f, .222f }, 14, 2);
            s.Lathe(m, new[] { .025f, .277f, .023f, .312f, 0, .314f }, 10, 1);
            var mesh = s.Bake(name);
            used = s.Used;
            return mesh;
        }

        // The alchemist's pointed hat. Origin on the brim line.
        static Mesh AlchemistHat(out int[] used)
        {
            var s = new Shape(StallTints);
            s.Lathe(Matrix4x4.identity, new[] { .245f, -.012f, .25f, 0, .12f, .03f, .105f, .1f, .06f, .26f, .02f, .4f, 0, .43f }, 16, Teal);
            s.Lathe(Matrix4x4.identity, new[] { .25f, 0, .245f, -.012f, .1f, -.004f, 0, -.004f }, 16, Teal);
            s.Lathe(Matrix4x4.identity, new[] { .118f, .034f, .124f, .04f, .118f, .085f, .11f, .09f }, 16, Brass);
            s.Lathe(Matrix4x4.Translate(new Vector3(0, .062f, .12f)), new[] { 0, -.02f, .02f, 0, 0, .02f }, 6, Red);
            var mesh = s.Bake("AlchemistHat"); used = s.Used; return mesh;
        }

        // A scroll of return: parchment rolled on a brass rod and tied with a red ribbon.
        static Mesh ScrollMesh(out int[] used)
        {
            var s = new Shape(StallTints);
            var m = Matrix4x4.identity;
            s.Lathe(m, new[] { 0, 0, .03f, 0, .035f, .012f, .03f, .024f, .014f, .03f, .014f, .31f, .03f, .316f, .035f, .328f, .03f, .34f, 0, .34f }, 12, Brass);
            s.Lathe(m, new[] { .016f, .035f, .047f, .035f, .047f, .305f, .016f, .305f }, 14, Paper);
            s.Lathe(m, new[] { .048f, .15f, .052f, .153f, .052f, .187f, .048f, .19f }, 14, Red);
            var mesh = s.Bake("ReturnScroll"); used = s.Used; return mesh;
        }

        static GameObject BuildApothecary()
        {
            var stallMesh = StallMesh(out int[] stallUsed);
            Folder("Assets/Camp", "Apothecary");
            var health = TintedVial("VialRed", new Color(1f, .06f, .09f));
            var mana = AssetDatabase.LoadAssetAtPath<Mesh>(VialPath);
            var green = TintedVial("VialGreen", new Color(.2f, 1f, .4f));
            var amber = TintedVial("VialAmber", new Color(1f, .68f, .1f));
            var hat = AlchemistHat(out int[] hatUsed);

            string library = Potions + "Apothecary.asset";
            AssetDatabase.DeleteAsset(library);
            AssetDatabase.CreateAsset(stallMesh, library);
            AssetDatabase.AddObjectToAsset(hat, library);
            var scroll = ScrollMesh(out int[] scrollUsed);
            AssetDatabase.AddObjectToAsset(scroll, library);

            var root = new GameObject("Apothecary");
            var shop = root.AddComponent<CampApothecary>();
            Part("StandVisual", root.transform, stallMesh, Pick(StallMaterials, stallUsed));
            Lamp("Stall lantern", root.transform, new Vector3(0, 2.3f, 1.2f), new Color(.8f, .95f, 1f), 1.2f, 4.6f);
            Lamp("Cauldron glow", root.transform, new Vector3(-1.38f, 1.1f, .15f), new Color(.35f, 1f, .5f), .9f, 2.4f);
            StallSteam(root.transform);

            var keeper = new GameObject("Alchemist").AddComponent<CampKeeper>();
            keeper.transform.SetParent(root.transform, false);
            // Set down beside the cauldron, facing it.
            keeper.transform.localPosition = new Vector3(-.6f, .12f, .15f);
            keeper.transform.localRotation = Quaternion.Euler(0, -90, 0);
            keeper.title = "연금술사"; keeper.line = "포션, 영약, 귀환 주문서  ·  쟁반 위의 물건을 바라보세요";
            // Left alone, the alchemist stirs the cauldron.
            keeper.craft = CampKeeper.Craft.Stir;
            keeper.serveSpot = new Vector3(0, .12f, .62f); keeper.serveTurn = 0;
            AlchemistGarb(keeper, library);
            keeper.tint = new Color(.62f, .84f, 1f); keeper.build = .96f; keeper.stature = .98f;
            keeper.hat = hat; keeper.hatMaterials = Pick(StallMaterials, hatUsed); keeper.hatLift = .1f;

            var flaskMaterials = new Material[VialMaterials.Length];
            for (int i = 0; i < flaskMaterials.Length; i++) flaskMaterials[i] = Load(Valley + VialMaterials[i] + ".mat");
            var stock = new GameObject("Stock").transform;
            stock.SetParent(root.transform, false);
            foreach (var spot in vialSpots)
            {
                var look = spot.liquid == Red ? health : spot.liquid == Green ? green : spot.liquid == Amber ? amber : mana;
                var vial = Part("Vial", stock, look, flaskMaterials).transform;
                vial.localPosition = spot.at.MultiplyPoint3x4(new Vector3(0, VialHalf * spot.scale, 0));
                vial.localRotation = spot.at.rotation;
                vial.localScale = Vector3.one * spot.scale;
                vial.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            shop.wares = new[]
            {
                Flask(root.transform, "체력 포션", CampApothecary.Kind.Health, 30, 1, FlaskX[0], health, flaskMaterials, 2f),
                Flask(root.transform, "체력 포션 꾸러미", CampApothecary.Kind.HealthPack, 80, 3, FlaskX[1], health, flaskMaterials, 2f),
                Flask(root.transform, "마력 포션", CampApothecary.Kind.Mana, 40, 1, FlaskX[2], mana, flaskMaterials, 2f),
                Flask(root.transform, "마력 포션 꾸러미", CampApothecary.Kind.ManaPack, 105, 3, FlaskX[3], mana, flaskMaterials, 2f),
                Flask(root.transform, "힘의 영약", CampApothecary.Kind.Might, 120, 1, FlaskX[4], amber, flaskMaterials, 2f),
                Flask(root.transform, "신속의 영약", CampApothecary.Kind.Swift, 90, 1, FlaskX[5], green, flaskMaterials, 2f),
                Scroll(root.transform, "귀환 주문서", 60, FlaskX[6], scroll, Pick(StallMaterials, scrollUsed))
            };
            var font = Resources.Load<Font>("TrailHud/TrailHangul");
            var ink = AssetDatabase.LoadAssetAtPath<Material>("Assets/Foes/Art/SignInk.mat");
            var lean = Quaternion.Euler(CardTilt, 0, 0);
            for (int i = 0; font && ink && i < shop.wares.Length; i++)
            {
                var price = new GameObject("Price " + shop.wares[i].title).AddComponent<TextMesh>();
                price.transform.SetParent(root.transform, false);
                price.transform.localPosition = new Vector3(FlaskX[i], CardY, CardZ) + lean * new Vector3(0, -.008f, .006f);
                price.transform.localRotation = lean * Quaternion.Euler(0, 180, 0);
                price.font = font; price.GetComponent<MeshRenderer>().sharedMaterial = ink;
                price.fontSize = 64; price.characterSize = .0085f;
                price.anchor = TextAnchor.MiddleCenter; price.alignment = TextAlignment.Center;
                price.color = new Color(.22f, .12f, .07f);
                price.text = shop.wares[i].price + " G";
            }
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, Potions + "Apothecary.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        // Two scrolls of return, crossed on their tray.
        static CampApothecary.Ware Scroll(Transform parent, string title, int price, float x, Mesh mesh, Material[] materials)
        {
            var node = new GameObject(title).transform;
            node.SetParent(parent, false);
            node.localPosition = new Vector3(x, 1.071f, CounterZ + .06f);
            for (int side = -1; side <= 1; side += 2)
            {
                var roll = Part("Scroll", node, mesh, materials).transform;
                roll.localPosition = new Vector3(side * .05f, 0, side * .03f);
                roll.localRotation = Quaternion.Euler(0, 0, side * 17f);
            }
            return new CampApothecary.Ware { title = title, kind = CampApothecary.Kind.Recall, price = price, amount = 1, node = node, height = .36f };
        }

        // One flask on its tray, or a bundle of three of the same size, two in front and one behind. The belt vial's origin is at
        // its middle, a turned flask's at its foot.
        static CampApothecary.Ware Flask(Transform parent, string title, CampApothecary.Kind kind, int price, int amount, float x, Mesh mesh, Material[] materials,
            float scale, float half = VialHalf)
        {
            var node = new GameObject(title).transform;
            node.SetParent(parent, false);
            node.localPosition = new Vector3(x, 1.071f, CounterZ + .06f);
            for (int i = 0; i < amount; i++)
            {
                var flask = Part("Flask", node, mesh, materials).transform;
                float a = (i * 120 - 90) * Mathf.Deg2Rad, r = amount > 1 ? .092f : 0;
                flask.localScale = Vector3.one * scale;
                flask.localPosition = new Vector3(Mathf.Cos(a) * r, half * scale, Mathf.Sin(a) * r);
                flask.localRotation = Quaternion.Euler(0, i * 70, 0);
            }
            return new CampApothecary.Ware { title = title, kind = kind, price = price, amount = amount, node = node, height = .38f };
        }

        // ---------------------------------------------------------------- scene

        // The old tents and the lodge leave the scene. What stood loose in the yard stays, and the two shops go in.
        static void Place(Piece[] pieces, GameObject forgePrefab, GameObject standPrefab)
        {
            var camp = GameObject.Find("Camp");
            if (!camp) camp = GameObject.Find("Highcamp");
            if (!camp) { Debug.LogWarning("Blade Trail: no Camp in the open scene. Assets were rebuilt, the scene was left alone."); return; }
            camp.name = "Camp";
            var old = camp.GetComponent<MeshRenderer>();
            ShadowCastingMode shadows = ShadowCastingMode.On; bool receive = true;
            if (old) { shadows = old.shadowCastingMode; receive = old.receiveShadows; Object.DestroyImmediate(old); }
            var filter = camp.GetComponent<MeshFilter>();
            if (filter) Object.DestroyImmediate(filter);
            foreach (string gone in new[] { "BlueTent", "RedTent", "Lodge", "Smithy", "PotionShop", "Dressing" })
            {
                var node = camp.transform.Find(gone);
                if (node) Object.DestroyImmediate(node.gameObject);
            }

            var yard = camp.transform.Find("Yard");
            if (!yard) yard = camp.transform.Find("CampYard");
            if (!yard)
            {
                yard = new GameObject("Yard").transform;
                yard.SetParent(camp.transform, false);
                yard.gameObject.AddComponent<MeshFilter>();
                var fresh = yard.gameObject.AddComponent<MeshRenderer>();
                fresh.shadowCastingMode = shadows; fresh.receiveShadows = receive;
            }
            yard.name = "Yard";
            yard.gameObject.layer = camp.layer;
            yard.GetComponent<MeshFilter>().sharedMesh = pieces[3].mesh;
            yard.GetComponent<MeshRenderer>().sharedMaterials = pieces[3].materials;

            Stand(camp.transform, forgePrefab, "Smithy", SmithAt, SmithYaw);
            Stand(camp.transform, standPrefab, "PotionShop", StallAt, StallYaw);
            DressYard(camp.transform);
            EditorSceneManager.MarkSceneDirty(camp.scene);
            EditorSceneManager.SaveScene(camp.scene);
        }

        static void Stand(Transform camp, GameObject prefab, string name, Vector3 at, float yaw)
        {
            var shop = (GameObject)PrefabUtility.InstantiatePrefab(prefab, camp);
            shop.name = name;
            shop.transform.localPosition = at;
            shop.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            foreach (var t in shop.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = camp.gameObject.layer;
        }
    }
}
