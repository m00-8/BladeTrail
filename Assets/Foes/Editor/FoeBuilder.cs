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

        // The succubus herself is a model given a skeleton in FoeBuilder.Succubus.cs; her own glow is red. Pink lights her charm; the hollow is lit in her red (FoeBuilder.Hollow.cs).
        static readonly Color Pink = new Color(1f, .32f, .62f);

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
