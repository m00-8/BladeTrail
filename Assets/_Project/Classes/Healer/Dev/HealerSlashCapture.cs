using System.Collections;
using System.IO;
using UnityEngine;

namespace BladeTrail.Healer.Dev
{
    // 명령줄에 -healerSlashLook <폴더> 가 있을 때만 붙는다 (12/8 즉발 검기 빔 촬영).
    // 기획 "우리 검기있잖아? 그거 평타인데 즉발로 해야겠어. 빔 느낌": 놓는 순간 빔이 손에서 끝점까지 그어지는지 1인칭·옆에서 찍는다.
    // 게임 시간을 초당 fps 프레임으로 고정(Time.captureFramerate). 프레임마다 {장면}_{프레임}.png(머리) + {장면}_side_{프레임}.png(옆)
    //  s1_hit: 1단계, 정면 4m 허수아비 쪽으로 거의 정면 찌르기 (손이 눈 바로 앞이라 빔이 시선과 겹치는 가장 나쁜 자세)
    //  s1_level / s3_level: 1·3단계, 손을 눈보다 아래·오른쪽(0.25, -0.35)에 두고 허수아비 쪽으로 수평으로 찌르기 (보통 자세)
    //  s3_off: 3단계, 오른쪽 아래(0.25, -0.3)로 휘둘러 허수아비 앞 땅에 꽂기 (넓은 판정 구 때문에 빔이 안 닿아도 맞는지)
    //  s3_up: 몸을 왼쪽으로 120도 돌려(허수아비가 조준 보조 밖) 조금 위로 휘두르기 → 땅에 안 닿고 사거리 끝까지 가는 빔
    //  s2_noprefab: 빔 프리팹을 잠깐 비우고(PF_Healer가 지금 이 상태) 끝점 빛만 나오는 길이 오류 없이 도는지
    // 장면마다 [SlashLook] 줄에 놓은 프레임·단계·빔 길이·맞은 수·벽 여부를 남긴다 (빔은 0.2초 뒤 지워지니 놓은 프레임에 값을 떠 둔다)
    [DefaultExecutionOrder(10000)]   // 다른 LateUpdate(빛 움직임)가 끝난 뒤 찍는다
    public class HealerSlashCapture : MonoBehaviour
    {
        public HealerDevRig rig;
        public int width = 1280, height = 720, fps = 30;
        [Tooltip("놓은 뒤 몇 프레임 더 찍나 (빔이 0.2초면 6프레임, 사라진 뒤까지)")]
        public int framesAfter = 15;

        string outDir, recording;
        int frame, errors, releaseCap = -1;
        bool prevRunInBackground;
        RenderTexture rt;
        Texture2D tex;
        Camera sideCam;
        LightSlash beforeShot;
        string snap;   // 놓은 프레임에 뜬 검기 값
        // 12/8 "손에 있는 빛을 날리는건데 이게 연결되면": 빔이 사라질 때까지 빔 시작(선의 0번 점)과 손바닥 자리 사이 거리, 놓은 뒤 손이 더 간 거리
        HandLight slashHand;
        HealerSlashBeam curBeam;
        Vector3 relPos;
        float maxGap, handMove;
        int beamFrames;
        // 12/8 "원래 빛 쏘면 충전해야하니까": 쏘면 손 빛이 손바닥으로 빨려 든 뒤 꺼지는지. 놓기 전에 지난 장면의 빨려 들기 값이 남았는지(남으면 다음에 쥘 때 빛이 안 켜진다)
        HealerHandAura slashAura;
        float auraAtRelease;
        int auraOffAt;
        bool auraStale;

        IEnumerator Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            int ai = System.Array.IndexOf(args, "-healerSlashLook");
            outDir = ai >= 0 && ai + 1 < args.Length && !args[ai + 1].StartsWith("-")
                ? args[ai + 1] : Path.Combine(Application.temporaryCachePath, "slashlook");
            Directory.CreateDirectory(outDir);
            Application.logMessageReceived += CountErrors;
            HandLight.SlashReleased += OnSlash;
            QualitySettings.vSyncCount = 0;
            Time.captureFramerate = fps;
            prevRunInBackground = Application.runInBackground;
            Application.runInBackground = true;   // 에디터 창이 뒤로 가도 촬영이 멈추지 않게 (끝나면 되돌린다)
            rt = new RenderTexture(width, height, 24);
            tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            StartCoroutine(Watchdog(300f));

