using UnityEngine;

namespace BladeTrail.Healer
{
    // 38차 3회: 창 쥐는 방향 (HealerConfig.spearGrip)
    public enum SpearGrip { Front, Thumb, Pinky }

    // 힐러 수치는 전부 여기서 바꾼다. 값은 설계서(12/4) 시작값 + 12/5 변경분.
    // 궁(천상의 문)은 설계 확정 전이라 아직 없다.
    [CreateAssetMenu(menuName = "BladeTrail/Healer Config", fileName = "HealerConfig")]
    public class HealerConfig : ScriptableObject
    {
        [Header("손")]
        [Tooltip("켜면 오른손이 빛손 시작 손. 왼손잡이면 끈다")]
        public bool rightHanded = true;
        [Tooltip("반대손이 빛을 나눠 받을 수 있는 거리(m): 반대손과 빛 구슬 사이")]
        public float shareRadius = 0.16f;
        [Tooltip("빛손을 펜던트 이만큼 안에서 놓으면 검기 대신 흡수(m)")]
        public float absorbRadius = 0.12f;
        [Tooltip("빛 구슬 오브젝트의 물리 레이어 (반대손 Hover 판정용)")]
        public int orbLayer = 0;

        [Header("빛 모으기")]
        // 그립 눌림 기준값은 리그의 Select 입력(XRI) 설정을 그대로 따른다
        // 12/7 37차 기획 ".2, 2, 4 해줄래?": 0.3 / 1 / 2초 → 0.2 / 2 / 4초 (HealerConfig.asset도 같은 값. 단계마다 검기·창 피해가 달라 밸런스도 바뀜)
        public float stage1 = 0.2f;
        public float stage2 = 2.0f;
        public float stage3 = 4.0f;
        [Tooltip("단계 0~3 빛 지름(m)")]
        public float[] stageDiameter = { 0.03f, 0.06f, 0.10f, 0.15f };
        [Tooltip("단계 0~3 Point Light 범위(m)")]
        public float[] stageLightRange = { 0.5f, 0.8f, 1.1f, 1.5f };
        [Tooltip("단계 진입 진동 세기 (0은 사용 안 함)")]
        public float[] stageHapticAmp = { 0f, 0.2f, 0.35f, 0.5f };
        public float[] stageHapticTime = { 0f, 0.05f, 0.05f, 0.08f };
        [Tooltip("3단계 유지 중 진동 세기")]
        public float stage3HoldHaptic = 0.08f;

        [Header("맞는 대상")]
        [Tooltip("검기·창이 부딪히는 레이어. Enemy + Environment만 넣는 걸 권장")]
        public LayerMask hitMask = ~0;

        [Header("빛의 검기")]
        public float velocityWindow = 0.08f;
        public float slashMinSpeed = 1.2f;
        public float[] slashDamage = { 0f, 10f, 20f, 35f };
        public float[] slashScale = { 0f, 1.0f, 1.5f, 2.2f };
        [Tooltip("12/8부터 즉발 빔이라 안 쓴다 (예전 초승달 투사체 속도, m/s)")]
        public float[] slashSpeed = { 0f, 14f, 14f, 16f };
        public float[] slashRange = { 0f, 15f, 15f, 20f };
        [Tooltip("단계별 관통 (설계서: 3단계만)")]
        public bool[] slashPierce = { false, false, false, true };
        [Tooltip("검기 판정 반지름(m), 배율 1 기준")]
        public float slashRadius = 0.25f;
        public float slashAimAngle = 15f;
        public float slashAimRange = 20f;
        // 12/8 기획 "우리 검기있잖아? 그거 평타인데 즉발로 해야겠어. 빔 느낌": 놓는 순간 판정을 끝내고 손에서 끝점까지 빛줄기를 잠깐 그린다
        [Tooltip("즉발 빔: 빛줄기가 보이는 시간(초)")]
        public float slashBeamTime = 0.2f;
        // 첫 촬영 0.05m → 기획 "너무 얇아. 지금 레이저가" → 0.18m → 기획 "더 굵게" → 0.3m (1단계 30cm·2단계 45cm·3단계 66cm)
        [Tooltip("즉발 빔: 빛줄기 폭(m), 배율 1 기준 (단계 배율 slashScale을 곱한다)")]
        public float slashBeamWidth = 0.3f;

