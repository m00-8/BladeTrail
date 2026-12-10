using UnityEngine;

namespace BladeTrail.Healer
{
    // 성호 긋기: 주손 빛손으로 이마 → 가슴 → 왼어깨 → 오른어깨 (가톨릭 성호 순서).
    // 기준점은 머리 위치 + 머리 좌우 회전(yaw)만 따라가서, 키가 달라도 고개를 숙여도 그대로 맞는다.
    // 다 그으면 빛을 소모하고 펜던트가 기도 충전(5초) 상태가 된다.
    public class SignOfCross : MonoBehaviour
    {
        public HealerController healer;

        int index;
        float lastTime;

        HealerConfig Cfg => healer ? healer.cfg : null;

        // 지금까지 그은 점 수 (0 = 시작 전). 셀프 테스트용
        public int Progress => index;

        void Update()
        {
            var cfg = Cfg;
            if (!cfg || !healer.Head || !healer.Pendant) return;
            var hand = healer.DominantHand;
            // 12/9 궁: 반 감싸기가 시작되면(Wrapping 이상) 진행 중인 성호는 처음으로, 궁 동안 성호 판정 끔 (12/10 묶는 동안은 됨)
            if (healer.Ult && healer.Ult.Busy)
            {
                if (index > 0) ResetCross();
                if (hand) hand.SuppressSpear = false;
                return;
            }
            if (!hand || !hand.IsLit || hand.Stage < cfg.crossMinStage || healer.HealOnCooldown || healer.Pendant.PrayerCharged)
            {
                if (index > 0) ResetCross();
                if (hand) hand.SuppressSpear = false;
                return;
            }
            if (index > 0 && Time.time - lastTime > cfg.crossStepTimeout * cfg.crossTimeoutMul) ResetCross();
            // 이마→가슴은 '천천히 곧게 내리기'와 같은 동작이라, 성호를 긋는 동안은 창 판정을 끈다
            hand.SuppressSpear = index > 0;

            Vector3 p = hand.AttachPoint.position;
            int count = Mathf.Min(cfg.crossPoints.Length, cfg.crossRadii.Length);
            // 12/10 "판정 좋게": 다음 차례 점을 먼저 본다 (반지름을 키워 점끼리 겹쳐도 차례 점이 이긴다). 이미 지난 점은 무시
            if (index < count && Near(p, index, cfg))
            {
                index++;
                lastTime = Time.time;
                HealerHaptics.Pulse(hand, 0.25f, 0.04f);
                HealerAudio.Play($"SFX_CrossStep{index}", p, 0.6f);   // 점마다 음을 높인 클립 4개
                if (index == count) Complete(hand);
            }
            else if (cfg.crossStrictOrder)
            {
                for (int i = index + 1; i < count; i++)
                    if (Near(p, i, cfg)) { ResetCross(); break; }   // 순서를 건너뜀
            }
        }

        // 손이 i번 점에 닿았나. 점보다 앞쪽(몸에서 먼 쪽)은 crossDepthSlack만큼 봐준다
        bool Near(Vector3 p, int i, HealerConfig cfg)
        {
            Vector3 d = Quaternion.Inverse(HeadYaw()) * (p - PointWorld(i));
            if (d.z > 0f) d.z = Mathf.Max(0f, d.z - cfg.crossDepthSlack);
            return d.magnitude <= cfg.crossRadii[i] * cfg.crossRadiusMul;
        }

        Quaternion HeadYaw()
        {
            var head = healer.Head;
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(head.up, Vector3.up);
            return Quaternion.LookRotation(fwd.normalized, Vector3.up);
        }

        public Vector3 PointWorld(int i)
        {
            Vector3 o = Cfg.crossPoints[i];
            if (o.y < 0f) o.y += Cfg.crossLowerRaise;
            return healer.Head.position + Vector3.up * o.y + HeadYaw() * new Vector3(o.x, 0f, o.z);
        }

        void Complete(HandLight hand)
        {
            var cfg = Cfg;
            hand.Consume();
            healer.Pendant.SetPrayerCharged(cfg.prayerWindow);
            HealerHaptics.Pulse(hand, 0.6f, 0.12f);
            HealerAudio.Play("SFX_CrossComplete", hand.AttachPoint.position);
            ResetCross();
        }

