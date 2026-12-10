using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BladeTrail.LobbyEditor
{
    // The owner's ice golem (Assets/IceGolem: a rigged FBX with Idle, Walk, Summon, Attack, Hit and Death, and its
    // base color, normal and emission maps) as the grimoire's summon (Lobby.Mage.GrimoireSummon). The files are
    // copied into Assets/Lobby/Mage/IceGolem, so the original folder is left as it is and is only needed to build;
    // the copy is imported with legacy animation (played by name, no controller), the maps tuned for VR, one lit
    // material made from them, and the whole saved as Resources/LobbyMage/IceGolem.prefab. Built automatically when
    // the prefab is missing and the model is in either folder.
    [InitializeOnLoad]
    public static class MageGolemForge
    {
        const string SourceDir = "Assets/IceGolem/";
        const string OutParent = "Assets/Lobby/Mage", OutName = "IceGolem";
        const string Out = OutParent + "/" + OutName + "/";
        const string Model = "IceGolem.fbx", BaseColor = "IceGolem_BaseColor.png", Normal = "IceGolem_Normal.png",
            Emission = "IceGolem_Emission.png";
        public const string PrefabPath = "Assets/Lobby/Mage/Resources/LobbyMage/IceGolem.prefab";
        const int Version = 1;
        const string VersionKey = "BladeTrail.MageGolemForge.Version";
        const int MaxTexture = 2048;   // the maps are 4K; the golem stands a metre or two away

        static MageGolemForge()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
                if (!File.Exists(Out + Model) && !File.Exists(SourceDir + Model)) return;
                if (!AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) || EditorPrefs.GetInt(VersionKey) != Version) Build();
            };
        }

        [MenuItem("Tools/Blade Trail/Mage/Build Ice Golem Summon")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[Mage] Stop Play mode first."); return; }
            if (!AssetDatabase.IsValidFolder(OutParent + "/" + OutName)) AssetDatabase.CreateFolder(OutParent, OutName);
            foreach (var file in new[] { Model, BaseColor, Normal, Emission })
                if (!File.Exists(Out + file) && File.Exists(SourceDir + file) && !AssetDatabase.CopyAsset(SourceDir + file, Out + file))
                    Debug.LogWarning("[Mage] Could not copy " + SourceDir + file + " to " + Out + ".");

            if (!(AssetImporter.GetAtPath(Out + Model) is ModelImporter mi))
            {
                Debug.LogWarning("[Mage] " + Out + Model + " is missing: put the ice golem FBX in " + SourceDir + " to build the summon.");
                return;
            }
            if (mi.animationType != ModelImporterAnimationType.Legacy || !mi.importAnimation ||
                mi.materialImportMode != ModelImporterMaterialImportMode.None)
            {
                mi.animationType = ModelImporterAnimationType.Legacy;
                mi.importAnimation = true;
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.SaveAndReimport();
            }
            Tune(Out + BaseColor, false, true);
            Tune(Out + Normal, true, false);
            Tune(Out + Emission, false, true);
            var material = Material();

            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Out + Model);
            if (!source) { Debug.LogWarning("[Mage] Could not load " + Out + Model + "."); return; }
            var golem = Object.Instantiate(source);
            golem.name = "IceGolem";
            foreach (var r in golem.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = material;
                r.sharedMaterials = mats;
                if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true;   // the bounds follow the animation
            }

            // Legacy import puts an Animation with the takes on the root; make sure of it.
            var clips = new List<AnimationClip>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Out + Model))
                if (o is AnimationClip c && !c.name.StartsWith("__preview__")) clips.Add(c);
            var anim = golem.GetComponent<Animation>();
            if (!anim) anim = golem.AddComponent<Animation>();
            foreach (var c in clips) if (!anim.GetClip(c.name)) anim.AddClip(c, c.name);
            anim.playAutomatically = false;
            anim.cullingType = AnimationCullingType.AlwaysAnimate;

            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            PrefabUtility.SaveAsPrefabAsset(golem, PrefabPath);
            Object.DestroyImmediate(golem);
            AssetDatabase.SaveAssets();
            EditorPrefs.SetInt(VersionKey, Version);

            var names = new List<string>();
            foreach (var c in clips) names.Add(c.name + " " + c.length.ToString("0.00") + " s");
            Debug.Log("[Mage] Ice golem summon built from " + Out + Model + ": clips " + (names.Count > 0 ? string.Join(", ", names) : "none") +
                      ". Saved " + PrefabPath + ".");
        }

        static void Tune(string path, bool normal, bool srgb)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return;
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType == type && ti.sRGBTexture == srgb && ti.maxTextureSize == MaxTexture) return;
            ti.textureType = type;
            ti.sRGBTexture = srgb;
            ti.maxTextureSize = MaxTexture;
            ti.SaveAndReimport();
        }

        static Material Material()
        {
            string path = Out + "IceGolem.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Standard"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Out + BaseColor);
            var bump = AssetDatabase.LoadAssetAtPath<Texture2D>(Out + Normal);
            if (bump) { mat.SetTexture("_BumpMap", bump); mat.EnableKeyword("_NORMALMAP"); }
            var glow = AssetDatabase.LoadAssetAtPath<Texture2D>(Out + Emission);
            if (glow)
            {
                mat.SetTexture("_EmissionMap", glow);
                mat.SetColor("_EmissionColor", Color.white);
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            mat.SetFloat("_Glossiness", .6f);   // ice
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