        [Header("빛의 창 (내려 긋기 → 던지기)")]
        public int spearMinStage = 2;
        [Tooltip("그립을 쥔 채 곧게 내려야 하는 거리(m)")]
        public float spearDrawDistance = 0.3f;
        [Tooltip("이보다 빠르면 휘두르기로 보고 창 판정을 버린다(m/s)")]
        public float spearMaxSpeed = 1.0f;
        [Tooltip("내린 거리 대비 옆으로 벗어나도 되는 비율")]
        public float spearLateralRatio = 0.35f;
        [Tooltip("단계별 창 피해 (2단계, 3단계 사용)")]
        public float[] spearDamage = { 0f, 0f, 30f, 50f };
        [Tooltip("던질 때 손 속도 배율")]
        public float spearThrowScale = 1.5f;
        [Tooltip("이보다 느리게 놓으면 던진 게 아니라 흩어진다(m/s)")]
        public float spearMinThrowSpeed = 1.5f;
        [Tooltip("던진 방향에서 이 각도 안의 적 쪽으로 살짝 꺾는다")]
        public float spearAimAngle = 20f;
        public float spearAimRange = 25f;
        [Tooltip("던진 뒤 이 시간 안에 안 맞으면 사라진다")]
        public float spearLifetime = 3f;
        [Tooltip("창 길이(m)")]
        public float spearLength = 1.2f;
        [Tooltip("12/7 38차 기획 \"창은 만들어지고 나면 공중에 조금씩 둥실거리면서 떠 있어야 돼. 우리가 직접 잡고 할 수 있게\": 켜면 내려 그은 자리에 창이 세로로(끝이 위) 떠 있고, 그립을 놓았다가 창에 대고 다시 쥐어 잡는다. 끄면 예전처럼 긋자마자 손에 쥐어짐")]
        public bool spearFloat = true;
        [Tooltip("떠 있는 창이 위아래로 둥실거리는 폭(m, 한쪽)")]
        public float spearFloatBob = 0.02f;
        [Tooltip("떠 있는 창이 한 번 오르내리는 시간(초)")]
        public float spearFloatPeriod = 2.4f;
        [Tooltip("떠 있는 창을 이 시간 안에 안 잡으면 사라진다(초)")]
        public float spearFloatTime = 10f;
        [Tooltip("12/7 38차 3회 기획 \"창을 아래로 가게 잡는 게 제일 던지기 이상적인 자세긴 한데 보기 이쁜 건 반대\": 창 쥐는 방향. Front = 예전 그대로(창끝이 잡는 자리 앞 = 손가락 방향, 주먹 마디를 뚫고 나옴), Thumb = 창끝이 엄지 쪽(주먹을 세우면 위로), Pinky = 창끝이 새끼손가락 쪽(주먹을 세우면 아래로). 12/7 기획에서 비교 촬영(diag72)을 보고 \"새끼 쪽으로 해\" → Pinky")]
        public SpearGrip spearGrip = SpearGrip.Pinky;
        [Tooltip("오른손 기준 손(잡는 자리) 좌표에서 새끼손가락 → 엄지 방향 (왼손은 x를 뒤집어 쓴다). 38차 3회 전사 손 모델(Hand_R)을 재서 넣음: 새끼→검지 마디 줄 (-0.99, 0.05, 0.10). 전사 리그(TrailXR)는 이 모델을 컨트롤러(장치 포즈) 아래 회전 없이 붙인다. 헤드셋에서 확인 전")]
        public Vector3 handThumbAxis = new Vector3(-1f, 0f, 0f);
        [Tooltip("Thumb·Pinky로 쥘 때 창 축이 지나는 자리(오른손 기준 손 좌표, m). 전사 손 모델을 쥐었을 때 주먹 구멍 가운데쯤 (마디 줄에서 손바닥 쪽 2.5cm). Front는 안 씀")]
        public Vector3 spearGripOffset = new Vector3(0f, -0.025f, 0f);

        // 손 모델이 잡는 자리(컨트롤러)에서 돌아가 있는 만큼 (오른손이면 true). 본게임에서 팀 장갑이 컨트롤러 조준 방향으로 돌아가 있어서 HealerInGame이 채운다.
        // 비어 있으면 안 돌린다 (Test_Healer: 손 모델과 잡는 자리가 같은 방향). 아래 창·펜던트 쥐는 자세는 손 모델 좌표라 이만큼 돌려서 쓴다
        public static System.Func<bool, Quaternion> HandModelTurn;
        static Quaternion ModelTurn(bool isRight) => HandModelTurn != null ? HandModelTurn(isRight) : Quaternion.identity;