        void ResetCross() { index = 0; }

        // ---------- 12/10 성호 자리 옅은 빛 점 ----------
        // 빛손으로 성호를 그을 수 있을 때만 네 점 자리에 옅게 뜬다. 다음에 그을 점이 조금 더 밝고, 이미 그은 점은 꺼진다
        Transform[] hints;
        Material[] hintMats;
        float[] hintNow;
        static Texture2D hintDot;
        static Mesh hintQuad;

        void LateUpdate()
        {
            var cfg = Cfg;
            if (!cfg || !healer.Head || !healer.Pendant) return;
            var hand = healer.DominantHand;
            bool on = cfg.crossHint && hand && hand.IsLit && hand.Stage >= cfg.crossMinStage && !healer.HealOnCooldown
                      && !healer.Pendant.PrayerCharged && !(healer.Ult && healer.Ult.Busy);
            if (hints == null && (!on || !BuildHints())) return;
            Vector3 eye = healer.Head.position;
            Vector3 ahead = HeadYaw() * Vector3.forward * cfg.crossHintAhead;
            float k = 1f - Mathf.Exp(-8f * Time.deltaTime);
            for (int i = 0; i < hints.Length; i++)
            {
                float target = !on || i < index ? 0f : i == index ? cfg.crossHintAlpha * cfg.crossHintNext : cfg.crossHintAlpha;
                hintNow[i] = Mathf.Lerp(hintNow[i], target, k);
                bool show = hintNow[i] > 0.004f;
                if (hints[i].gameObject.activeSelf != show) hints[i].gameObject.SetActive(show);
                if (!show) continue;
                Vector3 p = PointWorld(i) + ahead;
                hints[i].SetPositionAndRotation(p, Quaternion.LookRotation(p - eye));
                hints[i].localScale = Vector3.one * cfg.crossHintSize * (i == index ? 1.25f : 1f);
                float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 2.2f + i * 1.3f);
                hintMats[i].SetColor("_TintColor", new Color(1f, 0.86f, 0.5f, Mathf.Clamp01(hintNow[i] * pulse)));
            }
        }

        bool BuildHints()
        {
            var src = healer.trailMaterial;   // 가산 혼합 파티클 머티리얼 (PF_Healer에 들어 있어 빌드에도 셰이더가 있다)
            if (!src || !src.HasProperty("_TintColor")) return false;
            if (!hintDot)
            {
                const int n = 64;
                hintDot = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "CrossHintDot" };
                var px = new Color[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float r = new Vector2(x - (n - 1) * 0.5f, y - (n - 1) * 0.5f).magnitude / (n * 0.5f);
                        float a = Mathf.Clamp01(1f - r);
                        px[y * n + x] = new Color(1f, 1f, 1f, a * a);
                    }
                hintDot.SetPixels(px);
                hintDot.Apply();
            }
            if (!hintQuad)
            {
                hintQuad = new Mesh { name = "CrossHintQuad" };
                hintQuad.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f) };
                hintQuad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
                hintQuad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
                hintQuad.RecalculateBounds();
            }
            int count = Mathf.Min(Cfg.crossPoints.Length, Cfg.crossRadii.Length);
            hints = new Transform[count];
            hintMats = new Material[count];
            hintNow = new float[count];
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("CrossHint" + i);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = hintQuad;
                var mr = go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                hintMats[i] = new Material(src) { name = "CrossHint", mainTexture = hintDot };
                hintMats[i].SetColor("_TintColor", Color.clear);
                mr.sharedMaterial = hintMats[i];
                go.SetActive(false);
                hints[i] = go.transform;
            }
            return true;
        }

        void OnDestroy()
        {
            if (hintMats != null) foreach (var m in hintMats) if (m) Destroy(m);
        }

        void OnDrawGizmosSelected()
        {
            if (!healer || !healer.Head || !Cfg) return;
            int count = Mathf.Min(Cfg.crossPoints.Length, Cfg.crossRadii.Length);
            for (int i = 0; i < count; i++)
            {
                Gizmos.color = i < index ? Color.yellow : Color.white;
                Gizmos.DrawWireSphere(PointWorld(i), Cfg.crossRadii[i] * Cfg.crossRadiusMul);
            }
        }
    }
}
