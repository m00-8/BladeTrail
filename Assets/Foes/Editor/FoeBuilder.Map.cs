using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static BladeTrail.Foes.Sculpt;

namespace BladeTrail.Foes
{
    // The two side valleys: the mountains are cut back, a floor is laid, and each ground is dressed in its own theme.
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

        static Mesh Floor(string name, Vector3 centre, Vector4 lane, bool west, Color soil, Color stone, Color path)
        {
            var v = new List<Vector3>(); var c = new List<Color32>(); var uv = new List<Vector2>(); var t = new List<int>();
            const int rings = 18, spokes = 80;
            float reach = HuntMap.Radius + 3.5f;
            System.Func<Vector3, Color> shade = p =>
            {
                float n = Fbm(p * .22f, 4), fine = Fbm(p * 1.3f, 2);
                Color ground = Mix(soil, stone, n * 1.5f - .3f + (fine - .5f) * .5f);
                // A worn track from the lane to the middle.
                float along = Mathf.Abs(p.z - (lane.z + lane.w) * .5f), toward = west ? p.x - centre.x : centre.x - p.x;
                float track = Mathf.Clamp01(1 - along / 3.2f) * Mathf.Clamp01(toward / 4f + .2f);
                return Mix(ground, path, track * .8f);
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
            // The lane, from inside the meadow's edge to well inside the ground.
            float from = west ? centre.x + HuntMap.Radius - 3 : lane.x - 1.5f, to = west ? lane.y + 1.5f : centre.x - HuntMap.Radius + 3;
            float half = (lane.w - lane.z) * .5f + 1.7f, mid = (lane.z + lane.w) * .5f;
            int steps = Mathf.CeilToInt(to - from), start = v.Count;
            float[] across = { -1, -.8f, -.4f, 0, .4f, .8f, 1 };
            for (int i = 0; i <= steps; i++)
                for (int k = 0; k < across.Length; k++)
                {
                    Vector3 p = new Vector3(Mathf.Lerp(from, to, i / (float)steps), 0, mid + across[k] * half);
                    bool rim = k == 0 || k == across.Length - 1;
                    p.y = rim ? -.25f : .045f;
                    v.Add(p); uv.Add(new Vector2(p.x, p.z));
                    c.Add(Mix(path, soil, Mathf.Abs(across[k]) * .7f + (Fbm(p * 1.1f, 2) - .5f) * .5f));
                }
            for (int i = 0; i < steps; i++)
                for (int k = 0; k < across.Length - 1; k++)
                {
                    int a = start + i * across.Length + k, b = a + 1, d = a + across.Length, e = d + 1;
                    t.Add(a); t.Add(b); t.Add(e); t.Add(a); t.Add(e); t.Add(d);
                }
            var mesh = new Mesh { name = name };
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(v); mesh.SetColors(c); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }

        // ---------------------------------------------------------------- mountains

        static float Outside(Vector2 p, Vector3 centre, Vector4 lane, bool west)
        {
            float disc = Mathf.Max(0, (p - new Vector2(centre.x, centre.z)).magnitude - (HuntMap.Radius + 3.5f));
            float minX = west ? centre.x : lane.x + 5.5f, maxX = west ? lane.y - 5.5f : centre.x;
            float dx = Mathf.Max(0, Mathf.Max(minX - p.x, p.x - maxX)), dz = Mathf.Max(0, Mathf.Max(lane.z - 2.2f - p.y, p.y - lane.w - 2.2f));
            return Mathf.Min(disc, Mathf.Sqrt(dx * dx + dz * dz));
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
                var flat = new Vector2(w.x, w.z);
                float d = Mathf.Min(Outside(flat, HuntMap.Quarry, HuntMap.QuarryLane, true), Outside(flat, HuntMap.Hollow, HuntMap.HollowLane, false));
                if (d > 18f) continue;
                // Walls rise steeply from the floor, then ease back into the old slope.
                float keep = Mathf.SmoothStep(0, 1, d / 18f);
                w.y = d <= 0 ? -.9f : Mathf.Lerp(Mathf.Min(w.y, d * 1.9f - .9f), w.y, keep * keep);
                points[i] = frame.InverseTransformPoint(w);
            }
            carved.vertices = points;
            carved.RecalculateNormals(); carved.RecalculateBounds();
            filter.sharedMesh = Keep(carved, Art + "HighPeaksCarved.asset");
            EditorUtility.SetDirty(filter);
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

        static void BuildMap()
        {
            var scenery = GameObject.Find("Trail scenery");
            if (!scenery) { Debug.LogWarning("Blade Trail: open the MountainPass scene before rebuilding the hunting grounds."); return; }
            var old = scenery.transform.Find(GroundsName);
            if (old) Object.DestroyImmediate(old.gameObject);
            Materials();
            Carve(scenery.transform);

            string library = Art + "HuntingGrounds.asset";
            AssetDatabase.DeleteAsset(library);
            var quarryFloor = Floor("QuarryFloor", HuntMap.Quarry, HuntMap.QuarryLane, true, QuarryDust, QuarryStone, QuarryPath);
            AssetDatabase.CreateAsset(quarryFloor, library);
            var hollowFloor = Floor("HollowFloor", HuntMap.Hollow, HuntMap.HollowLane, false, HollowSoil, HollowAsh, HollowPath);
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

            // The golem quarry: warm stone, amber crystal.
            var quarry = new GameObject("Golem quarry").transform; quarry.SetParent(root, false);
            Part("Floor", quarry, Vector3.zero, quarryFloor, ground);
            Put("Monolith", quarry, monolith, HuntMap.Quarry, 20, 1, rock, glow);
            Lamp("Monolith light", quarry, HuntMap.Quarry + V(0, 3.5f, 0), Amber, 2.2f, 26);
            for (int i = 0; i < 22; i++)
            {
                float a = i * 360f / 22 + between(-4, 4);
                if (Mathf.Abs(Mathf.DeltaAngle(a, 0)) < 17) continue;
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
            for (int i = 0; i < 24; i++)
            {
                float a = i * 360f / 24 + between(-4, 4);
                if (Mathf.Abs(Mathf.DeltaAngle(a, 180)) < 17) continue;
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
            Sign(root, V(-26.4f, 0, 48.6f), -90, "←  중수 사냥터\n골렘 채석장", wood, font);
            Sign(root, V(27.4f, 0, 33.3f), 90, "고수 사냥터  →\n매혹의 골짜기", wood, font);
            Sign(root, V(2.6f, 0, 26.5f), 0, "초보 사냥터\n슬라임 들판", wood, font);
            Lamp("West lane light", root, V(-36, 2.5f, 52), Amber, 1.4f, 14);
            Lamp("East lane light", root, V(36, 2.5f, 36.4f), Pink, 1.4f, 14);

            EditorSceneManager.MarkSceneDirty(scenery.scene);
            EditorSceneManager.SaveScene(scenery.scene);
        }
    }
}
