using System;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BladeTrail.Healer
{
    // 한 손의 빛손 상태. 왼손, 오른손에 하나씩 둔다.
    // 빈손으로 그립 → (주손) 빛 구슬을 만들어 손에 쥐어 준다 → 쥘수록 단계가 오른다 → 놓으면 검기/흩어짐/흡수.
    // 반대손은 주손 빛에 닿은 채 그립을 쥐어야 빛을 나눠 받는다.
    [DefaultExecutionOrder(50)]   // XRInteractionManager(-105)가 이번 프레임 잡기를 끝낸 뒤 판정한다
    public class HandLight : MonoBehaviour
    {
        public static readonly List<HandLight> All = new();

        // 검기 발사 (손, 발사 위치, 방향, 단계, 손등 위쪽). LightSlash 쪽에서 구독한다
        public static event Action<HandLight, Vector3, Vector3, int, Vector3> SlashReleased;
        // 창 내려 긋기 완성 (손, 단계) → 구독자(LightSpear)가 창을 만들어 돌려준다.
        // 12/7 38차부터 cfg.spearFloat면 창은 그은 자리에 떠 있고 이 손이 쥐지 않는다(그립을 놓았다 창에 대고 다시 쥐면 XRI가 잡는다). 끄면 예전처럼 이 손이 바로 쥔다.
        // 구독자가 없으면 판정 자체를 하지 않는다
        public static event Func<HandLight, int, IXRSelectInteractable> SpearDrawn;

        [Header("연결 (Core 리그에서 받기)")]
        public XRBaseInputInteractor interactor;
        [Tooltip("오른손이면 켠다")]
        public bool isRight = true;
        public HealerConfig cfg;
        public HandLight otherHand;
        public Pendant pendant;
        [Tooltip("XR Origin. 비우면 부모에서 찾는다. 손 속도를 몸 이동과 분리하는 데 쓴다")]
        public Transform origin;
        [Tooltip("빛이 놓일 손바닥 위치. 비우면 Interactor의 Attach Transform")]
        public Transform attachPoint;
        [Tooltip("빛 이펙트 프리팹(파티클, Light 포함 가능). 지름 0.1m 기준으로 만든다")]
        public GameObject orbVisualPrefab;
        [Tooltip("새끼손가락 쪽 손날 위치. 손 모델에 빈 오브젝트로 두고 눈으로 맞춘다")]
        public Transform pinkyEdge;

        public XRBaseInputInteractor Interactor => interactor;
        public Transform HandTransform => interactor ? interactor.transform : transform;
        public Transform AttachPoint => attachPoint ? attachPoint : (interactor && interactor.attachTransform ? interactor.attachTransform : HandTransform);
        public bool IsDominant => cfg && cfg.rightHanded == isRight;
        public LightOrb Orb { get; private set; }
        public bool IsLit => Orb && !Orb.Consumed;
        public int Stage => IsLit ? Orb.Stage : -1;
        // 지금 팔을 휘두르는 속도(m/s, 몸 이동 제외). 빛 꼬리 색 바꾸기에 쓴다
        public float SwingSpeed => cfg ? velocity.Average(cfg.velocityWindow).magnitude : 0f;
        public Vector3 PinkyEdgePosition => pinkyEdge ? pinkyEdge.position : HandTransform.TransformPoint(cfg.pinkyLocalOffset);
        // 성호를 긋는 중에는 창 판정을 끈다 (SignOfCross가 켠다)
        public bool SuppressSpear { get; set; }
        // 12/9 궁: 반 감싸기 동안 창 판정을 끈다 (HealerUlt가 켠다). SuppressSpear는 성호가 매 프레임 덮어써서 따로 둔다
        public bool UltSpearBlock { get; set; }
        // 12/9 궁: Gate~끝 동안 빈손 그립 빛 켜기·바꿔 쥐기·창을 막는다 (HealerUlt가 켠다)
        public bool UltLock { get; set; }
        // 38차 3회: 마지막으로 빛을 놓을 때 잰 손 속도(m/s)와 그 속도를 잰 시간 폭(초). 폭 0 = 잴 손 위치가 모자랐다 (자체 시험용)
        public float LastReleaseSpeed { get; private set; } = -1f;
        public float LastReleaseSpan { get; private set; } = -1f;

        bool pressPending;        // 이번 프레임에 그립이 눌림 → LateUpdate에서 판정
        bool spentUntilRelease;   // 빛을 의식(성호 등)에 썼거나 바꿔 쥐었음 → 그립 놓을 때까지 아무 일도 안 함
        bool holdingManually;     // 펜던트나 창을 스크립트로 쥐여 줬음 → 그립을 놓을 때 직접 놓는다
        float chargeTime, nextSustainBuzz;
        Vector3 spearAnchor;
        readonly VelocityBuffer velocity = new(32);

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }

        void OnDisable()
        {
            All.Remove(this);
            if (Orb) DropOrb(0);
        }

        void Start()
        {
            if (!origin)
            {
                var xr = GetComponentInParent<XROrigin>();
                origin = xr ? xr.transform : null;
            }
            if (!cfg) Debug.LogError("[HandLight] HealerConfig가 비어 있음", this);
            if (!interactor) Debug.LogError("[HandLight] Interactor가 비어 있음", this);
        }

        void Update()
        {
            if (!interactor || !cfg) return;
            var grip = interactor.selectInput;

            if (grip.ReadWasPerformedThisFrame()) pressPending = true;

            if (!grip.ReadIsPerformed())
            {
                pressPending = false;
                OnGripReleased();
                return;
            }

            velocity.Record(LocalPos(HandTransform.position), Time.time);

            if (IsLit)
            {
                chargeTime += Time.deltaTime;
                UpdateStage();
                CheckSpearDraw();
            }
        }

        // XRI가 이번 프레임 잡기를 끝낸 다음 '빈손이었는지' 본다
        void LateUpdate()
        {
            if (!pressPending || !interactor || !cfg) return;
            pressPending = false;
            if (interactor.hasSelection || spentUntilRelease || Orb || UltLock) return;

            if (IsDominant) Ignite();
            else if (otherHand && otherHand.IsLit &&
                     Vector3.Distance(AttachPoint.position, otherHand.Orb.transform.position) <= cfg.shareRadius)
                Ignite();   // 주손 빛에 닿은 채 쥐었다 → 나눠 받기
        }

        void Ignite()
        {
            Orb = LightOrb.Create(this, cfg, orbVisualPrefab);
            interactor.StartManualInteraction((IXRSelectInteractable)Orb);
            if (!interactor.isPerformingManualInteraction)   // 잡기가 막힘(레이어 등)
            {
                Destroy(Orb.gameObject);
                Orb = null;
                return;
            }
            chargeTime = 0f;
            Orb.SetStage(0);
            spearAnchor = LocalPos(HandTransform.position);
            HealerAudio.Play("SFX_LightOn", AttachPoint.position, 0.6f);
        }

        void UpdateStage()
        {
            int s = chargeTime >= cfg.stage3 ? 3 : chargeTime >= cfg.stage2 ? 2 : chargeTime >= cfg.stage1 ? 1 : 0;
            if (s != Orb.Stage)
            {
                Orb.SetStage(s);
                HealerHaptics.StageUp(this, cfg, s);
            }
            if (s >= 3 && Time.time >= nextSustainBuzz)
            {
                HealerHaptics.Pulse(this, cfg.stage3HoldHaptic, 0.1f);
                nextSustainBuzz = Time.time + 0.1f;
            }
        }

        // 그립을 쥔 채, 천천히, 곧게 아래로 내리면 창
        void CheckSpearDraw()
        {
            if (SuppressSpear || UltSpearBlock || UltLock || Orb.Stage < cfg.spearMinStage || SpearDrawn == null) { spearAnchor = LocalPos(HandTransform.position); return; }

            Vector3 p = LocalPos(HandTransform.position);
            Vector3 d = p - spearAnchor;
            float down = -d.y;
            float lateral = new Vector2(d.x, d.z).magnitude;
            float speed = velocity.Average(cfg.velocityWindow).magnitude;

            bool movedUp = d.y > 0.02f;
            bool notStraight = lateral > Mathf.Max(0.06f, down * cfg.spearLateralRatio);
            bool tooFast = speed > cfg.spearMaxSpeed;
            if (movedUp || notStraight || tooFast) { spearAnchor = p; return; }

            if (down < cfg.spearDrawDistance) return;

            // 빛을 먼저 손에서 떼야 창을 쥘 수 있다 (손은 한 번에 하나만 Select)
            int stage = Orb.Stage;
            DropOrb(0);
            spentUntilRelease = true;
            var spear = SpearDrawn(this, stage);
            if (spear != null && !cfg.spearFloat) HoldManually(spear);   // 38차: 떠 있는 창은 쥐여 주지 않는다
        }

        void HoldManually(IXRSelectInteractable target)
        {
            interactor.StartManualInteraction(target);
            holdingManually = interactor.isPerformingManualInteraction;
        }

        // 트리거(Activate): 펜던트에 대고 있으면 빛을 스며들게 하고 그 손으로 펜던트를 쥔다
        public void OnOrbActivated()
        {
            if (UltLock || !IsLit || !pendant || !IsNearPendant()) return;
            var target = pendant.transform;
            DropOrb(2, target);
            spentUntilRelease = true;
            HoldManually(pendant.Grab);
            pendant.OnLightAbsorbed(this);
        }

        // 이 손이 쥔 것을 놓는다 (궁의 강제 놓기)
        // 수동 잡기(바꿔 쥐기로 쥔 펜던트·창)면 수동 잡기를 끝낸다 — SelectExit만 하면 수동 잡기가 남아 다시 잡힌다.
        // 아니면 쥔 것을 SelectExit (빛 구슬은 빼고). 그립은 눌린 채라 StateChange 손은 다른 걸 다시 잡지 않는다
        public void ReleaseHeld()
        {
            if (!interactor) return;
            if (holdingManually)
            {
                holdingManually = false;
                if (interactor.isPerformingManualInteraction) interactor.EndManualInteraction();
                return;
            }
            var mgr = interactor.interactionManager;
            if (!mgr || !interactor.hasSelection) return;
            var held = new List<IXRSelectInteractable>(interactor.interactablesSelected);
            foreach (var it in held)
                if (!(Orb && ReferenceEquals(it, (IXRSelectInteractable)Orb))) mgr.SelectExit((IXRSelectInteractor)interactor, it);
        }

        // 성호, 궁 같은 의식에 빛을 썼을 때. 그립을 놓아도 아무 일도 없게 된다
        public void Consume()
        {
            if (!IsLit) return;
            DropOrb(0);
            spentUntilRelease = true;
        }

        void OnGripReleased()
        {
            if (holdingManually)
            {
                holdingManually = false;   // 창이면 여기서 놓는 순간 XRI가 던진다(Throw On Detach)
                if (interactor.isPerformingManualInteraction) interactor.EndManualInteraction();
            }
            spentUntilRelease = false;
            if (!IsLit) { if (Orb) DropOrb(0); return; }

            if (pendant && IsNearPendant())
            {
                var target = pendant.transform;
                DropOrb(2, target);                                   // 펜던트로 흡수
                pendant.OnLightAbsorbed(this);
                return;
            }

            int stage = Orb.Stage;
            Vector3 v = velocity.Average(cfg.velocityWindow);
            if (origin) v = origin.TransformDirection(v);
            LastReleaseSpeed = v.magnitude;
            LastReleaseSpan = velocity.LastSpan;
            if (stage >= 1 && v.magnitude >= cfg.slashMinSpeed)
            {
                Vector3 pos = Orb.transform.position;
                Vector3 up = HandTransform.up;
                DropOrb(0);
                HealerHaptics.Pulse(this, 0.5f, 0.1f);
                HealerAudio.Play("SFX_SlashFire", pos);
                SlashReleased?.Invoke(this, pos, v.normalized, stage, up);
            }
            else
            {
                DropOrb(stage >= 1 ? 1 : 0);                          // 흩어짐
                if (stage >= 1) HealerAudio.Play("SFX_Fizzle", AttachPoint.position, 0.5f);
            }
        }

        bool IsNearPendant()
        {
            if (!pendant || !pendant.Grab) return false;
            if (interactor.interactablesHovered.Contains(pendant.Grab)) return true;
            return Vector3.Distance(AttachPoint.position, pendant.transform.position) <= cfg.absorbRadius;
        }

        // 빛을 손에서 떼고 거둔다 (상태를 먼저 바꾼 뒤 Select를 끝낸다)
        void DropOrb(int how, Transform absorbTarget = null)
        {
            var orb = Orb;
            Orb = null;
            if (!orb) return;
            orb.MarkConsumed();
            if (interactor && interactor.isPerformingManualInteraction && interactor.IsSelecting(orb))
                interactor.EndManualInteraction();
            orb.Dispose(how, absorbTarget);
        }

        Vector3 LocalPos(Vector3 world) => origin ? origin.InverseTransformPoint(world) : world;

        // 최근 손 위치로 평균 속도를 낸다 (XR Origin 기준 → 걷거나 회전해도 팔 휘두른 속도만 남는다)
        class VelocityBuffer
        {
            readonly Vector3[] pos; readonly float[] time; int head, count;
            public VelocityBuffer(int size) { pos = new Vector3[size]; time = new float[size]; }
            public float LastSpan { get; private set; }   // 마지막 Average가 쓴 시간 폭

            public void Record(Vector3 p, float t)
            {
                pos[head] = p; time[head] = t;
                head = (head + 1) % pos.Length;
                count = Mathf.Min(count + 1, pos.Length);
            }

            public Vector3 Average(float window)
            {
                if (count < 2) { LastSpan = 0f; return Vector3.zero; }
                int newest = (head - 1 + pos.Length) % pos.Length;
                int oldest = newest;
                for (int i = 1; i < count; i++)
                {
                    int idx = (newest - i + pos.Length) % pos.Length;
                    if (time[newest] - time[idx] > window) break;
                    oldest = idx;
                }
                // 38차 3회: 창 안에 기록이 하나뿐이면(바로 앞 프레임이 window보다 길었다 = 헤드셋에서 한 번 끊김) 바로 앞 기록으로 잰다.
                // 예전엔 여기서 0이 나와 휘두르며 놓은 검기가 흩어졌다. 창 안에 기록이 둘 이상이면 예전과 같다
                if (oldest == newest) oldest = (newest - 1 + pos.Length) % pos.Length;
                float dt = time[newest] - time[oldest];
                LastSpan = dt;
                return dt > 1e-4f ? (pos[newest] - pos[oldest]) / dt : Vector3.zero;
            }
        }
    }
}
