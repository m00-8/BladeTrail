using System.Collections;
using System.IO;
using UnityEngine;

namespace BladeTrail.Healer.Dev
{
    // 명령줄에 -healerUltDemo <폴더> 가 있을 때만 붙는다 (12/9 기획 "잠깐 보여주게 전체 시연좀"). 시안·게임 연결 아님.
    // 궁 한 번을 처음부터 끝까지 1인칭(눈 자리)으로 30fps 프레임마다 f_#####.png로 남긴다 (게임 시간도 1/30초씩, 사진 저장이 느려도 동작은 그대로).
    // 흐름은 HealerDevRig.UltFull과 같고, 사람이 볼 수 있게 문 내려앉은 뒤·느슨·팽팽·문 열린 뒤에 잠깐씩 멈춘다.
    // 카메라는 지금 일어나는 곳(펜던트 → 땅에서 솟는 문 → 열쇠 구멍 → 손목과 문 사이 → 문)을 부드럽게 따라 본다. 세로 시야 80°.
    //   자리는 눈에서 위로 camUp, 몸 뒤로 camBack (첫 촬영 ultdemo01: 눈 자리 그대로면 팀 몸통 소매가 감싸기·열쇠 때 화면 절반을 가림. 팀 몸통엔 머리가 없어 뒤로 빼도 안 가림)
    // 로그 "[UltDemo] 단계 N 프레임 F"로 단계가 바뀐 프레임을 남긴다 (영상 자막용)
    [DefaultExecutionOrder(10000)]
    public class HealerUltDemoCapture : MonoBehaviour
    {
        public HealerDevRig rig;
        public int width = 1280, height = 720, fps = 30;
        public float fov = 80f, turnRate = 4f, camUp = 0.10f, camBack = 0.20f;

        string outDir;
        int errors, frame;
        bool prevRunInBackground, recording;
        RenderTexture rt;
        Texture2D tex;
        Camera cam;
        int stage;
        Quaternion look;
        Vector3 lastDoor;
        bool haveDoor;
        Transform boss;
        float turn;   // 8단계: 보스 쪽에서 오른쪽으로 돈 각도

        IEnumerator Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            int ai = System.Array.IndexOf(args, "-healerUltDemo");
            outDir = ai >= 0 && ai + 1 < args.Length && !args[ai + 1].StartsWith("-")
                ? args[ai + 1] : Path.Combine(Application.temporaryCachePath, "ultdemo");
            Directory.CreateDirectory(outDir);
            Application.logMessageReceived += CountErrors;
            QualitySettings.vSyncCount = 0;
            Time.captureFramerate = fps;
            prevRunInBackground = Application.runInBackground;
            Application.runInBackground = true;
            rt = new RenderTexture(width, height, 24);
            tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            StartCoroutine(Watchdog(600f));

            while (!rig.healer || !rig.healer.Ready) yield return null;
            var loader = FindAnyObjectByType<HealerDevMapLoader>();
            if (loader) while (!loader.Ready) yield return null;
            foreach (var d in FindObjectsByType<HealerTestDummy>(FindObjectsSortMode.None)) d.gameObject.SetActive(false);
            yield return new WaitForSeconds(0.5f);

            var hc = rig.healer;
            var ult = hc.Ult;
            var cfg = hc.cfg;
            if (!ult || !cfg) { Debug.Log("[UltDemo] 궁 없음 → 끝"); Finish(); yield break; }
            float keepTimeout = cfg.ultTimeout;
            cfg.ultTimeout = 60f;
            var cgo = new GameObject("UltDemoCam");
            cam = cgo.AddComponent<Camera>();
            cam.CopyFrom(rig.head);
            cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.enabled = false;
            cam.nearClipPlane = 0.03f;
            cam.fieldOfView = fov;
            crossMode = System.Array.IndexOf(args, "-healerCrossDemo") >= 0;   // 12/10: 궁 대신 성호 → 기도
            HealerAudio.Played += OnSound;
            try
            {
                if (crossMode) yield return CrossFlow(cfg);
                else yield return Flow(ult, cfg);
            }
            finally
            {
                recording = false;
                cfg.ultTimeout = keepTimeout;
                HealerAudio.Played -= OnSound;
            }
            yield return null;
            Debug.Log($"[UltDemo] 끝: 프레임 {frame}개 ({frame / (float)fps:0.0}초), 마지막 단계 {stage}, 궁 {ult.Phase}");
            yield return rig.UltReset();
            Destroy(cgo);
            Finish();
        }

