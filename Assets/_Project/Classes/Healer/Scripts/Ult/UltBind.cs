using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail.Healer
{
    // 네 문이 열린 동안의 묶기 (설계 13장, 12/10 기획 "CC는 좀 길게 가자. 5초에 나눠서 250"). 판정만 하고 사슬 그림은 UltBindChains가 그린다.
    // 묶이는 적 = 만든 순간 문 범위 안에 살아 있는 적 전부. 나중에 들어온 적은 안 묶는다.
    // 박자: 시작 + k × ultBindTick (k = 1..n). 프레임이 멈춰 밀린 박자는 그 프레임에 다 친다.
    // 한 박자 피해 = 1단계 평타 × ultBindDamageMul ÷ n, 회복 = ultBindHeal ÷ n. 적이 없어도 시간과 회복은 그대로 간다.
    // 죽거나 사라진 적은 풀리고(Released) 되살아나도 다시 안 친다. HealerCombat.DealDamage를 바로 불러서 궁 게이지는 안 찬다.
    public class UltBind : MonoBehaviour
    {
        public class Target
        {
            public Collider body;   // 피해를 주는 콜라이더
            public Transform root;
            public bool Released { get; internal set; }
            internal readonly List<Collider> parts = new List<Collider>();

            // 지금 몸 전체 (팀 문지기는 골반·가슴·머리 캡슐 셋). 꺼졌거나 사라졌으면 false: 꺼진 콜라이더의 bounds는 크기가 0이다
            public bool TryBounds(out Bounds box)
            {
                box = default;
                bool any = false;
                foreach (var c in parts)
                {
                    if (!c || !c.enabled || !c.gameObject.activeInHierarchy) continue;
                    if (any) box.Encapsulate(c.bounds); else box = c.bounds;
                    any = true;
                }
                return any;
            }
        }

        readonly List<Target> targets = new List<Target>();
        HealerConfig cfg;
        float startedAt;
        int total;

        public IReadOnlyList<Target> Targets => targets;
        public int Ticks { get; private set; }
        public bool Done => total > 0 && Ticks >= total;
        public event Action<int> Ticked;

        public static UltBind Spawn(HealerController h, UltFourGates gates)
        {
            var b = new GameObject("UltBind").AddComponent<UltBind>();
            var cfg = b.cfg = h.cfg;
            b.startedAt = Time.time;
            b.total = Mathf.Max(1, Mathf.RoundToInt(cfg.ultBindTime / Mathf.Max(0.05f, cfg.ultBindTick)));
            foreach (var c in HealerCombat.FindInGates(gates.Center, cfg.ultRingRadius, cfg.hitMask, h.IsOwn))
            {
                if (!HealerCombat.IsAlive(c)) continue;
                var root = HealerCombat.TargetOf(c) is Component k && k ? k.transform : c.transform;
                var t = new Target { body = c, root = root };
                // 몸 = 같은 적의 콜라이더 중 body와 같은 종류만: 단단한 몸이 있으면 감지 범위 같은 트리거는 안 넣는다
                foreach (var p in root.GetComponentsInChildren<Collider>())
                    if (p == c || (p.isTrigger == c.isTrigger && HealerCombat.IsDamageable(p) && Equals(HealerCombat.TargetOf(p), HealerCombat.TargetOf(c)))) t.parts.Add(p);
                b.targets.Add(t);
                HealerCombat.Stagger(root, cfg.ultBindTime);
            }
            return b;
        }

        void Update()
        {
            foreach (var t in targets) CheckAlive(t);
            while (!Done && Time.time - startedAt >= (Ticks + 1) * cfg.ultBindTime / total) Tick();
        }

        void Tick()
        {
            Ticks++;
            float damage = HealerConfig.At(cfg.slashDamage, 1) * cfg.ultBindDamageMul / total;
            foreach (var t in targets)
            {
                CheckAlive(t);
                if (t.Released) continue;
                HealerCombat.DealDamage(t.body, damage, t.body.bounds.center);
                CheckAlive(t);
            }
            HealerCombat.HealPlayer(cfg.ultBindHeal / total);
            Ticked?.Invoke(Ticks);
        }

        static void CheckAlive(Target t)
        {
            if (!t.Released && !(t.body && HealerCombat.IsAlive(t.body))) t.Released = true;
        }
    }
}
