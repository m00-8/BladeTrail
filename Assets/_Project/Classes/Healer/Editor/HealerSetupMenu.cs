using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail.Healer.EditorTools
{
    // 메뉴 BladeTrail > Healer 에서 한 번씩 누르면 테스트 준비가 끝난다.
    // 1) HealerConfig 에셋, 빛 꼬리 머티리얼, PF_Healer 프리팹 만들기
    // 2) 지금 열린 씬(Test_이름)에 허수아비 놓기
    public static class HealerSetupMenu
    {
        const string Root = "Assets/_Project/Classes/Healer";
        const string ConfigPath = Root + "/HealerConfig.asset";
        const string TrailMatPath = Root + "/Materials/M_HealerLight.mat";
        const string PrefabPath = Root + "/Prefabs/PF_Healer.prefab";

        [MenuItem("BladeTrail/Healer/1. Config + 머티리얼 + PF_Healer 만들기")]
        public static void CreateAssets()
        {
            Directory.CreateDirectory(Root + "/Materials");
            Directory.CreateDirectory(Root + "/Prefabs");

            var cfg = AssetDatabase.LoadAssetAtPath<HealerConfig>(ConfigPath);
            if (!cfg)
            {
                cfg = ScriptableObject.CreateInstance<HealerConfig>();
                AssetDatabase.CreateAsset(cfg, ConfigPath);
            }

            var mat = AssetDatabase.LoadAssetAtPath<Material>(TrailMatPath);
            if (!mat)
            {
                var shader = FindLightShader();
                if (shader)
                {
                    mat = new Material(shader) { name = "M_HealerLight" };
                    AssetDatabase.CreateAsset(mat, TrailMatPath);
                }
                else Debug.LogWarning("[Healer] 빛 꼬리용 셰이더를 못 찾았다. M_HealerLight는 직접 만들어 PF_Healer에 넣어 줘.");
            }

            if (!AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath))
            {
                var go = new GameObject("PF_Healer");
                var hc = go.AddComponent<HealerController>();
                hc.cfg = cfg;
                hc.trailMaterial = mat;
                PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
                Object.DestroyImmediate(go);
            }

            AssetDatabase.SaveAssets();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Debug.Log("[Healer] 준비 완료: PF_Healer를 Test 씬의 XR Origin 아래에 끌어다 놓으면 된다.");
        }

        // 지금 렌더 파이프라인에 맞는 가산 혼합 파티클 셰이더 (에디터에서만 이름으로 찾는다)
        static Shader FindLightShader()
        {
            bool urp = GraphicsSettings.currentRenderPipeline != null;
            string[] names = urp
                ? new[] { "Universal Render Pipeline/Particles/Unlit", "Universal Render Pipeline/Unlit" }
                : new[] { "Legacy Shaders/Particles/Additive", "Particles/Standard Unlit", "Unlit/Transparent" };
            foreach (var n in names)
            {
                var s = Shader.Find(n);
                if (s) return s;
            }
            return null;
        }

        [MenuItem("BladeTrail/Healer/2. 열린 씬에 허수아비 놓기")]
        static void AddDummy()
        {
            var dummy = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            dummy.name = "HealerTestDummy";
            var cam = Camera.main;
            Vector3 basePos = cam ? cam.transform.position : Vector3.zero;
            Vector3 fwd = cam ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized : Vector3.forward;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            dummy.transform.position = new Vector3(basePos.x, 1f, basePos.z) + fwd * 4f;
            dummy.AddComponent<HealerTestDummy>();
            Undo.RegisterCreatedObjectUndo(dummy, "Add Healer Test Dummy");
            Selection.activeGameObject = dummy;
        }
    }
}
