using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BladeTrail.Healer.Dev
{
    // 명령줄에 -healerSelfTest 가 있을 때만 붙는다. 매크로를 차례로 돌려 판정 결과를 [SelfTest] 로그로 남기고 에디터를 닫는다.
    // 손맛(속도·거리 값이 맞는지)이 아니라 '로직이 이어지는지'만 본다.
    public partial class HealerDevSelfTest : MonoBehaviour   // 12/9 궁 시험은 HealerDevSelfTest.Ult.cs
    {
        public HealerDevRig rig;
        int pass, fail, errors, slashes, hits;
        // 38차 3회: 검기를 휘두르는 동안 가장 긴 프레임 (놓는 순간 한 프레임이 cfg.velocityWindow 0.08초보다 길면 손 속도가 0으로 읽혀 검기가 흩어진다)
        float slashMaxDt;
        bool trackDt;
        IEnumerator TrackDt()
        {
            slashMaxDt = 0f;
            while (trackDt) { slashMaxDt = Mathf.Max(slashMaxDt, Time.deltaTime); yield return null; }
        }
        IEnumerator SlashTracked()
        {
            trackDt = true;
            StartCoroutine(TrackDt());
            yield return rig.Slash();
            trackDt = false;
        }
        float healed, lastDamage;
        int slashFrame = -1, hitFrame = -1;   // 12/8 즉발 검기: 놓은 프레임과 마지막으로 맞은 프레임
        IXRSelectInteractor pendantTakenBy;
        bool prevRunInBackground;

        IEnumerator Start()
        {
            QualitySettings.vSyncCount = 0;
            prevRunInBackground = Application.runInBackground;
            Application.runInBackground = true;   // 에디터 창이 뒤로 가도 멈추지 않게 (끝나면 되돌린다)
            Application.targetFrameRate = 72;
            Application.logMessageReceived += CountErrors;
            StartCoroutine(Watchdog(UltOnly ? 480f : 720f));   // 12/9 궁 시험이 붙어 180초 → 늘림 (궁 시험은 매번 Gate까지 가고 시간 제한을 기다린다)

            var prevHeal = HealerCombat.HealPlayer;
            HealerCombat.HealPlayer = a => { healed += a; prevHeal?.Invoke(a); };
            var prevDeal = HealerCombat.DealDamage;
            HealerCombat.DealDamage = (c, amount, point) =>
            {
                bool ok = prevDeal(c, amount, point);
                if (ok) { hits++; lastDamage = amount; hitFrame = Time.frameCount; }
                return ok;
            };
            HandLight.SlashReleased += (_, _, _, _, _) => { slashes++; slashFrame = Time.frameCount; };

            float t0 = Time.time;
            while (!rig.healer || !rig.healer.Ready)
            {
                if (Time.time - t0 > 6f) { Check(false, "힐러 준비"); Finish(); yield break; }
                yield return null;
            }
            Check(true, "힐러 준비");

            var loader = FindAnyObjectByType<HealerDevMapLoader>();
            if (loader)
            {
                t0 = Time.time;
                while (!loader.Ready && Time.time - t0 < 15f) yield return null;
                Check(loader.Ready, "팀 맵 불러옴");
                yield return MapChecks(loader);
                Check(loader.Scout && loader.Boss, "전사 캐릭터를 게임과 같은 자리에 세움 (정찰병·보스)");
            }
            Check(rig.R.model && rig.L.model, "손 모델(Hand_R·Hand_L)이 리그 손에 붙음");
            yield return new WaitForSeconds(0.5f);
            Shot("_start");
            // 12/9 손 빛은 테스트 리그가 아니라 PF_Healer(HealerHandAuraSetup)가 붙인다
            Check(rig.AuraR && rig.AuraL && rig.AuraR.gameObject == rig.R.model && rig.AuraL.gameObject == rig.L.model
                  && rig.AuraR.hand == rig.healer.RightHand && rig.AuraL.hand == rig.healer.LeftHand && !rig.AuraL.hand.isRight && rig.AuraL.leftHand && !rig.AuraR.leftHand
                  && rig.R.model.GetComponents<HealerHandAura>().Length == 1 && rig.L.model.GetComponents<HealerHandAura>().Length == 1,
                  "PF_Healer가 손 빛을 양손 모델에 하나씩 붙임");
            Check(HandModelFinderCases(out string finderNote), $"손 모델 찾기: 잡기 판정 밑 / 손바닥 밑에 나란히 / 부모가 반대 손도 품으면 안 찾음 ({finderNote})");
            var h = rig.healer;
            var cfg = h.cfg;
            var pendant = h.Pendant;
            pendant.Grab.selectEntered.AddListener(a => { if (!(a.interactorObject is XRSocketInteractor)) pendantTakenBy = a.interactorObject; });
            yield return new WaitForSeconds(0.3f);
            Check(pendant.socket && pendant.socket.hasSelection, "펜던트가 처음에 가슴 소켓에 있음");
            if (UltOnly) { yield return UltChecks(); Finish(); yield break; }   // 12/9 -healerUltOnly: 궁 시험만
            // 12/9 팀 몸통(TrailRanger)이 있으면 펜던트는 그 가슴에 걸리고, 돌고·걷고·고개를 숙여도 몸통 기준 자리가 그대로
            if (rig.Body) yield return PendantOnBodyChecks(pendant, cfg);
            // 12/9 PF_Healer 펜던트 = 진짜 모양(PF_HealerPendant): 광채 단계(걸기 0.15 · 손 댐/쥠 0.45), 끈이 목에 걸림
            Check(pendant.visual, "PF_Healer 펜던트가 진짜 모양(HealerPendantVisual)");
            if (pendant.visual) yield return PendantVisualChecks(pendant, cfg);

            // 1) 빛 켜기·단계, 가만히 놓으면 흩어짐
            rig.R.gripToggle = true;
            yield return new WaitForSeconds(cfg.stage2 + 0.2f);
            Check(h.RightHand.IsLit && h.RightHand.Stage == 2, $"그립 {cfg.stage2 + 0.2f:0.0}초 → 빛 2단계 (지금 {h.RightHand.Stage})");
            Check(!h.LeftHand.IsLit, "왼손은 그대로 빈손");
            Shot("_light");
            int s0 = slashes;
            rig.R.gripToggle = false;
            yield return new WaitForSeconds(0.3f);
            Check(!h.RightHand.IsLit && slashes == s0, "가만히 놓으면 검기 없이 흩어짐");

            // 2) 검기
            s0 = slashes;
            int h0 = hits;
            yield return SlashTracked();
            yield return new WaitForSeconds(0.5f);
            Check(slashes == s0 + 1, $"휘두르며 놓기 → 검기 발사 (휘두르는 동안 가장 긴 프레임 {slashMaxDt * 1000f:F0}ms, 놓을 때 손 속도 {h.RightHand.LastReleaseSpeed:F2}m/s·잰 폭 {h.RightHand.LastReleaseSpan * 1000f:F0}ms)");
            Check(hits > h0, $"검기가 앞 허수아비에 맞음 (피해 {lastDamage})");
            // 12/8 즉발 빔 (기획 "검기 ... 즉발로 해야겠어"): 날아가는 시간 없이 놓은 그 프레임에 맞아야 한다
            Check(hits > h0 && hitFrame == slashFrame, $"검기 즉발: 놓은 프레임에 바로 맞음 (놓음 {slashFrame}, 맞음 {hitFrame})");

            // 2-1) 38차 3회: 놓는 순간 한 프레임이 120ms로 튀어도 검기가 나가야 한다 (헤드셋에서 처음 쓸 때 끊기는 상황 흉내)
            //      예전엔 손 위치 기록 두 개 사이가 cfg.velocityWindow(0.08초)보다 벌어지면 손 속도가 0으로 읽혀 흩어졌다
            s0 = slashes;
            rig.slashStallMs = 120f;
            yield return rig.Slash();
            rig.slashStallMs = 0f;
            yield return new WaitForSeconds(0.5f);
            Check(slashes == s0 + 1, $"놓는 순간 한 프레임 120ms 멈춤 → 그래도 검기 발사 (놓을 때 손 속도 {h.RightHand.LastReleaseSpeed:F2}m/s·잰 폭 {h.RightHand.LastReleaseSpan * 1000f:F0}ms)");

            // 3) 걸으면서 놓기 → 검기 안 나감
            rig.R.gripToggle = true;
            yield return new WaitForSeconds(cfg.stage1 + 0.2f);
            s0 = slashes;
            Vector3 home = rig.origin.transform.position;
            for (float t = 0f; t < 0.4f; t += Time.deltaTime)
            {
                rig.origin.transform.position += rig.BodyYaw * Vector3.forward * (2f * Time.deltaTime);
                if (t > 0.25f) rig.R.gripToggle = false;
                yield return null;
            }
            yield return new WaitForSeconds(0.2f);
            Check(slashes == s0, "걸으면서 가만히 놓기 → 검기 안 나감");
            rig.origin.transform.position = home;
            yield return null;

            // 4) 창 만들기·던지기 (38차: 그은 자리에 떠서 둥실거림 → 그립을 놓았다 창에 대고 다시 쥐어 잡기)
            yield return rig.SpearForm();
            var floatSpear = rig.FloatingSpear();
            if (cfg.spearFloat)
            {
                Check(floatSpear && !rig.HoldingSpear(rig.R), "2단계 빛을 천천히 곧게 내리기 → 창이 그 자리에 떠 있음 (그립을 쥐고 있어도 바로 안 쥐어짐)");
                float bobMax = 0f;
                for (float t = 0f; t < cfg.spearFloatPeriod * 0.6f && floatSpear; t += Time.deltaTime) { bobMax = Mathf.Max(bobMax, floatSpear.BobOffset); yield return null; }
                Check(bobMax > cfg.spearFloatBob * 0.5f, $"떠 있는 창이 둥실거림 (최대 {bobMax * 1000f:F0}mm)");
                yield return rig.SpearGrab();
            }
            bool holding = rig.HoldingSpear(rig.R);
            Check(holding, cfg.spearFloat ? "그립을 놓았다 창에 대고 다시 쥐기 → 창을 쥠" : "2단계 빛을 천천히 곧게 내리기 → 창을 쥠");
            if (holding)
            {
                h0 = hits;
                yield return rig.SpearThrow();
                yield return new WaitForSeconds(0.8f);
                Check(hits > h0 && lastDamage >= HealerConfig.At(cfg.spearDamage, 2), $"창을 던져 허수아비에 맞음 (피해 {lastDamage})");
            }
            rig.ResetAll();
            yield return new WaitForSeconds(0.4f);

            // 5) 성호 → 기도 회복, 펜던트 복귀
            yield return rig.Cross();
            Check(pendant.PrayerCharged, "성호 → 기도 가능");
            var pv = pendant.visual;
            if (pv) Check(pv.radiance >= 0.44f, $"성호 뒤 펜던트 광채가 커짐 ({pv.radiance:0.00}, 걸기 0.15)");
            float healed0 = healed;
            prayWatch = true;
            if (pv) StartCoroutine(WatchPrayerRadiance(pendant));
            yield return rig.Prayer();
            prayWatch = false;
            Check(healed > healed0, $"두 손으로 펜던트 쥐고 버티기 → 회복 {healed - healed0}");
            if (pv) Check(prayRadMax >= 0.85f, $"두 손 기도 중 광채가 1 가까이 커짐 (최대 {prayRadMax:0.00})");
            yield return new WaitForSeconds(cfg.pendantReturnTime + 0.4f);
            Check(pendant.HandCount == 0 && pendant.socket.hasSelection, "놓으면 펜던트가 가슴으로 돌아감");
            if (pv) Check(pendant.OnCooldown && pv.radiance < 0.01f, $"회복 뒤 대기 시간엔 광채 꺼짐 ({pv.radiance:0.00}, 대기 {(pendant.OnCooldown ? "중" : "아님")})");

            // 6) 빛 나눠주기 (손이 붙어 있어도 가드가 저절로 펼쳐지면 안 된다)
            rig.ResetAll();
            yield return new WaitForSeconds(0.3f);
            int raised = 0;
            System.Action onRaised = () => raised++;
            h.Guard.Raised += onRaised;
            yield return rig.Share();
            h.Guard.Raised -= onRaised;
            Check(h.RightHand.IsLit && h.LeftHand.IsLit, "반대손을 빛에 대고 그립 → 양손 빛");
            Check(raised == 0, $"빛 나눠 받는 동안 가드가 저절로 안 펼쳐짐 (펼침 {raised}번)");

            // 7) 가드·패링·막기·3초 시간 제한
            yield return rig.GuardToggle();
            yield return null;
            Check(h.Guard.IsUp, "양손 새끼손가락 쪽 맞대기 → 가드 펼침");
            Check(rig.EnemyAttack(true) == HealerDefenseResult.Parried, "펼친 직후 공격 → 패링");
            // 12/9 기획 "가드 임시원판에서 우리걸로 교체해": PF_Healer barrierPrefab = 빛 방패 D_kite73 (임시 원판이면 HealerBarrierVisual이 없다)
            var shield = h.Guard.barrier ? h.Guard.barrier.GetComponent<HealerBarrierVisual>() : null;
            var shieldMat = shield && shield.shieldRenderer ? shield.shieldRenderer.sharedMaterial : null;
            Check(shield && shield.gameObject.activeInHierarchy && shield.shieldRenderer.enabled && shieldMat && shieldMat.name.Contains(HealerBarrierChosen),
                  $"가드 막 = 우리 빛 방패로 펼쳐짐 ({(shieldMat ? shieldMat.name : h.Guard.barrier ? "임시 원판" : "막 없음")})");
            yield return new WaitForSeconds(0.5f);
            Check(rig.EnemyAttack(true) == HealerDefenseResult.Blocked, "0.5초 뒤 공격 → 막기");
            Check(rig.EnemyAttack(false) == HealerDefenseResult.None, "패링 불가 공격은 가드로 못 막음");
            yield return new WaitForSeconds(cfg.guardMaxTime);
            Check(!h.Guard.IsUp, $"{cfg.guardMaxTime}초 뒤 가드 접힘");
            Check(!(h.Guard.barrier && h.Guard.barrier.gameObject.activeSelf), "가드가 접히면 빛 방패도 꺼짐");
            yield return new WaitForSeconds(0.3f);
            Check(!h.Guard.IsUp, "손을 떼기 전에는 다시 안 펼쳐짐");
            rig.ResetAll();
            yield return new WaitForSeconds(0.4f);

            // 8) 빛손으로 펜던트 바꿔 쥐기
            pendantTakenBy = null;
            yield return rig.PendantSwap();
            Check(ReferenceEquals(pendantTakenBy, rig.rightInteractor), "빛손을 펜던트에 대고 트리거 → 그 손이 펜던트를 쥠");
            yield return new WaitForSeconds(cfg.pendantReturnTime + 0.4f);
            Check(pendant.HandCount == 0 && pendant.socket.hasSelection, "바꿔 쥔 펜던트도 놓으면 가슴으로 돌아감");

            if (loader && loader.startSlimes) yield return SlimeChecks(loader);

            yield return UltChecks();   // 12/9 궁 "천상의 문"

            Finish();
        }

        // 팀 맵: 전사 게임이 안 돌았는지, 카메라·리스너가 하나인지, 맵 콜라이더가 뭐가 있는지
        IEnumerator MapChecks(HealerDevMapLoader loader)
        {
            yield return Frames(5);   // 맵 오브젝트 Start가 지나가게
            var active = new List<string>();
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                string n = mb.GetType().Name;
                if (n is "TrailWalker" or "TrailDesktop" or "TrailXR" or "TrailHud" or "TrailEffects") active.Add(n);
            }
            Check(active.Count == 0 && !GameObject.Find("Blade Trail • encounter"),
                  "전사 게임(리그·HUD·보스 조우)이 안 돌았다" + (active.Count > 0 ? $" (켜진 것: {string.Join(", ", active)})" : ""));

            int cams = 0, listeners = 0;
            foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None)) if (c.isActiveAndEnabled) cams++;
            foreach (var l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None)) if (l.isActiveAndEnabled) listeners++;
            Check(cams == 1 && listeners == 1 && Camera.main == rig.head, $"카메라 {cams}개, 오디오 리스너 {listeners}개, 메인 카메라가 힐러 리그");

            var o = rig.origin.transform.position;
            Debug.Log($"[SelfTest] 정보 시작 위치 {o}, 땅 찾음 {HealerDevRig.GroundAt(o, out float gy)} (높이 {gy:0.00})");
            foreach (var d in FindObjectsByType<HealerTestDummy>(FindObjectsSortMode.None))
                Debug.Log($"[SelfTest] 정보 {d.name} 위치 {d.transform.position}");

            int count = 0, triggers = 0;
            var sb = new StringBuilder();
            foreach (var root in loader.Map.GetRootGameObjects())
                foreach (var c in root.GetComponentsInChildren<Collider>(true))
                {
                    if (c.isTrigger) { triggers++; continue; }
                    count++;
                    if (count <= 40)
                        sb.Append($"\n  {c.name} ({c.GetType().Name}, 레이어 {LayerMask.LayerToName(c.gameObject.layer)}, {(c.gameObject.activeInHierarchy && c.enabled ? "켜짐" : "꺼짐")})");
                }
            Debug.Log($"[SelfTest] 정보 맵의 충돌 콜라이더(트리거 제외) {count}개, 트리거 {triggers}개{sb}");
        }

        // 팀 맵 슬라임: 들판이 켜졌는지, 검기·창이 슬라임 몸통(트리거 콜라이더)에 맞는지
        IEnumerator SlimeChecks(HealerDevMapLoader loader)
        {
            var field = loader.Slimes;
            bool running = field && field.GetType().GetProperty("Running")?.GetValue(field) is true;
            Check(running, "슬라임 들판 켜짐");
            if (!running) yield break;

            rig.ResetAll();
            rig.ToggleMeadow();   // 플레이어가 들판 안에 있어야 슬라임이 쫓아온다
            Component slime = null;
            int count = 0;
            for (float t = 0f; t < 10f; t += 0.25f)
            {
                slime = HealerDevSlimes.Nearest(rig.BodyPos, out count);
                if (slime) break;
                yield return new WaitForSeconds(0.25f);
            }
            if (!slime)
            {
                Check(false, $"슬라임이 생김 (못 생긴 이유: {field.GetType().GetProperty("SpawnIssue")?.GetValue(field) ?? "모름"})");
                yield break;
            }
            Check(true, $"슬라임이 생김 ({count}마리)");

            // 검기: 6m 떨어져 서면 빛을 모으는 동안 슬라임이 다가와 놓는 순간 3m 안팎
            FaceSlime(slime, 6f);
            yield return null;
            Shot("_slime");
            int h0 = HealerDevSlimes.Hits;
            yield return SlashTracked();
            yield return new WaitForSeconds(0.5f);
            Check(HealerDevSlimes.Hits > h0, $"검기가 슬라임에 맞음 (피해 {HealerDevSlimes.LastDamage}, 휘두르는 동안 가장 긴 프레임 {slashMaxDt * 1000f:F0}ms)");

            // 창: 창을 만든 뒤 7m로 물러서서 던진다 (매크로는 수평으로 던지므로 너무 가까우면 머리 위로 지나감)
            rig.ResetAll();
            yield return rig.SpearDraw();
            bool holding = rig.HoldingSpear(rig.R);
            Check(holding, "슬라임 앞에서 창을 쥠");
            if (holding)
            {
                slime = HealerDevSlimes.Nearest(rig.BodyPos, out _);
                if (slime) FaceSlime(slime, 7f);
                h0 = HealerDevSlimes.Hits;
                yield return rig.SpearThrow();
                yield return new WaitForSeconds(1.5f);
                Check(HealerDevSlimes.Hits > h0 && HealerDevSlimes.LastDamage >= HealerConfig.At(rig.healer.cfg.spearDamage, 2),
                      $"창을 던져 슬라임에 맞음 (피해 {HealerDevSlimes.LastDamage})");
            }
            rig.ResetAll();
            Shot("_slime2");
            Debug.Log($"[SelfTest] 정보 슬라임 점프 공격이 가드 판정까지 들어온 횟수 {loader.SlimeAttacks}");
        }

        void FaceSlime(Component slime, float dist)
        {
            Vector3 s = slime.transform.position;
            Vector3 away = Vector3.ProjectOnPlane(rig.origin.transform.position - s, Vector3.up);
            if (away.sqrMagnitude < 0.01f) away = Vector3.back;
            away.Normalize();
            rig.Teleport(s + away * dist, Quaternion.LookRotation(-away));
        }

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        // 12/9 진짜 펜던트 모양: 걸려만 있으면 광채 0.15 + 끈 끝이 목 둘레, 오른손을 대면·쥐면 0.45, 놓으면 돌아가서 다시 0.15
        IEnumerator PendantVisualChecks(Pendant pendant, HealerConfig cfg)
        {
            var v = pendant.visual;
            var mount = pendant.socket ? pendant.socket.GetComponentInParent<PendantMount>() : null;
            yield return new WaitForSeconds(0.2f);
            float cordErr = -1f;
            if (mount && mount.NeckPoints(out var nl, out var nr))
                cordErr = Mathf.Max(Vector3.Distance(v.transform.TransformPoint(v.cordLeftEnd), nl), Vector3.Distance(v.transform.TransformPoint(v.cordRightEnd), nr));
            Check(Mathf.Abs(v.radiance - 0.15f) < 0.01f && cordErr >= 0f && cordErr < 0.005f,
                  $"걸려만 있을 때 펜던트 광채 {v.radiance:0.00} (0.15), 끈 끝이 목 둘레에 ({cordErr * 100f:0.0}cm 차이)");
            var R = rig.R;
            yield return rig.Move(R, rig.ToBody(pendant.transform.position), 0.3f);
            yield return new WaitForSeconds(0.1f);
            float hoverRad = v.radiance;
            R.gripToggle = true;
            yield return Frames(4);
            float heldRad = v.radiance;
            int hands = pendant.HandCount;
            // 12/9 아래 팔 쥐기: 잡는 자리로 옮겨 가는 시간(attachEaseInTime)이 지난 뒤 잰다
            yield return new WaitForSeconds(pendant.Grab.attachEaseInTime + 0.2f);
            GripPoseError(pendant, R.ix, cfg, true, out float posR, out float angR, out float topR);
            R.gripToggle = false;
            yield return Frames(3);
            yield return rig.Move(R, R.rest, 0.3f);
            yield return new WaitForSeconds(cfg.pendantReturnTime + 0.3f);
            Check(hoverRad > 0.44f && heldRad > 0.44f && hands == 1 && Mathf.Abs(v.radiance - 0.15f) < 0.01f && pendant.socket.hasSelection,
                  $"손을 대면·쥐면 광채 0.45 ({hoverRad:0.00}·{heldRad:0.00}, 쥔 손 {hands}), 놓으면 가슴으로 돌아가 0.15 ({v.radiance:0.00})");

            // 왼손으로도 한 번 (엄지 축이 거울)
            var L = rig.L;
            yield return rig.Move(L, rig.ToBody(pendant.transform.position), 0.3f);
            yield return new WaitForSeconds(0.1f);
            L.gripToggle = true;
            yield return Frames(4);
            int handsL = pendant.HandCount;
            yield return new WaitForSeconds(pendant.Grab.attachEaseInTime + 0.2f);
            GripPoseError(pendant, L.ix, cfg, false, out float posL, out float angL, out float topL);
            L.gripToggle = false;
            yield return Frames(3);
            yield return rig.Move(L, L.rest, 0.3f);
            yield return new WaitForSeconds(cfg.pendantReturnTime + 0.3f);
            if (cfg.pendantGripHold)
                Check(handsL == 1 && posR < 0.005f && angR < 2f && topR > 0.95f && posL < 0.005f && angL < 2f && topL > 0.95f && pendant.socket.hasSelection,
                      $"한 손으로 쥐면 펜던트 아래 팔을 쥐고 십자가가 엄지 쪽으로 섬 (오른손 자리 차이 {posR * 100f:0.0}cm·{angR:0.0}도·위가 엄지 쪽 {topR:0.00}, 왼손 {posL * 100f:0.0}cm·{angL:0.0}도·{topL:0.00}), 놓으면 가슴으로");
            rig.ResetAll();
            yield return new WaitForSeconds(0.2f);
        }

        // 쥔 손(잡는 자리) 기준으로 펜던트가 설정(PendantGripPose) 자리에 있는지. top = 펜던트 위(+Y)와 손 엄지 축의 내적
        static void GripPoseError(Pendant p, XRDirectInteractor ix, HealerConfig cfg, bool isRight, out float posErr, out float angErr, out float top)
        {
            var at = ix.attachTransform ? ix.attachTransform : ix.transform;
            cfg.PendantGripPose(isRight, out var gp, out var gq);
            posErr = Vector3.Distance(p.transform.position, at.position + at.rotation * gp);
            angErr = Quaternion.Angle(p.transform.rotation, at.rotation * gq);
            Vector3 thumb = cfg.handThumbAxis.normalized;
            if (!isRight) thumb.x = -thumb.x;
            top = Vector3.Dot(p.transform.up, at.rotation * thumb);
        }

        bool prayWatch;
        float prayRadMax;
        const string HealerBarrierChosen = "D_kite73";   // Editor/HealerBarrierWire.Chosen과 같게 (런타임 코드라 에디터 상수를 못 부름)

        IEnumerator WatchPrayerRadiance(Pendant p)
        {
            prayRadMax = 0f;
            while (prayWatch)
            {
                if (p.HandCount >= 2) prayRadMax = Mathf.Max(prayRadMax, p.visual.radiance);
                yield return null;
            }
        }

        // 12/9 PF_Healer 손 빛의 손 모델 찾기(HealerHandAuraSetup.FindHandModel)를 가짜 리그 세 모양으로 본다 (꺼 둔 오브젝트라 안 보임)
        IEnumerator PendantOnBodyChecks(Pendant pendant, HealerConfig cfg)
        {
            var mount = pendant.socket ? pendant.socket.GetComponentInParent<PendantMount>() : null;
            Check(mount && mount.body == rig.Body, "팀 몸통이 있으면 펜던트 자리가 그 몸통을 따라감");
            if (!mount || mount.body != rig.Body) yield break;
            var socketT = pendant.socket.attachTransform ? pendant.socket.attachTransform : pendant.socket.transform;
            var o = rig.origin.transform;
            Vector3 startPos = o.position;
            Quaternion startRot = o.rotation;
            float worstPos = 0f, worstTilt = 0f, worstThing = 0f;
            int frames = 0;
            // 코루틴은 LateUpdate 전에 돈다: 지난 프레임 끝의 몸통과 펜던트 자리를 같이 본다 (펜던트 자리가 몸통보다 먼저 움직였으면 움직이는 동안 어긋남)
            void Measure()
            {
                var b = rig.Body;
                float s = b.lossyScale.y;
                worstPos = Mathf.Max(worstPos, (b.InverseTransformPoint(socketT.position) - cfg.pendantChestOffset).magnitude * s);
                float tilt = Vector3.SignedAngle(b.up, mount.transform.up, b.right);   // 앞면을 위로 젖히면 위쪽 축이 뒤로 = 음수
                worstTilt = Mathf.Max(worstTilt, Mathf.Abs(-tilt - cfg.pendantChestTilt));
                frames++;
            }
            for (float t = 0f; t < 0.5f; t += Time.deltaTime) { o.Rotate(0f, 180f * Time.deltaTime, 0f, Space.World); yield return null; Measure(); }
            for (float t = 0f; t < 0.5f; t += Time.deltaTime) { o.position += o.forward * (1.2f * Time.deltaTime); yield return null; Measure(); }
            for (float t = 0f; t < 0.4f; t += Time.deltaTime) { rig.SetPitch(Mathf.Lerp(0f, 70f, t / 0.4f)); yield return null; Measure(); }
            rig.SetPitch(70f);
            yield return new WaitForSeconds(0.2f);
            Measure();
            // 펜던트(잡는 물체)는 XRI 소켓이 끌고 온다: 가만히 있을 때 몸통 기준 자리
            Vector3 thing = rig.Body.InverseTransformPoint(pendant.transform.position);
            worstThing = (thing - cfg.pendantChestOffset).magnitude * rig.Body.lossyScale.y;
            Shot("_pendant_body");
            Check(worstPos < 0.003f && worstTilt < 0.5f,
                  $"몸통 가슴 펜던트 자리: 돌기(90도)·걷기(0.6m)·고개 숙이기(70도) {frames}프레임 동안 몸통 기준 어긋남 최대 {worstPos * 100f:0.00}cm, 기울기 {worstTilt:0.0}도 (설정 {cfg.pendantChestTilt:0}도)");
            Check(pendant.socket.hasSelection && worstThing < 0.01f,
                  $"펜던트가 몸통 가슴 자리에 있음 (몸통 기준 {thing}, 설정 {cfg.pendantChestOffset}, {worstThing * 100f:0.0}cm)");
            rig.SetPitch(0f);
            o.SetPositionAndRotation(startPos, startRot);
            yield return new WaitForSeconds(0.3f);
        }

        static bool HandModelFinderCases(out string note)
        {
            var root = new GameObject("Hand model finder test");
            root.SetActive(false);
            try
            {
                // A 테스트 리그 모양: 잡기 판정 밑에 손 모델
                var a = Node("A interactor", root.transform);
                var aModel = Node("A hand model", a);
                Node("A mesh", aModel).gameObject.AddComponent<SkinnedMeshRenderer>();
                // B 전사 리그 모양(TrailWalker + TrailXR): 손바닥 밑에 잡기 판정과 손 모델이 나란히
                var palm = Node("B palm", root.transform);
                var b = Node("B interactor", palm);
                var bModel = Node("B hand model", palm);
                Node("B mesh", bModel).gameObject.AddComponent<SkinnedMeshRenderer>();
                // C 부모(카메라 오프셋 같은 곳)가 반대 손 잡기 판정도 품는다: 옆에 손 모델이 있어도 안 집는다
                var offset = Node("C offset", root.transform);
                var c = Node("C interactor", offset);
                var cOther = Node("C other interactor", offset);
                Node("C other hand model", offset).gameObject.AddComponent<SkinnedMeshRenderer>();

                var ra = HealerHandAuraSetup.FindHandModel(a, b);
                var rb = HealerHandAuraSetup.FindHandModel(b, a);
                var rc = HealerHandAuraSetup.FindHandModel(c, cOther);
                note = $"A {(ra ? ra.name : "없음")}, B {(rb ? rb.name : "없음")}, C {(rc ? rc.name : "없음")}";
                return ra == aModel.gameObject && rb == bModel.gameObject && rc == null;
            }
            finally
            {
                Destroy(root);
            }
        }

        static Transform Node(string name, Transform parent)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        // -healerShot <경로접두어> 가 있으면 힐러 카메라 화면을 PNG로 남긴다 (안내 글씨는 안 찍힘)
        void Shot(string suffix)
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-healerShot");
            if (i < 0 || i + 1 >= args.Length || !rig.head) return;
            const int W = 1280, H = 720;
            var rt = new RenderTexture(W, H, 24);
            var cam = rig.head;
            var prevTarget = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prevTarget;
            var prevActive = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prevActive;
            string file = args[i + 1] + suffix + ".png";
            System.IO.File.WriteAllBytes(file, tex.EncodeToPNG());
            Destroy(tex);
            rt.Release();
            Destroy(rt);
            Debug.Log($"[SelfTest] 정보 화면 저장 {file}");
        }

        void Check(bool ok, string what)
        {
            if (ok) pass++; else fail++;
            Debug.Log($"[SelfTest] {(ok ? "PASS" : "FAIL")} {what}");
        }

        void CountErrors(string msg, string stack, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error && type != LogType.Assert) return;
            if (stack != null && stack.Contains("UnityEditor.Search")) return;   // 에디터 검색 색인 (배치 모드에서 가끔 남)
            errors++;
            Debug.Log($"[SelfTest] 오류 로그: {msg}");
        }

        IEnumerator Watchdog(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            Debug.Log("[SelfTest] FAIL 시간 초과");
            fail++;
            Finish();
        }

        void Finish()
        {
            Debug.Log($"[SelfTest] 결과 PASS {pass} / FAIL {fail} / 오류 로그 {errors}");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(fail == 0 && errors == 0 ? 0 : 1);
#else
            Application.Quit();
#endif
        }

        void OnDestroy() => Application.runInBackground = prevRunInBackground;
    }
}
