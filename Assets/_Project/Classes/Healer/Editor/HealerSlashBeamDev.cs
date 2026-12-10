using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BladeTrail.Healer.EditorTools
{
    // 12/8 즉발 검기 빔 (기획 "우리 검기있잖아? 그거 평타인데 즉발로 해야겠어. 빔 느낌"): 머티리얼 에셋 + 프리팹 PF_HealerSlashBeam을 만들고
    // PF_Healer(메인 씬에서 쓰는 프리팹)와 테스트 씬 두 개의 검기 모양 칸(slashVisualPrefab)에 넣는다.
    // (처음엔 테스트 씬만 → 기획에서 굵기 30cm로 정함 "이 굵기로 하고" → PF_Healer도 연결)
    // 셰이더는 손 빛줄기(HealerHandStreak)를 그대로 쓰고 머티리얼을 에셋으로 물려 둔다 (Shader.Find만 쓰면 빌드에서 빠질 수 있음).
    // 명령줄: -executeMethod BladeTrail.Healer.EditorTools.HealerSlashBeamDev.CreateAndWire -healerSlashAssets
    public static class HealerSlashBeamDev
    {
        const string Root = "Assets/_Project/Classes/Healer";
        const string Dir = Root + "/VFX/Slash";
        const string Shaders = Root + "/VFX/Shaders";
        public const string PrefabPath = Dir + "/PF_HealerSlashBeam.prefab";

        [MenuItem("BladeTrail/Healer/9. 즉발 검기 빔 에셋 만들기 + 연결")]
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
                // PF_Healer 원본
                string pf = Root + "/Prefabs/PF_Healer.prefab";
                var root = PrefabUtility.LoadPrefabContents(pf);
                var hc = root ? root.GetComponentInChildren<HealerController>(true) : null;
                if (hc)
                {
                    hc.slashVisualPrefab = prefab;
                    PrefabUtility.SaveAsPrefabAsset(root, pf);
                    n++;
                }
                if (root) PrefabUtility.UnloadPrefabContents(root);
                foreach (var path in new[] { HealerDevSceneMenu.MapScenePath, HealerDevSceneMenu.EmptyScenePath })
                {
                    if (!File.Exists(path)) continue;
                    var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    foreach (var c in Object.FindObjectsByType<HealerController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    {
                        c.slashVisualPrefab = prefab;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(c);
                        n++;
                    }
                    EditorSceneManager.SaveScene(scene);
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Healer] 즉발 검기 빔 에셋 {(prefab ? PrefabPath : "실패")}, 검기 모양 칸 {n}곳 연결 (PF_Healer + 테스트 씬)");
            if (Application.isBatchMode || System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-healerSlashAssets") >= 0)
                EditorApplication.Exit(prefab ? 0 : 1);
        }

        public static GameObject CreateAssets()
        {
            Directory.CreateDirectory(Dir);
            var sStreak = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "/HealerHandStreak.shader");
            var sGlow = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "/HealerSlashGlow.shader");
            if (!sStreak || !sGlow)
            {
                Debug.LogError("[Healer] 검기 빔 셰이더(HealerHandStreak·HealerSlashGlow)가 다 있지 않다");
                return null;
            }
            // 흰 심 + 금빛 번짐 한 줄 (가는 실·머리 쪽 가늘게·한 메시 모드 끔). 셰이더 기본값을 바꿔도 있는 .mat은 안 바뀌니 여기서 직접 넣는다
            // 첫 값(심 0.16·번짐 0.55) → 기획 "너무 얇아. 지금 레이저가": 폭(cfg.slashBeamWidth)을 0.05 → 0.18m(→ "더 굵게" 0.3m)로 올리면서 심·번짐도 폭 안에서 넓게
            var mat = Mat("M_HealerSlashBeam", sStreak);
            mat.SetFloat("_Intensity", 2f);
            mat.SetFloat("_Coverage", 0.6f);
            mat.SetFloat("_CoreWidth", 0.3f);
            mat.SetFloat("_HaloWidth", 0.9f);
            mat.SetFloat("_HaloAmt", 0.7f);
            mat.SetFloat("_CoreWhite", 0.85f);
            mat.SetFloat("_StencilComp", 8f);   // Always: 손 위로 지나가는 부분도 그림
            mat.SetVector("_NearFade", new Vector4(0.1f, 0.22f, 0f, 0f));
            mat.SetFloat("_Strands", 0f);
            mat.SetFloat("_Billboard", 0f);
            mat.SetFloat("_HeadTaper", 0f);
            mat.SetFloat("_EdgeSoft", 0.12f);
            mat.SetVector("_ViewFade", new Vector4(1f, 1f, 0f, 0f));
            mat.SetFloat("_Fade", 1f);
            mat.renderQueue = 3892;   // 손 빛(3900~) 아래, 창 꼬리(3891) 바로 위
            EditorUtility.SetDirty(mat);
            // 맞은 자리 빛 덩어리 (첫 촬영: 정면 빔은 주먹 뒤에 숨고 점광은 낮에 안 보여서)
            var glowMat = Mat("M_HealerSlashGlow", sGlow);
            glowMat.SetColor("_Color", new Color(1f, 0.78f, 0.32f, 1f));
            glowMat.SetFloat("_Intensity", 1.8f);
            glowMat.SetFloat("_Coverage", 0.5f);
            glowMat.SetFloat("_Core", 0.16f);
            glowMat.SetFloat("_CoreWhite", 0.9f);
            glowMat.SetFloat("_Pull", 0.3f);
            glowMat.SetFloat("_Fade", 1f);
            glowMat.renderQueue = 3893;   // 빔 바로 다음
            EditorUtility.SetDirty(glowMat);

            var go = new GameObject("PF_HealerSlashBeam");
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.SetPosition(0, Vector3.zero);
            line.SetPosition(1, Vector3.forward);
            line.alignment = LineAlignment.View;
            line.textureMode = LineTextureMode.Stretch;
            line.numCapVertices = 0;
            line.numCornerVertices = 0;
            line.widthMultiplier = 0.3f;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            line.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            line.sharedMaterial = mat;

            var fgo = new GameObject("Flash");
            fgo.transform.SetParent(go.transform, false);
            var flash = fgo.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = new Color(1f, 0.85f, 0.55f);
            flash.range = 2f;
            flash.intensity = 0f;
            flash.shadows = LightShadows.None;

            // 빛 덩어리 둘: Glow = 맞은 자리, Muzzle = 주먹 (기획 "렌더가 2d라 좀 저 시작부분 느낌이 별론데"). 같은 머티리얼, 주먹 쪽 눈 당김은 스크립트가 줄인다
            MeshRenderer GlowQuad(string name)
            {
                var q = new GameObject(name);
                q.transform.SetParent(go.transform, false);
                q.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
                var r = q.AddComponent<MeshRenderer>();
                r.sharedMaterial = glowMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                q.transform.localScale = Vector3.one * 0.3f;
                q.SetActive(false);
                return r;
            }
            var gr = GlowQuad("Glow");
            var mr = GlowQuad("Muzzle");

            var beam = go.AddComponent<HealerSlashBeam>();
            beam.line = line;
            beam.flash = flash;
            beam.glow = gr;
            beam.muzzle = mr;

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            Object.DestroyImmediate(go);
            AssetDatabase.SaveAssets();
            return prefab;
        }

        // 있으면 셰이더만 맞추고 그대로 쓴다 (값은 위에서 다시 넣는다)
        static Material Mat(string name, Shader shader)
        {
            string path = $"{Dir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            return mat;
        }
    }
}
