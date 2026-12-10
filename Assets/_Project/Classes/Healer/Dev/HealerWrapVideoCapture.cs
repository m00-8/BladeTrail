using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BladeTrail.Healer.Dev
{
    // 명령줄에 -healerWrapVideo <폴더> 가 있을 때만 붙는다 (12/9 궁 감싸기 판정 원 올리기 비교 영상, 시안·게임 연결 아님).
    // 기획 "둘 다 해보고 기존이랑 비교영상": 왼손이 진짜 펜던트를 아래 쥐기로 들고(HeldShot 자세), 오른손 빛손이 원 위쪽 맨 위 → 오른쪽 → 맨 아래까지 1.6초에 훑는다.
    //  now_####  = 기존: 판정 원이 펜던트 둘레(가운데 HaloCY), 고리와 광채가 덮인 칸만큼 하얘짐 (지금 게임 그림)
    //  A_####    = (가) 원을 펜던트 위로 올림: 올린 고리가 덮인 만큼 하얘지고 광채도 같은 각도로 하얘짐
    //  B_####    = (나) 원을 올림: 올린 고리는 안내선(옅게)으로만, 흰빛은 지금처럼 펜던트 광채에만
    //  A·B는 같은 손 동작 한 번을 같은 프레임에 두 번 찍는다 (올린 고리 판의 _WrapOn만 바꿈)
    // 올린 고리는 촬영 동안만 펜던트 그림 아래에 빛살 머티리얼을 쓰는 판을 하나 더 붙여 그린다 (HealerPendantVisual은 안 고침, 판은 끝나면 지움)
    // 올린 높이: 기본 7.6cm(주먹 위 끝 -2cm + 손 두께 3cm 가정 + 여유 1cm + 반지름 5.6cm). 맨 아래 자세에서 두 장갑 꼭짓점 사이 최소 거리를 재서 1cm 밑이면 1cm씩 올린다(14cm까지).
    //  가상 장갑끼리 거리라 진짜 컨트롤러(더 큼)에선 더 올려야 할 수 있다 = 아래 한계
    [DefaultExecutionOrder(10000)]
    public class HealerWrapVideoCapture : MonoBehaviour
    {
        public HealerDevRig rig;
        public int width = 1280, height = 720, fps = 30;
        public float raiseDefault = 0.076f, raiseMax = 0.14f, gapWant = 0.01f;

        // 한 번 훑기 (프레임, 30fps): 다가감 0.6초 · 훑기 1.6초 · 아래에서 멈춤 0.6초 · 손 치움 0.8초 · 멈춤 0.8초
        const int FApproach = 18, FSweep = 48, FHoldLow = 18, FAway = 24, FHoldEnd = 24;
        const int FTotal = FApproach + FSweep + FHoldLow + FAway + FHoldEnd;

        string outDir;
        int errors;
        bool prevRunInBackground;
        RenderTexture rt;
        Texture2D tex;
        Camera cam;
        HealerPendantVisual v;
        MeshRenderer ring;
        Mesh ringMesh;
        MaterialPropertyBlock ringMpb;
        readonly float[] bins = new float[HealerPendantVisual.WrapBins];
        float side = 1f;   // 펜던트 +x가 화면 오른쪽이면 1

        static readonly int FadeId = Shader.PropertyToID("_Fade"), GrowId = Shader.PropertyToID("_Grow"), GainId = Shader.PropertyToID("_Gain");
        static readonly int WrapFadeId = Shader.PropertyToID("_WrapFade"), LeakCoreId = Shader.PropertyToID("_LeakCore"), LeakBeamId = Shader.PropertyToID("_LeakBeamA");
        static readonly int WrapBinsId = Shader.PropertyToID("_WrapBins"), WrapOnId = Shader.PropertyToID("_WrapOn"), WrapCYId = Shader.PropertyToID("_WrapCY");
        static readonly int RingAlphaId = Shader.PropertyToID("_RingAlpha"), RingRId = Shader.PropertyToID("_RingR");

        IEnumerator Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            int ai = System.Array.IndexOf(args, "-healerWrapVideo");
            outDir = ai >= 0 && ai + 1 < args.Length && !args[ai + 1].StartsWith("-")
                ? args[ai + 1] : Path.Combine(Application.temporaryCachePath, "wrapvideo");
            Directory.CreateDirectory(outDir);
            Application.logMessageReceived += CountErrors;
            QualitySettings.vSyncCount = 0;
            Time.captureFramerate = fps;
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

            var hc = rig.healer;
            var p = hc.Pendant;
            v = p ? p.visual : null;
            var hr = hc.RightHand;
            if (!p || !v || !hr || !v.RaysRenderer) { Debug.Log($"[WrapVideo] 빛살 판 {(v && v.RaysRenderer ? "O" : "X")}"); Debug.Log($"[WrapVideo] 펜던트 {(p ? "O" : "X")}·그림 {(v ? "O" : "X")}·오른손 빛 {(hr ? "O" : "X")} 없음 → 끝"); Finish(); yield break; }
            hc.AddGauge(hc.cfg.gaugeMax);
            hr.SuppressSpear = true;
            Debug.Log($"[WrapVideo] 시작 → {outDir}, 게이지 {hc.Gauge:0}/{hc.cfg.gaugeMax:0}, 펜던트 배율 {v.transform.lossyScale.y:F3}, 판정 원 {HealerPendantVisual.WrapRingR * 100f:F1}cm, 기존 가운데 {HealerPendantVisual.HaloCY:F2}cm");

            // 왼손으로 펜던트를 쥐고 주먹을 세워 얼굴 앞으로 (BodyCapture HeldShot과 같은 자리·자세)
            var L = rig.L;
            rig.ResetAll();
            rig.SetPitch(55f);
            yield return new WaitForSeconds(0.15f);
            yield return rig.Move(L, rig.ToBody(p.transform.position), 0.25f);
            yield return null;
            L.gripToggle = true;
            for (int i = 0; i < 4; i++) yield return null;
            Quaternion r0 = L.rot, r1 = rig.HoldRot(L);
            rig.SetPitch(15f);
            yield return rig.Move(L, new Vector3(-0.04f, -0.12f, 0.33f), 0.5f, k => L.rot = Quaternion.Slerp(r0, r1, k));
            for (int i = 0; i < 10; i++) yield return null;
            Debug.Log($"[WrapVideo] 왼손 쥠: 쥔 손 {p.HandCount}, 왼손이 쥠 {(p.HeldBy(L.ix) ? "O" : "X")}, 광채 {v.radiance:0.00}");

            // 찍는 카메라: 눈 자리에서 펜던트 조금 위를 본다 (세로 시야 55도, 머리 카메라는 그대로)
            var cgo = new GameObject("WrapVideoCam");
            cam = cgo.AddComponent<Camera>();
            cam.CopyFrom(rig.head);
            cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.enabled = false;
            cam.nearClipPlane = 0.03f;
            cam.fieldOfView = 55f;
            Vector3 eye = rig.head.transform.position;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(v.transform.position + v.transform.up * 0.02f - eye, Vector3.up));
            side = Vector3.Dot(v.transform.right, cam.transform.right) >= 0f ? 1f : -1f;
            float facing = Mathf.Abs(Vector3.Dot(v.transform.forward, (eye - v.transform.position).normalized));
            Debug.Log($"[WrapVideo] 눈에서 펜던트 {Vector3.Distance(eye, v.transform.position):F3}m, 판 마주봄 {facing:F2}, 펜던트 +x 화면 {(side > 0f ? "오른쪽(칸 0~8)" : "왼쪽(칸 17~9)")}, 펜던트 위 방향 화면 {cam.transform.InverseTransformDirection(v.transform.up).ToString("F2")}");

            // 빛손 켜기 (쉬는 자리에서 그립)
            yield return Ignite(hr);
            Debug.Log($"[WrapVideo] 오른손 빛 {(hr.IsLit ? "켜짐" : "안 켜짐")}");

            // 맨 아래 자세에서 두 장갑 사이: 기존 원 한 번, 올린 원은 1cm 밑이면 올린다
            var oldC = OldCenter();
            yield return PoseAt(oldC, 180f);
            var g0 = GloveGap();
            Debug.Log($"[WrapVideo] 장갑 사이(맨 아래, 기존 원 가운데 {HealerPendantVisual.HaloCY:F2}cm): 최소 {g0.min * 100f:0.0}cm, 1cm 안 꼭짓점 {g0.close}/{g0.count}");
            float raise = raiseDefault;
            for (; ; )
            {
                yield return PoseAt(RaisedCenter(raise), 180f);
                var g = GloveGap();
                Debug.Log($"[WrapVideo] 장갑 사이(맨 아래, 올린 원 가운데 +{raise * 100f:0.0}cm): 최소 {g.min * 100f:0.0}cm, 1cm 안 꼭짓점 {g.close}/{g.count}");
                if (g.min >= gapWant || raise >= raiseMax - 1e-4f) break;
                raise += 0.01f;
            }
            Debug.Log($"[WrapVideo] 올린 높이 결정: 펜던트 원점 위 {raise * 100f:0.0}cm (원 아래 끝 +{(raise - HealerPendantVisual.WrapRingR) * 100f:0.0}cm, 위 끝 +{(raise + HealerPendantVisual.WrapRingR) * 100f:0.0}cm)");
            LogScreen(raise);

            // 1) 기존
            yield return Rest(hr);
            yield return Ignite(hr);
            yield return Pass("now", false, raise);
            // 2) 올린 원: (가)·(나)를 같은 프레임에
            yield return Rest(hr);
            MakeRing(raise);
            yield return Ignite(hr);
            yield return Pass("AB", true, raise);

            v.SetWrap(null, 0f);
            if (ring) Destroy(ring.gameObject);
            if (ringMesh) Destroy(ringMesh);
            yield return Rest(hr);
            hr.SuppressSpear = false;
            L.gripToggle = false;
            rig.ResetAll();
            yield return new WaitForSeconds(hc.cfg.pendantReturnTime + 0.5f);   // 1회는 놓자마자 끝내서 종료 중 펜던트 돌아가기 코루틴 오류가 남았다
            Debug.Log($"[WrapVideo] 놓은 뒤: 소켓 {(p.socket.hasSelection ? "O" : "X")}");
            Destroy(cgo);
            Finish();
        }

        Vector3 OldCenter() => v.transform.TransformPoint(0f, HealerPendantVisual.HaloCY * 0.01f, 0f);
        Vector3 RaisedCenter(float raise) => v.transform.position + v.transform.up * raise;

        // 판 법선(눈 쪽), 원 위 각도 deg(맨 위 0, 화면 오른쪽으로 돎)의 점·접선
        void Arc(Vector3 ctr, float deg, out Vector3 pt, out Vector3 tan, out Vector3 n)
        {
            float th = deg * Mathf.Deg2Rad;
            var t = v.transform;
            Vector3 dir = Mathf.Cos(th) * t.up + Mathf.Sin(th) * side * t.right;
            tan = -Mathf.Sin(th) * t.up + Mathf.Cos(th) * side * t.right;
            pt = ctr + dir * HealerPendantVisual.WrapRingR;
            n = t.forward;
            if (Vector3.Dot(n, cam.transform.position - pt) < 0f) n = -n;
        }

        // 손바닥이 판 쪽, 판에서 눈 쪽 2cm. 주먹(손목→중지)은 원 어디서나 화면 왼쪽 = 손목이 오른쪽(오른팔이 오른쪽에서 들어옴)
        // 1회는 HandOnArc처럼 손가락을 원 접선으로 둬서 맨 위(0도)에서 손목이 왼쪽 → 오른팔이 눈앞을 가로질러 소매가 화면을 덮었다 (맨 아래 180도 자세는 그대로)
        void SetHand(Vector3 world, Quaternion worldRot)
        {
            var R = rig.R;
            R.rot = Quaternion.Inverse(rig.BodyYaw) * worldRot;
            R.pos = rig.ToBody(world);
            R.ix.transform.SetPositionAndRotation(world, worldRot);   // 리그는 다음 Update에 같은 값으로 다시 놓는다 (한 프레임 늦지 않게 바로)
        }

        void HandOnRing(Vector3 ctr, float deg, Vector3 extra = default)
        {
            Arc(ctr, deg, out var pt, out var tan, out var n);
            SetHand(pt + n * 0.02f + extra, Quaternion.LookRotation(-side * v.transform.right, n));
        }

        IEnumerator PoseAt(Vector3 ctr, float deg)
        {
            for (int i = 0; i < 4; i++) { HandOnRing(ctr, deg); yield return null; }
            yield return new WaitForEndOfFrame();
        }

        IEnumerator Ignite(HandLight hr)
        {
            var R = rig.R;
            R.pos = R.rest; R.rot = Quaternion.identity;
            for (int i = 0; i < 6; i++) yield return null;
            R.gripToggle = true;
            for (int i = 0; i < 30 && !hr.IsLit; i++) yield return null;
            for (int i = 0; i < 18; i++) yield return null;   // 켜진 뒤 0.6초 (두 번 다 같은 충전 시간에서 시작)
        }

        IEnumerator Rest(HandLight hr)
        {
            var R = rig.R;
            R.pos = R.rest; R.rot = Quaternion.identity;
            for (int i = 0; i < 20; i++) yield return null;   // 쉬는 자리에 멈춰서 놓는다 (휘두른 속도가 남지 않게)
            R.gripToggle = false;
            for (int i = 0; i < 20; i++) yield return null;
        }

        // 올린 고리 판: 빛살 머티리얼로 고리만 (빛살·틈새 빛 0). 가운데 = 펜던트 원점 위 raise, 판 반지름은 고리의 1.6배 (판 테두리 옅게 하기에 안 걸리게)
        void MakeRing(float raise)
        {
            float sy = Mathf.Max(v.transform.lossyScale.y, 1e-4f);
            float cyObj = raise / sy;
            var go = new GameObject("WrapVideoRaisedRing");
            go.layer = v.RaysRenderer.gameObject.layer;
            go.transform.SetParent(v.transform, false);
            ringMesh = HealerPendantVisual.BuildDiscMesh(new[] { new Vector4(0f, cyObj * 100f, HealerPendantVisual.WrapRingR * 100f * 1.6f, 1f) }, "WrapVideoRaisedRing");
            go.AddComponent<MeshFilter>().sharedMesh = ringMesh;
            ring = go.AddComponent<MeshRenderer>();
            ring.sharedMaterial = v.RaysRenderer.sharedMaterial;
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.receiveShadows = false;
            ringMpb = new MaterialPropertyBlock();
            ringMpb.SetFloat(FadeId, 0f);
            ringMpb.SetFloat(WrapFadeId, 0f);
            ringMpb.SetFloat(LeakCoreId, 0f);
            ringMpb.SetFloat(LeakBeamId, 0f);
            ringMpb.SetFloat(GrowId, 1f);
            ringMpb.SetFloat(GainId, 1f);
            ringMpb.SetFloat(WrapCYId, cyObj);
            ringMpb.SetFloat(RingRId, HealerPendantVisual.WrapRingR);
            ringMpb.SetFloat(RingAlphaId, 1f);
            ringMpb.SetFloatArray(WrapBinsId, bins);
            ringMpb.SetFloat(WrapOnId, 0f);
            ring.SetPropertyBlock(ringMpb);
        }

        void RingWhite(bool white)
        {
            ringMpb.SetFloatArray(WrapBinsId, bins);
            ringMpb.SetFloat(WrapOnId, white ? 1f : 0f);
            ring.SetPropertyBlock(ringMpb);
        }

        // 한 번 훑기. raised면 손이 올린 원을 따라 돌고 A(고리 하얘짐)·B(고리 안내선만)를 같은 프레임에 찍는다
        IEnumerator Pass(string name, bool raised, float raise)
        {
            System.Array.Clear(bins, 0, bins.Length);
            v.SetWrap(bins, raised ? 0f : 1f);
            Vector3 ctr = raised ? RaisedCenter(raise) : OldCenter();
            Arc(ctr, 0f, out _, out _, out var n0);
            Vector3 upOff = side * v.transform.right * 0.14f + n0 * 0.06f;        // 시작: 맨 위에서 화면 오른쪽 14cm·눈 쪽 6cm (오른쪽에서 들어옴)
            Arc(ctr, 180f, out _, out _, out var n1);
            Vector3 awayOff = side * v.transform.right * 0.16f + n1 * 0.08f - v.transform.up * 0.03f;   // 끝: 오른쪽으로 치움
            int covered = 0;
            for (int f = 0; f < FTotal; f++)
            {
                float deg;
                Vector3 extra;
                if (f < FApproach) { float k = Mathf.SmoothStep(0f, 1f, f / (float)FApproach); deg = 0f; extra = Vector3.Lerp(upOff, Vector3.zero, k); }
                else if (f < FApproach + FSweep) { float k = (f - FApproach) / (float)FSweep; deg = 180f * Mathf.SmoothStep(0f, 1f, k); extra = Vector3.zero; }
                else if (f < FApproach + FSweep + FHoldLow) { deg = 180f; extra = Vector3.zero; }
                else if (f < FApproach + FSweep + FHoldLow + FAway) { float k = Mathf.SmoothStep(0f, 1f, (f - FApproach - FSweep - FHoldLow) / (float)FAway); deg = 180f; extra = Vector3.Lerp(Vector3.zero, awayOff, k); }
                else { deg = 180f; extra = awayOff; }
                if (f >= FApproach)
                    for (int k = 0; k < 9; k++)
                        if (deg >= k * 20f + 5f) bins[side > 0f ? k : 17 - k] = 1f;
                int c = 0; foreach (var b in bins) if (b > 0.5f) c++;
                if (c != covered) { covered = c; }
                HandOnRing(ctr, deg, extra);
                v.SetWrap(bins, raised ? 0f : 1f);
                yield return new WaitForEndOfFrame();
                if (raised)
                {
                    RingWhite(true);
                    Shoot($"A_{f:0000}.png");
                    RingWhite(false);
                    Shoot($"B_{f:0000}.png");
                }
                else Shoot($"now_{f:0000}.png");
                if (f == 0 || f == FApproach || f == FApproach + FSweep / 2 || f == FApproach + FSweep || f == FTotal - 1)
                    Debug.Log($"[WrapVideo] {name} 프레임 {f}: 손 각도 {deg:0}, 덮인 칸 {covered}, 광채 {v.radiance:0.00}, 빛 {(rig.healer.RightHand.IsLit ? "켜짐" : "꺼짐")}");
                yield return null;
            }
            Debug.Log($"[WrapVideo] {name} 끝: {FTotal}프레임 (다가감 0~{FApproach - 1}, 훑기 ~{FApproach + FSweep - 1}, 아래 멈춤 ~{FApproach + FSweep + FHoldLow - 1}, 치움 ~{FApproach + FSweep + FHoldLow + FAway - 1}, 멈춤 ~{FTotal - 1})");
        }

        // 두 장갑(손 모델) 지금 모양 꼭짓점 사이 최소 거리. 왼손 꼭짓점은 오른손 범위 + 6cm 안만 본다
        (float min, int close, int count) GloveGap()
        {
            var a = Verts(rig.R.model);
            var b = Verts(rig.L.model);
            if (a.Count == 0 || b.Count == 0) return (-0.01f, 0, a.Count);
            var ba = new Bounds(a[0], Vector3.zero);
            foreach (var x in a) ba.Encapsulate(x);
            ba.Expand(0.12f);
            var near = new List<Vector3>();
            foreach (var y in b) if (ba.Contains(y)) near.Add(y);
            if (near.Count == 0) return (1f, 0, a.Count);
            float best = float.MaxValue;
            int close = 0;
            foreach (var x in a)
            {
                float m = float.MaxValue;
                foreach (var y in near) { float d = (x - y).sqrMagnitude; if (d < m) m = d; }
                if (m < best) best = m;
                if (m < gapWant * gapWant) close++;
            }
            return (Mathf.Sqrt(best), close, a.Count);
        }

        static List<Vector3> Verts(GameObject model)
        {
            var list = new List<Vector3>();
            if (!model) return list;
            var mesh = new Mesh();
            var vs = new List<Vector3>();
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                Matrix4x4 m;
                if (r is SkinnedMeshRenderer smr) { smr.BakeMesh(mesh, true); mesh.GetVertices(vs); m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one); }
                else if (r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh && mf.sharedMesh.isReadable) { mf.sharedMesh.GetVertices(vs); m = r.transform.localToWorldMatrix; }
                else continue;
                foreach (var x in vs) list.Add(m.MultiplyPoint3x4(x));
            }
            Destroy(mesh);
            return list;
        }

        // 자르기용: 화면 위 자리 (픽셀, 아래가 0)
        void LogScreen(float raise)
        {
            cam.targetTexture = rt;   // 화면 자리를 1280x720 프레임 기준으로 (1회는 게임 창 크기 기준이라 프레임과 안 맞았다)
            string S(Vector3 w) { var s = cam.WorldToScreenPoint(w); return $"({s.x:0},{height - s.y:0})"; }
            var t = v.transform;
            Vector3 oc = OldCenter(), rc = RaisedCenter(raise);
            float lowY = float.MaxValue, lowX = 0f;
            foreach (var x in Verts(rig.L.model)) { var s = cam.WorldToScreenPoint(x); if (s.y < lowY) { lowY = s.y; lowX = s.x; } }
            float r = HealerPendantVisual.WrapRingR;
            cam.targetTexture = null;
            Debug.Log($"[WrapVideo] 화면(위가 0): 펜던트 원점 {S(t.position)}, 기존 원 가운데 {S(oc)} 아래 끝 {S(oc - t.up * r)}, 올린 원 가운데 {S(rc)} 위 끝 {S(rc + t.up * r)} 오른쪽 끝 {S(rc + side * t.right * r)} 왼쪽 끝 {S(rc - side * t.right * r)}, 왼손 장갑 맨 아래 ({lowX:0},{height - lowY:0})");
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
            Debug.Log($"[WrapVideo] 끝 (오류 로그 {errors})");
            Time.captureFramerate = 0;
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
            Debug.Log($"[WrapVideo] 오류 로그: {msg}");
        }

        IEnumerator Watchdog(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            Debug.Log("[WrapVideo] 시간 초과");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(2);
#endif
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= CountErrors;
            Application.runInBackground = prevRunInBackground;
            Time.captureFramerate = 0;
            if (rt) { rt.Release(); Destroy(rt); }
            if (tex) Destroy(tex);
        }
    }
}
