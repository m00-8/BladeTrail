using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static BladeTrail.Foes.Sculpt;

namespace BladeTrail.Foes
{
    // The three hunting grounds, their roads and the road to the gate: the mountains are cut back, floors are laid, and each ground is dressed in its own theme.
    public static partial class FoeBuilder
    {
        const string GroundsName = "Hunting grounds";
        static readonly Color QuarryDust = new Color(.6f, .52f, .4f), QuarryStone = new Color(.42f, .4f, .38f), QuarryPath = new Color(.7f, .6f, .44f);
        static readonly Color HollowSoil = new Color(.22f, .15f, .25f), HollowAsh = new Color(.36f, .26f, .38f), HollowPath = new Color(.42f, .25f, .36f);
        static readonly Color HollowRock = new Color(.2f, .14f, .25f), HollowRockLight = new Color(.4f, .3f, .46f);

        // ---------------------------------------------------------------- props

        delegate float Shape(Vector3 p, out int id);

        static Mesh Prop(string name, Vector3 min, Vector3 max, float cell, Shape shape, System.Func<Vector3, Vector3, Color> stone, Color light, string library)
        {
            var mesh = Build(name, min, max, cell, Vector3.zero, p => shape(p, out _),
                (Vector3 p, Vector3 n, out int m) => { shape(p, out m); return m == 1 ? light : stone(p, n); }, 2, cell * 4);
            AssetDatabase.AddObjectToAsset(mesh, library);
            return mesh;
        }

        static Color HollowColour(Vector3 p, Vector3 n)
        {
            Cells(p * 1.6f, out _, out _, out float id);
            return Mix(HollowRock, HollowRockLight, Fbm(p * 1.8f, 3) * .7f + id * .4f);
        }

        static float Boulder(Vector3 p, bool tall, out int id)
        {
            id = 0;
            float d = tall ? Ell(p, V(0, 1.8f, 0), V(1.3f, 2.3f, 1.2f)) : Ell(p, V(0, 1.05f, 0), V(1.9f, 1.5f, 1.6f));
            d = Smin(d, tall ? Ell(p, V(-.9f, .7f, .3f), V(1.2f, .95f, 1.1f)) : Ell(p, V(1.25f, .6f, .5f), V(1.1f, .85f, 1f)), .4f);
            return d + Rock(p + (tall ? V(9, 2, 4) : V(3, 7, 1)), .85f, .34f, out _);
        }

        static float Crystals(Vector3 p, out int id)
        {
            float bed = Ell(p, V(0, .2f, 0), V(1.15f, .5f, 1.05f)) + Rock(p, 1.5f, .16f, out _);
            float spikes = 9;
            for (int i = 0; i < 6; i++)
            {
                float a = i * 1.05f + .3f, lean = .25f + .5f * Hash(i, 3, 9), tall = 1.1f + 1.7f * Hash(i, 5, 2);
                Vector3 foot = V(Mathf.Cos(a) * .45f * (i % 2), .15f, Mathf.Sin(a) * .45f * (i % 2));
                Vector3 tip = foot + V(Mathf.Cos(a) * lean, 1, Mathf.Sin(a) * lean).normalized * tall;
                spikes = Mathf.Min(spikes, Cap(p, foot, tip, .14f + tall * .07f, .02f));
            }
            id = spikes < bed ? 1 : 0;
            return Mathf.Min(bed, spikes);
        }

        // The standing stone in the middle of the quarry, its seams alight.
        static float Monolith(Vector3 p, out int id)
        {
            Vector3 q = Quaternion.Euler(0, 0, 5) * p;
            float d = Box(q, V(0, 2.9f, 0), V(.95f, 2.9f, .62f), .3f);
            d = Smin(d, Ell(p, V(0, .3f, 0), V(1.9f, .7f, 1.7f)), .4f);
            d += Rock(p, 1.5f, .13f, out float groove);
            id = groove > .82f && p.y > .9f ? 1 : 0;
            return d;
        }

        static float Spire(Vector3 p, out int id)
        {
            float d = Cap(p, V(0, -.2f, 0), V(.3f, 2.2f, .2f), .6f, .32f);
            d = Smin(d, Cap(p, V(.3f, 2.2f, .2f), V(-.1f, 4.3f, .1f), .32f, .04f), .2f);
            for (int i = 0; i < 9; i++)
            {
                float a = i * 2.4f, h = .5f + i * .38f;
                Vector3 foot = V(.07f * h, h, .05f * h), dir = V(Mathf.Cos(a), .5f, Mathf.Sin(a)).normalized;
                d = Smin(d, Cap(p, foot, foot + dir * (.95f - i * .05f), .12f, .012f), .08f);
            }
            d += (Fbm(p * 2.3f, 3) - .5f) * .14f;
            id = p.y > 3.95f ? 1 : 0;
            return d;
        }

