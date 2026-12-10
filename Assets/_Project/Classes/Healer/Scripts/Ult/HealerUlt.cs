using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BladeTrail.Healer
{
    public enum UltPhase { Idle, Wrapping, Gate, Chained, Finale, Dissolving }

    // 궁 "천상의 문" 진행 담당 (설계 ULT_Healer.md, 계획 ULT_Healer_Plan.md). HealerController.BuildSkills가 런타임에 붙인다.
    // 1) 반 감싸기(설계 6.1): 게이지 가득 + 한 손이 펜던트를 쥠 + 다른 손이 빛(1단계 이상) → 펜던트 위로 올린 판정 원의 한쪽 반을 2초 안에 덮으면 궁 시작(Gate).
    // 2) Gate(설계 6.2, 6.4, 6.7): 하늘에 문(UltGate), 펜던트가 손에서 빠져 가슴 앞에 뜨고 그 앞에 열쇠 구멍(UltKeyhole).
    // 3) 떠 있는 펜던트를 쥐고 홈에 꽂아 90° → Chained(설계 6.3): 펜던트는 가슴으로, 게이지 0.
    // 4) 사슬(설계 5.1, 6.5, 6.6): 문짝 문양 둘레에서 날아와 돌린 손목에 감김 → 그립을 풀었다 다시 쥐면 팽팽 → 팽팽한 채 문 반대로 재끼면 사슬이 끊어지고 문이 열리고 Finale.
    // 5) 마무리(설계 13장): 네 문이 열린 ultBindTime 동안 문 범위 안 적을 묶고 나눠 친다(UltBind). 이때부터 손은 자유. 그 뒤 문이 닫히고 흐려져 Idle (게이지 0 그대로).
    // 손이 묶인 동안(Gate·Chained, 취소로 흩어질 때): 양손 잠금(빛·바꿔 쥐기·창), 기도·성호 끔, 가드 결과 무시, 정면 공격 무효. 10초 넘으면 취소.
    [DefaultExecutionOrder(60)]   // HandLight(50)가 이번 프레임 빛 상태를 정한 뒤
    public class HealerUlt : MonoBehaviour
    {
        public HealerController healer;

        public UltPhase Phase { get; private set; }
        public HandLight LightHand { get; private set; }     // 감싼 손
        public HandLight PendantHand { get; private set; }   // 시작 때 펜던트를 쥔 손
        public Vector3 RingCenter { get; private set; }      // 올린 판정 원 가운데 (월드)
        public bool RingVisible { get; private set; }        // 조건이 맞아 판정 고리를 보여 줄 때
        public IReadOnlyList<float> WrapCovered => white;    // 지금 보이는 흰빛 칸 (감싸는 동안 = 덮인 칸, 시작 뒤엔 풀리는 중)
        public event Action<UltPhase> PhaseChanged;

        // Gate 시작 때 정한 자리. XR Origin 기준으로 들고 있다가 매번 월드로 바꾼다 (걷기·스냅 회전 중에도 손이 닿게)
        public Vector3 Forward => OriginDir(forwardLocal);                                // 머리 앞 수평 방향
        public Vector3 FloatAnchor => OriginPoint(anchorLocal);                          // 펜던트가 떠 있는 자리
        public Vector3 KeyholeMouth => FloatAnchor + Forward * (Cfg ? Cfg.ultKeyholeAhead : 0.1f);
        public float GateStartTime { get; private set; } = -1f;
        public bool LocksGuard => locked;                                                 // Gate 시작 ~ 문 열림 (취소면 다 흩어질 때까지)
        public bool Busy => Phase == UltPhase.Wrapping || locked;                         // 기도·성호를 끄는 동안. 묶는 동안(Finale)은 손이 자유라 아니다
        public UltBind Bind { get; private set; }                                         // 적 묶기 (Finale 동안)
        public UltBindChains BindChains { get; private set; }                             // 적을 묶는 사슬 그림 (Finale 동안)
        public int ReadyCount { get; private set; }                                       // 게이지 가득 알림 횟수 (시험용)
        public UltFourGates Gates { get; private set; }                                   // 네 문 (Gate 시작 때 생김, 취소·끝에 흩어짐)
        public UltGate Gate => Gates ? Gates.Front : null;                                // 앞문 (손 사슬·재끼기·열림 판정)
        public UltKeyhole Keyhole { get; private set; }                                   // 열쇠 구멍 (떠 있는 펜던트 앞)
        public HandLight KeyHand { get; private set; }                                    // 90°까지 돌린 손 (사슬이 감길 손)
        public UltWrapRing Ring { get; private set; }                                      // 올린 판정 고리 (가), 펜던트 그림 아래 (처음 Update에서 붙임)
        public UltChains Chains { get; private set; }                                     // 사슬 (4단계, 돌린 손목 ↔ 문짝 앞면 문양 둘레, 재끼면 끊어짐)
        public bool Taut => latch != null && latch.Taut;                                  // 다시 쥐어 사슬이 팽팽한 동안

        readonly float[] white = new float[UltWrapDetector.Bins];
        UltWrapDetector wrap;
        bool whiteShown;          // 펜던트 그림에 흰빛을 넘기는 중 (떠날 때 한 번 지운다)
        float whiteFade = -1f;    // 궁 시작 뒤 흰빛 풀림 1 → 0
        int lastCovered;
        float nextWrapBuzz;

        Vector3 forwardLocal = Vector3.forward, anchorLocal;
        Pose floatFrom;
        float floatStart, dissolveUntil;
        int lastHands;
        bool locked;
        XRSelectFilterDelegate selectFilter;
        Pendant filtered;
        UltGripLatch latch;
        UltYankDetector yank;
        bool pushed;   // 재끼기로 문을 민 뒤 (열릴 때까지 기다림)
        float pushedAt, chainStart, slackSince, nextNag, secondNagAt = -1f, nagAmp, nextCoilBuzz;
        float closedAt = -1f;   // 묶기가 끝나고 문이 다 닫히는 때 (그 전엔 -1)

        HealerConfig Cfg => healer ? healer.cfg : null;
        Transform OriginT => healer ? healer.Origin : null;
        Vector3 OriginDir(Vector3 local) => OriginT ? OriginT.TransformDirection(local) : local;
        Vector3 OriginPoint(Vector3 local) => OriginT ? OriginT.TransformPoint(local) : local;

        // 문이 솟는 프레임에 한꺼번에 안 읽게 미리
        void Start()
        {
            UltGateArt.Load();
            UltGateInside.Preload();
        }

        void Update()
        {
            var cfg = Cfg;
            if (!cfg || !healer.Ready) return;
            wrap ??= new UltWrapDetector(cfg);
            if (!Ring && healer.Pendant && healer.Pendant.visual) Ring = UltWrapRing.Attach(this, healer.Pendant.visual);

            if (Phase == UltPhase.Idle || Phase == UltPhase.Wrapping) UpdateWrap(cfg);
            else ClearSpearBlock();
            if (Phase == UltPhase.Gate || Phase == UltPhase.Chained)
            {
                if (Time.time - GateStartTime > cfg.ultTimeout && (!pushed || Time.time - pushedAt > 2f)) Cancel();   // 재낀 뒤엔 문이 다 열릴 때까지 기다린다
                else
                {
                    if (Keyhole)
                    {
                        Keyhole.Place(KeyholeMouth, Forward);
                        if (Phase == UltPhase.Gate) Keyhole.Tick();
                    }
                    UpdateFloat(cfg);
                    if (Phase == UltPhase.Chained) UpdateChains(cfg);
                }
            }
            if (Phase == UltPhase.Finale) UpdateFinale(cfg);
            if (Phase == UltPhase.Dissolving && Time.time >= dissolveUntil) FinishIdle();
            UpdateWhite(cfg);
        }

        // 1) 반 감싸기
        void UpdateWrap(HealerConfig cfg)
        {
            var p = healer.Pendant;
            HandLight holder = null, lit = null;
            bool ok = p && healer.Gauge >= cfg.gaugeMax - 0.001f && p.HandCount == 1;
            if (ok)
            {
                if (p.HeldBy(healer.RightHand.Interactor)) holder = healer.RightHand;
                else if (p.HeldBy(healer.LeftHand.Interactor)) holder = healer.LeftHand;
                lit = holder ? holder.otherHand : null;
                ok = lit && lit.IsLit && lit.Stage >= 1;
            }
            Transform t = p ? (p.visual ? p.visual.transform : p.transform) : null;
            if (ok) RingCenter = t.position + t.up * cfg.ultWrapRaise;
            RingVisible = ok;

            foreach (var h in new[] { healer.RightHand, healer.LeftHand })
                if (h) h.UltSpearBlock = ok && h == lit && Vector3.Distance(h.AttachPoint.position, RingCenter) <= cfg.ultSpearBlockRadius;

            if (!ok)
            {
                if (wrap.Started || Phase == UltPhase.Wrapping) { wrap.Reset(); SetPhase(UltPhase.Idle); }
                LightHand = PendantHand = null;
                lastCovered = 0;
                return;
            }
            LightHand = lit;
            PendantHand = holder;

            bool done = wrap.Tick(RingCenter, t.right, t.up, lit.AttachPoint.position, Time.time);
            var cov = wrap.Covered;
            int count = 0;
            for (int i = 0; i < white.Length; i++) { white[i] = cov[i]; if (cov[i] > 0.5f) count++; }
            if (count > lastCovered) HealerAudio.Play("SFX_UltWrapHum", lit.AttachPoint.position, 0.5f);
            lastCovered = count;
            if (count > 0 && Time.time >= nextWrapBuzz)
            {
                HealerHaptics.Pulse(lit, Mathf.Lerp(0.05f, 0.4f, count / (float)(UltWrapDetector.Bins / 2)), 0.05f);
                nextWrapBuzz = Time.time + 0.05f;
            }

            if (done) { StartGate(cfg); return; }
            if (wrap.Started && Phase == UltPhase.Idle) SetPhase(UltPhase.Wrapping);
            else if (!wrap.Started && Phase == UltPhase.Wrapping) SetPhase(UltPhase.Idle);
        }

        // 2) 궁 시작: 빛 소모 → 자리 정하기 → 펜던트 고정 → 쥔 손 놓게 함 → 잡기 거르개·잠금
        void StartGate(HealerConfig cfg)
        {
            var p = healer.Pendant;
            LightHand.Consume();
            ClearSpearBlock();
            wrap.Reset();
            whiteFade = 1f;
            lastCovered = 0;
            RingVisible = false;

            Transform head = healer.Head;
            Vector3 fwd = Vector3.ProjectOnPlane(head ? head.forward : transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = OriginT ? Vector3.ProjectOnPlane(OriginT.forward, Vector3.up) : Vector3.forward;
            fwd.Normalize();
            Vector3 eye = head ? head.position : transform.position;
            Vector3 anchor = eye + fwd * cfg.ultFloatForward + Vector3.down * cfg.ultFloatDown;
            forwardLocal = OriginT ? OriginT.InverseTransformDirection(fwd) : fwd;
            anchorLocal = OriginT ? OriginT.InverseTransformPoint(anchor) : anchor;
            GateStartTime = Time.time;
            pushed = false;
            Gates = UltFourGates.Spawn(healer, eye, fwd);
            Keyhole = UltKeyhole.Spawn(this, KeyholeMouth, Forward);
            Keyhole.Turned += OnTurned;

            floatFrom = new Pose(p.transform.position, p.transform.rotation);
            floatStart = Time.time;
            p.BeginUltHold(floatFrom);
            PendantHand.ReleaseHeld();
            lastHands = 0;
            AddFilter(p);
            SetLocks(true);
            HealerHaptics.Both(0.5f, 0.3f);
            HealerAudio.Play("SFX_UltGateAppear", anchor);
            SetPhase(UltPhase.Gate);
        }

        // 아무 손도 안 쥔 동안 펜던트를 떠 있는 자리로 (쥐었다 놓으면 그 자리에서 다시 떠오른다)
        void UpdateFloat(HealerConfig cfg)
        {
            var p = healer.Pendant;
            if (!p || !p.UltHolding) return;
            int hands = p.HandCount;
            if (hands == 0 && lastHands > 0)
            {
                floatFrom = new Pose(p.transform.position, p.transform.rotation);
                floatStart = Time.time;
            }
            lastHands = hands;
            if (hands > 0) return;
            if (Keyhole && Keyhole.Inserted) { p.SetUltHoldPose(Keyhole.SlotPose(Keyhole.Angle)); return; }   // 꽂힌 채 놓으면 그 각도로 홈에
            Pose to = AnchorPose(p);
            float k = cfg.ultFloatTime > 0f ? Mathf.Clamp01((Time.time - floatStart) / cfg.ultFloatTime) : 1f;
            k = k * k * (3f - 2f * k);
            p.SetUltHoldPose(new Pose(Vector3.Lerp(floatFrom.position, to.position, k), Quaternion.Slerp(floatFrom.rotation, to.rotation, k)));
        }

        // 떠 있는 펜던트 자세: 그림 위(+Y) = 월드 위, 그림 앞면(+Z, HealerPendantVisual 좌표)이 플레이어 쪽
        Pose AnchorPose(Pendant p)
        {
            Quaternion visualWant = Quaternion.LookRotation(-Forward, Vector3.up);
            Quaternion rel = p.visual ? Quaternion.Inverse(p.transform.rotation) * p.visual.transform.rotation : Quaternion.identity;
            return new Pose(FloatAnchor, visualWant * Quaternion.Inverse(rel));
        }

        // 3) 90° 철컥 → 4단계: 고정 풀기 → 돌린 손 놓게 함(펜던트는 가슴으로) → 변환기 빼기 → 게이지 0 → Chained (꼭 이 순서).
        // 그립은 눌린 채라 StateChange 손은 다시 안 잡고, UltLock이라 빛도 안 켜진다
        void OnTurned(HandLight turner)
        {
            var p = healer.Pendant;
            if (p)
            {
                p.EndUltHold();
                if (turner) turner.ReleaseHeld();
                foreach (var h in new[] { healer.RightHand, healer.LeftHand })
                    if (h && p.HeldBy(h.Interactor)) h.ReleaseHeld();
            }
            if (Keyhole) Keyhole.RemoveTwist();
            healer.SetGauge(0f);
            KeyHand = turner;
            if (turner) HealerHaptics.Pulse(turner, 0.8f, 0.1f);
            HealerAudio.Play("SFX_UltKeyLock", Keyhole ? Keyhole.Mouth : transform.position);
            StartChains(turner);
            SetPhase(UltPhase.Chained);
        }

        // 4) 사슬: 문에서 돌린 손목으로. 돌릴 때부터 쥔 그립은 안 치게 다시 쥐기 판정을 처음 상태로
        void StartChains(HandLight turner)
        {
            var cfg = Cfg;
            if (Chains) Destroy(Chains.gameObject);
            Chains = turner && Gate ? UltChains.Spawn(this, turner, Gate) : null;
            latch ??= new UltGripLatch(cfg.ultGripRelease, cfg.ultGripPress);
            latch.Reset();
            yank ??= new UltYankDetector(cfg);
            yank.Reset();
            pushed = false;
            chainStart = slackSince = Time.time;
            nextNag = nextCoilBuzz = 0f;
            secondNagAt = -1f;
            if (turner) HealerAudio.Play("SFX_UltChainWrap", turner.HandTransform.position);
        }

        // 감기는 동안 진동 0.2→0.7 → 다 감기면 다시 쥐기 판정 → 팽팽한 동안 재끼기 판정 → 문을 밀고 열리면 Finale
        void UpdateChains(HealerConfig cfg)
        {
            if (!Gate) return;
            if (pushed)   // 사슬보다 먼저: 끊긴 사슬과 상관없이 문이 열리면 Finale
            {
                if (Gate.IsOpen) StartFinale(cfg);
                return;
            }
            var c = Chains;
            var hand = KeyHand;
            if (!c || !hand) return;
            if (!c.Coiled)
            {
                if (Time.time >= nextCoilBuzz)
                {
                    HealerHaptics.Pulse(hand, Mathf.Lerp(0.2f, 0.7f, c.Coil01), 0.05f);
                    nextCoilBuzz = Time.time + 0.05f;
                }
                slackSince = Time.time;
                return;
            }
            float grip = hand.Interactor ? hand.Interactor.selectInput.ReadValue() : 0f;
            bool wasTaut = latch.Taut;
            if (latch.Tick(grip))
            {
                HealerHaptics.Pulse(hand, 0.5f, 0.06f);
                HealerAudio.Play("SFX_UltChainTaut", hand.HandTransform.position);
                yank.Reset();
            }
            if (wasTaut && !latch.Taut) slackSince = Time.time;
            c.Taut = latch.Taut;
            if (!latch.Taut)
            {
                SlackNag(cfg, hand);
                return;
            }
            Vector3 head = healer.Head ? healer.Head.position : hand.HandTransform.position;
            Vector3 away = Vector3.ProjectOnPlane(head - Gate.BottomCenter, Vector3.up);
            Vector3 awayLocal = OriginT ? OriginT.InverseTransformDirection(away) : away;
            Vector3 handLocal = OriginT ? OriginT.InverseTransformPoint(hand.HandTransform.position) : hand.HandTransform.position;
            if (yank.Tick(handLocal, Time.time, awayLocal, out float speed))
            {
                pushed = true;
                pushedAt = Time.time;
                Gates.Push(speed);
                c.Break();   // 12/9 기획 "당길때 사슬 끊어지게"
                HealerHaptics.Pulse(hand, 1f, 0.3f);
                HealerAudio.Play("SFX_UltGateOpen", Gate.BottomCenter);
            }
        }

        // 5) 마무리: 손을 풀고(펜던트는 가슴으로) 적을 묶는다
        void StartFinale(HealerConfig cfg)
        {
            RemoveFilter();
            if (healer.Pendant) healer.Pendant.EndUltHold();
            SetLocks(false);
            if (Keyhole) Keyhole.Dissolve(cfg.ultDissolveTime);
            Keyhole = null;
            closedAt = -1f;
            Bind = UltBind.Spawn(healer, Gates);
            BindChains = UltBindChains.Spawn(healer, Gates, Bind);
            HealerHaptics.Both(0.6f, 0.2f);
            HealerAudio.Play("SFX_UltBind", Gates.Center);
            Bind.Ticked += _ => { if (Gates) HealerAudio.Play("SFX_UltBindTick", Gates.Center, 0.6f); };
            SetPhase(UltPhase.Finale);
        }

        // 묶기가 끝나면 문을 닫고, 다 닫히면 흩는다
        void UpdateFinale(HealerConfig cfg)
        {
            if (Bind && !Bind.Done) return;
            if (closedAt < 0f)
            {
                closedAt = Time.time + cfg.ultGateCloseTime;
                if (Gates) Gates.Close(cfg.ultGateCloseTime);
                if (BindChains) BindChains.Release(0.6f * cfg.ultGateCloseTime);   // 문짝이 다 닫히기 전에 없어지게
            }
            if (Time.time >= closedAt) Cancel();   // Finale라 게이지는 안 돌려주고, 손은 이미 자유라 안 건드린다
        }

        // 느슨 안내: ultSlackPulse초마다 약하게 두 번, ultSlackNagAfter초 넘게 안 쥐면 세게
        void SlackNag(HealerConfig cfg, HandLight hand)
        {
            if (secondNagAt > 0f && Time.time >= secondNagAt)
            {
                HealerHaptics.Pulse(hand, nagAmp, 0.04f);
                secondNagAt = -1f;
            }
            if (Time.time < nextNag) return;
            nagAmp = Time.time - slackSince > cfg.ultSlackNagAfter ? 0.35f : 0.15f;
            HealerHaptics.Pulse(hand, nagAmp, 0.04f);
            secondNagAt = Time.time + 0.12f;
            nextNag = Time.time + cfg.ultSlackPulse;
        }

        // 정면 막기: Gate·Chained 동안 머리에서 열쇠 구멍 쪽 수평 ±ultFrontAngle에서 온 공격 (패링 가능 여부와 상관없이).
        // 열쇠 구멍(머리 앞 0.45m)에서 재면 가까운 적일수록 좁아진다(1m 앞 ±37°) — 기획 "정면공격은 다 막히게"
        public bool BlocksFront(HealerAttack a)
        {
            var cfg = Cfg;
            if (!cfg || (Phase != UltPhase.Gate && Phase != UltPhase.Chained)) return false;
            Vector3 from = healer && healer.Head ? healer.Head.position : KeyholeMouth;
            Vector3 d = Vector3.ProjectOnPlane(a.sourcePosition - from, Vector3.up);
            if (d.sqrMagnitude < 1e-6f) return true;
            return Vector3.Angle(Vector3.ProjectOnPlane(Forward, Vector3.up), d) <= cfg.ultFrontAngle;
        }

        // 게이지가 가득 차는 순간 (HealerController가 부름): 양손 두 번 진동 + 종소리
        public void NotifyGaugeFull()
        {
            ReadyCount++;
            HealerAudio.Play("SFX_UltReady", healer && healer.Pendant ? healer.Pendant.transform.position : transform.position);
            if (isActiveAndEnabled) StartCoroutine(ReadyBuzz());
            else HealerHaptics.Both(0.6f, 0.08f);
        }

        IEnumerator ReadyBuzz()
        {
            HealerHaptics.Both(0.6f, 0.08f);
            yield return new WaitForSeconds(0.15f);
            HealerHaptics.Both(0.6f, 0.08f);
        }

        // 궁을 끊는다 (마무리가 끝날 때도 이 길로). Gate 전(감싸는 중)이면 감싸기만 처음으로. Gate 뒤면: 고정 풀기 → 쥔 손 놓게 함(가슴으로) → 부품 흩어짐 → ultDissolveTime 뒤 Idle.
        // 게이지는 4단계(Chained) 뒤 취소일 때만 ultRefundAfterKey 돌려준다 (그 전이면 그대로)
        public void Cancel()
        {
            if (Phase == UltPhase.Idle || Phase == UltPhase.Wrapping)
            {
                wrap?.Reset();
                lastCovered = 0;
                RingVisible = false;
                if (healer) ClearSpearBlock();
                SetPhase(UltPhase.Idle);
                return;
            }
            if (Phase == UltPhase.Dissolving) return;
            var cfg = Cfg;
            bool refund = Phase == UltPhase.Chained;
            var p = healer.Pendant;
            if (p && locked)   // 묶는 동안(Finale)엔 손이 자유라 쥔 펜던트를 안 뺏는다
            {
                p.EndUltHold();
                foreach (var h in new[] { healer.RightHand, healer.LeftHand })
                    if (h && p.HeldBy(h.Interactor)) h.ReleaseHeld();
            }
            whiteFade = -1f;
            if (Gates) Gates.Dissolve(cfg ? cfg.ultDissolveTime : 0.5f);
            Gates = null;
            if (Keyhole) Keyhole.Dissolve(cfg ? cfg.ultDissolveTime : 0.5f);
            Keyhole = null;
            if (Chains) Chains.Dissolve(cfg ? cfg.ultDissolveTime : 0.5f);
            Chains = null;
            if (BindChains) BindChains.Release(cfg ? cfg.ultDissolveTime : 0.5f);
            BindChains = null;
            if (Bind) Destroy(Bind.gameObject);
            Bind = null;
            pushed = false;
            latch?.Reset();
            if (refund && cfg) healer.RefundGauge(cfg.ultRefundAfterKey);
            dissolveUntil = Time.time + (cfg ? cfg.ultDissolveTime : 0.5f);
            SetPhase(UltPhase.Dissolving);
        }

        void FinishIdle()
        {
            RemoveFilter();
            SetLocks(false);
            GateStartTime = -1f;
            KeyHand = null;
            SetPhase(UltPhase.Idle);
        }

        // 잡기 거르개: 소켓은 늘 허용(고정 중엔 socketActive false로 막힘). Gate에선 먼저 쥔 손 하나만, 그 뒤 단계에선 손 전부 거부
        void AddFilter(Pendant p)
        {
            RemoveFilter();
            selectFilter ??= new XRSelectFilterDelegate(AllowSelect);
            p.Grab.selectFilters.Add(selectFilter);
            filtered = p;
        }

        void RemoveFilter()
        {
            if (filtered && filtered.Grab && selectFilter != null) filtered.Grab.selectFilters.Remove(selectFilter);
            filtered = null;
        }

        bool AllowSelect(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
        {
            if (interactor is XRSocketInteractor) return true;
            switch (Phase)
            {
                case UltPhase.Gate:
                    var p = healer ? healer.Pendant : null;
                    if (!p) return true;
                    return p.HandCount == 0 || p.HeldBy(interactor);
                case UltPhase.Chained:
                case UltPhase.Dissolving:
                    return false;
                default:
                    return true;
            }
        }

        void SetLocks(bool on)
        {
            locked = on;
            foreach (var h in new[] { healer.RightHand, healer.LeftHand })
            {
                if (!h) continue;
                h.UltLock = on;
                if (on) h.UltSpearBlock = false;
            }
        }

        // 펜던트 그림 흰빛: 감싸는 동안과 풀리는 동안에만 넘긴다 (촬영 도구들도 SetWrap을 부르므로 Idle에선 손대지 않는다)
        void UpdateWhite(HealerConfig cfg)
        {
            var v = healer.Pendant ? healer.Pendant.visual : null;
            bool show;
            if (Phase == UltPhase.Wrapping) show = true;
            else if (whiteFade > 0f)
            {
                float prev = whiteFade;
                whiteFade = cfg.ultWhiteReleaseTime > 0f ? whiteFade - Time.deltaTime / cfg.ultWhiteReleaseTime : 0f;
                float k = Mathf.Max(0f, whiteFade) / prev;
                for (int i = 0; i < white.Length; i++) white[i] *= k;
                show = whiteFade > 0f;
            }
            else show = false;

            if (!show)
            {
                if (Phase != UltPhase.Wrapping) Array.Clear(white, 0, white.Length);
                if (whiteShown && v) v.SetWrap(null, 0f);
                whiteShown = false;
                return;
            }
            if (v) v.SetWrap(white, 0f);
            whiteShown = true;
        }

        void ClearSpearBlock()
        {
            if (healer.RightHand) healer.RightHand.UltSpearBlock = false;
            if (healer.LeftHand) healer.LeftHand.UltSpearBlock = false;
        }

        void SetPhase(UltPhase p)
        {
            if (Phase == p) return;
            Phase = p;
            PhaseChanged?.Invoke(p);
        }

        // 꺼질 때는 코루틴 없이 바로 정리한다 (Review Focus 1: 잠금이 남지 않게)
        void OnDisable()
        {
            if (!healer) return;
            if (healer.RightHand) healer.RightHand.UltSpearBlock = false;
            if (healer.LeftHand) healer.LeftHand.UltSpearBlock = false;
            var p = healer.Pendant;
            if (p)
            {
                p.EndUltHold();
                if (whiteShown && p.visual) p.visual.SetWrap(null, 0f);
            }
            whiteShown = false;
            whiteFade = -1f;
            Array.Clear(white, 0, white.Length);
            RemoveFilter();
            if (locked) SetLocks(false);
            if (Gates) Destroy(Gates.gameObject);
            Gates = null;
            if (Keyhole) { Keyhole.RemoveTwist(); Destroy(Keyhole.gameObject); }
            Keyhole = null;
            if (Chains) Destroy(Chains.gameObject);
            Chains = null;
            if (BindChains) Destroy(BindChains.gameObject);
            BindChains = null;
            if (Bind) Destroy(Bind.gameObject);
            Bind = null;
            pushed = false;
            latch?.Reset();
            KeyHand = null;
            wrap?.Reset();
            lastCovered = 0;
            RingVisible = false;
            GateStartTime = -1f;
            SetPhase(UltPhase.Idle);
        }
    }
}
