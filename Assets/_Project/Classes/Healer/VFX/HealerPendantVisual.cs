using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail.Healer
{
    // 12/7 39차 펜던트 모양 (기획 예시 사진 ref1: 은 켈틱 십자가 + 고리, 매듭 무늬, 가운데 파란 보석, 위 끈 고리, 가죽끈)
    // 앞뒷면이 같다 (기획 "앞뒷면 통일하자"): 판 뒷면도 같은 돋을새김, 받침·보석도 뒤에 하나 더 (돌아가도 같은 펜던트)
    // 2회 ("로우폴리 뒤진다. 무조건 내가 준 사진느낌으로"): 판은 사진에서 잰 치수·매듭 배치로 구운 높이대로 실제로 솟고 파인 메시(0.35mm 칸)
    //  - 판(Plate): HealerPendantDev가 Src/pendant_field.bytes(높이·외곽 거리)로 만든 메시 에셋. 앞면 무늬·바깥 모서리 둥글기는 노멀 텍스처가 마저 그린다
    //  - 받침(Trim): 보석 둘레 좁은 둥근 받침 + 위 끈 고리(위가 넓고 아래가 좁은 띠를 접은 모양) + 이음 목. 실행 때 코드로
    //  - 보석(Gem): 라운드 브릴리언트 비슷하게 면 57개쯤 (면마다 노멀이 따로라 각도마다 번쩍인다)
    //  - 끈(Cord): 끈 고리 위를 지나는 가죽끈. SetCord로 두 끝 자리를 준다 (기본은 사진처럼 위로 U자)
    //  - 광채(Halo, 12/7 6회 기획 "광채", "좀 더 세게. 범위가 펜던트는 다 덮고도 좀 남아야지", "단순하게 원형에 빛으로", "좀 더 노랗게"): 창 광채와 같은 화면을 보는 노란 빛 판. 5차부터 세로 타원(HaloOval, 판 셋)
    //    판·받침·보석이 보이는 픽셀엔 안 그려서(가림막 자식 HaloMask_* 셋이 스텐실 64를 남김) 펜던트 둘레·구멍으로만 번진다. 세기는 SetRadiance(0 끔 ~ 1 기도 가득)
    //  - 빛살(Rays, 5차 기획 "팬던트에서 새어나오는 느낌", 해 빛살 그림): 타원 테두리에서 바깥으로 뻗는 가는 빛살 판 한 장 (셰이더 PendantRays, 시간에 따라 안 움직임)
    //  - 궁 반 감싸기 표시(6차, SetWrap): 판정 원(펜던트 판 위 반지름 WrapRingR)을 가는 고리로, 빛손이 덮은 칸은 광채·빛살·고리가 흰빛으로 (기획 "만나서 하얗게"), 광채는 덮인 칸만 wrapHaloGrow만큼 더 넓게 ("흰 빛에 광채를 조금 더 크게"). 판정은 아직 없음
    //  - 틈새 빛(12/8, leakGain 1·armShadow 0.75 = 시안 ②, 기획 "둘 다 해봐"): 십자가 가운데 뒤에서 비치는 금빛이 구멍 4개·팔 사이로 새어 나오는 꼴 (기획 "펜던트 사이 사이로 틈새에서 빛이 나오는것 처럼")
    //    팔 그림자는 광채 가운데에서 3→5.5cm 사이에 풀려 바깥 테두리는 둥근 광채 (armShadowRound, 후보 A. 기획 "그 새어나오게 해도 조금은 원으로 감싸줘")
    // 좌표: 치수는 cm로 적고 m로 만든다. 십자가 가운데 = 0, 앞면 = +Z, 위 = +Y. 루트 자리가 곧 펜던트 자리
    // 콜라이더는 없다 (펜던트 루트의 구 콜라이더 하나로 잡는다. 자식에 콜라이더가 있으면 XRI가 같이 모은다)
    [DisallowMultipleComponent]
    public class HealerPendantVisual : MonoBehaviour
    {
        // ── 치수 (cm). 굽기 스크립트(5회부터 Src/pendant_from_mesh.py, 전엔 pendant_bake.py) 머리말과 같아야 한다. 사진 1px = 0.01162cm (옆 팔 끝까지 241px = 2.8cm) ──
        public const float Top = 2.67f, Bottom = 5.33f, Side = 2.80f;
        public const float RingIn = 1.60f, RingOut = 2.21f;
        public const float FrontZ = 0.20f, BackZ = -0.20f;          // 테두리 윗면 / 뒷면 (판 두께 4mm)
        // 12/7 5회: 판 무늬는 받은 무료 모델(Src/pendant_from_mesh.py)로 바뀜. 그 모델 가운데 돔 자리(반지름 0.404cm까지 판판하게 누름)를 덮게
        //  받침·보석을 0.82배로 줄였다 (전: CollarIn 0.42, CollarOut 0.50, CollarTop 0.30, 보석 0.44/0.25/0.25/0.36/0.04 — 0.50이면 매듭이 시작하는 0.425cm를 덮는다)
        //  Bottom·Side·RingIn·RingOut은 이제 굽기 머리말 확인에만 쓰이고 판 모양은 굽기 높이·외곽이 정한다
        public const float CollarIn = 0.345f, CollarOut = 0.41f, CollarTop = 0.282f;   // 보석 둘레 얇고 밝은 테
        public const float GemGirdleR = 0.36f, GemGirdleZ = 0.241f, GemTableR = 0.205f, GemTableZ = 0.331f, GemCuletZ = 0.069f;
        public const float BailLowY = Top + 0.04f, BailHighY = Top + 1.20f, BailHalfZ = 0.22f, BailThick = 0.10f;
        public const float BailHalfWLow = 0.19f, BailHalfWHigh = 0.33f;   // 사진: 위 0.67cm, 아래 0.4cm
        public const float CordR = 0.16f, CordT = 0.09f;   // 사진: 폭 3mm 남짓 납작한 가죽끈 (반폭·반두께 cm)
        // 무늬 텍스처가 덮는 자리 (cm)
        public const float TexX0 = -4.3f, TexY0 = -5.6f, TexSpan = 8.6f;
        // ── 광채 빛 판 (x cm, y cm, 반지름 cm, 진하기). 반지름은 기도 가득(1) 때 모양. 셰이더는 테두리(d=1)에서 0이 되는 가우스라 눈에 보이는 건 반지름의 0.7~0.8쯤까지 ──
        // 6회 4차 (기획 "candC에 그 빛을 조금 단순화 시켜줘. 그냥 단순하게 원형에 빛으로", "광채 좀 더 노랗게"): 둥근 빛 한 장
        //  가운데 = 판 아래 끝(-4.97cm)과 끈 고리 위(BailHighY 3.87cm)의 가운데. 크기는 3차 후보 C(펜던트 밖으로 위 2.2·아래 2.8·옆 3.2cm)의 위아래에 맞춤
        public const float HaloCY = (-4.97f + BailHighY) * 0.5f;
        //  4차 정원(반지름 9cm 한 장)은 펜던트 밖으로 옆 4.5·위아래 2.6cm였다
        /// <summary>5차 (기획에서 세로 타원을 고름): 같은 반지름 판 셋을 세로로 겹친 타원. 판 자리는 물체 좌표라 펜던트와 같이 기운다. 가득 때 펜던트 밖으로 옆 3.7·위아래 2.2cm</summary>
        public static readonly Vector4[] HaloOval = { new Vector4(0f, HaloCY + 1.3f, 7.4f, 0.55f), new Vector4(0f, HaloCY, 7.4f, 0.7f), new Vector4(0f, HaloCY - 1.3f, 7.4f, 0.55f) };
        /// <summary>5차 빛살 판 (기획 "팬던트에서 새어나오는 느낌" + 해 빛살 그림): 광채 가운데에 반지름 13cm 한 장. 빛살 길이·뿌리는 셰이더(PendantRays)가 이 반지름 비율로</summary>
        public static readonly Vector4 RayDisc = new Vector4(0f, HaloCY, 13.0f, 1.0f);
        /// <summary>6차 궁 반 감싸기 판정 원: 광채 가운데(HaloCY), 펜던트 판 위 반지름(m). 가득 때 광채가 가운데에서 6.5cm쯤까지 보여서 "광채보다 약간 작은 원"으로 5.6cm.
        /// 칸 18개(20도씩, 위에서 +x 쪽으로 돌아감: 0~8 = 펜던트 +x 쪽 반(걸었을 때 몸 오른쪽, 정면으로 들고 보면 화면 왼쪽), 9~17 = 반대쪽 반). 판정 코드가 같은 칸을 쓰게</summary>
        public const float WrapRingR = 0.056f;
        public const int WrapBins = 18;
        /// <summary>6차 2회 (기획 "흰 빛에 광채를 조금 더 크게"): 덮인 칸 광채를 더 넓힐 수 있는 최대 배수 (wrapHaloGrow 상한, 경계 상자용)</summary>
        public const float WrapHaloGrowMax = 0.5f;
        public const float HaloMaxGrow = 1.4f * (1f + WrapHaloGrowMax) * 1.2f;   // SetRadiance 최대 반지름 배수(1.4) × 덮인 칸 넓힘 상한 × 여유: 경계 상자용

        /// <summary>무늬 없는 민 광택 금속 자리 (뒷면·옆면·받침·끈 고리가 쓰는 텍스처 좌표, 왼쪽 아래 64칸)</summary>
        public static readonly Vector2 PlainUV = new Vector2(32f / 1024f, 32f / 1024f);

        public Mesh plateMesh, haloMesh;
        public Material bodyMaterial, gemMaterial, cordMaterial, haloMaterial;
        [Tooltip("광채 가림막 (판·받침·보석이 보이는 픽셀에 스텐실 64만 남김, 광채가 판 위를 안 덮게)")]
        public Material haloMaskMaterial;
        [Tooltip("빛살 (타원 광채 테두리에서 바깥으로 뻗는 가는 빛살, 셰이더 PendantRays)")]
        public Material raysMaterial;
        [Tooltip("광채 세기: 0 끔, 0.15 걸고만 있을 때, 0.45 손을 댐, 1 기도 가득, 1 넘으면 맥동·흡수 번쩍 (SetRadiance가 바꾼다)")]
        [Range(0f, 1.5f)] public float radiance = 0f;
        [Tooltip("광채 크기·밝기 배수 (촬영 후보용, 기본 1)")]
        public float haloSize = 1f, haloGain = 1f;
        [Tooltip("빛살 진하기 배수 (0이면 빛살 끔. 촬영 비교용, 기본 1)")]
        public float rayGain = 1f;
        [Tooltip("궁 감싸기: 빛손이 덮은 칸(흰빛)의 광채를 몇 배 더 넓게 (0.25 = 1.25배, 안 덮인 칸은 그대로). 기획 \"흰 빛에 광채를 조금 더 크게\"")]
        [Range(0f, WrapHaloGrowMax)] public float wrapHaloGrow = 0.25f;
        [Tooltip("틈새 빛 (12/8 기획 \"펜던트 사이 사이로 틈새에서 빛이 나오는것 처럼\", 시안 ①·② 보고 \"둘 다 해봐\" → 켬): 십자가 가운데 뒤에서 비치는 금빛 — 구멍 4개 빛 + 팔 사이 대각선 빛줄기 (빛살 셰이더). 0이면 끔")]
        [Range(0f, 2f)] public float leakGain = 1f;
        [Tooltip("틈새 빛 팔 그림자 (시안 ②, \"둘 다 해봐\" → 켬): 십자가 팔 네 방향으로 광채가 이만큼 옅어짐 (광채 셰이더). 빛이 팔 사이로 새어 나오는 꼴. 0이면 끔")]
        [Range(0f, 1f)] public float armShadow = 0.75f;
        [Tooltip("틈새 빛 팔 그림자가 풀리는 자리 (x부터 y까지 cm, 광채 가운데에서. x는 고정, y는 가득 때 크기 기준이라 광채 크기 따라감): 바깥 테두리는 둥근 광채로 남김. 기획 \"그 새어나오게 해도 조금은 원으로 감싸줘\" → 후보 A (3, 5.5). (0, 0)이면 끝까지 그림자")]
        public Vector2 armShadowRound = new Vector2(3f, 5.5f);
        [Tooltip("끈 두 끝 (이 물체 기준 m). 기본은 사진처럼 끈 고리에서 양옆으로 나가 위로")]
        public Vector3 cordLeftEnd = new Vector3(-0.030f, (Top + 5.0f) * 0.01f, -0.002f);
        public Vector3 cordRightEnd = new Vector3(0.030f, (Top + 5.0f) * 0.01f, -0.002f);

        MeshRenderer plateR, trimR, gemR, cordR, haloR, raysR;
        MeshRenderer[] maskR = System.Array.Empty<MeshRenderer>();
        Mesh cordMesh;
        MaterialPropertyBlock mpb, rayMpb;
        readonly float[] wrapBins = new float[WrapBins];
        float ringAlpha;
        bool wrapAny;
        static Mesh trimMesh, gemMesh, raysMesh;
        static readonly int GlowId = Shader.PropertyToID("_Glow"), GaugeId = Shader.PropertyToID("_Gauge");
        static readonly int FadeId = Shader.PropertyToID("_Fade"), GrowId = Shader.PropertyToID("_Grow"), GainId = Shader.PropertyToID("_Gain"), CreamId = Shader.PropertyToID("_Cream");
        static readonly int WrapBinsId = Shader.PropertyToID("_WrapBins"), WrapOnId = Shader.PropertyToID("_WrapOn"), WrapCYId = Shader.PropertyToID("_WrapCY"), RingAlphaId = Shader.PropertyToID("_RingAlpha"), RingRId = Shader.PropertyToID("_RingR"), WrapGrowId = Shader.PropertyToID("_WrapGrow");
        static readonly int LeakCoreId = Shader.PropertyToID("_LeakCore"), LeakBeamId = Shader.PropertyToID("_LeakBeamA"), ArmShadowId = Shader.PropertyToID("_ArmShadow"), ArmRoundId = Shader.PropertyToID("_ArmRound");

        public MeshRenderer BodyRenderer => plateR;
        public MeshRenderer GemRenderer => gemR;
        public MeshRenderer CordRenderer => cordR;
        public MeshRenderer HaloRenderer => haloR;
        public MeshRenderer RaysRenderer => raysR;

        void Awake() => Build();

        public void Build()
        {
            if (!bodyMaterial) { var sh = Shader.Find("BladeTrail/Healer/Pendant"); if (sh) bodyMaterial = new Material(sh) { name = "M_HealerPendant (runtime)" }; }
            if (!gemMaterial) { var sh = Shader.Find("BladeTrail/Healer/PendantGem"); if (sh) gemMaterial = new Material(sh) { name = "M_HealerPendantGem (runtime)" }; }
            if (!cordMaterial) { var sh = Shader.Find("BladeTrail/Healer/PendantCord"); if (sh) cordMaterial = new Material(sh) { name = "M_HealerPendantCord (runtime)" }; }
            if (!haloMaterial) { var sh = Shader.Find("BladeTrail/Healer/PendantHalo"); if (sh) haloMaterial = new Material(sh) { name = "M_HealerPendantHalo (runtime)" }; }
            if (!haloMaskMaterial) { var sh = Shader.Find("BladeTrail/Healer/PendantHaloMask"); if (sh) haloMaskMaterial = new Material(sh) { name = "M_HealerPendantHaloMask (runtime)" }; }
            if (!raysMaterial) { var sh = Shader.Find("BladeTrail/Healer/PendantRays"); if (sh) raysMaterial = new Material(sh) { name = "M_HealerPendantRays (runtime)" }; }
            if (!trimMesh) trimMesh = BuildTrim();
            if (!gemMesh) gemMesh = BuildGem();
            if (!raysMesh) raysMesh = BuildDiscMesh(new[] { RayDisc }, "HealerPendant_Rays");
            if (!plateMesh) Debug.LogWarning("[Healer] 펜던트: 판 메시가 없다 (HealerPendantDev.CreateAssets로 굽기)");
            plateR = Child("Plate", plateMesh, bodyMaterial);
            trimR = Child("Trim", trimMesh, bodyMaterial);
            gemR = Child("Gem", gemMesh, gemMaterial);
            if (!cordMesh) cordMesh = new Mesh { name = "HealerPendant_Cord" };
            cordR = Child("Cord", cordMesh, cordMaterial);
            SetCord(cordLeftEnd, cordRightEnd);
            if (haloMesh)
            {
                haloR = Bare(Child("Halo", haloMesh, haloMaterial));
                raysR = Bare(Child("Rays", raysMesh, raysMaterial));
                // 가림막: 판·받침·보석과 같은 메시를 스텐실만 쓰는 셰이더로 한 번 더 (광채가 켜져 있을 때만 켠다)
                maskR = new[] { Bare(Child("HaloMask_Plate", plateMesh, haloMaskMaterial)), Bare(Child("HaloMask_Trim", trimMesh, haloMaskMaterial)), Bare(Child("HaloMask_Gem", gemMesh, haloMaskMaterial)) };
            }
            else Debug.LogWarning("[Healer] 펜던트: 광채 메시가 없다 (HealerPendantDev.CreateAssets로 굽기)");
            SetRadiance(radiance);
        }

        /// <summary>머티리얼 바꾸기 (촬영 후보용)</summary>
        public void SetMaterials(Material body, Material gem)
        {
            bodyMaterial = body; gemMaterial = gem;
            if (plateR) plateR.sharedMaterial = body;
            if (trimR) trimR.sharedMaterial = body;
            if (gemR) gemR.sharedMaterial = gem;
        }

        /// <summary>glow: 홈에 스민 금빛 (0 = 없음, 1 = 기본 세기). gauge: 보석 빛 (0~1, 1 넘으면 가득 찬 맥동 값 그대로)</summary>
        public void SetState(float glow, float gauge)
        {
            mpb ??= new MaterialPropertyBlock();
            foreach (var r in new[] { plateR, trimR })
            {
                if (!r) continue;
                r.GetPropertyBlock(mpb); mpb.SetFloat(GlowId, glow); r.SetPropertyBlock(mpb);
            }
            if (gemR) { gemR.GetPropertyBlock(mpb); mpb.SetFloat(GaugeId, gauge); gemR.SetPropertyBlock(mpb); }
        }

        /// <summary>광채 세기. 0 끔 · 0.15 걸고만 있을 때 · 0.45 손을 댐 · 1 기도 가득 · 1 넘으면(1.5까지) 맥동 꼭대기·흡수 번쩍.
        /// 세질수록 진해지고(_Fade) 넓어지고(_Grow 0.6 → 1배, 구운 반지름이 가득 때 모양) 밝아지고(_Gain), 0.6부터 안쪽이 크림으로 하얘진다
        /// 빛살은 광채와 같은 _Grow·_Gain(뿌리가 광채 테두리를 따라감)에 진하기만 따로: 0.25까지 0(걸기 땐 없음) → 손 댐 0.27 · 기도 0.6 · 가득 1 (× rayGain)</summary>
        public void SetRadiance(float level)
        {
            radiance = level;
            Apply();
        }

        /// <summary>6차 궁 반 감싸기 표시. covered: 칸 18개 덮임 0~1 (WrapBins, 위에서 시계 방향 20도씩, 판정 값 그대로 — 한 번 덮인 칸은 판정이 풀 때까지 1로 두기.
        /// 손이 그 자리를 가리고 있어서 지나간 뒤에야 보인다). ring: 판정 고리 보이기 0~1 (0이면 고리 없음). 둘 다 0이면 5차 그림 그대로</summary>
        public void SetWrap(IReadOnlyList<float> covered, float ring)
        {
            wrapAny = false;
            for (int i = 0; i < WrapBins; i++)
            {
                wrapBins[i] = covered != null && i < covered.Count ? Mathf.Clamp01(covered[i]) : 0f;
                wrapAny |= wrapBins[i] > 0.001f;
            }
            ringAlpha = Mathf.Clamp01(ring);
            Apply();
        }

        void Apply()
        {
            float level = radiance;
            if (!haloR) return;
            bool on = level > 0.005f;
            bool wrap = wrapAny || ringAlpha > 0.001f;
            float rayFade = Mathf.Clamp01((level - 0.25f) / 0.75f) * rayGain;
            bool leakOn = on && leakGain > 0.001f;   // 틈새 빛은 빛살 판에 그려서 빛살 진하기(0.25 밑, rayGain 0)와 따로 켠다
            bool rayOn = raysR && ((on && rayFade > 0.005f) || wrap || leakOn);   // 고리·흰빛은 빛살 진하기와 따로 켠다
            if (haloR.enabled != on) haloR.enabled = on;
            if (raysR && raysR.enabled != rayOn) raysR.enabled = rayOn;
            bool maskOn = on || rayOn;
            foreach (var m in maskR) if (m && m.enabled != maskOn) m.enabled = maskOn;
            if (!maskOn) return;
            float k = Mathf.Clamp01(level), over = Mathf.Clamp(level - 1f, 0f, 0.5f);
            float grow = (Mathf.Lerp(0.6f, 1f, k) + over * 0.4f) * haloSize;
            float gain = (Mathf.Lerp(0.7f, 1.3f, k) + over * 0.6f) * haloGain;
            if (on)
            {
                mpb ??= new MaterialPropertyBlock();
                haloR.GetPropertyBlock(mpb);
                mpb.SetFloat(FadeId, Mathf.Clamp01(level * 1.5f));
                mpb.SetFloat(GrowId, grow);
                mpb.SetFloat(GainId, gain);
                mpb.SetFloat(CreamId, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 1f, level)) * 0.3f);   // 4차 "더 노랗게": 0.7 → 0.3
                SetWrapProps(mpb);
                mpb.SetFloat(ArmShadowId, Mathf.Clamp01(armShadow));
                mpb.SetVector(ArmRoundId, armShadowRound.y > armShadowRound.x ? new Vector4(armShadowRound.x * 0.01f, armShadowRound.y * 0.01f, 0f, 0f) : Vector4.zero);
                haloR.SetPropertyBlock(mpb);
            }
            if (!rayOn) return;
            rayMpb ??= new MaterialPropertyBlock();
            raysR.GetPropertyBlock(rayMpb);
            rayMpb.SetFloat(FadeId, on ? rayFade : 0f);
            rayMpb.SetFloat(GrowId, grow);
            rayMpb.SetFloat(GainId, gain);
            SetWrapProps(rayMpb);
            rayMpb.SetFloat(RingAlphaId, ringAlpha);
            rayMpb.SetFloat(RingRId, WrapRingR);
            // 틈새 빛: 구멍 빛은 걸기(0.15)부터 은은히, 빛줄기는 빛살처럼 0.25부터 (맥동·번쩍 때 더)
            rayMpb.SetFloat(LeakCoreId, leakOn ? Mathf.Clamp01(level * 1.5f) * leakGain : 0f);
            rayMpb.SetFloat(LeakBeamId, leakOn ? (Mathf.Clamp01((level - 0.25f) / 0.75f) + over * 0.6f) * leakGain : 0f);
            raysR.SetPropertyBlock(rayMpb);
        }

        void SetWrapProps(MaterialPropertyBlock b)
        {
            b.SetFloatArray(WrapBinsId, wrapBins);
            b.SetFloat(WrapOnId, wrapAny ? 1f : 0f);
            b.SetFloat(WrapCYId, HaloCY * 0.01f);
            b.SetFloat(WrapGrowId, Mathf.Clamp(wrapHaloGrow, 0f, WrapHaloGrowMax));   // 광채만 쓴다 (빛살은 그대로)
        }

        static MeshRenderer Bare(MeshRenderer r)
        {
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            return r;
        }

        /// <summary>화면을 보는 빛 판 메시: 판마다 사각형 한 장(정점 4개가 같은 자리, uv0 = (꼭짓점 x, 꼭짓점 y, 반지름 m, 진하기)), 셰이더(PendantHalo)가 눈 공간에서 펼친다. 창 광채와 같은 꼴</summary>
        public static Mesh BuildDiscMesh(IList<Vector4> discs, string name)
        {
            var verts = new List<Vector3>(); var uvs = new List<Vector4>(); var tris = new List<int>();
            Vector2 lo = new Vector2(1e9f, 1e9f), hi = new Vector2(-1e9f, -1e9f);
            float maxR = 0f;
            foreach (var p in discs)
            {
                int v = verts.Count;
                for (int k = 0; k < 4; k++)
                {
                    verts.Add(new Vector3(p.x, p.y, 0f) * 0.01f);
                    uvs.Add(new Vector4(k == 0 || k == 3 ? -1f : 1f, k < 2 ? -1f : 1f, p.z * 0.01f, p.w));
                }
                tris.Add(v); tris.Add(v + 2); tris.Add(v + 1);
                tris.Add(v); tris.Add(v + 3); tris.Add(v + 2);
                lo = Vector2.Min(lo, new Vector2(p.x, p.y)); hi = Vector2.Max(hi, new Vector2(p.x, p.y));
                maxR = Mathf.Max(maxR, p.z);
            }
            var m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            // 정점이 다 판 가운데 면이라 경계를 펼칠 반지름만큼 키워 둔다 (안 그러면 화면 끝에서 잘려 사라짐)
            float pad = maxR * HaloMaxGrow * 2f;
            m.bounds = new Bounds(new Vector3((lo.x + hi.x) * 0.5f, (lo.y + hi.y) * 0.5f, 0f) * 0.01f, new Vector3(hi.x - lo.x + pad, hi.y - lo.y + pad, pad) * 0.01f);
            return m;
        }

        MeshRenderer Child(string name, Mesh mesh, Material mat)
        {
            var t = transform.Find(name);
            if (!t) { t = new GameObject(name).transform; t.SetParent(transform, false); }
            var f = t.GetComponent<MeshFilter>(); if (!f) f = t.gameObject.AddComponent<MeshFilter>();
            var r = t.GetComponent<MeshRenderer>(); if (!r) r = t.gameObject.AddComponent<MeshRenderer>();
            f.sharedMesh = mesh;
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // 9cm 장신구라 그림자는 안 씀
            r.receiveShadows = true;
            return r;
        }

        public static Vector2 FaceUV(float xCm, float yCm) => new Vector2((xCm - TexX0) / TexSpan, (yCm - TexY0) / TexSpan);

        // ── 메시 쌓기 도우미 (cm로 받아 m로 넣는다) ──
        public class Builder
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector4> t = new List<Vector4>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> tri = new List<int>();

            public int Vert(Vector3 cm, Vector3 normal, Vector2 uv0, Vector4 tangent)
            {
                v.Add(cm * 0.01f); n.Add(normal.normalized); uv.Add(uv0); t.Add(tangent);
                return v.Count - 1;
            }

            public int Vert(Vector3 cm, Vector3 normal, Vector2 uv0)
            {
                Vector3 nn = normal.normalized;
                Vector3 tg = Vector3.Cross(nn, Mathf.Abs(nn.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                return Vert(cm, nn, uv0, new Vector4(tg.x, tg.y, tg.z, 1f));
            }

            // 바라봐야 할 방향(want)과 반대로 감겼으면 뒤집는다 (Unity 앞면 = cross(b-a, c-a) 쪽)
            public void Tri(int a, int b, int c, Vector3 want)
            {
                Vector3 f = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
                if (Vector3.Dot(f, want) < 0f) { int s = b; b = c; c = s; }
                tri.Add(a); tri.Add(b); tri.Add(c);
            }

            public Mesh Make(string name)
            {
                var m = new Mesh { name = name };
                if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(v); m.SetNormals(n); m.SetTangents(t); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        // 받침 + 끈 고리 + 이음 목 (모두 민 광택 금속)
        static Mesh BuildTrim()
        {
            var b = new Builder();
            // 1) 보석 받침: 안쪽 벽 → 둥근 윗면(반원) → 바깥 벽. 단면은 (r, z)
            var prof = new List<Vector2> { new Vector2(CollarIn, FrontZ - 0.02f) };
            float rc = (CollarOut - CollarIn) * 0.5f, cr = (CollarIn + CollarOut) * 0.5f, cz = CollarTop - rc;
            for (int i = 0; i <= 10; i++)
            {
                float a = Mathf.PI - Mathf.PI * i / 10f;   // 안쪽(180도) → 위(90도) → 바깥(0도)
                prof.Add(new Vector2(cr + Mathf.Cos(a) * rc, cz + Mathf.Sin(a) * rc));
            }
            prof.Add(new Vector2(CollarOut, FrontZ - 0.02f));
            LatheZ(b, prof, 72);
            var profBack = new List<Vector2>();   // 뒷면 받침: z 거울 + 순서 뒤집기 (그래야 단면 왼쪽이 계속 겉)
            for (int q = prof.Count - 1; q >= 0; q--) profBack.Add(new Vector2(prof[q].x, -prof[q].y));
            LatheZ(b, profBack, 72);

            // 2) 끈 고리: YZ 평면 타원을 따라 띠(폭 = X, 두께 = 지름 방향)를 휘감는다. 위가 넓고 아래가 좁다
            float cy = (BailLowY + BailHighY) * 0.5f, ay = (BailHighY - BailLowY) * 0.5f, az = BailHalfZ;
            const int seg = 64, sec = 16;
            var ring = new int[seg + 1, sec + 1];
            for (int i = 0; i <= seg; i++)
            {
                float u = i * Mathf.PI * 2f / seg;
                Vector3 c = new Vector3(0f, cy + Mathf.Sin(u) * ay, Mathf.Cos(u) * az);           // u=0: 앞 가운데
                Vector3 tan = new Vector3(0f, Mathf.Cos(u) * ay, -Mathf.Sin(u) * az).normalized;
                Vector3 radial = Vector3.Cross(Vector3.right, tan).normalized;                     // 타원 바깥쪽
                if (Vector3.Dot(radial, c - new Vector3(0f, cy, 0f)) < 0f) radial = -radial;
                float k = Mathf.InverseLerp(BailLowY, BailHighY, c.y);
                float hw = Mathf.Lerp(BailHalfWLow, BailHalfWHigh, k);
                for (int j = 0; j <= sec; j++)
                {
                    // 둥근 모서리 납작 단면: 초타원 (x = hw cos^0.3, r = t/2 sin^0.3)
                    float a = j * Mathf.PI * 2f / sec;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    float px = hw * Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), 0.45f);
                    float pr = BailThick * 0.5f * Mathf.Sign(sa) * Mathf.Pow(Mathf.Abs(sa), 0.6f);   // 사진: 앞이 둥글게 부푼 띠
                    Vector3 pos = c + Vector3.right * px + radial * pr;
                    Vector3 nrm = (Vector3.right * (ca / Mathf.Max(hw, 1e-3f)) + radial * (sa / (BailThick * 0.5f))).normalized;
                    ring[i, j] = b.Vert(pos, nrm, PlainUV);
                }
            }
            for (int i = 0; i < seg; i++)
                for (int j = 0; j < sec; j++)
                {
                    int a0 = ring[i, j], a1 = ring[i + 1, j], a2 = ring[i + 1, j + 1], a3 = ring[i, j + 1];
                    Vector3 want = b.n[a0] + b.n[a2];
                    b.Tri(a0, a1, a2, want); b.Tri(a0, a2, a3, want);
                }

            // 3) 이음 목: 위 팔 끝에서 끈 고리 아래까지 짧은 둥근 기둥 (Y축 돌림)
            var neck = new List<Vector2> { new Vector2(0f, Top - 0.10f), new Vector2(0.14f, Top - 0.10f), new Vector2(0.14f, Top + 0.02f), new Vector2(0.11f, Top + 0.10f), new Vector2(0.10f, BailLowY + 0.06f), new Vector2(0f, BailLowY + 0.06f) };
            LatheY(b, neck, 32, 0.85f);
            return b.Make("HealerPendant_Trim");
        }

        // 단면(r, z)을 Z축으로 돌린다. 단면 순서 진행 방향 왼쪽(-dz, dr)이 겉. 단면 점마다 이웃 마디 노멀 평균(매끈)
        static void LatheZ(Builder b, List<Vector2> prof, int seg)
        {
            int np = prof.Count;
            var pn = new Vector2[np];
            for (int s = 0; s < np; s++)
            {
                Vector2 dA = s > 0 ? prof[s] - prof[s - 1] : prof[1] - prof[0];
                Vector2 dB = s < np - 1 ? prof[s + 1] - prof[s] : dA;
                Vector2 nA = new Vector2(-dA.y, dA.x).normalized, nB = new Vector2(-dB.y, dB.x).normalized;
                pn[s] = (s == 0 || s == np - 1) ? (s == 0 ? nB : nA) : (nA + nB).normalized;
            }
            var id = new int[seg + 1, np];
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                Vector3 r0 = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                for (int s = 0; s < np; s++)
                    id[i, s] = b.Vert(r0 * prof[s].x + Vector3.forward * prof[s].y, r0 * pn[s].x + Vector3.forward * pn[s].y, PlainUV);
            }
            for (int i = 0; i < seg; i++)
                for (int s = 0; s < np - 1; s++)
                {
                    int a0 = id[i, s], a1 = id[i + 1, s], a2 = id[i + 1, s + 1], a3 = id[i, s + 1];
                    Vector3 want = b.n[a0] + b.n[a2];
                    b.Tri(a0, a1, a2, want); b.Tri(a0, a2, a3, want);
                }
        }

        // 단면(r, y)을 Y축으로 돌린다 (zScale로 앞뒤를 조금 납작하게)
        static void LatheY(Builder b, List<Vector2> prof, int seg, float zScale)
        {
            int np = prof.Count;
            var id = new int[seg + 1, np];
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                Vector3 r0 = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a) * zScale);
                for (int s = 0; s < np; s++)
                {
                    Vector2 d = (s < np - 1 ? prof[s + 1] : prof[s]) - (s > 0 ? prof[s - 1] : prof[s]);
                    Vector2 n2 = new Vector2(d.y, -d.x).normalized;   // (r, y) 겉쪽
                    Vector3 nrm = new Vector3(Mathf.Cos(a) * n2.x, n2.y, Mathf.Sin(a) / Mathf.Max(zScale, 0.1f) * n2.x);
                    id[i, s] = b.Vert(new Vector3(r0.x * prof[s].x, prof[s].y, r0.z * prof[s].x), nrm, PlainUV);
                }
            }
            for (int i = 0; i < seg; i++)
                for (int s = 0; s < np - 1; s++)
                {
                    int a0 = id[i, s], a1 = id[i + 1, s], a2 = id[i + 1, s + 1], a3 = id[i, s + 1];
                    Vector3 want = b.n[a0] + b.n[a2];
                    if (want.sqrMagnitude < 1e-6f) want = b.v[a0] - new Vector3(0f, b.v[a0].y, 0f);
                    b.Tri(a0, a1, a2, want); b.Tri(a0, a2, a3, want);
                }
        }

        // 보석: 라운드 브릴리언트 비슷하게. 테이블 8각, 별 면 8, 연 면 8(둘로 쪼갬), 위 거들 면 16, 거들 띠 32, 아래 주 면 + 아래 거들 면
        static Mesh BuildGem()
        {
            var b = new Builder();
            Vector3 mid = new Vector3(0f, 0f, GemGirdleZ);
            float starR = GemTableR + (GemGirdleR - GemTableR) * 0.45f, starZ = GemTableZ - (GemTableZ - GemGirdleZ) * 0.42f;
            Vector3 Pol(float r, float deg, float z) { float a = deg * Mathf.Deg2Rad; return new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, z); }
            Vector3 T(int k) => Pol(GemTableR, 22.5f + 45f * k, GemTableZ);
            Vector3 Mk(int k) => Pol(starR, 45f * k, starZ);
            float gz0 = GemGirdleZ, gz1 = GemGirdleZ - 0.02f;
            Vector3 G(int j, float z) => Pol(GemGirdleR, 11.25f * j, z);
            Vector3 culet = new Vector3(0f, 0f, GemCuletZ);
            float sg = 1f;   // 1 = 앞면 보석, -1 = 뒷면 보석 (z 거울)
            void Facet(Vector3 a, Vector3 c, Vector3 d)
            {
                if (sg < 0f) { a.z = -a.z; c.z = -c.z; d.z = -d.z; }
                Vector3 nrm = Vector3.Cross(c - a, d - a).normalized;
                if (Vector3.Dot(nrm, (a + c + d) / 3f - mid * sg) < 0f) nrm = -nrm;
                int i0 = b.Vert(a, nrm, PlainUV), i1 = b.Vert(c, nrm, PlainUV), i2 = b.Vert(d, nrm, PlainUV);
                b.Tri(i0, i1, i2, nrm);
            }
            Vector3 tc = new Vector3(0f, 0f, GemTableZ);
            for (int side = 0; side < 2; side++)   // 12/7 "앞뒷면 통일하자": 뒷면에도 같은 보석
            {
            sg = side == 0 ? 1f : -1f;
            for (int k = 0; k < 8; k++)
            {
                Facet(tc, T(k), T(k + 1));                                   // 테이블
                Facet(T(k - 1 + 8), Mk(k), T(k));                            // 별 면 (T(k-1), 별 꼭짓점 k, T(k))
                // 연 면: T(k), 별 Mk(k), 거들 4k(=45k도), 별 Mk(k+1) 사이 → 이 둘이 테이블 꼭짓점 아래 연 면
                Facet(T(k), Mk(k), G(4 * k + 2, gz0));
                Facet(T(k), G(4 * k + 2, gz0), Mk(k + 1));
                // 위 거들 면: 별 꼭짓점 Mk(k) 둘레 거들 4k-2 ~ 4k+2
                Facet(Mk(k), G(4 * k, gz0), G(4 * k + 1, gz0));
                Facet(Mk(k), G(4 * k + 1, gz0), G(4 * k + 2, gz0));
                Facet(Mk(k), G(4 * k - 1 + 32, gz0), G(4 * k, gz0));
                Facet(Mk(k), G(4 * k - 2 + 32, gz0), G(4 * k - 1 + 32, gz0));
            }
            for (int j = 0; j < 32; j++)
            {
                Facet(G(j, gz0), G(j + 1, gz0), G(j + 1, gz1));
                Facet(G(j, gz0), G(j + 1, gz1), G(j, gz1));
            }
            // 아래: 주 면 8 + 아래 거들 면 16 (반쯤 깊이 꼭짓점)
            float pz = gz1 - (gz1 - GemCuletZ) * 0.55f, pr = GemGirdleR * 0.42f;
            for (int k = 0; k < 8; k++)
            {
                Vector3 p0 = Pol(pr, 45f * k, pz), p1 = Pol(pr, 45f * (k + 1), pz);
                Facet(G(4 * k, gz1), G(4 * k + 1, gz1), p0);
                Facet(G(4 * k + 1, gz1), G(4 * k + 2, gz1), Pol(pr * 0.98f, 45f * k + 22.5f, pz));
                Facet(G(4 * k + 2, gz1), G(4 * k + 3, gz1), Pol(pr * 0.98f, 45f * k + 22.5f, pz));
                Facet(G(4 * k + 3, gz1), G(4 * k + 4, gz1), p1);
                Facet(p0, G(4 * k + 1, gz1), Pol(pr * 0.98f, 45f * k + 22.5f, pz));
                Facet(Pol(pr * 0.98f, 45f * k + 22.5f, pz), G(4 * k + 3, gz1), p1);
                Facet(p0, Pol(pr * 0.98f, 45f * k + 22.5f, pz), culet);
                Facet(Pol(pr * 0.98f, 45f * k + 22.5f, pz), p1, culet);
            }
            }
            return b.Make("HealerPendant_Gem");
        }

        /// <summary>끈 두 끝 (이 물체 기준 m). 끈 고리 위 안쪽을 가로로 지나 양 끝으로 휘어 간다</summary>
        public void SetCord(Vector3 leftEnd, Vector3 rightEnd)
        {
            cordLeftEnd = leftEnd; cordRightEnd = rightEnd;
            if (!cordMesh) return;
            float yc = (BailHighY - BailThick - CordR - 0.005f) * 0.01f;
            Vector3 mid = new Vector3(0f, yc, 0f);
            var pts = new List<Vector3>();
            void Half(Vector3 end, float sx, bool reverse)
            {
                Vector3 p1 = mid + new Vector3(sx * 0.016f, 0.001f, 0f);
                Vector3 toEnd = end - mid;
                Vector3 p2 = end - new Vector3(toEnd.x * 0.25f, toEnd.y * 0.45f, toEnd.z * 0.45f);
                var h = new List<Vector3>();
                const int n = 40;
                for (int i = 0; i <= n; i++)
                {
                    float t = i / (float)n, u = 1f - t;
                    h.Add(u * u * u * mid + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * end);
                }
                if (reverse) h.Reverse();
                if (pts.Count > 0) h.RemoveAt(0);
                pts.AddRange(h);
            }
            Half(leftEnd, -1f, true);
            Half(rightEnd, 1f, false);
            Tube(cordMesh, pts, CordR * 0.01f, CordT * 0.01f, 12);
        }

        // 꺾은선을 따라 납작한 관 (평행 이동 틀, 단면 타원: 반폭 rw, 반두께 rt). uv.x = 길이(cm), uv.y = 둘레 0~1
        static void Tube(Mesh m, List<Vector3> pts, float rw, float rt, int sides)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            Vector3 prevT = (pts[1] - pts[0]).normalized;
            Vector3 nrm = Vector3.Cross(prevT, Vector3.forward);
            if (nrm.sqrMagnitude < 1e-6f) nrm = Vector3.Cross(prevT, Vector3.up);
            nrm.Normalize();
            float len = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector3 tg = (pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized;
                nrm = Vector3.ProjectOnPlane(nrm, tg).normalized;
                Vector3 bin = Vector3.Cross(tg, nrm);
                if (i > 0) len += Vector3.Distance(pts[i], pts[i - 1]) * 100f;
                for (int s = 0; s <= sides; s++)
                {
                    float a = s * Mathf.PI * 2f / sides;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    v.Add(pts[i] + nrm * (ca * rw) + bin * (sa * rt)); n.Add((nrm * (ca / rw) + bin * (sa / rt)).normalized); uv.Add(new Vector2(len, s / (float)sides));
                }
            }
            int w = sides + 1;
            for (int i = 0; i < pts.Count - 1; i++)
                for (int s = 0; s < sides; s++)
                {
                    int a0 = i * w + s, a1 = a0 + 1, b0 = a0 + w, b1 = b0 + 1;
                    tri.Add(a0); tri.Add(b0); tri.Add(a1);
                    tri.Add(a1); tri.Add(b0); tri.Add(b1);
                }
            m.Clear();
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateTangents();
            m.RecalculateBounds();
        }
    }
}
