using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail.Healer
{
    // 나를 둘러싼 네 문 (설계 13장, 12/10 기획 "내 주위로 4방향을 다 문으로 세우고"). HealerUlt가 Gate 시작 때 만든다.
    // 방향: 문 범위(ultRingRadius) 안에 보스가 있으면 첫 문이 보스 쪽, 없으면 시선 쪽. 나머지는 위에서 봐서 시계 방향으로 90°씩.
    // 앞문(Front) = 시선에 제일 가까운 문. 손 사슬·재끼기·열림 판정은 앞문만 본다. 보스가 등 뒤여도 등 뒤 문을 당길 일이 없다.
    // 가운데(Center)는 세울 때 내 발 자리다. 그 뒤 내가 걸어도 안 움직인다.
    public class UltFourGates : MonoBehaviour
    {
        readonly List<UltGate> gates = new List<UltGate>();

        public IReadOnlyList<UltGate> Gates => gates;
        public UltGate Front { get; private set; }
        public Vector3 Center { get; private set; }

        public static UltFourGates Spawn(HealerController h, Vector3 eye, Vector3 gaze)
        {
            var cfg = h.cfg;
            Vector3 fwd = Vector3.ProjectOnPlane(gaze, Vector3.up);
            fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
            float feetY = h.Origin ? h.Origin.position.y : eye.y - 1.6f;
            var ring = new GameObject("UltFourGates").AddComponent<UltFourGates>();
            ring.Center = new Vector3(eye.x, feetY, eye.z);

            Vector3 first = fwd;
            if (HealerCombat.TryFindGateBoss(ring.Center, cfg.ultRingRadius, fwd, cfg.hitMask, h.IsOwn, out var boss))
            {
                Vector3 to = Vector3.ProjectOnPlane(boss - ring.Center, Vector3.up);
                if (to.sqrMagnitude > 0.01f) first = to.normalized;
            }
            float best = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                Vector3 dir = Quaternion.AngleAxis(90f * i, Vector3.up) * first;
                var g = UltGate.Spawn(h, ring.Center + dir * cfg.ultRingRadius, -dir, feetY);
                g.transform.SetParent(ring.transform, true);
                ring.gates.Add(g);
                float a = Vector3.Angle(fwd, dir);
                if (a < best - 1f) { best = a; ring.Front = g; }   // 1° 안으로 비슷하면 먼저 선 문 (보스가 45° 옆이면 보스 쪽)
            }
            int front = ring.gates.IndexOf(ring.Front);
            for (int i = 0; i < 4; i++) UltGateInside.Attach(ring.gates[(front + i) % 4], i, 8 * (i + 1));   // 안쪽 그림은 앞문부터 시계 방향
            return ring;
        }

        public void Push(float yankSpeed)
        {
            foreach (var g in gates) if (g) g.Push(yankSpeed);
        }

        public void Close(float seconds)
        {
            foreach (var g in gates) if (g) g.Close(seconds);
        }

        public void Dissolve(float seconds)
        {
            foreach (var g in gates) if (g) g.Dissolve(seconds);
            Destroy(gameObject, Mathf.Max(0f, seconds));
        }
    }
}