        // The altar in the middle of the hollow: a ringed dais and a tall rose crystal.
        static float Altar(Vector3 p, out int id)
        {
            float ring = new Vector2(p.x, p.z).magnitude;
            float dais = Mathf.Max(ring - 1.65f, Mathf.Abs(p.y - .2f) - .22f) - .06f;
            dais = Mathf.Min(dais, Mathf.Max(ring - 1.15f, Mathf.Abs(p.y - .5f) - .14f) - .05f);
            dais += Rock(p, 1.8f, .07f, out float groove);
            float crystal = Cap(p, V(0, .5f, 0), V(0, 3.4f, 0), .5f, .04f);
            for (int i = 0; i < 4; i++)
            {
                float a = i * 1.57f + .5f;
                crystal = Mathf.Min(crystal, Cap(p, V(Mathf.Cos(a) * .3f, .5f, Mathf.Sin(a) * .3f), V(Mathf.Cos(a) * .85f, 1.7f + i * .22f, Mathf.Sin(a) * .85f), .22f, .02f));
            }
            id = crystal < dais || groove > .85f ? 1 : 0;
            return Mathf.Min(dais, crystal);
        }

        // ---------------------------------------------------------------- floor

        static readonly Color MeadowSoil = new Color(.3f, .4f, .2f), MeadowTurf = new Color(.42f, .5f, .26f), MeadowPath = new Color(.6f, .52f, .36f);
        static readonly Color RoadSoil = new Color(.4f, .4f, .3f), RoadPath = new Color(.62f, .55f, .42f);

        static void Finish(Mesh mesh, List<Vector3> v, List<Color32> c, List<Vector2> uv, List<int> t)
        {
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(v); mesh.SetColors(c); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        }

        // A round floor with a worn track from where its road comes in to the middle.
        static Mesh Floor(string name, Vector3 centre, HuntMap.Road road, Color soil, Color stone, Color path)
        {
            var v = new List<Vector3>(); var c = new List<Color32>(); var uv = new List<Vector2>(); var t = new List<int>();
            const int rings = 18, spokes = 80;
            float reach = HuntMap.Radius + 3.5f;
            var track = new HuntMap.Road(road.from, centre, 0);
            System.Func<Vector3, Color> shade = p =>
            {
                float n = Fbm(p * .22f, 4), fine = Fbm(p * 1.3f, 2);
                Color ground = Mix(soil, stone, n * 1.5f - .3f + (fine - .5f) * .5f);
                float worn = Mathf.Clamp01(1 - HuntMap.FromRoad(track, p.x, p.z) / 3.4f) * Mathf.Clamp01((p - centre).magnitude / 4f + .2f);
                return Mix(ground, path, worn * .8f);
            };
            v.Add(centre + Vector3.up * .03f); c.Add(shade(centre)); uv.Add(new Vector2(centre.x, centre.z));
            for (int r = 1; r <= rings; r++)
                for (int s = 0; s < spokes; s++)
                {
                    float a = s * Mathf.PI * 2 / spokes, radius = reach * r / rings;
                    Vector3 p = centre + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius;
                    // The last rings sink into the cut rock so no edge shows.
                    p.y = r == rings ? -.7f : r == rings - 1 ? -.1f : .03f + (Fbm(p * .35f, 2) - .5f) * .05f;
                    v.Add(p); c.Add(shade(p)); uv.Add(new Vector2(p.x, p.z));
                }
            for (int s = 0; s < spokes; s++) { t.Add(0); t.Add(1 + (s + 1) % spokes); t.Add(1 + s); }
            for (int r = 1; r < rings; r++)
                for (int s = 0; s < spokes; s++)
                {
                    int a = 1 + (r - 1) * spokes + s, b = 1 + (r - 1) * spokes + (s + 1) % spokes, d = a + spokes, e = b + spokes;
                    t.Add(a); t.Add(b); t.Add(e); t.Add(a); t.Add(e); t.Add(d);
                }
            var mesh = new Mesh { name = name };
            Finish(mesh, v, c, uv, t);
            return mesh;
        }