            while (!rig.healer || !rig.healer.Ready) yield return null;
            var loader = FindAnyObjectByType<HealerDevMapLoader>();
            if (loader) while (!loader.Ready) yield return null;
            yield return new WaitForSeconds(0.5f);
            var cfg = rig.healer.cfg;
            Debug.Log($"[SlashLook] 시작: 빔 모양 {(rig.healer.slashVisualPrefab && rig.healer.slashVisualPrefab.GetComponent<HealerSlashBeam>() ? "있음" : "없음")}, 시간 {cfg.slashBeamTime}s, 폭 {cfg.slashBeamWidth}m → {outDir}");

            var off = new Vector3(0.25f, -0.3f, 0.75f);
            var up = new Vector3(0.12f, 0.08f, 0.8f);
            var levelFrom = new Vector3(0.25f, -0.35f, 0.15f);
            var levelTo = new Vector3(0.22f, -0.38f, 0.8f);
            yield return Shot("s1_hit", cfg.stage1 + 0.1f, 0f, null);
            yield return Shot("s1_level", cfg.stage1 + 0.1f, 0f, levelTo, levelFrom);
            yield return Shot("s3_level", cfg.stage3 + 0.1f, 0f, levelTo, levelFrom);
            yield return Shot("s3_off", cfg.stage3 + 0.1f, 0f, off);
            yield return Shot("s3_up", cfg.stage3 + 0.1f, -120f, up);
            var keepPrefab = rig.healer.slashVisualPrefab;
            rig.healer.slashVisualPrefab = null;
            yield return Shot("s2_noprefab", cfg.stage2 + 0.1f, 0f, off);
            rig.healer.slashVisualPrefab = keepPrefab;

            Debug.Log($"[SlashLook] 끝 (오류 로그 {errors})");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(errors == 0 ? 0 : 1);
#else
            Application.Quit();
#endif
        }

        IEnumerator Shot(string name, float charge, float yaw, Vector3? swingEnd, Vector3? swingStart = null)
        {
            var o = rig.origin.transform;
            Vector3 keepPos = o.position;
            Quaternion keepRot = o.rotation;
            if (yaw != 0f) o.Rotate(0f, yaw, 0f, Space.World);
            yield return null;

            // 옆 카메라: 몸 오른쪽 2.2m·앞 1.5m·머리보다 0.2m 위에서 몸 앞 3m 바닥 쪽을 본다 (빔이 화면 가로로 지나감)
            var sgo = new GameObject("SlashSideCam");
            sideCam = sgo.AddComponent<Camera>();
            sideCam.CopyFrom(rig.head);
            sideCam.stereoTargetEye = StereoTargetEyeMask.None;
            sideCam.targetTexture = null;
            sideCam.enabled = false;
            sideCam.fieldOfView = 60f;
            var yawQ = rig.BodyYaw;
            var body = rig.BodyPos;
            var camPos = body + yawQ * new Vector3(2.2f, 0.2f, 1.5f);
            sgo.transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(body + yawQ * new Vector3(0f, -0.3f, 3f) - camPos, Vector3.up));

            releaseCap = -1;
            beforeShot = LightSlash.Last;
            snap = null;
            slashHand = null; curBeam = null; maxGap = 0f; handMove = 0f; beamFrames = 0;
            slashAura = null; auraAtRelease = -1f; auraOffAt = -1; auraStale = false;
            bool done = false;
            StartCoroutine(RunSlash(charge, swingEnd, swingStart, () => done = true));
            // 단계가 다 모이기 직전부터 찍는다 (1단계는 바로)
            float t0 = Time.time;
            while (Time.time - t0 < Mathf.Max(0f, charge - 0.1f) && !done) yield return null;
            recording = name;
            int f0 = frame;
            float tRec = Time.time;
            while (releaseCap < 0 && !done && Time.time - tRec < 3f) yield return null;
            if (releaseCap < 0)
            {
                errors++;
                Debug.Log($"[SlashLook] {name}: 검기를 안 놓음 (빛이 안 켜졌거나 휘두르기가 느림)");
            }
            else
                while (frame < releaseCap + framesAfter) yield return null;
            recording = null;
            int f1 = frame - 1;
            while (!done) yield return null;

