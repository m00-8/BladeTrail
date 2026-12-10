using System;
using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BladeTrail.Healer.Dev
{
    // 헤드셋 없이 키보드·마우스로 힐러를 시험하는 개발용 리그 (Test_Healer 씬 전용, 본게임에 넣지 않는다).
    // 손은 TrackedPoseDriver 대신 이 스크립트가 직접 움직이고, 그립·트리거는 XRI 입력을 ManualValue로 넣는다.
    // 숫자키 매크로는 실제 VR 동작을 같은 속도·거리로 흉내 낸다. 손맛은 확인할 수 없고 판정 로직만 확인한다.
    [DefaultExecutionOrder(-310)]
    public class HealerDevRig : MonoBehaviour
    {
        public XROrigin origin;
        public Camera head;
        public XRDirectInteractor rightInteractor, leftInteractor;
        public HealerController healer;

        [Header("조작")]
        public float eyeHeight = 1.6f;
        [Tooltip("게임 창 시야각. 손이 보이게 기본보다 넓게")]
        public float fieldOfView = 70f;
        public float walkSpeed = 2f;
        [Tooltip("마우스 1픽셀당 회전(도)")]
        public float lookSensitivity = 0.15f;
        [Tooltip("마우스 1픽셀당 손 이동(m)")]
        public float handSensitivity = 0.002f;
        [Tooltip("걸을 때 발밑 땅(콜라이더) 높이를 따라간다")]
        public bool followGround = true;

        static readonly RaycastHit[] groundHits = new RaycastHit[16];

        // 발밑 땅 높이 (허수아비·내 리그 콜라이더는 건너뛴다). 검기·창이 부딪히는 것과 같은 콜라이더 기준
        // above: p보다 얼마나 위에서 내려 쏠지 (순간이동처럼 땅 높이를 모를 땐 크게)
        public static bool GroundAt(Vector3 p, out float y, float above = 2f)
        {
            y = p.y;
            int n = Physics.RaycastNonAlloc(p + Vector3.up * above, Vector3.down, groundHits, above + 6f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var c = groundHits[i].collider;
                if (!c || c.GetComponentInParent<IHealerHittable>() != null || c.GetComponentInParent<XROrigin>()) continue;
                if (groundHits[i].distance < best) { best = groundHits[i].distance; y = groundHits[i].point.y; }
            }
            return best < float.MaxValue;
        }

        public static readonly Vector3 RightRest = new(0.2f, -0.22f, 0.4f);
        public static readonly Vector3 LeftRest = new(-0.2f, -0.22f, 0.4f);

        public class Hand
        {
            public XRDirectInteractor ix;
            public Vector3 rest, pos;      // 몸 기준(머리 위치 + 머리 수평 방향) 손 위치
            public Quaternion rot = Quaternion.identity;   // 몸 기준 손 회전 (촬영 도구가 손목 돌리기에 쓴다)
            public bool gripToggle, gripHold, trigger, triggerHold;
            internal bool lastGrip, lastTrigger;
            public bool Grip => gripToggle || gripHold;
            public GameObject model;       // 전사 쪽 손 모델 (없으면 흰 상자 표시)
        }

        [Tooltip("전사 쪽 손 모델(Hand_L/Hand_R)을 쓴다. 그립하면 쥔 손 모양")]
        public bool useWarriorHands = true;
        [Tooltip("손 모델 위치 (컨트롤러 기준, 전사 리그와 같은 값: 손목이 손바닥 뒤 7.5cm)")]
        public Vector3 handModelOffset = new(0f, 0f, -0.075f);
        [Tooltip("팀 궁수 몸통(TrailRanger: 본 게임에서 모든 직업이 쓰는 몸)을 붙인다. 펜던트가 이 가슴에 걸린다. 명령줄 -healerNoBody면 끔")]
        public bool teamBody = true;
        [Tooltip("몸통을 헤드셋처럼 움직인다(목 축으로 고개 숙임, 고개를 28도 넘게 돌리면 몸이 따라 돎). 끄면 팀 데스크톱처럼 눈 바로 밑")]
        public bool teamBodyHeadset = true;
        public Transform Body { get; private set; }

        public Hand R { get; private set; }
        public Hand L { get; private set; }
        public bool Busy => macro != null;
        public bool GuardPose { get; private set; }

        Coroutine macro;
        string macroName = "";
        float pitch;

        [Tooltip("빛 시안들 (G로 돌려 본다). 마지막 다음은 devOrbVisual(임시 금색 공)")]
        public GameObject[] orbLooks = new GameObject[0];
        public GameObject devOrbVisual;
        int lookIndex;
        // 손 빛(손 테두리·바깥 겹·빛줄기): 12/9부터 PF_Healer의 HealerHandAuraSetup이 붙인다 (전엔 이 리그가 직접 붙였고 재료 칸도 여기 있었다).
        // 촬영 도구·셀프 테스트는 여기 AuraR / AuraL로 읽는다
        HealerHandAuraSetup auraSetup;
        HealerHandAuraSetup AuraSetup
        {
            get
            {
                if (!auraSetup && healer) auraSetup = healer.GetComponent<HealerHandAuraSetup>();
                return auraSetup;
            }
        }
        public HealerHandAura AuraR => AuraSetup ? AuraSetup.Right : null;
        public HealerHandAura AuraL => AuraSetup ? AuraSetup.Left : null;
        readonly List<string> log = new();
        static readonly string[] LogPrefixes = { "[Dummy]", "[HealerCombat]", "[Healer]", "[HandLight]", "[Pendant]", "[SelfTest]", "[Slime]" };

        // ───────────── 만들기 (에디터 메뉴, 또는 씬에 빈 리그만 있을 때) ─────────────
        public static HealerDevRig Create()
        {
            if (!FindAnyObjectByType<XRInteractionManager>())
                new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>();

            var root = new GameObject("XR Origin (Healer Dev Rig)");
            root.SetActive(false);
            var offset = new GameObject("Camera Offset").transform;
            offset.SetParent(root.transform, false);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            camGo.transform.SetParent(offset, false);
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.02f;
            cam.stereoTargetEye = StereoTargetEyeMask.None;   // 헤드셋이 켜져 있어도 게임 창에만 그린다
            camGo.AddComponent<AudioListener>();

            var xr = root.AddComponent<XROrigin>();
            xr.Camera = cam;
            xr.CameraFloorOffsetObject = offset.gameObject;
            xr.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            xr.CameraYOffset = 0f;

            var rig = root.AddComponent<HealerDevRig>();
            rig.origin = xr;
            rig.head = cam;
            rig.rightInteractor = MakeHand(offset, false);
            rig.leftInteractor = MakeHand(offset, true);
            camGo.transform.localPosition = new Vector3(0f, rig.eyeHeight, 0f);
            root.SetActive(true);
            return rig;
        }

        static XRDirectInteractor MakeHand(Transform parent, bool left)
        {
            var go = new GameObject(left ? "Left Hand (Dev)" : "Right Hand (Dev)");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var touch = go.AddComponent<SphereCollider>();
            touch.isTrigger = true;
            touch.radius = 0.1f;

            var ix = go.AddComponent<XRDirectInteractor>();
            ix.handedness = left ? InteractorHandedness.Left : InteractorHandedness.Right;
            ix.improveAccuracyWithSphereCollider = true;
            ix.physicsTriggerInteraction = QueryTriggerInteraction.Collide;   // 빛 구슬은 트리거라 이게 없으면 안 닿는다
            ix.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.StateChange;
            ix.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
            ix.activateInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
            var attach = new GameObject("Attach").transform;
            attach.SetParent(go.transform, false);
            ix.attachTransform = attach;

            // 손 위치 표시 (콜라이더 없음)
            var mark = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyImmediate(mark.GetComponent<Collider>());
            mark.name = "Hand Marker";
            mark.transform.SetParent(go.transform, false);
            mark.transform.localScale = new Vector3(0.07f, 0.03f, 0.1f);

            go.SetActive(true);
            return ix;
        }

        // ───────────── 실행 ─────────────
        void Awake()
        {
            R = new Hand { ix = rightInteractor, rest = RightRest, pos = RightRest };
            L = new Hand { ix = leftInteractor, rest = LeftRest, pos = LeftRest };
            head.transform.localPosition = new Vector3(0f, eyeHeight, 0f);
            head.transform.localRotation = Quaternion.identity;
            head.fieldOfView = fieldOfView;
            if (useWarriorHands)
            {
                R.model = HandModel("Hand_R", rightInteractor);
                L.model = HandModel("Hand_L", leftInteractor);
            }
            ApplyHands();
            if (teamBody && Array.IndexOf(Environment.GetCommandLineArgs(), "-healerNoBody") < 0) AddTeamBody();
        }

        // 12/9: 팀 TrailWalker처럼 손바닥 자리(여기선 잡기 판정)를 넘긴다. 몸통은 팔뚝 뼈(Forearm*)를 어깨 쪽으로 최대 14도 꺾고 소매를 붙인다
        void AddTeamBody()
        {
            var b = HealerDevWarriorArt.CreateBody(null, origin.transform, head.transform, leftInteractor.transform, rightInteractor.transform, teamBodyHeadset);
            Body = b ? b.transform : null;
            if (!Body) return;
            string Bones(XRDirectInteractor ix, string glove)
            {
                var g = ix.transform.Find(glove);
                string fore = null;
                foreach (var t in ix.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith("Forearm")) { fore = t.name; break; }
                return $"장갑 {(g ? "O" : "X")}·팔뚝 뼈 {fore ?? "X"}";
            }
            Debug.Log($"[Healer] 팀 몸통(TrailRanger) 붙임 (헤드셋 방식 {teamBodyHeadset}): 오른손 {Bones(rightInteractor, "Hand_R")}, 왼손 {Bones(leftInteractor, "Hand_L")}");
        }

        GameObject HandModel(string key, XRDirectInteractor ix)
        {
            var go = HealerDevWarriorArt.Create(key, ix.transform);
            if (!go) return null;
            go.transform.localPosition = handModelOffset;
            var marker = ix.transform.Find("Hand Marker");
            if (marker) marker.gameObject.SetActive(false);
            return go;
        }

        void OnEnable()
        {
            Application.logMessageReceived += OnLog;
            HandLight.SlashReleased += OnSlash;
            foreach (var ix in new[] { rightInteractor, leftInteractor })
            {
                if (!ix) continue;
                ix.selectEntered.AddListener(OnSelectEntered);
            }
        }

        void OnDisable()
        {
            if (TeamGlove == 2) HealerConfig.HandModelTurn = null;
            Application.logMessageReceived -= OnLog;
            HandLight.SlashReleased -= OnSlash;
            foreach (var ix in new[] { rightInteractor, leftInteractor })
                if (ix) ix.selectEntered.RemoveListener(OnSelectEntered);
        }

        IEnumerator Start()
        {
            if (!healer) healer = GetComponentInChildren<HealerController>();
            if (!healer) healer = FindAnyObjectByType<HealerController>();
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-healerSelfTest") >= 0)
                gameObject.AddComponent<HealerDevSelfTest>().rig = this;
            else if (Array.IndexOf(Environment.GetCommandLineArgs(), "-healerOrbLook") >= 0)
                gameObject.AddComponent<HealerOrbLookCapture>().rig = this;
            else if (Array.IndexOf(Environment.GetCommandLineArgs(), "-healerSlashLook") >= 0)
                gameObject.AddComponent<HealerSlashCapture>().rig = this;   // 12/8 즉발 검기 빔 촬영
            else if (Array.IndexOf(Environment.GetCommandLineArgs(), "-healerBodyLook") >= 0)
                gameObject.AddComponent<HealerBodyCapture>().rig = this;    // 12/9 팀 몸통 + 가슴 펜던트 촬영
            else if (Array.IndexOf(Environment.GetCommandLineArgs(), "-healerWrapVideo") >= 0)
                gameObject.AddComponent<HealerWrapVideoCapture>().rig = this;   // 12/9 궁 감싸기 원 올리기 비교 영상
            else if (Array.IndexOf(Environment.GetCommandLineArgs(), "-healerGripLook") >= 0)
                gameObject.AddComponent<HealerGripLookCapture>().rig = this;    // 12/10 본게임 장갑에서 창·펜던트 쥐는 방향 촬영
            else if (Array.IndexOf(Environment.GetCommandLineArgs(), "-healerUltLook") >= 0)
                gameObject.AddComponent<HealerUltLookCapture>().rig = this;     // 12/9 궁 "천상의 문" 모양 촬영 (계획 M2)
            else if (Array.IndexOf(Environment.GetCommandLineArgs(), "-healerUltDemo") >= 0)
                gameObject.AddComponent<HealerUltDemoCapture>().rig = this;     // 12/9 궁 전체 시연 영상 (기획 "잠깐 보여주게 전체 시연좀")
            while (healer && !healer.Ready) yield return null;
            if (Body) Debug.Log($"[Healer] 몸통 크기 {Body.localScale.y:F3} (헤드셋 안 쓰면 1), 몸통 기준점 - 눈 {Quaternion.Inverse(Body.rotation) * (Body.position - head.transform.position)}");
            if (healer && healer.Guard)
            {
                healer.Guard.Raised += () => Note("가드 펼침");
                healer.Guard.Lowered += () => Note("가드 접힘");
            }
        }

        void Update()
        {
            ReadKeyboardMouse();
            ApplyHands();
            PushInput(R);
            PushInput(L);
        }

        void ReadKeyboardMouse()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null || mouse == null) return;

            // Shift·Ctrl·Space는 에디터 단축키(Shift+Space 창 최대화 등)와 겹쳐서 글자 키를 쓴다
            bool moveRight = kb.xKey.isPressed;
            bool moveLeft = kb.zKey.isPressed;
            Vector2 md = mouse.delta.ReadValue();
            float wheel = mouse.scroll.ReadValue().y;

            // 시점: 오른쪽 버튼을 누른 채 마우스 (좌우는 몸 전체가 돈다 = 연속 회전)
            if (!moveRight && !moveLeft && mouse.rightButton.isPressed)
            {
                origin.transform.Rotate(0f, md.x * lookSensitivity, 0f, Space.World);
                pitch = Mathf.Clamp(pitch - md.y * lookSensitivity, -80f, 80f);
                head.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }

            // 걷기: XR Origin을 옮긴다 (손 속도는 Origin 기준이라 걸어도 검기가 안 나가야 정상)
            Vector3 walk = Vector3.zero;
            if (kb.wKey.isPressed) walk.z += 1f;
            if (kb.sKey.isPressed) walk.z -= 1f;
            if (kb.dKey.isPressed) walk.x += 1f;
            if (kb.aKey.isPressed) walk.x -= 1f;
            if (walk != Vector3.zero)
            {
                var o = origin.transform;
                o.position += BodyYaw * walk.normalized * (walkSpeed * Time.deltaTime);
                if (followGround && GroundAt(o.position, out float y)) o.position = new Vector3(o.position.x, y, o.position.z);
            }

            // 손 직접 움직이기 (매크로 중에는 막는다)
            if (!Busy)
            {
                bool depth = kb.vKey.isPressed;
                Vector3 delta = new Vector3(md.x, depth ? 0f : md.y, depth ? md.y : 0f) * handSensitivity
                              + new Vector3(0f, 0f, wheel * 0.0005f);
                if (moveRight) R.pos = ClampReach(R.pos + delta);
                if (moveLeft) L.pos = ClampReach(L.pos + delta);
            }

            // 그립·트리거
            R.gripHold = mouse.leftButton.isPressed;
            if (kb.fKey.wasPressedThisFrame) R.gripToggle = !R.gripToggle;
            if (kb.qKey.wasPressedThisFrame) L.gripToggle = !L.gripToggle;
            R.triggerHold = kb.eKey.isPressed;
            L.triggerHold = kb.cKey.isPressed;

            if (kb.rKey.wasPressedThisFrame) ResetAll();
            if (kb.tKey.wasPressedThisFrame) EnemyAttack(true);
            if (kb.kKey.wasPressedThisFrame)
            {
                SetTeamGlove((TeamGlove + 1) % 3);
                Note(TeamGlove == 0 ? "장갑: 테스트 씬 그대로" : TeamGlove == 1 ? "장갑: 본게임 회전, 쥐는 자세는 안 따라감 (고치기 전)" : "장갑: 본게임 회전 + 쥐는 자세가 장갑을 따라감 (지금 본게임)");
            }
            if (kb.yKey.wasPressedThisFrame) EnemyAttack(false);
            if (kb.digit0Key.wasPressedThisFrame && !Busy) ToggleMeadow();
            if (kb.gKey.wasPressedThisFrame) NextOrbLook();

            if (kb.digit1Key.wasPressedThisFrame) Run("검기", Slash());
            // 38차: 창이 떠 있으면 2를 한 번 더 눌러 잡는다 (손으로 잡아도 됨: X+마우스로 손을 창에 대고 F)
            if (kb.digit2Key.wasPressedThisFrame)
            {
                if (FloatingSpear()) Run("창 잡기", SpearGrab());
                else Run("창 만들기", SpearForm());
            }
            if (kb.digit3Key.wasPressedThisFrame) Run("창 던지기", SpearThrow());
            if (kb.digit4Key.wasPressedThisFrame) Run("성호", Cross());
            if (kb.digit5Key.wasPressedThisFrame) Run("빛 나눠주기", Share());
            if (kb.digit6Key.wasPressedThisFrame) Run("가드", GuardToggle());
            if (kb.digit7Key.wasPressedThisFrame) Run("펜던트 바꿔 쥐기", PendantSwap());
            if (kb.digit8Key.wasPressedThisFrame) Run("기도", Prayer());
            if (kb.digit9Key.wasPressedThisFrame) Run("성호+기도", CrossThenPray());
            if (kb.uKey.wasPressedThisFrame) Run("궁 전체", UltFull());
        }

        static Vector3 ClampReach(Vector3 p) =>
            new(Mathf.Clamp(p.x, -0.7f, 0.7f), Mathf.Clamp(p.y, -1.2f, 0.4f), Mathf.Clamp(p.z, -0.3f, 0.8f));

        // 몸 기준 = 머리 위치 + 머리 수평 방향 (성호·펜던트와 같은 기준)
        public Vector3 BodyPos => head.transform.position;
        public Quaternion BodyYaw
        {
            get
            {
                Vector3 f = Vector3.ProjectOnPlane(head.transform.forward, Vector3.up);
                if (f.sqrMagnitude < 1e-4f) f = Vector3.ProjectOnPlane(head.transform.up, Vector3.up);
                return Quaternion.LookRotation(f.normalized, Vector3.up);
            }
        }
        public Vector3 ToBody(Vector3 world) => Quaternion.Inverse(BodyYaw) * (world - BodyPos);
        public Vector3 ToWorld(Vector3 body) => BodyPos + BodyYaw * body;

        void ApplyHands()
        {
            if (R == null) return;
            var yaw = BodyYaw;
            R.ix.transform.SetPositionAndRotation(ToWorld(R.pos), yaw * R.rot * GloveUndo(false));
            L.ix.transform.SetPositionAndRotation(ToWorld(L.pos), yaw * L.rot * GloveUndo(true));
        }

        // 12/10 본게임 장갑 흉내 (K로 바꾼다). 본게임에서는 팀 리그가 장갑을 컨트롤러(잡는 자리)에서 굴려 두고(XRHandCalibration.Glove),
        // 잡는 자리도 조금 돌린다(Equipment). 여기서는 보이는 장갑은 그대로 두고 그 밑의 잡는 자리를 반대로 돌려서 같은 관계를 만든다.
        //   0 = 끔 (손 모델과 잡는 자리가 같은 방향, 예전 그대로)
        //   1 = 팀 장갑 회전만 (쥐는 자세가 장갑을 안 따라감 = 고치기 전 본게임)
        //   2 = 팀 장갑 회전 + 쥐는 자세가 장갑을 따라감 (HealerConfig.HandModelTurn = 지금 본게임)
        public int TeamGlove { get; private set; }
        readonly XRHandCalibration teamHands = new XRHandCalibration();
        Quaternion GloveUndo(bool left) => TeamGlove > 0 ? Quaternion.Inverse(teamHands.Glove(left)) : Quaternion.identity;

        public void SetTeamGlove(int mode)
        {
            TeamGlove = Mathf.Clamp(mode, 0, 2);
            foreach (var (h, left) in new[] { (R, false), (L, true) })
            {
                if (h == null) continue;
                var q = TeamGlove > 0 ? teamHands.Glove(left) : Quaternion.identity;
                if (h.model) h.model.transform.SetLocalPositionAndRotation(q * handModelOffset, q);
                if (h.ix.attachTransform) h.ix.attachTransform.localRotation = TeamGlove > 0 ? teamHands.Equipment(left) : Quaternion.identity;
            }
            if (TeamGlove == 2)
                HealerConfig.HandModelTurn = right =>
                {
                    var h = right ? R : L;
                    return h != null && h.model && h.ix.attachTransform ? Quaternion.Inverse(h.ix.attachTransform.rotation) * h.model.transform.rotation : Quaternion.identity;
                };
            else HealerConfig.HandModelTurn = null;
            ApplyHands();
        }

        // ManualValue는 다음 프레임에 반영된다. 바뀔 때만 넣어야 한다 (매 프레임 넣으면 계속 밀려서 안 들어간다)
        static void PushInput(Hand h)
        {
            bool grip = h.Grip;
            if (grip != h.lastGrip)
            {
                h.ix.selectInput.QueueManualState(grip, grip ? 1f : 0f);
                h.lastGrip = grip;
                HealerDevWarriorArt.Play(h.model, grip ? "Grip" : "Open");
            }
            bool trig = h.trigger || h.triggerHold;
            if (trig != h.lastTrigger)
            {
                h.ix.activateInput.QueueManualState(trig, trig ? 1f : 0f);
                h.lastTrigger = trig;
            }
        }

        // ───────────── 매크로 공통 ─────────────
        public void Run(string name, IEnumerator routine)
        {
            if (Busy) { Note($"'{macroName}' 하는 중이라 '{name}' 무시"); return; }
            if (!healer || !healer.Ready) { Note("힐러 준비 전"); return; }
            macroName = name;
            macro = StartCoroutine(Wrap(routine));
        }

        IEnumerator Wrap(IEnumerator routine)
        {
            yield return routine;
            macro = null;
            macroName = "";
        }

        public void ResetAll()
        {
            if (macro != null) StopCoroutine(macro);
            macro = null;
            macroName = "";
            GuardPose = false;
            foreach (var h in new[] { R, L })
            {
                h.gripToggle = h.trigger = false;
                h.pos = h.rest;
                h.rot = Quaternion.identity;
            }
        }

        HandLight Dom => healer.DominantHand;
        HandLight Off => healer.OffHand;
        Hand DomHand => Dom.isRight ? R : L;
        Hand OffHand => Dom.isRight ? L : R;
        float Side => Dom.isRight ? 1f : -1f;   // 주손 쪽 x 부호

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        public IEnumerator Move(Hand h, Vector3 to, float dur, Action<float> onProgress = null)
        {
            Vector3 from = h.pos;
            for (float t = 0f; t < dur; t += Time.deltaTime)
            {
                float k = t / dur;
                h.pos = Vector3.Lerp(from, to, k);
                onProgress?.Invoke(k);
                yield return null;
            }
            h.pos = to;
            onProgress?.Invoke(1f);
        }

        IEnumerator MoveBoth(Vector3 rTo, Vector3 lTo, float dur)
        {
            Vector3 r0 = R.pos, l0 = L.pos;
            for (float t = 0f; t < dur; t += Time.deltaTime)
            {
                R.pos = Vector3.Lerp(r0, rTo, t / dur);
                L.pos = Vector3.Lerp(l0, lTo, t / dur);
                yield return null;
            }
            R.pos = rTo;
            L.pos = lTo;
        }

        IEnumerator Release(Hand h)
        {
            h.gripToggle = false;
            h.gripHold = false;
            yield return Frames(3);
        }

        // 빛을 켜고 원하는 단계까지 모은다 (이미 켜져 있으면 모자란 만큼만 더 기다린다)
        IEnumerator LightUp(Hand h, HandLight hl, float chargeSeconds)
        {
            if (!hl.IsLit)
            {
                if (h.Grip) yield return Release(h);
                h.gripToggle = true;
                for (float t = 0f; t < 0.3f && !hl.IsLit; t += Time.deltaTime) yield return null;
                if (!hl.IsLit) { Note($"{hl.name}: 빛이 안 켜짐 (펜던트에 닿아 있거나 다른 걸 쥐고 있음?)"); yield break; }
            }
            float need = chargeSeconds - ChargeOf(hl);
            if (need > 0f) yield return new WaitForSeconds(need);
        }

        // 지금 단계로 대략 모은 시간
        float ChargeOf(HandLight hl)
        {
            var c = healer.cfg;
            return hl.Stage >= 3 ? c.stage3 : hl.Stage == 2 ? c.stage2 : hl.Stage == 1 ? c.stage1 : 0f;
        }

        // ───────────── 동작 ─────────────
        // 1) 검기: 2단계까지 모은 뒤 앞으로 약 3.6m/s로 휘두르며 놓는다
        // 38차 3회 자체 시험용: 검기를 놓는 순간 한 프레임을 이만큼(ms) 멈춘다 (헤드셋에서 프레임이 한 번 튀는 상황 흉내). 0이면 안 멈춤
        public float slashStallMs;

        // charge: 모을 시간(초). 기본은 2단계 (12/8 즉발 빔 촬영은 1·3단계도 쓴다)
        // swingStart·swingEnd: 휘두르기 시작·끝 자리(몸 기준, x는 주손 바깥쪽이 +). 기본 (0.15, 0, 0.1) → (0.02, -0.12, 0.8) = 거의 정면으로 찌르기
        public IEnumerator Slash(float charge = -1f, Vector3? swingEnd = null, Vector3? swingStart = null)
        {
            var h = DomHand;
            yield return LightUp(h, Dom, charge > 0f ? charge : healer.cfg.stage2 + 0.1f);
            if (!Dom.IsLit) yield break;
            // 거의 정면으로 찌르듯 휘두른다 (검기는 휘두른 방향으로 나가고, 조준 보조는 15도까지만)
            Vector3 ss = swingStart ?? new Vector3(0.15f, 0f, 0.1f);
            yield return Move(h, new Vector3(ss.x * Side, ss.y, ss.z), 0.3f);
            bool released = false;
            Vector3 se = swingEnd ?? new Vector3(0.02f, -0.12f, 0.8f);
            Vector3 swingFrom = h.pos, swingTo = new Vector3(se.x * Side, se.y, se.z);
            const float swingDur = 0.2f;
            yield return Move(h, swingTo, swingDur, k =>
            {
                if (!released && k >= 0.65f)
                {
                    released = true;
                    h.gripToggle = false;
                    if (slashStallMs > 0f)
                    {
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        System.Threading.Thread.Sleep(Mathf.RoundToInt(slashStallMs));
                        // 헤드셋은 끊긴 동안에도 손이 움직여서 다음 프레임에 그만큼 간 자리가 들어온다 → 멈춘 시간만큼 휘두르는 방향으로 더 보낸다
                        h.pos = Vector3.LerpUnclamped(swingFrom, swingTo, k + (float)sw.Elapsed.TotalSeconds / swingDur);
                    }
                }
            });
            yield return Frames(3);
            yield return new WaitForSeconds(0.2f);
            yield return Move(h, h.rest, 0.4f);
        }

        // 2) 창 만들기 + 잡기 (자체 시험·촬영용). 38차부터 창은 그은 자리에 떠 있어서(cfg.spearFloat) 그립을 놓고 다시 쥐어 잡는다
        public IEnumerator SpearDraw()
        {
            yield return SpearForm();
            if (FloatingSpear()) yield return SpearGrab();
            Note(HoldingSpear(DomHand) ? "창을 쥐었다 → 3으로 던지기" : "창을 못 쥠");
        }

        // 2-1) 창 만들기: 손을 들고 2단계까지 모은 뒤 약 0.56m/s로 곧게 45cm 내린다 (30cm쯤에서 창이 생긴다. 그립은 쥔 채로 끝난다)
        // hold: 빛을 쥐고 있을 시간 (초). 비우면 2단계 (38차 2회: 촬영에서 3단계 창도 만들려고)
        public IEnumerator SpearForm(float hold = -1f)
        {
            var h = DomHand;
            if (Dom.IsLit) yield return Release(h);
            yield return Move(h, new Vector3(0.2f * Side, 0f, 0.35f), 0.3f);
            yield return LightUp(h, Dom, hold > 0f ? hold : healer.cfg.stage2 + 0.15f);
            if (!Dom.IsLit) yield break;
            if (Dom.Stage < healer.cfg.spearMinStage) Note($"창은 빛 {healer.cfg.spearMinStage}단계부터");
            yield return Move(h, new Vector3(0.2f * Side, -0.45f, 0.35f), 0.8f);
            yield return Frames(3);
            Note(FloatingSpear() ? "창이 떠 있다 → 2 한 번 더(또는 손을 대고 그립)로 잡기" : HoldingSpear(h) ? "창을 쥐었다 → 3으로 던지기" : "창이 안 생김");
        }

        // 2-2) 떠 있는 창 잡기: 긋던 그립을 놓고, 손을 창 손잡이 자리로 옮겨 다시 쥔다
        public IEnumerator SpearGrab()
        {
            var h = DomHand;
            var s = FloatingSpear();
            if (!s) { Note("떠 있는 창이 없다"); yield break; }
            h.gripToggle = false;
            h.gripHold = false;
            yield return new WaitForSeconds(0.25f);
            if (!s || !s.Floating) yield break;
            // 38차 3회: 다가가며 주먹을 세운다 (쥐는 방향 촬영에서 손 모양이 창과 맞게)
            Quaternion r0 = h.rot, r1 = HoldRot(h);
            yield return Move(h, ToBody(s.GripPoint), 0.3f, k => h.rot = Quaternion.Slerp(r0, r1, k));
            // 손이 창에 닿은 걸 XRI가 알게 물리 한두 번
            yield return new WaitForSeconds(0.1f);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            h.gripToggle = true;
            yield return Frames(3);
            Note(HoldingSpear(h) ? "창을 쥐었다 → 3으로 던지기" : "창을 못 잡음");
        }

        // 38차 3회: 손 회전을 "엄지 방향·손목→중지 방향(몸 기준)"으로 정한다. 손 모델 축은 diag71에서 잰 값:
        // 오른손 엄지 = cfg.handThumbAxis(-X, 왼손은 +X), 손목→중지 = +Z, 손바닥 = -Y (편 손이 손바닥을 아래로, 손가락을 앞으로 둔 모양)
        public Quaternion HandRot(Hand h, Vector3 thumbBody, Vector3 knuckleBody)
        {
            Vector3 thumbL = healer.cfg.handThumbAxis.sqrMagnitude > 1e-6f ? healer.cfg.handThumbAxis.normalized : Vector3.left;
            if (h == L) thumbL.x = -thumbL.x;
            var a = Quaternion.LookRotation(Vector3.forward, thumbL);
            var b = Quaternion.LookRotation(knuckleBody, thumbBody);
            return b * Quaternion.Inverse(a);
        }

        // 창을 쥐고 있는 자세: 주먹을 세워(엄지 위) 앞으로 20도 기울임, 손목→중지는 앞·조금 아래. 내가 정한 값(실제 손 측정 아님)
        public Quaternion HoldRot(Hand h) => HandRot(h, new Vector3(0f, 0.94f, 0.34f), new Vector3(0f, -0.34f, 0.94f));

        public LightSpear FloatingSpear()
        {
            foreach (var s in FindObjectsByType<LightSpear>(FindObjectsSortMode.None))
                if (s.Floating) return s;
            return null;
        }

        public bool HoldingSpear(Hand h) => h.ix.hasSelection && h.ix.firstInteractableSelected is LightSpear;

        // 3) 창 던지기 (38차 3회 기획 "창끝이 아래를 보면 원래 생각했던 대로 엄지가 귀 뒤쪽까지 왔다가 앞으로 내던지는 형태"):
        //  쥔 자세 → 손을 귀 옆 뒤로 들어 엄지가 뒤(귀 뒤쪽)를 보게 감기(0.45초) → 팔을 앞으로 휘두르며(점점 빠르게 0.22초) 놓기 → 따라가기(0.25초)
        //  손 = 축 + 0.5m × (0, sinψ, cosψ), 축은 가슴 높이에서 휘두르는 동안 앞으로 0.31m 나간다. 주먹: 손목→중지 = (0, sinψ, cosψ), 엄지 = (0, cosψ, -sinψ)
        //  ψ: 감기 105도(엄지가 뒤·조금 아래) → 놓기 55도 → 따라가기 -10도. 팔·손목 각도는 내가 지어 넣은 값(실제 손 측정 아님)
        //  손 속도는 놓기 전 0.25초 평균으로 약 2.9m/s(XRI가 그 구간 평균으로 던진다), 방향은 거의 수평(조금 아래)
        //  (전: 귀 옆으로 당겼다가 약 2.9m/s로 정면을 찌르듯 밀며 놓기, 손 회전 없음)
        public LightSpear LastThrown { get; private set; }

        public IEnumerator SpearThrow()
        {
            var h = DomHand;
            if (!HoldingSpear(h)) { Note("창을 쥐고 있지 않다 (2 먼저)"); yield break; }
            var sp = h.ix.firstInteractableSelected as LightSpear;
            LastThrown = sp;
            const float rad = 0.5f, psiW = 105f, psiR = 55f, psiF = -10f, tW = 0.45f, tA = 0.22f, tB = 0.25f, czA = 0.31f, czB = 0.12f;
            float cx = 0.2f * Side, cy = -0.46f, cz0 = -0.01f;
            Vector3 Arm(float psi, float cz) => new Vector3(cx, cy, cz) + rad * new Vector3(0f, Mathf.Sin(psi * Mathf.Deg2Rad), Mathf.Cos(psi * Mathf.Deg2Rad));
            Quaternion Wrist(float psi)
            {
                float r = psi * Mathf.Deg2Rad;
                return HandRot(h, new Vector3(0f, Mathf.Cos(r), -Mathf.Sin(r)), new Vector3(0f, Mathf.Sin(r), Mathf.Cos(r)));
            }
            // 1) 감기
            Vector3 p0 = h.pos; Quaternion r0 = h.rot;
            Vector3 pw = Arm(psiW, cz0); Quaternion rw = Wrist(psiW);
            for (float t = 0f; t < tW; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / tW);
                h.pos = Vector3.Lerp(p0, pw, k);
                h.rot = Quaternion.Slerp(r0, rw, k);
                yield return null;
            }
            h.pos = pw; h.rot = rw;
            yield return new WaitForSeconds(0.08f);
            // 2) 휘두르기 → 놓기
            for (float t = 0f; t < tA; t += Time.deltaTime)
            {
                float k = t / tA; k *= k;
                float psi = Mathf.Lerp(psiW, psiR, k);
                h.pos = Arm(psi, cz0 + czA * k);
                h.rot = Wrist(psi);
                yield return null;
            }
            h.pos = Arm(psiR, cz0 + czA); h.rot = Wrist(psiR);
            h.gripToggle = false;
            h.gripHold = false;
            // 3) 따라가기
            for (float t = 0f; t < tB; t += Time.deltaTime)
            {
                float k = 1f - (1f - t / tB) * (1f - t / tB);
                float psi = Mathf.Lerp(psiR, psiF, k);
                h.pos = Arm(psi, cz0 + czA + czB * k);
                h.rot = Wrist(psi);
                yield return null;
            }
            if (sp && sp.ReleaseSpeed >= 0f)
                Debug.Log($"[HealerDev] 창 던짐: 쥐기 {healer.cfg.spearGrip}, 놓는 속도 {sp.ReleaseSpeed:F2}m/s, 높이각 {Mathf.Asin(Mathf.Clamp(sp.ReleaseDir.y, -1f, 1f)) * Mathf.Rad2Deg:F1}도, 창끝과 날아가는 방향 {sp.ReleaseAngle:F0}도");
            else
                Debug.Log($"[HealerDev] 창 던짐: 놓는 순간 기록 없음 (속도 {(sp ? sp.ReleaseSpeed : -1f):F2})");
            yield return new WaitForSeconds(0.2f);
            Quaternion r1 = h.rot;
            yield return Move(h, h.rest, 0.4f, k => h.rot = Quaternion.Slerp(r1, Quaternion.identity, k));
        }

        // 4) 성호: 주손 빛(1단계)으로 이마 → 가슴 → 왼어깨 → 오른어깨
        public IEnumerator Cross()
        {
            var h = DomHand;
            var cross = healer.GetComponent<SignOfCross>();
            if (!cross) { Note("SignOfCross 없음"); yield break; }
            yield return LightUp(h, Dom, healer.cfg.stage1 + 0.15f);
            if (!Dom.IsLit) yield break;
            int n = healer.cfg.crossPoints.Length;
            for (int i = 0; i < n; i++)
            {
                yield return Move(h, ToBody(cross.PointWorld(i)), i == 0 ? 0.45f : 0.3f);
                yield return new WaitForSeconds(0.05f);
            }
            yield return new WaitForSeconds(0.1f);
            yield return Release(h);
            Note(healer.Pendant && healer.Pendant.PrayerCharged ? "성호 완료 → 5초 안에 8(기도)" : "성호 실패");
            yield return Move(h, h.rest, 0.4f);
        }

        // 5) 빛 나눠주기: 반대손을 주손 빛에 대고 그립 → 양손 빛
        public IEnumerator Share()
        {
            var main = DomHand;
            var off = OffHand;
            yield return LightUp(main, Dom, 0f);
            if (!Dom.IsLit) yield break;
            if (Off.IsLit) { Note("반대손도 이미 빛"); yield break; }
            if (off.Grip) yield return Release(off);
            Vector3 orb = Dom.Orb ? ToBody(Dom.Orb.transform.position) : main.pos;
            yield return Move(off, orb + new Vector3(-0.07f * Side, 0f, 0f), 0.4f);
            off.gripToggle = true;
            for (float t = 0f; t < 0.3f && !Off.IsLit; t += Time.deltaTime) yield return null;
            Note(Off.IsLit ? "양손 빛" : "나눠 받기 실패");
            yield return Move(off, off.rest, 0.4f);
        }

        // 6) 가드: 양손 빛에서 새끼손가락 쪽 손날을 맞댄다 (다시 누르면 뗀다)
        public IEnumerator GuardToggle()
        {
            if (GuardPose)
            {
                GuardPose = false;
                yield return MoveBoth(R.rest, L.rest, 0.3f);
                yield break;
            }
            if (!Dom.IsLit || !Off.IsLit) yield return Share();
            if (!Dom.IsLit || !Off.IsLit) { Note("양손 빛이 있어야 가드"); yield break; }
            float half = healer.cfg.guardTouchDistance * 0.25f;
            GuardPose = true;
            yield return MoveBoth(new Vector3(half, -0.2f, 0.35f), new Vector3(-half, -0.2f, 0.35f), 0.3f);
        }

        Vector3 PendantBody => healer.Pendant ? ToBody(healer.Pendant.transform.position) : new Vector3(0f, -0.35f, 0.15f);

        // 7) 빛손을 펜던트에 대고 트리거 → 빛이 스며들며 그 손이 펜던트를 쥔다. 잠깐 들었다 놓으면 가슴으로 돌아간다
        public IEnumerator PendantSwap()
        {
            var h = DomHand;
            yield return LightUp(h, Dom, 0.2f);
            if (!Dom.IsLit) yield break;
            yield return Move(h, PendantBody, 0.4f);
            yield return Frames(2);
            h.trigger = true;
            yield return Frames(3);
            h.trigger = false;
            yield return new WaitForSeconds(0.2f);
            bool holding = healer.Pendant && healer.Pendant.HeldBy(h.ix);
            Note(holding ? "펜던트를 쥐었다" : "펜던트 바꿔 쥐기 실패");
            if (holding)
            {
                yield return Move(h, new Vector3(0.25f * Side, -0.15f, 0.45f), 0.4f);
                yield return new WaitForSeconds(0.4f);
            }
            yield return Release(h);
            yield return Move(h, h.rest, 0.4f);
        }

        // 8) 기도: 양손(빈손)으로 펜던트를 쥐고 버틴다. 성호 뒤 5초 안이면 회복
        public IEnumerator Prayer()
        {
            if (R.Grip) yield return Release(R);
            if (L.Grip) yield return Release(L);
            yield return MoveBoth(PendantBody + new Vector3(0.04f, 0f, 0f), PendantBody + new Vector3(-0.04f, 0f, 0f), 0.35f);
            yield return Frames(2);
            R.gripToggle = L.gripToggle = true;
            yield return Frames(3);
            int count = healer.Pendant ? healer.Pendant.HandCount : 0;
            Note($"펜던트 쥔 손 {count}개" + (healer.Pendant && healer.Pendant.PrayerCharged ? ", 기도 중" : ", 성호 안 해서 회복 없음"));
            yield return new WaitForSeconds(healer.cfg.prayerHold + 0.4f);
            R.gripToggle = L.gripToggle = false;
            yield return Frames(3);
            yield return MoveBoth(R.rest, L.rest, 0.4f);
        }

        // 9) 성호 → 기도
        public IEnumerator CrossThenPray()
        {
            yield return Cross();
            yield return Prayer();
        }

        // ───────────── 궁 "천상의 문" (12/9 계획 ULT_Healer_Plan.md) ─────────────
        HandLight LightOf(Hand h) => h == R ? healer.RightHand : healer.LeftHand;
        void UltNote(string m) { Note(m); Debug.Log("[SelfTest] 정보 " + m); }   // 셀프 테스트 로그에도 남긴다

        // 궁을 끊고(진행 중이면) 손을 쉬는 자리로, 펜던트가 가슴에 걸릴 때까지 기다린다
        public bool keepUlt;   // 켜면 UltReset이 궁은 안 끊고 손만 제자리로 (묶는 동안 평소 기술 시험)
        public IEnumerator UltReset()
        {
            var ult = healer.Ult;
            if (ult && ult.Phase != UltPhase.Idle && !keepUlt)
            {
                ult.Cancel();
                for (float t = 0f; t < 2f && ult.Phase != UltPhase.Idle; t += Time.deltaTime) yield return null;
            }
            ResetAll();
            SetPitch(0f);
            yield return Frames(3);
            var p = healer.Pendant;
            for (float t = 0f; t < 1.5f && p && !p.Seated; t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(0.1f);
        }

        // 궁 준비: 게이지를 채우고, pendantHand가 펜던트를 아래 팔 쥐기로 들어 주먹을 세운다(촬영 HeldShot 자세, 몸 기준 (∓0.04, -0.12, 0.33)).
        // lightHand는 빛 charge초(기본 1단계). lightHand가 반대손이면 나눠 받기로 빛을 주고 주손 빛은 쉬는 자리에서 흩는다.
        // pendantHand가 null이면 펜던트는 가슴에 둔다
        public IEnumerator UltPrep(Hand pendantHand, Hand lightHand, float charge = -1f)
        {
            yield return UltReset();
            var cfg = healer.cfg;
            var p = healer.Pendant;
            healer.AddGauge(cfg.gaugeMax);
            if (charge < 0f) charge = cfg.stage1 + 0.15f;
            var hl = LightOf(lightHand);
            if (lightHand == OffHand)
            {
                yield return Share();
                if (!hl.IsLit) { UltNote("궁 준비: 나눠 받기 실패"); yield break; }
                yield return Release(DomHand);
                yield return Frames(5);
            }
            if (pendantHand != null)
            {
                SetPitch(55f);
                yield return new WaitForSeconds(0.15f);
                yield return Move(pendantHand, ToBody(p.transform.position), 0.25f);
                yield return null;
                pendantHand.gripToggle = true;
                yield return Frames(4);
                Quaternion r0 = pendantHand.rot, r1 = HoldRot(pendantHand);
                SetPitch(15f);
                float sx = pendantHand == L ? -0.04f : 0.04f;
                yield return Move(pendantHand, new Vector3(sx, -0.12f, 0.33f), 0.5f, k => pendantHand.rot = Quaternion.Slerp(r0, r1, k));
                yield return Frames(10);
                if (!p.HeldBy(pendantHand.ix)) UltNote("궁 준비: 펜던트를 못 쥠");
            }
            else SetPitch(15f);
            if (!hl.IsLit) yield return LightUp(lightHand, hl, charge);
            else
            {
                float need = charge - ChargeOf(hl);
                if (need > 0f) yield return new WaitForSeconds(need);
            }
        }

        // 궁 준비 (흐름 E): 나눠 주기로 양손 빛 → 주손 빛을 펜던트에 대고 트리거로 바꿔 쥠(수동 잡기) → 주먹을 세움. 반대손 빛은 1단계 이상까지 기다린다
        public IEnumerator UltPrepSwap()
        {
            yield return UltReset();
            var cfg = healer.cfg;
            var p = healer.Pendant;
            healer.AddGauge(cfg.gaugeMax);
            yield return Share();
            if (!Off.IsLit) { UltNote("궁 준비(바꿔 쥐기): 나눠 받기 실패"); yield break; }
            var h = DomHand;
            var hl = LightOf(h);
            SetPitch(55f);
            yield return new WaitForSeconds(0.15f);   // 몸통·펜던트 자리가 숙인 고개를 따라간 뒤 잰다 (UltPrep과 같음)
            Vector3 aimed = p.transform.position;
            yield return Move(h, ToBody(aimed), 0.35f);
            yield return Frames(2);
            float dist = Vector3.Distance(hl.AttachPoint.position, p.transform.position);
            bool hovered = h.ix.interactablesHovered.Contains(p.Grab);
            float drift = Vector3.Distance(aimed, p.transform.position);
            h.trigger = true;
            yield return Frames(3);
            h.trigger = false;
            yield return Frames(4);
            if (!p.HeldBy(h.ix))
            {
                UltNote($"궁 준비(바꿔 쥐기): 펜던트를 못 쥠 (빛 자리↔펜던트 {dist * 100f:0.0}cm, 흡수 반경 {cfg.absorbRadius * 100f:0.0}cm, 손이 펜던트에 닿음 {hovered}, 잰 뒤 펜던트 움직임 {drift * 100f:0.0}cm, 빛 {hl.IsLit})");
                yield break;
            }
            Quaternion r0 = h.rot, r1 = HoldRot(h);
            SetPitch(15f);
            yield return Move(h, new Vector3(0.04f * Side, -0.12f, 0.33f), 0.5f, k => h.rot = Quaternion.Slerp(r0, r1, k));
            yield return Frames(10);
            float need = cfg.stage1 + 0.15f - ChargeOf(Off);
            if (need > 0f) yield return new WaitForSeconds(need);
        }

        // 궁: 떠 있는 펜던트를 h가 새로 쥔다 (그립을 놓았다가 펜던트에 대고 누름)
        public IEnumerator UltGrabFloat(Hand h)
        {
            var p = healer.Pendant;
            if (h.Grip) { h.gripToggle = false; h.gripHold = false; yield return Frames(3); }
            yield return Move(h, ToBody(p.transform.position), 0.3f);
            yield return Frames(2);
            h.gripToggle = true;
            yield return Frames(2);
            yield return new WaitForSeconds(p.Grab.attachEaseInTime + 0.05f);   // XRI 잡기 보간이 끝난 뒤 손 ↔ 펜던트 관계가 고정된다
            if (!p.HeldBy(h.ix)) UltNote("궁: 떠 있는 펜던트를 못 쥠");
        }

        public float LastInsertTilt { get; private set; } = -1f;       // 마지막 UltInsert가 입구 10cm 앞에서 잰 실제 기울기(도)
        public float LastInsertStandoff { get; private set; } = -1f;   // 그때 꼭대기 ↔ 입구 거리(m)

        // 궁: 쥔 펜던트 꼭대기를 열쇠 구멍 입구로 가져간다. 그림 위(+Y)를 홈 축에서 tiltDeg 기울인 채 입구 10cm 앞 → 1cm 앞.
        // 리그 손이 아니라 펜던트 그림이 이 자세가 되게 손 자세를 거꾸로 구한다 (쥔 동안 손 ↔ 그림 관계는 고정)
        public IEnumerator UltInsert(Hand h, float tiltDeg)
        {
            var ult = healer.Ult;
            var k = ult ? ult.Keyhole : null;
            var p = healer.Pendant;
            var cfg = healer.cfg;
            if (!k || !p.HeldBy(h.ix)) { UltNote("궁: 꽂을 열쇠 구멍이 없거나 펜던트를 안 쥠"); yield break; }
            Transform vis = p.visual ? p.visual.transform : p.transform;
            Transform ix = h.ix.transform;
            Quaternion relRot = Quaternion.Inverse(ix.rotation) * vis.rotation;
            Vector3 relPos = Quaternion.Inverse(ix.rotation) * (vis.position - ix.position);
            Vector3 side = Vector3.Cross(Vector3.up, k.Axis).normalized;
            Vector3 upAxis = Quaternion.AngleAxis(tiltDeg, side) * k.Axis;
            Quaternion visRot = Quaternion.LookRotation(Vector3.ProjectOnPlane(Vector3.up, upAxis).normalized, upAxis);
            Quaternion ixRot = visRot * Quaternion.Inverse(relRot);
            Vector3 IxPosFor(Vector3 top) => top - upAxis * cfg.ultPendantTop - ixRot * relPos;
            Quaternion BodyRot(Quaternion world) => Quaternion.Inverse(BodyYaw) * world;

            // 이미 입구 가까이면 자세 그대로 뒤로 먼저 뺀다 (돌리면서 빼다 꽂히지 않게)
            Vector3 topNow = vis.position + vis.up * cfg.ultPendantTop;
            if (Vector3.Distance(topNow, k.Mouth) < 0.06f)
                yield return Move(h, ToBody(ix.position - k.Axis * 0.1f), 0.2f);
            Quaternion r0 = h.rot, r1 = BodyRot(ixRot);
            yield return Move(h, ToBody(IxPosFor(k.Mouth - k.Axis * 0.10f)), 0.3f, t => h.rot = Quaternion.Slerp(r0, r1, t));
            h.rot = r1;
            yield return null;
            LastInsertTilt = Vector3.Angle(vis.up, k.Axis);
            LastInsertStandoff = Vector3.Distance(vis.position + vis.up * cfg.ultPendantTop, k.Mouth);
            yield return Move(h, ToBody(IxPosFor(k.Mouth - k.Axis * 0.01f)), 0.25f);
        }

        // 궁: 쥔 손을 홈 축 둘레로 deg만큼 seconds초에 비튼다 (입구를 중심으로 돌려 손이 홈에서 멀어지지 않게)
        public IEnumerator UltTwist(Hand h, float deg, float seconds)
        {
            var k = healer.Ult ? healer.Ult.Keyhole : null;
            if (!k) { UltNote("궁: 돌릴 열쇠 구멍이 없음"); yield break; }
            Transform ix = h.ix.transform;
            Vector3 pivot = k.Mouth, axis = k.Axis, p0 = ix.position;
            Quaternion r0 = ix.rotation;
            for (float t = 0f; ; t += Time.deltaTime)
            {
                float d = deg * (seconds > 0f ? Mathf.Clamp01(t / seconds) : 1f);
                Quaternion q = Quaternion.AngleAxis(d, axis);
                h.rot = Quaternion.Inverse(BodyYaw) * (q * r0);
                h.pos = ToBody(pivot + q * (p0 - pivot));
                ApplyHands();
                yield return null;
                if (t >= seconds) break;
            }
        }

        // 궁: 사슬 손 그립을 풀었다(0) 다시 쥔다(1)
        public IEnumerator UltRegrip(Hand h)
        {
            h.gripToggle = false;
            h.gripHold = false;
            yield return Frames(3);
            h.gripToggle = true;
            yield return Frames(3);
        }

        // 궁: 손을 문 반대 수평 방향으로 distance만큼 seconds초에 일정하게 당긴 뒤, 0.1초 쉬고 0.6초에 천천히 제자리로 (문 쪽이라 재끼기로 안 침)
        public IEnumerator UltYank(Hand h, float distance, float seconds)
        {
            var g = healer.Ult ? healer.Ult.Gate : null;
            if (!g) { UltNote("궁: 재낄 문이 없음"); yield break; }
            Vector3 away = Vector3.ProjectOnPlane(BodyPos - g.BottomCenter, Vector3.up).normalized;
            Vector3 awayBody = Quaternion.Inverse(BodyYaw) * away;
            Vector3 from = h.pos;
            yield return Move(h, from + awayBody * distance, seconds);
            yield return new WaitForSeconds(0.1f);
            yield return Move(h, from, 0.6f);
        }

        // 궁 전체 (U 키): 왼손 펜던트·오른손 빛으로 감싸기 → 떠 있는 펜던트 쥐기 → 꽂기 → 90° → 다시 쥐기 → 재끼기.
        // 감싸기 시작 → 마무리까지 걸린 초를 남긴다 (설계 목표 "7초 안팎"은 사람 손 속도라 검사가 아니라 정보)
        public bool LastUltFullFinale { get; private set; }
        public IEnumerator UltFull()
        {
            LastUltFullFinale = false;
            var ult = healer.Ult;
            var cfg = healer.cfg;
            if (!ult) yield break;
            yield return UltPrep(L, R);
            float t0 = Time.time;
            yield return UltWrap(R, -1, 1.2f);
            if (ult.Phase != UltPhase.Gate) { UltNote($"궁 전체: 궁이 시작 안 됨 ({ult.Phase})"); yield break; }
            yield return new WaitForSeconds(cfg.ultFloatTime);
            yield return UltGrabFloat(L);
            yield return UltInsert(L, 15f);
            for (float t = 0f; t < 0.3f && ult.Keyhole && !ult.Keyhole.Inserted; t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(cfg.ultInsertSnapTime + 0.05f);
            yield return UltTwist(L, 92f, 0.7f);
            for (float t = 0f; t < 0.3f && ult.Phase == UltPhase.Gate; t += Time.deltaTime) yield return null;
            if (ult.Phase != UltPhase.Chained) { UltNote($"궁 전체: 열쇠가 안 돌아감 ({ult.Phase})"); yield break; }
            for (float t = 0f; t < 3f && !(ult.Chains && ult.Chains.Coiled); t += Time.deltaTime) yield return null;
            yield return UltRegrip(L);
            StartCoroutine(UltYank(L, 0.3f, 0.15f));
            for (float t = 0f; t < 1.5f && ult.Phase != UltPhase.Finale; t += Time.deltaTime) yield return null;
            LastUltFullFinale = ult.Phase == UltPhase.Finale;
            UltNote(LastUltFullFinale ? $"궁 전체 {Time.time - t0:0.0}초 (감싸기 시작 → 마무리)" : $"궁 전체: 문이 안 열림 ({ult.Phase})");
            yield return new WaitForSeconds(0.8f);
        }

        // 빛손이 올린 판정 고리를 맨 위 → half 쪽(0 = 펜던트 +x 쪽 칸 0~8, 1 = 반대쪽 칸 17~9) → 맨 아래로 seconds초에 고르게 훑는다.
        // half가 -1이면 훑는 손과 같은 쪽 반원 (12/10 기획 "오른손으로 오른쪽 반원이잖아": 오른손이면 내가 볼 때 오른쪽). 판정은 어느 쪽 반이든 받는다
        // 리그 손이 아니라 빛 구슬 자리(AttachPoint)가 고리 위를 지나게 놓는다. stopDeg에서 멈추면 그 자리에 둔다. onFrame은 손을 놓을 때마다
        public IEnumerator UltWrap(Hand h, int half, float seconds, float stopDeg = 180f, Action onFrame = null)
        {
            var cfg = healer.cfg;
            var p = healer.Pendant;
            var hl = LightOf(h);
            Transform t = p.visual ? p.visual.transform : p.transform;
            if (half < 0) half = Vector3.Dot(t.right, head.transform.right) * (h == R ? 1f : -1f) >= 0f ? 0 : 1;
            float s = half == 0 ? 1f : -1f;
            Vector3 Normal()
            {
                Vector3 n = t.forward;
                return Vector3.Dot(n, head.transform.position - t.position) < 0f ? -n : n;
            }
            Vector3 Pt(float deg)
            {
                float r = deg * Mathf.Deg2Rad;
                Vector3 c = t.position + t.up * cfg.ultWrapRaise;
                return c + cfg.ultWrapRadius * (Mathf.Sin(r) * s * t.right + Mathf.Cos(r) * t.up);
            }
            // 손바닥이 고리 쪽, 손목은 half 바깥쪽 (촬영 2회 자세)
            void Aim() { h.rot = Quaternion.Inverse(BodyYaw) * Quaternion.LookRotation(-s * t.right, Normal()); ApplyHands(); }
            Vector3 BodyFor(Vector3 attachWorld) => ToBody(attachWorld - (hl.AttachPoint.position - h.ix.transform.position));
            void Place(Vector3 attachWorld) { Aim(); h.pos = BodyFor(attachWorld); ApplyHands(); }

            // 고리 위·눈 쪽으로 돌아 들어가 맨 위에 내린다 (오는 길에 다른 칸을 안 스치게)
            Aim();
            yield return Move(h, BodyFor(Pt(0f) + t.up * 0.07f + Normal() * 0.06f), 0.3f);
            yield return Move(h, BodyFor(Pt(0f)), 0.15f);
            for (float tt = 0f; ; tt += Time.deltaTime)
            {
                float deg = seconds > 0f ? 180f * Mathf.Clamp01(tt / seconds) : 180f;
                bool last = deg >= stopDeg || deg >= 180f;
                Place(Pt(Mathf.Min(deg, stopDeg)));
                onFrame?.Invoke();
                yield return null;
                if (last) break;
            }
            Place(Pt(Mathf.Min(180f, stopDeg)));
            onFrame?.Invoke();
            yield return null;
            onFrame?.Invoke();
        }

        // T/Y) 앞쪽 허수아비가 지금 공격한다 (T: 얇은 선 = 패링 가능, Y: 패링 불가)
        public HealerDefenseResult EnemyAttack(bool parryable)
        {
            Transform src = null;
            float best = float.MaxValue;
            foreach (var d in FindObjectsByType<HealerTestDummy>(FindObjectsSortMode.None))
            {
                float dist = Vector3.Distance(d.transform.position, BodyPos);
                if (dist < best) { best = dist; src = d.transform; }
            }
            return AttackFrom(src, parryable, "적");
        }

        // 적 공격이 지금 닿는다 → 가드 판정 (허수아비 T/Y, 슬라임 점프)
        public HealerDefenseResult AttackFrom(Transform src, bool parryable, string who)
        {
            if (!healer || !healer.Ready) return HealerDefenseResult.None;
            Vector3 from = src ? src.position : ToWorld(new Vector3(0f, 0f, 4f));
            var result = healer.ResolveAttack(new HealerAttack
            {
                parryable = parryable,
                source = src,
                sourcePosition = from,
                hitTime = Time.time,
            });
            Note($"{who} 공격({(parryable ? "패링 가능" : "패링 불가")}) → {ResultText(result)}");
            return result;
        }

        // G) 빛손 불꽃 시안 바꾸기. 이미 켜진 빛은 그대로, 다음에 켤 때부터 바뀐다
        public int OrbLookCount => orbLooks.Length + (devOrbVisual ? 1 : 0);
        public string OrbLookName(int i)
        {
            if (i < orbLooks.Length)
            {
                var g = orbLooks[i] ? orbLooks[i].GetComponent<HealerOrbGlow>() : null;
                return g && g.displayName != "" ? g.displayName : (orbLooks[i] ? orbLooks[i].name : "?");
            }
            return "임시 금색 공";
        }

        public void SetOrbLook(int i)
        {
            if (!healer || OrbLookCount == 0) return;
            lookIndex = ((i % OrbLookCount) + OrbLookCount) % OrbLookCount;
            var prefab = lookIndex < orbLooks.Length ? orbLooks[lookIndex] : devOrbVisual;
            healer.orbVisualPrefab = prefab;   // 손이 Setup 때 복사해 가므로 손에도 직접 넣는다
            if (healer.RightHand) healer.RightHand.orbVisualPrefab = prefab;
            if (healer.LeftHand) healer.LeftHand.orbVisualPrefab = prefab;
        }

        void NextOrbLook()
        {
            if (OrbLookCount == 0) { Note("빛 시안이 없다 (메뉴 BladeTrail > Healer > 3으로 씬 다시 만들기)"); return; }
            SetOrbLook(lookIndex + 1);
            bool lit = healer && ((healer.RightHand && healer.RightHand.IsLit) || (healer.LeftHand && healer.LeftHand.IsLit));
            Note($"빛 시안 → {OrbLookName(lookIndex)}{(lit ? " (켜진 빛은 놓았다 다시 켜면 바뀜)" : "")}");
        }

        public void SetPitch(float degrees)
        {
            pitch = Mathf.Clamp(degrees, -80f, 80f);
            head.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        // 0) 슬라임 들판 ↔ 캠프. 들판은 캠프 북쪽 z 27~58 (플레이어가 들판 안에 있어야 슬라임이 쫓아온다)
        public static readonly Vector3 MeadowSpot = new(0f, 0f, 30f);
        Vector3 campSpot;
        Quaternion campYaw = Quaternion.identity;
        bool atMeadow;

        public void ToggleMeadow()
        {
            if (!atMeadow)
            {
                campSpot = origin.transform.position;
                campYaw = origin.transform.rotation;
                Teleport(MeadowSpot, Quaternion.identity);
                atMeadow = true;
                Note("슬라임 들판으로 (0: 캠프로)");
            }
            else
            {
                Teleport(campSpot, campYaw);
                atMeadow = false;
                Note("캠프로");
            }
        }

        // 발 위치로 옮기고 땅 높이에 맞춘다. 고개는 수평으로
        public void Teleport(Vector3 feet, Quaternion yaw)
        {
            var o = origin.transform;
            if (GroundAt(feet, out float y, 60f)) feet.y = y;
            o.SetPositionAndRotation(feet, Quaternion.Euler(0f, yaw.eulerAngles.y, 0f));
            pitch = 0f;
            head.transform.localRotation = Quaternion.identity;
        }

        static string ResultText(HealerDefenseResult r) =>
            r == HealerDefenseResult.Parried ? "패링!" : r == HealerDefenseResult.Nullified ? "무효" : r == HealerDefenseResult.Blocked ? "막음" : "맞음";

        // ───────────── 화면 표시 ─────────────
        public void Note(string msg)
        {
            log.Add($"{Time.time:0.0}  {msg}");
            if (log.Count > 9) log.RemoveAt(0);
        }

        void OnLog(string msg, string stack, LogType type)
        {
            foreach (var p in LogPrefixes)
                if (msg.StartsWith(p, StringComparison.Ordinal)) { Note(type == LogType.Log ? msg : $"({type}) {msg}"); return; }
            if (type == LogType.Exception || type == LogType.Error) Note($"({type}) {msg}");
        }

        void OnSlash(HandLight hand, Vector3 pos, Vector3 dir, int stage, Vector3 up) =>
            Note($"{(hand.isRight ? "오른손" : "왼손")} 검기 {stage}단계");

        void OnSelectEntered(SelectEnterEventArgs a)
        {
            var who = a.interactorObject.handedness == InteractorHandedness.Left ? "왼손" : "오른손";
            if (a.interactableObject is LightSpear) Note($"{who} 창 쥠");
            else if (healer && healer.Pendant && a.interactableObject.transform == healer.Pendant.transform) Note($"{who} 펜던트 쥠");
        }

        GUIStyle style;

        void OnGUI()
        {
            style ??= new GUIStyle(GUI.skin.label) { fontSize = 13, richText = true };
            GUILayout.BeginArea(new Rect(10, 10, 430, Screen.height - 20), GUI.skin.box);
            GUILayout.Label("<b>힐러 키보드 테스트</b>  (R: 처음 상태로)", style);
            GUILayout.Label("K: 본게임 장갑 흉내 → " + (TeamGlove == 0 ? "끔" : TeamGlove == 1 ? "장갑만 (고치기 전)" : "장갑 + 쥐는 자세 (지금 본게임)"), style);
            GUILayout.Label(
                "보기 우클릭+마우스  걷기 WASD\n" +
                "오른손 그립 좌클릭(누르는 동안) / F(켜고 끄기)  트리거 E\n" +
                "왼손 그립 Q(켜고 끄기)  트리거 C\n" +
                "손 움직이기 X(오른손)·Z(왼손) 누른 채 마우스, V도 누르면 앞뒤, 휠 앞뒤\n" +
                "1 검기  2 창 만들기(떠 있으면 2 한 번 더 = 잡기)  3 창 던지기  4 성호  5 빛 나눠주기\n" +
                "6 가드 켜기/끄기  7 펜던트 바꿔 쥐기  8 기도  9 성호+기도\n" +
                "T 적 공격(패링 가능)  Y 적 공격(패링 불가)\n" +
                "U 궁 전체 (감싸기 → 열쇠 → 사슬 → 재끼기 → 빛 통로)\n" +
                "0 슬라임 들판 ↔ 캠프 (슬라임은 들판 안에서만 쫓아온다)" + "\n" +
                $"G 빛 시안 바꾸기 (지금: {(OrbLookCount > 0 ? OrbLookName(lookIndex) : "없음")})", style);

            if (healer && healer.Ready)
            {
                var p = healer.Pendant;
                GUILayout.Label(
                    $"오른손 {HandText(healer.RightHand, R)}\n" +
                    $"왼손   {HandText(healer.LeftHand, L)}\n" +
                    $"가드 {(healer.Guard && healer.Guard.IsUp ? "<color=#77ccff>펼침</color>" : "접힘")}" +
                    $"   펜던트 쥔 손 {(p ? p.HandCount : 0)}" +
                    $"{(p && p.PrayerCharged ? "   <color=#ffdd66>기도 가능</color>" : "")}" +
                    $"{(p && p.OnCooldown ? "   힐 대기" : "")}" +
                    $"{(Busy ? $"\n<color=#aaaaaa>{macroName} 하는 중…</color>" : "")}", style);
            }
            else GUILayout.Label("힐러 준비 중…", style);

            foreach (var line in log) GUILayout.Label(line, style);
            GUILayout.EndArea();
        }

        static string HandText(HandLight hl, Hand h)
        {
            if (!hl) return "-";
            string grip = h.Grip ? "그립" : "    ";
            string light = hl.IsLit ? $"<color=#ffdd66>빛 {hl.Stage}단계</color>" : "빈손";
            return $"{grip}  {light}  속도 {hl.SwingSpeed:0.0}m/s";
        }
    }
}
