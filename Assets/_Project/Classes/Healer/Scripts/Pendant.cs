using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BladeTrail.Healer
{
    // 가슴에 걸린 십자가 펜던트. 잡기(두 손 가능), 놓으면 가슴으로 돌아가 소켓에 걸림.
    // XRI 이벤트: Hover(발광), Select(잡기, 소켓), Activate는 빛손 바꿔 쥐기에서 LightOrb 쪽이 받는다.
    // 같은 오브젝트에 XR Grab Interactable(Select Mode = Multiple)과 Rigidbody를 둔다.
    // 12/9부터 PF_Healer의 pendantPrefab = PF_HealerPendant(진짜 모양): 광채·홈 금빛·보석을 여기서 상태에 따라 켠다(UpdateRealVisual), 끈은 PendantCord가 목에 건다.
    // 프리팹이 비면 예전 임시 큐브 십자가 + 점광 두 개로 돌아간다.
    [RequireComponent(typeof(XRGrabInteractable))]
    public class Pendant : MonoBehaviour
    {
        public HealerConfig cfg;
        [Tooltip("PendantMount 아래 SocketAttach의 XR Socket Interactor")]
        public XRSocketInteractor socket;
        [Tooltip("보석(궁 게이지 표시). 비워도 된다")]
        public Light gemLight;
        [Tooltip("십자가 전체 발광(Hover, 기도 충전 표시). 비워도 된다")]
        public Light crossLight;
        [Tooltip("평소/강조 머티리얼 교체용. 비워도 된다")]
        public Renderer crossRenderer;
        public Material idleMaterial, glowMaterial, cooldownMaterial;
        [Tooltip("진짜 펜던트 모양(PF_HealerPendant의 Visual). 비우면 자식에서 찾는다. 없으면(임시 큐브 십자가) 위 빛·머티리얼만 쓴다")]
        public HealerPendantVisual visual;

        public XRGrabInteractable Grab { get; private set; }
        // 손에 없고 소켓에 걸려 있음 (돌아가는 중 아님). 이때 펜던트는 XRI가 그리기 직전에 소켓 자리로 옮긴다
        public bool Seated => socket && returning == null && HandCount == 0 && socket.IsSelecting(Grab);
        public Transform SocketTarget => socket ? (socket.attachTransform ? socket.attachTransform : socket.transform) : null;
        public bool PrayerCharged => Time.time < prayerUntil;
        public bool OnCooldown { get; set; }
        public int HandCount
        {
            get
            {
                int n = 0;
                foreach (var i in Grab.interactorsSelecting) if (!(i is XRSocketInteractor)) n++;
                return n;
            }
        }

        Rigidbody rb;
        Coroutine returning;
        float prayerUntil = -1f, gauge01, absorbFlash, prayerProgress;
        float visualGlow, sentGlow = -1f, sentGauge = -1f, sentRadiance = -1f;
        int handHovers;
        bool exitSocketPending;

        void Awake()
        {
            Grab = GetComponent<XRGrabInteractable>();
            rb = GetComponent<Rigidbody>();
            if (rb) { rb.isKinematic = true; rb.useGravity = false; }
            if (!visual) visual = GetComponentInChildren<HealerPendantVisual>(true);
        }

        void OnEnable()
        {
            Grab.selectEntered.AddListener(OnGrabbed);
            Grab.selectExited.AddListener(OnReleased);
            Grab.hoverEntered.AddListener(OnHoverIn);
            Grab.hoverExited.AddListener(OnHoverOut);
        }

        void OnDisable()
        {
            Grab.selectEntered.RemoveListener(OnGrabbed);
            Grab.selectExited.RemoveListener(OnReleased);
            Grab.hoverEntered.RemoveListener(OnHoverIn);
            Grab.hoverExited.RemoveListener(OnHoverOut);
        }

        void Start()
        {
            if (!cfg) Debug.LogError("[Pendant] HealerConfig가 비어 있음", this);
            if (socket && !Grab.isSelected) SnapIntoSocket();
        }

        // 12/9 궁: 켜져 있으면 손이 다 놓아도 가슴으로 안 돌아가고 정해진 자리에 고정 (HealerUlt가 켜고 끈다)
        public bool UltHolding { get; private set; }

        // 돌아가기 멈춤, Kinematic, 소켓 끔(고정 중 가슴 소켓이 못 잡게). 아무 손도 안 쥐었으면 pose에 고정
        public void BeginUltHold(Pose pose)
        {
            UltHolding = true;
            if (returning != null) { StopCoroutine(returning); returning = null; }
            if (rb) rb.isKinematic = true;
            if (socket) socket.socketActive = false;
            if (HandCount == 0) transform.SetPositionAndRotation(pose.position, pose.rotation);
        }

        // 고정 자리 옮기기 (손이 쥐고 있으면 손을 따른다)
        public void SetUltHoldPose(Pose pose)
        {
            if (UltHolding && HandCount == 0) transform.SetPositionAndRotation(pose.position, pose.rotation);
        }

        // 고정 풀기: 소켓 켬, 아무 손도 안 쥐었으면 지금처럼 가슴으로 (OnReleased와 같은 지킴 — 정리 중엔 아무것도 안 함)
        public void EndUltHold()
        {
            if (!UltHolding) return;
            UltHolding = false;
            if (socket) socket.socketActive = true;
            if (HandCount > 0 || !socket || !isActiveAndEnabled || returning != null) return;
            returning = StartCoroutine(ReturnToSocket());
        }

        public bool HeldBy(IXRSelectInteractor interactor) =>
            interactor != null && Grab.interactorsSelecting.Contains(interactor);

        public void SetGauge01(float v) => gauge01 = Mathf.Clamp01(v);
        // 두 손 기도 진행도 0~1 (펜던트 빛이 점점 커진다)
        public void SetPrayerProgress(float k) => prayerProgress = Mathf.Clamp01(k);
        public void SetPrayerCharged(float seconds) => prayerUntil = Time.time + seconds;
        public void ClearPrayerCharge() => prayerUntil = -1f;

        // 빛손의 빛이 스며들었을 때 (놓기 흡수, 트리거 바꿔 쥐기 둘 다)
        public void OnLightAbsorbed(HandLight from)
        {
            absorbFlash = 1f;
            HealerHaptics.Pulse(from, 0.3f, 0.06f);
            HealerAudio.Play("SFX_PendantAbsorb", transform.position, 0.7f);
        }

        void OnGrabbed(SelectEnterEventArgs a)
        {
            if (a.interactorObject is XRSocketInteractor) return;
            if (returning != null) { StopCoroutine(returning); returning = null; }
            exitSocketPending = true;   // 소켓 해제는 이벤트 밖(다음 Update)에서
            HealerHaptics.Pulse(a.interactorObject, 0.3f, 0.08f);
            HealerAudio.Play("SFX_PendantGrab", transform.position);
        }

        void OnReleased(SelectExitEventArgs a)
        {
            if (a.interactorObject is XRSocketInteractor) return;
            if (HandCount > 0) return;              // 아직 다른 손이 쥐고 있음
            if (UltHolding) return;                 // 12/9 궁: 놓은 자리에 그대로 (HealerUlt가 자리를 정한다)
            if (!socket || !isActiveAndEnabled) return;
            returning = StartCoroutine(ReturnToSocket());
        }

        void OnHoverIn(HoverEnterEventArgs a)
        {
            if (a.interactorObject is XRSocketInteractor) return;
            handHovers++;
            HealerHaptics.Pulse(a.interactorObject, 0.15f, 0.05f);
        }

        void OnHoverOut(HoverExitEventArgs a)
        {
            if (a.interactorObject is XRSocketInteractor) return;
            handHovers = Mathf.Max(0, handHovers - 1);
        }

        void Update()
        {
            if (exitSocketPending)
            {
                exitSocketPending = false;
                if (socket && HandCount > 0 && socket.IsSelecting(Grab))
                    Grab.interactionManager.SelectExit((IXRSelectInteractor)socket, (IXRSelectInteractable)Grab);
            }
            UpdateVisuals();
        }

        // 손이 어디서 놓든 날려 보낸 뒤 직접 소켓에 넣는다 (소켓은 가까이 놓을 때만 잡으므로)
        IEnumerator ReturnToSocket()
        {
            if (rb) rb.isKinematic = true;
            Transform target = socket.attachTransform ? socket.attachTransform : socket.transform;
            Vector3 p0 = transform.position;
            Quaternion r0 = transform.rotation;
            float time = cfg ? cfg.pendantReturnTime : 0.25f;
            for (float t = 0; t < time; t += Time.deltaTime)
            {
                float k = t / time;
                transform.SetPositionAndRotation(Vector3.Lerp(p0, target.position, k), Quaternion.Slerp(r0, target.rotation, k));
                yield return null;
            }
            returning = null;
            SnapIntoSocket();
            HealerAudio.Play("SFX_PendantClick", transform.position, 0.6f);
        }

        void SnapIntoSocket()
        {
            if (!socket || !Grab.interactionManager) return;
            Transform target = socket.attachTransform ? socket.attachTransform : socket.transform;
            transform.SetPositionAndRotation(target.position, target.rotation);
            if (!socket.IsSelecting(Grab))
                Grab.interactionManager.SelectEnter((IXRSelectInteractor)socket, (IXRSelectInteractable)Grab);
        }

        void UpdateVisuals()
        {
            absorbFlash = Mathf.MoveTowards(absorbFlash, 0f, Time.deltaTime * 3f);
            float hover = handHovers > 0 || HandCount > 0 ? 1f : 0f;
            float idle = cfg ? cfg.pendantIdleGlow : 0.3f;
            float hoverGlow = cfg ? cfg.pendantHoverGlow : 1f;

            if (crossLight)
            {
                float k = Mathf.Lerp(idle, hoverGlow, hover);
                if (PrayerCharged)
                {
                    // 충전 중 맥동, 남은 시간이 줄수록 약해지고 두 손으로 쥐면 점점 커진다
                    float left = cfg ? Mathf.Clamp01((prayerUntil - Time.time) / cfg.prayerWindow) : 1f;
                    k = (1f + 0.5f * left) + 0.4f * Mathf.Sin(Time.time * 8f) + prayerProgress * 2f;
                }
                if (OnCooldown) k = 0f;
                crossLight.intensity = k + absorbFlash * 2f;
            }
            float g = gauge01 >= 1f ? 1f + 0.4f * Mathf.Sin(Time.time * 5f) : gauge01;
            if (gemLight) gemLight.intensity = g;
            if (crossRenderer)
            {
                var m = OnCooldown ? cooldownMaterial : (hover > 0f || PrayerCharged ? glowMaterial : idleMaterial);
                if (m && crossRenderer.sharedMaterial != m) crossRenderer.sharedMaterial = m;
            }
            if (visual) UpdateRealVisual(hover, g);
        }

        // 진짜 펜던트 모양 (12/9 연결). 광채 세기는 HealerPendantVisual.SetRadiance 설명의 자리 그대로:
        //  걸고만 있음 0.15 · 손을 댐/쥠 0.45 · 성호 뒤(기도 가능) 0.55~0.75에서 맥동 → 두 손으로 버티면 1까지 · 빛 흡수 번쩍 +0.5(최대 1.5) · 대기 시간 0(꺼짐)
        //  홈 금빛(SetState glow)은 펜던트 시안 촬영과 같게 0.45부터 1, 걸고만 있을 땐 0 (0.2초에 걸쳐 바뀜). 보석(gauge)은 보석 빛(gemLight)과 같은 값
        void UpdateRealVisual(float hover, float gauge)
        {
            float rad;
            if (OnCooldown) rad = 0f;
            else if (PrayerCharged)
            {
                float left = cfg ? Mathf.Clamp01((prayerUntil - Time.time) / cfg.prayerWindow) : 1f;
                rad = Mathf.Lerp(0.55f + 0.2f * left, 1f, prayerProgress) + 0.1f * Mathf.Sin(Time.time * 8f);
            }
            else rad = Mathf.Lerp(0.15f, 0.45f, hover);
            if (!OnCooldown) rad = Mathf.Min(1.5f, rad + absorbFlash * 0.5f);
            float glowTarget = OnCooldown ? 0f : (hover > 0f || PrayerCharged || absorbFlash > 0f ? 1f : 0f);
            visualGlow = Mathf.MoveTowards(visualGlow, glowTarget, Time.deltaTime * 5f);
            if (Mathf.Abs(visualGlow - sentGlow) > 0.001f || Mathf.Abs(gauge - sentGauge) > 0.001f)
            {
                visual.SetState(visualGlow, gauge);
                sentGlow = visualGlow; sentGauge = gauge;
            }
            if (Mathf.Abs(rad - sentRadiance) > 0.001f)
            {
                visual.SetRadiance(rad);
                sentRadiance = rad;
            }
        }
    }
}