        // A road laid a little above the ground it crosses, its edges sunk out of sight.
        static Mesh RoadFloor(string name, HuntMap.Road road, float before, float after, Color soil, Color path)
        {
            var v = new List<Vector3>(); var c = new List<Color32>(); var uv = new List<Vector2>(); var t = new List<int>();
            Vector3 way = (road.to - road.from).normalized, side = new Vector3(way.z, 0, -way.x);
            Vector3 from = road.from - way * before, to = road.to + way * after;
            float half = road.half + 1.9f;
            int steps = Mathf.CeilToInt((to - from).magnitude);
            float[] across = { -1, -.82f, -.45f, 0, .45f, .82f, 1 };
            for (int i = 0; i <= steps; i++)
                for (int k = 0; k < across.Length; k++)
                {
                    Vector3 p = Vector3.Lerp(from, to, i / (float)steps) + side * (across[k] * half);
                    bool rim = k == 0 || k == across.Length - 1, end = i == 0 || i == steps;
                    p.y = rim || end ? -.25f : .05f;
                    v.Add(p); uv.Add(new Vector2(p.x, p.z));
                    c.Add(Mix(path, soil, Mathf.Abs(across[k]) * .7f + (Fbm(p * 1.1f, 2) - .5f) * .5f));
                }
            for (int i = 0; i < steps; i++)
                for (int k = 0; k < across.Length - 1; k++)
                {
                    int a = i * across.Length + k, b = a + 1, d = a + across.Length, e = d + 1;
                    t.Add(a); t.Add(e); t.Add(b); t.Add(a); t.Add(d); t.Add(e);
                }
            var mesh = new Mesh { name = name };
            Finish(mesh, v, c, uv, t);
            if (mesh.normals[across.Length + 3].y < 0) { t.Reverse(); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateTangents(); }
            return mesh;
        }

        // ---------------------------------------------------------------- mountains

        static readonly Vector3[] Grounds = { HuntMap.Meadow, HuntMap.Quarry, HuntMap.Hollow };
        // The hall as it now stands, with room to walk round its walls.
        static readonly Vector4 HallBox = new Vector4(-26f, 26f, HuntMap.HallTurn - 121f, HuntMap.HallTurn - 77f);

        // How far a point is from every piece of open ground: 0 on it.
        static float Outside(Vector2 p)
        {
            float d = 1e9f;
            foreach (var ground in Grounds) d = Mathf.Min(d, Mathf.Max(0, (p - new Vector2(ground.x, ground.z)).magnitude - (HuntMap.Radius + 3.5f)));
            foreach (var road in HuntMap.Roads) d = Mathf.Min(d, Mathf.Max(0, HuntMap.FromRoad(road, p.x, p.y) - road.half - 2.4f));
            float dx = Mathf.Max(0, Mathf.Max(HallBox.x - p.x, p.x - HallBox.y)), dz = Mathf.Max(0, Mathf.Max(HallBox.z - p.y, p.y - HallBox.w));
            return Mathf.Min(d, Mathf.Sqrt(dx * dx + dz * dz));
        }

        static void Carve(Transform scenery)
        {
            var peaks = scenery.Find("High peaks");
            var filter = peaks ? peaks.GetComponentInChildren<MeshFilter>() : null;
            if (!filter || !filter.sharedMesh) { Debug.LogWarning("Blade Trail: High peaks not found; the mountains were left as they are."); return; }
            string kept = Art + "HighPeaksOriginal.asset";
            var original = AssetDatabase.LoadAssetAtPath<Mesh>(kept);
            if (!original)
            {
                original = Object.Instantiate(filter.sharedMesh);
                original.name = "HighPeaksOriginal";
                AssetDatabase.CreateAsset(original, kept);
            }
            var carved = Object.Instantiate(original);
            carved.name = "HighPeaksCarved";
            var points = carved.vertices; var frame = filter.transform;
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 w = frame.TransformPoint(points[i]);
                float d = Outside(new Vector2(w.x, w.z));
                if (d > 18f) continue;
                // Walls rise steeply from the floor, then ease back into the old slope.
                float keep = Mathf.SmoothStep(0, 1, d / 18f);
                w.y = d <= 0 ? -.9f : Mathf.Lerp(Mathf.Min(w.y, d * 1.9f - .9f), w.y, keep * keep);
                points[i] = frame.InverseTransformPoint(w);
            }
            carved.vertices = points;
            carved.RecalculateNormals(); carved.RecalculateBounds();
            var live = Keep(carved, Art + "HighPeaksCarved.asset");
            // Copied into an asset that is already on the graphics card, the new shape is not drawn until it is sent again.
            live.vertices = live.vertices; live.RecalculateNormals(); live.RecalculateBounds(); live.UploadMeshData(false);
            filter.sharedMesh = live;
            EditorUtility.SetDirty(live); EditorUtility.SetDirty(filter);
        }

        // ---------------------------------------------------------------- scene

        static GameObject Put(string name, Transform parent, Mesh mesh, Vector3 at, float yaw, float scale, params Material[] materials)
        {
            var t = Part(name, parent, at, mesh, materials);
            t.localRotation = Quaternion.Euler(0, yaw, 0); t.localScale = Vector3.one * scale;
            return t.gameObject;
        }

