using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static BladeTrail.Foes.Sculpt;

namespace BladeTrail.Foes
{
    // Sculpts the golem, the succubus and her charm, and saves them as prefabs the game loads by name.
    public static partial class FoeBuilder
    {
        const string Home = "Assets/Foes/", Art = Home + "Art/", Loaded = Home + "Resources/TrailFoes/";
        const string Valley = "Assets/Warrior/Valley/Materials/";

        [MenuItem("Tools/Blade Trail/Rebuild Hunting Grounds")]
        public static void Rebuild()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("Blade Trail: leave play mode before rebuilding the hunting grounds."); return; }
            Folder("Assets", "Foes"); Folder("Assets/Foes", "Art"); Folder("Assets/Foes", "Resources"); Folder("Assets/Foes/Resources", "TrailFoes");
            try
            {
                EditorUtility.DisplayProgressBar("Blade Trail", "Sculpting the golem", .1f);
                BuildGolem();
                EditorUtility.DisplayProgressBar("Blade Trail", "Sculpting the succubus", .35f);
                BuildSuccubus();
                BuildCharm();
                EditorUtility.DisplayProgressBar("Blade Trail", "Carving the side valleys", .65f);
                BuildMap();
            }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.SaveAssets();
            Debug.Log("Blade Trail: foes sculpted and hunting grounds placed.");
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

