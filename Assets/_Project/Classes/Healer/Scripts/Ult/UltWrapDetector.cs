using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail.Healer
{
    // 반 감싸기 판정 (설계 6.1). 판정 원 18칸: 칸 k 가운데 = 맨 위에서 +x(right) 쪽으로 시계 방향 k·20+10도.
    // 0~8 = +x 반(위→아래), 9~17 = 반대쪽(아래→위). 빛 구슬 자리가 칸 점에서 ultWrapHitRadius 안이면 그 칸 = 1, 리셋 전까지 1.
    // 완성: 한 반의 맨 위 칸(0 또는 17)이 덮인 때부터 ultWrapTime 안에 그 반 9칸이 다 덮임. 맨 위 칸 전엔 그 반의 다른 칸은 안 센다.
    // 시간이 넘으면 그 반만 지운다 (0도 자리 손 하나가 칸 0과 17을 같이 덮어서, 다 지우면 다른 반 시간이 이 반의 훑기를 지운다).
    // 판정 반지름 2.5cm > 칸 간격 1.94cm라 손 한 자리가 이웃 칸까지 3칸을 덮는다 (설계 값 그대로, 헤드셋에서 맞춤).
    public class UltWrapDetector
    {
        public const int Bins = HealerPendantVisual.WrapBins;
        const int Half = Bins / 2;

        readonly HealerConfig cfg;
        readonly float[] covered = new float[Bins];
        readonly float[] topAt = { -1f, -1f };   // 반마다 시간 기준 (맨 위 칸이 덮인 때, 맨 위에 머무는 동안은 계속 지금)

        public UltWrapDetector(HealerConfig cfg) { this.cfg = cfg; }

        public IReadOnlyList<float> Covered => covered;
        public bool Started { get; private set; }

        static int TopOf(int half) => half == 0 ? 0 : Bins - 1;

        public static Vector3 BinPoint(int k, Vector3 center, Vector3 right, Vector3 up, float radius)
        {
            float phi = (k * 20f + 10f) * Mathf.Deg2Rad;
            return center + radius * (Mathf.Sin(phi) * right + Mathf.Cos(phi) * up);
        }

        // 완성한 프레임에 true (덮인 칸은 그대로 둔다. 쓰는 쪽이 Reset)
        // 반마다: 시간 넘김 확인 → 맨 위 칸 → (맨 위가 덮였을 때만) 나머지 칸 → 완성 확인.
        // 손이 맨 위 칸에 머무는 동안(그 반에 맨 위 말고 덮인 칸이 1칸 이하)은 시간 기준을 지금으로 다시 잡는다: 맨 위에서 머뭇거리다 훑어도 도중에 안 지워지게
        public bool Tick(Vector3 center, Vector3 right, Vector3 up, Vector3 hand, float now)
        {
            float hit2 = cfg.ultWrapHitRadius * cfg.ultWrapHitRadius;
            bool Near(int k) => (BinPoint(k, center, right, up, cfg.ultWrapRadius) - hand).sqrMagnitude <= hit2;
            bool done = false;
            for (int h = 0; h < 2; h++)
            {
                int top = TopOf(h);
                if (topAt[h] >= 0f && now - topAt[h] > cfg.ultWrapTime) ClearHalf(h);
                bool onTop = Near(top);
                if (onTop && covered[top] < 0.5f) { covered[top] = 1f; topAt[h] = now; }
                if (covered[top] < 0.5f) continue;   // 맨 위 칸 전엔 그 반의 다른 칸을 안 센다 (설계 6.1 "맨 위 칸부터")
                for (int k = h * Half; k < (h + 1) * Half; k++)
                    if (covered[k] < 0.5f && Near(k)) covered[k] = 1f;
                if (onTop && CountBelowTop(h) <= 1) topAt[h] = now;
                if (HalfDone(h)) done = true;
            }
            Started = AnyCovered();
            return done;
        }

        public void Reset()
        {
            System.Array.Clear(covered, 0, Bins);
            topAt[0] = topAt[1] = -1f;
            Started = false;
        }

        int CountBelowTop(int h)
        {
            int n = 0, top = TopOf(h);
            for (int k = h * Half; k < (h + 1) * Half; k++) if (k != top && covered[k] > 0.5f) n++;
            return n;
        }

        bool HalfDone(int h)
        {
            for (int k = h * Half; k < (h + 1) * Half; k++) if (covered[k] < 0.5f) return false;
            return true;
        }

        void ClearHalf(int h)
        {
            for (int k = h * Half; k < (h + 1) * Half; k++) covered[k] = 0f;
            topAt[h] = -1f;
        }

        bool AnyCovered()
        {
            foreach (var c in covered) if (c > 0.5f) return true;
            return false;
        }
    }
}