        // 창이 손(잡는 자리) 기준으로 놓이는 자세. Front면 예전 그대로(회전·위치 없음)
        public Quaternion SpearGripRotation(bool isRight)
        {
            if (spearGrip == SpearGrip.Front) return Quaternion.identity;
            return ModelTurn(isRight) * SpearGripInModel(isRight);
        }

        Quaternion SpearGripInModel(bool isRight)
        {
            Vector3 thumb = handThumbAxis.sqrMagnitude > 1e-6f ? handThumbAxis.normalized : Vector3.left;
            if (!isRight) thumb.x = -thumb.x;
            Vector3 tip = spearGrip == SpearGrip.Thumb ? thumb : -thumb;
            Vector3 up = Mathf.Abs(Vector3.Dot(tip, Vector3.forward)) < 0.9f ? Vector3.forward : Vector3.up;   // 날개 방향 (✦라 거의 상관없음)
            return Quaternion.LookRotation(tip, up);
        }

        public Vector3 SpearGripPosition(bool isRight)
        {
            if (spearGrip == SpearGrip.Front) return Vector3.zero;
            var o = spearGripOffset;
            if (!isRight) o.x = -o.x;
            return ModelTurn(isRight) * o;
        }

        [Header("성호 (주손 빛으로 이마→가슴→왼어깨→오른어깨)")]
        [Tooltip("머리 기준 위치(x 오른쪽, y 위, z 앞, m). 순서대로")]
        public Vector3[] crossPoints =
        {
            new Vector3(0f, 0.05f, 0.08f),     // 이마
            new Vector3(0f, -0.30f, 0.12f),    // 가슴
            new Vector3(-0.17f, -0.22f, 0.05f),// 왼어깨
            new Vector3(0.17f, -0.22f, 0.05f), // 오른어깨
        };
        public float[] crossRadii = { 0.09f, 0.10f, 0.09f, 0.09f };
        public int crossMinStage = 1;
        public float crossStepTimeout = 1.2f;
        [Tooltip("12/10 기획 \"성호 그리는 거 좀 판정 좋게\": 점 반지름(crossRadii)에 곱하는 배수. 1.5면 9~10cm가 13.5~15cm")]
        public float crossRadiusMul = 1.5f;
        [Tooltip("점보다 앞쪽(몸에서 먼 쪽)으로 이만큼(m) 떨어져 그어도 닿은 것으로 친다. 헤드셋·몸에 컨트롤러를 안 대고 앞에서 그어도 되게")]
        public float crossDepthSlack = 0.15f;
        [Tooltip("점 사이 제한 시간(crossStepTimeout)에 곱하는 배수. 1.7이면 1.2초가 약 2초")]
        public float crossTimeoutMul = 1.7f;
        [Tooltip("켜면 순서를 건너뛴 점에 닿았을 때 처음으로 돌아간다 (예전 규칙). 끄면 건너뛴 점은 무시하고 다음 차례 점만 본다")]
        public bool crossStrictOrder = false;
        [Tooltip("12/10 기획 \"빛손상태일때 은근 슬쩍 성호 지점들 조금씩 빛나게\": 빛손(성호를 그을 수 있는 상태)일 때 네 점 자리에 옅은 빛 점을 띄운다")]
        public bool crossHint = true;
        [Tooltip("12/10 기획 \"성호 그리는 위치 너무 낮은 거 아니냐\": 가슴·어깨 점(머리보다 낮은 점)을 이만큼(m) 올린다. 0.07이면 가슴 -30 → -23cm, 어깨 -22 → -15cm")]
        public float crossLowerRaise = 0.07f;
        [Tooltip("빛 점을 판정 점보다 앞으로 띄우는 거리(m). 얼굴·몸에 묻히지 않게. crossDepthSlack 안이어야 그 자리가 판정에 들어간다")]
        public float crossHintAhead = 0.12f;
        [Tooltip("빛 점 지름(m)")]
        public float crossHintSize = 0.04f;
        [Tooltip("빛 점 세기 (0~1). 다음에 그을 점은 crossHintNext배")]
        public float crossHintAlpha = 0.16f;
        public float crossHintNext = 1.8f;

