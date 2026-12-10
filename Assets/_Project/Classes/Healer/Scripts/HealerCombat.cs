using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail.Healer
{
    // 힐러가 바깥(Core, 적)과 주고받는 창구를 전부 여기 모았다.
    // Core의 CombatContracts.cs가 들어오면 이 파일의 기본 동작만 Core 쪽으로 바꿔 끼우면 된다
    // (HealerCoreAdapter 같은 작은 파일에서 아래 델리게이트를 다시 지정).
    // 그 전까지는 IHealerHittable을 단 허수아비(HealerTestDummy)로 시험한다.

    // Core 연결 전 시험용 피격 인터페이스. Core가 오면 IDamageable로 대체된다
    public interface IHealerHittable
    {
        void TakeHealerDamage(float amount, Vector3 point);
    }

    // 클수록 좋은 결과. Nullified(12/9 궁 정면 막기) = 무효: 피해 0, 경직 없음. 결과값은 ==로만 비교한다
    public enum HealerDefenseResult { None, Blocked, Nullified, Parried }

    // 적 공격 한 번의 정보. Core의 AttackTelegraph에서 옮겨 담는다
    public struct HealerAttack
    {
        public bool parryable;        // 얇은 선(패링 가능) 공격인가
        public Transform source;      // 공격한 적
        public Vector3 sourcePosition;
        public float hitTime;         // 공격이 닿는 Time.time
    }

    public static class HealerCombat
    {
        // 피해 주기. 맞은 게 피해를 받는 대상이면 true
        public static Func<Collider, float, Vector3, bool> DealDamage = DefaultDealDamage;
        // 이 콜라이더가 피해 대상(적)인가 (조준 보조용)
        public static Func<Collider, bool> IsDamageable = DefaultIsDamageable;
        // 같은 적의 콜라이더 여러 개를 한 대상으로 묶는 키 (관통 검기가 한 적을 여러 번 때리지 않게)
        public static Func<Collider, object> TargetOf = c =>
        {
            if (!c) return null;
            var h = c.GetComponentInParent<IHealerHittable>() as UnityEngine.Object;
            return h ? h : c;
        };
        // 보스인가 (12/10 궁: 네 문을 범위 안 보스 쪽에 맞춘다). 팀 적이 연결되면 어댑터에서 다시 지정한다 (누가 보스인지는 아직 안 정함). 그 전엔 시험 허수아비의 boss 칸
        public static Func<Collider, bool> IsBoss = c =>
        {
            var d = c ? c.GetComponentInParent<HealerTestDummy>() : null;
            return d && d.boss;
        };
        // 아직 살아 있나 (12/10 궁 묶기: 죽은 적은 사슬이 풀리고 다시 안 맞는다). 팀 적이 연결되면 어댑터에서 다시 지정한다
        public static Func<Collider, bool> IsAlive = c =>
        {
            if (!c || !c.enabled || !c.gameObject.activeInHierarchy) return false;
            var d = c.GetComponentInParent<HealerTestDummy>();
            return !d || d.Health > 0f;
        };
        // 플레이어 체력 회복
        public static Action<float> HealPlayer = amount => Debug.Log($"[HealerCombat] 회복 {amount} (Core PlayerHealth 연결 전)");
        // 적 경직 (패링 보상)
        public static Action<Transform, float> Stagger = (enemy, sec) =>
            Debug.Log($"[HealerCombat] 경직 {(enemy ? enemy.name : "?")} {sec}s (Core 연결 전)");

        static IHealerHittable FindHittable(Collider c)
        {
            if (!c) return null;
            var h = c.GetComponentInParent<IHealerHittable>();
            return h as UnityEngine.Object ? h : null;   // 유니티식 null 검사
        }

        static bool DefaultDealDamage(Collider c, float amount, Vector3 point)
        {
            var h = FindHittable(c);
            if (h == null) return false;
            h.TakeHealerDamage(amount, point);
            return true;
        }

        static bool DefaultIsDamageable(Collider c) => FindHittable(c) != null;

        public const float GateReachUp = 6f;   // 문 범위 위아래: 발 높이가 이보다 다른 적(절벽 위아래)은 뺀다

        // 문 범위(center에서 수평 radius, 발 높이 차이 GateReachUp) 안 피해 대상. 적마다 콜라이더 하나(트리거 아닌 것 중 제일 큰 것. 감지 범위 같은 큰 트리거를 몸으로 치지 않게)
        public static List<Collider> FindInGates(Vector3 center, float radius, LayerMask mask, Func<Transform, bool> isOwn)
        {
            var body = new Dictionary<object, Collider>();
            foreach (var c in Physics.OverlapBox(center, new Vector3(radius, 4f * GateReachUp, radius), Quaternion.identity, mask, QueryTriggerInteraction.Collide))
            {
                if (isOwn != null && isOwn(c.transform)) continue;
                if (!IsDamageable(c)) continue;
                var key = TargetOf(c);
                if (key == null) continue;
                if (!body.TryGetValue(key, out var was) || (was.isTrigger && !c.isTrigger)
                    || (was.isTrigger == c.isTrigger && c.bounds.size.sqrMagnitude > was.bounds.size.sqrMagnitude)) body[key] = c;
            }
            var list = new List<Collider>();
            foreach (var c in body.Values)
                if (Vector3.ProjectOnPlane(c.bounds.center - center, Vector3.up).magnitude <= radius && Mathf.Abs(c.bounds.min.y - center.y) <= GateReachUp) list.Add(c);
            return list;
        }

        // 문 범위 안 보스(IsBoss)의 중심. 여럿이면 시선과 수평 각도가 제일 작은 보스 (12/10 기획 "문 범위 안에 들어온 적이면 보스 우선. 아니면 내 시선")
        public static bool TryFindGateBoss(Vector3 center, float radius, Vector3 gaze, LayerMask mask, Func<Transform, bool> isOwn, out Vector3 target)
        {
            target = default;
            float best = float.MaxValue;
            gaze = Vector3.ProjectOnPlane(gaze, Vector3.up);
            foreach (var c in FindInGates(center, radius, mask, isOwn))
            {
                if (!IsBoss(c)) continue;
                float a = Vector3.Angle(gaze, Vector3.ProjectOnPlane(c.bounds.center - center, Vector3.up));
                if (a < best) { best = a; target = c.bounds.center; }
            }
            return best < float.MaxValue;
        }

        // 방향 dir에서 angle 안, range 안에 있는 가장 가까운 피해 대상의 중심
        public static bool TryFindAimTarget(Vector3 from, Vector3 dir, float angle, float range, LayerMask mask, Func<Transform, bool> isOwn, out Vector3 target)
        {
            target = default;
            float best = float.MaxValue;
            // 적 몸통이 트리거인 경우(전사 쪽 슬라임 등)도 찾는다. 피해 대상이 아닌 트리거는 아래 IsDamageable에서 걸러진다
            var hits = Physics.OverlapSphere(from, range, mask, QueryTriggerInteraction.Collide);
            foreach (var c in hits)
            {
                if (isOwn != null && isOwn(c.transform)) continue;
                if (!IsDamageable(c)) continue;
                Vector3 center = c.bounds.center;
                Vector3 to = center - from;
                if (Vector3.Angle(dir, to) > angle) continue;
                float d = to.sqrMagnitude;
                if (d < best) { best = d; target = center; }
            }
            return best < float.MaxValue;
        }
    }
}