        // 궁 한 번 (중간에 막히면 로그 남기고 돌아간다 → Start가 마무리)
        IEnumerator Flow(HealerUlt ult, HealerConfig cfg)
        {
                // 보스 하나를 오른쪽 앞 6m에 (12/10: 네 문이 보스 쪽에 맞춰 서고, 문이 열리면 사슬이 묶는다)
                var foe = new GameObject("DemoBoss");
                foe.SetActive(false);
                Vector3 front = Vector3.ProjectOnPlane(rig.head.transform.forward, Vector3.up).normalized;
                foe.transform.SetPositionAndRotation(new Vector3(rig.head.transform.position.x, rig.healer.Origin.position.y, rig.head.transform.position.z) + front * 6f + Vector3.Cross(Vector3.up, front) * 1.3f, Quaternion.LookRotation(-front));
                var col = foe.AddComponent<CapsuleCollider>();
                col.center = Vector3.up * 1.1f; col.height = 2.2f; col.radius = 0.42f;
                var dummy = foe.AddComponent<HealerTestDummy>();
                dummy.maxHealth = 1000f;
                dummy.boss = true;
                foe.SetActive(true);
                HealerDevWarriorArt.Create("Gatekeeper", foe.transform);
                boss = foe.transform;
                // 0 준비: 펜던트를 왼손으로 들고 오른손 빛손 켜기
                SetStage(0);
                look = Quaternion.LookRotation(Target(0) - CamPos(), Vector3.up);
                recording = true;
                StartCoroutine(Record());
                yield return rig.UltPrep(rig.L, rig.R);
                yield return new WaitForSeconds(0.3f);
                // 1 감싸기
                SetStage(1);
                yield return rig.UltWrap(rig.R, -1, 1.2f);
                if (ult.Phase != UltPhase.Gate) { Debug.Log($"[UltDemo] 궁이 시작 안 됨 ({ult.Phase})"); yield break; }
                // 2 문이 땅에서 솟음
                SetStage(2);
                yield return new WaitForSeconds(cfg.ultGateDropTime + 0.6f);
                // 3 떠 있는 펜던트를 쥐고 꽂아 90° 돌림
                SetStage(3);
                float floatLeft = cfg.ultFloatTime - (cfg.ultGateDropTime + 0.6f);
                if (floatLeft > 0f) yield return new WaitForSeconds(floatLeft);
                yield return rig.UltGrabFloat(rig.L);
                yield return rig.UltInsert(rig.L, 15f);
                for (float t = 0f; t < 0.3f && ult.Keyhole && !ult.Keyhole.Inserted; t += Time.deltaTime) yield return null;
                yield return new WaitForSeconds(cfg.ultInsertSnapTime + 0.2f);
                yield return rig.UltTwist(rig.L, 92f, 0.7f);
                for (float t = 0f; t < 0.3f && ult.Phase == UltPhase.Gate; t += Time.deltaTime) yield return null;
                if (ult.Phase != UltPhase.Chained) { Debug.Log($"[UltDemo] 열쇠가 안 돌아감 ({ult.Phase})"); yield break; }
                // 4 사슬이 1~2가닥씩 날아와 감김 → 느슨(빛 맥박)
                SetStage(4);
                for (float t = 0f; t < 3f && !(ult.Chains && ult.Chains.Coiled); t += Time.deltaTime) yield return null;
                yield return new WaitForSeconds(1.2f);
                // 5 다시 쥐면 팽팽
                SetStage(5);
                yield return rig.UltRegrip(rig.L);
                yield return new WaitForSeconds(0.8f);
                // 6 재끼기 → 사슬 한 군데 끊김·흐려짐, 문 열림
                SetStage(6);
                StartCoroutine(rig.UltYank(rig.L, 0.3f, 0.15f));
                for (float t = 0f; t < 1.5f && ult.Phase != UltPhase.Finale; t += Time.deltaTime) yield return null;
                Debug.Log($"[UltDemo] 재끼기 뒤: {ult.Phase}, 문짝 덜 열린 쪽 {(ult.Gate ? ult.Gate.MinOpenAngle : -1f):0}도");
                // 7 사슬이 네 문에서 나와 보스를 묶음 → 8 한 바퀴 둘러봄 → 9 다시 보스 → 문 닫히고 흐려짐
                SetStage(7);
                yield return new WaitForSeconds(1.5f);
                SetStage(8);
                for (float t = 0f; t < 2.4f; t += Time.deltaTime) { turn = 360f * Mathf.SmoothStep(0f, 1f, t / 2.4f); yield return null; }
                turn = 0f;
                SetStage(9);
                for (float t = 0f; t < 5f && ult.Phase != UltPhase.Idle; t += Time.deltaTime) yield return null;
                Debug.Log($"[UltDemo] 보스 체력 {dummy.Health:0} / {dummy.maxHealth:0}");
                yield return new WaitForSeconds(0.5f);
        }