        [Header("기도와 힐")]
        public float prayerWindow = 5f;
        public float prayerHold = 1f;
        public float healAmount = 35f;
        public float healCooldown = 12f;

        [Header("새끼손가락 가드")]
        [Tooltip("두 PinkyEdge 사이 거리가 이 안이면 가드(m)")]
        public float guardTouchDistance = 0.08f;
        [Tooltip("가드 풀림 거리 = 닿음 거리 × 이 값 (경계에서 깜빡임 방지)")]
        public float guardReleaseFactor = 1.6f;
        [Tooltip("PinkyEdge를 안 넣었을 때 손 기준 추정 위치(로컬, m)")]
        public Vector3 pinkyLocalOffset = new Vector3(0f, -0.06f, 0f);
        public float parryWindow = 0.3f;
        public float parryAngle = 45f;
        public float blockAngle = 60f;
        [Tooltip("막기 성공 시 받는 피해 비율 (적이 이 값을 곱해 준다)")]
        public float blockDamageTaken = 0.3f;
        public float guardMaxTime = 3f;
        public float guardCooldown = 1f;
        public float staggerTime = 1.5f;

        [Header("펜던트")]
        [Tooltip("팀 몸통이 없을 때 펜던트 자리: 머리 기준(위아래는 월드, 앞·옆은 머리 수평 방향)")]
        public Vector3 pendantOffset = new Vector3(0f, -0.35f, 0.15f);
        [Tooltip("팀 몸통(TrailRanger)이 있을 때 펜던트 가운데 자리: 몸통 기준(원점 = 몸 위 눈 높이, 앞 = 몸이 향한 쪽, 몸통 크기 따라감). "
               + "몸통 앞면(끈 매듭)은 y -0.24에서 z -0.023, -0.30에서 -0.017, 화살통 끈이 가운데를 y -0.33쯤에서 1.5cm 두께로 지난다. "
               + "가슴에 붙이면(0, -0.27, 0.005) 고개를 75도는 숙여야 보여서 12/9 '더 잘 보이게'로 앞으로 10cm 띄움. 앞으로 띄울수록 덜 숙여도 보인다")]
        public Vector3 pendantChestOffset = new Vector3(0f, -0.34f, 0.09f);
        [Tooltip("몸통 가슴에 걸 때 펜던트 앞면을 위로 젖히는 각도(도, 가운데 기준). 0이면 세로로 서서 1인칭에선 옆면만 보인다")]
        public float pendantChestTilt = 60f;
        public float pendantReturnTime = 0.25f;
        public float pendantHoverGlow = 1.0f;
        public float pendantIdleGlow = 0.3f;
        [Tooltip("12/9 기획 \"십자가 쥐는거 처럼 아랫부분만 손으로 쥐어서 윗 부분이 잘 보이게\": 먼저 쥔 손은 펜던트 아래 팔을 주먹에 끼워 쥐고 십자가가 엄지 쪽으로 선다(앞면은 손목 쪽 = 주먹을 세우면 눈 쪽). "
               + "그 손이 쥐는 동안 다른 손(두 손 기도)과 가슴 소켓은 예전처럼 닿은 자리. 끄면 첫 손도 닿은 자리 (PendantGrab)")]
        public bool pendantGripHold = true;
        [Tooltip("주먹 구멍 가운데(spearGripOffset)에서 엄지 쪽으로 펜던트 가운데(보석)까지 거리(m). 클수록 주먹 위로 더 나온다. 펜던트 아래 팔 끝은 가운데에서 5cm 아래, 고리 아래 끝은 2.2cm 아래. "
               + "전사 손 모델(Grip)은 구멍 가운데에서 엄지 쪽으로 7cm까지 덮는다(엄지가 그 위를 가로지름, 촬영 로그로 잼). 6.5cm면 엄지가 보석·고리 아래 반을 가려서 고리가 엄지 위로 다 나오게 9cm")]
        public float pendantGripLift = 0.09f;
        [Tooltip("엄지 축을 중심으로 펜던트를 돌리는 각도(도, 오른손 기준이고 왼손은 거울). 0 = 앞면이 손목 쪽")]
        public float pendantGripSpin = 0f;
        [Tooltip("펜던트 윗부분을 앞면 쪽으로 기울이는 각도(도, 주먹 구멍 가운데를 축으로). 음수면 뒤로")]
        public float pendantGripLean = 0f;

