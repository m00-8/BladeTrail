using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail.Healer
{
    // 빛의 검기 (평타).
    // 12/8 기획 "우리 검기있잖아? 그거 평타인데 즉발로 해야겠어. 빔 느낌": 날아가던 초승달 투사체(초속 14~16m) → 놓는 순간 판정이 끝나는 즉발 빔.
    // 휘두른 방향(조준 보조 slashAimAngle 안에 적이 있으면 그쪽)으로 사거리(slashRange)까지 한 번에 훑는다.
    //  벽·바닥은 가는 구, 적은 넓은 구(slashRadius × 단계 배율)로 벽보다 앞에 있는 것만 맞는다 (예전 투사체와 같은 두 번 검사).
    //  관통 안 하는 단계는 처음 맞은 적에서 멈추고 빔 끝 = 맞은 자리. 관통 단계(설계서: 3단계)는 벽·사거리 끝까지 줄줄이 맞힌다.
    // 모양은 visualPrefab의 HealerSlashBeam(손 → 끝점 빛줄기, slashBeamTime초). 없으면(PF_Healer 원본 칸이 빈 동안) 끝점에 빛만 잠깐 번쩍인다
    public class LightSlash : MonoBehaviour
    {
        // 결과 (촬영·자체 시험 로그용)
        public Vector3 From { get; private set; }
        public Vector3 To { get; private set; }
        public int Stage { get; private set; }
        public int Hits { get; private set; }
        public bool HitWall { get; private set; }
        public static LightSlash Last { get; private set; }

        Light glow;
        // 벽·바닥 판정은 가는 구로 한다 (넓은 판정 구는 적에게만: 3단계 검기가 바닥을 먼저 긁고 터지지 않게)
        const float ObstacleRadius = 0.05f;

        public static LightSlash Spawn(HealerController owner, HandLight hand, Vector3 pos, Vector3 dir, int stage, Vector3 handUp, GameObject visualPrefab)
        {
            var cfg = owner.cfg;

            // 조준 보조: 휘두른 방향 근처에 적이 있으면 그쪽으로 꺾는다
            if (HealerCombat.TryFindAimTarget(pos, dir, cfg.slashAimAngle, cfg.slashAimRange, cfg.hitMask, owner.IsOwn, out var aim))
                dir = (aim - pos).normalized;

            float scale = HealerConfig.At(cfg.slashScale, stage);
            float range = HealerConfig.At(cfg.slashRange, stage);
            float damage = HealerConfig.At(cfg.slashDamage, stage);
            bool pierce = HealerConfig.At(cfg.slashPierce, stage);
            float radius = cfg.slashRadius * scale;

            // 1) 사거리 안에서 가장 가까운 벽·바닥 (가는 구). 한 번에 훑으니 칸 수 제한 없는 SphereCastAll (검기 한 번에 한 번)
            float wallDist = float.MaxValue;
            Vector3 wallPoint = pos + dir * range;
            foreach (var h in Physics.SphereCastAll(pos, ObstacleRadius, dir, range, cfg.hitMask, QueryTriggerInteraction.Ignore))
            {
                if (!h.collider || owner.IsOwn(h.collider.transform) || HealerCombat.IsDamageable(h.collider)) continue;
                if (h.distance < wallDist) { wallDist = h.distance; wallPoint = h.distance > 0f ? h.point : pos; }
            }
            bool wall = wallDist < float.MaxValue;
            Vector3 end = wall ? wallPoint : pos + dir * range;

            // 2) 벽보다 앞에 있는 적 (넓은 구), 가까운 순. 몸통이 트리거인 적도 맞는다 (피해 대상이 아닌 트리거는 IsDamageable에서 걸러짐)
            int hits = 0;
            bool stopped = false;
            var seen = new HashSet<object>();
            var all = Physics.SphereCastAll(pos, radius, dir, range, cfg.hitMask, QueryTriggerInteraction.Collide);
            System.Array.Sort(all, HitDistanceComparer.Instance);
            foreach (var h in all)
            {
                if (h.distance > wallDist) break;
                if (!h.collider || owner.IsOwn(h.collider.transform) || !HealerCombat.IsDamageable(h.collider)) continue;
                if (!seen.Add(HealerCombat.TargetOf(h.collider))) continue;   // 같은 적 중복 방지
                // 시작부터 겹친 콜라이더는 point가 0이라 경계 상자에서 가장 가까운 점
                Vector3 point = h.distance > 0f ? h.point : h.collider.bounds.ClosestPoint(pos);
                HealerCombat.DealDamage(h.collider, damage, point);
                hits++;
                owner.OnSlashHit(hand);
                HealerAudio.Play("SFX_SlashHit", point);
                if (!pierce) { end = point; stopped = true; break; }   // 빔 끝 = 맞은 자리 (구 반지름만큼 옆이어도 적에 닿게 보인다)
            }
            // 예전 투사체처럼: 적에서 멈추거나 벽에 부딪히면 깨지는 소리, 사거리 끝까지 가면 조용히
            if (stopped || wall) HealerAudio.Play("SFX_SlashBreak", end, 0.6f);

            // 모양
            Vector3 up = Vector3.ProjectOnPlane(handUp, dir);
            if (up.sqrMagnitude < 1e-4f) up = Vector3.up;
            var rot = Quaternion.LookRotation(dir, up.normalized);
            var go = visualPrefab ? Instantiate(visualPrefab, pos, rot) : new GameObject("LightSlash");
            go.transform.SetPositionAndRotation(pos, rot);
            var s = go.AddComponent<LightSlash>();
            s.From = pos;
            s.To = end;
            s.Stage = stage;
            s.Hits = hits;
            s.HitWall = wall && !stopped;
            Last = s;

            float life = Mathf.Max(0.02f, cfg.slashBeamTime);
            var beam = go.GetComponent<HealerSlashBeam>();
            if (beam)
                beam.Play(pos, end, cfg.slashBeamWidth * scale, life, stopped || wall, hand ? hand.AttachPoint : null);   // 빔 시작은 사라질 때까지 손을 따라간다 (판정은 놓은 자리 그대로)
            else
            {
                // 빔 모양이 없으면 끝점에 빛만 (예전 투사체가 터질 때처럼)
                go.transform.position = end;
                go.transform.localScale = Vector3.one * scale;
                s.glow = go.GetComponentInChildren<Light>();
                if (!s.glow)
                {
                    s.glow = go.AddComponent<Light>();
                    s.glow.type = LightType.Point;
                    s.glow.color = new Color(1f, 0.85f, 0.55f);
                    s.glow.range = 1.5f * scale;
                    s.glow.intensity = 2f;
                    s.glow.shadows = LightShadows.None;
                }
                s.StartCoroutine(s.Fade(life));
            }
            return s;
        }

        System.Collections.IEnumerator Fade(float time)
        {
            float i0 = glow ? glow.intensity : 0f;
            for (float t = 0; t < time; t += Time.deltaTime)
            {
                if (glow) glow.intensity = Mathf.Lerp(i0, 0f, t / time);
                yield return null;
            }
            Destroy(gameObject);
        }

        sealed class HitDistanceComparer : IComparer<RaycastHit>
        {
            public static readonly HitDistanceComparer Instance = new();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
