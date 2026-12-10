using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BladeTrail.Healer.EditorTools
{
    // 12/7 38차 빛의 창 (기획에서 S4 별 4갈래로 정함): 머티리얼 에셋 + 프리팹 PF_HealerSpear를 만들고 PF_Healer·테스트 씬 두 개의 창 모양 칸에 넣는다.
    // 셰이더를 에셋 머티리얼로 물려 둬야 빌드(Quest)에서 셰이더가 빠지지 않는다 (Shader.Find만 쓰면 빠질 수 있음).
    // 메시는 HealerSpearVisual이 Awake에서 코드로 만든다 (파일 없음).
    // 명령줄: -executeMethod BladeTrail.Healer.EditorTools.HealerSpearDev.CreateAndWire
    public static class HealerSpearDev
    {
        const string Root = "Assets/_Project/Classes/Healer";
        const string Dir = Root + "/VFX/Spear";
        const string Shaders = Root + "/VFX/Shaders";
        public const string PrefabPath = Dir + "/PF_HealerSpear.prefab";

        [MenuItem("BladeTrail/Healer/6. 빛의 창 에셋 만들기 + 연결")]
        static void FromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            CreateAndWire();
        }

        public static void CreateAndWire()
        {
            var prefab = CreateAssets();
            int n = 0;
            if (prefab)
            {
                // PF_Healer 원본 (메인 씬에서 쓰는 프리팹)
                string pf = Root + "/Prefabs/PF_Healer.prefab";
                var root = PrefabUtility.LoadPrefabContents(pf);
                var hc = root ? root.GetComponentInChildren<HealerController>(true) : null;
                if (hc)
                {
                    hc.spearVisualPrefab = prefab;
                    PrefabUtility.SaveAsPrefabAsset(root, pf);
                    n++;
                }
                if (root) PrefabUtility.UnloadPrefabContents(root);
                // 테스트 씬 두 개 (전엔 흰 원기둥 PF_DevSpear로 덮어써 둠)
                foreach (var path in new[] { HealerDevSceneMenu.MapScenePath, HealerDevSceneMenu.EmptyScenePath })
                {
                    if (!File.Exists(path)) continue;
                    var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    foreach (var c in Object.FindObjectsByType<HealerController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    {
                        c.spearVisualPrefab = prefab;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(c);
                        n++;
                    }
                    EditorSceneManager.SaveScene(scene);
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Healer] 빛의 창 에셋 {(prefab ? PrefabPath : "실패")}, 창 모양 칸 {n}곳 연결 (PF_Healer + 테스트 씬)");
            if (Application.isBatchMode || System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-healerSpearAssets") >= 0)
                EditorApplication.Exit(prefab ? 0 : 1);
        }

        public static GameObject CreateAssets()
        {
            Directory.CreateDirectory(Dir);
            var sBody = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "/HealerSpear.shader");
            var sHalo = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "/HealerSpearHalo.shader");
            var sStreak = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "/HealerHandStreak.shader");
            if (!sBody || !sHalo || !sStreak)
            {
                Debug.LogError("[Healer] 창 셰이더가 다 있지 않다");
                return null;
            }
            // 38차 2회 값 (기획 "쨍한 노란빛에 불투 70", "광채가 너무 얇다, 흘러나온다 느낌"). 셰이더 기본값을 바꿔도 있는 .mat은 안 바뀌니 여기서 직접 넣는다
            // (그래서 이 메뉴를 다시 돌리면 아래 값으로 돌아간다. 손으로 맞춘 값을 남기려면 여기도 고칠 것)
            var body = Mat("M_HealerSpear", sBody);
            body.SetColor("_CoreColor", new Color(1f, 0.86f, 0.16f));
            body.SetColor("_RimColor", new Color(1f, 0.6f, 0.06f));
            body.SetColor("_BackColor", new Color(1f, 0.45f, 0.05f));
            body.SetFloat("_CoreAlpha", 0.7f);
            body.SetFloat("_RimAlpha", 0.9f);
            body.SetFloat("_Intensity", 1f);
            var halo = Mat("M_HealerSpearHalo", sHalo);
            halo.SetColor("_HaloColor", new Color(1f, 0.8f, 0.18f));
            halo.SetColor("_EdgeColor", new Color(1f, 0.52f, 0.1f));
            halo.SetFloat("_Intensity", 1.25f);
            halo.SetFloat("_Cover", 0.55f);   // 2회 첫 촬영(0.3): 밝은 하늘·낮 배경에선 더하기 빛이 거의 안 보여서 배경을 금빛으로 물들이는 몫을 올림
            halo.SetFloat("_EndOn", 0.12f);
            halo.SetFloat("_Flow", 0.75f);
            halo.SetFloat("_FlowScale", 18f);
            halo.SetFloat("_FlowOut", 0.09f);
            halo.SetFloat("_FlowAlong", 0.14f);
            halo.SetFloat("_Reach", 0.07f);
            // 1회 신성력 껍데기는 뺐다 (머리 둘레 희뿌연 덩어리). 에셋이 남아 있으면 지운다
            AssetDatabase.DeleteAsset(Dir + "/M_HealerSpearAura.mat");
            // 빛 실·꼬리: 팔 실 머티리얼(M_HandStreak) 값을 복사하고 큐만 손 빛(3900~) 아래로. 손 빛의 깊이 전용 껍데기(3901·3903)가 쥔 자리 실을 자르지 않게
            var armStreak = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/HandAura/M_HandStreak.mat");
            var thread = Mat("M_HealerSpearThread", sStreak, armStreak);
            thread.SetFloat("_Billboard", 1f);
            thread.renderQueue = 3890;
            var trail = Mat("M_HealerSpearTrail", sStreak, armStreak);
            trail.SetFloat("_Billboard", 0f);
            trail.SetFloat("_HeadTaper", 0f);
            trail.renderQueue = 3891;
            foreach (var m in new[] { body, halo, thread, trail }) EditorUtility.SetDirty(m);

            var go = new GameObject("PF_HealerSpear");
            var v = go.AddComponent<HealerSpearVisual>();
            v.head = HealerSpearVisual.Head.Star4;
            v.bodyMaterial = body; v.haloMaterial = halo; v.threadMaterial = thread; v.trailMaterial = trail;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            Object.DestroyImmediate(go);
            AssetDatabase.SaveAssets();
            return prefab;
        }

        // 있으면 셰이더만 맞추고 값은 둔다(손으로 고친 값 유지). 새로 만들 때 src가 있으면 그 값을 복사
        static Material Mat(string name, Shader shader, Material src = null)
        {
            string path = $"{Dir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = src ? new Material(src) : new Material(shader);
                mat.shader = shader;
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            return mat;
        }
    }
}
