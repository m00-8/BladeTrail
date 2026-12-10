using System;
using System.Reflection;
using UnityEngine;

namespace BladeTrail.Healer.Dev
{
    // Test_Healer 전용: 전사 쪽 들판 슬라임(BladeTrail.FieldSlime)을 힐러 공격 대상으로 이어 준다.
    // Core 어댑터가 들어오기 전까지 HealerCombat 델리게이트 앞에 끼워 넣는 임시 연결이다 (본게임에는 안 들어간다).
    // 전사 코드는 이름으로만 찾는다: 그쪽이 이름을 바꿔도 우리 컴파일은 안 깨지고 경고만 뜬다.
    public static class HealerDevSlimes
    {
        static Type slimeType;
        static MethodInfo takeDamage;
        static PropertyInfo alive, health;
        static bool resolved, installed;
        static Func<Collider, float, Vector3, bool> prevDeal;
        static Func<Collider, bool> prevIsDamageable;
        static Func<Collider, object> prevTargetOf;

        // 셀프 테스트·화면 표시용: 슬라임에 실제로 들어간 피해
        public static int Hits { get; private set; }
        public static int LastDamage { get; private set; }

        public static Type SlimeType => Resolve() ? slimeType : null;

        static bool Resolve()
        {
            if (resolved) return slimeType != null;
            resolved = true;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType("BladeTrail.FieldSlime");
                if (t == null) continue;
                takeDamage = t.GetMethod("TakeDamage", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(int) }, null);
                alive = t.GetProperty("Alive", BindingFlags.Public | BindingFlags.Instance);
                health = t.GetProperty("Health", BindingFlags.Public | BindingFlags.Instance);
                if (takeDamage != null && alive != null) slimeType = t;
                break;
            }
            if (slimeType == null)
                Debug.LogWarning("[Healer] 전사 슬라임 코드(BladeTrail.FieldSlime.TakeDamage/Alive)를 못 찾았다. 슬라임은 안 맞는다");
            return slimeType != null;
        }

        public static Component SlimeOf(Collider c) => c && Resolve() ? c.GetComponentInParent(slimeType) : null;
        public static bool IsAlive(Component slime) => slime && (bool)alive.GetValue(slime);
        public static int HealthOf(Component slime) => slime && health != null ? (int)health.GetValue(slime) : -1;

        // 살아 있는 슬라임 중 p에서 가장 가까운 것
        public static Component Nearest(Vector3 p, out int aliveCount)
        {
            aliveCount = 0;
            if (!Resolve()) return null;
            Component best = null;
            float bestD = float.MaxValue;
            foreach (var o in UnityEngine.Object.FindObjectsByType(slimeType, FindObjectsSortMode.None))
            {
                var s = o as Component;
                if (!IsAlive(s)) continue;
                aliveCount++;
                float d = (s.transform.position - p).sqrMagnitude;
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        // 슬라임이면 슬라임으로 처리하고, 아니면 원래 처리(허수아비 등)로 넘긴다
        public static void Install()
        {
            if (installed || !Resolve()) return;
            installed = true;
            prevDeal = HealerCombat.DealDamage;
            prevIsDamageable = HealerCombat.IsDamageable;
            prevTargetOf = HealerCombat.TargetOf;

            HealerCombat.IsDamageable = c =>
            {
                var s = SlimeOf(c);
                return s ? IsAlive(s) : prevIsDamageable(c);
            };
            HealerCombat.TargetOf = c =>
            {
                var s = SlimeOf(c);
                return s ? s : prevTargetOf(c);
            };
            HealerCombat.DealDamage = (c, amount, point) =>
            {
                var s = SlimeOf(c);
                if (!s) return prevDeal(c, amount, point);
                int dmg = Mathf.Max(1, Mathf.RoundToInt(amount));
                bool ok = (bool)takeDamage.Invoke(s, new object[] { dmg });
                if (ok) { Hits++; LastDamage = dmg; }
                Debug.Log(ok ? $"[Slime] {s.name} -{dmg} (남은 체력 {HealthOf(s)})"
                             : $"[Slime] {s.name} 피해 안 들어감 (이미 죽었거나 들판이 꺼짐)");
                return ok;
            };
        }

        public static void Uninstall()
        {
            if (!installed) return;
            installed = false;
            HealerCombat.DealDamage = prevDeal;
            HealerCombat.IsDamageable = prevIsDamageable;
            HealerCombat.TargetOf = prevTargetOf;
        }
    }
}