        // 먼저 쥔 손(잡는 자리) 좌표에서 펜던트 가운데 자리·방향. 오른손으로 정하고 왼손은 x를 뒤집은 거울 (펜던트는 좌우 대칭)
        public void PendantGripPose(bool isRight, out Vector3 position, out Quaternion rotation)
        {
            Vector3 up = handThumbAxis.sqrMagnitude > 1e-6f ? handThumbAxis.normalized : Vector3.left;
            Vector3 face = Vector3.ProjectOnPlane(Vector3.back, up);   // 손목 쪽 (손 모델: 손목→중지 = +Z)
            if (face.sqrMagnitude < 1e-6f) face = Vector3.ProjectOnPlane(Vector3.up, up);
            face = Quaternion.AngleAxis(pendantGripSpin, up) * face.normalized;
            if (Mathf.Abs(pendantGripLean) > 0.01f)
            {
                var tilt = Quaternion.AngleAxis(pendantGripLean, Vector3.Cross(up, face));   // 양수면 위가 앞면 쪽으로
                up = tilt * up;
                face = tilt * face;
            }
            position = spearGripOffset + up * pendantGripLift;
            if (!isRight) { position.x = -position.x; up.x = -up.x; face.x = -face.x; }
            rotation = Quaternion.LookRotation(face, up);
            var turn = ModelTurn(isRight);
            position = turn * position;
            rotation = turn * rotation;
        }

        [Header("게이지 (궁이 정해지면 사용, 지금은 보석 발광만)")]
        public float gaugeOnHit = 5f;
        public float gaugeOnBlock = 5f;
        public float gaugeOnParry = 15f;
        public float gaugeOnKill = 10f;
        public float gaugeMax = 100f;
        [Tooltip("궁 게이지가 차는 배수 (명중·막기·패링에 곱한다). 12/10 기획 \"궁게이지 더 잘차게 한 2배\": 검기 10번이면 가득")]
        public float gaugeGainMul = 2f;

        // 12/9 궁 "천상의 문" (설계 ULT_Healer.md, 계획 ULT_Healer_Plan.md). 값은 설계의 (임시) 시작값. HealerConfig.asset엔 아직 안 저장돼 코드 기본값이 들어간다
        [Header("궁 천상의 문: 반 감싸기")]
        [Tooltip("판정 원 가운데: 펜던트 그림 원점에서 위(펜던트 up)로 이만큼(m). 12/9 촬영에서 가상 장갑끼리 잰 아래 한계 — 헤드셋에서 맞출 값")]
        public float ultWrapRaise = 0.106f;
        [Tooltip("판정 원 반지름(m) = HealerPendantVisual.WrapRingR")]
        public float ultWrapRadius = 0.056f;
        [Tooltip("빛 구슬 자리가 칸 점에서 이만큼 안이면 그 칸이 덮임(m)")]
        public float ultWrapHitRadius = 0.025f;
        [Tooltip("한쪽 반을 맨 위 칸부터 이 시간 안에 다 덮어야 궁 시작(초)")]
        public float ultWrapTime = 2f;
        [Tooltip("게이지 가득일 때 빛손이 판정 원 가운데에서 이만큼 안이면 창 판정을 끈다(m)")]
        public float ultSpearBlockRadius = 0.10f;
        [Tooltip("궁이 시작되면 흰빛이 풀리는 시간(초)")]
        public float ultWhiteReleaseTime = 0.3f;

        [Header("궁 천상의 문: 펜던트 띄우기·막기·시간 제한")]
        [Tooltip("떠 있는 펜던트 자리: 머리에서 수평 앞으로(m)")]
        public float ultFloatForward = 0.35f;
        [Tooltip("떠 있는 펜던트 자리: 눈 아래로(m)")]
        public float ultFloatDown = 0.25f;
        [Tooltip("손에서 빠진 펜던트가 떠 있는 자리까지 가는 시간(초)")]
        public float ultFloatTime = 0.3f;
        [Tooltip("열쇠 구멍 입구: 떠 있는 펜던트에서 앞으로(m)")]
        public float ultKeyholeAhead = 0.1f;
        [Tooltip("궁 시작(Gate)부터 이 시간 안에 문을 못 열면 취소(초)")]
        public float ultTimeout = 10f;
        [Tooltip("열쇠를 돌린(4단계) 뒤 취소되면 돌려주는 게이지")]
        public float ultRefundAfterKey = 50f;
        [Tooltip("취소·끝에서 문·열쇠 구멍·사슬이 흩어지는 시간(초)")]
        public float ultDissolveTime = 0.5f;
        [Tooltip("정면 막기: 열쇠 구멍 앞 수평 방향 ±이 각도(도) 안에서 온 공격은 피해 0")]
        public float ultFrontAngle = 60f;

