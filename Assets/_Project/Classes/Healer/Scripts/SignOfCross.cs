using UnityEngine;

namespace BladeTrail.Healer
{
    // 성호 긋기: 주손 빛손으로 이마 → 가슴 → 왼어깨 → 오른어깨 (가톨릭 성호 순서).
    // 기준점은 머리 위치 + 머리 좌우 회전(yaw)만 따라가서, 키가 달라도 고개를 숙여도 그대로 맞는다.
    // 다 그으면 빛을 소모하고 펜던트가 기도 충전(5초) 상태가 된다.
    public class SignOfCross : MonoBehaviour
    {
        public HealerController healer;

        int index;
        float lastTime;

        HealerConfig Cfg => healer ? healer.cfg : null;

        // 지금까지 그은 점 수 (0 = 시작 전). 셀프 테스트용
        public int Progress => index;

        void Update()
        {
            var cfg = Cfg;
            if (!cfg || !healer.Head || !healer.Pendant) return;
            var hand = healer.DominantHand;
            // 12/9 궁: 반 감싸기가 시작되면(Wrapping 이상) 진행 중인 성호는 처음으로, 궁 동안 성호 판정 끔 (12/10 묶는 동안은 됨)
            if (healer.Ult && healer.Ult.Busy)
            {
                if (index > 0) ResetCross();
                if (hand) hand.SuppressSpear = false;
                return;
            }
            if (!hand || !hand.IsLit || hand.Stage < cfg.crossMinStage || healer.HealOnCooldown || healer.Pendant.PrayerCharged)
            {
                if (index > 0) ResetCross();
                if (hand) hand.SuppressSpear = false;
                return;
            }
            if (index > 0 && Time.time - lastTime > cfg.crossStepTimeout * cfg.crossTimeoutMul) ResetCross();
            // 이마→가슴은 '천천히 곧게 내리기'와 같은 동작이라, 성호를 긋는 동안은 창 판정을 끈다
            hand.SuppressSpear = index > 0;

            Vector3 p = hand.AttachPoint.position;
            int count = Mathf.Min(cfg.crossPoints.Length, cfg.crossRadii.Length);
            // 12/10 "판정 좋게": 다음 차례 점을 먼저 본다 (반지름을 키워 점끼리 겹쳐도 차례 점이 이긴다). 이미 지난 점은 무시
            if (index < count && Near(p, index, cfg))
            {
                index++;
                lastTime = Time.time;
                HealerHaptics.Pulse(hand, 0.25f, 0.04f);
                HealerAudio.Play($"SFX_CrossStep{index}", p, 0.6f);   // 점마다 음을 높인 클립 4개
                if (index == count) Complete(hand);
            }
            else if (cfg.crossStrictOrder)
            {
                for (int i = index + 1; i < count; i++)
                    if (Near(p, i, cfg)) { ResetCross(); break; }   // 순서를 건너뜀
            }
        }

        // 손이 i번 점에 닿았나. 점보다 앞쪽(몸에서 먼 쪽)은 crossDepthSlack만큼 봐준다
        bool Near(Vector3 p, int i, HealerConfig cfg)
        {
            Vector3 d = Quaternion.Inverse(HeadYaw()) * (p - PointWorld(i));
            if (d.z > 0f) d.z = Mathf.Max(0f, d.z - cfg.crossDepthSlack);
            return d.magnitude <= cfg.crossRadii[i] * cfg.crossRadiusMul;
        }

        Quaternion HeadYaw()
        {
            var head = healer.Head;
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(head.up, Vector3.up);
            return Quaternion.LookRotation(fwd.normalized, Vector3.up);
        }

        public Vector3 PointWorld(int i)
        {
            Vector3 o = Cfg.crossPoints[i];
            return healer.Head.position + Vector3.up * o.y + HeadYaw() * new Vector3(o.x, 0f, o.z);
        }

        void Complete(HandLight hand)
        {
            var cfg = Cfg;
            hand.Consume();
            healer.Pendant.SetPrayerCharged(cfg.prayerWindow);
            HealerHaptics.Pulse(hand, 0.6f, 0.12f);
            HealerAudio.Play("SFX_CrossComplete", hand.AttachPoint.position);
            ResetCross();
        }

        void ResetCross() { index = 0; }

        void OnDrawGizmosSelected()
        {
            if (!healer || !healer.Head || !Cfg) return;
            int count = Mathf.Min(Cfg.crossPoints.Length, Cfg.crossRadii.Length);
            for (int i = 0; i < count; i++)
            {
                Gizmos.color = i < index ? Color.yellow : Color.white;
                Gizmos.DrawWireSphere(PointWorld(i), Cfg.crossRadii[i] * Cfg.crossRadiusMul);
            }
        }
    }
}