        bool crossMode;

        void OnSound(string name, float volume)
        {
            if (recording) Debug.Log($"[UltDemo] 소리 {name} {volume:0.00} 프레임 {frame}");
        }

        // 12/10 성호 → 기도 (1인칭, 조금 내려다봄). 손은 빛 점 자리(판정 점보다 앞)를 차례로 지난다
        IEnumerator CrossFlow(HealerConfig cfg)
        {
            var hc = rig.healer;
            var cross = hc.GetComponent<SignOfCross>();
            var h = rig.R;
            rig.ResetAll();
            rig.SetPitch(0f);
            yield return new WaitForSeconds(0.3f);
            look = Quaternion.LookRotation(Target(20) - CamPos(), Vector3.up);
            recording = true;
            StartCoroutine(Record());
            SetStage(20);
            yield return new WaitForSeconds(0.6f);
            yield return rig.Move(h, new Vector3(0.22f, -0.2f, 0.38f), 0.4f);
            h.gripToggle = true;
            yield return new WaitForSeconds(cfg.stage1 + 1.2f);
            SetStage(21);
            Vector3 ahead = Vector3.ProjectOnPlane(rig.head.transform.forward, Vector3.up).normalized * cfg.crossHintAhead;
            for (int i = 0; i < cfg.crossPoints.Length; i++)
            {
                yield return rig.Move(h, rig.ToBody(cross.PointWorld(i) + ahead), 0.7f);
                yield return new WaitForSeconds(0.3f);
            }
            SetStage(22);
            yield return new WaitForSeconds(0.4f);
            h.gripToggle = false;
            yield return rig.Move(h, h.rest, 0.5f);
            Debug.Log($"[UltDemo] 성호 {(hc.Pendant.PrayerCharged ? "완료" : "실패")}");
            yield return new WaitForSeconds(0.4f);
            SetStage(23);
            yield return rig.Prayer();
            yield return new WaitForSeconds(1.5f);
            recording = false;
        }

        void SetStage(int s)
        {
            stage = s;
            Debug.Log($"[UltDemo] 단계 {s} 프레임 {frame}");
        }