        [Header("궁 천상의 문: 문과 경첩 (값은 설계의 임시 시작값)")]
        [Tooltip("네 문이 서는 거리 = 문 범위(m). 궁을 시작한 자리에서 잰다. 이 안에 보스가 있으면 문을 보스 쪽에 맞춘다 (12/10 기획 \"내 주위로 4방향을 다 문으로 세우고\")")]
        public float ultRingRadius = 10f;
        [Tooltip("문 아래 변이 땅 위 이만큼(m). 6 → 0: 12/10 기획 \"땅에서 솟게 해야할거같은데?\" (땅 위에 섬)")]
        public float ultGateUp = 0f;
        [Tooltip("문 높이(m). 12/9 기획 \"크게 한 다음 띄워보고\": 12 → 14.4. 12/10 천상의 문 A안(기획 \"a로 해\"): 17.9 = 문틀 트레이서리 아래 끝(문 구멍을 문짝이 채움). 12/10 네 문: 절반 8.95 (큰 문은 보스 전당에서 옆·뒤 문이 벽 밖에 섬)")]
        public float ultGateHeight = 8.95f;
        [Tooltip("문 폭(m). 문짝 하나는 절반. 12/9 기획 \"크게 한 다음 띄워보고\": 8 → 12. 12/10 네 문: 절반 6")]
        public float ultGateWidth = 6f;
        [Tooltip("문이 땅에서 솟는 시간(초). 85%는 천천히 출발해 S자로 솟아 0.3m 넘고(12/10 \"처음을 느리게\") 15%는 내려앉음. 0.8 → 1.2(떨어짐) → 12/10 솟음 1.6 (36m 문틀)")]
        public float ultGateDropTime = 1.6f;
        [Tooltip("문짝 질량")]
        public float ultLeafMass = 50f;
        [Tooltip("문짝 회전 감쇠(Angular Damping)")]
        public float ultLeafAngularDrag = 1.5f;
        [Tooltip("경첩 한계(도). 0~이 값")]
        public float ultLeafLimit = 100f;
        [Tooltip("두 문짝이 다 이 각도(도)를 넘으면 열림")]
        public float ultOpenAngle = 60f;
        [Tooltip("재끼기로 문짝에 주는 최소 회전 속도(rad/s)")]
        public float ultOpenSpinMin = 2.5f;
        [Tooltip("재끼기 속도가 ultYankSpeed보다 1m/s 빠를 때마다 더하는 회전 속도(rad/s)")]
        public float ultOpenSpinPerSpeed = 0.5f;
        [Tooltip("재끼기: 문 반대 방향 손 평균 속도가 이 값(m/s)을 넘어야 함")]
        public float ultYankSpeed = 1.5f;

        [Header("궁 천상의 문: 열쇠 구멍 넣기·돌리기")]
        [Tooltip("열쇠 구멍 판 높이(m)")]
        public float ultKeyholeHeight = 0.5f;
        [Tooltip("펜던트 꼭대기: 그림 가운데에서 위(+Y)로(m). 설계 6.1 +3.9cm")]
        public float ultPendantTop = 0.039f;
        [Tooltip("넣기: 펜던트 꼭대기가 입구에서 이 거리(m) 안")]
        public float ultInsertZone = 0.04f;
        [Tooltip("넣기: 펜던트 위가 홈 축과 이 각도(도) 안")]
        public float ultInsertAngle = 30f;
        [Tooltip("꽂힐 때 홈 축으로 맞춰 들어가는 시간(초)")]
        public float ultInsertSnapTime = 0.1f;
        [Tooltip("꽂힌 깊이: 꼭대기가 입구에서 홈 안쪽으로(m)")]
        public float ultInsertDepth = 0.02f;
        [Tooltip("이만큼(도) 돌리면 철컥 (양방향 아무 쪽)")]
        public float ultTwistAngle = 90f;
        [Tooltip("철컥 때 홈이 번쩍이는 시간(초)")]
        public float ultKeyFlashTime = 0.3f;

