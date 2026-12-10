using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail.Healer
{
    // 다시 쥐기 (설계 5.1 4단계): 그립을 한 번 풀었다(≤ release) 다시 쥐어야(≥ press) 팽팽. 돌릴 때부터 쥔 그립은 안 친다
    public class UltGripLatch
    {
        readonly float release, press;
        bool armed;

        public UltGripLatch(float release, float press)
        {
            this.release = release;
            this.press = press;
        }

        public bool Taut { get; private set; }

        // 팽팽해지는 프레임에 true
        public bool Tick(float grip)
        {
            if (grip <= release)
            {
                armed = true;
                Taut = false;
                return false;
            }
            if (armed && !Taut && grip >= press)
            {
                Taut = true;
                return true;
            }
            return false;
        }

        public void Reset()
        {
            armed = false;
            Taut = false;
        }
    }

    // 재끼기 (설계 6.6): 최근 ultYankWindow초 안의 어느 기록에서 봐도 away 방향 변위 > ultYankDistance이고 그 평균 속도 > ultYankSpeed.
    // 손 위치는 XR Origin 기준이라 걷기·스냅 회전은 안 센다
    public class UltYankDetector
    {
        readonly HealerConfig cfg;
        readonly List<(Vector3 p, float t)> samples = new();

        public UltYankDetector(HealerConfig cfg) { this.cfg = cfg; }

        public bool Tick(Vector3 handLocal, float now, Vector3 awayLocal, out float speed)
        {
            speed = 0f;
            while (samples.Count > 0 && now - samples[0].t > cfg.ultYankWindow) samples.RemoveAt(0);
            Vector3 away = awayLocal.sqrMagnitude > 1e-8f ? awayLocal.normalized : Vector3.zero;
            bool hit = false;
            foreach (var (p, t) in samples)
            {
                float dt = now - t;
                if (dt <= 1e-4f) continue;
                float d = Vector3.Dot(handLocal - p, away);
                if (d > cfg.ultYankDistance && d / dt > cfg.ultYankSpeed)
                {
                    hit = true;
                    speed = Mathf.Max(speed, d / dt);
                }
            }
            samples.Add((handLocal, now));
            return hit;
        }

        public void Reset() => samples.Clear();
    }
}
