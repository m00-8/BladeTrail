using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BladeTrail.Healer
{
    // 손에 쥐어지는 빛. 실체(메시) 없이 Point Light와 이펙트만 보인다.
    // 주인 손만 Select할 수 있다(반대손은 Hover만 된다 → 나눠 받기는 HandLight가 판정).
    // XRI 이벤트: Select(빛손 켜짐), Hover(반대손이 닿음), Activate(트리거 → 펜던트로 바꿔 쥐기)
    public class LightOrb : XRGrabInteractable
    {
        public HandLight Owner { get; private set; }
        public bool Consumed { get; private set; }
        public int Stage { get; private set; } = -1;

        Light glow;
        Transform visual;
        HealerConfig cfg;
        float baseRange;
        int otherHandHovers;

        // 빛 구슬 하나를 만들어 돌려준다. 활성화 전에 설정을 끝낸다(XRI 등록 순서 때문).
        public static LightOrb Create(HandLight owner, HealerConfig cfg, GameObject visualPrefab)
        {
            var go = new GameObject($"LightOrb ({owner.name})");
            go.SetActive(false);
            go.layer = cfg.orbLayer;
            go.transform.SetPositionAndRotation(owner.AttachPoint.position, owner.AttachPoint.rotation);

            var col = go.AddComponent<SphereCollider>();
            col.isTrigger = true;
            col.radius = 0.06f;

            var orb = go.AddComponent<LightOrb>();   // Rigidbody는 RequireComponent로 따라 붙는다
            var rb = go.GetComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            orb.Owner = owner;
            orb.cfg = cfg;
            orb.interactionManager = owner.Interactor.interactionManager;
            orb.interactionLayers = owner.Interactor.interactionLayers;
            orb.selectMode = InteractableSelectMode.Single;
            orb.movementType = MovementType.Instantaneous;
            orb.throwOnDetach = false;
            orb.useDynamicAttach = false;
            orb.attachEaseInTime = 0f;
            if (orb.colliders.Count == 0) orb.colliders.Add(col);

            // 보이는 부분: 프리팹이 있으면 그걸, 없으면 Point Light만
            if (visualPrefab)
            {
                orb.visual = Instantiate(visualPrefab, go.transform).transform;
                orb.visual.localPosition = Vector3.zero;
                orb.glow = orb.visual.GetComponentInChildren<Light>();
            }
            if (!orb.glow)
            {
                var lightGo = new GameObject("Glow");
                lightGo.transform.SetParent(go.transform, false);
                orb.glow = lightGo.AddComponent<Light>();
                orb.glow.type = LightType.Point;
                orb.glow.color = new Color(1f, 0.92f, 0.7f);
                orb.glow.intensity = 1.6f;
                orb.glow.shadows = LightShadows.None;
            }
            orb.baseRange = HealerConfig.At(cfg.stageLightRange, 0);
            orb.glow.range = orb.baseRange;

            go.SetActive(true);
            return orb;
        }

        // 주인 손만 잡을 수 있고, 다 쓴 빛은 아무도 못 잡는다
        public override bool IsSelectableBy(IXRSelectInteractor interactor)
        {
            if (Consumed || Owner == null) return false;
            return base.IsSelectableBy(interactor) && ReferenceEquals(interactor, Owner.Interactor);
        }

        public void SetStage(int stage)
        {
            if (stage == Stage) return;
            Stage = stage;
            float d = HealerConfig.At(cfg.stageDiameter, stage);
            if (visual) visual.localScale = Vector3.one * (d / 0.1f);   // 프리팹은 지름 0.1m 기준으로 만든다
            baseRange = HealerConfig.At(cfg.stageLightRange, stage);
        }

        public void MarkConsumed() => Consumed = true;

        // 놓은 뒤 빛을 거둔다. how: 0 그냥 꺼짐, 1 흩어짐, 2 펜던트로 흡수
        public void Dispose(int how, Transform absorbTarget = null)
        {
            Consumed = true;
            foreach (var c in colliders) if (c) c.enabled = false;
            StartCoroutine(FadeOut(how, absorbTarget));
        }

        System.Collections.IEnumerator FadeOut(int how, Transform target)
        {
            float time = how == 0 ? 0.08f : 0.25f;
            Vector3 p0 = transform.position;
            float r0 = glow ? glow.range : 0f, i0 = glow ? glow.intensity : 0f;
            for (float t = 0; t < time; t += Time.deltaTime)
            {
                float k = t / time;
                if (how == 2 && target) transform.position = Vector3.Lerp(p0, target.position, k);
                if (how == 1) transform.position += Vector3.down * (0.3f * Time.deltaTime);
                if (glow) { glow.range = Mathf.Lerp(r0, 0f, k); glow.intensity = Mathf.Lerp(i0, 0f, k); }
                if (visual) visual.localScale *= 1f - Time.deltaTime / time;
                yield return null;
            }
            Destroy(gameObject);
        }

        void Update()
        {
            if (!glow || Consumed) return;
            // 일렁임: 단계가 높을수록 크게 흔들린다
            float amp = Stage >= 3 ? 0.25f : 0.1f;
            float n = Mathf.PerlinNoise(Time.time * 6f, GetInstanceID() * 0.01f) - 0.5f;
            float hoverBoost = otherHandHovers > 0 ? 1.3f : 1f;
            glow.range = baseRange * (1f + n * amp) * hoverBoost;
        }

        protected override void OnHoverEntered(HoverEnterEventArgs args)
        {
            base.OnHoverEntered(args);
            if (Owner && !ReferenceEquals(args.interactorObject, Owner.Interactor))
            {
                otherHandHovers++;
                HealerHaptics.Pulse(args.interactorObject, 0.1f, 0.03f);   // 반대손: 빛에 닿았다
            }
        }

        protected override void OnHoverExited(HoverExitEventArgs args)
        {
            base.OnHoverExited(args);
            if (Owner && !ReferenceEquals(args.interactorObject, Owner.Interactor))
                otherHandHovers = Mathf.Max(0, otherHandHovers - 1);
        }

        protected override void OnActivated(ActivateEventArgs args)
        {
            base.OnActivated(args);
            if (Owner && !Consumed) Owner.OnOrbActivated();
        }
    }
}
