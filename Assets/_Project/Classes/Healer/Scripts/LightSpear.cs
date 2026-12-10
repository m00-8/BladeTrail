using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BladeTrail.Healer
{
    // 빛의 창. 2단계 이상 빛손을 천천히 곧게 내리면 생기고, 그립을 놓는 순간 XRI가 손 속도대로 던진다.
    // XRI: Grab(손에 쥐어짐) + Throw On Detach(던지기). 맞으면 큰 피해 한 번.
    // 12/7 38차 (cfg.spearFloat): 그은 자리에 세로로(끝이 위) 떠서 둥실거린다. 그은 손이 그립을 한 번 놓은 뒤 창에 대고 다시 쥐면 잡힌다.
    //  - 떠 있는 동안 몸체는 키네마틱(밀리지 않게)이고 둥실거림은 보이는 부분(Bob 자식)만 움직인다. 콜라이더·잡는 자리는 가만히
    //  - XRI는 잡을 때 키네마틱 값을 기억했다가 놓을 때 되돌린다 → 키네마틱인 채 잡히면 던져지지 않는다. 그래서 잡히기 직전(OnSelectEntering)에 푼다
    //  - spearFloatTime 안에 안 잡으면 사라지고, 같은 힐러가 새 창을 그으면 떠 있던 창은 사라진다(한 번에 하나)
    public class LightSpear : XRGrabInteractable
    {
        HealerController owner;
        HandLight hand;
        HealerConfig cfg;
        int stage;
        bool thrown, finished;
        Rigidbody body;
        Light glow;
        // 38차 떠 있기
        bool floating, waitRelease;
        float floatT0, bobW, appear = 1f, glowI;
        Transform bob;
        HealerSpearVisual vis;

        public bool Floating => floating && !isSelected && !finished;
        // 손이 쥐는 자리 (창 좌표 0). 떠 있는 동안 둥실거림과 상관없이 그대로
        public Vector3 GripPoint => transform.position;
        // 보이는 부분이 제자리에서 벗어난 거리 (자체 시험용)
        public float BobOffset => bob ? bob.localPosition.magnitude : 0f;
        // 38차 3회: 놓는 순간 (쥐는 방향 비교·던지기 동작 확인용). 속도·방향은 조준 보정 뒤, 각 = 놓을 때 창끝과 날아가는 방향 사이(이 각만큼 첫 물리 프레임에 휙 돈다)
        public float ReleaseSpeed { get; private set; } = -1f;
        public Vector3 ReleaseDir { get; private set; }
        public float ReleaseAngle { get; private set; } = -1f;

        public static LightSpear Create(HealerController owner, HandLight hand, int stage, GameObject visualPrefab)
        {
            var cfg = owner.cfg;
            var attach = hand.AttachPoint;
            var go = new GameObject($"LightSpear ({hand.name})");
            go.SetActive(false);
            bool floatIt = cfg.spearFloat;
            if (floatIt)
            {
                // 38차: 그은 자리(손잡이 = 지금 손 자리)에 끝이 위로 서서 뜬다. 날개 방향은 손 앞을 수평으로 편 쪽
                Vector3 side = Vector3.ProjectOnPlane(hand.HandTransform.forward, Vector3.up);
                if (side.sqrMagnitude < 1e-4f) side = Vector3.forward;
                go.transform.SetPositionAndRotation(attach.position, Quaternion.LookRotation(Vector3.up, -side.normalized));
            }
            else
            {
                // 창 앞 방향 = 손 앞 방향 (던지는 방향과 비슷하게). 38차 3회: 쥐는 방향(cfg.spearGrip)대로
                go.transform.SetPositionAndRotation(attach.position + attach.rotation * cfg.SpearGripPosition(hand.isRight), attach.rotation * cfg.SpearGripRotation(hand.isRight));
            }

            var col = go.AddComponent<CapsuleCollider>();
            col.direction = 2;   // Z축
            col.height = cfg.spearLength;
            col.radius = 0.035f;
            col.center = new Vector3(0f, 0f, cfg.spearLength * 0.15f);   // 손이 뒤쪽 1/3쯤을 쥔다

            var spear = go.AddComponent<LightSpear>();
            spear.owner = owner;
            spear.hand = hand;
            spear.cfg = cfg;
            spear.stage = stage;
            spear.body = go.GetComponent<Rigidbody>();
            spear.body.useGravity = false;
            spear.body.interpolation = RigidbodyInterpolation.Interpolate;
            spear.body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            spear.interactionManager = hand.Interactor.interactionManager;
            spear.interactionLayers = hand.Interactor.interactionLayers;
            spear.selectMode = InteractableSelectMode.Single;
            spear.movementType = MovementType.Instantaneous;
            spear.throwOnDetach = true;
            spear.throwVelocityScale = cfg.spearThrowScale;
            spear.useDynamicAttach = false;
            spear.attachEaseInTime = floatIt ? 0.08f : 0f;   // 떠 있던 세로 자세에서 손 방향으로 휙 돌지 않게 살짝
            // 38차 3회: 쥐는 방향. 창 쪽 잡는 자리(자식 "Grip")를 돌려 둔다: 손·리그는 안 건드림. Front면 예전처럼 창 원점이 잡는 자리
            if (cfg.spearGrip != SpearGrip.Front)
            {
                Quaternion gq = cfg.SpearGripRotation(hand.isRight);
                var ga = new GameObject("Grip").transform;
                ga.SetParent(go.transform, false);
                ga.localRotation = Quaternion.Inverse(gq);
                ga.localPosition = Quaternion.Inverse(gq) * -cfg.SpearGripPosition(hand.isRight);
                spear.attachTransform = ga;
            }
            if (spear.colliders.Count == 0) spear.colliders.Add(col);

            // 보이는 부분은 Bob 아래에 둔다 (떠 있는 동안 이것만 둥실거린다)
            spear.bob = new GameObject("Bob").transform;
            spear.bob.SetParent(go.transform, false);
            if (visualPrefab)
            {
                var v = Instantiate(visualPrefab, spear.bob);
                v.transform.localPosition = Vector3.zero;
                v.transform.localRotation = Quaternion.identity;
                spear.glow = v.GetComponentInChildren<Light>();
                spear.vis = v.GetComponentInChildren<HealerSpearVisual>(true);
                if (spear.vis)
                {
                    // 38차 2회 기획 "창은 단계에 따라 3단계는 몸체 자체가 더 크고 빛도 3단계 신성력처럼": 모양이 단계 배수만큼 커지니 판정 캡슐도 같이
                    // (3단계는 길이 1.2 → 1.38m: 창끝 12cm·뒤끝 6cm 더 나와 닿는 거리가 늘었다, 반지름 0.035 → 0.0525m)
                    spear.vis.SetStage(stage);
                    var k = spear.vis.BodyScale;
                    col.height *= k.y;
                    col.center *= k.y;
                    col.radius *= k.x;
                }
            }
            if (!spear.glow)
            {
                var lg = new GameObject("Glow");
                lg.transform.SetParent(spear.bob, false);
                lg.transform.localPosition = new Vector3(0f, 0f, cfg.spearLength * 0.4f);
                spear.glow = lg.AddComponent<Light>();
                spear.glow.type = LightType.Point;
                spear.glow.color = new Color(1f, 0.88f, 0.6f);
                spear.glow.range = 1.6f;
                spear.glow.intensity = 2f;
                spear.glow.shadows = LightShadows.None;
            }

            // 내 몸(캐릭터 컨트롤러, 펜던트)과는 부딪히지 않게
            owner.IgnoreMyBody(go.transform);

            // 38차: 나타나기 (0.25초 동안 빛이 차오름)
            spear.glowI = spear.glow ? spear.glow.intensity : 0f;
            spear.appear = 0f;
            spear.Appear(0f);
            if (floatIt)
            {
                // 같은 힐러가 띄워 둔 창은 하나만
                foreach (var old in FindObjectsByType<LightSpear>(FindObjectsSortMode.None))
                    if (old != spear && old.owner == owner && old.Floating) old.Finish(old.transform.position, quiet: true);
                spear.floating = true;
                spear.waitRelease = true;   // 그은 손은 그립을 한 번 놓아야 잡을 수 있다 (긋던 그립 그대로 잡히면 놓는 순간 던져짐)
                spear.floatT0 = Time.time;
                spear.body.isKinematic = true;
                HealerAudio.Play("SFX_SpearForm", attach.position);
                HealerHaptics.Pulse(hand, 0.6f, 0.1f);
            }

            go.SetActive(true);
            return spear;
        }

        void Appear(float k)
        {
            if (vis) vis.fade = k;
            if (glow) glow.intensity = glowI * k;
        }

        void Update()
        {
            if (finished) return;
            if (appear < 1f)
            {
                appear = Mathf.MoveTowards(appear, 1f, Time.deltaTime / 0.25f);
                Appear(appear);
            }
            if (waitRelease && (hand == null || !hand.Interactor || !hand.Interactor.selectInput.ReadIsPerformed())) waitRelease = false;
            // 둥실거림: 떠 있는 동안만, 잡히면 0.15초에 제자리로
            bobW = Mathf.MoveTowards(bobW, Floating ? 1f : 0f, Time.deltaTime / 0.15f);
            if (bob)
            {
                float ph = (Time.time - floatT0) / Mathf.Max(cfg.spearFloatPeriod, 0.1f) * Mathf.PI * 2f;
                // 시작은 0에서 (sin), 위아래 + 아주 조금 기울기(±1.5도)
                bob.localPosition = transform.InverseTransformVector(Vector3.up * (Mathf.Sin(ph) * cfg.spearFloatBob * bobW));
                bob.localRotation = Quaternion.Euler(Mathf.Sin(ph * 0.5f + 0.7f) * 1.5f * bobW, Mathf.Sin(ph * 0.37f + 2.1f) * 1.5f * bobW, 0f);
            }
            if (Floating && Time.time - floatT0 > cfg.spearFloatTime) Finish(transform.position, quiet: true);
        }

        public override bool IsSelectableBy(IXRSelectInteractor interactor)
        {
            if (thrown || finished || hand == null || waitRelease) return false;
            if (hand.UltLock && !isSelected) return false;   // 궁 중엔 떠 있던 창을 새로 못 쥔다 (놓는 순간 던져져서. 궁 설계 실패 목록 "창이 잘못 터진다")
            return base.IsSelectableBy(interactor) && ReferenceEquals(interactor, hand.Interactor);
        }

        protected override void OnSelectEntering(SelectEnterEventArgs args)
        {
            // 38차: 떠 있던 창. XRI가 여기서(base) 키네마틱 값을 기억하고 놓을 때 되돌리므로 먼저 풀어야 던질 때 속도가 들어간다
            if (floating)
            {
                floating = false;
                if (body) body.isKinematic = false;
            }
            base.OnSelectEntering(args);
        }

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            HealerHaptics.Pulse(args.interactorObject, 0.6f, 0.1f);
            if (!cfg.spearFloat) HealerAudio.Play("SFX_SpearForm", transform.position);   // 떠 있는 창은 생길 때 이미 냄
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            base.OnSelectExited(args);
            if (thrown || finished) return;
            thrown = true;
            if (args.isCanceled) { Finish(transform.position, quiet: true); return; }
            StartCoroutine(Flight());
        }

        IEnumerator Flight()
        {
            // XRI가 던지는 속도를 넣은 다음 물리 프레임까지 기다린다
            yield return new WaitForFixedUpdate();
            Vector3 v = body.linearVelocity;
            ReleaseSpeed = v.magnitude;
            if (v.magnitude < cfg.spearMinThrowSpeed)
            {
                HealerAudio.Play("SFX_Fizzle", transform.position, 0.5f);
                Finish(transform.position, quiet: true);
                yield break;
            }

            if (HealerCombat.TryFindAimTarget(transform.position, v, cfg.spearAimAngle, cfg.spearAimRange, cfg.hitMask, owner ? owner.IsOwn : null, out var aim))
                v = (aim - transform.position).normalized * v.magnitude;
            ReleaseSpeed = v.magnitude;
            ReleaseDir = v.normalized;
            ReleaseAngle = Vector3.Angle(transform.forward, v);
            body.linearVelocity = v;
            body.angularVelocity = Vector3.zero;
            if (vis) vis.Launch();   // 38차: 날아갈 때 꼬리 (조준 보정 뒤 방향으로)
            HealerHaptics.Pulse(hand, 0.5f, 0.1f);
            HealerAudio.Play("SFX_SpearThrow", transform.position);

            float end = Time.time + cfg.spearLifetime;
            while (!finished && Time.time < end)
            {
                if (body.linearVelocity.sqrMagnitude > 0.01f)
                    body.MoveRotation(Quaternion.LookRotation(body.linearVelocity));
                yield return new WaitForFixedUpdate();
            }
            if (!finished) Finish(transform.position, quiet: true);
        }

        void OnCollisionEnter(Collision c)
        {
            if (!thrown || finished) return;
            if (((1 << c.collider.gameObject.layer) & cfg.hitMask) == 0) return;
            if (owner && owner.IsOwn(c.collider.transform)) return;
            Vector3 point = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
            float damage = HealerConfig.At(cfg.spearDamage, stage);
            if (HealerCombat.DealDamage(c.collider, damage, point) && owner) owner.OnSpearHit(hand);
            Finish(point, quiet: false);
        }

        // 몸통이 트리거인 적(전사 쪽 슬라임 등). 피해 대상이 아닌 트리거(손 구, 펜던트 소켓 등)는 무시하고 계속 날아간다.
        // Stay도 보는 건 놓는 순간 이미 적과 겹쳐 있던 경우 때문
        void OnTriggerEnter(Collider other) => TryHitTrigger(other);
        void OnTriggerStay(Collider other) => TryHitTrigger(other);

        void TryHitTrigger(Collider other)
        {
            if (!thrown || finished || !other) return;
            if (((1 << other.gameObject.layer) & cfg.hitMask) == 0) return;
            if (owner && owner.IsOwn(other.transform)) return;
            if (!HealerCombat.IsDamageable(other)) return;
            Vector3 point = other.ClosestPoint(transform.position);
            float damage = HealerConfig.At(cfg.spearDamage, stage);
            if (HealerCombat.DealDamage(other, damage, point) && owner) owner.OnSpearHit(hand);
            Finish(point, quiet: false);
        }

        void Finish(Vector3 at, bool quiet)
        {
            if (finished) return;
            finished = true;
            if (!quiet)
            {
                HealerAudio.Play("SFX_SpearImpact", at);
                HealerHaptics.Pulse(hand, 0.4f, 0.08f);
            }
            if (body) { body.linearVelocity = Vector3.zero; body.isKinematic = true; }
            if (vis) vis.DetachTrail();   // 38차: 꼬리는 남겨 두고 옅어지면 지운다
            foreach (var c in colliders) if (c) c.enabled = false;
            StartCoroutine(FadeOut());
        }

        IEnumerator FadeOut()
        {
            float i0 = glow ? glow.intensity : 0f, f0 = vis ? vis.fade : 1f;
            for (float t = 0; t < 0.3f; t += Time.deltaTime)
            {
                if (glow) glow.intensity = Mathf.Lerp(i0, 0f, t / 0.3f);
                if (vis) vis.fade = Mathf.Lerp(f0, 0f, t / 0.3f);   // 38차: 창 모양도 같이 사라진다 (전엔 빛만 꺼지고 메시는 툭 사라짐)
                yield return null;
            }
            Destroy(gameObject);
        }
    }
}
