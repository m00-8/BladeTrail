using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BladeTrail.Healer
{
    // 궁의 열쇠 구멍 (설계 6.3). 떠 있는 펜던트 앞 ultKeyholeAhead, 몸 쪽을 봄. HealerUlt가 매 프레임 자리를 Origin에 맞춰 옮긴다.
    // 넣기: 손에 쥔 펜던트 꼭대기(그림 +Y · ultPendantTop)가 입구에서 ultInsertZone 안이고 그림 위가 홈 축과 ultInsertAngle 안이면 꽂힘
    //   → 잡기 변환기(UltTwistTransformer)를 목록 맨 끝에 끼워 위치는 홈에 고정하고 손 비틀기(홈 축 둘레)만 펜던트 회전으로 넘긴다.
    // 각도: 손 attach의 up을 홈 축 수직 평면에 투영해 기준(ref)과의 부호 있는 각도. 꽂는 순간과 다시 쥘 때마다 기준을 새로 잡고 그때 각도를 이어 붙인다.
    // |각도| ≥ ultTwistAngle이면 Turned 한 번 (XRI 처리 중이 아니라 HealerUlt.Update에서 넘긴다). Turner = 꽂은 손, 다 돌린 순간 쥔 손이 다르면 그 손
    // 모양 (Task 8): 가드 빛 방패(healer.barrierPrefab = D_kite73) 복사본을 높이 ultKeyholeHeight로 줄여 뒤에 세우고(방패 셰이더는 안 건드림, 펼침은 HealerBarrierVisual 그대로),
    //   그 앞(입구 바로 뒤)에 세로 홈 판(HealerUltGate 셰이더). 홈 테두리는 |각도|/ultTwistAngle만큼 아래부터 금빛으로 차고, 철컥 때 ultKeyFlashTime 번쩍. 돌린 뒤엔 다 찬 채.
    //   방패 프리팹이 없으면 금빛 반투명 판. 흩어질 때(12/10 기획 "그냥 흐릿하게 페이드 아웃") 홈·판은 _Appear로, 방패는 밝기·진하기 값을 같이 내려 크기 그대로 흐려진다
    public class UltKeyhole : MonoBehaviour
    {
        HealerUlt ult;
        HealerConfig cfg;
        Pendant pendant;
        UltTwistTransformer twist;
        Quaternion baseVisRot = Quaternion.identity;   // 꽂는 순간 그림 회전을 홈 축으로 맞춘 것
        Vector3 refDir;                                // 각도 기준 (홈 축 수직 평면)
        float baseAngle;
        bool snapping, turnPending, turned;
        IXRSelectInteractor turnBy;
        float snapStart;
        Pose snapFrom;
        float nextBuzz;
        int lastClick;
        Material slotMat, plateMat;
        readonly System.Collections.Generic.List<Mesh> meshes = new System.Collections.Generic.List<Mesh>();
        HealerBarrierVisual shield;
        Vector3 shieldScale;
        float slotRoll0;   // 꽂힐 때 홈을 펜던트 팔(그림 +X) 쪽으로 돌린 각도 (-90~90, 홈은 앞뒤가 같다)
        float flashAt = -1f, dissolveAt, dissolveFor = -1f;
        static readonly int FillId = Shader.PropertyToID("_Fill"), FlashId = Shader.PropertyToID("_Flash"), DissolveId = Shader.PropertyToID("_Dissolve"), AppearId = Shader.PropertyToID("_Appear");
        // 12/10 기획 "사라질때는 그냥 흐릿하게 페이드 아웃": 방패 셰이더(안 건드림)엔 전체 진하기 값이 없어서, 밝기·진하기 값들을 같은 배율로 내린다 (Blend One OneMinusSrcAlpha라 색·알파가 같이 줄어듦)
        static readonly string[] ShieldFadeProps = { "_RimGain", "_InnerGain", "_FillAlpha", "_EmblemAlpha", "_EmblemBody", "_DecorAlpha", "_AuraGain", "_Sheen", "_Fresnel", "_Occlude" };
        float[] shieldFadeBase;
        MaterialPropertyBlock shieldFadeBlock;
        const float SlotZ = 0.005f;   // 홈 판: 입구 바로 뒤 (꽂힌 꼭대기 ultInsertDepth 2cm가 홈 판 뒤로 들어가 보이게)
        const float ShieldGap = 0.025f;   // 방패 앞면: 홈 판 뒤 이만큼

        public Vector3 Mouth => transform.position;
        public Vector3 Axis => transform.forward;      // 홈 안쪽 = 플레이어 반대
        public bool Inserted { get; private set; }
        public float Angle { get; private set; }
        public HandLight Turner { get; private set; }
        public event Action<HandLight> Turned;
        public HealerBarrierVisual Shield => shield;
        public Vector3 ShieldBaseScale => shieldScale;   // 방패 처음 크기 (흐려질 때도 그대로인지 보는 데)
        public float SlotFill { get; private set; }     // 홈 테두리 금빛 찬 몫 0~1
        public float SlotFlash { get; private set; }    // 철컥 번쩍 1 → 0
        public Renderer SlotRenderer { get; private set; }
        public Vector3 SlotLong => SlotRenderer ? SlotRenderer.transform.up : transform.up;   // 홈 긴 쪽 (월드)

        public static UltKeyhole Spawn(HealerUlt ult, Vector3 mouth, Vector3 axis)
        {
            var go = new GameObject("UltKeyhole");
            go.transform.SetPositionAndRotation(mouth, Quaternion.LookRotation(axis, Vector3.up));
            var k = go.AddComponent<UltKeyhole>();
            k.ult = ult;
            k.cfg = ult.healer.cfg;
            k.pendant = ult.healer.Pendant;
            k.twist = go.AddComponent<UltTwistTransformer>();   // 펜던트 바깥 오브젝트에 붙여 XRI 자동 등록을 피한다
            k.twist.keyhole = k;
            k.BuildLook();
            k.pendant.Grab.selectEntered.AddListener(k.OnPendantGrabbed);
            return k;
        }

        public void Place(Vector3 mouth, Vector3 axis) => transform.SetPositionAndRotation(mouth, Quaternion.LookRotation(axis, Vector3.up));

        // 그림 기준 (펜던트 루트와 그림이 어긋나 있어도 맞게)
        Transform Vis => pendant.visual ? pendant.visual.transform : pendant.transform;
        Quaternion VisRel => Quaternion.Inverse(pendant.transform.rotation) * Vis.rotation;
        Vector3 VisOff => Quaternion.Inverse(pendant.transform.rotation) * (Vis.position - pendant.transform.position);

        // 각도 a일 때 펜던트 루트 자세: 그림 꼭대기가 입구 + 축·ultInsertDepth에 오고, 그림 위 = 축
        public Pose SlotPose(float angle)
        {
            Quaternion vis = Quaternion.AngleAxis(angle, Axis) * baseVisRot;
            Vector3 visPos = Mouth + Axis * cfg.ultInsertDepth - (vis * Vector3.up) * cfg.ultPendantTop;
            Quaternion root = vis * Quaternion.Inverse(VisRel);
            return new Pose(visPos - root * VisOff, root);
        }

        HandLight HolderLight()
        {
            var h = ult.healer;
            if (pendant.HeldBy(h.RightHand.Interactor)) return h.RightHand;
            if (pendant.HeldBy(h.LeftHand.Interactor)) return h.LeftHand;
            return null;
        }

        // HealerUlt.Update(Gate)가 매 프레임 부른다
        public void Tick()
        {
            if (turned) return;
            if (!Inserted)
            {
                var holder = HolderLight();
                if (!holder) return;
                Vector3 up = Vis.up;
                Vector3 top = Vis.position + up * cfg.ultPendantTop;
                if (Vector3.Distance(top, Mouth) <= cfg.ultInsertZone && Vector3.Angle(up, Axis) <= cfg.ultInsertAngle) Insert(holder);
                return;
            }
            if (turnPending)
            {
                turnPending = false;
                turned = true;
                flashAt = Time.time;
                var h = ult.healer;
                if (turnBy != null) Turner = ReferenceEquals(turnBy, h.RightHand.Interactor) ? h.RightHand : ReferenceEquals(turnBy, h.LeftHand.Interactor) ? h.LeftHand : Turner;
                Turned?.Invoke(Turner);
                return;
            }
            if (pendant.HandCount > 0)
            {
                float a = Mathf.Abs(Angle);
                if (Time.time >= nextBuzz)
                {
                    HealerHaptics.PulseHolders(pendant.Grab, Mathf.Lerp(0.1f, 0.6f, Mathf.Clamp01(a / cfg.ultTwistAngle)), 0.05f);
                    nextBuzz = Time.time + 0.05f;
                }
                int click = Mathf.FloorToInt(a / 15f);
                if (click != lastClick) { lastClick = click; HealerAudio.Play("SFX_UltKeyTurn", Mouth, 0.5f); }
            }
        }

        void Insert(HandLight holder)
        {
            Inserted = true;
            Turner = holder;
            baseVisRot = Quaternion.FromToRotation(Vis.up, Axis) * Vis.rotation;
            Vector3 blade = Vector3.ProjectOnPlane(baseVisRot * Vector3.right, Axis);
            float roll = blade.sqrMagnitude > 1e-6f ? Vector3.SignedAngle(transform.up, blade, Axis) : 0f;
            if (roll > 90f) roll -= 180f; else if (roll < -90f) roll += 180f;
            slotRoll0 = roll;
            Angle = 0f;
            baseAngle = 0f;
            refDir = HandDir(holder.Interactor);
            snapping = true;
            snapStart = Time.time;
            snapFrom = new Pose(pendant.transform.position, pendant.transform.rotation);
            var grab = pendant.Grab;
            grab.AddSingleGrabTransformer(twist);
            grab.MoveSingleGrabTransformerTo(twist, grab.singleGrabTransformersCount - 1);
            HealerHaptics.Pulse(holder, 0.4f, 0.05f);
            HealerAudio.Play("SFX_UltKeyInsert", Mouth);
        }

        // 다시 쥘 때: 그때 각도에서 이어 돌린다
        void OnPendantGrabbed(SelectEnterEventArgs a)
        {
            if (!Inserted || turned || a.interactorObject is XRSocketInteractor) return;
            baseAngle = Angle;
            refDir = HandDir(a.interactorObject as IXRInteractor);
            var h = ult.healer;
            if (!Turner) Turner = ReferenceEquals(a.interactorObject, h.RightHand.Interactor) ? h.RightHand : h.LeftHand;
        }

        Vector3 HandDir(IXRInteractor interactor)
        {
            Transform t = interactor != null ? interactor.GetAttachTransform(pendant.Grab) : null;
            if (!t) return Vector3.ProjectOnPlane(Vector3.up, Axis).normalized;
            Vector3 v = Vector3.ProjectOnPlane(t.up, Axis);
            if (v.magnitude < 0.1f) v = Vector3.ProjectOnPlane(t.right, Axis);
            return v.normalized;
        }

        // UltTwistTransformer.Process에서 (XRI 처리 중)
        internal void Process(XRGrabInteractable grab, XRInteractionUpdateOrder.UpdatePhase phase, ref Pose targetPose)
        {
            if (!Inserted || turned) return;
            if (phase == XRInteractionUpdateOrder.UpdatePhase.Dynamic && grab.interactorsSelecting.Count > 0)
            {
                IXRSelectInteractor holder = null;
                foreach (var i in grab.interactorsSelecting) if (!(i is XRSocketInteractor)) { holder = i; break; }
                if (holder != null)
                {
                    float raw = Vector3.SignedAngle(refDir, HandDir(holder), Axis);
                    Angle = Mathf.Clamp(baseAngle + raw, -95f, 95f);
                    if (!turnPending && Mathf.Abs(baseAngle + raw) >= cfg.ultTwistAngle) { turnPending = true; turnBy = holder; }
                }
            }
            Pose slot = SlotPose(Angle);
            if (snapping)
            {
                float k = cfg.ultInsertSnapTime > 0f ? Mathf.Clamp01((Time.time - snapStart) / cfg.ultInsertSnapTime) : 1f;
                if (k >= 1f) snapping = false;
                slot = new Pose(Vector3.Lerp(snapFrom.position, slot.position, k), Quaternion.Slerp(snapFrom.rotation, slot.rotation, k));
            }
            targetPose = slot;
        }

        public void RemoveTwist()
        {
            if (pendant && pendant.Grab && twist) pendant.Grab.RemoveSingleGrabTransformer(twist);
        }

        void BuildLook()
        {
            float h = cfg.ultKeyholeHeight;
            var pf = ult.healer.barrierPrefab;
            if (pf && pf.GetComponent<HealerBarrierVisual>())
            {
                var go = Instantiate(pf, transform);
                go.name = "KeyShield";
                foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);   // 지금 프리팹엔 없음. 생기면 hitMask ~0에 걸리니 뗀다
                shield = go.GetComponent<HealerBarrierVisual>();
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                Bounds b = LocalBounds(shield.shieldRenderer);   // 열쇠 구멍 자리 기준 (프리팹 안 Shield 자식이 y 0.14 올라가 있어서 메시 경계만 쓰면 위로 치우친다)
                float sc = h / Mathf.Max(b.size.y, 1e-3f);
                // 방패 +Z = 막 앞(쓰는 사람 반대) = 홈 안쪽. 몸 쪽 면(최소 z)이 홈 판 뒤 ShieldGap에 오게, 가운데를 입구에
                go.transform.localScale = Vector3.one * sc;
                go.transform.localPosition = new Vector3(-b.center.x * sc, -b.center.y * sc, SlotZ + ShieldGap - b.min.z * sc);
                shieldScale = go.transform.localScale;
                shield.Restart();
            }
            else
            {
                plateMat = UltGateMesh.NewMaterial("M_UltKeyPlate (runtime)");
                if (plateMat) plateMat.SetColor("_BodyColor", new Color(1f, 0.86f, 0.5f, 0.35f));
                Panel("Plate", plateMat, -h * 0.35f, h * 0.35f, -h * 0.5f, h * 0.5f, SlotZ + ShieldGap);
            }
            // 세로 홈: 폭 3cm · 높이 13cm(펜던트 팔 폭보다 길게), 안은 어둡고 테두리 6mm 금빛
            slotMat = UltGateMesh.NewMaterial("M_UltKeySlot (runtime)");
            if (slotMat)
            {
                slotMat.SetColor("_BodyColor", new Color(0.1f, 0.07f, 0.03f, 0.8f));
                slotMat.SetColor("_RimColor", new Color(1f, 0.82f, 0.35f, 1f));
                slotMat.SetColor("_RimDim", new Color(0.45f, 0.38f, 0.25f, 0.75f));
                slotMat.SetFloat("_RimWidth", 0.006f);
                slotMat.SetFloat("_Glow", 1.3f);
                slotMat.SetFloat(FillId, 0f);
                // 방패(Transparent+4)보다 나중에 그려야 안 덮인다. 둘 다 ZWrite Off라 깊이로는 안 가려짐
                var under = shield && shield.shieldRenderer ? shield.shieldRenderer.sharedMaterial : plateMat;
                slotMat.renderQueue = (under ? under.renderQueue : 3000) + 1;
            }
            SlotRenderer = Panel("Slot", slotMat, -0.015f, 0.015f, -0.065f, 0.065f, SlotZ);
        }

        // 렌더러 메시 경계 상자를 이 열쇠 구멍 자리 기준으로 (여덟 모서리)
        Bounds LocalBounds(Renderer r)
        {
            var mf = r ? r.GetComponent<MeshFilter>() : null;
            if (!mf || !mf.sharedMesh) return new Bounds(Vector3.zero, Vector3.one);
            var mb = mf.sharedMesh.bounds;
            var lb = new Bounds(transform.InverseTransformPoint(r.transform.TransformPoint(mb.min)), Vector3.zero);
            for (int i = 0; i < 8; i++)
                lb.Encapsulate(transform.InverseTransformPoint(r.transform.TransformPoint(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f)))));
            return lb;
        }

        MeshRenderer Panel(string name, Material m, float x0, float x1, float y0, float y1, float z)
        {
            var mesh = UltGateMesh.Panel(name, x0, x1, y0, y1, 0f);
            meshes.Add(mesh);
            var r = UltGateMesh.Attach(name, transform, mesh, m, new Vector2(x1 - x0, y1 - y0), false);
            r.transform.localPosition = new Vector3(0f, 0f, z);
            return r;
        }

        void LateUpdate()
        {
            if (!cfg) return;
            SlotFill = turned ? 1f : Mathf.Clamp01(Mathf.Abs(Angle) / Mathf.Max(cfg.ultTwistAngle, 1f));
            SlotFlash = flashAt >= 0f ? Mathf.Clamp01(1f - (Time.time - flashAt) / Mathf.Max(cfg.ultKeyFlashTime, 0.01f)) : 0f;
            float dis = dissolveFor < 0f ? 0f : dissolveFor > 0f ? Mathf.Clamp01((Time.time - dissolveAt) / dissolveFor) : 1f;
            if (slotMat)
            {
                slotMat.SetFloat(FillId, SlotFill);
                slotMat.SetFloat(FlashId, SlotFlash);
                slotMat.SetFloat(DissolveId, 0f);
                slotMat.SetFloat(AppearId, 1f - dis);
            }
            if (plateMat)
            {
                plateMat.SetFloat(DissolveId, 0f);
                plateMat.SetFloat(AppearId, 1f - dis);
            }
            if (SlotRenderer && Inserted)
            {
                float k = cfg.ultInsertSnapTime > 0f ? Mathf.Clamp01((Time.time - snapStart) / cfg.ultInsertSnapTime) : 1f;
                SlotRenderer.transform.localRotation = Quaternion.AngleAxis(slotRoll0 * k + Angle, Vector3.forward);
            }
            if (shield && dis > 0f) FadeShield(1f - dis);
        }

        // 방패 복사본만 (MaterialPropertyBlock — 공유 재질·진짜 방패는 그대로). HealerBarrierVisual은 블록을 읽어 _Open만 바꿔 넣어서 여기 값이 남는다
        void FadeShield(float k)
        {
            var r = shield.shieldRenderer;
            if (!r || !r.sharedMaterial) return;
            if (shieldFadeBase == null)
            {
                shieldFadeBase = new float[ShieldFadeProps.Length];
                for (int i = 0; i < ShieldFadeProps.Length; i++)
                    shieldFadeBase[i] = r.sharedMaterial.HasProperty(ShieldFadeProps[i]) ? r.sharedMaterial.GetFloat(ShieldFadeProps[i]) : 0f;
                shieldFadeBlock = new MaterialPropertyBlock();
            }
            r.GetPropertyBlock(shieldFadeBlock);
            for (int i = 0; i < ShieldFadeProps.Length; i++) shieldFadeBlock.SetFloat(ShieldFadeProps[i], shieldFadeBase[i] * Mathf.Clamp01(k));
            r.SetPropertyBlock(shieldFadeBlock);
        }

        public void Dissolve(float seconds)
        {
            RemoveTwist();
            if (dissolveFor < 0f) { dissolveAt = Time.time; dissolveFor = Mathf.Max(0f, seconds); }
            Destroy(gameObject, Mathf.Max(0f, seconds));
        }

        void OnDestroy()
        {
            RemoveTwist();
            if (pendant && pendant.Grab) pendant.Grab.selectEntered.RemoveListener(OnPendantGrabbed);
            if (slotMat) Destroy(slotMat);
            if (plateMat) Destroy(plateMat);
            foreach (var m in meshes) if (m) Destroy(m);
        }
    }
}
