using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BladeTrail.Healer.Dev
{
    // 명령줄에 -healerBodyLook <폴더> 가 있을 때만 붙는다 (12/9 팀 몸통 + 가슴 펜던트 촬영).
    // 기획 "일단 팀것을 쓰고 시간 남으면 바꾸기": 팀 궁수 몸통(TrailRanger) 가슴에 펜던트가 어떻게 걸리는지 1인칭·옆·앞에서 한 장씩 찍는다.
    // 12/9부터 PF_Healer가 진짜 펜던트(PF_HealerPendant)를 쓴다: 그 모양을 그대로 찍고 광채·끈은 게임 코드(Pendant·PendantCord)가 정한 대로 둔다.
    // PF_Healer 펜던트 칸이 비어 임시 큐브 십자가면 예전처럼 촬영 동안만 PF_HealerPendant 모양을 씌운다(게임 연결 아님).
    //  fp_{자리}_p{숙인 각도}: 머리 카메라(세로 시야 70도), 손은 쉬는 자리. 자리 A = 지금 기본, B = 앞으로 16cm, chest = 가슴에 붙임
    //  side_{자리}: 몸 오른쪽에서 (소매·장갑 숨김), near_A: 오른쪽 위 앞에서
    //  fp_A_p55_tilt{35|75} / _cube / _upright: 젖힘 비교, 게임의 큐브 십자가, 쓰는 사람에게 바로 서 보이게 돌린 모양(촬영용)
    //  자리·젖힘 값은 잠깐 바꿨다 되돌린다
    //  st_*(게임에 연결됐을 때만, "펜던트 테스트 해보고"): 걸기 idle · 손 댐 hover · 한 손 쥠 held · 성호 뒤 charged · 두 손 기도 중 pray(1인칭·옆) · 회복 뒤 cooldown
    //  12/9 2회 아래 팔 쥐기: st_held_*는 주먹을 세워(엄지 위) 들고 찍는다 (기본 + 높이 비교 + 왼손), st_swap = 트리거 바꿔 쥐기(편 손), 로그에 주먹 크기(엄지 축 따라)
    //  12/9 가드: st_guard_p0(1인칭) · st_guard_front(적 쪽 1.5m) = PF_Healer에 연결한 빛 방패
    //  -healerBodyDiag 를 더하면 옆 장면에서 끈을 끈 사진(_nocord)·켜진 선 렌더러·매 프레임 끈 메시 검사를 로그로 남긴다 (12/9 첫 촬영 끈 하늘색 조사)
    [DefaultExecutionOrder(10000)]
    public class HealerBodyCapture : MonoBehaviour
    {
        public HealerDevRig rig;
        public int width = 1280, height = 720;

        string outDir;
        int errors;
        bool prevRunInBackground;
        RenderTexture rt;
        Texture2D tex;
        HealerPendantVisual real;
        GameObject realGo;
        bool wired;   // 게임 펜던트가 이미 진짜 모양 (PF_Healer 연결)
        readonly List<Renderer> cube = new();

        IEnumerator Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            int ai = System.Array.IndexOf(args, "-healerBodyLook");
            outDir = ai >= 0 && ai + 1 < args.Length && !args[ai + 1].StartsWith("-")
                ? args[ai + 1] : Path.Combine(Application.temporaryCachePath, "bodylook");
            Directory.CreateDirectory(outDir);
            Application.logMessageReceived += CountErrors;
            QualitySettings.vSyncCount = 0;
            prevRunInBackground = Application.runInBackground;
            Application.runInBackground = true;
            rt = new RenderTexture(width, height, 24);
            tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            StartCoroutine(Watchdog(240f));

            while (!rig.healer || !rig.healer.Ready) yield return null;
            var loader = FindAnyObjectByType<HealerDevMapLoader>();
            if (loader) while (!loader.Ready) yield return null;
            yield return new WaitForSeconds(0.5f);

            var cfg = rig.healer.cfg;
            var p = rig.healer.Pendant;
            var mount = p && p.socket ? p.socket.GetComponentInParent<PendantMount>() : null;
            Debug.Log($"[BodyLook] 시작: 몸통 {(rig.Body ? "있음" : "없음")}, 펜던트 자리 {(mount && mount.OnBody ? "몸통 가슴" : "머리 기준")}, 가운데 {cfg.pendantChestOffset}, 젖힘 {cfg.pendantChestTilt}도 → {outDir}");
            if (!p) { Finish(); yield break; }
            real = p.GetComponentInChildren<HealerPendantVisual>(true);
            wired = real;
            Debug.Log($"[BodyLook] 펜던트 모양: {(wired ? "게임에 연결된 진짜 모양(PF_HealerPendant)" : "임시 큐브 십자가 → 촬영 동안만 진짜 모양을 씌움")}");
            if (!wired)
            {
                foreach (var r in p.GetComponentsInChildren<Renderer>()) if (r.enabled) cube.Add(r);
                WearReal(p);
            }

            // 옆 카메라: 몸통 가슴 높이에서 펜던트를 본다. 옆에선 소매·장갑이 가슴 앞을 지나가서 그 장면만 잠깐 숨긴다
            var cgo = new GameObject("BodyLookCam");
            var cam = cgo.AddComponent<Camera>();
            cam.CopyFrom(rig.head);
            cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.enabled = false;
            cam.nearClipPlane = 0.05f;
            cam.fieldOfView = 40f;
            var hide = new List<Renderer>();
            if (rig.Body) foreach (var r in rig.Body.GetComponentsInChildren<Renderer>()) if (r.name.StartsWith("Sleeve")) hide.Add(r);
            foreach (var m in new[] { rig.R.model, rig.L.model }) if (m) foreach (var r in m.GetComponentsInChildren<Renderer>()) hide.Add(r);

            // 12/9 "더 잘 보이게": 자리 셋을 같은 숙임으로 비교. A = 지금 기본(앞으로 10cm), B = 몸통 전 머리 기준 자리와 같은 곳(앞으로 16cm), chest = 가슴에 붙임(첫 판)
            Vector3 offset0 = cfg.pendantChestOffset;
            float tilt0 = cfg.pendantChestTilt;
            var spots = new (string n, Vector3 at, float tilt)[] { ("A", offset0, tilt0), ("B", new Vector3(0f, -0.35f, 0.15f), tilt0), ("chest", new Vector3(0f, -0.27f, 0.005f), 35f) };
            try
            {
                foreach (var sp in spots)
                {
                    cfg.pendantChestOffset = sp.at;
                    cfg.pendantChestTilt = sp.tilt;
                    foreach (float pitch in new[] { 45f, 55f, 65f }) yield return Still($"fp_{sp.n}_p{pitch:0}", pitch, true, rig.head);
                    foreach (var r in hide) if (r) r.enabled = false;
                    yield return Still($"side_{sp.n}", 0f, true, cam, new Vector3(0.75f, -0.28f, 0.05f), true);
                    foreach (var r in hide) if (r) r.enabled = true;
                }
                cfg.pendantChestOffset = offset0;
                foreach (float t in new[] { 35f, 75f })
                {
                    cfg.pendantChestTilt = t;
                    yield return Still($"fp_A_p55_tilt{t:0}", 55f, true, rig.head);
                }
                cfg.pendantChestTilt = tilt0;
                if (!wired) yield return Still("fp_A_p55_cube", 55f, false, rig.head);
                // 쓰는 사람 눈에 십자가가 바로 서 보이게 돌린 모양 (촬영용 한 장만: 고리가 목 반대쪽이라 끈으로는 못 건다)
                if (realGo)
                {
                    realGo.transform.localRotation = Quaternion.AngleAxis(tilt0 + 60f, Vector3.right) * Quaternion.AngleAxis(180f, Vector3.up);
                    yield return Still("fp_A_p55_upright", 55f, true, rig.head);
                    realGo.transform.localRotation = Quaternion.identity;
                }
                yield return Still("near_A", 0f, true, cam, new Vector3(0.25f, -0.05f, 0.4f), true);
            }
            finally { cfg.pendantChestOffset = offset0; cfg.pendantChestTilt = tilt0; }
            if (wired) yield return States(p, cam);
            yield return GuardShot(cam);
            Destroy(cgo);
            rig.SetPitch(0f);
            Finish();
        }

        // 촬영 동안만 진짜 펜던트 모양을 임시 큐브 십자가 자리에 씌운다 (콜라이더는 끈다: 잡기 판정은 원래 구 하나 그대로)
        void WearReal(Pendant p)
        {
#if UNITY_EDITOR
            var pf = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Classes/Healer/VFX/Pendant/PF_HealerPendant.prefab");
            var go = pf ? Instantiate(pf) : null;
            real = go ? go.GetComponentInChildren<HealerPendantVisual>() : null;
            if (!real) { Debug.LogWarning("[BodyLook] PF_HealerPendant가 없어 real 장면도 큐브로 찍는다"); if (go) Destroy(go); return; }
            realGo = go;
            foreach (var c in go.GetComponentsInChildren<Collider>()) c.enabled = false;
            go.transform.SetParent(p.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
#endif
        }

        void Show(bool useReal)
        {
            if (wired) return;
            bool r = useReal && real;
            if (realGo) realGo.SetActive(r);
            foreach (var c in cube) if (c) c.enabled = !r;
        }

        // 끈 두 끝: 몸통 목 둘레 양옆 (몸통 맨 위 y -0.12에서 목 반폭 7.5cm·앞면 z -0.085)
        void Cord()
        {
            if (wired || !real || !rig.Body || !real.gameObject.activeInHierarchy) return;
            var b = rig.Body;
            real.SetCord(real.transform.InverseTransformPoint(b.TransformPoint(new Vector3(-0.055f, -0.15f, -0.09f))),
                         real.transform.InverseTransformPoint(b.TransformPoint(new Vector3(0.055f, -0.15f, -0.09f))));
            real.SetState(0f, 0f);
        }

        IEnumerator Still(string name, float pitch, bool useReal, Camera cam, Vector3? camBody = null, bool handsUp = false)
        {
            Show(useReal);
            rig.ResetAll();
            if (handsUp) { rig.R.pos = new Vector3(0.3f, 0.12f, 0.35f); rig.L.pos = new Vector3(-0.3f, 0.12f, 0.35f); }
            rig.SetPitch(pitch);
            for (float t = 0f; t < 0.35f; t += Time.deltaTime) { Cord(); yield return null; }
            yield return new WaitForEndOfFrame();
            Cord();
            var b = rig.Body;
            if (camBody.HasValue && b)
            {
                Vector3 at = b.TransformPoint(rig.healer.cfg.pendantChestOffset);
                cam.transform.position = b.TransformPoint(camBody.Value);
                cam.transform.rotation = Quaternion.LookRotation(at - cam.transform.position, Vector3.up);
            }
            Shoot(cam, name + ".png");
            var pt = rig.healer.Pendant.transform;
            string local = b ? b.InverseTransformPoint(pt.position).ToString("F3") : "-";
            var vp = rig.head.WorldToViewportPoint(pt.position);
            Debug.Log($"[BodyLook] {name}: 눈에서 펜던트 {Vector3.Distance(rig.head.transform.position, pt.position):F2}m, 몸통 기준 {local}, 머리 카메라(세로 {rig.head.fieldOfView:0}도) 화면 안 {(InView(rig.head, pt.position) ? "O" : "X")} (세로 자리 {vp.y:F2}, 0 = 아래 끝)");
        }

        // 게임에 연결된 펜던트의 상태별 모양. 손은 테스트 리그(키보드 손)로 움직이고 광채·홈 빛·끈은 게임 코드가 정한다
        IEnumerator States(Pendant p, Camera cam)
        {
            var R = rig.R;
            var L = rig.L;
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-healerBodyDiag") >= 0) StartCoroutine(WatchCord(p));
            rig.ResetAll();
            yield return new WaitForSeconds(0.3f);
            yield return State("st_idle_p55", p, 55f, rig.head);

            // 손 댐: 오른손을 펜던트 오른쪽 위 6cm에 (쥐지 않음)
            rig.SetPitch(55f);
            yield return null;
            yield return rig.Move(R, rig.ToBody(p.transform.position) + new Vector3(0.05f, 0.03f, 0.01f), 0.35f);
            yield return State("st_hover_p55", p, 55f, rig.head, false);

            // 한 손 쥠 (12/9 2회 아래 팔 쥐기): 펜던트에 손을 대고 그립 → 주먹을 세워(엄지 위) 얼굴 앞 35cm로 들어 올림
            //  기본값 + 높이·돌림·기울임 비교 + 왼손 + 트리거 바꿔 쥐기(손 모델은 그립 버튼만 따라가서 편 손)
            var cfg = rig.healer.cfg;
            float lift0 = cfg.pendantGripLift, spin0 = cfg.pendantGripSpin, lean0 = cfg.pendantGripLean;
            // 첫 판(6.5cm)은 엄지가 보석·고리 아래 반을 가렸고 돌림 ±30·기울임 ±20은 차이가 작았다 → 기본 9cm와 8·10cm, 왼손
            var held = new (string n, bool right, float lift, float spin, float lean)[]
            {
                ("st_held_p15", true, lift0, spin0, lean0),
                ("st_held_lift080", true, 0.08f, spin0, lean0), ("st_held_lift100", true, 0.10f, spin0, lean0),
                ("st_held_left", false, lift0, spin0, lean0),
            };
            try
            {
                foreach (var hs in held)
                {
                    cfg.pendantGripLift = hs.lift; cfg.pendantGripSpin = hs.spin; cfg.pendantGripLean = hs.lean;
                    yield return HeldShot(hs.n, p, hs.right ? R : L, hs.right);
                }
            }
            finally { cfg.pendantGripLift = lift0; cfg.pendantGripSpin = spin0; cfg.pendantGripLean = lean0; }
            yield return SwapShot(p);

            // 성호(고개 0도) → 기도 가능 맥동 → 두 손으로 쥐고 버티는 중 → 회복 뒤 대기
            rig.SetPitch(0f);
            yield return rig.Cross();
            Debug.Log($"[BodyLook] 성호: 기도 가능 {(p.PrayerCharged ? "O" : "X")}");
            yield return State("st_charged_p55", p, 55f, rig.head, false);
            Vector3 at = rig.ToBody(p.transform.position);
            yield return rig.Move(R, at + new Vector3(0.04f, 0f, 0f), 0.15f);
            yield return rig.Move(L, at + new Vector3(-0.04f, 0f, 0f), 0.15f);
            yield return null;
            R.gripToggle = L.gripToggle = true;
            float hold0 = Time.time;
            for (int i = 0; i < 4; i++) yield return null;
            while (Time.time - hold0 < rig.healer.cfg.prayerHold * 0.6f) yield return null;
            Debug.Log($"[BodyLook] 기도 중: 쥔 손 {p.HandCount}");
            yield return State("st_pray_p55", p, 55f, rig.head, false);
            yield return StateSide("st_pray_side", p, cam);
            while (Time.time - hold0 < rig.healer.cfg.prayerHold + 0.3f) yield return null;
            R.gripToggle = L.gripToggle = false;
            for (int i = 0; i < 3; i++) yield return null;
            yield return rig.Move(R, R.rest, 0.2f);
            yield return rig.Move(L, L.rest, 0.2f);
            yield return new WaitForSeconds(rig.healer.cfg.pendantReturnTime + 0.3f);
            Debug.Log($"[BodyLook] 기도 뒤: 회복 대기 {(p.OnCooldown ? "O" : "X")}, 소켓 {(p.socket.hasSelection ? "O" : "X")}");
            yield return State("st_cooldown_p55", p, 55f, rig.head, false);
            rig.ResetAll();
        }

        // 12/9 가드 빛 방패 (기획 "가드 임시원판에서 우리걸로 교체해", PF_Healer barrierPrefab = D_kite73): 양손 빛 → 새끼손날 맞대기(테스트 리그 GuardToggle)로
        //  실제 PinkyGuard가 막을 편 뒤 1인칭 시선 수평 · 앞(적 쪽 1.5m)에서 한 장씩. 촬영 동안만 guardMaxTime을 늘렸다 되돌린다(설정 에셋은 공용)
        IEnumerator GuardShot(Camera cam)
        {
            var hc = rig.healer;
            var guard = hc ? hc.Guard : null;
            if (!guard) { Debug.Log("[BodyLook] 가드 없음"); yield break; }
            float keep = hc.cfg.guardMaxTime;
            hc.cfg.guardMaxTime = 9999f;
            try
            {
                rig.ResetAll();
                rig.SetPitch(0f);
                yield return new WaitForSeconds(0.3f);
                yield return rig.GuardToggle();
                for (float t = 0f; t < 1f && !guard.IsUp; t += Time.deltaTime) yield return null;
                var bv = guard.barrier ? guard.barrier.GetComponent<HealerBarrierVisual>() : null;
                var sr = bv ? bv.shieldRenderer : null;
                Debug.Log($"[BodyLook] 가드 {(guard.IsUp ? "펼침" : "안 펴짐")}, 막 = {(bv ? "빛 방패 " + (sr && sr.sharedMaterial ? sr.sharedMaterial.name : "-") : "임시 원판")}");
                if (guard.IsUp && guard.barrier)
                {
                    yield return new WaitForSeconds(0.6f);   // 펼침(0.1초)·윤기 띠(0.5초) 뒤
                    yield return new WaitForEndOfFrame();
                    Shoot(rig.head, "st_guard_p0.png");
                    Vector3 at = guard.barrier.position + Vector3.up * 0.14f;
                    Vector3 from = at + guard.Forward * 1.5f;
                    cam.transform.position = from;
                    cam.transform.rotation = Quaternion.LookRotation(at - from, Vector3.up);
                    yield return new WaitForEndOfFrame();
                    Shoot(cam, "st_guard_front.png");
                }
            }
            finally { hc.cfg.guardMaxTime = keep; }
            rig.ResetAll();   // 손 떼기 (가드 자세도 풂)
            yield return new WaitForSeconds(0.5f);
            Debug.Log($"[BodyLook] 가드 뒤: {(guard.IsUp ? "아직 펼침" : "접힘")}, 막 {(guard.barrier && guard.barrier.gameObject.activeSelf ? "켜짐" : "꺼짐")}");
        }

        // 한 손으로 쥐고 주먹을 세워(엄지 위, HealerDevRig.HoldRot) 얼굴 앞으로 들어 올린 1인칭 한 장. 놓으면 가슴으로 돌아갈 때까지 기다린다
        IEnumerator HeldShot(string name, Pendant p, HealerDevRig.Hand h, bool isRight)
        {
            var cfg = rig.healer.cfg;
            rig.ResetAll();
            rig.SetPitch(55f);
            yield return new WaitForSeconds(0.15f);
            yield return rig.Move(h, rig.ToBody(p.transform.position), 0.25f);
            yield return null;
            h.gripToggle = true;
            for (int i = 0; i < 4; i++) yield return null;
            int hands = p.HandCount;
            Quaternion r0 = h.rot, r1 = rig.HoldRot(h);
            rig.SetPitch(15f);
            yield return rig.Move(h, new Vector3(isRight ? 0.04f : -0.04f, -0.12f, 0.33f), 0.5f, k => h.rot = Quaternion.Slerp(r0, r1, k));
            yield return State(name, p, 15f, rig.head, false);
            Debug.Log($"[BodyLook] {name}: {(isRight ? "오른손" : "왼손")} 쥔 손 {hands}, 높이 {cfg.pendantGripLift * 100f:0.0}cm·돌림 {cfg.pendantGripSpin:0}도·기울임 {cfg.pendantGripLean:0}도");
            FistReach(name, p, h, isRight);
            h.gripToggle = false;
            for (int i = 0; i < 3; i++) yield return null;
            yield return rig.Move(h, h.rest, 0.3f, k => h.rot = Quaternion.Slerp(r1, Quaternion.identity, k));
            yield return new WaitForSeconds(cfg.pendantReturnTime + 0.3f);
            Debug.Log($"[BodyLook] {name} 놓은 뒤: 소켓 {(p.socket.hasSelection ? "O" : "X")}");
        }

        // 트리거 바꿔 쥐기(빛손을 펜던트에 대고 트리거, 테스트 리그 PendantSwap): 손 모델은 그립 버튼만 따라가서 편 손으로 쥔다. 들어 올린 동안 한 장
        IEnumerator SwapShot(Pendant p)
        {
            rig.ResetAll();
            rig.SetPitch(15f);
            var swap = StartCoroutine(rig.PendantSwap());
            HealerDevRig.Hand h = null;
            for (float t = 0f; t < 6f && h == null; t += Time.deltaTime)
            {
                if (p.HeldBy(rig.R.ix)) h = rig.R;
                else if (p.HeldBy(rig.L.ix)) h = rig.L;
                yield return null;
            }
            if (h != null)
            {
                yield return new WaitForSeconds(0.7f);   // 리그: 쥔 뒤 0.2초 + 들어 올리기 0.4초 + 0.4초 머묾
                yield return new WaitForEndOfFrame();
                Shoot(rig.head, "st_swap_p15.png");
                LogState("st_swap_p15", p);
                FistReach("st_swap_p15", p, h, h == rig.R);
            }
            else Debug.Log("[BodyLook] st_swap_p15: 트리거로 바꿔 쥐기 못 함");
            yield return swap;
            yield return new WaitForSeconds(rig.healer.cfg.pendantReturnTime + 0.3f);
            Debug.Log($"[BodyLook] 바꿔 쥐기 놓은 뒤: 소켓 {(p.socket.hasSelection ? "O" : "X")}");
        }

        // 주먹 크기: 손 모델(지금 모양) 꼭짓점을 손 잡는 자리 기준으로 엄지 축에 투영해, 주먹 엄지 쪽 끝과 펜던트 고리 아래 끝(가운데 -2.2cm)·아래 팔 끝(-5cm)을 비교한다
        void FistReach(string name, Pendant p, HealerDevRig.Hand h, bool isRight)
        {
            if (!h.model) { Debug.Log($"[BodyLook] {name} 주먹: 손 모델 없음"); return; }
            var cfg = rig.healer.cfg;
            var at = h.ix.attachTransform ? h.ix.attachTransform : h.ix.transform;
            Vector3 t = cfg.handThumbAxis.normalized, c = cfg.spearGripOffset;
            if (!isRight) { t.x = -t.x; c.x = -c.x; }
            float near = float.MinValue, lo = float.MaxValue, hi = float.MinValue;
            int count = 0;
            var mesh = new Mesh();
            var verts = new List<Vector3>();
            foreach (var r in h.model.GetComponentsInChildren<Renderer>())
            {
                Matrix4x4 m;
                if (r is SkinnedMeshRenderer smr) { smr.BakeMesh(mesh, true); mesh.GetVertices(verts); m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one); }
                else if (r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh && mf.sharedMesh.isReadable) { mf.sharedMesh.GetVertices(verts); m = r.transform.localToWorldMatrix; }
                else continue;
                foreach (var v in verts)
                {
                    Vector3 d = at.InverseTransformPoint(m.MultiplyPoint3x4(v)) - c;
                    float a = Vector3.Dot(d, t);
                    lo = Mathf.Min(lo, a); hi = Mathf.Max(hi, a); count++;
                    if ((d - t * a).sqrMagnitude < 0.035f * 0.035f) near = Mathf.Max(near, a);
                }
            }
            Destroy(mesh);
            float pc = Vector3.Dot(at.InverseTransformPoint(p.transform.position) - c, t);
            Debug.Log($"[BodyLook] {name} 주먹: 꼭짓점 {count}, 엄지 축 따라 손 {lo * 100f:0.0}~{hi * 100f:0.0}cm, 구멍 둘레 3.5cm 안 엄지 쪽 끝 {near * 100f:0.0}cm / 펜던트 가운데 {pc * 100f:0.0}, 고리 아래 끝 {(pc - 0.0221f) * 100f:0.0}, 아래 팔 끝 {(pc - 0.0497f) * 100f:0.0}cm");
        }

        IEnumerator State(string name, Pendant p, float pitch, Camera cam, bool reset = true)
        {
            if (reset) rig.ResetAll();
            rig.SetPitch(pitch);
            for (float t = 0f; t < 0.3f; t += Time.deltaTime) yield return null;
            yield return new WaitForEndOfFrame();
            Shoot(cam, name + ".png");
            LogState(name, p);
        }

        // 옆(몸 오른쪽 앞 위)에서 펜던트를 본다. 손·소매는 그대로 (쥔 모양을 보려고)
        IEnumerator StateSide(string name, Pendant p, Camera cam)
        {
            yield return new WaitForEndOfFrame();
            var b = rig.Body;
            Vector3 at = p.transform.position;
            Vector3 from = b ? b.TransformPoint(new Vector3(0.45f, -0.15f, 0.35f)) : at + new Vector3(0.4f, 0.2f, 0.3f);
            cam.transform.position = from;
            cam.transform.rotation = Quaternion.LookRotation(at - from, Vector3.up);
            Shoot(cam, name + ".png");
            LogState(name, p);
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-healerBodyDiag") >= 0) Diag(name, p, cam);
        }

        // 진단: 매 프레임 끈 메시 노멀·탄젠트가 NaN/무한/길이 0.5 밑인지 센다 (상태 장면 동안)
        IEnumerator WatchCord(Pendant p)
        {
            var cr = p.visual ? p.visual.CordRenderer : null;
            var mf = cr ? cr.GetComponent<MeshFilter>() : null;
            int frames = 0, badFrames = 0, worstBad = 0;
            float minRing = float.MaxValue;
            var n = new List<Vector3>(); var t = new List<Vector4>(); var v = new List<Vector3>();
            while (mf)
            {
                yield return new WaitForEndOfFrame();
                var m = mf.sharedMesh;
                if (!m) break;
                m.GetNormals(n); m.GetTangents(t); m.GetVertices(v);
                int bad = 0;
                foreach (var a in n) if (!(a.sqrMagnitude > 0.25f && a.sqrMagnitude < 4f)) bad++;
                foreach (var a in t) if (!(((Vector3)a).sqrMagnitude > 0.25f && ((Vector3)a).sqrMagnitude < 4f)) bad++;
                for (int i = 13; i < v.Count; i += 13) minRing = Mathf.Min(minRing, (v[i] - v[i - 13]).magnitude);
                frames++;
                if (bad > 0) { badFrames++; worstBad = Mathf.Max(worstBad, bad); if (badFrames <= 5) Debug.Log($"[BodyLook] 진단 끈 이상 프레임 {Time.frameCount}: 나쁜 값 {bad} / 꼭짓점 {v.Count}, 손 {p.HandCount}, 탄젠트 예 {(t.Count > 0 ? t[0].ToString("F3") : "-")}"); }
                if (frames % 60 == 0) Debug.Log($"[BodyLook] 진단 끈: {frames}프레임 중 이상 {badFrames} (최대 {worstBad}), 고리 간격 최소 {minRing * 1000f:0.000}mm");
            }
        }

        // 진단(-healerBodyDiag): 같은 프레임에 끈만 끄고 한 장 더, 켜진 선·꼬리 렌더러와 끈 메시 상태를 남긴다
        void Diag(string name, Pendant p, Camera cam)
        {
            var v = p.visual;
            var cr = v ? v.CordRenderer : null;
            if (cr)
            {
                var mesh = cr.GetComponent<MeshFilter>().sharedMesh;
                int bad = 0;
                if (mesh)
                {
                    foreach (var n in mesh.normals) if (float.IsNaN(n.x) || float.IsNaN(n.y) || float.IsNaN(n.z)) bad++;
                    foreach (var t in mesh.tangents) if (float.IsNaN(t.x) || float.IsNaN(t.y) || float.IsNaN(t.z) || float.IsNaN(t.w)) bad++;
                }
                Debug.Log($"[BodyLook] 진단 {name}: 끈 메시 꼭짓점 {(mesh ? mesh.vertexCount : 0)}, NaN {bad}, 범위 {cr.bounds.center} 크기 {cr.bounds.size}, 재질 {(cr.sharedMaterial ? cr.sharedMaterial.shader.name : "-")}");
                cr.enabled = false;
                Shoot(cam, name + "_nocord.png");
                cr.enabled = true;
            }
            foreach (var lr in FindObjectsByType<LineRenderer>(FindObjectsSortMode.None))
                if (lr.enabled && lr.gameObject.activeInHierarchy) Debug.Log($"[BodyLook] 진단 선: {lr.name} (부모 {(lr.transform.parent ? lr.transform.parent.name : "-")}), 점 {lr.positionCount}, 색 {lr.startColor}, 재질 {(lr.sharedMaterial ? lr.sharedMaterial.name : "-")}");
            foreach (var tr in FindObjectsByType<TrailRenderer>(FindObjectsSortMode.None))
                if (tr.enabled && tr.gameObject.activeInHierarchy && tr.positionCount > 0) Debug.Log($"[BodyLook] 진단 꼬리: {tr.name}, 점 {tr.positionCount}, 내는 중 {tr.emitting}, 색 {tr.startColor}");
            Debug.Log($"[BodyLook] 진단 손 빛: 오른손 {(rig.healer.RightHand && rig.healer.RightHand.IsLit ? "켜짐" : "꺼짐")}, 왼손 {(rig.healer.LeftHand && rig.healer.LeftHand.IsLit ? "켜짐" : "꺼짐")}");
        }

        void LogState(string name, Pendant p)
        {
            var v = p.visual;
            string cord = "-";
            var mount = p.socket ? p.socket.GetComponentInParent<PendantMount>() : null;
            if (v && mount && mount.NeckPoints(out var nl, out var nr))
                cord = $"{Vector3.Distance(v.transform.TransformPoint(v.cordLeftEnd), nl) * 100f:0.0}/{Vector3.Distance(v.transform.TransformPoint(v.cordRightEnd), nr) * 100f:0.0}cm";
            Debug.Log($"[BodyLook] {name}: 광채 {(v ? v.radiance : -1f):0.00}, 손 {p.HandCount}, 기도 가능 {(p.PrayerCharged ? "O" : "X")}, 대기 {(p.OnCooldown ? "O" : "X")}, 손 댐 {HandHovers(p)}, 끈 끝-목 {cord}, 눈에서 {Vector3.Distance(rig.head.transform.position, p.transform.position):F2}m");
        }

        static int HandHovers(Pendant p)
        {
            int n = 0;
            foreach (var i in p.Grab.interactorsHovering) if (!(i is UnityEngine.XR.Interaction.Toolkit.Interactors.XRSocketInteractor)) n++;
            return n;
        }

        static bool InView(Camera c, Vector3 w)
        {
            var v = c.WorldToViewportPoint(w);
            return v.z > 0f && v.x > 0f && v.x < 1f && v.y > 0f && v.y < 1f;
        }

        void Shoot(Camera cam, string file)
        {
            var prevTarget = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prevTarget;
            var prevActive = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = prevActive;
            File.WriteAllBytes(Path.Combine(outDir, file), tex.EncodeToPNG());
        }

        void Finish()
        {
            Debug.Log($"[BodyLook] 끝 (오류 로그 {errors})");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(errors == 0 ? 0 : 1);
#else
            Application.Quit();
#endif
        }

        void CountErrors(string msg, string stack, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error && type != LogType.Assert) return;
            if (stack != null && stack.Contains("UnityEditor.Search")) return;
            errors++;
            Debug.Log($"[BodyLook] 오류 로그: {msg}");
        }

        IEnumerator Watchdog(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            Debug.Log("[BodyLook] 시간 초과");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(2);
#endif
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= CountErrors;
            Application.runInBackground = prevRunInBackground;
            if (rt) { rt.Release(); Destroy(rt); }
            if (tex) Destroy(tex);
        }
    }
}