        [Header("궁 천상의 문: 사슬·다시 쥐기·재끼기")]
        [Tooltip("사슬 가닥 수 — 문짝 그림(UltGateArt)이 없을 때만. 그림이 있으면 문짝 문양 자리 수(12/10 기획 지정 14가닥)")]
        public int ultChainCount = 5;
        [Tooltip("사슬이 문에서 손목까지 날아오는 시간(초)")]
        public float ultChainFlyTime = 0.4f;
        [Tooltip("손목에 감기는 시간(초)")]
        public float ultChainCoilTime = 0.3f;
        [Tooltip("12/9 기획 \"사슬이 한번에 다 오는게 아니라 1~2개씩 무작위로 와서 묶으면 좋겠어\": 가닥을 무작위 순서로 1~2가닥씩 묶어 이 시간(초)에 걸쳐 차례로 출발 (첫 묶음 0초, 마지막 묶음 이 값)")]
        public float ultChainStagger = 0.8f;
        [Tooltip("12/9 기획 \"끊기는건 어느 한 지점이 끊기게 해 … 끊기고 나선 흐릿해지다가 사라져야해\": 재끼면 가닥마다 한 군데가 끊겨 두 토막이 늘어지며 이 시간(초)에 흐려져 사라짐")]
        public float ultChainBreakTime = 0.8f;
        [Tooltip("다시 쥐기: 그립이 이 값 밑으로 풀려야 걸림")]
        public float ultGripRelease = 0.3f;
        [Tooltip("다시 쥐기: 걸린 뒤 이 값 넘게 쥐면 팽팽")]
        public float ultGripPress = 0.7f;
        [Tooltip("느슨할 때 약한 진동 간격(초)")]
        public float ultSlackPulse = 0.6f;
        [Tooltip("이만큼(초) 넘게 안 쥐면 진동을 세게")]
        public float ultSlackNagAfter = 2f;
        [Tooltip("재끼기: 문 반대 방향으로 이 거리(m) 넘게")]
        public float ultYankDistance = 0.2f;
        [Tooltip("재끼기: 최근 이 시간(초) 안의 움직임만 본다")]
        public float ultYankWindow = 0.25f;

        [Header("궁 천상의 문: 사슬로 묶기 (12/10 기획 \"CC는 좀 길게 가자. 5초에 나눠서 250\")")]
        [Tooltip("문이 열린 뒤 적을 묶는 시간(초)")]
        public float ultBindTime = 5f;
        [Tooltip("묶는 동안 피해·회복 간격(초)")]
        public float ultBindTick = 0.5f;
        [Tooltip("묶는 동안 모두 합친 피해 = 1단계 평타(slashDamage[1]) × 이 값. 평타를 고치면 궁도 따라간다 (기획 \"1단계 평타의 N배 이렇게\")")]
        public float ultBindDamageMul = 25f;
        [Tooltip("묶는 동안 모두 합친 플레이어 회복")]
        public float ultBindHeal = 50f;
        [Tooltip("묶기가 끝나고 네 문이 닫히는 시간(초). 그 뒤 ultDissolveTime 동안 흐려진다")]
        public float ultGateCloseTime = 0.8f;

        [Header("몰입감: 빛 꼬리, 빛 실")]
        [Tooltip("빛 꼬리 길이(초)")]
        public float trailTime = 0.25f;
        public float[] trailWidth = { 0.01f, 0.02f, 0.035f, 0.05f };
        public Color trailColor = new Color(1f, 0.9f, 0.65f, 0.8f);
        [Tooltip("검기가 나갈 속도를 넘으면 꼬리가 이 색이 된다")]
        public Color trailReadyColor = new Color(1f, 0.75f, 0.2f, 1f);
        [Tooltip("양손 빛 사이 실이 보이기 시작하는 거리(m)")]
        public float threadMaxDistance = 0.6f;
        public float threadMaxWidth = 0.02f;

        // 값이 모자란 배열도 죽지 않게 읽는다
        public static float At(float[] arr, int i) =>
            arr == null || arr.Length == 0 ? 0f : arr[Mathf.Clamp(i, 0, arr.Length - 1)];

        public static bool At(bool[] arr, int i) =>
            arr != null && arr.Length > 0 && arr[Mathf.Clamp(i, 0, arr.Length - 1)];
    }
}