        // 지금 단계에서 볼 곳
        Vector3 Target(int s)
        {
            var hc = rig.healer;
            var ult = hc.Ult;
            var cfg = hc.cfg;
            var g = ult ? ult.Gate : null;
            var p = hc.Pendant;
            Vector3 eye = CamPos();   // 방향은 카메라 자리에서 잰다
            if (crossMode)
            {
                var hd = rig.head.transform;
                Vector3 f = Vector3.ProjectOnPlane(hd.forward, Vector3.up).normalized;
                return hd.position + f * 0.7f + Vector3.down * 0.28f;   // 가슴 앞을 조금 내려다본다 (이마~어깨 점이 다 보이게)
            }
            Vector3 pend = p ? (p.visual ? p.visual.transform.position : p.transform.position) : eye + rig.head.transform.forward;
            if (g) { lastDoor = g.BottomCenter + Vector3.up * (cfg.ultGateHeight * 0.5f); haveDoor = true; }
            Vector3 door = haveDoor ? lastDoor : eye + rig.head.transform.forward * 10f;   // 문이 사라진 뒤에도 그 자리를 본다
            switch (s)
            {
                case 0:
                case 1:
                    return pend;
                case 2:
                    return door;   // 솟는 동안도 제자리 문 가운데를 본다 (땅에서 올라오는 게 보이게)
                case 3:
                {
                    var k = ult ? ult.Keyhole : null;
                    if (!k) return door;
                    // 열쇠 구멍을 아래쪽에 두고 문도 위로 보이게: 눈에서 열쇠 구멍 방향과 문 방향 사이 1/3
                    Vector3 a = (k.Mouth - eye).normalized, b = (door - eye).normalized;
                    return eye + Vector3.Slerp(a, b, 0.33f);
                }
                case 6:
                {
                    // 재끼기·끊김: 손목과 문 가운데 사이 가운데(끊기는 자리가 문에서 40~55%)
                    var c = ult ? ult.Chains : null;
                    Vector3 hand = c ? c.CoilCenter : rig.L.ix.transform.position;
                    return Vector3.Lerp(hand, door, 0.5f);
                }
                case 4:
                case 5:
                {
                    var c = ult ? ult.Chains : null;
                    Vector3 hand = c ? c.CoilCenter : rig.L.ix.transform.position;
                    Vector3 top = g ? g.BottomCenter + Vector3.up * cfg.ultGateHeight : door;
                    return eye + ((hand - eye).normalized + (top - eye).normalized);
                }
                case 7:
                case 9:
                    return boss ? Vector3.Lerp(boss.position + Vector3.up * 1.5f, door, 0.35f) : door;
                case 8:
                {
                    Vector3 to = Vector3.ProjectOnPlane((boss ? boss.position : door) - eye, Vector3.up).normalized;
                    return eye + Quaternion.AngleAxis(turn, Vector3.up) * to * 10f + Vector3.up * 2.5f;
                }
                default:
                    return door;
            }
        }

        IEnumerator Record()
        {
            var wait = new WaitForEndOfFrame();
            while (recording)
            {
                yield return wait;
                if (!recording) break;
                Vector3 eye = CamPos();
                Vector3 dir = Target(stage) - eye;
                if (dir.sqrMagnitude > 1e-6f)
                    look = Quaternion.Slerp(look, Quaternion.LookRotation(dir, Vector3.up), 1f - Mathf.Exp(-(stage == 8 ? 3f * turnRate : turnRate) / fps));
                cam.transform.SetPositionAndRotation(eye, look);
                Shoot($"f_{frame:00000}.png");
                frame++;
            }
        }

        // 눈에서 위로 camUp, 고개가 보는 수평 방향 뒤로 camBack
        Vector3 CamPos()
        {
            var h = rig.head.transform;
            Vector3 fwd = Vector3.ProjectOnPlane(h.forward, Vector3.up);
            fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
            // 성호 영상은 거의 눈 자리 (12/10 "위치가 너무 낮은 거 아니냐": 카메라가 눈보다 높으면 손이 실제보다 낮아 보인다)
            return crossMode ? h.position + Vector3.up * 0.09f - fwd * 0.20f : h.position + Vector3.up * camUp - fwd * camBack;
        }

        void Shoot(string file)
        {
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply(false);
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(outDir, file), tex.EncodeToPNG());
        }

        void CountErrors(string msg, string stack, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error && type != LogType.Assert) return;
            if (stack != null && stack.Contains("UnityEditor.Search")) return;
            errors++;
            Debug.Log($"[UltDemo] 오류 로그: {msg}");
        }

        void Finish()
        {
            Debug.Log($"[UltDemo] 오류 로그 {errors}");
            Application.logMessageReceived -= CountErrors;
            Time.captureFramerate = 0;
            Application.runInBackground = prevRunInBackground;
            if (rt) rt.Release();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
            UnityEditor.EditorApplication.Exit(errors > 0 ? 1 : 0);
#else
            Application.Quit();
#endif
        }

        IEnumerator Watchdog(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            Debug.Log($"[UltDemo] 시간 초과 {seconds}초 → 끝");
            errors++;
            Finish();
        }
    }
}
