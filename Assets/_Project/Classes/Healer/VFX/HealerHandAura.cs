using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail.Healer
{
    // 빛을 쥔 손·팔의 윤곽에 붙어 오로라처럼 색·밝기가 흐르는 빛 (셰이더 BladeTrail/Healer/HandAura와 짝, 12/5 5차 시안).
    // targets(손 모델 렌더러)를 같은 뼈대로 한 겹 더 그린다. 손 모델 쪽 에셋·컴포넌트는 건드리지 않는다.
    // 복제본은 머티리얼 다섯 개로 같은 메시를 다섯 번 그린다 (렌더 큐 순서, 다른 투명 효과들 뒤 3900번대):
    //   maskMaterial(손 픽셀 스텐실 표시 + 손 표면 빛) → 바깥 겹 veilDepthMaterial·veilMaterial → depthMaterial·material(5mm 붙은 띠의 맨 앞 겹 깊이 → 색, 29차 전엔 8mm)
    //   바깥 겹은 12/5 "자글자글"부터 깊이 없이 옅게 쌓는다(Stack): veilDepthMaterial은 이름과 달리 밝은 배경을 금빛 쪽으로 누르는 패스.
    //   순서·섞는 방식은 SetVeilBlend가 정한다(예전 깊이 방식이면 띠 → 바깥 겹 깊이 → 색)
    //  - 빛이 켜지면 피어나고, 단계가 오를수록 밝아진다(두께는 그대로라 손에 붙은 모양 유지). 켤 때·단계 오를 때 한 번 확 밝아진다
    //  - 빛을 놓으면 fadeOut 동안 사라지고, 0이 되면 렌더러를 끈다
    //  - 12/6 29차 "1단계는 b + 실밀도, 2단계는 b + 둘 다 + 좀 더 넓은 범위": denseFromStage 단계부터 바깥 겹이 손 가까이 진하고 알갱이 지고(광채 밀도)
    //    바깥 겹 두께·실 거리가 넓어진다. 32차부터 밀도는 알갱이 대신 밝은 결(_SparkAmt, 31차 A)로 낸다.
    //    33차: fullFromStage(3) 단계부터 2단계 모습 위에 3단계 배수(veilFull*·streakFullReachMul·fullPulse)를 fullBlend에 걸쳐 얹는다.
    //    35차: 3단계 = 34차 T2(흰 심 + 두껍게 + 붙은 띠 9mm) 저장. veilFullProps·streakFullDim은 정갈 시험용(기본은 안 씀). 바깥 겹 값은 손마다 런타임 복사본에만 쓴다 (에셋은 두 손이 같이 쓰고, 플레이 중 에셋에 쓰면 파일에 남는다)
    // smoothMeshes: 위치별로 평균 낸 노멀을 탄젠트 칸에 구운 메시 복사본(에디터 도구가 만든다). 없으면 원래 노멀로 부풀린다
    [DisallowMultipleComponent]
    public class HealerHandAura : MonoBehaviour
    {
        public HandLight hand;
        [Tooltip("손 모델 렌더러 (SkinnedMeshRenderer 또는 MeshRenderer)")] public Renderer[] targets;
        [Tooltip("targets와 같은 순서. 정점 수가 같을 때만 쓴다")] public Mesh[] smoothMeshes;
        public Material material;
        [Tooltip("손 픽셀에 스텐실 표시만 남기는 가림막 (HandAuraMask). 비우면 손 위에도 테두리가 겹쳐 그려진다")]
        public Material maskMaterial;
        [Tooltip("material과 같은 셰이더·값에 색은 안 쓰고 깊이만 쓰는 것. 비우면 껍데기가 겹치는 곳이 밝게 쌓인다")]
        public Material depthMaterial;
        [Tooltip("바깥 겹: 같은 셰이더로 더 크게 부풀린 넓고 옅은 빛. 비우면 붙은 띠만")] public Material veilMaterial;
        [Tooltip("veilMaterial과 같은 값에 깊이만 쓰는 것")] public Material veilDepthMaterial;
        [Tooltip("바깥 겹(4cm 빛) 켜기. 12/6 빛줄기 다발로 바꾸며 껐다가, 뒤에 \"전체적인 광채도 깔아줘\"로 실 밑에 옅게 다시 켬 (값은 HealerOrbLookDev.CreateHandAura)")] public bool veilOn = true;
        [Tooltip("손 둘레 빛줄기 다발 (셰이더 HandStreak). 비우면 안 그린다")] public Material streakMaterial;
        public HealerHandStreaks streaks = new HealerHandStreaks();
        [Tooltip("왼손이면 빛줄기가 반대로 감긴다")] public bool leftHand;
        [Tooltip("단계 0~3 세기")] public float[] stageAmount = { 0.75f, 0.85f, 0.95f, 1f };
        [Tooltip("단계 0~3 두께 배수 (1이면 손에 붙은 두께 그대로). 껍데기 전체(_ThickMul: 붙은 띠·바깥 겹) 배수. 35차 T2 저장: 3단계 1.8 = 붙은 띠 5 → 9mm (바깥 겹은 veilFullThicknessMul로 맞춤). 놓아서 다 꺼지면 0단계 값으로 돌아감")] public float[] stageThickness = { 1f, 1f, 1f, 1.8f };
        public float fadeIn = 0.12f, fadeOut = 0.25f;
        [Tooltip("화르륵이 가라앉는 시간")] public float flareTime = 0.45f;
        [Tooltip("29차: 이 단계(0~3)부터 2단계 모습(광채 밀도 + 더 넓은 범위). 99 = 안 씀(늘 1단계 모습), 0 = 쥐자마자. 쥔 뒤 단계 2는 HealerConfig.stage2(37차부터 2초, 전엔 1초)")] public int denseFromStage = 2;
        [Tooltip("1단계 모습 → 2단계 모습으로 바뀌는 시간 (초)")] public float denseBlend = 0.4f;
        [Tooltip("2단계 바깥 겹: 세기 (에셋 값 0.1에서)")] public float veilDenseIntensity = 0.25f;
        [Tooltip("2단계 바깥 겹: 덮기 (에셋 0.12에서)")] public float veilDenseCoverage = 0.2f;
        [Tooltip("2단계 바깥 겹: 손 가까이로 몰기 _Concentrate (에셋 0에서)")] public float veilDenseConcentrate = 2f;
        [Tooltip("2단계 바깥 겹: 알갱이 양·크기·경계 (에셋 0·500·0.05에서). 32차부터 양 0(끔): 30차에 구멍을 막고 나니 거의 안 보여서, 대신 밝은 결(veilDenseSpark)을 쓴다. 28~30차 값은 1")] public float veilDenseGrain = 0f, veilDenseGrainScale = 250f, veilDenseGrainSoft = 0.12f;
        [Tooltip("32차 2단계 밝은 결 세기 _SparkAmt (에셋 0에서 섞임). 31차 후보 A \"은은\": 광채가 옅어지는 자리에 부드러운 밝은 덩이, 손 쪽 촘촘 → 바깥 듬성")] public float veilDenseSparkAmt = 0.35f;
        [Tooltip("32차 밝은 결 크기(1/m)·부드러움·바뀌는 속도. 손별 복사본에 늘 이 값(섞지 않음, 세기가 0이면 아무 일도 안 함)")] public float veilDenseSparkScale = 150f, veilDenseSparkSoft = 0.12f, veilDenseSparkSpeed = 0.3f;
        [Tooltip("30차: 알갱이 구멍 막기 _GrainSolid (손별 복사본에 늘 이 값, 섞지 않음. 에셋은 2 = 끔). 손 쪽 밝기 비율이 이 값보다 크면 구멍 없이 꽉 차서 광채 속 어두운 점이 안 생긴다")] public float veilDenseGrainSolid = 0.65f;
        [Tooltip("2단계 바깥 겹 두께 (m, 에셋 0.02에서). \"좀 더 넓은 범위\"")] public float veilDenseThickness = 0.03f;
        [Tooltip("2단계 실 거리 (m). 1단계는 streaks.clearance(시작할 때 값). 바뀐 범위는 실이 새로 생길 때부터 (실 수명 1.3~2.2초)")] public Vector2 streakDenseClearance = new Vector2(0.003f, 0.018f);
        [Tooltip("33차: 이 단계(0~3)부터 3단계 모습 = 2단계 모습 위에 아래 배수를 얹는다. 99 = 안 씀(3단계도 2단계 모습). 쥔 뒤 단계 3은 HealerConfig.stage3(37차부터 4초, 전엔 2초). 배수가 다 1·0이면 2단계 모습 그대로")] public int fullFromStage = 3;
        [Tooltip("2단계 모습 → 3단계 모습으로 바뀌는 시간 (초)")] public float fullBlend = 0.3f;
        [Tooltip("3단계 바깥 겹: 세기·두께·밝은 결 세기 배수 (2단계 값에 곱함)")] public float veilFullIntensityMul = 1.8f, veilFullThicknessMul = 1.5f / 1.8f, veilFullSparkMul = 0f;   // 35차 T2 저장 (1·1·1 = 2단계 그대로). 37차: 결 배수 1 → 0(3단계는 밝은 결 끔, 2단계 0.35는 그대로. 되돌리기 1). 두께 1.5 / 1.8: stageThickness[3] 1.8과 곱해 바깥 겹 3 → 4.5cm
        [Tooltip("3단계 바깥 겹: 손 쪽 몰기 더하기 (2단계 값에)")] public float veilFullConcentrateAdd = 1.5f;
        [Tooltip("34차 두껍게: 3단계 바깥 겹 덮기 배수(_Coverage, 2단계 값에 곱함)·진한 안쪽 구간 더하기(_RampStart, 에셋 0.1에. 키우면 옅어지기 전 진한 몸통이 두꺼워짐 — 너무 키우면 손가락이 벙어리장갑처럼 뭉친다)")] public float veilFullCoverageMul = 1.6f, veilFullRampStartAdd = 0.2f;
        [Tooltip("3단계 바깥 겹: 금빛(_Col1)을 fullCream 쪽으로 옮기는 정도 0~1, 색 밝기 상한 _ColClamp (에셋 1에서)")] public float veilFullCream = 0.7f, veilFullColClamp = 2f;
        public Color fullCream = new Color(1f, 0.96f, 0.8f, 1f);
        [Tooltip("3단계 실이 퍼지는 거리 배수 (2단계 streakDenseClearance.y에 곱함, 실이 새로 생길 때부터)")] public float streakFullReachMul = 1f;
        [System.Serializable] public struct FullProp { public string name; public float value; }
        [Tooltip("35차 정갈: 3단계에 바깥 겹(두 패스) 값을 에셋 값에서 이 값으로 섞는다(3단계 섞기 0이면 에셋 값). _Time을 곱하는 속도·결 크기는 넣지 말 것(섞는 동안 무늬가 튄다), DenseIds에 있는 값·위 손잡이가 쓰는 값(_Col1·_ColClamp·_RampStart)도 넣지 말 것")] public FullProp[] veilFullProps = new FullProp[0];
        [Tooltip("35차: 3단계 실 밝기 배수 (1 = 그대로)")] public float streakFullDim = 1f;
        [Tooltip("3단계 맥동: 손 빛 전체 세기(밝기·부푼 두께·실 밝기)가 1 → 1 - 이 값으로 줄었다 돌아옴. 0 = 끔. 33차 첫 시험은 _Flare로 밝게 올렸는데 노란 안쪽이 이미 꽉 차서 거의 안 보였다(금빛 픽셀 수 흔들림이 지금과 같음)")] public float fullPulse = 0f;
        [Tooltip("3단계 맥동 빠르기 (1초에 몇 번)")] public float fullPulseHz = 1.6f;
        [Header("12/8 검기 쏠 때 손 빛이 빔으로 빠져나감")]
        [Tooltip("기획 \"손에 있는 빛을 날리는건데 이게 연결되면\" + \"원래 빛 쏘면 충전해야하니까\": 검기를 쏘면 손 빛이 팔꿈치 쪽부터 손바닥으로 빨려 든 뒤 꺼진다 (빛 범위 _MaskInner/Outer를 셰이더는 그대로 두고 값만 줄임). 이 시간(초) 동안 빨려 든다. 0이면 예전처럼 fadeOut 동안 제자리에서 옅어짐. 흩어짐·펜던트 흡수 등 다른 놓기는 예전 그대로")] public float slashDrainTime = 0.15f;
        [Tooltip("빨려 들기 시작할 때 빛 범위 반지름 (m, 손바닥에서). 팔 끝까지 덮는 크기라 쏘는 순간엔 모양이 안 바뀐다")] public float slashDrainReach = 0.5f;
        [Tooltip("빨려 드는 앞쪽 경계 부드러움 (m)")] public float slashDrainSoft = 0.08f;
        [Tooltip("다 빨려 든 뒤 손바닥에 남은 빛이 꺼지는 시간 (초)")] public float slashDrainEnd = 0.06f;
        [Tooltip("빨려 드는 동안 실이 손 쪽으로 흐르는 빠르기 배수 (실은 원래 팔뚝 → 손으로 흐른다)")] public float slashDrainFlow = 3f;
        [Tooltip("쏘는 순간 화르륵 세기 (단계 오를 때가 1). 3단계는 빔·주먹 빛으로 이미 하얘서 낮게")] [Range(0f, 1f)] public float slashDrainFlare = 0.5f;

        static readonly int AmountId = Shader.PropertyToID("_Amount");
        static readonly int FlareId = Shader.PropertyToID("_Flare");
        static readonly int ThickId = Shader.PropertyToID("_ThickMul");
        static readonly int CenterId = Shader.PropertyToID("_MaskCenter");
        static readonly int SmoothId = Shader.PropertyToID("_UseSmoothNormal");
        static readonly int WorldToHandId = Shader.PropertyToID("_WorldToHand");
        static readonly int Core1Id = Shader.PropertyToID("_AuraCore1");
        static readonly int MaskInnerId = Shader.PropertyToID("_MaskInner"), MaskOuterId = Shader.PropertyToID("_MaskOuter");
        static readonly int GrainSolidId = Shader.PropertyToID("_GrainSolid");
        static readonly int Col1Id = Shader.PropertyToID("_Col1"), ColClampId = Shader.PropertyToID("_ColClamp"), RampStartId = Shader.PropertyToID("_RampStart");
        const int DIntensity = 0, DCoverage = 1, DConcentrate = 2, DThickness = 6, DSpark = 7;   // DenseIds 자리
        static readonly int SparkScaleId = Shader.PropertyToID("_SparkScale"), SparkSoftId = Shader.PropertyToID("_SparkSoft"), SparkSpeedId = Shader.PropertyToID("_SparkSpeed");
        static readonly int[] DenseIds =
        {
            Shader.PropertyToID("_Intensity"), Shader.PropertyToID("_Coverage"), Shader.PropertyToID("_Concentrate"),
            Shader.PropertyToID("_GrainAmt"), Shader.PropertyToID("_GrainScale"), Shader.PropertyToID("_GrainSoft"), Shader.PropertyToID("_Thickness"),
            Shader.PropertyToID("_SparkAmt"),
        };
        [Tooltip("손 중심에서 팔꿈치 쪽 심 끝까지 (m, 바깥 겹 결이 이 선에서 바깥으로 뻗는다)")] public float coreLength = 0.35f;

        Renderer[] shells;
        bool[] smooth;
        MaterialPropertyBlock mpb;
        float amount, flare, thick = 1f;
        int lastStage = -1;
        bool veilShown = true, hidden;
        Material veilAsset, veilDepthAsset;          // 손별 복사본을 만든 원본 (복사본만 바꾼다)
        float[] veilBase, veilDepthBase;             // 원본의 DenseIds 값 = 1단계 모습
        Vector2 baseClearance;
        float dense, appliedDense = -1f, full, appliedFull = -1f, pulsePhase;
        float drain = -1f;                           // 검기 빨려 들기: -1 = 안 함, 0~1 진행, 1 넘으면 손바닥 빛 꺼지는 중
        int drainFrame;
        bool[] perMat;                               // 빨려 드는 동안 머티리얼마다 따로 값(빛 범위가 머티리얼마다 달라서)을 넣었음 → 끝나면 지운다
        readonly System.Collections.Generic.List<Material> matList = new();
        Color veilBaseCol1, veilDepthBaseCol1;
        float veilBaseColClamp = 1f, veilDepthBaseColClamp = 1f, veilBaseRampStart, veilDepthBaseRampStart;

        public bool Visible => amount > 0.001f;
        public float Dense => dense;                  // 0 = 1단계 모습, 1 = 2단계 모습 (촬영 기록용)
        public float Full => full;                    // 0 = 2단계 모습까지, 1 = 3단계 모습 (촬영 기록용)
        public float Thick => thick;                  // 지금 껍데기 두께 배수 (촬영 기록용)
        public float Amount => amount;                // 지금 세기 (촬영 기록용)
        public float Drain => drain;                  // 검기 빨려 들기 진행 (-1 = 안 함, 촬영 기록용)
        public bool DrainBlocksSet { get { if (perMat == null) return false; foreach (var b in perMat) if (b) return true; return false; } }   // 머티리얼마다 따로 넣은 값이 남았나 (촬영 기록용)

        void OnEnable() => HandLight.SlashReleased += OnSlash;

        // 이 손으로 검기를 쐈다 → 손 빛이 빔으로 빠져나간다 (HandLight가 Update에서 부른다, 같은 프레임 LateUpdate부터 그린다)
        void OnSlash(HandLight h, Vector3 pos, Vector3 dir, int stage, Vector3 up)
        {
            if (h != hand || slashDrainTime <= 0f) return;
            drain = 0f;
            drainFrame = Time.frameCount;
            flare = Mathf.Max(flare, slashDrainFlare);
        }

        // 촬영 도구가 같은 프레임을 빛 있이·없이 두 번 찍어 빛만 떼어 보려고 잠깐 숨긴다
        public void SetHidden(bool h)
        {
            hidden = h;
            streaks.SetShown(!h && amount > 0.001f);
            if (shells == null) return;
            for (int i = 0; i < shells.Length; i++)
                if (shells[i]) shells[i].enabled = ShouldShow(i);
        }

        bool ShouldShow(int i) => amount > 0.001f && !hidden && targets[i] && targets[i].enabled && targets[i].gameObject.activeInHierarchy;

        void Start()
        {
            mpb = new MaterialPropertyBlock();
            veilShown = veilOn;
            if (veilMaterial && veilDepthMaterial)
            {
                veilAsset = veilMaterial; veilDepthAsset = veilDepthMaterial;
                veilMaterial = new Material(veilAsset) { name = veilAsset.name + " (" + name + ")", renderQueue = veilAsset.renderQueue };
                veilDepthMaterial = new Material(veilDepthAsset) { name = veilDepthAsset.name + " (" + name + ")", renderQueue = veilDepthAsset.renderQueue };
                veilBase = ReadDense(veilAsset);
                veilDepthBase = ReadDense(veilDepthAsset);
                veilBaseCol1 = veilAsset.GetColor(Col1Id); veilDepthBaseCol1 = veilDepthAsset.GetColor(Col1Id);
                veilBaseColClamp = veilAsset.GetFloat(ColClampId); veilDepthBaseColClamp = veilDepthAsset.GetFloat(ColClampId);
                veilBaseRampStart = veilAsset.GetFloat(RampStartId); veilDepthBaseRampStart = veilDepthAsset.GetFloat(RampStartId);
            }
            baseClearance = streaks.clearance;
            int n = targets != null ? targets.Length : 0;
            shells = new Renderer[n];
            smooth = new bool[n];
            for (int i = 0; i < n; i++)
            {
                var src = targets[i];
                if (!src || !material) continue;
                Mesh sm = smoothMeshes != null && i < smoothMeshes.Length ? smoothMeshes[i] : null;
                shells[i] = MakeShell(src, sm, out smooth[i]);
            }
            // 빛줄기: 팔 모양은 읽을 수 있는 복제본(매끈한 노멀 메시)을 지금 자세로 구워서 잰다
            if (streakMaterial && n > 0)
            {
                Renderer body = shells[0] && smooth[0] ? shells[0] : targets[0];
                streaks.Build(body, hand ? hand.AttachPoint : transform, streakMaterial, gameObject.layer, leftHand);
            }
        }

        Renderer MakeShell(Renderer src, Mesh smoothMesh, out bool usesSmooth)
        {
            usesSmooth = false;
            var go = new GameObject(src.name + " (빛 테두리)");
            go.layer = src.gameObject.layer;
            var t = go.transform;
            t.SetParent(src.transform.parent, false);
            t.localPosition = src.transform.localPosition;
            t.localRotation = src.transform.localRotation;
            t.localScale = src.transform.localScale;

            Renderer r;
            int subMeshes;
            if (src is SkinnedMeshRenderer skin)
            {
                var s = go.AddComponent<SkinnedMeshRenderer>();
                var mesh = skin.sharedMesh;
                if (smoothMesh && mesh && smoothMesh.vertexCount == mesh.vertexCount) { mesh = smoothMesh; usesSmooth = true; }
                s.sharedMesh = mesh;
                s.rootBone = skin.rootBone;
                s.bones = skin.bones;
                s.quality = skin.quality;
                s.updateWhenOffscreen = skin.updateWhenOffscreen;
                var b = skin.localBounds;
                b.Expand(b.size.magnitude * 0.3f);   // 부푼 만큼 넉넉히 (화면 밖 판정에 안 잘리게)
                s.localBounds = b;
                r = s;
                subMeshes = mesh ? mesh.subMeshCount : 1;
            }
            else
            {
                var mf = src.GetComponent<MeshFilter>();
                var mesh = mf ? mf.sharedMesh : null;
                if (smoothMesh && mesh && smoothMesh.vertexCount == mesh.vertexCount) { mesh = smoothMesh; usesSmooth = true; }
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                r = go.AddComponent<MeshRenderer>();
                subMeshes = mesh ? mesh.subMeshCount : 1;
            }
            r.sharedMaterials = Mats(subMeshes, src.name, veilOn);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.enabled = false;
            return r;
        }

        Material[] Mats(int subMeshes, string srcName, bool withVeil)
        {
            Material[] mats;
            bool veil = withVeil && veilMaterial && veilDepthMaterial;
            if (subMeshes <= 1 && maskMaterial && depthMaterial)   // 남는 머티리얼은 같은 메시를 한 번 더 그린다
                mats = veil ? new[] { maskMaterial, depthMaterial, material, veilDepthMaterial, veilMaterial }
                            : new[] { maskMaterial, depthMaterial, material };
            else if (subMeshes <= 1 && maskMaterial) mats = new[] { maskMaterial, material };
            else
            {
                mats = new Material[Mathf.Max(1, subMeshes)];
                for (int k = 0; k < mats.Length; k++) mats[k] = material;
                if (maskMaterial) Debug.LogWarning($"[Healer] {srcName}: 서브메시가 {subMeshes}개라 손 테두리 가림막을 못 쓴다. 손 위에도 테두리가 겹친다");
            }
            return mats;
        }

        static float[] ReadDense(Material m)
        {
            var v = new float[DenseIds.Length];
            for (int i = 0; i < v.Length; i++) v[i] = m.GetFloat(DenseIds[i]);
            return v;
        }

        // 1단계 모습(원본 값) ↔ 2단계 모습을 t로 섞어 손별 복사본과 실 거리에 쓴다
        void ApplyDense(float t, float f)
        {
            if (veilAsset)
            {
                float[] to = { veilDenseIntensity, veilDenseCoverage, veilDenseConcentrate, veilDenseGrain, veilDenseGrainScale, veilDenseGrainSoft, veilDenseThickness, veilDenseSparkAmt };
                for (int i = 0; i < DenseIds.Length; i++)
                {
                    veilMaterial.SetFloat(DenseIds[i], FullMod(i, Mathf.Lerp(veilBase[i], to[i], t), f));
                    veilDepthMaterial.SetFloat(DenseIds[i], FullMod(i, Mathf.Lerp(veilDepthBase[i], to[i], t), f));
                }
                // 구멍 막기는 섞지 않고 늘 같은 값: 알갱이가 0이면 아무 일도 안 하고, 섞는 0.4초 동안 알갱이가 먼저 켜져 점이 잠깐 보이는 걸 막는다
                veilMaterial.SetFloat(GrainSolidId, veilDenseGrainSolid);
                veilDepthMaterial.SetFloat(GrainSolidId, veilDenseGrainSolid);
                // 밝은 결 크기·부드러움·속도도 섞지 않는다(세기만 0 → 값으로 섞여서, 피어나는 동안 결 크기가 바뀌지 않게)
                foreach (var m in new[] { veilMaterial, veilDepthMaterial })
                {
                    m.SetFloat(SparkScaleId, veilDenseSparkScale);
                    m.SetFloat(SparkSoftId, veilDenseSparkSoft);
                    m.SetFloat(SparkSpeedId, veilDenseSparkSpeed);
                }
            }
            streaks.clearance = Vector2.Lerp(baseClearance, streakDenseClearance, t);
            streaks.clearance.y *= Mathf.Lerp(1f, streakFullReachMul, f);
            if (veilAsset)
            {
                veilMaterial.SetColor(Col1Id, Color.Lerp(veilBaseCol1, fullCream, veilFullCream * f));
                veilDepthMaterial.SetColor(Col1Id, Color.Lerp(veilDepthBaseCol1, fullCream, veilFullCream * f));
                veilMaterial.SetFloat(ColClampId, Mathf.Lerp(veilBaseColClamp, veilFullColClamp, f));
                veilDepthMaterial.SetFloat(ColClampId, Mathf.Lerp(veilDepthBaseColClamp, veilFullColClamp, f));
                veilMaterial.SetFloat(RampStartId, veilBaseRampStart + veilFullRampStartAdd * f);
                veilDepthMaterial.SetFloat(RampStartId, veilDepthBaseRampStart + veilFullRampStartAdd * f);
                if (veilFullProps != null)
                    foreach (var fp in veilFullProps)
                    {
                        if (string.IsNullOrEmpty(fp.name)) continue;
                        int id = Shader.PropertyToID(fp.name);
                        veilMaterial.SetFloat(id, Mathf.Lerp(veilAsset.GetFloat(id), fp.value, f));
                        veilDepthMaterial.SetFloat(id, Mathf.Lerp(veilDepthAsset.GetFloat(id), fp.value, f));
                    }
            }
        }

        // 33차 3단계 배수: 2단계까지 섞인 값 v에 f(0~1)만큼 얹는다
        float FullMod(int i, float v, float f)
        {
            if (f <= 0f) return v;
            switch (i)
            {
                case DIntensity: return v * Mathf.Lerp(1f, veilFullIntensityMul, f);
                case DCoverage: return v * Mathf.Lerp(1f, veilFullCoverageMul, f);
                case DConcentrate: return v + veilFullConcentrateAdd * f;
                case DThickness: return v * Mathf.Lerp(1f, veilFullThicknessMul, f);
                case DSpark: return v * Mathf.Lerp(1f, veilFullSparkMul, f);
                default: return v;
            }
        }

        void LateUpdate()
        {
            if (shells == null) return;
            float dt = Time.deltaTime;
            bool lit = hand && hand.IsLit;
            if (lit) drain = -1f;   // 빨려 드는 중에 다시 쥐면 바로 예전 길로 (머티리얼마다 넣은 값은 아래 껍데기 고리에서 지운다)
            int stage = lit ? hand.Stage : -1;
            if (lit && stage > lastStage) flare = 1f;   // 켤 때(-1 → 0)와 단계가 오를 때
            lastStage = stage;

            // 2단계 모습: 놓은 뒤 사라지는 동안은 그대로 두고(사라지며 1단계로 돌아가 보이지 않게), 다 꺼지면 바로 0
            if (lit) dense = Mathf.MoveTowards(dense, stage >= denseFromStage ? 1f : 0f, dt / Mathf.Max(denseBlend, 1e-3f));
            else if (amount <= 0.001f) dense = 0f;
            // 3단계 모습: 2단계와 같은 규칙(놓은 뒤 사라지는 동안 그대로)
            if (lit) full = Mathf.MoveTowards(full, stage >= fullFromStage ? 1f : 0f, dt / Mathf.Max(fullBlend, 1e-3f));
            else if (amount <= 0.001f) { full = 0f; thick = HealerConfig.At(stageThickness, 0); }   // 35차: 두께 배수도 돌려놓기 (안 그러면 다음에 쥘 때 3단계 두께로 시작해 줄어든다)
            if (dense != appliedDense || full != appliedFull) { ApplyDense(dense, full); appliedDense = dense; appliedFull = full; }
            pulsePhase = full > 0f ? Mathf.Repeat(pulsePhase + dt * fullPulseHz, 1f) : 0f;
            float pulse = fullPulse * full * (0.5f - 0.5f * Mathf.Cos(pulsePhase * 2f * Mathf.PI));   // 0에서 시작해 부드럽게 오르내림
            float shown = amount * (1f - pulse);   // 보이는 세기만 줄인다(amount 상태는 그대로)

            float target = lit ? HealerConfig.At(stageAmount, stage) : 0f;
            if (drain >= 0f)
            {
                // 빨려 드는 동안은 세기를 그대로 두고(범위만 줄어든다), 다 빨려 들면 손바닥에 남은 빛을 slashDrainEnd 동안 끈다
                if (Time.frameCount != drainFrame) drain += dt / Mathf.Max(slashDrainTime, 1e-3f);
                if (drain >= 1f) amount = Mathf.MoveTowards(amount, 0f, dt / Mathf.Max(slashDrainEnd, 1e-3f));
                if (amount <= 0.001f) { amount = 0f; drain = -1f; }
            }
            else amount = Mathf.MoveTowards(amount, target, dt / Mathf.Max(target > amount ? fadeIn : fadeOut, 1e-3f));
            if (lit) thick = Mathf.MoveTowards(thick, HealerConfig.At(stageThickness, stage), dt * 3f);
            flare = Mathf.Max(0f, flare - dt / Mathf.Max(flareTime, 1e-3f));

            if (veilOn != veilShown)
            {
                veilShown = veilOn;
                for (int i = 0; i < shells.Length; i++)
                    if (shells[i] && shells[i].sharedMaterials.Length >= 3)
                    {
                        ClearDrainBlocks(i);   // 머티리얼 칸 수가 바뀌기 전에
                        shells[i].sharedMaterials = Mats(1, targets[i] ? targets[i].name : "", veilOn);
                    }
            }

            Vector3 center = hand ? hand.AttachPoint.position : transform.position;
            Matrix4x4 toHand = hand ? hand.HandTransform.worldToLocalMatrix : transform.worldToLocalMatrix;
            Transform ht = hand ? hand.HandTransform : transform;
            Vector3 core1 = ht.position - ht.forward * coreLength;   // 컨트롤러 앞 = 손가락 쪽, 팔은 뒤로
            streaks.colorMix = full;   // 36차: 3단계 실 색 (streaks.mixShare·gradAmt가 0이면 안 바뀜)
            float streakAmt = Mathf.Clamp01(shown * (1f + flare * 0.5f)) * Mathf.Lerp(1f, streakFullDim, full);
            float streakDt = dt, drainR = 0f;
            if (drain >= 0f)
            {
                float k = Mathf.Clamp01(drain);
                k = k * k * (3f - 2f * k);
                streakAmt *= 1f - k;            // 실은 손 쪽으로 빨리 흐르며 옅어진다
                streakDt *= slashDrainFlow;
                drainR = slashDrainReach * (1f - k);   // 빛 범위 반지름: 팔 끝까지 → 손바닥
            }
            streaks.Tick(streakDt, streakAmt, !hidden);
            perMat ??= new bool[shells.Length];
            for (int i = 0; i < shells.Length; i++)
            {
                var r = shells[i];
                if (!r) continue;
                r.enabled = ShouldShow(i);
                if (!r.enabled) { ClearDrainBlocks(i); continue; }   // 꺼진 채 남으면 다음에 쥘 때 빛이 안 켜진다
                mpb.Clear();   // 이 껍데기엔 이 스크립트만 값을 넣는다 (비교 색을 뺐을 때 남지 않게)
                mpb.SetFloat(AmountId, shown);
                mpb.SetFloat(FlareId, flare * flare);
                mpb.SetFloat(ThickId, thick);
                mpb.SetVector(CenterId, center);
                mpb.SetFloat(SmoothId, smooth[i] ? 1f : 0f);
                mpb.SetMatrix(WorldToHandId, toHand);
                mpb.SetVector(Core1Id, core1);   // 색은 머티리얼 값 그대로 (HealerOrbLookDev.SetAuroraValues)
                r.SetPropertyBlock(mpb);
                if (drain >= 0f) SetDrainBlocks(i, r, drainR);
                else ClearDrainBlocks(i);
            }
        }

        // 빨려 드는 동안: 머티리얼마다 빛 범위(_MaskInner/Outer)를 그 머티리얼 값과 반지름 r 중 작은 쪽으로.
        // 붙은 띠는 원래 손 둘레만(0.16/0.3m), 바깥 겹·손 표면 빛은 팔 끝까지(2/2.5m)라 한 값으로 못 덮는다 → 머티리얼마다 따로 넣는다.
        // 머티리얼마다 넣은 값이 있으면 렌더러 전체 값은 안 쓰이므로 mpb(이미 세기·중심 등 다 들어 있음)에 범위만 더해 넣는다
        void SetDrainBlocks(int i, Renderer r, float radius)
        {
            r.GetSharedMaterials(matList);
            for (int m = 0; m < matList.Count; m++)
            {
                var mat = matList[m];
                if (!mat) continue;
                mpb.SetFloat(MaskInnerId, Mathf.Min(mat.GetFloat(MaskInnerId), radius));
                mpb.SetFloat(MaskOuterId, Mathf.Min(mat.GetFloat(MaskOuterId), radius + slashDrainSoft));
                r.SetPropertyBlock(mpb, m);
            }
            perMat[i] = true;
        }

        void ClearDrainBlocks(int i)
        {
            if (perMat == null || !perMat[i]) return;
            perMat[i] = false;
            var r = shells[i];
            if (!r) return;
            r.GetSharedMaterials(matList);
            for (int m = 0; m < matList.Count; m++) r.SetPropertyBlock(null, m);
        }

        // 바깥 겹 섞는 방식 (12/5 "자글자글": 맨 앞 껍데기만 남기면 앞 장이 옅어지는 자리마다 뒤 장이 툭 나타나 딱딱한 조각이 생겼다)
        //  Depth   예전: 바깥 겹 맨 앞 껍데기 깊이(veilSecond) → 미리 곱한 알파(veil). 붙은 띠 다음에 그린다
        //  Lighten 겹이 안 쌓이는 두 패스: veilSecond가 배경을 금빛 쪽으로 누르고(Min) veil이 빛을 올린다(Max). 옅은 꼬리는 밝은 배경에서 안 보인다
        //  Stack   깊이 없이 겹을 옅게 쌓는다(미리 곱한 알파): 껍데기가 여러 장 겹치는 손 가까이가 진하고 바깥은 옅다(빛 덩어리를 두껍게 볼수록 진한 것처럼).
        //          veilSecond는 Min으로 밝은 배경만 금빛 쪽으로 누른다(쌓이지 않음)
        // Depth가 아니면 바깥 겹을 붙은 띠보다 먼저 그려서 띠 깊이에 안 잘리게 한다. 머티리얼 값을 바꾼다 (에디터 도구·촬영 비교가 같이 쓴다)
        public enum VeilBlend { Depth = 0, Lighten = 1, Stack = 2 }

        public static void SetVeilBlend(Material band, Material bandDepth, Material veil, Material veilSecond, VeilBlend mode, float depthCut = 0.06f)
        {
            if (!band || !bandDepth || !veil || !veilSecond) return;
            var rgb = ColorWriteMask.All & ~ColorWriteMask.Alpha;
            veil.SetFloat("_VeilBlend", (float)mode);
            veilSecond.SetFloat("_VeilBlend", (float)mode);
            if (mode == VeilBlend.Depth)
            {
                bandDepth.renderQueue = 3901;
                band.renderQueue = 3902;
                SetPass(veilSecond, 0, BlendOp.Add, 0, true, CompareFunction.Always, depthCut, 3903);
                SetPass(veil, 0, BlendOp.Add, ColorWriteMask.All, false, CompareFunction.NotEqual, 0f, 3904);
                return;
            }
            SetPass(veilSecond, 1, BlendOp.Min, rgb, false, CompareFunction.NotEqual, 0f, 3901);
            if (mode == VeilBlend.Lighten) SetPass(veil, 2, BlendOp.Max, rgb, false, CompareFunction.NotEqual, 0f, 3902);
            else SetPass(veil, 0, BlendOp.Add, rgb, false, CompareFunction.NotEqual, 0f, 3902);
            bandDepth.renderQueue = 3903;
            band.renderQueue = 3904;
        }

        public static VeilBlend GetVeilBlend(Material veil) => veil ? (VeilBlend)Mathf.RoundToInt(veil.GetFloat("_VeilBlend")) : VeilBlend.Depth;

        static void SetPass(Material m, int mode, BlendOp op, ColorWriteMask colorMask, bool zWrite, CompareFunction stencil, float depthCut, int queue)
        {
            m.SetFloat("_PassMode", mode);
            m.SetFloat("_BlendOp", (float)op);
            m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.SetFloat("_DstBlend", (float)(mode == 0 ? BlendMode.OneMinusSrcAlpha : BlendMode.One));
            m.SetFloat("_ColorMask", (float)colorMask);
            m.SetFloat("_ZWrite", zWrite ? 1f : 0f);
            m.SetFloat("_StencilComp", (float)stencil);
            m.SetFloat("_DepthCut", depthCut);
            m.renderQueue = queue;
        }

        void OnDisable()
        {
            HandLight.SlashReleased -= OnSlash;
            streaks.SetShown(false);   // 손 모델이 꺼지면 빛줄기가 허공에 남지 않게 (다시 켜지면 LateUpdate가 되살린다)
        }

        void OnDestroy()
        {
            streaks.Dispose();
            if (veilAsset) { Destroy(veilMaterial); Destroy(veilDepthMaterial); }
            if (shells == null) return;
            foreach (var r in shells) if (r) Destroy(r.gameObject);
        }
    }
}
