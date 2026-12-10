using System.Collections;
using System.IO;
using UnityEngine;

namespace BladeTrail.Healer.Dev
{
    // 명령줄에 -healerGripLook <폴더> 가 있을 때만 붙는다 (12/10 본게임 장갑에서 창·펜던트 쥐는 방향).
    // HealerDevRig.SetTeamGlove 세 가지(0 테스트 씬 그대로 · 1 본게임 장갑, 고치기 전 · 2 본게임 장갑 + 쥐는 자세가 장갑을 따라감)마다
    // 펜던트를 왼손에, 창을 오른손에 쥐고 1인칭(_fp) · 옆(_side) · 앞(_front) 사진을 찍는다: m{0,1,2}_pendant_* , m{0,1,2}_spear_*
    [DefaultExecutionOrder(10000)]
    public class HealerGripLookCapture : MonoBehaviour
    {
        public HealerDevRig rig;
        public int width = 960, height = 720;

        string outDir;
        int errors;
        RenderTexture rt;
        Texture2D tex;
        Camera extra;

        IEnumerator Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            int ai = System.Array.IndexOf(args, "-healerGripLook");
            outDir = ai >= 0 && ai + 1 < args.Length && !args[ai + 1].StartsWith("-")
                ? args[ai + 1] : Path.Combine(Application.temporaryCachePath, "griplook");
            Directory.CreateDirectory(outDir);
            Application.logMessageReceived += CountErrors;
            Application.runInBackground = true;
            rt = new RenderTexture(width, height, 24);
            tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            StartCoroutine(Watchdog(240f));

            while (!rig.healer || !rig.healer.Ready) yield return null;
            var loader = FindAnyObjectByType<HealerDevMapLoader>();
            if (loader) while (!loader.Ready) yield return null;
            yield return new WaitForSeconds(0.5f);

            extra = new GameObject("GripLook cam").AddComponent<Camera>();
            extra.CopyFrom(rig.head);
            extra.enabled = false;
            extra.fieldOfView = 40f;

            for (int mode = 0; mode < 3; mode++)
            {
                rig.ResetAll();
                rig.SetTeamGlove(mode);
                yield return new WaitForSeconds(0.3f);
                yield return PendantShot($"m{mode}_pendant");
                yield return SpearShot($"m{mode}_spear");
            }
            rig.SetTeamGlove(0);
            yield return CrossHintShot();
            Finish();
        }

        IEnumerator PendantShot(string name)
        {
            var p = rig.healer.Pendant;
            var h = rig.L;
            rig.ResetAll();
            rig.SetPitch(55f);
            yield return new WaitForSeconds(0.15f);
            yield return rig.Move(h, rig.ToBody(p.transform.position), 0.25f);
            yield return null;
            h.gripToggle = true;
            for (int i = 0; i < 4; i++) yield return null;
            Quaternion r0 = h.rot, r1 = rig.HoldRot(h);
            rig.SetPitch(15f);
            yield return rig.Move(h, new Vector3(-0.06f, -0.12f, 0.36f), 0.5f, k => h.rot = Quaternion.Slerp(r0, r1, k));
            yield return new WaitForSeconds(0.2f);
            Debug.Log($"[GripLook] {name}: 쥔 손 {p.HandCount}, 펜던트 위쪽 - 장갑 엄지 방향 각도 {Vector3.Angle(p.transform.up, Thumb(h, false)):0}도");
            Shots(name, h);
            h.gripToggle = false;
            for (int i = 0; i < 3; i++) yield return null;
            yield return rig.Move(h, h.rest, 0.3f, k => h.rot = Quaternion.Slerp(r1, Quaternion.identity, k));
            yield return new WaitForSeconds(rig.healer.cfg.pendantReturnTime + 0.3f);
        }

        IEnumerator SpearShot(string name)
        {
            var h = rig.R;
            rig.ResetAll();
            rig.SetPitch(15f);
            yield return rig.SpearDraw();
            yield return rig.Move(h, new Vector3(0.12f, -0.14f, 0.42f), 0.4f);
            yield return new WaitForSeconds(0.2f);
            var spear = h.ix.hasSelection ? h.ix.firstInteractableSelected as LightSpear : null;
            Debug.Log($"[GripLook] {name}: 창 쥠 {(rig.HoldingSpear(h) ? "O" : "X")}" + (spear ? $", 창끝 - 장갑 엄지 방향 각도 {Vector3.Angle(spear.transform.forward, Thumb(h, true)):0}도" : ""));
            Shots(name, h);
            h.gripToggle = false;
            for (int i = 0; i < 3; i++) yield return null;
            yield return rig.Move(h, h.rest, 0.3f);
            yield return new WaitForSeconds(1.2f);
        }

        // 빛손을 켜고 성호 자리 빛 점을 1인칭으로 (정면 · 내려다봄)
        IEnumerator CrossHintShot()
        {
            var h = rig.R;
            rig.ResetAll();
            rig.SetPitch(0f);
            yield return rig.Move(h, new Vector3(0.28f, -0.3f, 0.35f), 0.2f);
            h.gripToggle = true;
            yield return new WaitForSeconds(rig.healer.cfg.stage1 + 0.8f);
            int shown = 0;
            foreach (var t in rig.healer.GetComponentsInChildren<Transform>(false)) if (t.name.StartsWith("CrossHint")) shown++;
            Debug.Log($"[GripLook] cross_hint: 빛손 {(rig.healer.RightHand.IsLit ? "O" : "X")}, 보이는 빛 점 {shown}개");
            Shoot(rig.head, "cross_hint_fp.png");
            rig.SetPitch(40f);
            yield return new WaitForSeconds(0.2f);
            Shoot(rig.head, "cross_hint_down.png");
            extra.fieldOfView = 50f;
            var yaw = Quaternion.Euler(0f, rig.head.transform.eulerAngles.y, 0f);
            Vector3 at = rig.head.transform.position + Vector3.down * 0.15f;
            extra.transform.position = at + yaw * new Vector3(0.5f, 0.05f, 0.9f);
            extra.transform.rotation = Quaternion.LookRotation(at - extra.transform.position);
            Shoot(extra, "cross_hint_front.png");
            h.gripToggle = false;
            rig.SetPitch(15f);
            yield return new WaitForSeconds(0.3f);
        }

        // 보이는 장갑의 엄지 방향 (손 모델 좌표: 오른손 -X, 왼손 +X)
        Vector3 Thumb(HealerDevRig.Hand h, bool right)
        {
            var t = h.model ? h.model.transform : h.ix.transform;
            return t.rotation * (right ? Vector3.left : Vector3.right);
        }

        void Shots(string name, HealerDevRig.Hand h)
        {
            Vector3 at = h.ix.transform.position;
            Shoot(rig.head, name + "_fp.png");
            var yaw = Quaternion.Euler(0f, rig.head.transform.eulerAngles.y, 0f);
            extra.transform.position = at + yaw * new Vector3(0.75f, 0.1f, 0f);
            extra.transform.rotation = Quaternion.LookRotation(at - extra.transform.position);
            Shoot(extra, name + "_side.png");
            extra.transform.position = at + yaw * new Vector3(0f, 0.1f, 0.75f);
            extra.transform.rotation = Quaternion.LookRotation(at - extra.transform.position);
            Shoot(extra, name + "_front.png");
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
            Debug.Log($"[GripLook] 끝 (오류 로그 {errors})");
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
            Debug.Log($"[GripLook] 오류 로그: {msg}");
        }

        IEnumerator Watchdog(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            Debug.Log("[GripLook] 시간 초과");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(2);
#endif
        }
    }
}
