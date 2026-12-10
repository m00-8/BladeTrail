using UnityEngine;

namespace BladeTrail.Healer
{
    // 몰입감 ②: 빛손이 지나간 자리에 빛 꼬리. 빠르게 휘두를수록 밝아지고,
    // 검기가 나갈 속도를 넘으면 금색으로 바뀐다(= 지금 놓으면 나간다는 걸 몸으로 안다).
    // 색과 굵기는 TrailRenderer 속성만 써서 빌트인/URP 어느 쪽이든 같다. 머티리얼만 파이프라인에 맞게 끼운다.
    public class LightTrail : MonoBehaviour
    {
        public HandLight hand;
        public Material material;

        TrailRenderer trail;
        Transform follow;

        void Start()
        {
            if (!hand || !material) { enabled = false; return; }
            follow = new GameObject("LightTrail").transform;   // 손 오브젝트를 건드리지 않게 따로 둔다
            trail = follow.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = material;
            trail.time = hand.cfg.trailTime;
            trail.minVertexDistance = 0.01f;
            trail.emitting = false;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
        }

        void OnDestroy()
        {
            if (follow) Destroy(follow.gameObject);
        }

        void LateUpdate()
        {
            if (!trail) return;
            var cfg = hand.cfg;
            follow.position = hand.AttachPoint.position;

            bool lit = hand.IsLit;
            if (lit && !trail.emitting) trail.Clear();   // 새 빛은 새 꼬리로
            trail.emitting = lit;
            if (!lit) return;

            float speed = hand.SwingSpeed;
            float k = Mathf.Clamp01(speed / Mathf.Max(0.01f, cfg.slashMinSpeed));
            bool ready = hand.Stage >= 1 && speed >= cfg.slashMinSpeed;
            Color c = ready ? cfg.trailReadyColor : Color.Lerp(cfg.trailColor * new Color(1f, 1f, 1f, 0.4f), cfg.trailColor, k);
            trail.startColor = c;
            trail.endColor = new Color(c.r, c.g, c.b, 0f);
            trail.widthMultiplier = HealerConfig.At(cfg.trailWidth, hand.Stage) * (ready ? 1.4f : 1f);
        }
    }
}
