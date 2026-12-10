using System;
using UnityEngine;

namespace BladeTrail.Healer
{
    // 양손이 빛손일 때 새끼손가락 쪽 손날끼리 맞대면 빛의 막이 펼쳐진다.
    // 손날 위치는 HandLight.pinkyEdge(손 모델에 둔 빈 오브젝트)를 쓴다.
    // 패링: 얇은 선 공격이 닿기 0.3초 전 안에 막을 펼쳤고, 막 앞 방향과 공격자 방향이 45° 안 → 피해 0, 적 경직.
    // 막기: 막이 펼쳐져 있고 60° 안 → 받는 피해 30%. 굵은 띠·바닥 선은 막을 수 없다.
    // 적이 공격 타이밍에 HealerController.ResolveAttack을 부르면 여기로 온다(Core 어댑터에서 연결).
    public class PinkyGuard : MonoBehaviour
    {
        public HealerConfig cfg;
        public HealerController healer;
        public HandLight rightHand, leftHand;
        [Tooltip("머리(Main Camera). 막이 향할 방향 계산용. 비우면 Camera.main")]
        public Transform head;
        [Tooltip("빛의 막 오브젝트(원판). 두 손날 가운데에 놓이고 앞을 본다. 비워도 판정은 된다")]
        public Transform barrier;

        public bool IsUp { get; private set; }
        public float RaisedAt { get; private set; } = -999f;   // 패링 판정 기준: 막을 펼친 순간
        public Vector3 Forward { get; private set; } = Vector3.forward;

        public event Action Raised, Lowered;

        float lockedUntil;
        bool parried;
        bool mustSeparate;   // 막이 접힌 뒤 손을 한 번 떼야 다시 펼 수 있다 (붙인 채 버티며 패링 판정을 새로 받는 것 방지)
        bool wasBothLit;

        void Start()
        {
            if (!head && Camera.main) head = Camera.main.transform;
            if (barrier) barrier.gameObject.SetActive(false);
        }

        // 패링에 성공하면 부른다. 이번 막을 접어도 재사용 대기가 없다
        public void NotifyParried() => parried = true;

        public HealerDefenseResult TryDefend(HealerAttack a)
        {
            if (!IsUp || !a.parryable || !cfg) return HealerDefenseResult.None;
            Vector3 from = barrier ? barrier.position : (rightHand.PinkyEdgePosition + leftHand.PinkyEdgePosition) * 0.5f;
            Vector3 src = a.source ? a.source.position : a.sourcePosition;
            float angle = Vector3.Angle(Forward, src - from);
            float early = a.hitTime - RaisedAt;   // 닿기 몇 초 전에 펼쳤나

            if (angle <= cfg.parryAngle && early >= 0f && early <= cfg.parryWindow)
            {
                NotifyParried();
                if (a.source) HealerCombat.Stagger(a.source, cfg.staggerTime);
                if (healer) healer.AddGauge(cfg.gaugeOnParry);
                HealerHaptics.Pulse(rightHand, 0.9f, 0.15f);
                HealerHaptics.Pulse(leftHand, 0.9f, 0.15f);
                HealerAudio.Play("SFX_Parry", from);
                return HealerDefenseResult.Parried;   // 히트스톱은 공용(Core)에서 이 결과를 보고 건다
            }
            if (angle <= cfg.blockAngle)
            {
                if (healer) healer.AddGauge(cfg.gaugeOnBlock);
                HealerHaptics.Pulse(rightHand, 0.6f, 0.1f);
                HealerHaptics.Pulse(leftHand, 0.6f, 0.1f);
                HealerAudio.Play("SFX_Block", from);
                return HealerDefenseResult.Blocked;
            }
            return HealerDefenseResult.None;
        }

        void Update()
        {
            if (!cfg || !rightHand || !leftHand) return;

            bool bothLit = rightHand.IsLit && leftHand.IsLit;
            float dist = bothLit ? Vector3.Distance(rightHand.PinkyEdgePosition, leftHand.PinkyEdgePosition) : float.MaxValue;

            // 양손이 막 빛이 된 순간(빛 나눠 받기 등)엔 손이 붙어 있으니, 한 번 뗀 뒤에야 가드를 펼 수 있다
            if (bothLit && !wasBothLit) mustSeparate = true;
            wasBothLit = bothLit;

            if (!IsUp)
            {
                if (mustSeparate && (!bothLit || dist > cfg.guardTouchDistance * cfg.guardReleaseFactor)) mustSeparate = false;
                if (!mustSeparate && bothLit && dist <= cfg.guardTouchDistance && Time.time >= lockedUntil) Raise();
            }
            else
            {
                bool apart = dist > cfg.guardTouchDistance * cfg.guardReleaseFactor;
                bool timeout = Time.time - RaisedAt > cfg.guardMaxTime;
                if (!bothLit || apart || timeout) Lower();
            }

            if (IsUp) PlaceBarrier();
        }

        void Raise()
        {
            IsUp = true;
            parried = false;
            RaisedAt = Time.time;
            PlaceBarrier();
            if (barrier) barrier.gameObject.SetActive(true);
            HealerHaptics.Pulse(rightHand, 0.2f, 0.05f);
            HealerHaptics.Pulse(leftHand, 0.2f, 0.05f);
            HealerAudio.Play("SFX_BarrierUp", barrier ? barrier.position : transform.position, 0.8f);
            Raised?.Invoke();
        }

        void Lower()
        {
            IsUp = false;
            mustSeparate = true;
            lockedUntil = parried ? 0f : Time.time + cfg.guardCooldown;
            if (barrier) barrier.gameObject.SetActive(false);
            Lowered?.Invoke();
        }

        void PlaceBarrier()
        {
            Vector3 mid = (rightHand.PinkyEdgePosition + leftHand.PinkyEdgePosition) * 0.5f;
            Vector3 fwd = head ? mid - head.position : rightHand.HandTransform.forward;
            fwd.y *= 0.5f;   // 위아래보다 앞을 더 보게
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            Forward = fwd.normalized;
            if (barrier) barrier.SetPositionAndRotation(mid + Forward * 0.05f, Quaternion.LookRotation(Forward, Vector3.up));
        }
    }
}