        static void Lamp(string name, Transform parent, Vector3 at, Color colour, float intensity, float range)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(parent, false); light.transform.localPosition = at;
            light.type = LightType.Point; light.color = colour; light.intensity = intensity; light.range = range; light.shadows = LightShadows.None;
        }

        static Mesh signWood; static Material signInk;
        static void Sign(Transform parent, Vector3 at, float yaw, string text, Material wood, Font font)
        {
            var root = new GameObject("Signpost").transform;
            root.SetParent(parent, false); root.localPosition = at; root.localRotation = Quaternion.Euler(0, yaw, 0);
            foreach (var piece in new[] { new[] { V(0, 1.1f, 0), V(.14f, 2.2f, .14f) }, new[] { V(0, 1.85f, -.09f), V(2.3f, .62f, .07f) } })
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(cube.GetComponent<Collider>());
                cube.transform.SetParent(root, false); cube.transform.localPosition = piece[0]; cube.transform.localScale = piece[1];
                cube.GetComponent<MeshFilter>().sharedMesh = signWood;
                cube.GetComponent<MeshRenderer>().sharedMaterial = wood;
            }
            if (!font) return;
            var label = new GameObject("Words").AddComponent<TextMesh>();
            label.transform.SetParent(root, false); label.transform.localPosition = V(0, 1.85f, -.135f);
            label.font = font; label.GetComponent<MeshRenderer>().sharedMaterial = signInk;
            label.text = text; label.fontSize = 64; label.characterSize = .034f; label.anchor = TextAnchor.MiddleCenter; label.alignment = TextAlignment.Center;
            label.color = new Color(1f, .93f, .75f);
        }

        // The gateway to a hunting ground: two rough pillars and a lintel with its seams alight.
        static float Arch(Vector3 p, out int id)
        {
            float d = 9;
            for (int side = -1; side <= 1; side += 2)
            {
                d = Mathf.Min(d, Box(p, V(side * 4.45f, 2.5f, 0), V(.5f, 2.9f, .55f), .22f));
                d = Mathf.Min(d, Box(p, V(side * 4.45f, .25f, 0), V(.72f, .5f, .78f), .2f));
            }
            d = Smin(d, Box(p, V(0, 5.35f, 0), V(5.5f, .42f, .6f), .22f), .25f);
            d = Smin(d, Box(p, V(0, 6f, 0), V(1.1f, .5f, .5f), .25f), .3f);
            d += Rock(p, 1.5f, .12f, out _);
            // A lit stone set in the keystone, and one in the head of each pillar.
            float gem = Mathf.Abs(p.x) + Mathf.Abs(p.y - 6f);
            float eye = Mathf.Abs(Mathf.Abs(p.x) - 4.45f) + Mathf.Abs(p.y - 4.3f);
            id = gem < .5f || eye < .3f ? 1 : 0;
            return d;
        }

        // A cube that carries one colour, for the valley's materials that take theirs from the mesh.
        static Mesh Tinted(string name, Color32 colour, string library)
        {
            var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var mesh = Object.Instantiate(probe.GetComponent<MeshFilter>().sharedMesh);
            Object.DestroyImmediate(probe);
            mesh.name = name;
            var tint = new Color32[mesh.vertexCount];
            for (int i = 0; i < tint.Length; i++) tint[i] = colour;
            mesh.colors32 = tint;
            AssetDatabase.AddObjectToAsset(mesh, library);
            return mesh;
        }

        static Transform Slab(string name, Transform parent, Mesh mesh, Material look, Vector3 at, Vector3 size, float roll = 0)
        {
            var t = Part(name, parent, at, mesh, look);
            t.localScale = size; t.localRotation = Quaternion.Euler(0, 0, roll);
            t.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            return t;
        }

        // The arch stands across the road where it comes through the rim, hung with the ground's colours.
        static void Gateway(Transform parent, Mesh arch, Mesh cloth, Mesh trim, Material cloths, int road, Vector3 ground, Color light)
        {
            Vector3 way = (HuntMap.Roads[road].from - ground).normalized;
            var root = new GameObject("Gateway").transform;
            root.SetParent(parent, false);
            root.localPosition = ground + way * (HuntMap.Radius + 2.5f);
            root.localRotation = Quaternion.LookRotation(way);
            Part("Arch", root, Vector3.zero, arch, rock, glow);
            // Banners on both faces, one each side of the road, each with a pointed tail.
            for (int face = -1; face <= 1; face += 2)
                for (int side = -1; side <= 1; side += 2)
                {
                    var banner = new GameObject("Banner").transform;
                    banner.SetParent(root, false); banner.localPosition = V(side * 2.5f, 4.85f, face * .68f);
                    Slab("Cloth", banner, cloth, cloths, V(0, -1.05f, 0), V(1.1f, 2.1f, .03f));
                    Slab("Tail", banner, cloth, cloths, V(0, -2.1f, 0), V(.78f, .78f, .03f), 45);
                    Slab("Band", banner, trim, cloths, V(0, -.3f, face * .012f), V(1.1f, .12f, .03f));
                    Slab("Mark", banner, trim, cloths, V(0, -1.2f, face * .012f), V(.42f, .42f, .03f), 45);
                    Slab("Rod", banner, trim, cloths, V(0, .02f, 0), V(1.3f, .07f, .07f));
                }
            Lamp("Gateway light", root, V(0, 4.2f, 0), light, 1.8f, 13);
        }

        // A lamp post beside a road: a post, an arm reaching over the verge and a lantern hung from it.
        static void LampPost(Transform parent, Vector3 at, Vector3 inward, Mesh post, Mesh lantern, Material wood, Color light)
        {
            var root = new GameObject("Lamp post").transform;
            root.SetParent(parent, false); root.localPosition = at; root.localRotation = Quaternion.LookRotation(inward);
            Slab("Foot", root, post, wood, V(0, .12f, 0), V(.34f, .24f, .34f));
            Slab("Post", root, post, wood, V(0, 1.6f, 0), V(.15f, 3.2f, .15f));
            Slab("Arm", root, post, wood, V(0, 3.02f, .36f), V(.09f, .09f, .9f));
            var brace = Slab("Brace", root, post, wood, V(0, 2.72f, .22f), V(.07f, .07f, .6f));
            brace.localRotation = Quaternion.Euler(-45, 0, 0);
            Slab("Chain", root, post, wood, V(0, 2.84f, .72f), V(.025f, .28f, .025f));
            Slab("Cap", root, post, wood, V(0, 2.7f, .72f), V(.26f, .05f, .26f));
            Slab("Glass", root, lantern, glow, V(0, 2.54f, .72f), V(.19f, .28f, .19f));
            Slab("Base", root, post, wood, V(0, 2.38f, .72f), V(.24f, .05f, .24f));
            Lamp("Lantern", root, V(0, 2.5f, .9f), light, 1.5f, 10);
        }

        // Compass angle, anticlockwise from east, of the way from a ground's middle to where its road comes in.
        static float Opening(int road, Vector3 ground)
        {
            Vector3 way = HuntMap.Roads[road].from - ground;
            return Mathf.Atan2(way.z, way.x) * Mathf.Rad2Deg;
        }

        // The Star Gate and its doors were built at the north end of the valley. They are turned round
        // about the same line the game's numbers use, and so stand far to the south, opening north.
        static void MoveHall(Transform scenery)
        {
            var hall = scenery.Find("The Star Gate");
            if (hall) { hall.SetPositionAndRotation(new Vector3(0, 0, HuntMap.HallTurn), Quaternion.Euler(0, 180, 0)); EditorUtility.SetDirty(hall); }
            var left = scenery.Find("Left gate hinge"); var right = scenery.Find("Right gate hinge");
            if (left) { left.SetPositionAndRotation(HuntMap.Hall(-3, 0, 82), Quaternion.Euler(0, 180, 0)); EditorUtility.SetDirty(left); }
            if (right) { right.SetPositionAndRotation(HuntMap.Hall(3, 0, 82), Quaternion.Euler(0, 180, 0)); EditorUtility.SetDirty(right); }
            var actors = scenery.Find("Slimes and gatekeeper");
            if (actors)
            {
                int slime = 0;
                foreach (Transform actor in actors)
                {
                    if (actor.name.StartsWith("Guardian")) actor.SetPositionAndRotation(HuntMap.Hall(0, 0, 104), Quaternion.Euler(0, 13, 0));
                    else actor.position = HuntMap.Meadow + V(-1.6f + 1.6f * slime++, 0, 2f - Mathf.Abs(slime - 2) * 2f);
                    EditorUtility.SetDirty(actor);
                }
            }
        }

        // Trees, rocks and flowers that stood where a road now runs are taken away.
        static void ClearRoads(Transform scenery)
        {
            var flora = scenery.Find("Valley flora");
            if (!flora) return;
            for (int i = flora.childCount - 1; i >= 0; i--)
            {
                Vector3 p = flora.GetChild(i).position;
                foreach (var road in HuntMap.Roads)
                    if (HuntMap.FromRoad(road, p.x, p.z) < road.half + 3.2f) { Object.DestroyImmediate(flora.GetChild(i).gameObject); break; }
            }
        }

        // The slimes walk on a NavMesh: it is baked again on the floor of their own ground.
        static void MoveSlimes(string library)
        {
            var field = Object.FindFirstObjectByType<SlimeField>();
            if (!field || !field.surface) { Debug.LogWarning("Blade Trail: Slime Meadow not found; the slimes were left where they were."); return; }
            Vector3 middle = HuntMap.Meadow; float half = HuntMap.MeadowHalf;
            Vector3 old = new Vector3(field.fieldBounds.center.x, 0, field.fieldBounds.center.y);
            field.fieldBounds = new Rect(middle.x - half, middle.z - half, half * 2, half * 2);
            var surface = field.surface;
            surface.center = new Vector3(middle.x, 1, middle.z); surface.size = new Vector3(half * 2 + 2, 4, half * 2 + 2);
            var plate = new Mesh { name = "SlimeMeadowPlate" };
            float w = half + 3;
            plate.vertices = new[] { middle + V(-w, 0, -w), middle + V(-w, 0, w), middle + V(w, 0, w), middle + V(w, 0, -w) };
            plate.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            plate.RecalculateNormals(); plate.RecalculateBounds();
            AssetDatabase.AddObjectToAsset(plate, library);
            var bake = field.transform.Find("Bake geometry");
            var collider = bake ? bake.GetComponent<MeshCollider>() : null;
            if (collider) { bake.SetPositionAndRotation(Vector3.zero, Quaternion.identity); collider.sharedMesh = plate; EditorUtility.SetDirty(collider); }
            // The meadow in the valley had trees to walk round; this one is open.
            var blocked = field.transform.Find("Obstacle footprints");
            if (blocked) for (int i = blocked.childCount - 1; i >= 0; i--) Object.DestroyImmediate(blocked.GetChild(i).gameObject);
            if (field.spawnPoints != null)
                foreach (var mark in field.spawnPoints)
                    if (mark) mark.position = middle + (mark.position - old) * .8f;
            Physics.SyncTransforms();
            string path = AssetDatabase.GetAssetPath(surface.navMeshData);
            if (string.IsNullOrEmpty(path)) path = "Assets/BladeTrail/Navigation/SlimeMeadow.asset";
            surface.RemoveData();
            surface.BuildNavMesh();
            if (surface.navMeshData)
            {
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(surface.navMeshData, path);
            }
            EditorUtility.SetDirty(surface); EditorUtility.SetDirty(field);
        }

        [MenuItem("Tools/Blade Trail/Rebuild World Layout")]
        public static void RebuildLayout()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("Blade Trail: leave play mode before rebuilding the world."); return; }
            try { EditorUtility.DisplayProgressBar("Blade Trail", "Laying out the hunting grounds and the gate", .5f); BuildMap(); }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.SaveAssets();
            Debug.Log("Blade Trail: world laid out.");
        }

        static void BuildMap()
        {
            var scenery = GameObject.Find("Trail scenery");
            if (!scenery) { Debug.LogWarning("Blade Trail: open the MountainPass scene before rebuilding the hunting grounds."); return; }
            var old = scenery.transform.Find(GroundsName);
            if (old) Object.DestroyImmediate(old.gameObject);
            Materials();
            Carve(scenery.transform);
            MoveHall(scenery.transform);
            ClearRoads(scenery.transform);

            string library = Art + "HuntingGrounds.asset";
            AssetDatabase.DeleteAsset(library);
            var meadowFloor = Floor("MeadowFloor", HuntMap.Meadow, HuntMap.Roads[HuntMap.ToMeadow], MeadowSoil, MeadowTurf, MeadowPath);
            AssetDatabase.CreateAsset(meadowFloor, library);
            var quarryFloor = Floor("QuarryFloor", HuntMap.Quarry, HuntMap.Roads[HuntMap.ToQuarry], QuarryDust, QuarryStone, QuarryPath);
            AssetDatabase.AddObjectToAsset(quarryFloor, library);
            var hollowFloor = Floor("HollowFloor", HuntMap.Hollow, HuntMap.Roads[HuntMap.ToHollow], HollowSoil, HollowAsh, HollowPath);
            AssetDatabase.AddObjectToAsset(hollowFloor, library);
            var ground = Finish("FoeGround", "Stone", .1f, 0, 3.2f);

            System.Func<Vector3, Vector3, Color> warm = RockColour, cold = HollowColour;
            var boulderA = Prop("BoulderA", V(-2.6f, -.5f, -2.3f), V(3f, 3f, 2.3f), .085f, (Vector3 p, out int id) => Boulder(p, false, out id), warm, Amber, library);
            var boulderB = Prop("BoulderB", V(-2.6f, -.5f, -1.9f), V(1.9f, 4.6f, 1.9f), .085f, (Vector3 p, out int id) => Boulder(p, true, out id), warm, Amber, library);
            var amber = Prop("AmberCrystals", V(-2f, -.4f, -2f), V(2f, 3.3f, 2f), .05f, Crystals, warm, Amber, library);
            var monolith = Prop("Monolith", V(-2.4f, -.5f, -2.2f), V(2.4f, 6.4f, 2.2f), .07f, Monolith, warm, Amber, library);
            var darkA = Prop("DarkBoulderA", V(-2.6f, -.5f, -2.3f), V(3f, 3f, 2.3f), .085f, (Vector3 p, out int id) => Boulder(p, false, out id), cold, Pink, library);
            var spire = Prop("ThornSpire", V(-1.4f, -.4f, -1.4f), V(1.6f, 4.7f, 1.5f), .045f, Spire, cold, Pink, library);
            var rose = Prop("RoseCrystals", V(-2f, -.4f, -2f), V(2f, 3.3f, 2f), .05f, Crystals, cold, Pink, library);
            var altar = Prop("Altar", V(-2f, -.3f, -2f), V(2f, 3.7f, 2f), .05f, Altar, cold, Pink, library);

            var root = new GameObject(GroundsName).transform;
            root.SetParent(scenery.transform, false);
            var rng = new System.Random(4127);
            System.Func<float, float, float> between = (a, b) => a + (float)rng.NextDouble() * (b - a);

            // The roads.
            var roads = new GameObject("Roads").transform; roads.SetParent(root, false);
            string[] roadNames = { "MeadowRoad", "QuarryRoad", "HollowRoad", "GateRoad" };
            Color[] roadSoil = { MeadowSoil, QuarryDust, HollowSoil, RoadSoil }, roadPath = { MeadowPath, QuarryPath, HollowPath, RoadPath };
            for (int i = 0; i < HuntMap.Roads.Length; i++)
            {
                var mesh = RoadFloor(roadNames[i], HuntMap.Roads[i], 4f, i == HuntMap.ToGate ? 1.5f : 2f, roadSoil[i], roadPath[i]);
                AssetDatabase.AddObjectToAsset(mesh, library);
                Part(roadNames[i], roads, Vector3.zero, mesh, ground);
            }

            // The slime meadow: green turf in a ring of weathered stone.
            var meadow = new GameObject("Slime meadow ground").transform; meadow.SetParent(root, false);
            Part("Floor", meadow, Vector3.zero, meadowFloor, ground);
            float open = Opening(HuntMap.ToMeadow, HuntMap.Meadow);
            for (int i = 0; i < 20; i++)
            {
                float a = i * 360f / 20 + between(-4, 4);
                if (Mathf.Abs(Mathf.DeltaAngle(a, open)) < 17) continue;
                Vector3 at = HuntMap.Meadow + Quaternion.Euler(0, -a, 0) * Vector3.right * (HuntMap.Radius + between(2.2f, 5f));
                var mesh = i % 2 == 0 ? boulderA : boulderB;
                Put(mesh.name, meadow, mesh, at, between(0, 360), between(1.3f, 2.2f), rock, glow);
            }
            Lamp("Meadow light", meadow, HuntMap.Meadow + V(0, 6f, 0), new Color(.75f, 1f, .7f), 1.2f, 30);

            // The golem quarry: warm stone, amber crystal.
            var quarry = new GameObject("Golem quarry").transform; quarry.SetParent(root, false);
            Part("Floor", quarry, Vector3.zero, quarryFloor, ground);
            Put("Monolith", quarry, monolith, HuntMap.Quarry, 20, 1, rock, glow);
            Lamp("Monolith light", quarry, HuntMap.Quarry + V(0, 3.5f, 0), Amber, 2.2f, 26);
            open = Opening(HuntMap.ToQuarry, HuntMap.Quarry);
            for (int i = 0; i < 22; i++)
            {
                float a = i * 360f / 22 + between(-4, 4);
                if (Mathf.Abs(Mathf.DeltaAngle(a, open)) < 17) continue;
                Vector3 at = HuntMap.Quarry + Quaternion.Euler(0, -a, 0) * Vector3.right * (HuntMap.Radius + between(2.2f, 5f));
                var mesh = i % 3 == 0 ? amber : i % 2 == 0 ? boulderA : boulderB;
                Put(mesh.name, quarry, mesh, at, between(0, 360), mesh == amber ? between(1.6f, 2.4f) : between(1.5f, 2.5f), rock, glow);
                if (mesh == amber) Lamp("Crystal light", quarry, at + V(0, 2f, 0), Amber, 1.3f, 9);
            }
            foreach (var spot in HuntMap.Pillars)
            {
                Vector3 at = HuntMap.Quarry + V(spot.x, 0, spot.y);
                Put("Amber crystals", quarry, amber, at, between(0, 360), 1.05f, rock, glow);
                Lamp("Crystal light", quarry, at + V(0, 2f, 0), Amber, 1.4f, 10);
            }

            // The charmed hollow: dark stone, thorn and rose light.
            var hollow = new GameObject("Charmed hollow").transform; hollow.SetParent(root, false);
            Part("Floor", hollow, Vector3.zero, hollowFloor, ground);
            Put("Altar", hollow, altar, HuntMap.Hollow, 0, 1, rock, glow);
            Lamp("Altar light", hollow, HuntMap.Hollow + V(0, 3.2f, 0), Pink, 2.4f, 26);
            open = Opening(HuntMap.ToHollow, HuntMap.Hollow);
            for (int i = 0; i < 24; i++)
            {
                float a = i * 360f / 24 + between(-4, 4);
                if (Mathf.Abs(Mathf.DeltaAngle(a, open)) < 17) continue;
                Vector3 at = HuntMap.Hollow + Quaternion.Euler(0, -a, 0) * Vector3.right * (HuntMap.Radius + between(2f, 4.6f));
                var mesh = i % 3 == 0 ? rose : i % 3 == 1 ? spire : darkA;
                Put(mesh.name, hollow, mesh, at, between(0, 360), mesh == spire ? between(1.8f, 3f) : between(1.5f, 2.3f), rock, glow);
                if (mesh == rose) Lamp("Rose light", hollow, at + V(0, 2f, 0), Pink, 1.3f, 9);
            }
            foreach (var spot in HuntMap.Pillars)
            {
                Vector3 at = HuntMap.Hollow + V(spot.x, 0, spot.y);
                Put("Thorn spire", hollow, spire, at, between(0, 360), 1.25f, rock, glow);
                Lamp("Thorn light", hollow, at + V(0, 3.4f, 0), Pink, 1.2f, 9);
            }

            // Where the roads part.
            var wood = AssetDatabase.LoadAssetAtPath<Material>(Valley + "Oak.mat");
            var font = Resources.Load<Font>("TrailHud/TrailHangul");
            // The valley's wood takes its colour from the mesh, so the boards carry a brown of their own.
            var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            signWood = Object.Instantiate(probe.GetComponent<MeshFilter>().sharedMesh);
            Object.DestroyImmediate(probe);
            signWood.name = "SignWood";
            var tint = new Color32[signWood.vertexCount];
            for (int i = 0; i < tint.Length; i++) tint[i] = new Color32(118, 82, 50, 235);
            signWood.colors32 = tint;
            AssetDatabase.AddObjectToAsset(signWood, library);
            // Words that sit on the board instead of showing through whatever stands in front.
            if (font)
            {
                var ink = new Material(Shader.Find("BladeTrail/SignText")) { name = "SignInk", mainTexture = font.material.mainTexture };
                signInk = Keep(ink, Art + "SignInk.mat");
            }
            // Boards face the camp, so their words are read on the way out.
            Sign(root, V(-17.5f, 0, 52.5f), -35, "↖  초보 사냥터\n슬라임 들판", wood, font);
            Sign(root, V(3.6f, 0, 66f), 0, "↑  중수 사냥터\n골렘 채석장", wood, font);
            Sign(root, V(17.5f, 0, 52.5f), 35, "고수 사냥터  ↗\n매혹의 골짜기", wood, font);
            Sign(root, V(3.4f, 0, 22f), 0, "세 갈래 길\n북서 초보 · 북 중수 · 북동 고수", wood, font);
            Sign(root, V(4f, 0, -7f), 180, "↓  남쪽 성문\n별의 전당", wood, font);

            // Lamp posts down both verges of every road, lit in the colour of where it leads, and a
            // gateway hung with banners where each road comes into its ground.
            Color leaf = new Color(.62f, 1f, .55f), torch = new Color(1f, .82f, .55f);
            Color[] roadLight = { leaf, Amber, Pink, torch };
            var postMesh = Tinted("LampWood", new Color32(86, 60, 40, 230), library);
            var dressing = new GameObject("Road dressing").transform; dressing.SetParent(root, false);
            for (int i = 0; i < HuntMap.Roads.Length; i++)
            {
                var road = HuntMap.Roads[i];
                var lantern = Tinted("Lantern" + i, (Color32)Color.Lerp(roadLight[i], Color.white, .25f), library);
                Vector3 along = (road.to - road.from).normalized, across = new Vector3(along.z, 0, -along.x);
                // Short of the rim, where the gateway stands.
                float length = (road.to - road.from).magnitude - (i == HuntMap.ToGate ? 4f : 11f);
                int count = Mathf.Max(2, Mathf.RoundToInt(length / 10f));
                for (int k = 0; k < count; k++)
                {
                    int side = k % 2 == 0 ? 1 : -1;
                    Vector3 at = road.from + along * (6f + (length - 6f) * k / (count - 1)) + across * (side * (road.half + 1.25f));
                    LampPost(dressing, at, across * -side, postMesh, lantern, wood, roadLight[i]);
                }
            }
            Color32[] cloth = { new Color32(66, 132, 62, 235), new Color32(196, 120, 34, 235), new Color32(150, 44, 110, 235) };
            var trimMesh = Tinted("BannerTrim", new Color32(226, 190, 104, 235), library);
            var clothLook = AssetDatabase.LoadAssetAtPath<Material>(Valley + "Cloth.mat");
            System.Func<Vector3, Vector3, Color>[] stone = { warm, warm, cold };
            for (int i = 0; i < Grounds.Length; i++)
            {
                var arch = Prop("Gateway" + i, V(-6.2f, -.5f, -1.7f), V(6.2f, 7f, 1.7f), .085f, Arch, stone[i], roadLight[i], library);
                Gateway(dressing, arch, Tinted("Banner" + i, cloth[i], library), trimMesh, clothLook, i, Grounds[i], roadLight[i]);
            }

            MoveSlimes(library);

            EditorSceneManager.MarkSceneDirty(scenery.scene);
            EditorSceneManager.SaveScene(scenery.scene);
        }
    }
}
