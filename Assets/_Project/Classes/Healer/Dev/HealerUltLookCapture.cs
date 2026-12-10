using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BladeTrail.Healer.Dev
{
    // 명령줄에 -healerUltLook <폴더> 가 있을 때만 붙는다 (12/9 궁 "천상의 문" 모양 촬영, 계획 M2). 창 모드 1280x720 PNG.
    // Task 7: ring_empty (조건 맞음, 덮기 전 따라 그릴 고리) · ring_half (빛손이 맨 위 → 옆 90°까지 덮음).
    //   카메라는 감싸기 비교 영상(HealerWrapVideoCapture)과 같다: 눈 자리에서 펜던트 조금 위, 세로 시야 55도 → 시안 (가) A 프레임과 나란히 본다.
    // Task 8: gate_drop (내려오는 중) · gate_none (적 없음, 정면 12m) · gate_near (더미 6m, 문은 그 뒤 8m) + 각각 정면 눈높이 _eye ·
    //   key_0 · key_45 · key_90 (왼손으로 떠 있는 펜던트를 쥐고 꽂아 돌림). 문 화면 비율은 정면 눈높이 카메라에서 잰다(로그 "[UltLook] 문 화면 비율").
    // Task 9 (key_90에 이어서): coil_front·_side·_top (쥠) · coil_open_* (폄) · slack · taut · yank_mid (몸 옆) · gate_open · gate_open_eye.
    //   로그 "[UltLook] 사슬-손 최소 거리"(쥠·폄), "사슬-몸통 최소 거리"(재끼는 중). 고리 반 폭보다 작으면 뚫림
    // -healerUltBind를 더 주면 네 문·묶는 사슬만 찍는다 (12/10): bind_<곳>_closed · _eye(묶인 적) · _tick(피해 박자) · _left·_right·_back(둘러봄) · _up · _out(문 밖에서) · _0~3(네 방향) · _corner · _side3 · _crowd(적 10) · _closing · _fading,
    //   로그 "[UltLook] 비용"(그리는 시간), "[UltLook] CPU"(네 문 세우기, 사슬 계산)
    [DefaultExecutionOrder(10000)]
    public class HealerUltLookCapture : MonoBehaviour
    {
        public HealerDevRig rig;
        public int width = 1280, height = 720;

        string outDir;
        int errors;
        bool prevRunInBackground;
        RenderTexture rt;
        Texture2D tex;
        Camera cam;

        IEnumerator Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            int ai = System.Array.IndexOf(args, "-healerUltLook");
            outDir = ai >= 0 && ai + 1 < args.Length && !args[ai + 1].StartsWith("-")
                ? args[ai + 1] : Path.Combine(Application.temporaryCachePath, "ultlook");
            Directory.CreateDirectory(outDir);
            Application.logMessageReceived += CountErrors;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 72;
            prevRunInBackground = Application.runInBackground;
            Application.runInBackground = true;
            rt = new RenderTexture(width, height, 24);
            tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            StartCoroutine(Watchdog(300f));

            while (!rig.healer || !rig.healer.Ready) yield return null;
            var loader = FindAnyObjectByType<HealerDevMapLoader>();
            if (loader) while (!loader.Ready) yield return null;
            foreach (var d in FindObjectsByType<HealerTestDummy>(FindObjectsSortMode.None)) d.gameObject.SetActive(false);
            yield return new WaitForSeconds(0.5f);

            if (System.Array.IndexOf(args, "-healerUltBind") >= 0) yield return BindShots();
            else
            {
                yield return RingShots();
                yield return GateShots();
            }
            Finish();
        }

        // 네 문 + 문 안쪽 + 묶는 사슬. 손동작 없이 부품만 세워서 찍는다 (처음부터 끝까지는 HealerUltDemoCapture)
        IEnumerator BindShots()
        {
            var hc = rig.healer;
            var cfg = hc.cfg;
            rt.Release(); Destroy(rt); Destroy(tex);
            width = 1200; height = 900;
            rt = new RenderTexture(width, height, 24) { antiAliasing = 4 };
            tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            EnsureCam();
            cam.farClipPlane = 280f;   // 메인 맵(MountainPass) 카메라와 같게
            cam.nearClipPlane = 0.1f;
            var prevHeal = HealerCombat.HealPlayer;
            HealerCombat.HealPlayer = _ => { };
            var home = rig.origin.transform.position;
            var foes = new List<GameObject>();
            UltFourGates ring = null;
            UltBind bind = null;
            UltBindChains chains = null;
            GameObject Foe(Vector3 feet, float yaw, bool art)
            {
                var go = new GameObject("BindFoe");
                go.SetActive(false);
                go.transform.SetPositionAndRotation(feet, Quaternion.Euler(0f, yaw, 0f));
                var c = go.AddComponent<CapsuleCollider>();
                c.center = Vector3.up * 1.1f; c.height = 2.2f; c.radius = 0.42f;
                go.AddComponent<HealerTestDummy>().maxHealth = 1e6f;
                go.SetActive(true);
                if (art) HealerDevWarriorArt.Create("Gatekeeper", go.transform);
                else
                {
                    var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    DestroyImmediate(body.GetComponent<Collider>());   // Destroy는 프레임 끝이라 같은 프레임에 묶으면 사라질 콜라이더를 몸으로 잡는다
                    body.transform.SetParent(go.transform, false);
                    body.transform.localPosition = Vector3.up * 1.1f;
                    body.transform.localScale = new Vector3(0.84f, 1.1f, 0.84f);
                }
                foes.Add(go);
                return go;
            }
            void Bind()
            {
                Physics.SyncTransforms();
                bind = UltBind.Spawn(hc, ring);
                var t = System.Diagnostics.Stopwatch.StartNew();
                chains = UltBindChains.Spawn(hc, ring, bind);
                Debug.Log($"[UltLook] CPU 묶는 사슬 만들기: 적 {bind.Targets.Count}, {chains.StrandCount}가닥, {t.Elapsed.TotalMilliseconds:0.0}ms");
            }
            void Unbind() { if (chains) Destroy(chains.gameObject); if (bind) Destroy(bind.gameObject); foreach (var f in foes) { f.SetActive(false); Destroy(f); } foes.Clear(); }
            try
            {
                foreach (var (place, at, yaw) in new[] { ("market", rig.head.transform.position, rig.head.transform.eulerAngles.y), ("meadow", HuntMap.Meadow, 0f), ("quarry", HuntMap.Quarry, 0f), ("hall", HuntMap.Hall(0f, 0f, 96f), 180f) })
                {
                    rig.origin.transform.position += new Vector3(at.x - rig.head.transform.position.x, 0f, at.z - rig.head.transform.position.z);
                    yield return null;
                    yield return null;
                    Vector3 eye = rig.head.transform.position;
                    float floor = hc.Origin.position.y;
                    var rot = Quaternion.Euler(0f, yaw, 0f);
                    Vector3 Spot(float x, float z) => new Vector3(eye.x, floor, eye.z) + rot * new Vector3(x, 0f, z);
                    // 묶기마다 문을 새로 세운다: 진짜 궁처럼 문짝이 60°가 되면 바로 묶고, 문짝 밀기(SwingWide)는 문마다 한 번뿐이다
                    IEnumerator Fresh()
                    {
                        Unbind();
                        if (ring) Destroy(ring.gameObject);
                        yield return null;
                        ring = UltFourGates.Spawn(hc, eye, rot * Vector3.forward);
                        yield return new WaitForSeconds(cfg.ultGateDropTime + 0.1f);
                        ring.Push(cfg.ultYankSpeed);
                        for (float t = 0f; t < 2f; t += Time.deltaTime)
                        {
                            bool open = true;
                            foreach (var g in ring.Gates) open &= g.IsOpen;
                            if (open) break;
                            yield return null;
                        }
                    }
                    if (place == "meadow") yield return Cost("초원, 궁 없음", eye, yaw);
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    if (place == "market")
                    {
                        var one = UltGate.Spawn(hc, Spot(0f, 10f), rot * Vector3.back, floor);
                        Debug.Log($"[UltLook] CPU 이번 실행의 첫 문 하나 {sw.Elapsed.TotalMilliseconds:0.0}ms");
                        Destroy(one.gameObject);
                        yield return null;
                        sw.Restart();
                    }
                    ring = UltFourGates.Spawn(hc, eye, rot * Vector3.forward);
                    sw.Stop();
                    var ups = new List<string>();
                    foreach (var g in ring.Gates) ups.Add($"{g.BottomCenter.y - floor:0.00}");
                    Debug.Log($"[UltLook] CPU {place}: 네 문 세우기 {sw.Elapsed.TotalMilliseconds:0.0}ms, 문 아래 - 내 발 {string.Join(" / ", ups)}m");
                    yield return new WaitForSeconds(cfg.ultGateDropTime + 0.2f);
                    yield return InsideShot($"bind_{place}_closed", eye, yaw, -20f, 78f);
                    ring.Push(cfg.ultYankSpeed);
                    yield return new WaitForSeconds(1.5f);
                    for (int i = 0; i < 4; i++) yield return InsideShot($"bind_{place}_{i}", eye, yaw + 90f * i, -20f, 62f);
                    yield return InsideShot($"bind_{place}_corner", eye, yaw + 45f, -12f, 78f);
                    yield return InsideShot($"bind_{place}_side3", eye + rot * Vector3.right * 3f, yaw - 8f, -20f, 62f);
                    if (place == "meadow") yield return Cost("초원, 네 문", eye, yaw);

                    Foe(Spot(0.9f, 6f), yaw + 180f, true);
                    Bind();
                    yield return new WaitForSeconds(0.12f);
                    yield return InsideShot($"bind_{place}_fly", eye, yaw + 4f, -9f, 75f);
                    yield return new WaitForSeconds(0.25f);
                    yield return InsideShot($"bind_{place}_eye", eye, yaw + 4f, -9f, 75f);
                    while (bind.Ticks < 1) yield return null;
                    yield return InsideShot($"bind_{place}_tick", eye, yaw + 4f, -9f, 75f);   // 피해 박자 바로 뒤
                    yield return InsideShot($"bind_{place}_up", eye, yaw + 4f, -38f, 90f);
                    yield return InsideShot($"bind_{place}_left", eye, yaw - 70f, -12f, 85f);
                    yield return InsideShot($"bind_{place}_right", eye, yaw + 70f, -12f, 85f);
                    yield return InsideShot($"bind_{place}_back", eye, yaw + 180f, -20f, 85f);
                    yield return InsideShot($"bind_{place}_near", Spot(0.3f, 2.6f) + Vector3.up * 1.6f, yaw + 8f, 4f, 60f);
                    yield return InsideShot($"bind_{place}_out", eye + rot * new Vector3(-6f, 1.5f, -4f), yaw + 48f, -2f, 80f);
                    yield return InsideShot($"bind_{place}_field", eye + rot * new Vector3(13f, 2f, 16f), yaw - 120f, -4f, 80f);
                    var near = new List<Matrix4x4>();
                    var deep = new List<Matrix4x4>();
                    Debug.Log($"[UltLook] {place}: 사슬 {chains.StrandCount}가닥, 고리 {chains.GetLinks(near, deep)}개 (문 밖 {near.Count}, 문 안 {deep.Count})");
                    yield return Fresh();
                    Foe(Spot(5f, 5f), yaw + 225f, true);   // 두 문 사이 모서리 쪽 적: 길을 막는 문짝 둘이 130°로 젖혀지고 네 문이 나눠 맡는다
                    Bind();
                    yield return new WaitForSeconds(0.4f);
                    yield return InsideShot($"bind_{place}_diag", eye, yaw + 45f, -9f, 85f);
                    yield return InsideShot($"bind_{place}_diagback", eye, yaw + 225f, -12f, 95f);
                    yield return InsideShot($"bind_{place}_diagfront", eye, yaw + 8f, -14f, 85f);   // 젖힌 문짝
                    yield return InsideShot($"bind_{place}_diagout", eye + rot * new Vector3(-5f, 2.5f, -5f), yaw + 45f, -4f, 85f);
                    if (place == "meadow")   // 젖힌 문짝이 묶는 5초 내내 그대로인가
                    {
                        string Leaves()
                        {
                            var a = new List<string>();
                            foreach (var g in ring.Gates) a.Add($"{Quaternion.Angle(Quaternion.identity, g.LeftLeaf.transform.localRotation):0.0}/{Quaternion.Angle(Quaternion.identity, g.RightLeaf.transform.localRotation):0.0}");
                            return string.Join(" ", a);
                        }
                        string first = Leaves();
                        while (bind.Ticks < 9) yield return null;
                        Debug.Log($"[UltLook] 모서리 적 문짝 각도: 처음 {first} → 박자 {bind.Ticks} {Leaves()}");
                    }
                    yield return Fresh();

                    {
                        for (int i = 0; i < 10; i++)
                        {
                            Vector3 p = Quaternion.Euler(0f, 36f * i + 12f, 0f) * Vector3.forward * (i % 2 == 0 ? 5f : 7.5f);
                            Foe(Spot(p.x, p.z), yaw + 36f * i + 192f, false);
                        }
                        if (place == "meadow") yield return Cost("초원, 네 문 + 적 10", eye, yaw);
                        Bind();
                        yield return new WaitForSeconds(0.5f);
                        yield return InsideShot($"bind_{place}_crowd", eye, yaw + 4f, -9f, 85f);
                        {
                            var who = new List<string>();
                            var tmp = new List<Vector3>();
                            for (int t = 0; t < bind.Targets.Count; t++)
                            {
                                var q = bind.Targets[t];
                                int n = 0;
                                for (int i = 0; i < chains.StrandCount; i++) { chains.GetStrand(i, tmp, out _, out int ti); if (ti == t) n++; }
                                who.Add($"{(q.root ? q.root.name : "없음")}#{(q.root ? foes.IndexOf(q.root.gameObject) : -1)} {n}가닥{(q.Released ? " 풀림" : "")}");
                            }
                            var missing = new List<string>();
                            for (int i = 0; i < foes.Count; i++)
                            {
                                bool found = false;
                                foreach (var q in bind.Targets) found |= q.root == foes[i].transform;
                                var c = foes[i].GetComponent<Collider>();
                                if (!found) missing.Add($"#{i} {foes[i].transform.position} 몸 {c.bounds} 대상 {HealerCombat.IsDamageable(c)} 살아 있음 {HealerCombat.IsAlive(c)} 내 것 {hc.IsOwn(c.transform)} 중심에서 {Vector3.ProjectOnPlane(c.bounds.center - ring.Center, Vector3.up).magnitude:0.0}m");
                            }
                            Debug.Log($"[UltLook] {place} 묶인 적: {string.Join(", ", who)} | 안 묶인 적: {(missing.Count > 0 ? string.Join(" / ", missing) : "없음")}");
                        }
                        if (place == "meadow")
                        {
                            yield return Cost("초원, 네 문 + 적 10 + 묶는 사슬", eye, yaw);
                            var late = typeof(UltBindChains).GetMethod("LateUpdate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                            var tick = typeof(UltBindChains).GetMethod("OnTick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                            var shaking = new List<double>();
                            var still = new List<double>();
                            var moving = new List<double>();
                            for (int i = 0; i < 60; i++)
                            {
                                yield return null;
                                late.Invoke(chains, null);
                                sw.Restart(); late.Invoke(chains, null); sw.Stop(); still.Add(sw.Elapsed.TotalMilliseconds);
                                foreach (var f in foes) f.transform.position += new Vector3(i % 2 == 0 ? 0.05f : -0.05f, 0f, 0f);
                                Physics.SyncTransforms();
                                sw.Restart(); late.Invoke(chains, null); sw.Stop(); moving.Add(sw.Elapsed.TotalMilliseconds);
                            }
                            for (int i = 0; i < 60; i++)
                            {
                                yield return null;
                                tick.Invoke(chains, new object[] { 0 });
                                sw.Restart(); late.Invoke(chains, null); sw.Stop(); shaking.Add(sw.Elapsed.TotalMilliseconds);
                            }
                            still.Sort(); moving.Sort(); shaking.Sort();
                            Debug.Log($"[UltLook] CPU 묶는 사슬 계산, 적 10: 가만히 있을 때 {still[30]:0.00}ms, 박자에 떨릴 때 {shaking[30]:0.00}ms(제일 느린 {shaking[59]:0.00}), 적이 다 움직일 때 {moving[30]:0.00}ms (고리 {chains.GetLinks(near, deep)}개)");
                        }
                        yield return Fresh();
                        Foe(Spot(0.9f, 6f), yaw + 180f, true);
                        if (place == "meadow") yield return Cost("초원, 네 문 + 문지기 1", eye, yaw);
                        Bind();
                        yield return new WaitForSeconds(0.5f);
                        if (place == "meadow") yield return Cost("초원, 네 문 + 문지기 1 + 묶는 사슬 24", eye, yaw);
                        ring.Close(cfg.ultGateCloseTime);
                        chains.Release(0.6f * cfg.ultGateCloseTime);
                        yield return new WaitForSeconds(0.4f * cfg.ultGateCloseTime);
                        yield return InsideShot($"bind_{place}_closing", eye, yaw + 4f, -12f, 78f);
                        yield return new WaitForSeconds(0.7f * cfg.ultGateCloseTime);
                        ring.Dissolve(cfg.ultDissolveTime);
                        yield return new WaitForSeconds(0.45f * cfg.ultDissolveTime);
                        yield return InsideShot($"bind_{place}_fading", eye, yaw + 4f, -12f, 78f);
                        Unbind();
                        yield return new WaitForSeconds(cfg.ultDissolveTime);
                    }
                    if (ring) Destroy(ring.gameObject);
                    yield return null;
                    if (place == "meadow") yield return Cost("초원, 궁 없음 (다시)", eye, yaw);
                }
            }
            finally
            {
                HealerCombat.HealPlayer = prevHeal;
                rig.origin.transform.position = home;
                Unbind();
                if (ring) Destroy(ring.gameObject);
            }
        }

        IEnumerator InsideShot(string name, Vector3 pos, float yaw, float pitch, float fov)
        {
            cam.fieldOfView = fov;
            cam.transform.SetPositionAndRotation(pos, Quaternion.Euler(pitch, yaw, 0f));
            yield return null;
            yield return new WaitForEndOfFrame();
            Shoot(name + ".png");
        }

        // PC에서 두 눈 흉내: 2700x2800, MSAA 4를 두 번 그리고 픽셀 하나를 읽어 GPU를 기다린 시간. 네 방향 중 제일 느린 쪽 (헤드셋 자체는 아님)
        IEnumerator Cost(string name, Vector3 eye, float yaw)
        {
            var big = new RenderTexture(2700, 2800, 24) { antiAliasing = 4 };
            var one = new Texture2D(1, 1, TextureFormat.RGB24, false);
            int keepRate = Application.targetFrameRate;
            Application.targetFrameRate = -1;
            cam.fieldOfView = 100f;
            var dirs = new List<string>();
            for (int dirI = 0; dirI < 4; dirI++)
            {
                cam.transform.SetPositionAndRotation(eye, Quaternion.Euler(0f, yaw + 90f * dirI, 0f));
                var times = new List<double>();
                for (int i = 0; i < 40; i++)
                {
                    yield return new WaitForEndOfFrame();
                    var prev = RenderTexture.active;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int e = 0; e < 2; e++)
                    {
                        cam.targetTexture = big;
                        cam.Render();
                        cam.targetTexture = null;
                    }
                    RenderTexture.active = big;
                    tex1(one);
                    sw.Stop();
                    RenderTexture.active = prev;
                    if (i >= 10) times.Add(sw.Elapsed.TotalMilliseconds);
                }
                times.Sort();
                dirs.Add($"{times[times.Count / 2]:0.0}");
            }
            Application.targetFrameRate = keepRate;
            big.Release(); Destroy(big); Destroy(one);
            Debug.Log($"[UltLook] 비용 {name}: 두 눈 ms, 방향 0~3 = {string.Join(" / ", dirs)}");
            static void tex1(Texture2D t) { t.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); t.Apply(); }
        }

        // Task 7: 올린 판정 고리
        IEnumerator RingShots()
        {
            var hc = rig.healer;
            var ult = hc.Ult;
            var v = hc.Pendant ? hc.Pendant.visual : null;
            if (!ult || !v) { Debug.Log($"[UltLook] 궁 {(ult ? "O" : "X")}·펜던트 그림 {(v ? "O" : "X")} 없음 → 고리 촬영 건너뜀"); yield break; }
            yield return rig.UltPrep(rig.L, rig.R);
            yield return new WaitForSeconds(0.2f);
            PendantCam(v);
            float side = Vector3.Dot(v.transform.right, cam.transform.right) >= 0f ? 1f : -1f;
            int half = side > 0f ? 0 : 1;   // 화면 오른쪽 반을 오른손이 덮는다
            yield return new WaitForEndOfFrame();
            Shoot("ring_empty.png");
            yield return HoleVariants(ult, "ring_empty");
            Debug.Log($"[UltLook] ring_empty: 조건 {(ult.RingVisible ? "맞음" : "안 맞음")}, 고리 {(ult.Ring && ult.Ring.Shown ? "보임" : "안 보임")}, 고리 광채 {(ult.Ring && ult.Ring.HaloShown ? "보임" : "안 보임")}, 오른손 빛 {(hc.RightHand.IsLit ? "켜짐" : "꺼짐")}, 덮을 반 {half}");
            yield return rig.UltWrap(rig.R, half, 1.2f, 90f);
            yield return new WaitForEndOfFrame();
            Shoot("ring_half.png");
            yield return HoleVariants(ult, "ring_half");
            int covered = 0;
            foreach (var b in ult.WrapCovered) if (b > 0.5f) covered++;
            Debug.Log($"[UltLook] ring_half: 덮인 칸 {covered}, 단계 {ult.Phase}, 고리 {(ult.Ring && ult.Ring.Shown ? "보임" : "안 보임")}");
            yield return rig.UltReset();
        }

        // 가운데 비움 크기 비교 (12/9 "좀 더 크게"): 이전 0.3→0.5 · 더 0.48→0.62. 찍고 기본값으로 되돌린다
        IEnumerator HoleVariants(HealerUlt ult, string name)
        {
            if (!ult.Ring) yield break;
            var keep = ult.Ring.haloHoleR;
            var sizes = new[] { new Vector2(0.3f, 0.5f), new Vector2(0.48f, 0.62f) };
            var tags = new[] { "prev", "more" };
            for (int i = 0; i < sizes.Length; i++)
            {
                ult.Ring.haloHoleR = sizes[i];
                yield return null;
                yield return new WaitForEndOfFrame();
                Shoot($"{name}_{tags[i]}.png");
            }
            ult.Ring.haloHoleR = keep;
            yield return null;
        }

        // Task 8: 문과 열쇠 구멍. 시간 제한은 촬영 동안만 60초 (10초면 찍는 중에 취소됨)
        IEnumerator GateShots()
        {
            var hc = rig.healer;
            var ult = hc.Ult;
            var cfg = hc.cfg;
            if (!ult || !cfg) yield break;
            float keepTimeout = cfg.ultTimeout;
            cfg.ultTimeout = 60f;
            HealerTestDummy dummy = null;
            try
            {
                yield return StartGate();
                var g = ult.Gate;
                if (g)
                {
                    // 12/10 문이 땅에서 솟음: 눈에서 제자리 문 전체(문틀 꼭대기까지)가 들어오는 고정 시야로 네 장. 사진 저장으로 프레임이 멈춰도 게임 시간은 1/72초씩
                    int keepCfG = Time.captureFramerate;
                    Time.captureFramerate = 72;
                    try
                    {
                        foreach (float at in new[] { 0.2f, 0.5f, 0.9f, cfg.ultGateDropTime })
                        {
                            while (g && Time.time - ult.GateStartTime < at) yield return null;
                            if (!g) break;
                            GateCam(g, cfg, 0f);
                            yield return new WaitForEndOfFrame();
                            string tag = (at * 100f).ToString("000");
                            Shoot($"gate_rise_{tag}.png");
                            Debug.Log($"[UltLook] gate_rise_{tag}: 문 생긴 뒤 {Time.time - ult.GateStartTime:0.00}초, 높이 차이 {g.LookDrop:0.00}m (처음 {g.RiseDepth:0.0}m 밑), 보임 {g.LookAppear:0.00}");
                        }
                    }
                    finally { Time.captureFramerate = keepCfG; }
                    yield return new WaitForSeconds(cfg.ultGateDropTime);
                    GateCam(g, cfg, 0f);
                    yield return new WaitForEndOfFrame();
                    Shoot("gate_none.png");
                    LogShare("gate_none", g, cfg);
                    EyeCam();
                    yield return new WaitForEndOfFrame();
                    Shoot("gate_none_eye.png");
                    yield return GateAroundShots(g, cfg, "gate_none");
                }
                else Debug.Log($"[UltLook] 문 없음 (궁 {ult.Phase})");
                yield return rig.UltReset();

                dummy = FindAnyObjectByType<HealerTestDummy>(FindObjectsInactive.Include);
                if (dummy)
                {
                    Vector3 fwd = Vector3.ProjectOnPlane(rig.BodyYaw * Vector3.forward, Vector3.up).normalized;
                    Vector3 at = rig.BodyPos + fwd * 6f;
                    dummy.transform.position = new Vector3(at.x, dummy.transform.position.y, at.z);
                    dummy.gameObject.SetActive(true);
                    Physics.SyncTransforms();
                }
                else Debug.Log("[UltLook] 더미 없음 → gate_near도 적 없이");
                yield return StartGate();
                g = ult.Gate;
                if (g)
                {
                    yield return new WaitForSeconds(cfg.ultGateDropTime + 0.1f);
                    GateCam(g, cfg, 0f);
                    yield return new WaitForEndOfFrame();
                    Shoot("gate_near.png");
                    LogShare("gate_near", g, cfg);
                    EyeCam();
                    yield return new WaitForEndOfFrame();
                    Shoot("gate_near_eye.png");

                    yield return rig.UltGrabFloat(rig.L);
                    yield return rig.UltInsert(rig.L, 0f);
                    yield return new WaitForSeconds(cfg.ultInsertSnapTime + 0.1f);
                    var k = ult.Keyhole;
                    if (k && k.Inserted)
                    {
                        KeyCam(k);
                        yield return new WaitForEndOfFrame();
                        Shoot("key_0.png");
                        yield return KeySide(k, "key_0_side.png");
                        LogKey("key_0", k);
                        yield return rig.UltTwist(rig.L, 45f, 0.5f);
                        yield return new WaitForSeconds(0.1f);
                        KeyCam(k);
                        yield return new WaitForEndOfFrame();
                        Shoot("key_45.png");
                        yield return KeySide(k, "key_45_side.png");
                        LogKey("key_45", k);
                        yield return rig.UltTwist(rig.L, 45f, 0.5f);
                        float t0 = Time.time;
                        while (ult.Phase == UltPhase.Gate && Time.time - t0 < 0.5f) yield return null;
                        yield return null;   // LateUpdate가 번쩍을 넣은 뒤
                        KeyCam(k);
                        yield return new WaitForEndOfFrame();
                        Shoot("key_90.png");
                        yield return KeySide(k, "key_90_side.png");
                        LogKey("key_90", k);
                        Debug.Log($"[UltLook] key_90: 궁 {ult.Phase}");
                        yield return ChainShots(ult, cfg);
                    }
                    else Debug.Log($"[UltLook] 열쇠 구멍 {(k ? "있음" : "없음")}, 꽂힘 {(k && k.Inserted ? "O" : "X")} → 열쇠 촬영 건너뜀");
                }
                else Debug.Log($"[UltLook] 문 없음 (궁 {ult.Phase})");
                yield return rig.UltReset();
            }
            finally
            {
                cfg.ultTimeout = keepTimeout;
                if (dummy) dummy.gameObject.SetActive(false);
            }
        }

        // 눈에서 오른쪽으로 30cm 옮겨 입구를 본다 (눈 자리에선 쥔 손이 홈을 가림)
        IEnumerator KeySide(UltKeyhole k, string file)
        {
            EnsureCam();
            Vector3 eye = rig.head.transform.position;
            Vector3 right = Vector3.ProjectOnPlane(rig.head.transform.right, Vector3.up).normalized;
            Vector3 from = eye + right * 0.3f;
            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(k.Mouth - from, Vector3.up));
            yield return new WaitForEndOfFrame();
            Shoot(file);
        }

        // Task 9 사슬: 감김(쥠·폄 × 정면·옆·위), 느슨, 팽팽, 재끼는 중(몸 옆), 열린 문
        IEnumerator ChainShots(HealerUlt ult, HealerConfig cfg)
        {
            // 12/9 사슬이 1~2가닥씩 차례로 옴: 사슬 생긴 뒤 0.45·0.8·1.15초 눈에서 (게임 시간 1/72초씩)
            var c0 = ult.Chains;
            var g0 = ult.Gate;
            if (c0 && g0)
            {
                var sb = new System.Text.StringBuilder();
                for (int si = 0; si < c0.StrandCount; si++) sb.Append($"{si}:{c0.StrandStart(si):0.00} ");
                Debug.Log($"[UltLook] 사슬 출발(초): {sb}(지금 생긴 뒤 {c0.Age:0.00}초)");
                int keepCfA = Time.captureFramerate;
                Time.captureFramerate = 72;
                try
                {
                    var lc = new List<Vector3>();
                    foreach (float at in new[] { 0.45f, 0.8f, 1.15f })
                    {
                        while (c0 && c0.Age < at) yield return null;
                        if (!c0) break;
                        WideCam(c0, g0);
                        yield return new WaitForEndOfFrame();
                        string tag = (at * 100f).ToString("000");
                        Shoot($"arrive_{tag}.png");
                        int showing = 0, done = 0;
                        for (int si = 0; si < c0.StrandCount; si++)
                        {
                            c0.GetStrandLinkCenters(si, lc);
                            if (lc.Count > 0) showing++;
                            if (c0.Age >= c0.StrandStart(si) + cfg.ultChainFlyTime + cfg.ultChainCoilTime) done++;
                        }
                        Debug.Log($"[UltLook] arrive_{tag}: 사슬 생긴 뒤 {c0.Age:0.00}초, 보이는 가닥 {showing}/{c0.StrandCount}, 다 감긴 가닥 {done}");
                    }
                }
                finally { Time.captureFramerate = keepCfA; }
            }
            for (float t = 0f; t < 3f && !(ult.Chains && ult.Chains.Coiled); t += Time.deltaTime) yield return null;
            yield return null;
            var c = ult.Chains;
            var g = ult.Gate;
            if (!c || !g) { Debug.Log($"[UltLook] 사슬 촬영 건너뜀 (사슬 {(c ? "O" : "X")}, 문 {(g ? "O" : "X")}, {ult.Phase})"); yield break; }
            var hl = rig.healer.LeftHand;
            float anNear = float.MaxValue, anFar = 0f;
            for (int si = 0; si < c.StrandCount; si++)
            {
                float dd = Vector3.Distance(c.CoilCenter, c.StrandAnchor(si));
                anNear = Mathf.Min(anNear, dd); anFar = Mathf.Max(anFar, dd);
            }
            Debug.Log($"[UltLook] 사슬: 고리 {c.LinkCount}개, 감는 반지름 {c.CoilRadius * 100f:0.0}cm, 손목 가운데 ↔ 잡는 자리 {Vector3.Distance(c.CoilCenter, hl.AttachPoint.position) * 100f:0.0}cm, 손목 ↔ 붙은 자리 {anNear:0.0}~{anFar:0.0}m");
            yield return CoilShots(c, "coil");
            LogChainHand("쥠", c);
            rig.L.gripToggle = false;
            rig.L.gripHold = false;
            yield return new WaitForSeconds(0.3f);
            yield return CoilShots(c, "coil_open");
            LogChainHand("폄", c);
            WideCam(c, g);
            yield return new WaitForEndOfFrame();
            Shoot("slack.png");
            Debug.Log($"[UltLook] slack: 팽팽 {ult.Taut}, 맥박 {c.Pulse:0.00}");
            GateCam(g, cfg, 0f);
            cam.fieldOfView = Mathf.Max(cam.fieldOfView, 75f);
            yield return new WaitForEndOfFrame();
            Shoot("slack_gate.png");
            cam.fieldOfView = 55f;
            rig.L.gripToggle = true;
            yield return new WaitForSeconds(0.15f);
            WideCam(c, g);
            yield return new WaitForEndOfFrame();
            Shoot("taut.png");
            Debug.Log($"[UltLook] taut: 팽팽 {ult.Taut}");
            AnchorCam(c, g, 1);
            yield return new WaitForEndOfFrame();
            Shoot("anchor_close.png");
            SnapChainBody(c);   // 재끼기 직전 (끊긴 뒤엔 조각이라 의미 없음). 거리 계산은 무거워서 문 열린 뒤에
            yield return null;
            // 재끼는 동안 게임 시간을 프레임마다 1/72초로 고정: 사진 저장(0.1초 넘게)으로 프레임이 멈추면
            // 개발 리그 손이 멈춘 만큼 한 번에 움직여 재끼기 평균 속도가 기준(0.25초 안 0.2m, 1.5m/s) 밑으로 떨어진다(09b·10a 안 열림)
            int keepCf = Time.captureFramerate;
            Time.captureFramerate = 72;
            try
            {
                StartCoroutine(rig.UltYank(rig.L, 0.3f, 0.15f));
                float y0 = Time.time;
                yield return new WaitForSeconds(0.075f);
                BodySideCam(c);
                yield return new WaitForEndOfFrame();
                float r0 = Time.realtimeSinceStartup;
                Shoot("yank_mid.png");
                float shotMs = (Time.realtimeSinceStartup - r0) * 1000f;
                yield return null;
                Debug.Log($"[UltLook] yank_mid: 재낀 뒤 {Time.time - y0:0.00}초, 사진 저장 {shotMs:0}ms, 다음 프레임 deltaTime {Time.deltaTime:0.000}초, 끊김 {(c && c.Broken ? "O" : "X")}");
                while (c && !c.Broken && Time.time - y0 < 0.6f) yield return null;
                float b0 = Time.time;
                if (c && c.Broken)
                {
                    Debug.Log($"[UltLook] 끊긴 때: 재낀 뒤 {b0 - y0:0.00}초");
                    foreach (float at in new[] { 0.15f, 0.4f, 0.65f })
                    {
                        while (Time.time - b0 < at) yield return null;
                        string tag = (at * 100f).ToString("000");
                        WideCam(c, g);
                        yield return new WaitForEndOfFrame();
                        Shoot($"snap_{tag}.png");
                        if (at < 0.2f)
                        {
                            // 12/10 진단: 붙은 자리가 문틀로 높아져 끊긴 자리가 눈에서 얼마나 위인지·이 사진(세로 95°) 안인지
                            var sb = new System.Text.StringBuilder($"[UltLook] 끊긴 자리 (snap_{tag}):");
                            Vector3 eyeP = rig.head.transform.position;
                            for (int si = 0; si < c.StrandCount; si++)
                            {
                                if (!c.GetBreakEnds(si, out var he, out var de)) continue;
                                Vector3 m = 0.5f * (he + de), d = m - eyeP;
                                float elev = Mathf.Atan2(d.y, Vector3.ProjectOnPlane(d, Vector3.up).magnitude) * Mathf.Rad2Deg;
                                var vp = cam.WorldToViewportPoint(m);
                                bool inView = vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f;
                                sb.Append($" {si}: 올려봄 {elev:0}° 거리 {d.magnitude:0.0}m 화면 {(inView ? "안" : "밖")}({vp.x:0.00},{vp.y:0.00})");
                            }
                            Debug.Log(sb.ToString());
                        }
                        SnapSideCam(c, g);
                        yield return new WaitForEndOfFrame();
                        Shoot($"snap_{tag}_side.png");
                        Debug.Log($"[UltLook] snap_{tag}: 끊긴 뒤 {Time.time - b0:0.00}초, 고리 {c.LinkCount}개, 진하기 {c.Fade:0.00}, 문짝 덜 열린 쪽 {(g ? g.MinOpenAngle : -1f):0}도");
                    }
                }
                else Debug.Log($"[UltLook] 사슬 안 끊김 (재낀 뒤 {Time.time - y0:0.00}초, {ult.Phase})");
                while (Time.time - y0 < 0.85f) yield return null;
                g = ult.Gate;
                if (g)
                {
                    GateCam(g, cfg, 0f);
                    cam.fieldOfView = Mathf.Max(cam.fieldOfView, 75f);
                    yield return new WaitForEndOfFrame();
                    Shoot("gate_open.png");
                    EyeCam();
                    cam.fieldOfView = 90f;
                    yield return new WaitForEndOfFrame();
                    Shoot("gate_open_eye.png");
                    cam.fieldOfView = 55f;
                    Debug.Log($"[UltLook] gate_open: 궁 {ult.Phase}, 두 문짝 중 덜 열린 쪽 {g.MinOpenAngle:0}도");
                    // 12/10 문이 땅에 서서 문짝이 땅 높이로 앞 6m를 쓸고 지나감: 비스듬히 위·뒤에서 (옆 낮은 자리는 맵 언덕·나무에 콜라이더가 없어 카메라가 그 안에 들어가 뺌)
                    yield return GateAroundShots(g, cfg, "gate_open");
                    // 12/10 기획 "사라질때는 그냥 흐릿하게 페이드 아웃": 궁이 끝나 문이 흐려지는 중간(진하기 절반)을 정면·눈에서. 12초 안에 안 끝나면 직접 흐리기 시작
                    float fw = Time.time;
                    while (g && g.DissolveAmount <= 0f && Time.time - fw < 12f) yield return null;
                    if (g && g.DissolveAmount <= 0f) { Debug.Log("[UltLook] gate_fade: 12초 안에 안 흐려져 직접 Dissolve"); g.Dissolve(cfg.ultDissolveTime); }
                    while (g && g.DissolveAmount < 0.5f) yield return null;
                    if (g)
                    {
                        GateCam(g, cfg, 0f);
                        cam.fieldOfView = Mathf.Max(cam.fieldOfView, 75f);
                        yield return new WaitForEndOfFrame();
                        Shoot("gate_fade_mid.png");
                        Debug.Log($"[UltLook] gate_fade_mid: 흐려짐 {(g ? g.DissolveAmount : -1f):0.00}");
                    }
                    else Debug.Log("[UltLook] gate_fade_mid: 찍기 전에 문 없어짐");
                }
                else Debug.Log($"[UltLook] gate_open: 문 없음 ({ult.Phase})");
            }
            finally { Time.captureFramerate = keepCf; }
            LogChainBody();
        }

        // 감긴 손목을 눈(정면)·옆 30cm(몸 바깥쪽)·손등 위 30cm에서
        IEnumerator CoilShots(UltChains c, string prefix)
        {
            EnsureCam();
            cam.nearClipPlane = 0.01f;
            cam.fieldOfView = 40f;
            Vector3 eye = rig.head.transform.position;
            Vector3 k = c.CoilCenter;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(k - eye, Vector3.up));
            yield return new WaitForEndOfFrame();
            Shoot(prefix + "_front.png");
            Vector3 side = Vector3.Cross(c.CoilAxis, c.BackDir).normalized;
            if (Vector3.Dot(side, k - eye) < 0f) side = -side;
            Vector3 sp = k + side * 0.3f + c.BackDir * 0.05f;
            cam.transform.SetPositionAndRotation(sp, Quaternion.LookRotation(k - sp, c.BackDir));
            yield return new WaitForEndOfFrame();
            Shoot(prefix + "_side.png");
            Vector3 tp = k + c.BackDir * 0.3f - c.CoilAxis * 0.05f;
            cam.transform.SetPositionAndRotation(tp, Quaternion.LookRotation(k - tp, -c.CoilAxis));
            yield return new WaitForEndOfFrame();
            Shoot(prefix + "_top.png");
            cam.nearClipPlane = 0.03f;
            cam.fieldOfView = 55f;
        }

        // 12/10 천상의 문: 문틀 그림이 있으면 문 크기 = 문틀 (반폭 34.9/2m, 높이 35.6m), 없으면 문짝·코드 문틀
        static void GateExtent(HealerConfig cfg, out float halfW, out float top)
        {
            var art = UltGateArt.Load();
            if (art && art.HasFrame)
            {
                var fm = art.frame.bounds;
                float s = 0.5f * cfg.ultGateWidth * art.frameOuter / Mathf.Max(0.5f * fm.size.x, 1e-4f);
                halfW = s * 0.5f * fm.size.x;
                top = s * fm.max.y;
                return;
            }
            halfW = cfg.ultGateWidth * 0.5f + 0.4f;
            top = cfg.ultGateHeight + 0.4f;
        }

        // 눈에서 손목 방향과 가장 높은 사슬 붙은 자리 방향의 가운데를 세로 시야 95°(Quest 3 세로 시야 정도)로: 손과 사슬 전체가 한 장에
        void WideCam(UltChains c, UltGate g)
        {
            EnsureCam();
            cam.nearClipPlane = 0.03f;
            cam.fieldOfView = 95f;
            Vector3 eye = rig.head.transform.position;
            Vector3 top = g.BottomCenter + Vector3.up * rig.healer.cfg.ultGateHeight;
            for (int i = 0; i < c.StrandCount; i++)
                if (c.StrandAnchor(i).y > top.y) top = c.StrandAnchor(i);
            Vector3 dir = (c.CoilCenter - eye).normalized + (top - eye).normalized;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(dir, Vector3.up));
        }

        // 손목과 문 가운데 사이 가운데를 옆 12m에서 세로 시야 75°로
        void SnapSideCam(UltChains c, UltGate g)
        {
            EnsureCam();
            cam.nearClipPlane = 0.03f;
            cam.fieldOfView = 75f;
            Vector3 mid = g.BottomCenter + Vector3.up * (0.5f * rig.healer.cfg.ultGateHeight);
            Vector3 aim = Vector3.Lerp(c.CoilCenter, mid, 0.5f);
            Vector3 pos = aim + g.transform.right * 12f;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(aim - pos, Vector3.up));
        }

        // 붙은 자리 하나를 문 앞 3m·옆 2m·아래 1m 비스듬히에서 (문짝 앞면 위에 떠 보이는지)
        void AnchorCam(UltChains c, UltGate g, int i)
        {
            EnsureCam();
            cam.nearClipPlane = 0.03f;
            cam.fieldOfView = 50f;
            Vector3 an = c.StrandAnchor(Mathf.Clamp(i, 0, c.StrandCount - 1));
            Vector3 pos = an + g.Facing * 3f + g.transform.right * 2f + Vector3.down * 1f;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(an - pos, Vector3.up));
        }

        // 재끼는 손 쪽 옆 1.6m, 앞 0.6m에서 가슴과 손목 사이를 본다
        void BodySideCam(UltChains c)
        {
            EnsureCam();
            cam.nearClipPlane = 0.03f;
            cam.fieldOfView = 55f;
            Vector3 head = rig.head.transform.position;
            Vector3 right = rig.BodyYaw * Vector3.right, fwd = rig.BodyYaw * Vector3.forward;
            Vector3 chest = head + Vector3.down * 0.35f;
            Vector3 hside = Vector3.Dot(c.CoilCenter - head, right) >= 0f ? right : -right;
            Vector3 pos = chest + hside * 1.6f + fwd * 0.6f + Vector3.up * 0.2f;
            Vector3 aim = Vector3.Lerp(chest, c.CoilCenter, 0.5f);
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(aim - pos, Vector3.up));
        }

        void LogChainHand(string label, UltChains c)
        {
            var pts = new List<Vector3>();
            c.GetLinkCenters(pts, c.CoilCenter, 0.15f);
            float d = MinDist(WorldVerts(rig.L.model ? rig.L.model.transform : null), pts);
            Debug.Log($"[UltLook] 사슬-손 최소 거리 {label}: {d * 1000f:0}mm (손목 15cm 안 고리 {pts.Count}개, 뚫림 기준 고리 반 폭 {c.LinkHalfWidthNear * 1000f:0.0}mm)");
        }

        List<Vector3> snapBody, snapChain;
        List<float> snapHalf;

        // 재끼기 직전 한 프레임: 몸통 정점(구움)과 손목 1.5m 안 고리 가운데를 복사만 해 둔다
        void SnapChainBody(UltChains c)
        {
            snapChain = new List<Vector3>();
            snapHalf = new List<float>();
            foreach (var m in c.Links)
            {
                Vector3 p = m.GetColumn(3);
                if ((p - c.CoilCenter).sqrMagnitude > 1.5f * 1.5f) continue;
                snapChain.Add(p);
                snapHalf.Add(UltChainMesh.HalfWidth * ((Vector3)m.GetColumn(0)).magnitude);
            }
            snapBody = WorldVerts(rig.Body);
        }

        void LogChainBody()
        {
            if (snapChain == null) return;
            float d = MinDist(snapBody, snapChain);
            float clear = float.MaxValue;
            if (snapBody != null)
                for (int k = 0; k < snapChain.Count; k++)
                {
                    float best = float.MaxValue;
                    foreach (var v in snapBody) best = Mathf.Min(best, (v - snapChain[k]).sqrMagnitude);
                    clear = Mathf.Min(clear, Mathf.Sqrt(best) - snapHalf[k]);
                }
            Debug.Log($"[UltLook] 사슬-몸통 틈 (재끼기 직전, 고리 가운데 거리 − 그 고리 반 폭): 최소 {clear * 1000f:0}mm — 0 밑이면 뚫림");
            Debug.Log($"[UltLook] 사슬-몸통 최소 거리 (재끼기 직전): {d * 1000f:0}mm (손목 1.5m 안 고리 {snapChain.Count}개, 몸통 정점 {(snapBody != null ? snapBody.Count : 0)})");
            snapBody = snapChain = null;
        }

        // root 밑 렌더러 정점(월드). 스킨은 지금 자세로 굽고, 일반 메시는 읽을 수 있는 것만
        static List<Vector3> WorldVerts(Transform root)
        {
            var all = new List<Vector3>();
            if (!root) return all;
            var mesh = new Mesh();
            var verts = new List<Vector3>();
            int skipped = 0;
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                Matrix4x4 m;
                if (r is SkinnedMeshRenderer smr) { smr.BakeMesh(mesh, true); mesh.GetVertices(verts); m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one); }
                else if (r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh && mf.sharedMesh.isReadable) { mf.sharedMesh.GetVertices(verts); m = r.transform.localToWorldMatrix; }
                else { skipped++; continue; }
                foreach (var v in verts) all.Add(m.MultiplyPoint3x4(v));
            }
            Destroy(mesh);
            if (all.Count == 0) Debug.Log($"[UltLook] 거리 잴 정점 없음: {root.name} (못 읽은 렌더러 {skipped})");
            return all;
        }

        static float MinDist(List<Vector3> verts, List<Vector3> pts)
        {
            if (verts == null || verts.Count == 0 || pts == null || pts.Count == 0) return float.NaN;
            float best = float.MaxValue;
            foreach (var w in verts)
                foreach (var q in pts) best = Mathf.Min(best, (w - q).sqrMagnitude);
            return Mathf.Sqrt(best);
        }

        IEnumerator StartGate()
        {
            yield return rig.UltPrep(rig.L, rig.R);
            yield return rig.UltWrap(rig.R, 0, 1.2f);
        }

        void LogKey(string label, UltKeyhole k)
        {
            var p = rig.healer.Pendant;
            Transform vis = p && p.visual ? p.visual.transform : p ? p.transform : null;
            float roll = vis ? Vector3.SignedAngle(Vector3.ProjectOnPlane(vis.right, k.Axis), Vector3.ProjectOnPlane(Vector3.up, k.Axis), k.Axis) : float.NaN;
            Debug.Log($"[UltLook] {label}: 각도 {k.Angle:0.0}°, 홈 테두리 {k.SlotFill:0.00}, 번쩍 {k.SlotFlash:0.00}, 방패 {(k.Shield ? "O" : "X")}, 펜던트 팔(그림 +X)과 세로 홈 사이 {roll:0}°");
        }

        // 정면 눈높이에서 문이 화면을 덮는 몫 (문틀 네 모서리를 화면에 비춘 상자, 화면 밖은 자름) + 각도 크기
        void LogShare(string label, UltGate g, HealerConfig cfg)
        {
            EyeCam();
            GateExtent(cfg, out float w, out float H);
            Vector3 right = Vector3.Cross(Vector3.up, g.Facing).normalized, b = g.BottomCenter;
            Vector3[] c = { b - right * w, b + right * w, b + right * w + Vector3.up * H, b - right * w + Vector3.up * H };
            float Share(float fov)
            {
                cam.fieldOfView = fov;
                float x0 = 1f, x1 = 0f, y0 = 1f, y1 = 0f;
                bool any = false;
                foreach (var p in c)
                {
                    var v = cam.WorldToViewportPoint(p);
                    if (v.z <= 0f) continue;
                    any = true;
                    x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x); y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y);
                }
                return any ? Mathf.Max(0f, Mathf.Min(x1, 1f) - Mathf.Max(x0, 0f)) * Mathf.Max(0f, Mathf.Min(y1, 1f) - Mathf.Max(y0, 0f)) : 0f;
            }
            float s55 = Share(55f), s90 = Share(90f);
            GateCam(g, cfg, 0f);
            float a90 = Share(90f);
            cam.fieldOfView = 55f;
            Vector3 eye = rig.head.transform.position;
            float dist = Vector3.ProjectOnPlane(b - eye, Vector3.up).magnitude;
            float lo = Mathf.Atan2(b.y - eye.y, dist) * Mathf.Rad2Deg, hi = Mathf.Atan2(b.y + H - eye.y, dist) * Mathf.Rad2Deg, wide = 2f * Mathf.Atan2(w, dist) * Mathf.Rad2Deg;
            Debug.Log($"[UltLook] 문 화면 비율 {label}: 세로 시야 55° {s55 * 100f:0}% · 90° {s90 * 100f:0}% (정면 눈높이, 16:9), 거리 {dist:0.0}m, 가로 {wide:0}°, 올려봄 {lo:0}°~{hi:0}° · 문을 올려다보면 90° {a90 * 100f:0}%{(Mathf.Max(Mathf.Max(s55, s90), a90) > 0.25f ? " — 25% 넘음" : "")}");
        }

        void EnsureCam()
        {
            if (cam) return;
            var cgo = new GameObject("UltLookCam");
            cam = cgo.AddComponent<Camera>();
            cam.CopyFrom(rig.head);
            cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.enabled = false;
        }

        // 정면 눈높이 (머리 앞 수평)
        void EyeCam()
        {
            EnsureCam();
            cam.nearClipPlane = 0.03f;
            cam.fieldOfView = 55f;
            Vector3 eye = rig.head.transform.position;
            Vector3 fwd = Vector3.ProjectOnPlane(rig.head.transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-6f) fwd = rig.BodyYaw * Vector3.forward;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(fwd.normalized, Vector3.up));
        }

        void GateCam(UltGate g, HealerConfig cfg, float drop)
        {
            EnsureCam();
            cam.nearClipPlane = 0.03f;
            cam.fieldOfView = 55f;
            Vector3 eye = rig.head.transform.position;
            GateExtent(cfg, out float hw, out float top);
            Vector3 c = g.BottomCenter + Vector3.up * (top * 0.5f + drop * 0.5f);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(c - eye, Vector3.up));
            // 문 위·아래 끝이 다 들어오게 (위아래 2° 여유), 55°보다 좁히지는 않음
            float up = Vector3.Angle(c - eye, g.BottomCenter + Vector3.up * (top + drop) - eye), dn = Vector3.Angle(c - eye, g.BottomCenter - eye);
            cam.fieldOfView = Mathf.Clamp(2f * Mathf.Max(up, dn) + 4f, 55f, 110f);
        }

        // 닫힌 문을 비스듬히 앞(오른쪽 35°)·뒤(왼쪽 145°)에서: 문틀 깊이와 뒷면 거울 문짝, 문 건너 공간이 어떻게 보이는지
        IEnumerator GateAroundShots(UltGate g, HealerConfig cfg, string prefix)
        {
            GateExtent(cfg, out float hw, out float top);
            Vector3 c = g.BottomCenter + Vector3.up * (top * 0.45f);
            float dist = Mathf.Max(hw, top) * 1.6f;
            EnsureCam();
            cam.nearClipPlane = 0.1f;
            cam.fieldOfView = 60f;
            foreach (var (yaw, tag) in new[] { (35f, "34"), (145f, "back") })
            {
                Vector3 dir = Quaternion.AngleAxis(yaw, Vector3.up) * g.Facing;
                Vector3 pos = c + dir * dist + Vector3.up * (top * 0.1f);
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(c - pos, Vector3.up));
                yield return new WaitForEndOfFrame();
                Shoot($"{prefix}_{tag}.png");
            }
            cam.nearClipPlane = 0.03f;
            cam.fieldOfView = 55f;
            Debug.Log($"[UltLook] {prefix}_34/back: 문 크기 반폭 {hw:0.0}m · 높이 {top:0.0}m, 카메라 거리 {dist:0.0}m");
        }

        // 눈 자리에서 열쇠 구멍 입구를 본다
        void KeyCam(UltKeyhole k)
        {
            EnsureCam();
            cam.nearClipPlane = 0.03f;
            cam.fieldOfView = 55f;
            Vector3 eye = rig.head.transform.position;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(k.Mouth - eye, Vector3.up));
        }

        // 눈 자리에서 펜던트 조금 위를 본다 (감싸기 비교 영상과 같은 카메라)
        void PendantCam(HealerPendantVisual v)
        {
            EnsureCam();
            cam.nearClipPlane = 0.03f;
            cam.fieldOfView = 55f;
            Vector3 eye = rig.head.transform.position;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(v.transform.position + v.transform.up * 0.02f - eye, Vector3.up));
        }

        void Shoot(string file)
        {
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
            var prevActive = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = prevActive;
            File.WriteAllBytes(Path.Combine(outDir, file), tex.EncodeToPNG());
        }

        void Finish()
        {
            Debug.Log($"[UltLook] 끝 (오류 로그 {errors})");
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
            Debug.Log($"[UltLook] 오류 로그: {msg}");
        }

        IEnumerator Watchdog(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            Debug.Log("[UltLook] 시간 초과");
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
            if (cam) Destroy(cam.gameObject);
        }
    }
}
