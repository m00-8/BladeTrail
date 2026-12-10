using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail.Healer.EditorTools
{
    // 빛손 불꽃 시안 (12/5 2차): 셰이더 BladeTrail/Healer/LightOrb 하나에 값만 다른 머티리얼·프리팹 3벌을 만든다.
    // 값은 아래 Looks에서 고치고 메뉴 5를 다시 누르면 덮어쓴다 (프리팹 GUID는 그대로라 씬 연결도 유지).
    // 테스트 씬(메뉴 3·4)을 만들 때도 불려서, Test_Healer의 빛은 A로 시작하고 G로 돌려 본다.
    public static class HealerOrbLookDev
    {
        const string Dir = "Assets/_Project/Classes/Healer/VFX/OrbLooks";
        const string ShaderPath = "Assets/_Project/Classes/Healer/VFX/Shaders/HealerLightOrb.shader";
        const string AuraDir = "Assets/_Project/Classes/Healer/VFX/HandAura";
        const string AuraShaderPath = "Assets/_Project/Classes/Healer/VFX/Shaders/HealerHandAura.shader";
        const string AuraMaskShaderPath = "Assets/_Project/Classes/Healer/VFX/Shaders/HealerHandAuraMask.shader";
        const float QuadSize = 0.34f;   // 2단계(LightOrb 지름 0.1m 기준) 사각형 너비. 불꽃 높이는 대략 이 절반 (2단계 약 17cm)

        class Look
        {
            public string id, name;
            public Color high, mid, low, ember, light;
            public float intensity, width, height, turbulence, erosion, rise, baseGlow, coverage, embers, flicker;
        }

        static readonly Look[] Looks =
        {
            // A 금빛 성화: 흰 심지 + 금빛 불꽃, 잔잔하게 타오른다. 성스러운 횃불
            new Look
            {
                id = "A_Holy", name = "A 금빛 성화",
                high = new Color(1f, 0.95f, 0.78f), mid = new Color(1f, 0.7f, 0.2f), low = new Color(0.9f, 0.36f, 0.05f),
                ember = new Color(1f, 0.88f, 0.55f), light = new Color(1f, 0.82f, 0.5f),
                intensity = 1.0f, width = 0.28f, height = 0.9f, turbulence = 0.9f, erosion = 0.95f, rise = 1.1f,
                baseGlow = 0.35f, coverage = 0.8f, embers = 0.5f, flicker = 0.15f,
            },
            // B 주황 진짜 불: 붉은 가장자리 + 주황 불꽃, 크게 날름거리고 불씨가 많이 튄다
            new Look
            {
                id = "B_Flame", name = "B 주황 진짜 불",
                high = new Color(1f, 0.93f, 0.68f), mid = new Color(1f, 0.52f, 0.1f), low = new Color(0.8f, 0.14f, 0.03f),
                ember = new Color(1f, 0.6f, 0.2f), light = new Color(1f, 0.6f, 0.25f),
                intensity = 1.1f, width = 0.3f, height = 0.95f, turbulence = 1.2f, erosion = 1.1f, rise = 1.4f,
                baseGlow = 0.3f, coverage = 0.85f, embers = 0.75f, flicker = 0.25f,
            },
            // C 흰·하늘 성화: 흰 심지 + 하늘색 불꽃. 차갑고 맑은 빛, 덜 날름거린다
            new Look
            {
                id = "C_Crystal", name = "C 흰·하늘 성화",
                high = new Color(0.9f, 0.98f, 1f), mid = new Color(0.4f, 0.74f, 1f), low = new Color(0.14f, 0.32f, 0.92f),
                ember = new Color(0.82f, 0.95f, 1f), light = new Color(0.6f, 0.85f, 1f),
                intensity = 1.0f, width = 0.27f, height = 0.9f, turbulence = 0.85f, erosion = 0.9f, rise = 1.0f,
                baseGlow = 0.4f, coverage = 0.75f, embers = 0.45f, flicker = 0.12f,
            },
        };

        [MenuItem("BladeTrail/Healer/5. 빛손 불꽃 시안 다시 만들기")]
        static void FromMenu()
        {
            var made = CreateLooks();
            Debug.Log($"[Healer] 빛손 불꽃 시안 {made.Length}개 ({Dir}). Test_Healer에서 G로 돌려 본다");
        }

        // 명령줄: 시안을 다시 만들고 Test_Healer를 Play (-healerOrbLook <폴더> 와 같이 쓰면 촬영)
        public static void RunCapture()
        {
            CreateLooks();
            CreateHandAura(out _, out _, out _, out _, out _, out _);   // 값·메시만 새로 (씬은 GUID로 이어져 있다)
            CreateHandStreak();
            HealerDevSceneMenu.RunSelfTest();
        }

        // 12/9 손 빛을 PF_Healer에 연결 (기획 "붙일 방법 알아봐" → "진행해"): HealerHandAuraSetup 칸에 VFX/HandAura 파일을 넣고,
        // 빛 구슬 칸(orbVisualPrefab)이 비어 있으면 테스트 씬과 같은 D(손 테두리용 점광, PF_OrbLook_D_HandAura)를 넣는다.
        // 파일이 이미 있으면 그대로 쓴다(값을 다시 쓰지 않음). 없을 때만 CreateHandAura·CreateHandStreak로 만든다.
        // 테스트 씬(메뉴 3·4)을 만들 때도 불린다. 명령줄: -executeMethod BladeTrail.Healer.EditorTools.HealerOrbLookDev.WireHandAuraToPrefab -healerAuraWire
        public const string HealerPrefabPath = "Assets/_Project/Classes/Healer/Prefabs/PF_Healer.prefab";

        [MenuItem("BladeTrail/Healer/10. 손 빛을 PF_Healer에 연결")]
        static void WireFromMenu() => WireHandAuraToPrefab();

        public static void WireHandAuraToPrefab()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>($"{AuraDir}/M_HandAura.mat");
            var mask = AssetDatabase.LoadAssetAtPath<Material>($"{AuraDir}/M_HandAuraMask.mat");
            var depth = AssetDatabase.LoadAssetAtPath<Material>($"{AuraDir}/M_HandAuraDepth.mat");
            var veil = AssetDatabase.LoadAssetAtPath<Material>($"{AuraDir}/M_HandAuraVeil.mat");
            var veilDepth = AssetDatabase.LoadAssetAtPath<Material>($"{AuraDir}/M_HandAuraVeilDepth.mat");
            var streak = AssetDatabase.LoadAssetAtPath<Material>($"{AuraDir}/M_HandStreak.mat");
            var meshR = AssetDatabase.LoadAssetAtPath<Mesh>($"{AuraDir}/Hand_R_Aura.asset");
            var meshL = AssetDatabase.LoadAssetAtPath<Mesh>($"{AuraDir}/Hand_L_Aura.asset");
            if (!mat || !mask || !depth || !veil || !veilDepth || !meshR || !meshL)
                mat = CreateHandAura(out mask, out depth, out veil, out veilDepth, out meshR, out meshL);
            if (!streak) streak = CreateHandStreak();
            var orbD = AssetDatabase.LoadAssetAtPath<GameObject>($"{Dir}/PF_OrbLook_D_HandAura.prefab");
            if (!orbD) orbD = CreateLightOnlyLook();

            bool ok = false, orbSet = false;
            var root = PrefabUtility.LoadPrefabContents(HealerPrefabPath);
            try
            {
                var hc = root ? root.GetComponentInChildren<HealerController>(true) : null;
                if (hc && mat)
                {
                    var setup = hc.GetComponent<HealerHandAuraSetup>();
                    if (!setup) setup = hc.gameObject.AddComponent<HealerHandAuraSetup>();
                    setup.healer = hc;
                    setup.material = mat;
                    setup.maskMaterial = mask;
                    setup.depthMaterial = depth;
                    setup.veilMaterial = veil;
                    setup.veilDepthMaterial = veilDepth;
                    setup.streakMaterial = streak;
                    setup.smoothMeshR = meshR;
                    setup.smoothMeshL = meshL;
                    if (!hc.orbVisualPrefab && orbD) { hc.orbVisualPrefab = orbD; orbSet = true; }
                    PrefabUtility.SaveAsPrefabAsset(root, HealerPrefabPath);
                    ok = true;
                }
            }
            finally
            {
                if (root) PrefabUtility.UnloadPrefabContents(root);
            }
            AssetDatabase.SaveAssets();
            Debug.Log(ok ? $"[Healer] 손 빛을 PF_Healer에 연결: 재료 {(mask && depth && veil && veilDepth && streak && meshR && meshL ? "전부" : "일부 빠짐")}, 빛 구슬 칸 {(orbSet ? "D로 채움" : "그대로")}"
                         : "[Healer] 손 빛 연결 실패: PF_Healer 또는 손 테두리 머티리얼이 없다");
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-healerAuraWire") >= 0) EditorApplication.Exit(ok ? 0 : 1);
        }

        public static GameObject[] CreateLooks()
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (!shader)
            {
                Debug.LogWarning($"[Healer] 빛손 불꽃 셰이더가 없다 ({ShaderPath}). 시안 없이 임시 금색 공을 쓴다");
                return new GameObject[0];
            }
            Directory.CreateDirectory(Dir);
            var made = new GameObject[Looks.Length + 1];
            made[0] = CreateLightOnlyLook();   // D: 구슬·불꽃 없이 빛만 (손 테두리가 보이는 부분)
            for (int i = 0; i < Looks.Length; i++)
            {
                var lk = Looks[i];
                string matPath = $"{Dir}/M_OrbLook_{lk.id}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (!mat)
                {
                    mat = new Material(shader);
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                mat.shader = shader;
                mat.SetColor("_ColorHigh", lk.high);
                mat.SetColor("_ColorMid", lk.mid);
                mat.SetColor("_ColorLow", lk.low);
                mat.SetColor("_EmberColor", lk.ember);
                mat.SetFloat("_Intensity", lk.intensity);
                mat.SetFloat("_FlameWidth", lk.width);
                mat.SetFloat("_FlameHeight", lk.height);
                mat.SetFloat("_Turbulence", lk.turbulence);
                mat.SetFloat("_Erosion", lk.erosion);
                mat.SetFloat("_RiseSpeed", lk.rise);
                mat.SetFloat("_BaseGlow", lk.baseGlow);
                mat.SetFloat("_Coverage", lk.coverage);
                mat.SetFloat("_Embers", lk.embers);
                mat.SetFloat("_Flicker", lk.flicker);
                mat.SetFloat("_Pull", 0.45f);   // 깊이만 쥔 손보다 앞으로: 손등과 겹치는 선이 안 생기게 (화면 위치는 그대로)
                mat.SetFloat("_Through", 0.25f);
                EditorUtility.SetDirty(mat);

                // 루트(LightOrb가 단계마다 크기를 바꿈) → 사각형 + Point Light
                var root = new GameObject($"PF_OrbLook_{lk.id}");
                var glow = root.AddComponent<HealerOrbGlow>();
                glow.displayName = lk.name;

                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.DestroyImmediate(quad.GetComponent<Collider>());
                quad.name = "Glow Quad";
                quad.transform.SetParent(root.transform, false);
                quad.transform.localScale = Vector3.one * QuadSize;
                var mr = quad.GetComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                glow.quad = quad.transform;

                var lightGo = new GameObject("Glow");
                lightGo.transform.SetParent(root.transform, false);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = lk.light;
                light.intensity = 1.6f;
                light.range = 1.1f;
                light.shadows = LightShadows.None;

                made[i + 1] = PrefabUtility.SaveAsPrefabAsset(root, $"{Dir}/PF_OrbLook_{lk.id}.prefab");
                Object.DestroyImmediate(root);
            }
            AssetDatabase.SaveAssets();
            return made;
        }

        // D 손 테두리: 손에 쥔 자리엔 아무것도 안 보이고 Point Light만 (손 테두리는 HealerHandAura가 그린다)
        static GameObject CreateLightOnlyLook()
        {
            var root = new GameObject("PF_OrbLook_D_HandAura");
            root.AddComponent<HealerOrbGlow>().displayName = "D 손 테두리";
            var lightGo = new GameObject("Glow");
            lightGo.transform.SetParent(root.transform, false);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.82f, 0.55f);
            light.intensity = 1.6f;
            light.range = 1.1f;
            light.shadows = LightShadows.None;
            var made = PrefabUtility.SaveAsPrefabAsset(root, $"{Dir}/PF_OrbLook_D_HandAura.prefab");
            Object.DestroyImmediate(root);
            return made;
        }

        // 손 테두리 재료: 머티리얼 하나 + 전사 손 메시(Hand_R/Hand_L) 복사본에 매끈한 노멀을 구워 넣은 것.
        // 전사 쪽 에셋은 읽기만 한다 (Resources/TrailCharacters). 메시는 Read/Write가 꺼져 있어도 에디터에선 읽힌다
        // 깊이 전용 머티리얼은 색 알파가 이보다 옅은 자리에 깊이를 안 쓴다 (12/5 "일렁임이 뜨문뜨문": 안 보이는 앞쪽 껍데기가
        // 뒤쪽 빛을 가렸다). 낮으면 옅은 앞 꼬리가 뒤 빛을 흐리게 하고, 높으면 옅은 꼬리끼리 겹쳐 쌓인다
        const float AuraDepthCut = 0.06f;

        public static Material CreateHandAura(out Material mask, out Material depth, out Material veil, out Material veilDepth, out Mesh meshR, out Mesh meshL)
        {
            mask = depth = veil = veilDepth = null;
            meshR = meshL = null;
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(AuraShaderPath);
            var maskShader = AssetDatabase.LoadAssetAtPath<Shader>(AuraMaskShaderPath);
            if (!shader || !maskShader)
            {
                Debug.LogWarning($"[Healer] 손 테두리 셰이더가 없다 ({AuraShaderPath}, {AuraMaskShaderPath})");
                return null;
            }
            Directory.CreateDirectory(AuraDir);
            var mat = MaterialAt($"{AuraDir}/M_HandAura.mat", shader);
            // 값은 여기서 고친다 (머티리얼은 처음 만들 때 값을 들고 있어서 셰이더 기본값을 바꿔도 안 따라온다).
            // 깊이 전용 머티리얼은 아래에서 같은 값으로 복사한다
            mat.SetFloat("_Intensity", 1.2f);
            mat.SetFloat("_Coverage", 0.75f);      // 12/5 "불투명도 높이고" (0.4 → 0.75): 밝은 배경에서도 흰색이 아니라 노랗게 보이게
            mat.SetFloat("_Thickness", 0.005f);    // 12/5 "테두리 더 커야" 5mm → 8mm, 12/6 29차 "주먹 윤곽이 너무 티남" B로 다시 5mm (diag41 B, 깊이 전용도 같은 값을 복사해 간다)
            // 12/6 23차 "손 모델링 테두리가 너무 일정하게 보여. 난수값으로 조금씩 움직이게" → 같은 자세 비교(diag37) 뒤 기획 "3에 밝기 들쭉날쭉으로"(c3):
            // 두께 출렁임 ±1 → ±3mm + 무늬 어두운 곳에서 띠가 덜 뻗기 _CutMin 0.8 → 0.55 (테두리 밝기·길이가 흐르는 오로라 무늬 따라 자리마다 다름).
            // 비교 때 엄지 윤곽 한 줄을 4초 쌓으면 ±3mm 두께만으론 거의 안 움직였고 ±5mm는 천천히 출렁임. 예전 값 _Waver 0.001·_CutMin 0.8, 23차 첫 저장 ±5mm(w5)
            mat.SetFloat("_Waver", 0.003f);
            mat.SetFloat("_WaverScale", 14f);
            mat.SetFloat("_WaverSpeed", 0.65f);
            mat.SetFloat("_CutMin", 0.55f);
            mat.SetFloat("_RampStart", 0.15f);     // 29차 B: 0.45 → 0.15 (띠가 끝까지 진하지 않고 바로 옅어지기 시작)
            mat.SetVector("_NearFade", new Vector4(0.06f, 0.12f, 0f, 0f));
            SetFlow(mat, 0f);                      // 붙은 띠는 흐름 없이 손에 딱 붙은 테두리
            SetAuroraValues(mat);
            // 12/6 24차 "밝기만 좀 더 들쭉날쭉한 버전으로 비교" → 손을 돌리며 비교(diag38) 뒤 기획 "얼룩 잘게하는 저 버전 마음에 드는데"(s1). 붙은 띠(+ 깊이 전용 복사)만, 바깥 겹은 그대로:
            // 무늬 어두운 곳 밝기 0.2 → 0.1, 무늬 결 26 → 40/m (밝고 옅은 얼룩이 더 잘게). 손 표면 빛(아래 mask)도 결 40이어야 윤곽에서 무늬가 이어진다. 되돌리기 _AuroraFloor 0.2·_AuroraScale 26
            mat.SetFloat("_AuroraFloor", 0.1f);
            mat.SetFloat("_AuroraScale", 40f);
            // 12/6 "자글자글": 각진 소매 위에선 띠 껍데기 조각이 비늘처럼 딱딱한 경계로 보였다(바깥 겹을 꺼도 남음, 띠를 줄이면 사라짐).
            // 붙은 띠는 손·손목 둘레만(손 중심 16cm부터 옅어져 30cm에서 사라짐). 팔은 표면 빛과 바깥 겹이 덮는다
            mat.SetFloat("_MaskInner", 0.16f);
            mat.SetFloat("_MaskOuter", 0.3f);
            mat.SetFloat("_ColorMask", 15f);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_StencilComp", (float)CompareFunction.NotEqual);
            mat.SetFloat("_DepthCut", 0f);
            mat.SetFloat("_SignedFacing", 1f);   // 부풀리다 접혀 뒤집힌 면은 안 그린다 (12/5 직선 모서리 조각)
            mat.SetFloat("_PassMode", 0f);       // 붙은 띠는 미리 곱한 알파 그대로 (바깥 겹만 겹이 안 쌓이는 두 패스)
            mat.SetFloat("_BlendOp", (float)BlendOp.Add);
            mat.SetFloat("_SrcBlend", (float)BlendMode.One);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.renderQueue = 3902;   // 다른 투명 효과(불꽃 시안·검기 등) 뒤에: 깊이 전용 껍데기가 그것들을 가리지 않게
            depth = MaterialAt($"{AuraDir}/M_HandAuraDepth.mat", shader);
            depth.CopyPropertiesFromMaterial(mat);
            depth.SetFloat("_ColorMask", 0f);
            depth.SetFloat("_ZWrite", 1f);
            depth.SetFloat("_StencilComp", (float)CompareFunction.Always);
            depth.SetFloat("_DepthCut", AuraDepthCut);
            depth.renderQueue = 3901;
            mask = MaterialAt($"{AuraDir}/M_HandAuraMask.mat", maskShader);
            mask.SetFloat("_RimStrength", 1.1f);
            mask.SetFloat("_RimStart", 0.72f);
            mask.SetFloat("_BodyFill", 0.15f);     // 12/5 "3D 모델 전체를 두르게": 손·팔 표면 전체에 옅은 빛 (더하기만이라 손 무늬는 비친다)
            mask.SetVector("_NearFade", new Vector4(0.05f, 0.12f, 0f, 0f));   // 표면 빛만, 눈 바로 앞(12cm 안쪽)은 흐리게
            SetAuroraValues(mask);   // 바깥 띠와 같은 값이어야 윤곽에서 무늬·색이 이어진다
            mask.SetFloat("_AuroraScale", 40f);   // 24차: 붙은 띠 결(40/m)과 같게. 어두운 곳 밝기는 0.2 그대로(비교 때도 그대로였음). 되돌리기 26
            mask.renderQueue = 3900;
            // 바깥 겹: 같은 셰이더를 더 크게 부풀리고 옅게.
            // 12/6 "자글자글": 깊이 없이 겹을 옅게 쌓는다(Stack). 장마다 옅게(0.25), 겹이 많은 손 가까이가 진하다. 예전 값은 밝기 0.8 / 덮기 0.5(맨 앞 한 장만 그릴 때)
            veil = MaterialAt($"{AuraDir}/M_HandAuraVeil.mat", shader);
            // 12/6 "8로 하고 전체적인 광채도 깔아줘": 꺼 뒀던 바깥 겹을 실 밑에 옅게 다시 깐다(HealerHandAura.veilOn 기본 true).
            // 0.25 / 0.25는 예전 빛 덩어리 진하기. 0.1 / 0.12로 옅게: 많이 겹친 곳 색 ≈ 색 × 0.1 / 0.12 ≈ 0.83배라 실(1.2배)보다 어두워 실이 위에 떠 보인다
            veil.SetFloat("_Intensity", 0.1f);
            veil.SetFloat("_Coverage", 0.12f);
            veil.SetFloat("_ColClamp", 1f);        // 겹이 쌓여도 흰색 대신 금빛에 머문다
            // 바깥 겹 크기 (m). 12/5 "테두리 더 커야" (2.2cm → 4cm). 12/6 18차 "일렁이는 범위를 좁게" 4cm → 2.5cm(diag32 n2: 실만 가깝게 하면 손목 옆 넓은 빛 덩어리가 그대로라 안 좁아 보였다), 19차 "촘촘한게 보이게" 2cm(diag33 t)
            veil.SetFloat("_Thickness", 0.02f);
            veil.SetFloat("_Waver", 0.003f);       // 두께 출렁임 ±0.3cm (두께를 줄인 만큼, 19차 전 ±0.4cm, 18차 전 ±0.6cm, 예전 1.6cm. 실 밑에 깔 땐 끝이 고른 게 낫다)
            veil.SetFloat("_WaverScale", 12f);
            veil.SetFloat("_WaverSpeed", 1.2f);
            veil.SetFloat("_CutMin", 0.85f);       // 무늬가 어두운 곳도 거의 끝까지 뻗는다. 예전 0.3은 끝이 크게 들쭉날쭉해서 눈 가까운 팔 옆에 주황 얼룩으로 보였다(diag22)
            veil.SetFloat("_RampStart", 0.1f);     // 0.15 → 0.1: 늘어난 크기는 주로 옅어지는 꼬리로 (0.06은 진한 부분이 안 커져서 커진 게 안 보였다, 진한 안쪽까지 다 키우면 손가락이 벙어리장갑처럼 뭉친다)
            SetFlow(veil, 0f);                     // 겹을 쌓으면 흐름이 평균 나서 안 보인다. 흐르는 느낌은 빛줄기(M_HandStreak)가 맡는다
            SetAuroraValues(veil);
            veil.SetFloat("_ViewPattern", 1f);     // 같은 픽셀의 겹들이 같은 무늬를 보게 (안 그러면 쌓이면서 밋밋해진다)
            veil.SetFloat("_AuroraScale", 16f);
            veil.SetFloat("_HueScale", 14f);
            veil.SetFloat("_RidgeAmt", 0f);
            veil.SetFloat("_Strand", 0f);          // 셰이더 결은 햇살처럼 뻗어 보여서 끔 (12/6)
            veil.SetFloat("_TintGain", 1f);
            veil.SetFloat("_TintFloor", 0.85f);
            // 눈 가까이 흐리게: 11cm 안쪽은 안 보이고 22cm부터 다 보인다. 예전 15~30cm는 1인칭 팔뚝(눈에서 16~28cm) 빛이 거의 안 보였고,
            // 8~16cm는 팔뚝까지 가지만 눈 가까운 4cm 껍데기가 화면을 크게 덮어 팔 옆에 넓은 주황 안개가 생겼다(diag23). 36cm로 늘렸을 땐 앞에 든 손(35cm쯤) 빛까지 흐려졌다
            veil.SetVector("_NearFade", new Vector4(0.11f, 0.22f, 0f, 0f));
            veil.SetFloat("_SignedFacing", 1f);
            veilDepth = MaterialAt($"{AuraDir}/M_HandAuraVeilDepth.mat", shader);   // 이름은 예전 그대로(씬이 GUID로 잇는다). Stack에선 밝은 배경을 금빛 쪽으로 누르는 패스
            veilDepth.CopyPropertiesFromMaterial(veil);
            HealerHandAura.SetVeilBlend(mat, depth, veil, veilDepth, HealerHandAura.VeilBlend.Stack, AuraDepthCut);
            EditorUtility.SetDirty(veil);
            EditorUtility.SetDirty(veilDepth);
            EditorUtility.SetDirty(mat);
            EditorUtility.SetDirty(depth);
            meshR = BakeSmoothNormals("Hand_R");
            meshL = BakeSmoothNormals("Hand_L");
            AssetDatabase.SaveAssets();
            return mat;
        }

        const string StreakShaderPath = "Assets/_Project/Classes/Healer/VFX/Shaders/HealerHandStreak.shader";

        // 팔을 감아 돌며 흘러나가는 빛줄기 (12/6 "선이 하나하나 보이는"). 선 모양·개수는 HealerHandAura.streaks(컴포넌트 값)
        public static Material CreateHandStreak()
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(StreakShaderPath);
            if (!shader)
            {
                Debug.LogWarning($"[Healer] 빛줄기 셰이더가 없다 ({StreakShaderPath})");
                return null;
            }
            Directory.CreateDirectory(AuraDir);
            var m = MaterialAt($"{AuraDir}/M_HandStreak.mat", shader);
            // 12/6 "좀 흐리고 굵게"(나중에 물결 느낌으로 갈 첫걸음): 실 폭 8mm(HealerHandStreaks.width)에 심을 넓혀 가장자리가 부드럽게 번지고,
            // 한 가닥은 옅게(_Coverage 0.3) 해서 실이 겹친 곳만 진해진다. 같은 자세 비교(diag21)에서 4·6·8·12mm 중 8mm: 실 결은 남고 흐려짐
            // 섞기가 "빛 더하기 + 알파만큼 뒤 덮기"라 실이 많이 겹친 곳 색 ≈ 색 × _Intensity / (0.85 × _Coverage).
            // 전엔 1 / (0.85 × 0.6) ≈ 2배라 주먹이 하얗게 날아갔다 → 1.2배가 되게 _Intensity = 1.2 × 0.85 × 0.3 ≈ 0.31 (흰 심 _CoreWhite는 계속 끔)
            // 12/6 14차 "얇은 실 여러 개를 한 이미지로 해서 최적화도": 띠(폭 12mm) 하나에 가는 실 4가닥(_Strands)을 그리고 밑 부드러운 띠는 옅게(_StrandBody 0.15).
            // 가는 실은 1~2픽셀이라 0.31로는 안 보여서 _Intensity 0.75, _Coverage = 0.75 / (0.85 × 1.2) ≈ 0.735 (많이 겹친 곳 1.2배는 그대로).
            // 같은 자세 비교(diag24): 180 × 4 밑 띠 0.4(k1)는 노란 띠에 줄무늬, 120 × 6(16mm, k2)은 넓은 띠가 꺾여 보이고 줄무늬 테이프 같음 → 180 × 4, 밑 띠 0.15(k3)
            m.SetFloat("_Intensity", 0.9f);       // 15차: 옅은 가닥이 늘어난 만큼 0.75 → 0.9 (_Coverage도 같은 비율, 많이 겹친 곳 1.2배 그대로)
            m.SetFloat("_Coverage", 0.88f);
            m.SetFloat("_CoreWidth", 0.45f);
            m.SetFloat("_HaloWidth", 1f);
            m.SetFloat("_HaloAmt", 0.55f);
            m.SetFloat("_CoreWhite", 0f);
            m.SetFloat("_Strands", 4f);         // 띠 안 가는 실 수 (0이면 13차까지의 한 줄짜리 부드러운 띠: 그땐 _Intensity 0.31·_Coverage 0.3)
            m.SetFloat("_StrandWidth", 0.07f);  // 가는 실 반폭 = 띠 폭의 7% (화면 1.5픽셀보다 가늘어지진 않음)
            m.SetFloat("_StrandWeave", 0.1f);   // 띠 안에서 구불구불 엇갈림
            m.SetFloat("_StrandBody", 0.15f);   // 밑 부드러운 띠
            m.SetFloat("_StrandVar", 1f);       // 15차 "다 똑같아서 이질감": 띠마다 가닥 수 2~4, 가닥마다 굵기 0.45~1.9배·밝기 0.2~1 (0이면 14차처럼 다 같음)
            m.SetFloat("_HeroCore", 0.15f);     // 주인공 줄기(HealerHandStreaks.heroShare) 심 반폭
            m.SetFloat("_HeroBright", 1.3f);
            m.SetFloat("_HeroBody", 0.3f);
            // 12/6 17차 "렌더링할 때 직사각형으로 하잖아? 그게 너무 티나" → 비교(diag31) 뒤 "전부 넣고": 띠(네모) 가장자리 숨기기 셋.
            // 머리 쪽 선 길이 25%를 가늘고 옅게 / 실 방향과 시선의 |cos| 0.9~0.99면 옅게 / 띠 테두리에서 폭 15% 안쪽까지 옅게. 0 / (1, 1) / 0이면 16차 모습
            m.SetFloat("_HeadTaper", 0.25f);
            m.SetVector("_ViewFade", new Vector4(0.9f, 0.99f, 0f, 0f));
            m.SetFloat("_EdgeSoft", 0.15f);
            // 12/6 "3D 모델 전체를 흐르는 느낌": 모델 위로 지나가는 부분도 그린다 (NotEqual이면 손 윤곽 바깥만)
            m.SetFloat("_StencilComp", (float)UnityEngine.Rendering.CompareFunction.Always);
            // 눈앞 8~16cm는 옅게: 소매 끝 실이 화면을 가로지르는 긴 줄로 보였다. 15~27cm면 1인칭 팔뚝(눈에서 16~28cm) 실까지 지워진다
            m.SetVector("_NearFade", new Vector4(0.08f, 0.16f, 0f, 0f));
            m.renderQueue = 3905;   // 손 빛(3900~3904) 다음
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
            return m;
        }

        // 몸에서 흘러나오는 흐름 (바깥 겹만 켠다): 오로라 무늬를 손 윤곽 → 바깥으로 민다
        static void SetFlow(Material m, float strength)
        {
            m.SetFloat("_FlowStrength", strength);
            m.SetFloat("_FlowSpeed", 0.55f);    // 무늬가 겹을 가로지르는 데 2초쯤 (빠르면 불꽃처럼 보인다)
            m.SetFloat("_FlowStretch", 1.4f);   // 겹 안에 빛줄기 하나쯤. 2면 윤곽을 따라 고리 같은 줄이 두세 겹 생겨 음파처럼 보였다
        }

        // 색·빛 무늬: 붙은 띠·바깥 겹(M_HandAura, M_HandAuraVeil)과 손 표면 빛(M_HandAuraMask)이 같이 쓴다
        static void SetAuroraValues(Material m)
        {
            // 12/5 "오로라 싹 빼고 조금 주황빛, 여명시간대처럼": 노란 금빛이 대부분, 바깥 끝·군데군데만 주황
            // 12/6 21차 "그 비율에서 흰색을 절반 정도 섞어": 여명 주황 (1, 0.5, 0.12)에 흰색 반반. 노란 금빛은 그대로 (diag35 o50)
            // 12/6 22차 "주황 + 흰색 말고 금빛에 흰색도 섞어서, 주황 대신에 금빛이 드가는거지": 강조색 = 노란 금빛 (1, 0.84, 0.18)에 흰색 반반 (diag36 g50, 21차 값 (1, 0.75, 0.56))
            m.SetColor("_Col0", new Color(1f, 0.92f, 0.59f));    // 노란 금빛 + 흰색 반반 (이름은 _Col0 여명 자리 그대로)
            m.SetColor("_Col1", new Color(1f, 0.84f, 0.18f));    // 노란 금빛
            m.SetFloat("_DawnEdge", 1.05f);   // 바깥 끝(밖으로 흘러나가는 끝)이 강조색(_Col0, 22차부터 금빛 + 흰색)으로
            m.SetFloat("_DawnPatch", 2.2f);   // 군데군데 주황 자리. 화면 빛 중 주황 비율: 0.9 / 2 → 3%(안 보임), 1.2 / 3 → 50%(많음)
            m.SetFloat("_AuroraScale", 26f);
            m.SetFloat("_AuroraSpeed", 0.5f);
            m.SetFloat("_AuroraFloor", 0.2f);
            m.SetFloat("_AuroraPeak", 1.5f);
            m.SetFloat("_HueScale", 32f);   // 3cm쯤마다 주황 자리가 바뀐다
            m.SetFloat("_MaskInner", 2f);    // 손·팔 모델 전체 (12/5 "팔까지 덮게"). 손 둘레만 보이려면 0.1 / 0.16
            m.SetFloat("_MaskOuter", 2.5f);
            EditorUtility.SetDirty(m);
        }

        static Material MaterialAt(string path, Shader shader)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Mesh BakeSmoothNormals(string key)
        {
            var prefab = Resources.Load<GameObject>("TrailCharacters/" + key);
            var skin = prefab ? prefab.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
            var src = skin ? skin.sharedMesh : null;
            if (!src)
            {
                Debug.LogWarning($"[Healer] 전사 손 모델 {key}를 못 찾았다. 손 테두리는 원래 노멀로 부풀린다");
                return null;
            }
            var verts = src.vertices;
            var normals = src.normals;
            if (verts.Length == 0 || normals.Length != verts.Length)
            {
                Debug.LogWarning($"[Healer] {key} 메시를 못 읽었다 (정점 {verts.Length}, 노멀 {normals.Length})");
                return null;
            }
            // 같은 위치(0.1mm 단위) 정점끼리 노멀을 평균 낸다
            var sum = new Dictionary<Vector3Int, Vector3>();
            var keys = new Vector3Int[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                var k = Vector3Int.RoundToInt(verts[i] * 10000f);
                keys[i] = k;
                sum.TryGetValue(k, out var acc);
                sum[k] = acc + normals[i];
            }
            int split = 0;
            var tangents = new Vector4[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                var n = sum[keys[i]].normalized;
                if (Vector3.Dot(n, normals[i]) < 0.99f) split++;
                tangents[i] = new Vector4(n.x, n.y, n.z, 1f);
            }
            var copy = Object.Instantiate(src);
            copy.name = src.name + " (Aura)";
            copy.tangents = tangents;
            string path = $"{AuraDir}/{key}_Aura.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing)
            {
                EditorUtility.CopySerialized(copy, existing);
                Object.DestroyImmediate(copy);
                copy = existing;
            }
            else AssetDatabase.CreateAsset(copy, path);
            Debug.Log($"[Healer] 손 테두리 메시 {key}: 정점 {verts.Length}, 위치 {sum.Count}곳, 노멀이 갈라진 정점 {split}개 → 매끈한 노멀을 탄젠트 칸에 구움");
            return copy;
        }
    }
}
