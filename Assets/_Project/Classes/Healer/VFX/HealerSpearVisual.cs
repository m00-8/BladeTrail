using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail.Healer
{
    // 12/7 38차 빛의 창 모양 (기획 예시: 빛으로 된 반투명 금빛 창 → "좀 더 단순화, 색은 우리 색, 머리는 더 짧고 약간 별 모양")
    // 메시를 코드로 만든다 (텍스처·모델 파일 없음):
    //  - 자루: 돌림 단면 — 뒤끝 구슬, 띠 세 개, 머리 받침
    //  - 머리: 날개 K장을 축 둘레에 고르게 붙인다. 옆에서 보면 반짝이(✦) 모양, 뒤·앞에서 보면 K갈래 별
    //    (1인칭에선 쥔 창·던진 창을 거의 뒤에서 보므로 옆모습만 별이면 안 보인다)
    //    날개 단면은 축 쪽이 두껍고 바깥 끝이 얇은 쐐기라 뒤에서 보면 갈래가 끝으로 갈수록 가늘다
    //  - 빛 번짐: 축을 따라 화면을 보는 동그란 빛 여러 장 (어느 방향에서 봐도 같음, 눈 가까이선 옅게)
    // 12/7 38차 기획에서 S4(별 4갈래)로 정함. 그 뒤 "팔에 신성력 두른 것처럼 계속 일렁여야", "날아갈 때 꼬리", "좀 더 불투명":
    //  - 빛 실(Threads, HealerSpearThreads): 팔 빛줄기와 같은 셰이더로 창 면 몇 mm 위에서 생겨 머리 쪽이 바깥으로 벗겨지며 흘러나가는 실
    //  - (1회에 넣었던 신성력 껍데기(돌림 껍데기 + 팔 빛 무늬)는 2회에 뺐다: 머리 둘레에 희뿌연 덩어리로 보여 창 모양을 가리고, 윤곽에서 0이라 바깥으로 흘러나오는 게 안 보였다)
    // 38차 2회 기획 "창은 단계에 따라 3단계는 몸체 자체가 더 크고 빛도 3단계 신성력처럼", "쨍한 노란빛에 불투 70", "일렁임이랑 광채도 너무 얇다, 흘러나온다 같은 느낌이 안 듦",
    //   "2d로 바꿔야 하나? 창 본연의 모습은 잘 보이게 하면서 빛나 보이게 하려면?":
    //  - 몸통은 3D 그대로 (✦ 별 모양은 입체라서 보이고, VR에선 두 눈이 깊이를 봐서 납작한 판은 판으로 보인다). 쨍한 노랑·덮기 0.7 (머티리얼)
    //  - 광채만 2D: 축 위의 화면을 보는 빛 판들을 크게 깔고, 무늬가 축에서 바깥으로 흘러나간다 (LightSpearHalo). 몸통보다 먼저 그려서 몸통 위를 덮지 않는다
    //  - 단계(SetStage, LightSpear.Create가 부른다): 3단계는 몸통 굵기·길이를 키운 메시를 따로 만들고(스케일 X: 광채·실 폭은 m 단위라 안 따라온다),
    //    광채를 넓고 진하게 + 안쪽을 크림 쪽으로(팔 3단계 바깥 겹처럼), 실을 많게·색 섞기(팔 3단계처럼), 꼬리를 넓게
    //  - 꼬리(Trail): 던지면(Launch) 뒤끝에서 TrailRenderer가 빛 실 띠를 남긴다. 창이 사라질 때(DetachTrail) 꼬리는 떼어 두고 다 옅어지면 지운다
    //  - 메시는 머리 모양·치수가 같으면 창끼리 같이 쓴다(창마다 새로 만들면 쌓인다). 머티리얼은 에셋(VFX/Spear)을 같이 쓰고 세기는 MaterialPropertyBlock
    //    (에셋이 비었을 때만 Shader.Find로 만든다 — 빌드에선 셰이더가 빠질 수 있으니 프리팹 PF_HealerSpear에 꼭 넣을 것)
    // 좌표: 창 앞 = +Z, 쥔 자리 = 0 (LightSpear 콜라이더와 같음: 길이 1.2m, 가운데 z 0.18 → 뒤끝 -0.42, 끝 +0.78)
    // 콜라이더는 없다 (LightSpear가 캡슐 하나로 판정)
    [DisallowMultipleComponent]
    public class HealerSpearVisual : MonoBehaviour
    {
        public enum Head { Reference, Star4, Star5 }

        [Tooltip("머리 모양: Reference = 예시 창을 줄인 납작한 날 + 앞으로 굽은 날밑, Star4 = 날개 4장(뒤에서 ✦), Star5 = 날개 5장(뒤에서 ★)")]
        public Head head = Head.Star4;
        public float length = 1.2f;
        public float center = 0.18f;
        public float shaftRadius = 0.011f;
        [Tooltip("머리(날밑 ~ 끝) 길이 (m). 예시보다 짧게")] public float headLength = 0.17f;
        [Tooltip("날개 축 쪽 반두께 (m)")] public float finThickness = 0.004f;
        public Material bodyMaterial, haloMaterial;
        [Tooltip("빛 실 (HandStreak, 큐 3900 아래). 비우면 안 그림")] public Material threadMaterial;
        [Tooltip("날아갈 때 꼬리 (HandStreak, _Billboard 0). 비우면 안 그림")] public Material trailMaterial;
        [Tooltip("꼬리 길이(초)·폭(m). 창은 맞으면 0.3초 뒤 사라지지만 꼬리는 떼어 두고 다 옅어진 뒤 지운다")] public float trailTime = 0.25f;
        public float trailWidth = 0.06f;
        [Tooltip("광채 반지름: 자루 / 머리 (m). 38차 2회 너무 얇다 → 0.028·0.06에서 키움")] public Vector2 haloRadius = new Vector2(0.07f, 0.11f);
        [Tooltip("광채 한 장 진하기: 자루 / 머리 (이웃 판 2장쯤이 겹친다)")] public Vector2 haloAlpha = new Vector2(0.24f, 0.36f);
        [Range(0f, 1f)] public float fade = 1f;

        [Header("3단계 (2단계 = 위 값 그대로)")]
        [Tooltip("몸통 배수: x 굵기(자루·날개 너비·날밑), y 길이. 쥔 자리(z 0)는 그대로라 뒤끝·창끝이 같이 늘어난다. LightSpear가 캡슐도 같은 배수로 키운다")]
        public Vector2 stage3Body = new Vector2(1.5f, 1.15f);
        [Tooltip("광채 배수: x 반지름, y 밝기 (팔 3단계 바깥 겹: 두께 3 → 4.5cm, 세기 1.8배)")] public Vector2 stage3Glow = new Vector2(1.5f, 1.6f);
        [Tooltip("광채 덮기 배수 (팔 3단계 1.6)·안쪽 크림 몫 (팔 3단계 0.7)")] public float stage3Cover = 1.4f, stage3Cream = 0.6f;
        [Tooltip("빛 실 배수: x 개수, y 굵기. 3단계는 실 색도 섞는다(팔처럼)")] public Vector2 stage3Threads = new Vector2(1.5f, 1.3f);
        [Tooltip("꼬리 폭 배수")] public float stage3Trail = 1.5f;

        int stage = 2;
        MeshRenderer bodyR, haloR;
        HealerSpearThreads threads;
        TrailRenderer trail;
        MaterialPropertyBlock mpb;
        float lastFade = -1f;
        static readonly int FadeId = Shader.PropertyToID("_Fade"), GainId = Shader.PropertyToID("_StageGain"),
                                CoverId = Shader.PropertyToID("_StageCover"), CreamId = Shader.PropertyToID("_StageCream");
        // 같은 모양 메시는 같이 쓴다 (창이 생길 때마다 새 메시가 쌓이지 않게)
        static readonly Dictionary<string, Mesh> meshCache = new Dictionary<string, Mesh>();

        bool S3 => stage >= 3;
        float Kt => S3 ? stage3Body.x : 1f;   // 굵기 배수
        float Kl => S3 ? stage3Body.y : 1f;   // 길이 배수
        float B0 => center - length * 0.5f;   // 2단계 치수 (메시는 이걸로 만들고 배수를 곱한다)
        float T0 => center + length * 0.5f;
        public float BackZ => B0 * Kl;
        public float TipZ => T0 * Kl;
        public int Stage => stage;
        /// <summary>지금 단계 몸통 배수 (x 굵기, y 길이). LightSpear가 캡슐에 곱한다</summary>
        public Vector2 BodyScale => new Vector2(Kt, Kl);

        void Awake() => Build();

        /// <summary>창 단계 (2 또는 3). 다르면 메시·실·꼬리를 다시 만든다 (LightSpear.Create가 부른다. 프리팹이 이미 켜져 있어도 됨)</summary>
        public void SetStage(int s)
        {
            if (s == stage && bodyR) return;
            stage = s;
            Build();
        }

        public void Build()
        {
            if (!bodyMaterial)
            {
                var sh = Shader.Find("BladeTrail/Healer/LightSpear");
                if (sh) bodyMaterial = new Material(sh) { name = "M_HealerSpear (runtime)" };
            }
            if (!haloMaterial)
            {
                var sh = Shader.Find("BladeTrail/Healer/LightSpearHalo");
                if (sh) haloMaterial = new Material(sh) { name = "M_HealerSpearHalo (runtime)" };
            }
            string dims = $"{length:F3}|{center:F3}|{shaftRadius:F4}|{headLength:F3}|{finThickness:F4}|{Kt:F3}|{Kl:F3}";
            var mf = GetComponent<MeshFilter>();
            if (!mf) mf = gameObject.AddComponent<MeshFilter>();
            bodyR = GetComponent<MeshRenderer>();
            if (!bodyR) bodyR = gameObject.AddComponent<MeshRenderer>();
            mf.sharedMesh = Cached($"body|{head}|{dims}", BuildBody);
            Setup(bodyR, bodyMaterial);

            var glow = S3 ? stage3Glow : Vector2.one;
            haloR = Child("Halo", Cached($"halo|{dims}|{haloRadius}|{haloAlpha}|{glow}", BuildHalo), haloMaterial);
            var oldAura = transform.Find("Aura");   // 1회 껍데기 (프리팹에 남아 있으면)
            if (oldAura) Destroy(oldAura.gameObject);

            if (threadMaterial)
            {
                var tt = transform.Find("Threads");
                if (!tt) { tt = new GameObject("Threads").transform; tt.SetParent(transform, false); }
                threads = tt.GetComponent<HealerSpearThreads>();
                if (!threads) threads = tt.gameObject.AddComponent<HealerSpearThreads>();
                threads.countScale = S3 ? stage3Threads.x : 1f;
                threads.widthScale = S3 ? stage3Threads.y : 1f;
                threads.mixColors = S3;
                threads.Build(BackZ, TipZ, headLength * Kl, shaftRadius * Kt, Kt, threadMaterial);
            }

            if (trailMaterial)
            {
                var tr = transform.Find("Trail");
                if (!tr) { tr = new GameObject("Trail").transform; tr.SetParent(transform, false); }
                tr.localPosition = new Vector3(0f, 0f, BackZ + 0.04f);
                trail = tr.GetComponent<TrailRenderer>();
                if (!trail) trail = tr.gameObject.AddComponent<TrailRenderer>();
                trail.sharedMaterial = trailMaterial;
                trail.time = trailTime;
                trail.minVertexDistance = 0.03f;
                trail.widthMultiplier = trailWidth * (S3 ? stage3Trail : 1f);
                trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.15f));
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.92f, 0.6f), 0f), new GradientColorKey(new Color(1f, 0.78f, 0.2f), 0.35f), new GradientColorKey(new Color(1f, 0.45f, 0.1f), 1f) },
                          new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });
                trail.colorGradient = g;
                trail.textureMode = LineTextureMode.Stretch;
                trail.alignment = LineAlignment.View;
                trail.numCapVertices = 0;
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.receiveShadows = false;
                trail.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                trail.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                trail.emitting = false;
                trail.Clear();
            }
            lastFade = -1f;
        }

        static Mesh Cached(string key, System.Func<Mesh> make)
        {
            if (meshCache.TryGetValue(key, out var m) && m) return m;
            m = make();
            meshCache[key] = m;
            return m;
        }

        MeshRenderer Child(string name, Mesh mesh, Material mat)
        {
            var t = transform.Find(name);
            if (!t) { t = new GameObject(name).transform; t.SetParent(transform, false); }
            var f = t.GetComponent<MeshFilter>();
            if (!f) f = t.gameObject.AddComponent<MeshFilter>();
            var r = t.GetComponent<MeshRenderer>();
            if (!r) r = t.gameObject.AddComponent<MeshRenderer>();
            f.sharedMesh = mesh;
            Setup(r, mat);
            return r;
        }

        // 던질 때 (LightSpear.Flight가 조준 보정 뒤 부른다): 꼬리 시작
        public void Launch()
        {
            if (!trail) return;
            trail.Clear();
            trail.emitting = true;
        }

        // 창이 사라질 때: 꼬리는 떼어 남겨 두고 다 옅어지면 지운다 (창은 0.3초 뒤 지워지므로)
        public void DetachTrail()
        {
            if (!trail) return;
            trail.emitting = false;
            trail.transform.SetParent(null, true);
            Destroy(trail.gameObject, trail.time + 0.1f);
            trail = null;
        }

        static void Setup(MeshRenderer r, Material m)
        {
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        void LateUpdate()
        {
            if (Mathf.Approximately(fade, lastFade)) return;
            lastFade = fade;
            mpb ??= new MaterialPropertyBlock();
            foreach (var r in new Renderer[] { bodyR, haloR, trail })
            {
                if (!r) continue;
                r.GetPropertyBlock(mpb);
                mpb.SetFloat(FadeId, fade);
                if (r == haloR)
                {
                    mpb.SetFloat(GainId, S3 ? stage3Glow.y : 1f);
                    mpb.SetFloat(CoverId, S3 ? stage3Cover : 1f);
                    mpb.SetFloat(CreamId, S3 ? stage3Cream : 0f);
                }
                r.SetPropertyBlock(mpb);
            }
            if (threads) threads.fade = fade;
        }

        // ---------- 몸통 ----------
        Mesh BuildBody()
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();
            float back = B0, headBase = T0 - headLength, rs = shaftRadius;   // 2단계 치수 (끝에서 단계 배수)

            // 자루: (z, r) 단면을 축 둘레로 돌린다. 뒤끝 구슬 → 자루 → 띠 → 머리 받침(머리 안쪽에서 닫힘)
            var prof = new List<Vector2>
            {
                new Vector2(back, 0f), new Vector2(back + 0.006f, 0.011f), new Vector2(back + 0.016f, 0.017f),
                new Vector2(back + 0.028f, 0.014f), new Vector2(back + 0.038f, rs),
            };
            foreach (float bz in new[] { back + 0.07f, headBase - 0.09f, headBase - 0.055f })
            {
                prof.Add(new Vector2(bz - 0.009f, rs));
                prof.Add(new Vector2(bz - 0.005f, rs + 0.004f));
                prof.Add(new Vector2(bz + 0.005f, rs + 0.004f));
                prof.Add(new Vector2(bz + 0.009f, rs));
            }
            prof.Add(new Vector2(headBase - 0.014f, rs));
            prof.Add(new Vector2(headBase - 0.004f, rs + 0.005f));
            prof.Add(new Vector2(headBase + 0.008f, rs + 0.002f));
            prof.Add(new Vector2(headBase + 0.03f, rs * 0.5f));
            prof.Add(new Vector2(headBase + 0.045f, 0f));
            Lathe(prof, 16, verts, norms, tris);

            // 머리 날개
            int k; float startDeg, guardR, guardZ, axisH;
            List<Vector2> outline;
            switch (head)
            {
                case Head.Reference:
                    // 납작한 날(날개 2장 = 좌우) + 날 끝쪽으로 굽은 날밑. 예시의 장식은 뺌
                    k = 2; startDeg = 0f; guardR = 0.052f; guardZ = 0.04f; axisH = finThickness * 1.2f;
                    outline = new List<Vector2>
                    {
                        new Vector2(rs, 0f), new Vector2(0.034f, 0.010f), new Vector2(guardR, guardZ),
                        new Vector2(0.030f, 0.030f), new Vector2(0.016f, 0.040f), new Vector2(0.023f, 0.085f),
                        new Vector2(0.012f, headLength * 0.8f),
                    };
                    break;
                default:
                    // 반짝이(✦) 한 갈래: 날밑 끝이 옆으로 뾰족, 날밑 끝 → 창끝은 오목하게
                    k = head == Head.Star5 ? 5 : 4; startDeg = 90f;
                    guardR = head == Head.Star5 ? 0.058f : 0.052f; guardZ = 0.034f; axisH = finThickness;
                    outline = new List<Vector2>
                    {
                        new Vector2(rs, 0f), new Vector2(0.022f, 0.016f), new Vector2(guardR, guardZ),
                        new Vector2(0.021f, 0.047f), new Vector2(0.012f, 0.075f), new Vector2(0.006f, headLength * 0.75f),
                    };
                    break;
            }
            for (int i = 0; i < k; i++)
            {
                float a = (startDeg + i * 360f / k) * Mathf.Deg2Rad;
                Fin(new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f), headBase, outline, axisH, verts, norms, tris);
            }

            // 단계 배수: 굵기(x·y) Kt, 길이(z) Kl. 노멀은 역배수로 (늘인 면의 기울기)
            if (Kt != 1f || Kl != 1f)
                for (int i = 0; i < verts.Count; i++)
                {
                    var v = verts[i]; verts[i] = new Vector3(v.x * Kt, v.y * Kt, v.z * Kl);
                    var nn = norms[i]; norms[i] = new Vector3(nn.x / Kt, nn.y / Kt, nn.z / Kl).normalized;
                }
            var m = new Mesh { name = $"LightSpear_{head}_s{stage}" };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        // (z, r) 단면을 n칸으로 돌린 면. 노멀은 단면 기울기로 (매끈)
        static void Lathe(List<Vector2> prof, int n, List<Vector3> verts, List<Vector3> norms, List<int> tris)
        {
            int v0 = verts.Count;
            for (int i = 0; i < prof.Count; i++)
            {
                var a = prof[Mathf.Max(i - 1, 0)]; var b = prof[Mathf.Min(i + 1, prof.Count - 1)];
                float dz = b.x - a.x, dr = b.y - a.y;
                var n2 = new Vector2(dz, -dr);   // (바깥, 축) 성분
                if (n2.sqrMagnitude < 1e-12f) n2 = new Vector2(0f, i == 0 ? -1f : 1f);
                n2.Normalize();
                for (int j = 0; j < n; j++)
                {
                    float t = j * Mathf.PI * 2f / n;
                    var d = new Vector3(Mathf.Cos(t), Mathf.Sin(t), 0f);
                    verts.Add(d * prof[i].y + Vector3.forward * prof[i].x);
                    norms.Add((d * n2.x + Vector3.forward * n2.y).normalized);
                }
            }
            for (int i = 0; i < prof.Count - 1; i++)
                for (int j = 0; j < n; j++)
                {
                    int a = v0 + i * n + j, b = v0 + i * n + (j + 1) % n, c = a + n, d = b + n;
                    tris.Add(a); tris.Add(b); tris.Add(c);   // 38차: 바깥이 앞면 (전엔 안쪽, 몸통은 Cull Off라 티가 안 났음)
                    tris.Add(b); tris.Add(d); tris.Add(c);
                }
        }

        // 날개 한 장: (r, z) 평면 다각형 = 축 위 머리 밑동 → 바깥 윤곽 → 창끝 → 축을 따라 다시 밑동.
        // 축 쪽 점은 날개 면 양쪽으로 두께를 주고 바깥 윤곽 점은 두께 0 → 쐐기. 면마다 평평한 노멀(보석처럼 면이 갈림)
        void Fin(Vector3 dir, float headBase, List<Vector2> outline, float axisH, List<Vector3> verts, List<Vector3> norms, List<int> tris)
        {
            var nrm = Vector3.Cross(Vector3.forward, dir).normalized;   // 날개 면의 노멀
            var poly = new List<Vector2> { new Vector2(0f, 0f) };
            poly.AddRange(outline);
            poly.Add(new Vector2(0f, headLength));
            var axisZ = new[] { 0.82f, 0.62f, 0.42f, 0.25f, 0.1f };
            foreach (float f in axisZ) poly.Add(new Vector2(0f, headLength * f));
            var h = new float[poly.Count];
            for (int i = 0; i < poly.Count; i++)
                h[i] = poly[i].x < 1e-5f ? axisH * Mathf.Pow(Mathf.Clamp01(1f - poly[i].y / headLength), 0.7f) : 0f;

            Vector3 P(int i, float s) => dir * poly[i].x + Vector3.forward * (headBase + poly[i].y) + nrm * (h[i] * s);
            var ears = EarClip(poly);
            for (int t = 0; t < ears.Count; t += 3)
            {
                int a = ears[t], b = ears[t + 1], c = ears[t + 2];
                FlatTri(P(a, 1f), P(b, 1f), P(c, 1f), verts, norms, tris);
                FlatTri(P(a, -1f), P(c, -1f), P(b, -1f), verts, norms, tris);
            }
            // 축을 따라 위·아래 면 사이 틈 막기
            int first = outline.Count + 1;   // 창끝 번호
            for (int i = first; i < poly.Count; i++)
            {
                int a = i, b = i + 1 < poly.Count ? i + 1 : 0;
                FlatTri(P(a, 1f), P(b, 1f), P(b, -1f), verts, norms, tris);
                FlatTri(P(a, 1f), P(b, -1f), P(a, -1f), verts, norms, tris);
            }
        }

        static void FlatTri(Vector3 a, Vector3 b, Vector3 c, List<Vector3> verts, List<Vector3> norms, List<int> tris)
        {
            var n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-14f) return;
            n.Normalize();
            int v = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            norms.Add(n); norms.Add(n); norms.Add(n);
            tris.Add(v); tris.Add(v + 1); tris.Add(v + 2);
        }

        // 단순 다각형 귀 자르기 (오목해도 됨, 일직선 점은 건너뛰고 끝에 남으면 뺀다)
        static List<int> EarClip(List<Vector2> p)
        {
            var idx = new List<int>();
            for (int i = 0; i < p.Count; i++) idx.Add(i);
            var tris = new List<int>();
            float area = 0f;
            for (int i = 0; i < p.Count; i++) { var a = p[i]; var b = p[(i + 1) % p.Count]; area += a.x * b.y - b.x * a.y; }
            float sg = area >= 0f ? 1f : -1f;
            int guard = 0;
            while (idx.Count > 3 && guard++ < 2000)
            {
                bool cut = false;
                for (int i = 0; i < idx.Count && !cut; i++)
                {
                    int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                    Vector2 a = p[ia], b = p[ib], c = p[ic];
                    float cr = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                    if (cr * sg <= 1e-12f) continue;
                    bool inside = false;
                    foreach (int j in idx)
                    {
                        if (j == ia || j == ib || j == ic) continue;
                        if (InTri(p[j], a, b, c, sg)) { inside = true; break; }
                    }
                    if (inside) continue;
                    tris.Add(ia); tris.Add(ib); tris.Add(ic);
                    idx.RemoveAt(i);
                    cut = true;
                }
                if (!cut)
                {
                    // 남은 게 일직선 점뿐이면 하나 빼고 다시
                    int drop = -1;
                    for (int i = 0; i < idx.Count; i++)
                    {
                        Vector2 a = p[idx[(i + idx.Count - 1) % idx.Count]], b = p[idx[i]], c = p[idx[(i + 1) % idx.Count]];
                        if (Mathf.Abs((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x)) <= 1e-12f) { drop = i; break; }
                    }
                    if (drop < 0) break;
                    idx.RemoveAt(drop);
                }
            }
            if (idx.Count == 3) { tris.Add(idx[0]); tris.Add(idx[1]); tris.Add(idx[2]); }
            return tris;
        }

        static bool InTri(Vector2 q, Vector2 a, Vector2 b, Vector2 c, float sg)
        {
            float c1 = ((b.x - a.x) * (q.y - a.y) - (b.y - a.y) * (q.x - a.x)) * sg;
            float c2 = ((c.x - b.x) * (q.y - b.y) - (c.y - b.y) * (q.x - b.x)) * sg;
            float c3 = ((a.x - c.x) * (q.y - c.y) - (a.y - c.y) * (q.x - c.x)) * sg;
            return c1 > 1e-12f && c2 > 1e-12f && c3 > 1e-12f;
        }

        // ---------- 광채 (2D) ----------
        // 축 위 점마다 사각형 한 장(정점 4개가 같은 자리, uv로 꼭짓점 표시). 셰이더가 화면을 보게 펼친다. 3단계는 반지름 × stage3Glow.x, 자리 z × 길이 배수
        Mesh BuildHalo()
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector4>();
            var tris = new List<int>();
            float back = B0 - 0.01f, tip = T0 + 0.02f, headBase = T0 - headLength;
            float gr = S3 ? stage3Glow.x : 1f;
            float step = haloRadius.x * 0.9f;
            int n = Mathf.Max(2, Mathf.CeilToInt((tip - back) / step));
            for (int i = 0; i <= n; i++)
            {
                float z = Mathf.Lerp(back, tip, i / (float)n);
                // 머리 둘레는 크고 진하게, 양 끝은 옅게
                float hw = Mathf.Exp(-Mathf.Pow((z - (headBase + 0.03f)) / 0.06f, 2f));
                float rad = Mathf.Lerp(haloRadius.x, haloRadius.y, hw) * gr;
                float al = Mathf.Lerp(haloAlpha.x, haloAlpha.y, hw);
                float endFade = Mathf.Clamp01((z - back) / 0.06f) * Mathf.Clamp01((tip - z) / 0.04f);
                al *= endFade;
                int v = verts.Count;
                for (int c = 0; c < 4; c++)
                {
                    verts.Add(new Vector3(0f, 0f, z * Kl));
                    uvs.Add(new Vector4(c == 0 || c == 3 ? -1f : 1f, c < 2 ? -1f : 1f, rad, al));
                }
                tris.Add(v); tris.Add(v + 2); tris.Add(v + 1);
                tris.Add(v); tris.Add(v + 3); tris.Add(v + 2);
            }
            var m = new Mesh { name = $"LightSpearHalo_s{stage}" };
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            // 정점이 다 축 위라 경계를 반지름만큼 키워 둔다 (안 그러면 화면 끝에서 잘려 사라짐)
            float pad = haloRadius.y * gr * 2f + 0.05f;
            m.bounds = new Bounds(new Vector3(0f, 0f, (back + tip) * 0.5f * Kl), new Vector3(pad, pad, (tip - back) * Kl + pad));
            return m;
        }
    }
}
