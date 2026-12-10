using System.IO;
using BladeTrail.Healer.Dev;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail.Healer.EditorTools
{
    // 헤드셋 없이 키보드·마우스로 시험하는 테스트 씬을 만든다.
    // Test_Healer       : 팀 맵(MountainPass)을 Play 때 겹쳐 불러온다 (기준 씬). 편집 화면에선 맵이 안 보인다
    // Test_Healer_Empty : 바닥·벽만 있는 빈 씬 (판정 로직만 빠르게 볼 때, 셀프 테스트 비교용)
    public static class HealerDevSceneMenu
    {
        const string Root = "Assets/_Project/Classes/Healer";
        public const string MapScenePath = "Assets/_Project/Scenes/Test_Healer.unity";
        public const string EmptyScenePath = "Assets/_Project/Scenes/Test_Healer_Empty.unity";
        const string DevDir = Root + "/Prefabs/Dev";
        const string DevMatPath = Root + "/Materials/M_HealerDevGlow.mat";

        [MenuItem("BladeTrail/Healer/3. 테스트 씬 만들기 (팀 맵, Test_Healer)")]
        static void BuildMapFromMenu() => BuildFromMenu(true);

        [MenuItem("BladeTrail/Healer/4. 테스트 씬 만들기 (빈 바닥, Test_Healer_Empty)")]
        static void BuildEmptyFromMenu() => BuildFromMenu(false);

        static void BuildFromMenu(bool map)
        {
            string path = map ? MapScenePath : EmptyScenePath;
            if (File.Exists(path) &&
                !EditorUtility.DisplayDialog(Path.GetFileName(path), $"{Path.GetFileName(path)} 씬을 새로 만들어 덮어쓸까?", "덮어쓰기", "취소"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build(map);
        }

        // 명령줄: -executeMethod BladeTrail.Healer.EditorTools.HealerDevSceneMenu.BuildTestScenes
        public static void BuildTestScenes()
        {
            Build(false);
            Build(true);
        }

        static void Build(bool withMap)
        {
            HealerSetupMenu.CreateAssets();
            string path = withMap ? MapScenePath : EmptyScenePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            Directory.CreateDirectory(DevDir);

            var cfg = AssetDatabase.LoadAssetAtPath<HealerConfig>(Root + "/HealerConfig.asset");
            float len = cfg ? cfg.spearLength : 1.2f;
            var mat = DevMaterial();
            var orb = DevPrefab("PF_DevOrb", mat, PrimitiveType.Sphere, Vector3.zero, Quaternion.identity, Vector3.one * 0.1f);
            var slash = DevPrefab("PF_DevSlash", mat, PrimitiveType.Sphere, Vector3.zero, Quaternion.identity, new Vector3(0.9f, 0.04f, 0.25f));
            var spear = DevPrefab("PF_DevSpear", mat, PrimitiveType.Cylinder, new Vector3(0f, 0f, len * 0.15f),
                                  Quaternion.Euler(90f, 0f, 0f), new Vector3(0.04f, len * 0.5f, 0.04f));

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            if (!withMap)
            {
                var sun = new GameObject("Directional Light").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = 0.5f;   // 힐러 빛(Point Light)이 보이게 조금 어둡게
                sun.shadows = LightShadows.Soft;
                sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name = "Ground";
                ground.transform.localScale = new Vector3(4f, 1f, 4f);
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.name = "Wall (검기 벽 판정용)";
                wall.transform.position = new Vector3(0f, 1.5f, 12f);
                wall.transform.localScale = new Vector3(10f, 3f, 0.3f);
            }

            var rig = HealerDevRig.Create();
            // 빛 시안들과 손 빛 재료(값은 예전처럼 여기서 다시 씀). 12/9부터 손 빛 재료는 이 리그 칸이 아니라 PF_Healer(HealerHandAuraSetup)에 넣는다
            var looks = HealerOrbLookDev.CreateLooks();
            HealerOrbLookDev.CreateHandAura(out _, out _, out _, out _, out _, out _);
            HealerOrbLookDev.CreateHandStreak();
            HealerOrbLookDev.WireHandAuraToPrefab();
            HealerPendantDev.WirePendantToPrefab();   // 12/9 진짜 펜던트 모양
            HealerBarrierWire.WireBarrierToPrefab();   // 12/9 가드 막 = 빛 방패 D_kite73
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Prefabs/PF_Healer.prefab");
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            inst.transform.SetParent(rig.origin.transform, false);
            var hc = inst.GetComponent<HealerController>();
            // 테스트 씬 빛은 시안 D(손 테두리, 구슬 없음)로 시작, G로 돌려 본다 (PF_Healer 원본 빛 구슬 칸도 12/9부터 D)
            rig.orbLooks = looks;
            rig.devOrbVisual = orb;
            hc.orbVisualPrefab = looks.Length > 0 ? looks[0] : orb;
            // 12/8: 즉발 검기 빔 프리팹(손 → 끝점 빛줄기). 없으면 만든다. 그래도 없으면 흰 납작 구
            var slashBeam = AssetDatabase.LoadAssetAtPath<GameObject>(HealerSlashBeamDev.PrefabPath);
            if (!slashBeam) slashBeam = HealerSlashBeamDev.CreateAssets();
            hc.slashVisualPrefab = slashBeam ? slashBeam : slash;
            // 38차: 빛의 창 프리팹(S4 별 4갈래 + 신성력·꼬리). 없으면 만든다. 그래도 없으면 흰 원기둥
            var lightSpear = AssetDatabase.LoadAssetAtPath<GameObject>(HealerSpearDev.PrefabPath);
            if (!lightSpear) lightSpear = HealerSpearDev.CreateAssets();
            hc.spearVisualPrefab = lightSpear ? lightSpear : spear;
            PrefabUtility.RecordPrefabInstancePropertyModifications(hc);
            rig.healer = hc;

            // 맵에선 전사 코드의 캠프 구역(x -0.45~2.45, z -5~15) 안에 세운다. 높이는 Play 때 땅에 맞춘다
            Dummy("Dummy (정면 4m)", new Vector3(0f, 1f, 4f));
            Dummy("Dummy (오른쪽 앞)", new Vector3(2f, 1f, 7f));

            if (withMap)
            {
                var loader = new GameObject("Team Map (MountainPass, Play 때 불러옴)").AddComponent<HealerDevMapLoader>();
                loader.rig = rig;
            }

            EditorSceneManager.SaveScene(scene, path);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Healer] {path} 만듦. Play 누르고 게임 창을 클릭하면 키보드 조작이 된다 (왼쪽 위 안내).");
        }

        // 명령줄: 팀 맵 테스트 씬을 연다 (없으면 만든다)
        public static void OpenTestScene()
        {
            if (!File.Exists(MapScenePath)) Build(true);
            else EditorSceneManager.OpenScene(MapScenePath, OpenSceneMode.Single);
        }

        // 명령줄: -batchmode -executeMethod ...RunSelfTest -healerSelfTest [-healerEmpty] [-healerShot 경로접두어] (-quit 없이)
        // 결과는 로그의 [SelfTest] 줄. 기본은 팀 맵 씬, -healerEmpty면 빈 씬
        public static void RunSelfTest()
        {
            bool empty = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-healerEmpty") >= 0;
            string path = empty ? EmptyScenePath : MapScenePath;
            if (!File.Exists(path)) Build(!empty);
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        static void Dummy(string name, Vector3 pos)
        {
            var d = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            d.name = name;
            d.transform.position = pos;
            d.AddComponent<HealerTestDummy>();
        }

        static Material DevMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(DevMatPath);
            if (mat) return mat;
            bool urp = GraphicsSettings.currentRenderPipeline != null;
            var shader = Shader.Find(urp ? "Universal Render Pipeline/Unlit" : "Unlit/Color");
            if (!shader) return null;
            var color = new Color(1f, 0.85f, 0.45f);
            mat = new Material(shader) { name = "M_HealerDevGlow", color = color };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            Directory.CreateDirectory(Path.GetDirectoryName(DevMatPath));
            AssetDatabase.CreateAsset(mat, DevMatPath);
            return mat;
        }

        // 루트는 빈 오브젝트, 모양은 자식 (스크립트가 루트 크기를 바꾸기 때문). 콜라이더는 지운다
        static GameObject DevPrefab(string name, Material mat, PrimitiveType type, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            string path = $"{DevDir}/{name}.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing) return existing;

            var root = new GameObject(name);
            var mesh = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(mesh.GetComponent<Collider>());
            mesh.name = "Mesh";
            mesh.transform.SetParent(root.transform, false);
            mesh.transform.SetLocalPositionAndRotation(pos, rot);
            mesh.transform.localScale = scale;
            var r = mesh.GetComponent<MeshRenderer>();
            if (mat) r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }
    }
}
