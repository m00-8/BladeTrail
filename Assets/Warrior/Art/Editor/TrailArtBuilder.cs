#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace BladeTrail.Editors
{
    [InitializeOnLoad]
    public static class TrailArtBuilder
    {
        const string Root = "Assets/Warrior/Art";
        const string Source = Root + "/Models/";
        const string Output = Root + "/Resources/TrailCharacters/";
        const string Links = Root + "/Generated/";
        static readonly string[] Names = { "Adventurer", "Gatekeeper", "Hand_L", "Hand_R" };
        static bool running;

        static TrailArtBuilder()
        {
            EditorApplication.delayCall += EnsureReady;
        }

        public static void EnsureReady()
        {
            if (running || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += EnsureReady;
                return;
            }
            if (Names.All(n => AssetDatabase.LoadAssetAtPath<GameObject>(Output + n + ".prefab") != null)) return;
            Rebuild();
        }

        [MenuItem("Tools/Blade Trail/Rebuild Characters")]
        public static void Rebuild()
        {
            if (running || EditorApplication.isPlayingOrWillChangePlaymode) return;
            running = true;
            try
            {
                Folder(Root, "Resources");
                Folder(Root + "/Resources", "TrailCharacters");
                Folder(Root, "Generated");
                var pipeline = GraphicsSettings.currentRenderPipeline;
                bool urp = pipeline != null && pipeline.GetType().Name == "UniversalRenderPipelineAsset";
                var shader = Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard");
                if (!shader) throw new InvalidOperationException("Blade Trail 셰이더를 찾지 못했습니다.");
                var mats = new Dictionary<string, Material>();
                foreach (var key in Names)
                {
                    string set = key.StartsWith("Hand_", StringComparison.Ordinal) ? "Hands" : key;
                    if (!mats.ContainsKey(set)) mats.Add(set, MaterialFor(set, shader, urp));
                    Model(key, mats[set]);
                }
                AssetDatabase.SaveAssets();
                Debug.Log("Blade Trail | 캐릭터 프리팹 4개와 애니메이션 10개 준비 완료");
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Debug.LogError("Blade Trail | 오류를 해결하고 Tools > Blade Trail > Rebuild Characters 를 다시 실행하세요.");
            }
            finally { running = false; }
        }

        static void Folder(string directory, string child)
        {
            if (!AssetDatabase.IsValidFolder(directory + "/" + child))
                AssetDatabase.CreateFolder(directory, child);
        }

        static Texture2D Texture(string set, string map)
        {
            string path = Source + set + "_" + map + ".png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) throw new FileNotFoundException(path);
            importer.textureType = map == "Normal" ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = map == "BaseColor";
            importer.convertToNormalmap = false;
            importer.alphaSource = map == "MetallicSmoothness" ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.alphaIsTransparency = false;
            importer.maxTextureSize = set == "Gatekeeper" ? 2048 : 1024;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.filterMode = FilterMode.Trilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.anisoLevel = 2;
            importer.SaveAndReimport();
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!texture) throw new IOException(path);
            return texture;
        }

        static Material MaterialFor(string set, Shader shader, bool urp)
        {
            var baseColor = Texture(set, "BaseColor");
            var normal = Texture(set, "Normal");
            var metal = Texture(set, "MetallicSmoothness");
            string path = Links + set + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetTexture(urp ? "_BaseMap" : "_MainTex", baseColor);
            material.SetTexture("_BumpMap", normal);
            material.SetTexture("_MetallicGlossMap", metal);
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword(urp ? "_METALLICSPECGLOSSMAP" : "_METALLICGLOSSMAP");
            material.SetFloat("_SmoothnessTextureChannel", 0f);
            material.SetFloat(urp ? "_Smoothness" : "_GlossMapScale", 1f);
            if (urp) material.SetFloat("_WorkflowMode", 1f);
            EditorUtility.SetDirty(material);
            return material;
        }

        static string ActionName(string name)
        {
            if (name.IndexOf("Idle", StringComparison.OrdinalIgnoreCase) >= 0) return "Idle";
            if (name.Contains("Overhead")) return "Overhead";
            if (name.Contains("Sweep")) return "Sweep";
            if (name.Contains("Rush")) return "Rush";
            if (name.Contains("Double")) return "Double";
            if (name.Contains("Grip")) return "Grip";
            if (name.Contains("Open")) return "Open";
            return null;
        }

        static AnimationClip SaveMotion(AnimationClip input, string key, string action)
        {
            string path = Links + key + "_" + action + ".anim";
            var track = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (!track)
            {
                track = Object.Instantiate(input);
                track.name = action;
                AssetDatabase.CreateAsset(track, path);
            }
            else EditorUtility.CopySerialized(input, track);
            track.name = action;
            track.legacy = true;
            track.wrapMode = action == "Idle" ? WrapMode.Loop : WrapMode.Once;
            var events = new List<AnimationEvent>();
            for (int i = 0; i < (action == "Double" ? 2 : 1); i++)
            {
                float normalized = TrailArt.ImpactAt(action, i);
                if (normalized > 0f)
                    events.Add(new AnimationEvent { time = track.length * normalized, functionName = "TrailImpact", stringParameter = action });
            }
            track.events = events.ToArray();
            EditorUtility.SetDirty(track);
            return track;
        }

        static void Model(string key, Material material)
        {
            var path = Source + key + ".fbx";
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (!importer) throw new FileNotFoundException(path);
            importer.animationType = ModelImporterAnimationType.Legacy;
            importer.importAnimation = true;
            importer.optimizeGameObjects = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = false;
            importer.SaveAndReimport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!model) throw new IOException(path);

            var motions = new Dictionary<string, AnimationClip>();
            foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>())
            {
                if (clip.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase)) continue;
                var name = ActionName(clip.name);
                if (name == null || motions.ContainsKey(name)) continue;
                motions.Add(name, SaveMotion(clip, key, name));
            }
            int expected = key == "Gatekeeper" ? 5 : key == "Adventurer" ? 1 : 2;
            if (motions.Count != expected)
                throw new InvalidDataException(key + " 애니메이션을 확인하세요. " + string.Join(", ", motions.Keys));

            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var rig = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
                PrefabUtility.UnpackPrefabInstance(rig, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                var wrapper = new GameObject(key);
                SceneManager.MoveGameObjectToScene(wrapper, scene);
                rig.transform.SetParent(wrapper.transform, false);
                rig.name = "Rig";
                foreach (var renderer in rig.GetComponentsInChildren<Renderer>(true))
                {
                    var slots = renderer.sharedMaterials;
                    for (int i = 0; i < slots.Length; ++i) slots[i] = material;
                    renderer.sharedMaterials = slots;
                    if (key.StartsWith("Hand_", StringComparison.Ordinal))
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                }
                // Preserve the FBX root's basis. Calibrate scale, origin and heading on its parent.
                var old = rig.GetComponent<Animation>();
                if (old) Object.DestroyImmediate(old);
                var animator = rig.GetComponent<Animator>();
                if (animator) Object.DestroyImmediate(animator);
                var anim = rig.AddComponent<Animation>();
                anim.playAutomatically = false;
                anim.cullingType = AnimationCullingType.AlwaysAnimate;
                rig.AddComponent<TrailMotion>().Bind(motions.Keys.ToArray(), motions.Values.ToArray());
                Calibrate(wrapper, rig, key);
                if(key=="Gatekeeper")IgrisBossBuild.Apply(wrapper);
                if (!PrefabUtility.SaveAsPrefabAsset(wrapper, Output + key + ".prefab"))
                    throw new IOException("프리팹 생성 실패 " + key);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        static void Calibrate(GameObject wrapper, GameObject rig, string key)
        {
            var bones = rig.GetComponentsInChildren<Transform>(true);
            Transform Bone(string name) => Array.Find(bones, candidate => candidate.name == name);
            bool hand = key.StartsWith("Hand_", StringComparison.Ordinal);
            string suffix = key == "Hand_L" ? ".L" : ".R";
            var root = Bone(hand ? "WristMount" : "Root");
            var target = Bone(hand ? "Middle.01" + suffix : "Head");
            if (!root || !target) return;
            float distance = Vector3.Distance(root.position, target.position);
            if (distance < 0.00001f) return;
            float desired = hand ? .089f : key == "Gatekeeper" ? 1.99f : 1.53f;
            var basis = new GameObject("Model coordinates").transform;
            SceneManager.MoveGameObjectToScene(basis.gameObject, wrapper.scene);
            basis.SetParent(wrapper.transform, false);
            rig.transform.SetParent(basis, false);
            // Only correct unit conversions. Preserve the authored dimensions of the bind pose.
            if (distance / desired < .5f || distance / desired > 2f)
                basis.localScale = Vector3.one * (desired / distance);
            var left = Bone("UpperArm.L");
            var right = Bone("UpperArm.R");
            Vector3 forward = hand ? target.position - root.position :
                left && right ? Vector3.Cross(right.position - left.position, Vector3.up) : Vector3.forward;
            if (Vector3.Dot(forward, Vector3.forward) < 0f)
                basis.localRotation = Quaternion.Euler(0, 180, 0);
            basis.localPosition -= wrapper.transform.InverseTransformPoint(root.position);
        }
    }
}
#endif
