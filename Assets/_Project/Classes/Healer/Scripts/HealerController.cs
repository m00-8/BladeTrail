using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BladeTrail.Healer
{
    // 힐러 한 명을 통째로 묶는다. PF_Healer 프리팹의 루트에 두고 XR Origin 아래(또는 씬 아무 곳)에 놓으면,
    // 시작할 때 리그에서 머리와 양손 Interactor를 찾아 빛손, 펜던트, 성호, 기도, 가드를 붙인다.
    // 칸을 직접 채우면 그걸 쓰고, 비어 있으면 자동으로 찾거나 임시 모양으로 만든다.
    [DefaultExecutionOrder(-50)]
    public class HealerController : MonoBehaviour
    {
        public HealerConfig cfg;

        [Header("리그 (비우면 자동으로 찾음)")]
        public XROrigin xrOrigin;
        public Transform head;
        public XRBaseInputInteractor rightInteractor, leftInteractor;
        [Tooltip("손 모델의 새끼손가락 쪽 손날 위치(빈 오브젝트). 비우면 설정의 추정값")]
        public Transform rightPinkyEdge, leftPinkyEdge;

        [Header("모양 (비우면 임시 모양)")]
        public GameObject orbVisualPrefab;
        public GameObject slashVisualPrefab;
        public GameObject spearVisualPrefab;
        [Tooltip("펜던트 프리팹 (12/9부터 VFX/Pendant/PF_HealerPendant: 루트 구 콜라이더 + 자식 HealerPendantVisual). Rigidbody·XR Grab Interactable은 없으면 붙인다. 비우면 큐브 십자가")]
        public GameObject pendantPrefab;
        [Tooltip("빛의 막(원판). 비우면 납작한 원기둥")]
        public GameObject barrierPrefab;
        public GameObject healBeamPrefab;
        [Tooltip("빛 꼬리·빛 실 머티리얼 (파티클/Unlit 계열, 가산 혼합 권장). 비우면 꼬리와 실을 끈다")]
        public Material trailMaterial;

        public Transform Origin => xrOrigin ? xrOrigin.transform : null;
        public Transform Head => head;
        public HandLight RightHand { get; private set; }
        public HandLight LeftHand { get; private set; }
        public HandLight DominantHand => cfg && cfg.rightHanded ? RightHand : LeftHand;
        public HandLight OffHand => cfg && cfg.rightHanded ? LeftHand : RightHand;
        public Pendant Pendant { get; private set; }
        public PinkyGuard Guard { get; private set; }
        public HealerUlt Ult { get; private set; }   // 12/9 궁 "천상의 문"
        public float Gauge { get; private set; }
        public bool HealOnCooldown => Time.time < healReadyAt;

        float healReadyAt;

        public bool Ready { get; private set; }

        // 리그를 코드로 만드는 팀도 있어서(TrailXR처럼) 최대 5초까지 손이 생기길 기다린다
        System.Collections.IEnumerator Start()
        {
            if (!cfg) { Debug.LogError("[Healer] HealerConfig가 비어 있음", this); yield break; }
            float giveUp = Time.time + 5f;
            while (!Bind(Time.time >= giveUp))
            {
                if (Time.time >= giveUp) yield break;
                yield return null;
            }
            BuildPendant();
            BuildHands();
            BuildSkills();
            Ready = true;
        }

        void OnEnable()
        {
            HandLight.SlashReleased += OnSlashReleased;
            HandLight.SpearDrawn += OnSpearDrawn;
        }

        void OnDisable()
        {
            HandLight.SlashReleased -= OnSlashReleased;
            HandLight.SpearDrawn -= OnSpearDrawn;
        }

        void Update()
        {
            if (Ready && Pendant) Pendant.OnCooldown = HealOnCooldown;
        }

        // ---------- 리그 찾기 ----------
        bool Bind(bool logFailure)
        {
            if (!xrOrigin) xrOrigin = GetComponentInParent<XROrigin>();
            if (!xrOrigin) xrOrigin = FindAnyObjectByType<XROrigin>();
            if (!head) head = xrOrigin && xrOrigin.Camera ? xrOrigin.Camera.transform : (Camera.main ? Camera.main.transform : null);
            if (xrOrigin)
            {
                if (!rightInteractor) rightInteractor = FindHand(InteractorHandedness.Right);
                if (!leftInteractor) leftInteractor = FindHand(InteractorHandedness.Left);
            }
            if (!head || !rightInteractor || !leftInteractor)
            {
                if (logFailure) Debug.LogError($"[Healer] 리그 연결 실패: 머리={(head ? "O" : "X")}, 오른손={(rightInteractor ? "O" : "X")}, 왼손={(leftInteractor ? "O" : "X")}. " +
                               "XR Origin 아래 손 Interactor의 Handedness가 Left/Right로 되어 있는지 확인", this);
                return false;
            }
            return true;
        }

        // 손에 붙은 잡기용 Interactor를 고른다: Direct > Near-Far > 그 밖 (텔레포트용 레이는 제외)
        XRBaseInputInteractor FindHand(InteractorHandedness side)
        {
            XRBaseInputInteractor best = null;
            int bestScore = 0;
            foreach (var i in xrOrigin.GetComponentsInChildren<XRBaseInputInteractor>(true))
            {
                if (i.handedness != side) continue;
                int score = i is XRDirectInteractor ? 3 : i is NearFarInteractor ? 2 : i is XRRayInteractor ? 0 : 1;
                if (score > bestScore) { best = i; bestScore = score; }
            }
            return best;
        }

        // ---------- 펜던트 ----------
        void BuildPendant()
        {
            var mount = new GameObject("PendantMount").AddComponent<PendantMount>();
            mount.transform.SetParent(transform, false);
            mount.cfg = cfg;
            mount.head = head;

            var socketGo = new GameObject("SocketAttach");
            socketGo.SetActive(false);
            socketGo.transform.SetParent(mount.transform, false);
            var trigger = socketGo.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = 0.06f;
            var socket = socketGo.AddComponent<XRSocketInteractor>();
            socket.interactionManager = DominantInteractor.interactionManager;
            socket.interactionLayers = DominantInteractor.interactionLayers;
            socket.showInteractableHoverMeshes = false;
            socket.recycleDelayTime = 0.08f;
            socketGo.SetActive(true);

            GameObject go;
            if (pendantPrefab)
            {
                go = Instantiate(pendantPrefab);
                go.SetActive(false);
            }
            else go = MakePlaceholderPendant();
            go.name = "Pendant";
            go.transform.SetParent(transform, true);
            go.transform.SetPositionAndRotation(socketGo.transform.position, socketGo.transform.rotation);

            var rb = go.GetComponent<Rigidbody>();
            if (!rb) rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            var grab = go.GetComponent<XRGrabInteractable>();
            if (!grab) grab = go.AddComponent<PendantGrab>();   // 12/9 먼저 쥔 손은 아래 팔을 쥐고 십자가가 주먹 위로 선다
            if (grab is PendantGrab pg) pg.cfg = cfg;
            grab.interactionManager = DominantInteractor.interactionManager;
            grab.interactionLayers = DominantInteractor.interactionLayers;
            grab.selectMode = InteractableSelectMode.Multiple;   // 두 손 기도
            grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
            grab.useDynamicAttach = true;
            grab.throwOnDetach = false;

            Pendant = go.GetComponent<Pendant>();
            if (!Pendant) Pendant = go.AddComponent<Pendant>();
            Pendant.cfg = cfg;
            Pendant.socket = socket;
            if (!Pendant.crossLight) Pendant.crossLight = MakeLight(go.transform, "CrossLight", new Color(1f, 0.93f, 0.75f), 0.6f);
            if (!Pendant.gemLight) Pendant.gemLight = MakeLight(go.transform, "GemLight", new Color(0.6f, 0.8f, 1f), 0.3f);
            // 12/9 진짜 펜던트 모양(PF_HealerPendant)이면 광채는 Pendant가, 끈은 PendantCord가 목 둘레에 건다
            if (!Pendant.visual) Pendant.visual = go.GetComponentInChildren<HealerPendantVisual>(true);
            if (Pendant.visual)
            {
                var cord = go.GetComponent<PendantCord>();
                if (!cord) cord = go.AddComponent<PendantCord>();
                cord.pendant = Pendant;
                cord.mount = mount;
                cord.visual = Pendant.visual;
            }

            var heal = go.GetComponent<PrayerHeal>();
            if (!heal) heal = go.AddComponent<PrayerHeal>();
            heal.healer = this;

            IgnoreMyBody(go.transform);
            go.SetActive(true);
        }

        GameObject MakePlaceholderPendant()
        {
            var go = new GameObject("Pendant");
            go.SetActive(false);
            var col = go.AddComponent<SphereCollider>();
            col.radius = 0.08f;   // 모델보다 크게: 두 손으로 잡기 쉽게
            AddBar(go.transform, new Vector3(0f, 0.01f, 0f), new Vector3(0.015f, 0.09f, 0.01f));
            AddBar(go.transform, new Vector3(0f, 0.025f, 0f), new Vector3(0.055f, 0.015f, 0.01f));
            var grab = go.AddComponent<PendantGrab>();
            grab.colliders.Add(col);   // 잡기 판정은 이 구 하나만
            return go;
        }

        static void AddBar(Transform parent, Vector3 pos, Vector3 scale)
        {
            var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyImmediate(bar.GetComponent<Collider>());   // XRI가 콜라이더를 모으기 전에 바로 지운다
            bar.transform.SetParent(parent, false);
            bar.transform.localPosition = pos;
            bar.transform.localScale = scale;
        }

        static Light MakeLight(Transform parent, string name, Color color, float range)
        {
            var lg = new GameObject(name);
            lg.transform.SetParent(parent, false);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = 0.3f;
            l.shadows = LightShadows.None;
            return l;
        }

        // ---------- 손 ----------
        XRBaseInputInteractor DominantInteractor => cfg.rightHanded ? rightInteractor : leftInteractor;

        void BuildHands()
        {
            RightHand = MakeHand("RightHandLight", rightInteractor, true, rightPinkyEdge);
            LeftHand = MakeHand("LeftHandLight", leftInteractor, false, leftPinkyEdge);
            RightHand.otherHand = LeftHand;
            LeftHand.otherHand = RightHand;
        }

        HandLight MakeHand(string name, XRBaseInputInteractor interactor, bool isRight, Transform pinky)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            var h = go.AddComponent<HandLight>();
            h.interactor = interactor;
            h.isRight = isRight;
            h.cfg = cfg;
            h.pendant = Pendant;
            h.origin = Origin;
            h.orbVisualPrefab = orbVisualPrefab;
            h.pinkyEdge = pinky;
            if (trailMaterial)
            {
                var trail = go.AddComponent<LightTrail>();
                trail.hand = h;
                trail.material = trailMaterial;
            }
            go.SetActive(true);
            return h;
        }

        // ---------- 스킬 ----------
        void BuildSkills()
        {
            var cross = gameObject.AddComponent<SignOfCross>();
            cross.healer = this;

            Guard = gameObject.AddComponent<PinkyGuard>();
            Guard.cfg = cfg;
            Guard.healer = this;
            Guard.rightHand = RightHand;
            Guard.leftHand = LeftHand;
            Guard.head = head;
            Guard.barrier = MakeBarrier();

            Ult = gameObject.AddComponent<HealerUlt>();
            Ult.healer = this;

            if (trailMaterial)
            {
                var thread = gameObject.AddComponent<LightThread>();
                thread.healer = this;
                thread.material = trailMaterial;
            }
        }

        Transform MakeBarrier()
        {
            GameObject go;
            if (barrierPrefab) go = Instantiate(barrierPrefab, transform);
            else
            {
                go = new GameObject("Barrier");
                go.transform.SetParent(transform, false);
                var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                DestroyImmediate(disc.GetComponent<Collider>());
                disc.transform.SetParent(go.transform, false);
                disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // 원판 면이 앞을 보게
                disc.transform.localScale = new Vector3(0.8f, 0.004f, 0.8f);    // 지름 0.8m
                MakeLight(go.transform, "BarrierLight", new Color(1f, 0.92f, 0.7f), 1.5f).intensity = 1.2f;
            }
            go.name = "Barrier";
            go.SetActive(false);
            return go.transform;
        }

        // 펜던트가 내 몸(캐릭터 컨트롤러 등)과 물리로 부딪히지 않게.
        // 트리거 콜라이더(손 Interactor 판정)는 건드리지 않는다: 무시하면 손이 펜던트를 못 찾는다
        public void IgnoreMyBody(Transform thing)
        {
            if (!thing) return;
            var mine = thing.GetComponentsInChildren<Collider>(true);
            foreach (var root in new[] { Origin, transform })   // PF_Healer가 XR Origin 밖에 있어도 펜던트끼리는 무시
            {
                if (!root) continue;
                foreach (var b in root.GetComponentsInChildren<Collider>(true))
                    foreach (var a in mine)
                        if (a && b && a != b && !b.isTrigger && !b.transform.IsChildOf(thing)) Physics.IgnoreCollision(a, b);
            }
        }

        // 내 몸·손·펜던트·힐러가 만든 것인가 (검기와 조준이 자기 자신을 맞히지 않게)
        public bool IsOwn(Transform t) => t && ((Origin && t.IsChildOf(Origin)) || t.IsChildOf(transform));

        // ---------- 이벤트 ----------
        bool IsMine(HandLight h) => h && (h == RightHand || h == LeftHand);

        void OnSlashReleased(HandLight hand, Vector3 pos, Vector3 dir, int stage, Vector3 up)
        {
            if (!IsMine(hand)) return;
            LightSlash.Spawn(this, hand, pos, dir, stage, up, slashVisualPrefab);
        }

        IXRSelectInteractable OnSpearDrawn(HandLight hand, int stage)
        {
            if (!IsMine(hand)) return null;
            return LightSpear.Create(this, hand, stage, spearVisualPrefab);
        }

        public void OnSlashHit(HandLight hand)
        {
            AddGauge(cfg.gaugeOnHit);
            HealerHaptics.Pulse(hand, 0.3f, 0.05f);
        }

        public void OnSpearHit(HandLight hand)
        {
            AddGauge(cfg.gaugeOnHit * 2f);
            HealerHaptics.Pulse(hand, 0.6f, 0.1f);
        }

        public void SetGauge(float value)
        {
            float prev = Gauge;
            Gauge = Mathf.Clamp(value, 0f, cfg.gaugeMax);
            if (Pendant) Pendant.SetGauge01(Gauge / cfg.gaugeMax);
            if (prev < cfg.gaugeMax && Gauge >= cfg.gaugeMax && Ult) Ult.NotifyGaugeFull();   // 12/9 궁: 가득 차는 순간 진동 두 번 + 종소리
        }

        // 얻는 게이지에는 배수(cfg.gaugeGainMul)를 곱한다. 빼는 값과 되돌려 주는 값(RefundGauge)은 그대로
        public void AddGauge(float amount) => SetGauge(Gauge + (amount > 0f ? amount * cfg.gaugeGainMul : amount));
        public void RefundGauge(float amount) => SetGauge(Gauge + amount);

        public void StartHealCooldown(float seconds) => healReadyAt = Time.time + seconds;

        public void PlayHealBeam()
        {
            if (!head) return;
            Vector3 top = head.position + Vector3.up * 1.2f;
            GameObject fx;
            if (healBeamPrefab) fx = Instantiate(healBeamPrefab, top, Quaternion.identity);
            else
            {
                fx = new GameObject("HealBeam");
                fx.transform.position = top;
                var l = fx.AddComponent<Light>();
                l.type = LightType.Spot;
                l.spotAngle = 40f;
                l.range = 3f;
                l.intensity = 4f;
                l.color = new Color(1f, 0.9f, 0.6f);
                fx.transform.rotation = Quaternion.LookRotation(Vector3.down);
            }
            Destroy(fx, 1.2f);
        }

        // Core가 들어오면 적이 공격 타이밍(hitTime)에 이걸 부르도록 어댑터에서 연결한다
        // 12/9 궁: Gate~문 열림 동안 정면 공격은 무효, 궁 동안 가드 결과는 무시 (PinkyGuard는 안 고침)
        public HealerDefenseResult ResolveAttack(HealerAttack attack)
        {
            if (Ult && Ult.BlocksFront(attack)) return HealerDefenseResult.Nullified;
            if (Ult && Ult.LocksGuard) return HealerDefenseResult.None;
            return Guard ? Guard.TryDefend(attack) : HealerDefenseResult.None;
        }
    }
}
