using UnityEngine;

namespace BladeTrail.Healer
{
    // 몰입감 ③: 양손이 빛손이면 두 빛 사이에 빛 실이 생긴다. 손을 모을수록 굵고 밝아지고 진동이 커지다가,
    // 새끼손가락이 닿아 가드가 펼쳐지는 순간 실은 사라지고 막이 된다. 손을 모으는 과정 자체가 연출이다.
    public class LightThread : MonoBehaviour
    {
        public HealerController healer;
        public Material material;

        LineRenderer line;
        float nextBuzz;

        void Start()
        {
            if (!healer || !material) { enabled = false; return; }
            var go = new GameObject("LightThread");
            go.transform.SetParent(transform, false);
            line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
        }

        void LateUpdate()
        {
            if (!line || !healer.Ready) return;
            var cfg = healer.cfg;
            var r = healer.RightHand;
            var l = healer.LeftHand;
            bool show = r && l && r.IsLit && l.IsLit && !(healer.Guard && healer.Guard.IsUp);
            float d = show ? Vector3.Distance(r.Orb.transform.position, l.Orb.transform.position) : 0f;
            show &= d <= cfg.threadMaxDistance;
            line.enabled = show;
            if (!show) return;

            float close = 1f - d / cfg.threadMaxDistance;   // 가까울수록 1
            line.SetPosition(0, r.Orb.transform.position);
            line.SetPosition(1, l.Orb.transform.position);
            line.widthMultiplier = Mathf.Lerp(0.002f, cfg.threadMaxWidth, close);
            Color c = cfg.trailColor;
            c.a = Mathf.Lerp(0.15f, 1f, close);
            line.startColor = line.endColor = c;

            if (Time.time >= nextBuzz)
            {
                HealerHaptics.Pulse(r, Mathf.Lerp(0.03f, 0.25f, close), 0.08f);
                HealerHaptics.Pulse(l, Mathf.Lerp(0.03f, 0.25f, close), 0.08f);
                nextBuzz = Time.time + 0.1f;
            }
        }
    }
}