            if (snap != null)
            {
                string follow = beamFrames > 0 ? $", 빔 시작-손 최대 {maxGap * 100f:F1}cm (빔 {beamFrames}프레임 동안, 놓은 뒤 손이 {handMove * 100f:F0}cm 더 감)" : "";
                if (slashAura) follow += $", 손 빛 놓을 때 세기 {auraAtRelease:F2} → {(auraOffAt >= 0 ? $"+{auraOffAt}프레임에 꺼짐" : "안 꺼짐")}";
                if (auraStale)
                {
                    errors++;
                    Debug.Log($"[SlashLook] {name}: 놓기 전에 지난 검기의 손 빛 빨려 들기 값이 남아 있음");
                }
                if (slashAura && (auraAtRelease < 0.5f || auraOffAt < 0))
                {
                    errors++;
                    Debug.Log($"[SlashLook] {name}: 손 빛이 놓을 때 안 켜져 있었거나 놓은 뒤 안 꺼짐");
                }
                Debug.Log($"[SlashLook] {name}: 프레임 {f0}-{f1}, 놓음 {releaseCap}, {snap}{follow}");
                if (maxGap > 0.01f)
                {
                    errors++;
                    Debug.Log($"[SlashLook] {name}: 빔 시작이 손에서 떨어짐 ({maxGap * 100f:F1}cm)");
                }
            }
            else if (releaseCap >= 0)
            {
                errors++;
                Debug.Log($"[SlashLook] {name}: 놓은 프레임에 검기가 안 생김");
            }

            sideCam = null;
            Destroy(sgo);
            rig.ResetAll();
            o.SetPositionAndRotation(keepPos, keepRot);
            yield return new WaitForSeconds(0.6f);
        }

        IEnumerator RunSlash(float charge, Vector3? swingEnd, Vector3? swingStart, System.Action onDone)
        {
            yield return rig.Slash(charge, swingEnd, swingStart);
            onDone();
        }

        void OnSlash(HandLight hand, Vector3 pos, Vector3 dir, int stage, Vector3 up)
        {
            if (recording != null && releaseCap < 0)   // 이 프레임 LateUpdate에서 찍히는 장이 놓은 순간
            {
                releaseCap = frame;
                slashHand = hand;
                slashAura = hand.isRight ? rig.AuraR : rig.AuraL;
            }
        }

        void LateUpdate()
        {
            if (recording == null || !rig || !rig.head) return;
            if (releaseCap < 0)
            {
                var dom = rig.healer ? rig.healer.DominantHand : null;
                var a = dom ? (dom.isRight ? rig.AuraR : rig.AuraL) : null;
                if (a && (a.Drain >= 0f || a.DrainBlocksSet)) auraStale = true;
            }
            if (frame == releaseCap && snap == null)
            {
                var s = LightSlash.Last;
                if (s && s != beforeShot)
                {
                    var beam = s.GetComponent<HealerSlashBeam>();
                    string look = beam ? $"빔 있음·빛 덩어리 {(beam.glow && beam.glow.gameObject.activeSelf ? "켜짐" : "꺼짐")}" : "빔 없음(끝점 빛만)";
                    snap = $"단계 {s.Stage}, 빔 {Vector3.Distance(s.From, s.To):F2}m, 맞음 {s.Hits}, 벽 {s.HitWall}, {look}, 끝 {s.To}";
                    curBeam = beam;
                    if (slashAura) auraAtRelease = slashAura.Amount;
                    relPos = slashHand ? slashHand.AttachPoint.position : s.From;
                }
            }
            // 빔이 살아 있는 동안 (빔 LateUpdate가 이 스크립트보다 먼저 돈다)
            if (curBeam && curBeam.line && slashHand)
            {
                var ap = slashHand.AttachPoint.position;
                maxGap = Mathf.Max(maxGap, Vector3.Distance(curBeam.line.GetPosition(0), ap));
                handMove = Mathf.Max(handMove, Vector3.Distance(ap, relPos));
                beamFrames++;
            }
            if (releaseCap >= 0 && frame > releaseCap && auraOffAt < 0 && slashAura && !slashAura.Visible) auraOffAt = frame - releaseCap;
            Shoot(rig.head, $"{recording}_{frame:0000}.png");
            if (sideCam) Shoot(sideCam, $"{recording}_side_{frame:0000}.png");
            frame++;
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

        void CountErrors(string msg, string stack, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error && type != LogType.Assert) return;
            if (stack != null && stack.Contains("UnityEditor.Search")) return;
            errors++;
            Debug.Log($"[SlashLook] 오류 로그: {msg}");
        }

        IEnumerator Watchdog(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            Debug.Log("[SlashLook] 시간 초과");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(2);
#endif
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= CountErrors;
            HandLight.SlashReleased -= OnSlash;
            Time.captureFramerate = 0;
            Application.runInBackground = prevRunInBackground;
            if (rt) { rt.Release(); Destroy(rt); }
            if (tex) Destroy(tex);
        }
    }
}
