using UnityEditor;
using UnityEngine;

namespace BladeTrail.LobbyEditor
{
    // Saves the meteor's materials (MeteorShower) in Resources/LobbyMage, so a build includes their shaders:
    // the legacy additive and alpha-blended particle shaders, and Standard with emission for the rock. Textures
    // are made at runtime. Made automatically when missing.
    [InitializeOnLoad]
    public static class MeteorFxAssets
    {
        const string Folder = "Assets/Lobby/Mage/Resources/LobbyMage/";

        static MeteorFxAssets()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
                if (!AssetDatabase.LoadAssetAtPath<Material>(Folder + "MeteorAdditive.mat") ||
                    !AssetDatabase.LoadAssetAtPath<Material>(Folder + "MeteorSmoke.mat") ||
                    !AssetDatabase.LoadAssetAtPath<Material>(Folder + "MeteorRock.mat"))
                    Build();
            };
        }

        [MenuItem("Tools/Blade Trail/Mage/Build Meteor Materials")]
        public static void Build()
        {
            Make("MeteorAdditive", "Legacy Shaders/Particles/Additive");
            Make("MeteorSmoke", "Legacy Shaders/Particles/Alpha Blended");
            var rock = Make("MeteorRock", "Standard");
            if (rock)
            {
                rock.color = new Color(.16f, .1f, .08f);
                rock.SetFloat("_Glossiness", .15f);
                rock.EnableKeyword("_EMISSION");
                rock.SetColor("_EmissionColor", new Color(.9f, .28f, .06f));
                rock.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                EditorUtility.SetDirty(rock);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Mage] Saved the meteor materials in " + Folder);
        }

        static Material Make(string name, string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (!shader) { Debug.LogWarning("[Mage] Shader not found: " + shaderName); return null; }
            var path = Folder + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                System.IO.Directory.CreateDirectory(Folder);
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            else m.shader = shader;
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