        // A valley material with its finish changed. The colour itself comes from the sculpt's vertex colours.
        static Material Finish(string name, string from, float gloss, float glow, float metres = -1)
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>(Valley + from + ".mat");
            if (!source) throw new System.InvalidOperationException("Missing " + Valley + from + ".mat");
            var m = new Material(source) { name = name };
            m.SetFloat("_Gloss", gloss); m.SetFloat("_Glow", glow);
            if (metres > 0) m.SetFloat("_Meters", metres);
            return Keep(m, Art + name + ".mat");
        }

        static Material rock, glow, skin, silk;
        static void Materials()
        {
            rock = Finish("FoeRock", "Stone", .2f, 0, 1.6f);
            glow = Finish("FoeGlow", "Marble", .55f, 1.5f);
            skin = Finish("FoeSkin", "Marble", .5f, .05f, 3f);
            silk = Finish("FoeSilk", "Cloth", .42f, .04f);
        }

        static Transform Part(string name, Transform parent, Vector3 pivot, Mesh mesh, params Material[] materials)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pivot;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            return go.transform;
        }

        static Color Mix(Color a, Color b, float t) => Color.Lerp(a, b, Mathf.Clamp01(t));
        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        // ================================================================ golem

        static readonly Color Amber = new Color(1f, .58f, .14f), StoneDark = new Color(.36f, .35f, .36f), StoneLight = new Color(.66f, .62f, .56f), Moss = new Color(.3f, .42f, .2f);

        static Color RockColour(Vector3 p, Vector3 n)
        {
            Cells(p * 2.2f, out _, out _, out float id);
            Color c = Mix(StoneDark, StoneLight, Fbm(p * 2.4f, 3) * .7f + id * .45f);
            // Moss settles where the stone faces the sky.
            float moss = Mathf.Clamp01((n.y - .45f) * 3) * Mathf.Clamp01((Fbm(p * 1.9f + V(7, 3, 1), 3) - .44f) * 6);
            return Mix(c, Moss, moss * .85f);
        }

        static float GolemCore(Vector3 p, out int id, out float groove)
        {
            float d = Box(p, V(0, 1.15f, 0), V(.55f, .3f, .4f), .15f);
            d = Smin(d, Box(p, V(0, 1.62f, .05f), V(.6f, .36f, .42f), .2f), .2f);
            d = Smin(d, Box(p, V(0, 2.15f, .08f), V(.95f, .45f, .55f), .28f), .22f);
            d = Smin(d, Sphere(p, V(0, 2.5f, -.35f), .55f), .25f);
            for (int s = -1; s <= 1; s += 2)
            {
                d = Smin(d, Sphere(p, V(s * 1.02f, 2.42f, 0), .46f), .2f);
                d = Smin(d, Cap(p, V(s * .42f, 1.0f, 0), V(s * .5f, .45f, .05f), .3f), .18f);
                d = Smin(d, Box(p, V(s * .52f, .2f, .12f), V(.34f, .2f, .45f), .1f), .12f);
            }
            d = Smin(d, Sphere(p, V(0, 2.62f, .15f), .3f), .15f);
            d += Rock(p, 2.2f, .11f, out groove);
            // A hollow in the chest with the heart burning in it.
            d = Mathf.Max(d, -Sphere(p, V(0, 2.05f, .66f), .3f));
            float heart = Sphere(p, V(0, 2.05f, .5f), .2f);
            id = heart < d ? 1 : 0;
            return Mathf.Min(d, heart);
        }

        static float GolemHead(Vector3 p, out int id)
        {
            float d = Box(p, V(0, 2.95f, .25f), V(.32f, .26f, .3f), .1f);
            d = Smin(d, Box(p, V(0, 3.07f, .5f), V(.36f, .08f, .12f), .04f), .08f);
            d = Smin(d, Box(p, V(0, 2.77f, .38f), V(.27f, .1f, .22f), .06f), .08f);
            d += Rock(p, 3.4f, .06f, out _);
            float eyes = 9;
            for (int s = -1; s <= 1; s += 2)
            {
                d = Mathf.Max(d, -Sphere(p, V(s * .15f, 2.96f, .58f), .1f));
                eyes = Mathf.Min(eyes, Sphere(p, V(s * .15f, 2.96f, .5f), .07f));
            }
            id = eyes < d ? 1 : 0;
            return Mathf.Min(d, eyes);
        }

        static float GolemArm(Vector3 p, int s, out int id)
        {
            float d = Cap(p, V(s * 1.25f, 2.35f, 0), V(s * 1.5f, 1.75f, .05f), .3f);
            d = Smin(d, Box(p, V(s * 1.58f, 1.22f, .12f), V(.36f, .5f, .38f), .2f), .16f);
            d = Smin(d, Box(p, V(s * 1.6f, .66f, .18f), V(.38f, .3f, .36f), .14f), .14f);
            d += Rock(p, 2.6f, .09f, out _);
            // Crystals grown out of the forearm.
            float crystal = Cap(p, V(s * 1.78f, 1.45f, -.1f), V(s * 2.12f, 1.95f, -.28f), .13f, .015f);
            crystal = Mathf.Min(crystal, Cap(p, V(s * 1.8f, 1.3f, -.2f), V(s * 2.0f, 1.55f, -.55f), .1f, .012f));
            crystal = Mathf.Min(crystal, Cap(p, V(s * 1.7f, 1.6f, -.05f), V(s * 1.86f, 2.05f, .0f), .09f, .012f));
            id = crystal < d ? 1 : 0;
            return Mathf.Min(d, crystal);
        }

        static void BuildGolem()
        {
            Materials();
            const float cell = .04f;
            var core = Build("GolemCore", V(-1.75f, -.1f, -1.2f), V(1.75f, 3.25f, 1f), cell, Vector3.zero,
                p => GolemCore(p, out _, out _),
                (Vector3 p, Vector3 n, out int m) =>
                {
                    GolemCore(p, out m, out float groove);
                    if (m == 1) return Amber;
                    // Seams on the chest glow with what burns inside.
                    if (groove > .8f && p.z > .25f && p.y > 1.45f && p.y < 2.7f && Mathf.Abs(p.x) < .85f) { m = 1; return Amber; }
                    return RockColour(p, n);
                }, 2, .22f);
            Vector3 neck = V(0, 2.72f, .18f);
            var head = Build("GolemHead", V(-.55f, 2.5f, -.25f), V(.55f, 3.4f, .8f), .028f, neck,
                p => GolemHead(p, out _),
                (Vector3 p, Vector3 n, out int m) => { GolemHead(p, out m); return m == 1 ? Amber : RockColour(p, n); }, 2, .12f);
            string library = Art + "Golem.asset";
            AssetDatabase.DeleteAsset(library);
            AssetDatabase.CreateAsset(core, library);
            AssetDatabase.AddObjectToAsset(head, library);
            var root = new GameObject("Golem");
            root.AddComponent<FoeBody>();
            Part("Core", root.transform, Vector3.zero, core, rock, glow);
            Part("Head", root.transform, neck, head, rock, glow);
            for (int s = -1; s <= 1; s += 2)
            {
                int side = s;
                Vector3 shoulder = V(s * 1.2f, 2.42f, 0);
                var arm = Build(s < 0 ? "GolemArmL" : "GolemArmR", V(s < 0 ? -2.3f : .8f, .2f, -.8f), V(s < 0 ? -.8f : 2.3f, 2.8f, .75f), .036f, shoulder,
                    p => GolemArm(p, side, out _),
                    (Vector3 p, Vector3 n, out int m) => { GolemArm(p, side, out m); return m == 1 ? Amber : RockColour(p, n); }, 2, .18f);
                AssetDatabase.AddObjectToAsset(arm, library);
                Part(s < 0 ? "ArmL" : "ArmR", root.transform, shoulder, arm, rock, glow);
            }
            var light = new GameObject("Heart light").AddComponent<Light>();
            light.transform.SetParent(root.transform, false);
            light.transform.localPosition = V(0, 2.05f, .9f);
            light.type = LightType.Point; light.color = Amber; light.intensity = 1.5f; light.range = 4.5f; light.shadows = LightShadows.None;
            PrefabUtility.SaveAsPrefabAsset(root, Loaded + "Golem.prefab");
            Object.DestroyImmediate(root);
        }

        // ================================================================ succubus

        static readonly Color Skin = new Color(.8f, .6f, .6f), Blush = new Color(.76f, .46f, .52f), Wine = new Color(.5f, .06f, .22f), Dusk = new Color(.17f, .04f, .24f);
        static readonly Color Plum = new Color(.3f, .06f, .27f), Horn = new Color(.13f, .06f, .09f), Pink = new Color(1f, .32f, .62f), Membrane = new Color(.6f, .09f, .24f);

        // 0 skin, 1 dress, 2 hair, 3 horn and tail, 4 light
        static float SuccubusCore(Vector3 p, out int id)
        {
            float body = Ell(p, V(0, 1.72f, .02f), V(.115f, .135f, .125f));
            body = Smin(body, Cap(p, V(0, 1.5f, 0), V(0, 1.62f, .005f), .045f), .03f);
            body = Smin(body, Ell(p, V(0, 1.38f, .02f), V(.17f, .16f, .115f)), .05f);
            for (int s = -1; s <= 1; s += 2)
            {
                body = Smin(body, Sphere(p, V(s * .075f, 1.385f, .095f), .07f), .035f);
                body = Smin(body, Sphere(p, V(s * .19f, 1.47f, 0), .055f), .04f);
            }
            body = Smin(body, Ell(p, V(0, 1.17f, 0), V(.115f, .15f, .09f)), .06f);
            body = Smin(body, Ell(p, V(0, .99f, 0), V(.17f, .13f, .13f)), .07f);

            // A gown that falls from the hips and flares to a rippled hem, with a bodice over the chest.
            float fall = Mathf.Clamp01(Mathf.InverseLerp(1.06f, .16f, p.y)), turn = Mathf.Atan2(p.z, p.x);
            float flare = Mathf.Lerp(.125f, .5f, Mathf.Pow(fall, 1.25f)) + .04f * Mathf.Sin(turn * 7 + p.y * 4) * fall;
            float gown = Mathf.Max((new Vector2(p.x, p.z).magnitude - flare) * .75f, Mathf.Max(.16f - p.y, p.y - 1.08f));

            float hair = Ell(p, V(0, 1.775f, -.045f), V(.15f, .15f, .16f));
            hair = Smin(hair, Ell(p, V(0, 1.45f, -.15f), V(.15f, .34f, .085f)), .08f);
            hair = Smin(hair, Ell(p, V(0, 1.12f, -.19f), V(.11f, .22f, .06f)), .08f);
            hair += .006f * Mathf.Sin(turn * 16 + p.y * 9);
            hair = Mathf.Max(hair, -Sphere(p, V(0, 1.69f, .13f), .128f));

            float dark = 9, light = 9;
            for (int s = -1; s <= 1; s += 2)
            {
                dark = Mathf.Min(dark, Cap(p, V(s * .085f, 1.83f, .02f), V(s * .17f, 1.94f, -.01f), .032f, .026f));
                dark = Mathf.Min(dark, Cap(p, V(s * .17f, 1.94f, -.01f), V(s * .2f, 2.05f, -.09f), .026f, .017f));
                dark = Mathf.Min(dark, Cap(p, V(s * .2f, 2.05f, -.09f), V(s * .16f, 2.13f, -.2f), .017f, .005f));
                light = Mathf.Min(light, Ell(p, V(s * .047f, 1.737f, .118f), V(.027f, .013f, .02f)));
            }
            dark = Mathf.Min(dark, Cap(p, V(0, .95f, -.1f), V(.08f, .72f, -.38f), .03f, .022f));
            dark = Mathf.Min(dark, Cap(p, V(.08f, .72f, -.38f), V(.24f, .6f, -.55f), .022f, .016f));
            dark = Mathf.Min(dark, Cap(p, V(.24f, .6f, -.55f), V(.34f, .74f, -.63f), .016f, .012f));
            dark = Mathf.Min(dark, Ell(p, V(.37f, .8f, -.65f), V(.05f, .075f, .024f)));

            // Strapless: everything of the body below the neckline is gown.
            float d = body; id = p.y < 1.405f + .012f * Mathf.Cos(p.x * 16) ? 1 : 0;
            if (gown < d) { d = gown; id = 1; }
            if (hair < d) { d = hair; id = 2; }
            if (dark < d) { d = dark; id = 3; }
            if (light < d) { d = light; id = 4; }
            return d;
        }

        static Color SuccubusColour(Vector3 p, int id, out int material)
        {
            material = id == 0 ? 0 : id == 4 ? 2 : 1;
            switch (id)
            {
                case 0: return Mix(Skin, Blush, (1.25f - p.y) * 1.2f + (Fbm(p * 9, 2) - .5f) * .3f);
                case 1:
                    // The hem burns pink.
                    if (p.y < .23f) { material = 2; return new Color(.62f, .14f, .36f); }
                    return Mix(Wine, Dusk, Mathf.InverseLerp(1.3f, .3f, p.y) + (Fbm(p * 5, 2) - .5f) * .35f);
                case 2: return Mix(Plum, new Color(.55f, .14f, .42f), Fbm(V(p.x * 22, p.y * 3, p.z * 22), 2) * 1.2f - .2f);
                case 3:
                    if (p.y > 2.085f) { material = 2; return Pink; }
                    return Horn;
                default: return Pink;
            }
        }

        static float SuccubusArm(Vector3 p, int s)
        {
            float d = Cap(p, V(s * .2f, 1.47f, 0), V(s * .265f, 1.2f, .02f), .042f, .036f);
            d = Smin(d, Cap(p, V(s * .265f, 1.2f, .02f), V(s * .3f, .96f, .1f), .036f, .03f), .02f);
            return Smin(d, Ell(p, V(s * .305f, .905f, .12f), V(.03f, .05f, .034f)), .03f);
        }

        // u runs out along the wing, v up; the wing lies in that plane.
        static readonly Vector2 WingRoot = Vector2.zero, Elbow = new Vector2(.42f, .5f), Wrist = new Vector2(.78f, .72f),
            Finger1 = new Vector2(1.2f, .38f), Finger2 = new Vector2(1.05f, -.12f), Finger3 = new Vector2(.7f, -.5f), Hip = new Vector2(.12f, -.42f);

        static float Web(Vector2 q, Vector2 a, Vector2 b)
        {
            float d = Triangle(q, Elbow, a, b);
            // The free edge hangs in a curve between the fingers.
            Vector2 mid = (a + b) * .5f; float span = (b - a).magnitude;
            Vector2 centre = mid + (mid - Elbow).normalized * span * .52f;
            return Mathf.Max(d, -((q - centre).magnitude - span * .66f));
        }

        static float Wing(Vector3 p, Vector3 pivot, int s, out bool bone)
        {
            var q = new Vector2((p.x - pivot.x) * s, p.y - pivot.y); float w = p.z - pivot.z;
            float web = Web(q, Wrist, Finger1);
            web = Mathf.Min(web, Web(q, Finger1, Finger2));
            web = Mathf.Min(web, Web(q, Finger2, Finger3));
            web = Mathf.Min(web, Web(q, Finger3, Hip));
            web = Mathf.Min(web, Triangle(q, WingRoot, Elbow, Hip));
            float sheet = Mathf.Max(web, Mathf.Abs(w) - .013f);
            var at = new Vector3(q.x, q.y, w);
            float bones = Cap(at, WingRoot, Elbow, .034f, .026f);
            bones = Mathf.Min(bones, Cap(at, Elbow, Wrist, .026f, .012f));
            bones = Mathf.Min(bones, Cap(at, Elbow, Finger1, .02f, .006f));
            bones = Mathf.Min(bones, Cap(at, Elbow, Finger2, .02f, .006f));
            bones = Mathf.Min(bones, Cap(at, Elbow, Finger3, .02f, .006f));
            // A claw at the wrist.
            bones = Mathf.Min(bones, Cap(at, Wrist, Wrist + new Vector2(.05f, .13f), .014f, .003f));
            bone = bones < sheet + .004f;
            return Mathf.Min(sheet, bones);
        }

        static void BuildSuccubus()
        {
            Materials();
            var core = Build("SuccubusCore", V(-.6f, .1f, -.78f), V(.6f, 2.2f, .58f), .015f, Vector3.zero,
                p => SuccubusCore(p, out _),
                (Vector3 p, Vector3 n, out int m) => { SuccubusCore(p, out int id); return SuccubusColour(p, id, out m); }, 3, .07f);
            string library = Art + "Succubus.asset";
            AssetDatabase.DeleteAsset(library);
            AssetDatabase.CreateAsset(core, library);
            var root = new GameObject("Succubus");
            root.AddComponent<FoeBody>();
            Part("Core", root.transform, Vector3.zero, core, skin, silk, glow);
            for (int s = -1; s <= 1; s += 2)
            {
                int side = s;
                Vector3 shoulder = V(s * .2f, 1.47f, 0);
                var arm = Build(s < 0 ? "SuccubusArmL" : "SuccubusArmR", V(s < 0 ? -.42f : .1f, .8f, -.12f), V(s < 0 ? -.1f : .42f, 1.56f, .22f), .011f, shoulder,
                    p => SuccubusArm(p, side),
                    (Vector3 p, Vector3 n, out int m) =>
                    {
                        // Long gloves from above the elbow down.
                        if (p.y < 1.26f) { m = 1; return Mix(Wine, Dusk, Mathf.InverseLerp(1.26f, .9f, p.y)); }
                        m = 0; return Skin;
                    }, 2, .05f);
                AssetDatabase.AddObjectToAsset(arm, library);
                Part(s < 0 ? "ArmL" : "ArmR", root.transform, shoulder, arm, skin, silk);

                Vector3 back = V(s * .07f, 1.42f, -.12f);
                var wing = Build(s < 0 ? "SuccubusWingL" : "SuccubusWingR",
                    V(s < 0 ? back.x - 1.32f : back.x - .1f, back.y - .62f, back.z - .07f), V(s < 0 ? back.x + .1f : back.x + 1.32f, back.y + .95f, back.z + .07f), .012f, back,
                    p => Wing(p, back, side, out _),
                    (Vector3 p, Vector3 n, out int m) =>
                    {
                        m = 0;
                        Wing(p, back, side, out bool bone);
                        if (bone) return Horn;
                        float along = Mathf.Abs(p.x - back.x);
                        return Mix(Membrane, Dusk, along * .55f + (Fbm(p * 7, 2) - .5f) * .4f);
                    }, 1, .05f);
                AssetDatabase.AddObjectToAsset(wing, library);
                Part(s < 0 ? "WingL" : "WingR", root.transform, back, wing, silk);
            }
            var light = new GameObject("Glamour").AddComponent<Light>();
            light.transform.SetParent(root.transform, false);
            light.transform.localPosition = V(0, 1.3f, .6f);
            light.type = LightType.Point; light.color = Pink; light.intensity = 1.1f; light.range = 3.5f; light.shadows = LightShadows.None;
            PrefabUtility.SaveAsPrefabAsset(root, Loaded + "Succubus.prefab");
            Object.DestroyImmediate(root);
        }

        // The charm she throws: a heart of light.
        static void BuildCharm()
        {
            Materials();
            const float size = .17f;
            var heart = Build("Charm", V(-.26f, -.24f, -.16f), V(.26f, .26f, .16f), .012f, Vector3.zero,
                p =>
                {
                    float x = p.x / size, y = p.y / size, z = p.z / size;
                    float a = x * x + 2.25f * z * z + y * y - 1;
                    return (a * a * a - x * x * y * y * y - .1125f * z * z * y * y * y) * size * .3f;
                },
                (Vector3 p, Vector3 n, out int m) => { m = 0; return Mix(Pink, Color.white, p.y * 2.2f + .2f); }, 1, 0);
            heart = Keep(heart, Art + "Charm.asset");
            var root = new GameObject("Charm");
            Part("Heart", root.transform, Vector3.zero, heart, glow);
            var light = root.AddComponent<Light>();
            light.type = LightType.Point; light.color = Pink; light.intensity = 1.6f; light.range = 4f; light.shadows = LightShadows.None;
            PrefabUtility.SaveAsPrefabAsset(root, Loaded + "Charm.prefab");
            Object.DestroyImmediate(root);
        }
    }
}
