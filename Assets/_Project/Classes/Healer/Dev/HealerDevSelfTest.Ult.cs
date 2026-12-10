using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail.Healer.Dev
{
    // 궁 "천상의 문" 셀프 테스트 (설계 ULT_Healer.md, 계획 ULT_Healer_Plan.md). 명령줄 -healerUltOnly면 궁 시험만 돈다.
    // 매번 처음부터 준비하면 오래 걸려서 흐름 몇 개(B 실패들, A 본 흐름, C 좌우 반대 …)에 이어서 확인한다.
    public partial class HealerDevSelfTest
    {
        static bool UltOnly => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-healerUltOnly") >= 0;

        static float Sum(IReadOnlyList<float> a)
        {
            float s = 0f;
            if (a != null) foreach (var x in a) s += x;
            return s;
        }

        static Vector3 Flat(Vector3 v) => Vector3.ProjectOnPlane(v, Vector3.up);

        // 빈 씬 허수아비 자리·켜짐을 바꿨다 되돌린다 (궁 문 자리 시험)
        readonly List<(HealerTestDummy d, Vector3 pos, bool on)> dummySaved = new();
        void SaveDummies()
        {
            dummySaved.Clear();
            foreach (var d in FindObjectsByType<HealerTestDummy>(FindObjectsSortMode.None)) dummySaved.Add((d, d.transform.position, d.gameObject.activeSelf));
        }
        void RestoreDummies()
        {
            foreach (var (d, pos, on) in dummySaved) if (d) { d.transform.position = pos; d.gameObject.SetActive(on); }
            dummySaved.Clear();
            Physics.SyncTransforms();
        }
        static bool EmptyScene => !FindAnyObjectByType<HealerDevMapLoader>();

        static float LeafAngle(Rigidbody leaf)
        {
            var j = leaf ? leaf.GetComponent<HingeJoint>() : null;
            return j ? Mathf.Abs(j.angle) : -1f;
        }
        // 성문 문짝 그림 (UltGateArt 메시를 쓰는 렌더러)
        static List<Renderer> UltDoorArt(UltGate g, UltGateArt art)
        {
            var list = new List<Renderer>();
            if (!g || !art) return list;
            foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh && (mf.sharedMesh == art.leftLeaf || mf.sharedMesh == art.rightLeaf))
                {
                    var r = mf.GetComponent<Renderer>();
                    if (r) list.Add(r);
                }
            return list;
        }

        // 문짝 그림 전체 상자 (문 아래 변 기준 높이: 가운데, 크기)
        static Vector2 UltDoorArtMidSize(UltGate g, UltGateArt art)
        {
            var l = UltDoorArt(g, art);
            if (l.Count == 0) return new Vector2(float.NaN, float.NaN);
            Bounds b = l[0].bounds;
            foreach (var r in l) b.Encapsulate(r.bounds);
            return new Vector2(b.center.y - g.BottomCenter.y, b.size.y);
        }

        // 제자리 문 그림 꼭대기 높이(아래 변 기준, m): 문틀 그림이 있으면 문틀 꼭대기, 없으면 문 높이
        static float UltGateVisualTop(UltGate g, HealerConfig cfg)
        {
            var art = UltGateArt.Load();
            if (art && art.HasFrame)
            {
                var fm = art.frame.bounds;
                return 0.5f * cfg.ultGateWidth * art.frameOuter / Mathf.Max(0.5f * fm.size.x, 1e-4f) * fm.max.y;
            }
            return cfg.ultGateHeight;
        }

        // 12/10 천상의 문 A안: 문틀 그림 렌더러 (UltGateArt.frame 메시)
        static Renderer UltFrameArt(UltGate g, UltGateArt art)
        {
            if (!g || !art || !art.frame) return null;
            foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh == art.frame) return mf.GetComponent<Renderer>();
            return null;
        }

        // 렌더러 메시 상자를 문 로컬로 (문이 돌아 있어 월드 상자로는 앞뒤를 못 잰다)
        static Bounds UltLocalBounds(Transform root, Renderer r)
        {
            var mb = r.GetComponent<MeshFilter>().sharedMesh.bounds;
            var b = new Bounds(root.InverseTransformPoint(r.transform.TransformPoint(mb.min)), Vector3.zero);
            for (int ci = 0; ci < 8; ci++)
                b.Encapsulate(root.InverseTransformPoint(r.transform.TransformPoint(mb.center + Vector3.Scale(mb.extents, new Vector3((ci & 1) == 0 ? -1f : 1f, (ci & 2) == 0 ? -1f : 1f, (ci & 4) == 0 ? -1f : 1f)))));
            return b;
        }

        // 12/10 문이 땅에서 솟는 동안: (문 생긴 뒤 시각, 그림 높이 차이) 기록. 시험이 늦게 와도 되게 [지켜본 첫 시각, 솟는 끝] 두 반을 견준다
        //   (점점 느려지는 2차 곡선이면 앞 반이 뒤 반의 3배, 시작 시각과 상관없음). 가장 높은 값 = 제자리 넘었다 내려앉은 만큼
        readonly List<Vector2> ultRiseSamples = new List<Vector2>();
        float ultRiseMax;
        IEnumerator UltWatchRise(UltGate g, float bornAt, float T)
        {
            ultRiseSamples.Clear();
            ultRiseMax = float.MinValue;
            while (g && Time.time - bornAt <= T + 0.1f)
            {
                ultRiseSamples.Add(new Vector2(Time.time - bornAt, g.LookDrop));
                ultRiseMax = Mathf.Max(ultRiseMax, g.LookDrop);
                yield return null;
            }
        }

        // 기록에서 시각 t의 값 (앞뒤 기록 사이 직선)
        float UltRiseAt(float t)
        {
            var s = ultRiseSamples;
            if (s.Count == 0) return float.NaN;
            if (t <= s[0].x) return s[0].y;
            for (int i = 1; i < s.Count; i++)
                if (s[i].x >= t) return Mathf.Lerp(s[i - 1].y, s[i].y, (t - s[i - 1].x) / Mathf.Max(1e-5f, s[i].x - s[i - 1].x));
            return s[s.Count - 1].y;
        }

        float ultPulseMax;
        IEnumerator UltWatchPulse(UltChains c, float seconds)
        {
            for (float t = 0f; t < seconds && c; t += Time.deltaTime)
            {
                if (!c.Taut) ultPulseMax = Mathf.Max(ultPulseMax, c.Pulse);
                yield return null;
            }
        }

        // 사슬 긴 구간(손등 쪽으로 빠진 점 → 문)이 그 두 점을 이은 줄에서 가장 멀리 처진 거리, 그리고 그 길이·기울기의 cos
        static float UltSag(UltChains c, int i, out float len, out float cosSlope)
        {
            var sec = new List<Vector3>();
            c.GetLongSection(i, sec);
            len = 0f; cosSlope = 1f;
            if (sec.Count < 3) return float.NaN;
            Vector3 a = sec[0], b = sec[sec.Count - 1], d = b - a;
            len = d.magnitude;
            if (len < 1e-4f) return float.NaN;
            cosSlope = Vector3.ProjectOnPlane(d, Vector3.up).magnitude / len;
            float best = 0f;
            foreach (var q in sec) best = Mathf.Max(best, Vector3.Cross(d / len, q - a).magnitude);
            return best;
        }

        // 손 모델을 구워 점 목록과의 최소 거리 (손 모델 없으면 NaN)
        static float UltMinDistToModel(GameObject model, List<Vector3> pts)
        {
            if (!model || pts.Count == 0) return float.NaN;
            float best = float.MaxValue;
            var mesh = new Mesh();
            var verts = new List<Vector3>();
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                smr.BakeMesh(mesh, true);
                mesh.GetVertices(verts);
                var m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                foreach (var v in verts)
                {
                    Vector3 w = m.MultiplyPoint3x4(v);
                    foreach (var q in pts) best = Mathf.Min(best, (w - q).sqrMagnitude);
                }
            }
            Object.Destroy(mesh);
            return best == float.MaxValue ? float.NaN : Mathf.Sqrt(best);
        }

        // 점 목록 끝(손 쪽)에서 길 따라 dist만큼 들어간 점
        static Vector3 UltPointFromEnd(List<Vector3> pts, float dist)
        {
            if (pts.Count == 0) return Vector3.zero;
            float left = dist;
            for (int k = pts.Count - 1; k > 0; k--)
            {
                float seg = Vector3.Distance(pts[k], pts[k - 1]);
                if (seg >= left && seg > 1e-6f) return Vector3.Lerp(pts[k], pts[k - 1], left / seg);
                left -= seg;
            }
            return pts[0];
        }

        // 12/10 기획 사슬 14개 = 문짝마다 문양 7자리 (천상의 문 그림이 있으면). 그림이 없으면 설정 가닥 수
        static int UltExpectedStrands(HealerConfig cfg)
        {
            var a = UltGateArt.Load();
            return a && a.HasFrame ? (a.leftLeafOrnaments != null ? a.leftLeafOrnaments.Length : 0) + (a.rightLeafOrnaments != null ? a.rightLeafOrnaments.Length : 0) : cfg.ultChainCount;
        }

        // 빠진 점에서 len m(긴 구간보다 길면 붙은 자리까지)까지 가닥마다 화면 꺾은선(3m 안 5cm, 그 뒤 25cm 간격)을 그려 서로 만나는 가닥 쌍 수 (pairs = " (3-4 …)")
        // tol(m): 만난 자리 앞뒤 양쪽에서 두 가닥이 이보다 벌어져야 X자로 친다 (UltRealCross). 0이면 가운데 선이 스치기만 해도 친다
        static int UltScreenCrossings(Transform head, UltChains c, float len, float tol, out string pairs)
        {
            var lines = new List<List<Vector2>>();
            var depths = new List<List<float>>();
            var dists = new List<List<float>>();
            var sec = new List<Vector3>();
            for (int si = 0; si < c.StrandCount; si++)
            {
                c.GetLongSection(si, sec);
                float total = 0f;
                for (int k = 1; k < sec.Count; k++) total += Vector3.Distance(sec[k], sec[k - 1]);
                float end = Mathf.Min(len, total);
                var l = new List<Vector2>();
                var ld = new List<float>();
                var lz = new List<float>();
                for (float d = 0f; d <= end + 1e-4f; d += d < 3f ? 0.05f : 0.25f)
                {
                    Vector3 w = UltPointFromEnd(sec, d);
                    l.Add(UltScreen(head, w));
                    lz.Add(Mathf.Max(0.01f, Vector3.Dot(w - head.position, head.forward)));
                    ld.Add(d);
                }
                lines.Add(l);
                depths.Add(lz);
                dists.Add(ld);
            }
            int n = 0;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < lines.Count; i++)
                for (int j = i + 1; j < lines.Count; j++)
                    if (UltRealCross(lines[i], depths[i], lines[j], depths[j], tol, out int ia, out int ib))
                    {
                        n++;
                        // 진단: 만난 곳이 빠진 점에서 몇 m (i 가닥 / j 가닥)와 화면 좌표
                        sb.Append($" {i}-{j}@{dists[i][ia]:0.0}/{dists[j][ib]:0.0}m({lines[i][ia].x:0.000},{lines[i][ia].y:0.000})");
                    }
            pairs = n > 0 ? $" ({sb.ToString().Trim()})" : "";
            return n;
        }

        // 사슬은 굵기가 있어서 가운데 선이 고리 반 폭 안에서 스치는 건 한 다발로 겹쳐 보일 뿐 X자가 아니다(12/10 최종 리뷰: 팀 맵 9-11).
        // 만난 자리들로 두 선을 구간으로 나누고, 구간마다 벌어진 정도 = min(a 쪽 점이 선 b에서 가장 먼 거리, b 쪽 점이 선 a에서 가장 먼 거리)(그 점 깊이로 m).
        // tol보다 벌어진 구간만 남겨, 이웃한 둘에서 a가 선 b의 서로 반대쪽이면 진짜 엇갈림. 만난 횟수(홀짝)로 가르면 꺾이는 점에서 만날 때 한 번이 네 번으로 세어져 틀린다
        static bool UltRealCross(List<Vector2> a, List<float> az, List<Vector2> b, List<float> bz, float tol, out int ia, out int ib)
        {
            var hits = new List<(int i, int j)>();
            for (int i = 1; i < a.Count; i++)
                for (int j = 1; j < b.Count; j++)
                    if (UltSegCross(a[i - 1], a[i], b[j - 1], b[j])) hits.Add((i, j));
            ia = ib = 0;
            if (hits.Count == 0) return false;
            if (tol <= 0f) { ia = hits[0].i; ib = hits[0].j; return true; }
            float keptSide = 0f;
            for (int k = 0; k <= hits.Count; k++)
            {
                int a0 = k == 0 ? 0 : hits[k - 1].i, a1 = k == hits.Count ? a.Count : hits[k].i;
                int j0 = k == 0 ? 0 : hits[k - 1].j, j1 = k == hits.Count ? b.Count : hits[k].j;
                float apart = Mathf.Min(UltMaxOff(a, az, a0, a1, b, out float side), UltMaxOff(b, bz, Mathf.Min(j0, j1), Mathf.Max(j0, j1), a, out _));
                if (apart <= tol) continue;
                if (keptSide * side < 0f) { ia = hits[k - 1].i; ib = hits[k - 1].j; return true; }
                keptSide = side;
            }
            return false;
        }

        // p[from..to) 가운데 선에서 가장 먼 점의 거리(m). side = 그 점이 선 진행 방향의 왼쪽(+1)·오른쪽(-1)
        static float UltMaxOff(List<Vector2> p, List<float> z, int from, int to, List<Vector2> line, out float side)
        {
            float worst = 0f;
            side = 0f;
            for (int i = from; i < to; i++)
            {
                float best = float.MaxValue, bestSide = 0f;
                for (int k = 1; k < line.Count; k++)
                {
                    Vector2 s = line[k] - line[k - 1];
                    float t = s.sqrMagnitude > 1e-14f ? Mathf.Clamp01(Vector2.Dot(p[i] - line[k - 1], s) / s.sqrMagnitude) : 0f;
                    float d = (p[i] - line[k - 1] - s * t).magnitude;
                    if (d < best) { best = d; bestSide = Mathf.Sign(UltCross2(s, p[i] - line[k - 1])); }
                }
                if (best < float.MaxValue && best * z[i] > worst) { worst = best * z[i]; side = bestSide; }
            }
            return worst;
        }

        const float UltCrossTol = 0.0075f;   // 손목 고리(2.5cm) 반 폭 = 가장 가는 고리. 멀수록 고리가 커서 이 값이 제일 엄하다

        // 엇갈림 판정만 (깊이 1m에 선을 지어 넣는다)
        void UltCrossJudgeChecks()
        {
            bool X(params float[] xs)
            {
                var a = new List<Vector2>(); var b = new List<Vector2>(); var z = new List<float>();
                int n = (xs.Length - 1) * 10;
                for (int i = 0; i <= n; i++)
                {
                    float f = i / 10f;
                    int k = Mathf.Min((int)f, xs.Length - 2);
                    a.Add(new Vector2(0f, i * 0.05f));
                    b.Add(new Vector2(Mathf.Lerp(xs[k], xs[k + 1], f - k), i * 0.05f));
                    z.Add(1f);
                }
                return UltRealCross(a, z, b, z, UltCrossTol, out _, out _);
            }
            bool swap = X(-0.05f, 0.05f), wiggle = X(-0.05f, 0.003f, -0.003f, 0.05f);
            bool far = X(-0.05f, 0.003f), near = X(0.003f, -0.05f), there = X(-0.05f, 0.003f, -0.05f), apart = X(-0.05f, -0.02f);
            Check(swap && wiggle && !far && !near && !there && !apart,
                  $"판정: 가닥 엇갈림 — 5cm씩 자리를 바꾸면 침({swap}), 스치다 바뀌어도 침({wiggle}), 한쪽이 3mm만 넘으면 안 침(끝 {far}, 시작 {near}, 갔다 옴 {there}), 안 만나면 안 침({apart})");
        }

        static float UltCross2(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;

        static bool UltSegCross(Vector2 p, Vector2 p2, Vector2 q, Vector2 q2)
        {
            Vector2 r = p2 - p, s = q2 - q;
            float den = UltCross2(r, s);
            if (Mathf.Abs(den) < 1e-12f) return false;
            float t = UltCross2(q - p, s) / den, u = UltCross2(q - p, r) / den;
            return t >= 0f && t <= 1f && u >= 0f && u <= 1f;
        }

        // 눈(머리) 화면 좌표: 시선 방향 깊이로 나눈 오른쪽·위
        static Vector2 UltScreen(Transform head, Vector3 p)
        {
            Vector3 d = p - head.position;
            float z = Mathf.Max(0.01f, Vector3.Dot(d, head.forward));
            return new Vector2(Vector3.Dot(d, head.right), Vector3.Dot(d, head.up)) / z;
        }

        // 고리 가운데를 손목 → 문 순서로 이었을 때 0.3m 넘게 벌어진 틈 수, 첫 틈 자리
        static float UltAng(Vector2 d) => Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;

        // 값이 작은 순서대로 가닥 번호 ("01234")
        static string UltOrder(List<float> v)
        {
            var idx = new List<int>();
            for (int i = 0; i < v.Count; i++) idx.Add(i);
            idx.Sort((x, y) => v[x].CompareTo(v[y]));
            return string.Concat(idx);
        }

        // 눈에서 본 점들의 가장 큰 사이 각도
        static float UltWidthDeg(Vector3 eye, List<Vector3> pts)
        {
            float best = 0f;
            for (int i = 0; i < pts.Count; i++)
                for (int j = i + 1; j < pts.Count; j++) best = Mathf.Max(best, Vector3.Angle(pts[i] - eye, pts[j] - eye));
            return best;
        }

        static int UltGaps(List<Vector3> pts, out int at)
        {
            int gaps = 0;
            at = -1;
            for (int k = 1; k < pts.Count; k++)
                if (Vector3.Distance(pts[k - 1], pts[k]) > 0.3f) { gaps++; if (at < 0) at = k; }
            return gaps;
        }

        // 끊김 지켜보기 (12/9 기획 "끊기는건 어느 한 지점이 끊기게 해 … 흐릿해지다가 사라져야해")
        float ubBrokeAt, ubSepMin, ubFadeMid, ubScaleMid;
        int ubOnePoint, ubAttached, ubQueueMid;
        IEnumerator UltWatchBreak(UltChains c, Transform head, HealerConfig cfg)
        {
            ubBrokeAt = -1f; ubSepMin = float.NaN; ubFadeMid = float.NaN; ubScaleMid = float.NaN;
            ubOnePoint = ubAttached = ubQueueMid = 0;
            for (float t = 0f; t < 1.5f && c && !c.Broken; t += Time.deltaTime) yield return null;
            if (!c || !c.Broken) yield break;
            ubBrokeAt = Time.time;
            while (c && Time.time - ubBrokeAt < 0.15f) yield return null;
            if (!c) yield break;
            var pts = new List<Vector3>();
            ubSepMin = float.MaxValue;
            for (int si = 0; si < c.StrandCount; si++)
            {
                c.GetStrandLinkCenters(si, pts);
                Vector3 an = c.StrandAnchor(si);
                float total = Mathf.Max(0.01f, Vector3.Distance(an, c.CoilCenter));
                if (UltGaps(pts, out int at) == 1)
                {
                    float f = Vector3.Distance((pts[at - 1] + pts[at]) * 0.5f, an) / total;
                    if (f >= 0.3f && f <= 0.65f) ubOnePoint++;   // 12/9: 눈에서 보이게 가운데쯤(설계 40~55%)
                }
                if (pts.Count > 0 && Vector3.Distance(pts[pts.Count - 1], an) <= 0.3f && Vector3.Distance(pts[0], c.CoilCenter) <= c.CoilRadius + 0.05f) ubAttached++;
                bool ends = c.GetBreakEnds(si, out var he, out var de) && head;
                ubSepMin = ends ? Mathf.Min(ubSepMin, Vector3.Angle(he - head.position, de - head.position)) : 0f;
            }
            while (c && Time.time - ubBrokeAt < 0.5f * cfg.ultChainBreakTime) yield return null;
            if (!c) yield break;
            ubFadeMid = c.Fade;
            ubQueueMid = c.LinkMaterial ? c.LinkMaterial.renderQueue : 0;
            ubScaleMid = c.MaxLinkScale;
        }

        // Task 9 사슬 모양: 3D 고리, 손목 감김(손 안 뚫음), 손등 쪽으로 빠짐, 느슨하면 처짐
        IEnumerator UltChainLookChecks(HealerController h, UltChains c)
        {
            var cfg = h.cfg;
            int lrCount = c.GetComponentsInChildren<LineRenderer>(true).Length;
            var lm = c.LinkMesh;
            var lmat = c.LinkMaterial;
            int tris = lm ? lm.triangles.Length / 3 : 0;
            bool inst = lmat && lmat.enableInstancing;
            // 최종 리뷰 C1: 빌드는 인스턴싱을 켠 재질 파일이 쓰는 셰이더만 인스턴싱 변형을 남긴다(프로젝트 설정 Strip Unused). 에디터는 안 빼서 화면으론 모른다
            var chainAsset = Resources.Load<Material>("HealerUlt/M_UltChain");
            Check(chainAsset && chainAsset.enableInstancing && chainAsset.shader && chainAsset.shader.name == UltChainMesh.ShaderName && lmat && lmat.shader == chainAsset.shader,
                  $"사슬 재질 파일(Resources/HealerUlt/M_UltChain)이 있고 인스턴싱 켜짐 — 빌드에서 사슬 셰이더 변형이 안 빠지게 (파일 {(chainAsset ? "O" : "X")}, 인스턴싱 {(chainAsset && chainAsset.enableInstancing ? "O" : "X")})");
            bool shOk = lmat && lmat.shader && lmat.shader.isSupported && lmat.shader.name == "BladeTrail/Healer/UltChain";
            Check(lrCount == 0 && tris >= 48 && inst && shOk && c.StrandCount > 0 && c.LinkCount >= c.StrandCount * 20,
                  $"사슬 = 3D 금 고리 메시를 길 따라 이어 그림 (고리 {c.LinkCount}개, 선 {lrCount}개, 고리 삼각형 {tris}, 인스턴싱 {(inst ? "O" : "X")}, 셰이더 {(shOk ? "O" : "X")})");

            var other = h.RightHand && h.RightHand.interactor ? h.RightHand.interactor.transform : null;
            var model = h.LeftHand && h.LeftHand.interactor ? HealerHandAuraSetup.FindHandModel(h.LeftHand.interactor.transform, other) : null;
            var near = new List<Vector3>();
            c.GetLinkCenters(near, c.CoilCenter, 0.15f);
            float minHand = UltMinDistToModel(model, near);
            float toHand = Vector3.Distance(c.CoilCenter, h.LeftHand.AttachPoint.position);
            Check(c.CoilRadius >= 0.02f && c.CoilRadius <= 0.09f && toHand <= 0.2f && near.Count >= 10,
                  $"사슬이 손목을 감음 (감는 반지름 {c.CoilRadius * 100f:0.0}cm, 손목 가운데가 잡는 자리에서 {toHand * 100f:0.0}cm, 손목 15cm 안 고리 {near.Count}개)");
            Check(model && minHand >= c.LinkHalfWidthNear && c.LinkHalfWidthNear > 0f,
                  $"손목 15cm 안 고리가 손을 안 뚫음 (고리 가운데 ↔ 손 정점 최소 {minHand * 1000f:0}mm, 기준 고리 반 폭 {c.LinkHalfWidthNear * 1000f:0.0}mm, 손 모델 {(model ? "O" : "X")})");

            var gate = h.Ult ? h.Ult.Gate : null;
            if (gate)
            {
                float H = cfg.ultGateHeight, w = 0.5f * cfg.ultGateWidth;
                float yMin = float.MaxValue, yMax = float.MinValue, ySum = 0f, xIn = float.MaxValue, xOut = 0f, xMin = float.MaxValue, xMax = float.MinValue;
                for (int si = 0; si < c.StrandCount; si++)
                {
                    Vector3 l = gate.transform.InverseTransformPoint(c.StrandAnchor(si));
                    yMin = Mathf.Min(yMin, l.y); yMax = Mathf.Max(yMax, l.y); ySum += l.y;
                    xIn = Mathf.Min(xIn, Mathf.Abs(l.x)); xOut = Mathf.Max(xOut, Mathf.Abs(l.x));
                    xMin = Mathf.Min(xMin, l.x); xMax = Mathf.Max(xMax, l.x);
                }
                float yMean = c.StrandCount > 0 ? ySum / c.StrandCount : 0f;
                // 12/10 기획 "사슬 위치는 문에만 달려있어야지": 다 문짝 앞면 위 (문틀·트레이서리 밑 틈 X). 문짝 위 끝은 메시로 재면 높이의 95% 넘음
                //   z: 문양은 앞면보다 들어간 데도 있어서(마름모·틈 문양은 앞면 0.2m 뒤) 문짝 판 뒷면(-0.1m)~앞면 위 0.15m
                int offLeaf = 0;
                for (int si = 0; si < c.StrandCount; si++)
                {
                    Vector3 l = gate.transform.InverseTransformPoint(c.StrandAnchor(si) - Vector3.up * gate.LookDrop);
                    if (Mathf.Abs(l.x) > w || l.y < 0f || l.y > 0.95f * H || l.z < -0.1f || l.z > gate.FrontZ + 0.15f) offLeaf++;
                }
                Check(offLeaf == 0, $"사슬이 다 문짝 앞면에 붙음 (문짝 밖·앞면에서 뜬 가닥 {offLeaf}/{c.StrandCount}, 앞면 z {gate.FrontZ:0.00}m)");
                // 12/10 14가닥: 마름모(높이 2.6m) 가닥은 길이 17m라 처짐 15%(2.6m)면 배가 땅 밑으로 들어가 다시 올라오며 다른 가닥을 화면에서 가로지른다.
                //   느슨할 때도 가닥마다 긴 구간 가장 낮은 곳(고리 가운데)이 문이 선 땅(GroundBelow) 위 3cm 이상 (땅에 얹혀 늘어져도 됨)
                //   (손목 쪽 끝이 이미 그 선 밑이면(웅크림·문보다 낮은 땅) 그 끝보다 낮게만 안 처지면 됨)
                float lowest = float.MaxValue;
                int under = 0;
                var lsec = new List<Vector3>();
                for (int si = 0; si < c.StrandCount; si++)
                {
                    c.GetLongSection(si, lsec);
                    if (lsec.Count == 0) continue;
                    float lo = float.MaxValue;
                    foreach (var q in lsec) lo = Mathf.Min(lo, q.y - gate.GroundBelow.y);
                    float endLo = Mathf.Min(lsec[0].y, lsec[lsec.Count - 1].y) - gate.GroundBelow.y;
                    lowest = Mathf.Min(lowest, lo);
                    if (lo < Mathf.Min(0.03f, endLo) - 0.005f) under++;
                }
                Check(!c.Taut && under == 0,
                      $"느슨한 사슬도 땅 위로 처짐 (가장 낮은 곳 땅 위 {lowest:0.00}m / 0.03m 이상, 밑으로 간 가닥 {under}/{c.StrandCount}, 팽팽 {c.Taut})");
                var artC = UltGateArt.Load();
                if (artC && artC.HasFrame)
                {
                    // 12/10 기획 "한 문짝씩 십자가 정 중앙에 1개, 십자가 근처에 3개, 십자가 아래쪽 다른 문양에 2개, 문짝 윗쪽 반원과 십자가 사이 틈에 있는
                    //   경첩에서 먼 문양에 1개씩. 총 14개" → 12/9 부채꼴 막대(높이 20~85%, 이음매 0.5m 등)는 이 지정 자리로 대체.
                    // 기대 자리는 지금 그려진 문짝 그림(Door 렌더러)으로 메시 점을 옮긴 곳 — 사슬은 문짝 로컬 배율로 따로 계산하니 두 길이 맞아야 통과
                    int want = 0, hit = 0;
                    float worst = 0f;
                    var used = new bool[c.StrandCount];
                    foreach (var (leafRb, mesh, pts) in new[] { (gate.LeftLeaf, artC.leftLeaf, artC.leftLeafOrnaments), (gate.RightLeaf, artC.rightLeaf, artC.rightLeafOrnaments) })
                    {
                        if (!leafRb || pts == null) continue;
                        MeshFilter doorMf = null;
                        foreach (var mf in leafRb.GetComponentsInChildren<MeshFilter>())
                            if (mf.sharedMesh == mesh && mf.name == "Door") doorMf = mf;
                        if (!doorMf) continue;
                        foreach (var mp in pts)
                        {
                            want++;
                            Vector3 wp = doorMf.transform.TransformPoint(mp);
                            int best = -1;
                            float bd = float.MaxValue;
                            for (int si = 0; si < c.StrandCount; si++)
                            {
                                float dd = Vector3.Distance(c.StrandAnchor(si), wp);
                                if (!used[si] && dd < bd) { bd = dd; best = si; }
                            }
                            if (best >= 0 && bd <= 0.1f) { used[best] = true; hit++; }
                            worst = Mathf.Max(worst, bd);
                        }
                    }
                    Check(want == 14 && c.StrandCount == want && hit == want,
                          $"사슬 14개가 문짝마다 문양 7자리(십자가 가운데·십자가 끝 3·마름모 2·틈 문양 1)에 하나씩 (문양 자리 {want}개 중 사슬 붙은 곳 {hit}, 가닥 {c.StrandCount}, 가장 먼 차이 {(worst < 1e5f ? worst * 100f : -1f):0.0}cm / 10cm)");
                }
                else Check(yMin >= 0.2f * H && yMax <= 0.85f * H && yMean >= 0.45f * H && xMax - xMin >= 0.6f * cfg.ultGateWidth && xIn >= 0.5f && xOut <= w - 0.5f,
                      $"사슬이 문짝 앞면에 부채꼴로 넓게 붙음, 아래 변에 안 몰림 (높이 {yMin / H * 100f:0}%~{yMax / H * 100f:0}% 평균 {yMean / H * 100f:0}% / 기준 20~85%·평균 45% 이상, 가로 퍼짐 {xMax - xMin:0.0}m / 문 폭 60% {0.6f * cfg.ultGateWidth:0.0}m 이상, 이음매에서 {xIn:0.0}m~{xOut:0.0}m / 기준 0.5m~{w - 0.5f:0.0}m)");
            }
            else Check(false, "사슬 붙은 자리 시험: 문이 없음");

            float radial = float.MaxValue, backCos = float.MaxValue;
            for (int si = 0; si < c.StrandCount; si++)
            {
                Vector3 d = c.StrandLongStart(si) - c.CoilCenter;
                Vector3 r = d - c.CoilAxis * Vector3.Dot(d, c.CoilAxis);
                radial = Mathf.Min(radial, r.magnitude);
                backCos = Mathf.Min(backCos, r.sqrMagnitude > 1e-8f ? Vector3.Dot(r.normalized, c.BackDir) : -1f);
            }
            // 12/10 14가닥: 감김 시작(가닥 끝)이 손목 둘레에 고르게 흩어짐 — 72°씩이면 5가닥마다 같은 자리에서 시작해 겹친다
            var tipAng = new List<float>();
            for (int si = 0; si < c.StrandCount; si++)
                tipAng.Add(Vector3.SignedAngle(c.BackDir, Vector3.ProjectOnPlane(c.StrandTip(si) - c.CoilCenter, c.CoilAxis), c.CoilAxis));
            tipAng.Sort();
            float tipGap = float.MaxValue;
            for (int k = 0; k < tipAng.Count; k++)
                tipGap = Mathf.Min(tipGap, k + 1 < tipAng.Count ? tipAng[k + 1] - tipAng[k] : tipAng[0] + 360f - tipAng[k]);
            float tipWant = 0.5f * 360f / Mathf.Max(1, c.StrandCount);
            Check(c.StrandCount <= 1 || tipGap >= tipWant,
                  $"가닥 끝(감김 시작)이 손목 둘레에 고르게 흩어짐 (이웃 최소 {tipGap:0.0}° / {tipWant:0.0}° 이상, 가닥 {c.StrandCount})");
            Check(radial >= c.CoilRadius + 0.05f && backCos >= 0f,
                  $"감김 끝에서 손등 쪽 반(손바닥 쪽 아님)으로 빠진 뒤 문으로 (팔 축에서 최소 {radial * 100f:0.0}cm / 감는 반지름 {c.CoilRadius * 100f:0.0}cm + 5cm 이상, 손등 방향과 cos 최소 {backCos:0.00} / 0 이상)");

            var head = h.Head;
            if (head)
            {
                var sec = new List<Vector3>();
                var angs = new List<float>();
                Vector2 s0 = UltScreen(head, c.CoilCenter);
                for (int si = 0; si < c.StrandCount; si++)
                {
                    c.GetLongSection(si, sec);
                    Vector2 dv = UltScreen(head, UltPointFromEnd(sec, 1f)) - s0;
                    angs.Add(Mathf.Atan2(dv.y, dv.x) * Mathf.Rad2Deg);
                }
                angs.Sort();
                float spread = angs.Count > 1 ? angs[angs.Count - 1] - angs[0] : 0f, minGap = float.MaxValue;
                for (int k = 1; k < angs.Count; k++) minGap = Mathf.Min(minGap, angs[k] - angs[k - 1]);
                // 12/9 부채꼴 판정 다시 세움: 1m 퍼짐 45°는 손목 빠진 자리 간격만 재서 커튼(빠진 점 폭 26.7° ≈ 붙은 자리 폭 27.3°)도 통과시켰다.
                // 거절된 두 모양으로 맞춤: 고리 원(이웃 가닥 2.2°, 한 줄) · 커튼(손목 폭 ≈ 문 쪽 폭)
                var aFar = new List<float>(); var aAnc = new List<float>();
                var exitW = new List<Vector3>(); var ancW = new List<Vector3>();
                for (int si = 0; si < c.StrandCount; si++)
                {
                    c.GetLongSection(si, sec);
                    aFar.Add(UltAng(UltScreen(head, UltPointFromEnd(sec, 3f)) - s0));
                    aAnc.Add(UltAng(UltScreen(head, c.StrandAnchor(si)) - s0));
                    exitW.Add(c.StrandLongStart(si)); ancW.Add(c.StrandAnchor(si));
                }
                float wExit = UltWidthDeg(head.position, exitW), wAnc = UltWidthDeg(head.position, ancW);
                string oF = UltOrder(aFar), oA = UltOrder(aAnc);
                // 12/10 기획 사슬 14개 지정 자리: 이웃 가닥 사이 4° 막대(12/9 고리 원 거절용)는 뺌 — 14가닥이 50° 안이면 평균 3.6°라 못 넘고,
                //   붙은 자리가 2D 배치라 손목 둘레 화면 각도 한 줄 순서로는 못 잰다. 남는 판정: 부채꼴(손목에서 모이고 문 쪽으로 퍼짐) + 화면에서 안 엇갈림
                Check(wExit <= 0.35f * wAnc,
                      $"눈에서 보면 부채꼴: 손목에서 모이고 문 쪽으로 퍼짐 (빠진 점 폭 {wExit:0.0}° / 붙은 자리 폭 {wAnc:0.0}°의 35% {0.35f * wAnc:0.0}° 이하, 1m 지점 퍼짐 {spread:0}° · 이웃 최소 {minGap:0.0}°)");
                // 12/10: 전엔 0.3m 지점을 손목(감김 가운데) 둘레 화면 각도로 줄 세웠다. 땅에 선 문에서 손 쪽 바깥 가닥이 거의 시선 따라 뻗어 화면에서 짧게 보이자
                //   (0.3m 지점 반지름 0.23 vs 옆 가닥 0.35) 화면 x는 빠진 점·0.3m 모두 번호 순인데도 각도 순서가 뒤집혀 나왔다(3·4번 63.5° vs 62.9°).
                //   그래서 손목 근처는 화면에 그린 가닥 길(빠진 점~3m, 5cm 간격)이 실제로 서로 만나는지로 잰다
                //   12/10 14가닥: 붙은 자리가 2D라 손목 둘레 각도 순서(3m vs 붙은 자리)도 뺌. 느슨하면 처짐 때문에 곧은 닮은꼴 보장이 안 서서
                //   판정 = 손목 근처(두 가닥 다 빠진 점에서 3m 안) 엉킴 0. 긴 구간 전체(가까운 가닥이 먼 가닥 앞을 지나는 겹침)는 참고로만 적고 캡처로 봄. 곧게 펴진 때(팽팽)는 전체 0이 판정
                int cross = UltScreenCrossings(head, c, 3f, UltCrossTol, out string crossPairs);
                int crossRaw = UltScreenCrossings(head, c, 3f, 0f, out string crossRawPairs);
                int crossAll = UltScreenCrossings(head, c, 1000f, UltCrossTol, out string crossAllPairs);
                Check(cross == 0,
                      $"눈에서 보면 가닥이 손목 근처(빠진 점~3m)에서 안 엉킴 (만나는 가닥 쌍 {cross}{crossPairs} = 0, 만난 자리 양쪽에서 {UltCrossTol * 1000f:0.0}mm 넘게 벌어진 것만; 참고: 가운데 선이 스친 쌍까지 {crossRaw}{crossRawPairs}, 느슨한 긴 구간 전체 겹침 {crossAll}{crossAllPairs}, 좌우 순서 3m {oF} · 붙은 자리 {oA})");
                // 진단 (판정 아님): 가닥마다 붙은 자리 방향·빠지는 각도(팔 축 둘레, 손등 0)·1m 지점 화면 방향, 눈에서 본 다발 폭 세 군데
                var dl = new System.Text.StringBuilder($"[SelfTest] 진단 부채꼴: 팽팽 {c.Taut}");
                var exits = new List<Vector3>(); var mids = new List<Vector3>(); var ancs = new List<Vector3>();
                for (int si = 0; si < c.StrandCount; si++)
                {
                    Vector3 e = c.StrandLongStart(si), an = c.StrandAnchor(si);
                    float phi = Vector3.SignedAngle(c.BackDir, Vector3.ProjectOnPlane(e - c.CoilCenter, c.CoilAxis), c.CoilAxis);
                    float psi = Vector3.SignedAngle(c.BackDir, Vector3.ProjectOnPlane(an - c.CoilCenter, c.CoilAxis), c.CoilAxis);
                    c.GetLongSection(si, sec);
                    Vector2 dv = UltScreen(head, UltPointFromEnd(sec, 1f)) - s0;
                    Vector2 dn = UltScreen(head, UltPointFromEnd(sec, 0.3f)) - s0, de = UltScreen(head, e) - s0;
                    dl.Append($" | {si}: 방향 {psi:0} 빠짐 {phi:0} 1m {Mathf.Atan2(dv.y, dv.x) * Mathf.Rad2Deg:0} 0.3m {Mathf.Atan2(dn.y, dn.x) * Mathf.Rad2Deg:0.0} 빠진 점 화면 {de.x:0.000},{de.y:0.000} 0.3m 화면 {dn.x:0.000},{dn.y:0.000}");
                    exits.Add(e); mids.Add(UltPointFromEnd(sec, 3f)); ancs.Add(an);
                }
                dl.Append($" || 눈에서 본 폭: 빠진 점 {UltWidthDeg(head.position, exits):0.0}° · 3m {UltWidthDeg(head.position, mids):0.0}° · 붙은 자리 {UltWidthDeg(head.position, ancs):0.0}°");
                if (gate)
                {
                    // 12/10 진단: 붙은 자리 배치를 밖에서 견줘 보려고 눈·손목·붙은 자리를 문 로컬로
                    var gt = gate.transform;
                    dl.Append($" || 문로컬 눈 {gt.InverseTransformPoint(head.position).ToString("F2")} 앞 {gt.InverseTransformDirection(head.forward).ToString("F3")} 위 {gt.InverseTransformDirection(head.up).ToString("F3")} 손목 {gt.InverseTransformPoint(c.CoilCenter).ToString("F2")} 붙은 자리");
                    for (int si = 0; si < c.StrandCount; si++) dl.Append($" {gt.InverseTransformPoint(c.StrandAnchor(si)).ToString("F2")}");
                    // 12/10 진단: 가닥마다 빠진 점에서 0·0.1·0.2·0.4·0.8m 지점 (문 로컬, mm까지)
                    dl.Append(" || 손목 쪽 길");
                    for (int si = 0; si < c.StrandCount; si++)
                    {
                        c.GetLongSection(si, sec);
                        dl.Append($" | {si}:");
                        foreach (float dd in new[] { 0f, 0.1f, 0.2f, 0.4f, 0.8f }) dl.Append($" {gt.InverseTransformPoint(UltPointFromEnd(sec, dd)).ToString("F3")}");
                    }
                }
                Debug.Log(dl.ToString());
            }
            else Check(false, "부채꼴 시험: 머리가 없음");

            var lp = new List<Vector3>();
            int noGap = 0;
            for (int si = 0; si < c.StrandCount; si++) { c.GetStrandLinkCenters(si, lp); if (lp.Count > 10 && UltGaps(lp, out _) == 0) noGap++; }
            Check(noGap == c.StrandCount, $"끊기기 전: 가닥마다 고리가 손목부터 문까지 틈 없이 이어짐 (이어진 가닥 {noGap}/{c.StrandCount})");

            float sag = UltSag(c, c.StrandCount / 2, out float len, out float cosS);
            float wantSag = Mathf.Min(0.15f * len, 3f) * cosS;
            Check(!float.IsNaN(sag) && Mathf.Abs(sag - wantSag) <= wantSag * 0.15f + 0.02f,
                  $"느슨 → 긴 구간 가운데가 처짐 (줄에서 {sag:0.00}m, 기준 min(0.15·{len:0.0}m, 3m)·기울기 = {wantSag:0.00}m)");
            yield break;
        }

        static float MaxLeafAngle(UltGate g) => g ? Mathf.Max(LeafAngle(g.LeftLeaf), LeafAngle(g.RightLeaf)) : -1f;

        static int SpearCount() => FindObjectsByType<LightSpear>(FindObjectsSortMode.None).Length;

        IEnumerator UltChecks()
        {
            var h = rig.healer;
            var ult = h.Ult;
            Check(ult, "궁 진행 담당(HealerUlt)이 붙음");
            if (!ult) yield break;
            float t0 = Time.time;
            UltDetectorChecks(h.cfg);
            UltChainInputChecks(h.cfg);
            UltCrossJudgeChecks();
            yield return UltFourGateChecks(h);
            yield return UltBindChecks(h);
            yield return UltInsideChecks(h);
            yield return UltBindChainChecks(h);
            yield return UltFlowF(h, ult);
            yield return UltFlowB(h, ult);
            yield return UltFlowA(h, ult);
            yield return UltFlowC(h, ult);
            yield return UltFlowD(h, ult);
            yield return UltFlowE(h, ult);
            yield return rig.UltReset();
            Debug.Log($"[SelfTest] 정보 궁 시험 {Time.time - t0:0}초");
        }

        // 반 감싸기 판정만 (리그 없이 칸 점을 차례로 넣고 시간은 지어 넣는다)
        void UltDetectorChecks(HealerConfig cfg)
        {
            Vector3 c = Vector3.zero, right = Vector3.right, up = Vector3.up;
            float r = cfg.ultWrapRadius;
            bool Sweep(UltWrapDetector d, int[] order, float seconds)
            {
                bool done = false;
                for (int i = 0; i < order.Length && !done; i++)
                    done = d.Tick(c, right, up, UltWrapDetector.BinPoint(order[i], c, right, up, r), seconds * i / (order.Length - 1));
                return done;
            }
            var down0 = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 };
            var up0 = new[] { 8, 7, 6, 5, 4, 3, 2, 1, 0 };
            var down1 = new[] { 17, 16, 15, 14, 13, 12, 11, 10, 9 };

            var d1 = new UltWrapDetector(cfg);
            Check(Sweep(d1, down0, 1.5f), "판정: 칸 0→8(위→아래) 1.5초 → 완성");
            var d2 = new UltWrapDetector(cfg);
            bool slow = Sweep(d2, down0, cfg.ultWrapTime + 0.5f);
            float left = Sum(d2.Covered);
            Check(!slow && left == 0f, $"판정: 칸 0→8을 {cfg.ultWrapTime + 0.5f}초 → 완성 안 됨, 그 반 지워짐 (남은 칸 {CoveredList(d2.Covered)})");
            var d3 = new UltWrapDetector(cfg);
            Check(!Sweep(d3, up0, 1.5f), "판정: 칸 8→0(아래→위) → 완성 안 됨 (설계 \"맨 위 칸부터\")");
            var d4 = new UltWrapDetector(cfg);
            Check(Sweep(d4, down1, 1.5f), "판정: 칸 17→9(반대쪽 위→아래) 1.5초 → 완성");
            var d5 = new UltWrapDetector(cfg);
            for (int i = 0; i < 60; i++) d5.Tick(c, right, up, UltWrapDetector.BinPoint(8, c, right, up, r), i * 0.05f);
            Check(!d5.Started, "판정: 맨 위 칸 없이 아래 칸에 손을 대고 있으면 시작 안 함");
            var d6 = new UltWrapDetector(cfg);
            bool early = false;
            for (int i = 0; i < 30; i++) early |= d6.Tick(c, right, up, UltWrapDetector.BinPoint(0, c, right, up, r), i * 0.05f);
            bool late = false;
            for (int i = 0; i < down0.Length && !late; i++)
                late = d6.Tick(c, right, up, UltWrapDetector.BinPoint(down0[i], c, right, up, r), 1.5f + 1.2f * i / (down0.Length - 1));
            Check(!early && late, $"판정: 맨 위에 1.5초 머문 뒤 1.2초에 훑음 → 완성 (머무는 동안 시간 기준이 다시 잡힘, 합 2.7초 > 제한 {cfg.ultWrapTime}초)");
        }

        // 다시 쥐기·재끼기 판정만 (리그 없이 값을 지어 넣는다)
        void UltChainInputChecks(HealerConfig cfg)
        {
            var latch = new UltGripLatch(cfg.ultGripRelease, cfg.ultGripPress);
            latch.Reset();
            bool heldFire = false;
            for (int i = 0; i < 10; i++) heldFire |= latch.Tick(1f);
            bool heldTaut = latch.Taut;
            latch.Tick(0f);
            bool half = latch.Tick(0.5f) || latch.Taut;
            bool fire = latch.Tick(1f);
            bool again = latch.Tick(1f);
            Check(!heldFire && !heldTaut && !half && fire && !again && latch.Taut,
                  "판정: 다시 쥐기 — 처음부터 쥔 그립(1)은 안 침, 풀었다(0) 반만(0.5) 쥐면 아직, 쥐면(1) 그 프레임에 한 번 팽팽");
            latch.Tick(0.2f);
            Check(!latch.Taut, "판정: 팽팽 뒤 그립 풂(0.2) → 느슨");

            Vector3 away = Vector3.back;
            bool Pull(Vector3 dir, float dist, float secs, out float sp)
            {
                var y = new UltYankDetector(cfg);
                sp = 0f;
                for (int i = 0; i <= 18; i++) y.Tick(Vector3.zero, i / 60f, away, out _);   // 0.3초 가만
                bool hit = false;
                for (int i = 1; i <= 60 && !hit; i++)
                {
                    float k = i / 60f;
                    hit = y.Tick(dir * (dist * k), 0.3f + secs * k, away, out sp);
                }
                return hit;
            }
            bool fast = Pull(away, 0.3f, 0.15f, out float s1);
            bool slow = Pull(away, 0.3f, 0.3f, out _);
            bool toward = Pull(-away, 0.3f, 0.15f, out _);
            bool side = Pull(Vector3.right, 0.3f, 0.15f, out _);
            bool jerk = Pull(away, 0.15f, 0.05f, out _);
            Check(fast && s1 > cfg.ultYankSpeed && !slow && !toward && !side && !jerk,
                  $"판정: 재끼기 — 문 반대로 0.3m/0.15초 → 됨({s1:0.0}m/s), 0.3m/0.3초 → 안 됨, 문 쪽·옆으로 빨리 → 안 됨, 15cm 짧게 휙 → 안 됨 (빠름 {fast}, 느림 {slow}, 문 쪽 {toward}, 옆 {side}, 짧게 {jerk})");
        }

        // 4단계에 들어간 때와 사슬이 다 감긴 때 (사슬 시험이 늦게 시작해도 정확히 재게 따로 지켜본다)
        // 가닥마다 고리가 처음 보인 때(사슬 Age, 초)와 그동안 가장 긴 프레임 — 시험이 늦게 와도 차례로 오는지 정확히 본다 (12/9 맵에서 0.1초 표본이 늦어 3가닥)
        float ultChainedAt = -1f, ultCoiledAt = -1f, ultSeenDtMax;
        float[] ultFirstSeen;
        IEnumerator WatchCoil(HealerUlt ult)
        {
            ultChainedAt = Time.time;
            ultCoiledAt = -1f;
            ultFirstSeen = null;
            ultSeenDtMax = 0f;
            var lc = new List<Vector3>();
            for (float t = 0f; t < 3f; t += Time.deltaTime)
            {
                var c = ult.Chains;
                if (c)
                {
                    if (ultFirstSeen == null)
                    {
                        ultFirstSeen = new float[c.StrandCount];
                        for (int si = 0; si < ultFirstSeen.Length; si++) ultFirstSeen[si] = -1f;
                    }
                    ultSeenDtMax = Mathf.Max(ultSeenDtMax, Time.deltaTime);
                    for (int si = 0; si < ultFirstSeen.Length && si < c.StrandCount; si++)
                    {
                        if (ultFirstSeen[si] >= 0f) continue;
                        c.GetStrandLinkCenters(si, lc);
                        if (lc.Count > 0) ultFirstSeen[si] = c.Age;
                    }
                    if (c.Coiled) { ultCoiledAt = Time.time; yield break; }
                }
                yield return null;
            }
        }

        static string CoveredList(IReadOnlyList<float> a)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < a.Count; i++) if (a[i] > 0.5f) sb.Append(sb.Length > 0 ? "," : "").Append(i);
            return sb.Length > 0 ? sb.ToString() : "없음";
        }

        // B) 실패들: Gate까지 안 간다
        IEnumerator UltFlowB(HealerController h, HealerUlt ult)
        {
            var cfg = h.cfg;

            // 느리게(4초) 감싸면 2초 제한을 넘겨 시작 안 함. 덮인 칸은 시간이 지나면 다 풀린다
            // (시간은 24°~144°, 120° 동안만 잰다. 3초 훑기는 그게 딱 2.000초라 팀 맵에서 한 번 시작돼 버렸다. 4초면 2.67초. 정확한 2초 경계는 UltDetectorChecks가 봄)
            yield return rig.UltPrep(rig.L, rig.R);
            float midMax = 0f;
            bool gateSeen = false;
            yield return rig.UltWrap(rig.R, 0, 4f, 180f, () =>
            {
                midMax = Mathf.Max(midMax, Sum(ult.WrapCovered));
                if (ult.Phase == UltPhase.Gate) gateSeen = true;
            });
            yield return new WaitForSeconds(cfg.ultWrapTime + 0.3f);
            Check(midMax > 0f && !gateSeen && ult.Phase == UltPhase.Idle && Sum(ult.WrapCovered) == 0f && h.RightHand.IsLit,
                  $"감싸기 4초(제한 {cfg.ultWrapTime}초) → 궁 시작 안 함, 덮인 칸 다 풀림, 빛 그대로 (도중 최대 {midMax:0}칸, 지금 {ult.Phase}, 덮인 칸 {CoveredList(ult.WrapCovered)})");

            yield return rig.UltPrep(rig.L, rig.R);
            h.AddGauge(-1f);
            yield return rig.UltWrap(rig.R, 0, 1.2f);
            Check(h.Pendant.HeldBy(rig.L.ix) && ult.Phase == UltPhase.Idle && Sum(ult.WrapCovered) == 0f && h.RightHand.IsLit,
                  $"게이지 {h.Gauge:0} → 다 덮어도 궁 시작 안 함 (왼손이 펜던트 쥠 {(h.Pendant.HeldBy(rig.L.ix) ? "O" : "X")})");

            yield return rig.UltPrep(null, rig.R);
            yield return rig.UltWrap(rig.R, 0, 1.2f);
            Check(h.Gauge >= cfg.gaugeMax - 0.001f && ult.Phase == UltPhase.Idle && Sum(ult.WrapCovered) == 0f && h.RightHand.IsLit,
                  $"펜던트가 가슴에 걸린 채(아무 손도 안 쥠) → 게이지 {h.Gauge:0}이어도 궁 시작 안 함");

            // Review Focus 2: 감싸는 중 펜던트 옆에서 빛손 그립을 놓으면(기존 흡수 경로) 처음으로
            yield return rig.UltPrep(rig.L, rig.R);
            yield return rig.UltWrap(rig.R, 0, 1.2f, 90f);
            float mid = Sum(ult.WrapCovered);
            float haloWrapOn = -1f;
            if (ult.Ring && ult.Ring.HaloRenderer)
            {
                var mpb = new MaterialPropertyBlock();
                ult.Ring.HaloRenderer.GetPropertyBlock(mpb);
                haloWrapOn = mpb.GetFloat("_WrapOn");
            }
            Check(mid > 0f && haloWrapOn > 0.5f, $"감싸는 중(덮인 칸 {mid:0}) 올린 고리 광채도 덮인 칸 흰빛 켜짐 (_WrapOn {haloWrapOn:0})");
            rig.R.gripToggle = false;
            yield return new WaitForSeconds(0.3f);
            Check(mid > 0f && ult.Phase == UltPhase.Idle && Sum(ult.WrapCovered) == 0f && !h.RightHand.IsLit,
                  $"감싸는 중(덮인 칸 {mid:0}) 빛손 그립 놓기 → 처음으로, 흰빛 0 (지금 {ult.Phase})");
            Check(ult.Ring && !ult.Ring.Shown && !ult.RingVisible, "조건 깨지면(빛손 그립 놓음) 올린 고리 꺼짐");
            Check(ult.Ring && ult.Ring.HaloRenderer && !ult.Ring.HaloShown, "조건 깨지면 올린 고리 광채도 꺼짐");

            // 성호 첫 점을 찍은 뒤 감싸기를 시작하면 성호는 처음으로
            yield return rig.UltPrep(rig.L, rig.R);
            var cross = h.GetComponent<SignOfCross>();
            yield return rig.Move(rig.R, rig.ToBody(cross.PointWorld(0)), 0.4f);
            yield return new WaitForSeconds(0.1f);
            int p1 = cross.Progress;
            yield return rig.UltWrap(rig.R, 0, 1.2f, 40f);
            Check(p1 == 1 && ult.Phase == UltPhase.Wrapping && cross.Progress == 0,
                  $"성호 첫 점(진행 {p1}) 뒤 감싸기 시작 → 성호 처음으로 (궁 {ult.Phase}, 성호 진행 {cross.Progress})");
        }

        // A) 본 흐름: 왼손 펜던트 · 오른손 빛(2단계)
        IEnumerator UltFlowA(HealerController h, HealerUlt ult)
        {
            var cfg = h.cfg;
            // 빈 씬: 허수아비 하나만 머리 앞 6m에 세운다 (문 범위 안)
            HealerTestDummy front = null;
            if (EmptyScene)
            {
                SaveDummies();
                foreach (var (d, _, _) in dummySaved) { if (!front) front = d; else d.gameObject.SetActive(false); }
                if (front)
                {
                    Vector3 fwd = Flat(rig.BodyYaw * Vector3.forward).normalized;
                    Vector3 at = rig.BodyPos + fwd * 6f;
                    front.transform.position = new Vector3(at.x, front.transform.position.y, at.z);
                    front.gameObject.SetActive(true);
                }
                Physics.SyncTransforms();
            }
            float keepTimeout = cfg.ultTimeout;
            cfg.ultTimeout = 60f;   // 본 흐름은 시험이 많아 10초를 넘는다 (시간 제한은 흐름 D가 따로 본다)
            try
            {
                yield return UltFlowAMain(h, ult, front);
            }
            finally
            {
                cfg.ultTimeout = keepTimeout;
                RestoreDummies();
            }
        }

        IEnumerator UltFlowAMain(HealerController h, HealerUlt ult, HealerTestDummy front)
        {
            var cfg = h.cfg;
            yield return rig.UltPrep(rig.L, rig.R, cfg.stage2 + 0.1f);
            yield return null;
            {
                var ring = ult.Ring;
                float cy = -1f;
                if (ring && ring.Renderer)
                {
                    var mpb = new MaterialPropertyBlock();
                    ring.Renderer.GetPropertyBlock(mpb);
                    cy = mpb.GetFloat("_WrapCY");
                }
                var vis = h.Pendant.visual;
                float wantCy = cfg.ultWrapRaise / Mathf.Max(vis ? vis.transform.lossyScale.y : 1f, 1e-4f);
                Check(ult.RingVisible && ring && ring.Shown && Mathf.Abs(cy - wantCy) < 1e-4f,
                      $"조건 맞으면(게이지 가득·펜던트 쥠·빛) 덮기 전에도 올린 고리 보임, _WrapCY = 올린 높이/배율 {wantCy:0.0000} (지금 {cy:0.0000})");
                float hcy = -1f, hfade = -1f;
                if (ring && ring.HaloRenderer)
                {
                    var mpb = new MaterialPropertyBlock();
                    ring.HaloRenderer.GetPropertyBlock(mpb);
                    hcy = mpb.GetFloat("_WrapCY");
                    hfade = mpb.GetFloat("_Fade");
                }
                Check(ring && ring.HaloShown && ring.HaloRenderer.enabled && hfade > 0.05f && Mathf.Abs(hcy - wantCy) < 1e-4f,
                      $"올린 고리에도 광채(펜던트 광채 머티리얼) 보임, 가운데 _WrapCY {wantCy:0.0000} (지금 {hcy:0.0000}), 진하기 {hfade:0.00}");
                float hole = -1f, pendantHole = -1f;
                if (ring && ring.HaloRenderer)
                {
                    var mpb = new MaterialPropertyBlock();
                    ring.HaloRenderer.GetPropertyBlock(mpb);
                    hole = mpb.GetFloat("_CenterHole");
                }
                if (vis && vis.HaloRenderer)
                {
                    var mpb = new MaterialPropertyBlock();
                    vis.HaloRenderer.GetPropertyBlock(mpb);
                    pendantHole = mpb.GetFloat("_CenterHole");
                }
                Check(hole > 0.5f && pendantHole == 0f,
                      $"올린 고리 광채는 가운데 비움(_CenterHole {hole:0.00}), 펜던트 광채는 그대로(_CenterHole {pendantHole:0.00})");
            }
            int spears0 = SpearCount();
            bool blockSeen = false, ringSeen = false;
            yield return rig.UltWrap(rig.R, 0, 1.2f, 180f, () =>
            {
                if (h.RightHand.UltSpearBlock) blockSeen = true;
                if (ult.RingVisible) ringSeen = true;
            });
            Check(ult.Phase == UltPhase.Gate && !h.RightHand.IsLit,
                  $"감싸기 1.2초로 칸 0~8 다 덮음 → 궁 시작(Gate), 빛손 빛 소모 (지금 {ult.Phase})");
            Check(blockSeen && SpearCount() == spears0, "빛 2단계로 감싸는 동안 창 판정 막힘, 창 안 생김");
            Check(ringSeen, "조건이 맞는 동안 판정 고리 보이기 켜짐(RingVisible)");
            if (ult.Phase != UltPhase.Gate) yield break;
            {
                var g0 = ult.Gate;
                if (g0) StartCoroutine(UltWatchRise(g0, ult.GateStartTime, cfg.ultGateDropTime));
                float el = Time.time - ult.GateStartTime;
                // 12/10 기획 "땅에서 솟게 해야할거같은데?": 처음엔 그림 전체(문틀 꼭대기까지)가 땅 밑, 점점 느려지며 솟는다. 지금 높이는 시험이 온 시각(el)의 예상과 비교
                float top0 = g0 ? UltGateVisualTop(g0, cfg) : -1f;
                float riseT = UltGate.RisePart * cfg.ultGateDropTime, rf = riseT > 0f ? el / riseT : 1f;
                // 12/10 기획 "처음을 느리게": 처음이 느린 S자 (smoothstep) — 땅 밑 RiseDepth에서 제자리 위 RiseOver까지
                float rfc = Mathf.Clamp01(rf), expect = g0 && rf < 1f ? -g0.RiseDepth + (g0.RiseDepth + UltGate.RiseOver) * rfc * rfc * (3f - 2f * rfc) : 0f;
                Check(g0 && el < riseT && Mathf.Abs(g0.LookDrop - expect) <= 0.5f && g0.RiseDepth >= top0,
                      $"문이 땅 밑에서 솟기 시작: 처음 깊이 {(g0 ? g0.RiseDepth : -1f):0.0}m ≥ 그림 꼭대기 {top0:0.0}m (다 땅 밑), {el:0.00}초에 높이 차이 {(g0 ? g0.LookDrop : -1f):0.0}m (예상 {expect:0.0}m ±0.5)");
                float up0 = g0 ? g0.BottomCenter.y - g0.GroundBelow.y : -1f;
                Check(g0 && g0.LookDrop <= -0.25f * g0.RiseDepth && g0.LookAppear < 0.6f && Mathf.Abs(up0) <= 0.05f && Mathf.Abs(cfg.ultGateUp) <= 0.05f,
                      $"문이 생긴 직후({el:0.00}초) 모양은 아직 땅 밑에서 솟는 중(높이 차이 {(g0 ? g0.LookDrop : -1f):0.00}m, 보임 {(g0 ? g0.LookAppear : -1f):0.00}), 물리 자리는 땅 위에 섬 (아래 변이 땅에서 {up0:0.00}m, ultGateUp {cfg.ultGateUp})");
                var art0 = UltGateArt.Load();
                if (art0 && g0)
                {
                    var ms0 = UltDoorArtMidSize(g0, art0);
                    float want0 = cfg.ultGateHeight * 0.5f + g0.LookDrop;
                    Check(Mathf.Abs(ms0.x - want0) <= 0.25f && Mathf.Abs(ms0.y - cfg.ultGateHeight) <= 0.15f,
                          $"문짝도 같이 솟는 중, 처음부터 제 크기: 가운데 높이 {ms0.x:0.00}m (문 가운데 {cfg.ultGateHeight * 0.5f:0.0} + 높이 차이 {g0.LookDrop:0.00}), 크기 {ms0.y:0.00}m / {cfg.ultGateHeight}m");
                    if (art0.HasFrame)
                    {
                        var fr0 = UltFrameArt(g0, art0);
                        var fm = art0.frame.bounds;
                        float fs = 0.5f * cfg.ultGateWidth * art0.frameOuter / Mathf.Max(0.5f * fm.size.x, 1e-4f);
                        float frMid = fr0 ? fr0.bounds.center.y - g0.BottomCenter.y : float.NaN, frH = fr0 ? fr0.bounds.size.y : float.NaN;
                        Check(fr0 && Mathf.Abs(frMid - (fs * fm.center.y + g0.LookDrop)) <= 0.3f && Mathf.Abs(frH - fs * fm.size.y) <= 0.3f,
                              $"천상의 문 문틀도 문짝과 같이 솟는 중, 제 크기: 가운데 높이 {frMid:0.00}m (제자리 {fs * fm.center.y:0.0} + 높이 차이 {g0.LookDrop:0.00}), 높이 {frH:0.0}m / {fs * fm.size.y:0.0}m");
                    }
                }
            }
            yield return UltGateChecks(h, ult);
            yield return UltDoorChecks(h, ult, front);
            yield return UltKeyChecks(h, ult);
            if (ult.Phase == UltPhase.Chained)
            {
                yield return UltChainChecks(h, ult);
                yield return UltFinaleChecks(h, ult, front);
            }
            else Check(false, $"사슬 시험: 4단계(Chained)가 아님 ({ult.Phase})");
            yield return rig.UltReset();
        }

        // 문 (Task 3): 자리, 가만히 있음, 콜라이더 없음
        IEnumerator UltDoorChecks(HealerController h, HealerUlt ult, HealerTestDummy front)
        {
            var cfg = h.cfg;
            var g = ult.Gate;
            Check(g, "궁 시작 → 하늘에 문이 생김");
            if (!g) yield break;
            Vector3 fwd = Flat(rig.BodyYaw * Vector3.forward).normalized;
            {
                // 12/10 네 문: 앞문이 머리 앞 ultRingRadius, 손 사슬·재끼기는 앞문만 본다
                Vector3 to = Flat(g.BottomCenter - rig.BodyPos);
                float off = Vector3.Angle(to, fwd);
                Check(ult.Gates && ult.Gates.Gates.Count == 4 && ult.Gate == ult.Gates.Front && Mathf.Abs(to.magnitude - cfg.ultRingRadius) <= 0.5f && off <= 5f,
                      $"궁 시작 → 문 {(ult.Gates ? ult.Gates.Gates.Count : 0)}개/4, 앞문이 머리 앞 {cfg.ultRingRadius}m (거리 {to.magnitude:0.00}m, 시선과 {off:0.0}°), 궁이 보는 문 = 앞문 {(ult.Gates && ult.Gate == ult.Gates.Front ? "O" : "X")}");
            }
            Check(Vector3.Dot(g.Facing, Flat(rig.BodyPos - g.BottomCenter).normalized) > 0.99f, "문이 플레이어 쪽을 봄");
            float a0 = MaxLeafAngle(g);
            yield return new WaitForSeconds(1f);
            float a1 = MaxLeafAngle(g);
            Check(a0 >= 0f && a0 <= 1f && a1 >= 0f && a1 <= 1f, $"재끼기 전 문짝 1초 가만 → 1도 안 (전 {a0:0.00}도, 1초 뒤 {a1:0.00}도)");
            Check(g.GetComponentsInChildren<Collider>(true).Length == 0, $"문에 콜라이더 0개 (검기·창·조준이 안 걸리게, 지금 {g.GetComponentsInChildren<Collider>(true).Length}개)");
            var gateRends = System.Array.FindAll(g.GetComponentsInChildren<Renderer>(true), r => !r.GetComponentInParent<UltGateInside>(true));   // 문 안쪽은 UltInsideChecks가 본다
            int onGateShader = 0;
            bool gateSupported = true;
            foreach (var r in gateRends)
            {
                var m = r.sharedMaterial;
                if (m && m.shader && m.shader.name == "BladeTrail/Healer/UltGate") { onGateShader++; gateSupported &= m.shader.isSupported; }
            }
            var artG = UltGateArt.Load();
            var doorArt = UltDoorArt(g, artG);
            if (artG && artG.HasFrame)
            {
                // 12/10 천상의 문 A안 (기획 "a로 해"): Tripo 문틀 1개 + 문짝 앞뒤(뒤는 앞면을 거울로 — 원래 뒷면은 무늬 없음) 4개, 코드 판 문틀 없음
                var msG = UltDoorArtMidSize(g, artG);
                bool matsOk = true;
                foreach (var r in doorArt) matsOk &= r.sharedMaterials.Length == artG.leafMaterials.Length && r.sharedMaterials[0] == artG.leafMaterials[0];
                var fr = UltFrameArt(g, artG);
                bool frMat = fr && fr.sharedMaterials.Length == artG.frameMaterials.Length && fr.sharedMaterials[0] == artG.frameMaterials[0];
                Check(doorArt.Count == 4 && matsOk && fr && frMat && onGateShader == 0 && gateRends.Length == 5,
                      $"문 모양: 천상의 문 문틀 {(fr ? 1 : 0)}개(재질 {(frMat ? "같음" : "다름")}) + 문짝 앞뒤 {doorArt.Count}개/4(재질 {(matsOk ? "같음" : "다름")}), 코드 판 문틀 {onGateShader}개/0, 렌더러 {gateRends.Length}개/5");
                Check(Mathf.Abs(msG.y - cfg.ultGateHeight) <= 0.15f && Mathf.Abs(msG.x - cfg.ultGateHeight * 0.5f) <= 0.15f,
                      $"문짝을 문 높이 {cfg.ultGateHeight}m로 늘림 (지금 높이 {msG.y:0.00}m, 가운데 {msG.x:0.00}m)");
                float stretch = 0f;
                int mirrored = 0;
                foreach (var r in doorArt)
                {
                    var ls = r.transform.localScale;
                    stretch = Mathf.Max(stretch, Mathf.Abs(Mathf.Abs(ls.y) / Mathf.Max(Mathf.Abs(ls.x), 1e-4f) - 1f));
                    if (ls.z < 0f) mirrored++;
                }
                // A안은 문짝을 원래 비율보다 세로로 17% 늘림 (기획에서 그림 보고 고름) — 20% 넘게는 안 늘림
                Check(stretch <= 0.2f && mirrored == 2, $"문짝 세로 늘림 {stretch * 100f:0.0}% (20% 이하), 뒷면 거울 문짝 {mirrored}/2");
                if (fr)
                {
                    float wHalf = 0.5f * cfg.ultGateWidth;
                    var fl = UltLocalBounds(g.transform, fr);
                    float outer = 0.5f * (fl.max.x - fl.min.x);
                    Check(Mathf.Abs(outer - wHalf * artG.frameOuter) <= 0.01f * wHalf * artG.frameOuter && Mathf.Abs(fl.min.y) <= 0.05f,
                          $"문틀 문 구멍 반폭 = 문짝 반폭 {wHalf}m (문틀 반폭 {outer:0.00}m / 기대 {wHalf * artG.frameOuter:0.00}m ±1%), 바닥 = 문 아래 변 (차이 {fl.min.y:0.00}m)");
                    Check(Mathf.Abs(cfg.ultGateHeight - wHalf * artG.frameSpring) <= 0.3f,
                          $"문짝이 문 구멍을 채움: 문짝 높이 {cfg.ultGateHeight}m = 트레이서리 아래 끝 {wHalf * artG.frameSpring:0.0}m (±0.3m)");
                    Check(fl.min.z <= -0.5f * wHalf && fl.max.z <= 0.25f * wHalf,
                          $"문틀 몸통은 경첩 줄(z 0) 뒤: 문틀 z {fl.min.z:0.0}~{fl.max.z:0.0}m → 플레이어 쪽으로 열리는 문짝이 기둥을 안 뚫음");
                }
            }
            else if (artG)
            {
                var msG = UltDoorArtMidSize(g, artG);
                bool matsOk = true;
                foreach (var r in doorArt) matsOk &= r.sharedMaterials.Length == artG.leafMaterials.Length && r.sharedMaterials[0] == artG.leafMaterials[0];
                Check(doorArt.Count == 2 && matsOk && onGateShader == 3 && gateSupported && gateRends.Length == 5,
                      $"문 모양: 문짝 = 팀 성문 문짝 메시 2개(지금 {doorArt.Count}, 재질 {(matsOk ? "같음" : "다름")}), 문틀 3개 = 문 셰이더(맞는 것 {onGateShader}, 렌더러 {gateRends.Length}개)");
                Check(Mathf.Abs(msG.y - cfg.ultGateHeight) <= 0.15f && Mathf.Abs(msG.x - cfg.ultGateHeight * 0.5f) <= 0.15f,
                      $"성문 문짝을 문 높이 {cfg.ultGateHeight}m로 늘림 (지금 높이 {msG.y:0.00}m, 가운데 {msG.x:0.00}m)");
                // 12/9 기획 "크게 한 다음 띄워보고": 원래 비율(세로만 늘이지 않음) + 문틀이 문짝 두께 앞이라 아래서 봐도 위 가로대가 보임
                float ratioOff = 0f, doorFront = float.MinValue, frameZ = float.MaxValue;
                foreach (var r in doorArt)
                {
                    var ls = r.transform.localScale;
                    ratioOff = Mathf.Max(ratioOff, Mathf.Abs(ls.y / Mathf.Max(ls.x, 1e-4f) - 1f));
                    var mb = r.GetComponent<MeshFilter>().sharedMesh.bounds;
                    for (int ci = 0; ci < 8; ci++)
                    {
                        var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((ci & 1) == 0 ? -1f : 1f, (ci & 2) == 0 ? -1f : 1f, (ci & 4) == 0 ? -1f : 1f));
                        doorFront = Mathf.Max(doorFront, g.transform.InverseTransformPoint(r.transform.TransformPoint(corner)).z);
                    }
                }
                foreach (var r in gateRends)
                    if (r.name == "FrameTop") frameZ = Mathf.Min(frameZ, g.transform.InverseTransformPoint(r.transform.position).z);
                Check(ratioOff <= 0.02f, $"성문 문짝 원래 비율 그대로 (가로·세로 배율 차이 {ratioOff * 100f:0.0}%, 기준 2%)");
                Check(frameZ >= doorFront, $"금빛 문틀 위 가로대가 문짝 앞면보다 앞 (가로대 {frameZ:0.00}m, 문짝 앞면 {doorFront:0.00}m) — 아래서 봐도 위 가로대가 안 가려짐");
            }
            else
                Check(gateRends.Length >= 5 && onGateShader == gateRends.Length && gateSupported,
                      $"성문 문짝 에셋 없음 → 문 모양: 문틀·문짝 {gateRends.Length}개가 다 문 셰이더(BladeTrail/Healer/UltGate, 맞는 것 {onGateShader}, 지원 {(gateSupported ? "O" : "X")})");
            Check(g.LookDrop == 0f && g.LookAppear >= 0.999f, $"{cfg.ultGateDropTime}초 지나면 문 다 솟아 제자리, 다 보임 (높이 차이 {g.LookDrop:0.00}m, 보임 {g.LookAppear:0.00})");
            // 12/10 기획 "처음을 느리게": 솟는 시간 앞 40% 동안 지켜본 기록이 다 직선(시간 비율 = 솟은 비율) 아래 (처음 느림),
            //   뒤 40%는 직선 위 (끝도 부드럽게 섬). 예전 곡선(처음이 제일 빠름)은 앞부분이 직선 위라 걸린다. 시험이 늦게 오면(첫 기록이 40% 넘어) 판정 못 함으로 실패
            float rEnd = UltGate.RisePart * cfg.ultGateDropTime, depth = Mathf.Max(1e-3f, g.RiseDepth + UltGate.RiseOver);
            int early = 0, earlyAbove = 0, late = 0, lateBelow = 0;
            float worstEarly = -1f, worstLate = 1f;
            foreach (var smp in ultRiseSamples)
            {
                float tf = smp.x / rEnd, hf = (smp.y + g.RiseDepth) / depth;
                if (tf <= 0f || tf >= 1f) continue;
                if (tf <= 0.4f) { early++; if (hf >= tf) earlyAbove++; worstEarly = Mathf.Max(worstEarly, hf - tf); }
                else if (tf >= 0.6f) { late++; if (hf <= tf) lateBelow++; worstLate = Mathf.Min(worstLate, hf - tf); }
            }
            float firstT = ultRiseSamples.Count > 0 ? ultRiseSamples[0].x / rEnd : 1f;
            Check(early > 0 && earlyAbove == 0 && late > 0 && lateBelow == 0 && ultRiseMax >= 0.05f && ultRiseMax <= 1f,
                  $"문이 땅에서 처음엔 느리게 솟고 끝도 부드럽게 섬 (앞 40% 기록 {early}개 중 직선 위 {earlyAbove}개 = 0, 가장 위 {worstEarly:+0.00;-0.00}; 뒤 40% 기록 {late}개 중 직선 아래 {lateBelow}개 = 0{(early > 0 ? "" : $" — 첫 기록이 솟는 시간의 {firstT * 100f:0}%라 처음을 못 봄")}), 제자리를 살짝 넘었다 내려앉음 (제자리 위로 최대 {ultRiseMax:0.00}m, 0.05~1m)");
        }

        // 열쇠 구멍 (Task 4): 45° 안 꽂힘 → 20° 꽂힘 → 손 옮김 → 50°에서 놓고 다시 쥠 → +90°
        IEnumerator UltKeyChecks(HealerController h, HealerUlt ult)
        {
            var cfg = h.cfg;
            var p = h.Pendant;
            var k = ult.Keyhole;
            Check(k, "궁 시작 → 떠 있는 펜던트 앞에 열쇠 구멍");
            if (!k) yield break;
            Check(Vector3.Distance(k.Mouth, ult.KeyholeMouth) < 0.01f && Vector3.Angle(k.Axis, ult.Forward) < 1f,
                  $"열쇠 구멍 입구가 떠 있는 펜던트 앞 {cfg.ultKeyholeAhead}m, 홈 축 = 앞");
            {
                bool wantShield = h.barrierPrefab && h.barrierPrefab.GetComponent<HealerBarrierVisual>();
                var shield = k.Shield;
                float shH = shield && shield.shieldRenderer ? shield.shieldRenderer.bounds.size.y : -1f;
                int keyCols = k.GetComponentsInChildren<Collider>(true).Length;
                Check((wantShield ? shield && Mathf.Abs(shH - cfg.ultKeyholeHeight) <= 0.03f : true) && keyCols == 0,
                      wantShield ? $"열쇠 구멍 = 빛 방패(가드 방패 프리팹) 높이 {cfg.ultKeyholeHeight}m (지금 {shH:0.000}m), 콜라이더 0개 ({keyCols}개)"
                                 : $"가드 방패 프리팹 없음 → 열쇠 구멍은 임시 판, 콜라이더 0개 ({keyCols}개)");
                if (wantShield && shield && shield.shieldRenderer)
                {
                    var mf = shield.shieldRenderer.GetComponent<MeshFilter>();
                    var b = mf && mf.sharedMesh ? mf.sharedMesh.bounds : new Bounds();
                    Vector3 lo = Vector3.one * float.MaxValue, hi = Vector3.one * float.MinValue;
                    for (int i = 0; i < 8; i++)
                    {
                        var c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                        var l = k.transform.InverseTransformPoint(shield.shieldRenderer.transform.TransformPoint(c));
                        lo = Vector3.Min(lo, l); hi = Vector3.Max(hi, l);
                    }
                    Vector3 mid = (lo + hi) * 0.5f;
                    float slotZ = k.SlotRenderer ? k.SlotRenderer.transform.localPosition.z : 0f;
                    Check(Mathf.Abs(mid.x) <= 0.01f && Mathf.Abs(mid.y) <= 0.01f && lo.z >= slotZ + 0.01f,
                          $"방패 가운데 = 홈 입구 (옆 {mid.x * 100f:0.0}cm, 위 {mid.y * 100f:0.0}cm, 1cm 안), 방패 앞면이 홈 판 뒤 1cm 넘게 (홈 판 {slotZ * 100f:0.0}cm, 방패 앞면 {lo.z * 100f:0.0}cm)");
                    int sq = k.SlotRenderer && k.SlotRenderer.sharedMaterial ? k.SlotRenderer.sharedMaterial.renderQueue : -1;
                    int bq = shield.shieldRenderer.sharedMaterial ? shield.shieldRenderer.sharedMaterial.renderQueue : -1;
                    Check(sq > bq && bq > 0, $"홈은 방패보다 나중에 그림 (방패에 안 덮임: 홈 {sq}, 방패 {bq})");
                }
            }
            yield return rig.UltGrabFloat(rig.L);
            bool held = p.HeldBy(rig.L.ix);
            yield return rig.UltInsert(rig.L, 45f);
            Transform vis45 = p.visual ? p.visual.transform : p.transform;
            float tilt45 = Vector3.Angle(vis45.up, k.Axis);
            float dist45 = Vector3.Distance(vis45.position + vis45.up * cfg.ultPendantTop, k.Mouth);
            Debug.Log($"[SelfTest] 정보 열쇠: 45° 입구 10cm 앞 실제 {rig.LastInsertTilt:0.0}°·{rig.LastInsertStandoff * 100f:0.0}cm, 다 댄 뒤 {tilt45:0.0}°·{dist45 * 100f:0.0}cm, 꽂힘 {k.Inserted}");
            yield return new WaitForSeconds(0.2f);
            Check(held && !k.Inserted && dist45 <= cfg.ultInsertZone && tilt45 > cfg.ultInsertAngle,
                  $"떠 있는 펜던트를 쥐고 45° 기울여 입구에 대면 안 꽂힘 (쥠 {(held ? "O" : "X")}, 꼭대기↔입구 {dist45 * 100f:0.0}cm ≤ {cfg.ultInsertZone * 100f:0}cm, 기울기 {tilt45:0.0}°)");
            yield return rig.UltInsert(rig.L, 20f);
            float t = 0f;
            for (; t < 0.2f && !k.Inserted; t += Time.deltaTime) yield return null;
            Check(k.Inserted && k.Turner == h.LeftHand, $"20° 기울여 대면 꽂힘, 꽂은 손 = 왼손 (다 댄 뒤 {t:0.00}초 더 기다림, 입구 10cm 앞 실제 기울기 {rig.LastInsertTilt:0.0}°)");
            if (!k.Inserted) yield break;
            yield return new WaitForSeconds(cfg.ultInsertSnapTime + 0.05f);
            float SlotOff()
            {
                Transform vv = p.visual ? p.visual.transform : p.transform;
                float d = Vector3.Angle(Vector3.ProjectOnPlane(vv.right, k.Axis), Vector3.ProjectOnPlane(k.SlotLong, k.Axis));
                return Mathf.Min(d, 180f - d);   // 홈은 앞뒤가 같다
            }
            float slotOff0 = SlotOff();
            Check(slotOff0 <= 10f, $"꽂히면 홈 긴 쪽이 펜던트 팔(그림 +X) 쪽으로 맞춰짐 (어긋남 {slotOff0:0}°)");

            Vector3 handBody = rig.L.pos;
            yield return rig.Move(rig.L, handBody + new Vector3(0f, 0f, -0.1f), 0.2f);
            yield return new WaitForSeconds(0.1f);
            float off = Vector3.Distance(p.transform.position, k.SlotPose(k.Angle).position);
            Check(off <= 0.005f && p.HeldBy(rig.L.ix), $"꽂힌 채 손을 10cm 옮겨도 펜던트는 홈 자리 (어긋남 {off * 1000f:0.0}mm)");
            yield return rig.Move(rig.L, handBody, 0.2f);

            // Review Focus 4: 놓았다 다시 쥐면 이어서 돌림
            yield return rig.UltTwist(rig.L, 50f, 0.5f);
            yield return null;
            float a50 = k.Angle;
            float fill50 = k.SlotFill;
            float slotOff50 = SlotOff();
            Check(slotOff50 <= 10f, $"돌리는 동안 홈도 펜던트와 같이 돈다 ({a50:0}°에서 어긋남 {slotOff50:0}°)");
            rig.L.gripToggle = false;
            yield return new WaitForSeconds(0.3f);
            Check(Mathf.Abs(fill50 - a50 / cfg.ultTwistAngle) <= 0.03f && Mathf.Abs(k.SlotFill - Mathf.Abs(k.Angle) / cfg.ultTwistAngle) <= 0.03f,
                  $"홈 테두리 금빛 = 각도/{cfg.ultTwistAngle:0}: {a50:0}°에서 {fill50:0.00}, 놓은 뒤 {k.SlotFill:0.00}");
            off = Vector3.Distance(p.transform.position, k.SlotPose(k.Angle).position);
            Check(Mathf.Abs(a50 - 50f) <= 2f && Mathf.Abs(k.Angle - 50f) <= 2f && off <= 0.005f && p.HandCount == 0 && ult.Phase == UltPhase.Gate,
                  $"50°에서 놓음 → 50±2° 유지, 홈 자리 (돌린 {a50:0.0}°, 놓은 뒤 {k.Angle:0.0}°, 어긋남 {off * 1000f:0.0}mm, {ult.Phase})");
            rig.L.gripToggle = true;
            yield return new WaitForSeconds(0.1f);
            bool regrab = p.HeldBy(rig.L.ix);
            yield return rig.UltTwist(rig.L, 40f, 0.4f);
            for (t = 0f; t < 0.3f && ult.Phase == UltPhase.Gate; t += Time.deltaTime) yield return null;
            if (ult.Phase == UltPhase.Chained) StartCoroutine(WatchCoil(ult));
            yield return null;
            float flash90 = k ? k.SlotFlash : -1f, chainedAt = Time.time;
            Check(regrab && ult.Phase == UltPhase.Chained && ult.KeyHand == h.LeftHand && h.Gauge <= 0.001f,
                  $"다시 쥐고 +40° → 90° 완성: Chained, 돌린 손 = 왼손, 게이지 0 (다시 쥠 {(regrab ? "O" : "X")}, {ult.Phase}, 게이지 {h.Gauge:0})");
            float t0 = Time.time;
            while (!p.Seated && Time.time - t0 < 0.5f) yield return null;
            yield return new WaitForSeconds(0.1f);
            Check(p.Seated && !p.HeldBy(rig.L.ix) && !h.LeftHand.IsLit && !h.RightHand.IsLit && rig.L.Grip,
                  $"90°에서 펜던트가 손에서 빠져 0.5초 안에 가슴, 그립 쥔 채인데 다시 안 잡고 빛도 안 생김 ({Time.time - t0:0.00}초, 가슴 {(p.Seated ? "O" : "X")})");
            float waitFlash = cfg.ultKeyFlashTime + 0.05f - (Time.time - chainedAt);
            if (waitFlash > 0f) yield return new WaitForSeconds(waitFlash);
            Check(flash90 > 0.5f && k && k.SlotFlash == 0f && k.SlotFill >= 0.999f,
                  $"90° 철컥 → 홈 번쩍(바로 뒤 {flash90:0.00}) → {cfg.ultKeyFlashTime}초 뒤 꺼짐({(k ? k.SlotFlash : -1f):0.00}), 테두리는 다 찬 채({(k ? k.SlotFill : -1f):0.00})");
        }

        // 사슬 (Task 5): 감김 → 쥔 채 재끼기 안 됨 → 다시 쥐면 팽팽 → 천천히 당김 안 됨 → 풀면 느슨·또 쥐면 팽팽 → 가슴 펜던트 옆 그립 → 재낌 → 열림·Finale
        IEnumerator UltChainChecks(HealerController h, HealerUlt ult)
        {
            var cfg = h.cfg;
            var c = ult.Chains;
            int wantStrands = UltExpectedStrands(cfg);
            Check(c && c.StrandCount == wantStrands && c.Wrist == h.LeftHand.HandTransform && ult.KeyHand == h.LeftHand,
                  $"90° 직후 사슬 {wantStrands}가닥이 돌린 손(왼손)에 (가닥 {(c ? c.StrandCount : 0)})");
            if (!c) yield break;
            {
                // 12/9 기획 "사슬이 한번에 다 오는게 아니라 1~2개씩 무작위로 와서 묶으면 좋겠어"
                var starts = new List<float>();
                for (int si = 0; si < c.StrandCount; si++) starts.Add(c.StrandStart(si));
                starts.Sort();
                int groups = 0, maxGroup = 0, run = 0;
                float prev = -1f;
                foreach (float s in starts) { if (s - prev > 0.01f) { groups++; run = 1; } else run++; maxGroup = Mathf.Max(maxGroup, run); prev = s; }
                for (float t = 0f; t < 3f && ultCoiledAt < 0f; t += Time.deltaTime) yield return null;
                yield return null;
                // 가닥마다 처음 보인 때가 제 출발 뒤 두 프레임(+0.02초) 안: 출발 전엔 안 보이고, 출발하면 바로 보임
                float tol = 2f * ultSeenDtMax + 0.02f, worst = 0f;
                int onTime = 0;
                var seen = new System.Text.StringBuilder();
                for (int si = 0; si < c.StrandCount; si++)
                {
                    float fs = ultFirstSeen != null && si < ultFirstSeen.Length ? ultFirstSeen[si] : -1f;
                    float d = fs >= 0f ? fs - c.StrandStart(si) : 99f;
                    worst = Mathf.Max(worst, Mathf.Abs(d));
                    if (d >= -0.001f && d <= tol) onTime++;
                    seen.Append($"{si}:{c.StrandStart(si):0.00}→{fs:0.00} ");
                }
                float last = starts.Count > 0 ? starts[starts.Count - 1] : -1f, first = starts.Count > 0 ? starts[0] : -1f;
                Check(maxGroup <= 2 && groups >= 3 && first <= 0.001f && Mathf.Abs(last - cfg.ultChainStagger) <= 0.01f && onTime == c.StrandCount,
                      $"사슬이 한꺼번에 안 오고 1~2가닥씩 차례로 ({cfg.ultChainStagger}초에 걸쳐 묶음 {groups}개, 가장 큰 묶음 {maxGroup}가닥, 처음 {first:0.00}초·마지막 {last:0.00}초; 가닥 출발→처음 보인 때(사슬 생긴 뒤 초) {seen}— 제때 {onTime}/{c.StrandCount}, 허용 {tol:0.000}초)");
            }
            float coil = ultCoiledAt >= 0f ? ultCoiledAt - ultChainedAt : -1f;
            float want = cfg.ultChainStagger + cfg.ultChainFlyTime + cfg.ultChainCoilTime;
            float far = 0f;
            for (int si = 0; si < c.StrandCount; si++) far = Mathf.Max(far, Vector3.Distance(c.StrandTip(si), c.CoilCenter));
            Check(coil >= want - 0.1f && coil <= want + 0.15f && far <= c.CoilRadius + 0.04f && !ult.Taut && !c.Taut,
                  $"사슬이 {want:0.0}초 뒤 다 감김, 끝이 손목 감김 위, 느슨 (감김 {coil:0.00}초, 손목 가운데에서 최대 {far * 100f:0.0}cm / 감는 반지름 {c.CoilRadius * 100f:0.0}cm, 팽팽 {ult.Taut})");
            yield return UltChainLookChecks(h, c);

            bool held = rig.L.Grip;
            ultPulseMax = 0f;
            StartCoroutine(UltWatchPulse(c, 1.1f));
            yield return rig.UltYank(rig.L, 0.3f, 0.15f);
            yield return new WaitForSeconds(0.3f);
            Check(held && !ult.Taut && ult.Phase == UltPhase.Chained && MaxLeafAngle(ult.Gate) <= 1f,
                  $"돌릴 때부터 그립 쥔 채 재낌(0.3m/0.15초) → 문 안 열림 (팽팽 {ult.Taut}, 문짝 {MaxLeafAngle(ult.Gate):0.0}도, {ult.Phase})");

            Check(ultPulseMax >= 0.8f, $"느슨한 동안 사슬이 {cfg.ultSlackPulse}초마다 빛 맥박 (1.1초 동안 최대 {ultPulseMax:0.00})");
            yield return rig.UltRegrip(rig.L);
            Check(ult.Taut && c.Taut, $"그립 놓았다(0) 다시 쥠(1) → 사슬 팽팽 (팽팽 {ult.Taut})");
            yield return null;
            float sagT = UltSag(c, c.StrandCount / 2, out _, out _);
            Check(sagT <= 0.02f, $"팽팽 → 사슬 긴 구간이 곧게 (줄에서 최대 {sagT * 100f:0.0}cm)");
            // 12/10 14가닥: 곧게 펴지면 빠진 점 = 붙은 자리 배치의 닮은꼴이라 긴 구간 전체가 어느 눈에서도 안 엇갈려야 한다
            if (h.Head)
            {
                var swT = System.Diagnostics.Stopwatch.StartNew();
                int crossT = UltScreenCrossings(h.Head, c, 1000f, 0f, out string pairsT);
                swT.Stop();
                Check(crossT == 0, $"팽팽 → 빠진 점~붙은 자리 화면에서 만나는 가닥 쌍 {crossT}{pairsT} = 0 (재는 데 {swT.ElapsedMilliseconds}ms)");
                // 이 계산이 한 프레임을 길게 만들면 바로 다음 천천히 당김(Move가 Time.deltaTime으로 손을 옮김)이 한 번에 튀어 재끼기로 읽힌다 → 두 프레임 흘려보냄
                yield return null;
                yield return null;
            }

            yield return rig.UltYank(rig.L, 0.3f, 0.3f);
            yield return new WaitForSeconds(0.3f);
            Check(ult.Taut && ult.Phase == UltPhase.Chained && MaxLeafAngle(ult.Gate) <= 1f,
                  $"팽팽한 채 천천히 당김(0.3m/0.3초 = 1.0m/s, 기준 {cfg.ultYankSpeed}m/s) → 안 열림 (문짝 {MaxLeafAngle(ult.Gate):0.0}도, {ult.Phase})");

            rig.L.gripToggle = false;
            yield return new WaitForSeconds(0.1f);
            bool slack = !ult.Taut && !c.Taut;
            rig.L.gripToggle = true;
            yield return new WaitForSeconds(0.1f);
            Check(slack && ult.Taut, $"팽팽 뒤 그립 풂 → 느슨, 또 쥠 → 팽팽 (푼 뒤 느슨 {(slack ? "O" : "X")}, 지금 팽팽 {ult.Taut})");

            // Review Focus 5: 사슬 단계에 가슴 펜던트 옆에서 다른 손 그립
            var p = h.Pendant;
            rig.R.gripToggle = false;
            yield return rig.Move(rig.R, rig.ToBody(p.transform.position), 0.3f);
            yield return null;
            rig.R.gripToggle = true;
            yield return new WaitForSeconds(0.3f);
            Check(p.Seated && p.HandCount == 0 && !p.HeldBy(rig.R.ix) && !h.RightHand.IsLit,
                  $"사슬 단계에 가슴 펜던트 옆에서 오른손 그립 → 펜던트 안 잡힘, 빛 안 생김 (쥔 손 {p.HandCount}, 가슴 {(p.Seated ? "O" : "X")})");
            rig.R.gripToggle = false;
            yield return rig.Move(rig.R, rig.R.rest, 0.25f);
        }

        // 마무리: 팽팽한 채 재낌 → 네 문 열림·Finale → 문 범위 안 적 묶기 → 문 닫힘 → 흐려짐 → Idle·부품 없음 → 평소 기술 → 다시 채우면 또 시작
        IEnumerator UltFinaleChecks(HealerController h, HealerUlt ult, HealerTestDummy front)
        {
            var cfg = h.cfg;
            var g = ult.Gate;
            var ring = ult.Gates;
            var key = ult.Keyhole;
            var chains = ult.Chains;
            if (!g) { Check(false, "마무리 시험: 문이 없음"); yield break; }
            var temps = new List<GameObject>();
            var near = UltTempDummy("UltTestBindNear", ring.Center + Flat(g.BottomCenter - ring.Center).normalized * 5f + Vector3.Cross(Vector3.up, g.Facing) * 1.5f, temps, 1000f);
            Physics.SyncTransforms();
            float nearHit = 0f;
            int nearCount = 0;
            var prevDeal = HealerCombat.DealDamage;
            HealerCombat.DealDamage = (c, a, pt) => { bool ok = prevDeal(c, a, pt); if (ok && c && c.GetComponentInParent<HealerTestDummy>() == near) { nearHit += a; nearCount++; } return ok; };
            try
            {
                bool tautBefore = ult.Taut;
                var ancClosed = new List<Vector3>();   // 닫혔을 때 붙은 자리: 문 로컬 x 부호로 고른 문짝의 로컬
                var ancLeaf = new List<Transform>();
                for (int si = 0; chains && si < chains.StrandCount; si++)
                {
                    var an = chains.StrandAnchor(si);
                    var lf = g.transform.InverseTransformPoint(an).x < 0f ? g.LeftLeaf : g.RightLeaf;
                    ancLeaf.Add(lf ? lf.transform : g.transform);
                    ancClosed.Add(ancLeaf[si].InverseTransformPoint(an));
                }
                float y0 = Time.time, openAt = -1f, brokeAt = -1f, moveAt = -1f;
                StartCoroutine(UltWatchBreak(chains, h.Head, cfg));
                StartCoroutine(rig.UltYank(rig.L, 0.3f, 0.15f));
                for (float t = 0f; t < 1.5f; t += Time.deltaTime)
                {
                    if (brokeAt < 0f && chains && chains.Broken) brokeAt = Time.time;
                    if (moveAt < 0f && MaxLeafAngle(g) > 1f) moveAt = Time.time;
                    if (g && g.IsOpen) { openAt = Time.time - y0; break; }
                    yield return null;
                }
                float fadeAtOpen = chains ? chains.Fade : -1f;
                // 12/10 기획 "사슬 위치는 문에만": 열린 뒤에도 붙은 자리가 제 문짝 로컬에서 그대로 (문틀에 붙었으면 60° 열릴 때 문짝 로컬로 수 m 어긋남)
                float maxSlip = 0f;
                for (int si = 0; chains && si < ancClosed.Count && si < chains.StrandCount; si++)
                    maxSlip = Mathf.Max(maxSlip, Vector3.Distance(ancLeaf[si].InverseTransformPoint(chains.StrandAnchor(si)), ancClosed[si]));
                Check(openAt >= 0f && ancClosed.Count > 0 && maxSlip <= 0.02f,
                      $"문이 열려도 사슬 붙은 자리는 제 문짝에 붙은 그대로 (문짝 로컬에서 가장 많이 어긋난 가닥 {maxSlip * 100f:0.0}cm / 2cm 이하, 덜 열린 문짝 {g.MinOpenAngle:0}°)");
                Check(brokeAt >= 0f && (moveAt < 0f || brokeAt <= moveAt),
                      $"재끼는 순간 사슬이 끊어짐 — 문짝이 움직이기 전에 (끊긴 때 {(brokeAt >= 0f ? brokeAt - y0 : -1f):0.00}초, 문짝 1° 넘은 때 {(moveAt >= 0f ? moveAt - y0 : -1f):0.00}초)");
                Check(openAt >= 0f && fadeAtOpen >= 0f && fadeAtOpen <= 0.5f,
                      $"문이 열릴 때 끊긴 사슬은 이미 반 넘게 흐려짐 (진하기 {fadeAtOpen:0.00} / 0.5 이하, 끊긴 뒤 {(brokeAt >= 0f ? Time.time - brokeAt : -1f):0.00}초)");
                yield return null;
                float finaleAt = Time.time;
                Check(tautBefore && openAt >= 0f && openAt <= 1f && ult.Phase == UltPhase.Finale,
                      $"팽팽한 채 재낌(0.3m/0.15초) → 1초 안에 두 문짝 {cfg.ultOpenAngle}도 넘음 → Finale (열린 때 {openAt:0.00}초, {ult.Phase})");
                int openGates = 0;
                foreach (var q in ring.Gates) if (q && q.ShownAngle >= cfg.ultOpenAngle - 5f) openGates++;
                var bind = ult.Bind;
                bool bound = false;
                if (bind) foreach (var t in bind.Targets) bound |= t.root == near.transform;
                Check(openGates == 4 && bind && bound && !h.LeftHand.UltLock && !h.RightHand.UltLock && !ult.Keyhole && h.Gauge <= 0.001f,
                      $"재끼면 네 문이 같이 열리고 묶기 시작, 손은 자유, 열쇠 구멍은 흩어짐 (열린 문 {openGates}/4, 묶기 {(bind ? "O" : "X")}, 문 앞 적 묶임 {(bound ? "O" : "X")}, 손 잠금 {(h.LeftHand.UltLock || h.RightHand.UltLock ? "켜짐" : "꺼짐")})");
                var bindChains = ult.BindChains;
                Check(bindChains && bindChains.StrandCount >= 24, $"문이 열리면 묶는 사슬이 나옴 ({(bindChains ? bindChains.StrandCount : 0)}가닥)");
                bool litByItself = false;
                bool gripHeld = rig.L.Grip;
                while (Time.time - finaleAt < 1f) { litByItself |= h.LeftHand.IsLit || h.RightHand.IsLit; yield return null; }
                Check(gripHeld && rig.L.Grip && !litByItself, $"재낄 때 쥔 그립을 그대로 쥐고 있어도 1초 동안 빛이 저절로 안 켜짐 (쥔 채 {(gripHeld && rig.L.Grip ? "O" : "X")}, 켜짐 {(litByItself ? "O" : "X")})");
                while (ubBrokeAt >= 0f && Time.time - ubBrokeAt < 0.5f * cfg.ultChainBreakTime + 0.05f) yield return null;
                int nStr = chains ? chains.StrandCount : -1;
                Check(ubOnePoint == nStr && ubAttached == nStr && ubSepMin >= 3f,
                      $"끊긴 뒤 0.15초: 가닥마다 한 군데만 끊김(문에서 30~65% 지점, 눈에서 가운데쯤 보이게), 두 토막은 문짝·손목에 매달린 채, 눈에서 두 끊긴 끝이 옆으로 벌어짐 (한 군데 끊긴 가닥 {ubOnePoint}/{nStr}, 매달린 가닥 {ubAttached}/{nStr}, 두 끝 사이 최소 {ubSepMin:0.0}° / 3° 이상)");
                Check(ubFadeMid >= 0.3f && ubFadeMid <= 0.7f && ubQueueMid >= 3000 && ubScaleMid >= 0.9f * UltChains.LinkSizeFar,
                      $"끊긴 뒤 {0.5f * cfg.ultChainBreakTime:0.00}초: 반쯤 흐려짐, 고리 크기는 그대로 — 와르르 줄어들지 않음 (진하기 {ubFadeMid:0.00} / 0.3~0.7, 그리기 순서 {ubQueueMid} / 3000 이상 반투명, 가장 큰 고리 {ubScaleMid * 100f:0.0}cm / {0.9f * UltChains.LinkSizeFar * 100f:0.0}cm 이상)");
                float waitBreak = brokeAt + cfg.ultChainBreakTime + 0.05f - Time.time;
                if (waitBreak > 0f) yield return new WaitForSeconds(waitBreak);
                Check(brokeAt >= 0f && chains && chains.LinkCount == 0 && ult.Chains == chains && ult.Phase == UltPhase.Finale,
                      $"끊긴 사슬 조각은 {cfg.ultChainBreakTime}초 뒤 다 사라지고, 사슬 물체는 궁 끝까지 남음 (고리 {(chains ? chains.LinkCount : -1)}개, 물체 {(chains ? "O" : "X")}, {ult.Phase})");
                while (Time.time - finaleAt < cfg.ultBindTime + 0.1f) yield return null;
                Check(nearCount == 10 && Mathf.Abs(nearHit - HealerConfig.At(cfg.slashDamage, 1) * cfg.ultBindDamageMul) <= 0.01f,
                      $"궁 흐름: 문 앞 적이 {cfg.ultBindTime:0}초 동안 10번, 모두 1단계 평타 × {cfg.ultBindDamageMul:0} (맞은 횟수 {nearCount}, 합 {nearHit:0.#})");
                while (Time.time - finaleAt < cfg.ultBindTime + cfg.ultGateCloseTime + 0.05f) yield return null;
                float widest = 0f;
                foreach (var q in ring.Gates) if (q) widest = Mathf.Max(widest, q.ShownAngle);
                Check(g && widest <= 10f, $"묶기가 끝나면 {cfg.ultGateCloseTime}초에 네 문이 닫힘 (가장 열린 문짝 {widest:0}° / 10° 이하)");
                while (Time.time - finaleAt < cfg.ultBindTime + cfg.ultGateCloseTime + cfg.ultDissolveTime + 0.2f) yield return null;
                Check(ult.Phase == UltPhase.Idle && !ult.Gates && !ult.Gate && !ult.Keyhole && !ult.Chains && !ult.Bind && !bind && !ult.BindChains && !bindChains && !g && !ring && !key && !chains && h.Gauge <= 0.001f,
                      $"닫힌 뒤 {cfg.ultDissolveTime}초에 흐려지고 Idle, 문·열쇠 구멍·사슬·묶기 없음, 게이지 0 ({ult.Phase}, 문 {(g ? "남음" : "없음")}, 게이지 {h.Gauge:0})");
            }
            finally
            {
                HealerCombat.DealDamage = prevDeal;
                foreach (var go in temps) if (go) Destroy(go);
            }
            yield return AfterUltChecks(h, ult, "궁 끝난 뒤");

            yield return UltFreeHandChecks(h, ult);
        }

        // 묶는 동안 손은 자유 (Review Focus 3). 시험이 5초보다 길어서 묶는 시간을 40초로 늘려 두고 본다
        IEnumerator UltFreeHandChecks(HealerController h, HealerUlt ult)
        {
            var cfg = h.cfg;
            float keep = cfg.ultBindTime;
            var temps = new List<GameObject>();
            var prevDeal = HealerCombat.DealDamage;
            SaveDummies();
            foreach (var (d, _, _) in dummySaved) if (d) d.gameObject.SetActive(false);
            try
            {
                cfg.ultBindTime = 40f;
                var foe = UltTempDummy("UltTestFreeHandFoe", new Vector3(rig.BodyPos.x, h.Origin.position.y, rig.BodyPos.z) + Flat(rig.BodyYaw * Vector3.forward).normalized * 5f, temps, 100000f);
                Physics.SyncTransforms();
                int foeHits = 0;
                HealerCombat.DealDamage = (c, a, pt) => { bool ok = prevDeal(c, a, pt); if (ok && c && c.GetComponentInParent<HealerTestDummy>() == foe) foeHits++; return ok; };
                yield return rig.UltFull();
                Check(rig.LastUltFullFinale, "게이지 다시 채우면 궁 다시 시작됨 (U 키 궁 전체: 감싸기 → 열쇠 → 사슬 → 재끼기 → Finale)");
                if (ult.Phase != UltPhase.Finale) yield break;
                rig.keepUlt = true;
                yield return AfterUltChecks(h, ult, "묶는 동안", UltPhase.Finale);

                h.SetGauge(0f);
                int n0 = foeHits;
                yield return new WaitForSeconds(1.2f);
                float gaugeBind = h.Gauge;
                int bindHits = foeHits - n0;
                int s0 = slashes, hit0 = hits;
                yield return SlashTracked();
                yield return new WaitForSeconds(0.2f);
                Check(bindHits >= 2 && gaugeBind <= 0.001f && slashes == s0 + 1 && hits > hit0 && Mathf.Abs(h.Gauge - cfg.gaugeOnHit * cfg.gaugeGainMul) <= 0.001f,
                      $"묶는 피해로는 게이지 안 참, 그동안 맞힌 검기는 평소처럼 +{cfg.gaugeOnHit * cfg.gaugeGainMul} (묶는 피해 {bindHits}번에 게이지 {gaugeBind:0.#}, 검기 {slashes - s0}번 뒤 {h.Gauge:0.#})");

                var ring = ult.Gates;
                yield return rig.UltPrep(rig.L, rig.R);
                bool full = h.Gauge >= cfg.gaugeMax - 0.001f && h.Pendant.HeldBy(rig.L.ix) && h.RightHand.IsLit;
                yield return rig.UltWrap(rig.R, 0, 1.2f);
                Check(full && ult.Phase == UltPhase.Finale && ult.Gates == ring && ring,
                      $"묶는 동안 게이지를 다 채우고 감싸도 새 궁은 안 시작됨 (준비 {(full ? "O" : "X")}, {ult.Phase})");
                rig.keepUlt = false;

                var bind = ult.Bind;
                var boundChains = ult.BindChains;
                bool had = bind && ring && boundChains;
                bool held = h.Pendant.HeldBy(rig.L.ix);
                ult.enabled = false;
                int n1 = foeHits;
                yield return null;
                Check(had && !ring && !bind && !ult.Bind && !boundChains && !h.LeftHand.UltLock && ult.Phase == UltPhase.Idle, $"묶는 도중 HealerUlt 끄기 → 문·묶기 바로 없어짐, 잠금 없음 ({ult.Phase})");
                yield return new WaitForSeconds(1.2f);
                Check(foeHits == n1, $"끈 뒤로는 묶는 피해 없음 (1.2초 동안 {foeHits - n1}번)");
                ult.enabled = true;
            }
            finally
            {
                rig.keepUlt = false;
                cfg.ultBindTime = keep;
                ult.enabled = true;
                HealerCombat.DealDamage = prevDeal;
                foreach (var go in temps) if (go) Destroy(go);
                RestoreDummies();
            }
            yield return rig.UltReset();

            // 묶기가 끝날 때 펜던트를 쥐고 있어도 손에서 안 빠진다 (취소 길은 쥔 손을 놓게 한다)
            float keepT = cfg.ultBindTime;
            try
            {
                cfg.ultBindTime = 4f;
                yield return rig.UltFull();
                rig.keepUlt = true;
                yield return rig.UltPrep(rig.L, rig.R);
                bool before = h.Pendant.HeldBy(rig.L.ix) && ult.Phase != UltPhase.Idle;
                for (float t = 0f; t < 8f && ult.Phase != UltPhase.Idle; t += Time.deltaTime) yield return null;
                Check(before && ult.Phase == UltPhase.Idle && h.Pendant.HeldBy(rig.L.ix), $"묶는 동안 쥔 펜던트는 궁이 끝나도 손에 그대로 (끝나기 전 쥠 {(before ? "O" : "X")}, 끝난 뒤 쥠 {(h.Pendant.HeldBy(rig.L.ix) ? "O" : "X")}, {ult.Phase})");
            }
            finally { cfg.ultBindTime = keepT; rig.keepUlt = false; }
            yield return rig.UltReset();
        }

        // 12/10 묶기 판정 (계획 2차 Task 2): 문과 묶기만 세워서 본다 (궁 흐름 X)
        IEnumerator UltBindChecks(HealerController h)
        {
            var cfg = h.cfg;
            SaveDummies();
            foreach (var (d, _, _) in dummySaved) d.gameObject.SetActive(false);
            Vector3 eye = h.Head.position, fwd = Flat(h.Head.forward).normalized, right = Vector3.Cross(Vector3.up, fwd);
            Vector3 feet = new Vector3(eye.x, h.Origin ? h.Origin.position.y : eye.y - 1.6f, eye.z);
            var temps = new List<GameObject>();
            var log = new Dictionary<HealerTestDummy, List<(float at, float a)>>();
            var stag = new List<(Transform t, float s)>();
            var heals = new List<float>();
            var (prevDeal, prevStag, prevHeal) = (HealerCombat.DealDamage, HealerCombat.Stagger, HealerCombat.HealPlayer);
            float keepDamage = cfg.slashDamage[1], keepDt = Time.maximumDeltaTime;
            UltFourGates ring = null;
            UltBind bind = null;
            int N(HealerTestDummy d) => log.TryGetValue(d, out var l) ? l.Count : 0;
            float Total(HealerTestDummy d) { float t = 0f; if (log.TryGetValue(d, out var l)) foreach (var x in l) t += x.a; return t; }
            HealerCombat.DealDamage = (c, a, pt) =>
            {
                bool ok = prevDeal(c, a, pt);
                var d = c ? c.GetComponentInParent<HealerTestDummy>() : null;
                if (ok && d) { if (!log.TryGetValue(d, out var l)) log[d] = l = new List<(float, float)>(); l.Add((Time.time, a)); }
                return ok;
            };
            HealerCombat.Stagger = (t, sec) => stag.Add((t, sec));
            HealerCombat.HealPlayer = a => heals.Add(a);
            try
            {
                var ahead = UltTempDummy("BindAhead", feet + fwd * 6f, temps, 1000f);
                var back = UltTempDummy("BindBack", feet - fwd * 6f, temps, 1000f);
                var side = UltTempDummy("BindSide", feet + right * 9f, temps, 1000f);
                var sight = new GameObject("Sight");   // 팀 적처럼 큰 감지 트리거가 달린 적
                sight.transform.SetParent(side.transform, false);
                var sightCol = sight.AddComponent<SphereCollider>();
                sightCol.radius = 8f;
                sightCol.isTrigger = true;
                var far = UltTempDummy("BindFar", feet + fwd * 12f + right * 3f, temps, 1000f);
                var high = UltTempDummy("BindHigh", feet - right * 5f + Vector3.up * 8f, temps, 1000f);
                var twin = UltTempDummy("BindTwin", feet + (fwd - right) * 4f, temps, 1000f);
                var twinArm = new GameObject("Arm");
                twinArm.transform.SetParent(twin.transform, false);
                twinArm.AddComponent<SphereCollider>().radius = 0.4f;
                var weak = UltTempDummy("BindWeak", feet + (fwd + right) * 4f, temps);
                var gone = UltTempDummy("BindGone", feet - (fwd + right) * 4f, temps, 1000f);
                var late = UltTempDummy("BindLate", feet + right * 14f + fwd * 2f, temps, 1000f);
                Physics.SyncTransforms();
                ring = UltFourGates.Spawn(h, eye, fwd);
                bind = UltBind.Spawn(h, ring);
                float t0 = Time.time;
                int ticked = 0;
                bind.Ticked += _ => ticked++;
                int bound0 = bind.Targets.Count;
                bool weakFree = false, lateIn = false;
                for (; Time.time - t0 < cfg.ultBindTime + 0.3f;)
                {
                    if (!lateIn && Time.time - t0 >= 1f) { lateIn = true; late.transform.position = feet + right * 5f + fwd * 2f + Vector3.up * 0.9f; }
                    if (gone && N(gone) >= 2) Destroy(gone.gameObject);
                    if (!weakFree && N(weak) >= 4) foreach (var t in bind.Targets) if (t.body && t.root == weak.transform) weakFree = t.Released;
                    yield return null;
                }
                float want = HealerConfig.At(cfg.slashDamage, 1) * cfg.ultBindDamageMul;
                bool three = true;
                foreach (var d in new[] { ahead, back, side }) three &= N(d) == 10 && Mathf.Abs(Total(d) - want) <= 0.01f;
                Check(bound0 == 6 && three && N(far) == 0 && N(high) == 0,
                      $"묶기: 앞·뒤 6m, 옆 9m 적은 10번씩 합 {want:0} (평타 {HealerConfig.At(cfg.slashDamage, 1):0} × {cfg.ultBindDamageMul:0}), 12m·8m 위 적은 0번 (묶인 적 {bound0}/6, 앞 {N(ahead)}번 {Total(ahead):0.#}, 뒤 {N(back)}번, 옆 {N(side)}번, 12m {N(far)}번, 위 {N(high)}번)");
                float first = N(ahead) > 0 ? log[ahead][0].at - t0 : -1f, last = N(ahead) > 0 ? log[ahead][N(ahead) - 1].at - t0 : -1f;
                Check(Mathf.Abs(first - cfg.ultBindTick) <= 0.1f && Mathf.Abs(last - cfg.ultBindTime) <= 0.1f && bind.Done && bind.Ticks == 10 && ticked == 10,
                      $"묶기: 첫 피해 {first:0.00}초 / {cfg.ultBindTick}, 마지막 {last:0.00}초 / {cfg.ultBindTime}, 끝남 {bind.Done}, 박자 {bind.Ticks}·알림 {ticked} / 10");
                int aheadStag = 0;
                bool five = stag.Count > 0;
                foreach (var (t, sec) in stag) { if (t == ahead.transform) aheadStag++; five &= Mathf.Approximately(sec, cfg.ultBindTime); }
                Check(stag.Count == 6 && aheadStag == 1 && five, $"묶기: 묶인 적마다 멈춤 한 번, {cfg.ultBindTime}초 (멈춤 {stag.Count}번 / 6, 앞 적 {aheadStag}번)");
                float healSum = 0f;
                foreach (float a in heals) healSum += a;
                Check(heals.Count == 10 && Mathf.Abs(healSum - cfg.ultBindHeal) <= 0.01f, $"묶기: 회복 10번 합 {cfg.ultBindHeal:0} ({heals.Count}번, {healSum:0.#})");
                Check(N(twin) == 10, $"묶기: 콜라이더 둘 달린 적도 박자마다 한 번 ({N(twin)}번 / 10)");
                Check(N(weak) == 4 && weakFree && weak.Health >= 99f, $"묶기: 체력 100 적은 4번째에 죽어 풀리고, 3초 뒤 살아나도 다시 안 맞음 (맞은 횟수 {N(weak)}, 풀림 {(weakFree ? "O" : "X")}, 지금 체력 {weak.Health:0})");
                Check(!gone && N(back) == 10, "묶기: 묶인 적 하나가 도중에 사라져도 다른 적은 끝까지 맞음");
                Check(lateIn && N(late) == 0, $"묶기: 문이 열린 뒤 들어온 적은 안 묶임 ({N(late)}번)");
                Destroy(bind.gameObject);
                Destroy(ring.gameObject);

                // 평타를 고치면 따라감 + 프레임이 1.2초 멈춰도 모두 10번 (Review Focus 2)
                foreach (var go in temps) if (go && go != ahead.gameObject) go.SetActive(false);
                log.Clear(); heals.Clear();
                cfg.slashDamage[1] = 14f;
                Time.maximumDeltaTime = 3f;
                Physics.SyncTransforms();
                ring = UltFourGates.Spawn(h, eye, fwd);
                bind = UltBind.Spawn(h, ring);
                t0 = Time.time;
                bool slept = false;
                while (Time.time - t0 < cfg.ultBindTime + 0.3f)
                {
                    if (!slept && N(ahead) >= 2) { slept = true; System.Threading.Thread.Sleep(1200); }
                    yield return null;
                }
                Check(slept && N(ahead) == 10 && Mathf.Abs(Total(ahead) - 14f * cfg.ultBindDamageMul) <= 0.01f && heals.Count == 10,
                      $"묶기: 1단계 평타를 14로 고치면 합 {14f * cfg.ultBindDamageMul:0}, 도중에 1.2초 멈춰도 10번 (멈춤 {(slept ? "O" : "X")}, {N(ahead)}번, 합 {Total(ahead):0.#}, 회복 {heals.Count}번)");
            }
            finally
            {
                (HealerCombat.DealDamage, HealerCombat.Stagger, HealerCombat.HealPlayer) = (prevDeal, prevStag, prevHeal);
                cfg.slashDamage[1] = keepDamage;
                Time.maximumDeltaTime = keepDt;
                if (bind) Destroy(bind.gameObject);
                if (ring) Destroy(ring.gameObject);
                foreach (var go in temps) if (go) Destroy(go);
                RestoreDummies();
            }
            yield return null;
        }

        // 4단계 뒤 시간 제한 → 취소: 게이지 ultRefundAfterKey 돌려받음, 펜던트 가슴, 사슬·문·열쇠 구멍 없어짐
        IEnumerator UltChainTimeoutChecks(HealerController h, HealerUlt ult)
        {
            var cfg = h.cfg;
            var chains = ult.Chains;
            var door = ult.Gate;
            var key = ult.Keyhole;
            bool had = chains && door && key && ult.Phase == UltPhase.Chained;
            float keep = cfg.ultTimeout;
            float cancelAt = -1f;
            cfg.ultTimeout = Time.time - ult.GateStartTime + 1f;   // 여기까지 3초 남짓 걸려서 "지금부터 1초 뒤"로 줄인다
            try
            {
                float t0 = Time.time;
                while (ult.Phase == UltPhase.Chained && Time.time - t0 < 2f) yield return null;
                cancelAt = Time.time - t0;
            }
            finally { cfg.ultTimeout = keep; }
            var phase = ult.Phase;
            // 12/10 기획 "사라질때는 그냥 흐릿하게 페이드 아웃으로 처리해": 문과 같이 사라지는 사슬(안 끊긴 채)·열쇠 구멍도 크기 그대로 흐려짐 (줄어들기·얼룩 흩어짐 X)
            yield return new WaitForSeconds(cfg.ultDissolveTime * 0.5f);
            if (chains)
            {
                var lmat = chains.LinkMaterial;
                bool transp = lmat && lmat.renderQueue >= 3000;
                Check(chains.MaxLinkScale >= UltChains.LinkSizeFar * 0.9f && chains.Fade > 0.3f && chains.Fade < 0.7f && transp,
                      $"4단계 뒤 취소 → 사슬은 고리 크기 그대로 흐려짐 (흐려짐 시간 절반에 진하기 {chains.Fade:0.00} / 0.3~0.7, 가장 큰 고리 {chains.MaxLinkScale * 100f:0.0}cm / {UltChains.LinkSizeFar * 90f:0.0}cm 이상, 반투명 {(transp ? "O" : "X")})");
            }
            else Check(false, "4단계 뒤 취소 → 흐려짐 절반에 사슬이 벌써 없음");
            if (key)
            {
                var sr = key.SlotRenderer;
                var sm = sr ? sr.sharedMaterial : null;
                float appear = sm ? sm.GetFloat("_Appear") : -1f, blot = sm ? sm.GetFloat("_Dissolve") : -1f;
                string shieldMsg = "방패 없음";
                bool shieldOk = true;
                var sh = key.Shield;
                if (sh && sh.shieldRenderer)
                {
                    var mpbK = new MaterialPropertyBlock();
                    sh.shieldRenderer.GetPropertyBlock(mpbK);
                    float baseGain = sh.shieldRenderer.sharedMaterial.GetFloat("_RimGain");
                    float gain = mpbK.isEmpty ? baseGain : mpbK.GetFloat("_RimGain");
                    float ratio = baseGain > 1e-4f ? gain / baseGain : -1f;
                    float scaleNow = sh.transform.localScale.x, scale0 = key.ShieldBaseScale.x;
                    shieldOk = ratio > 0.3f && ratio < 0.7f && Mathf.Abs(scaleNow - scale0) <= 1e-4f;
                    shieldMsg = $"방패 밝기 {ratio:0.00}배 / 0.3~0.7, 크기 {scaleNow:0.000} / 처음 {scale0:0.000}";
                }
                Check(appear > 0.3f && appear < 0.7f && blot == 0f && shieldOk,
                      $"4단계 뒤 취소 → 열쇠 구멍도 크기 그대로 흐려짐 (홈 진하기 {appear:0.00} / 0.3~0.7, 얼룩 흩어짐 {blot:0.00} = 0, {shieldMsg})");
            }
            else Check(false, "4단계 뒤 취소 → 흐려짐 절반에 열쇠 구멍이 벌써 없음");
            yield return new WaitForSeconds(cfg.ultDissolveTime * 0.5f + 0.1f);
            var p = h.Pendant;
            Check(had && phase == UltPhase.Dissolving && cancelAt <= 1.2f && Mathf.Approximately(h.Gauge, cfg.ultRefundAfterKey) && p.Seated,
                  $"4단계 뒤 시간 제한 → 취소: 게이지 {cfg.ultRefundAfterKey:0} 돌려받음, 펜던트 가슴 (부품 {(had ? "O" : "X")}, 취소 {cancelAt:0.00}초, 게이지 {h.Gauge:0}, 가슴 {(p.Seated ? "O" : "X")})");
            Check(had && !chains && !door && !key && !ult.Chains && !ult.Gate && !ult.Keyhole,
                  $"4단계 뒤 취소 → {cfg.ultDissolveTime + 0.1f:0.0}초 안에 사슬·문·열쇠 구멍 없어짐");
            yield return AfterUltChecks(h, ult, "4단계 뒤 시간 초과 취소 뒤");
        }

        // 문짝 밀기 (Task 5 재끼기 전에 직접): Push(ultYankSpeed) → 1초 안에 두 문짝 ultOpenAngle 넘음, 한계 안, 플레이어 쪽으로 열림
        IEnumerator UltPushChecks(HealerController h, HealerUlt ult)
        {
            var cfg = h.cfg;
            var g = ult.Gate;
            if (!g) { Check(false, "문 밀기 시험: 문이 없음"); yield break; }
            g.Push(cfg.ultYankSpeed);
            float reach = -1f, peak = 0f;
            for (float t = 0f; t < 1.5f && g; t += Time.deltaTime)
            {
                if (reach < 0f && g.MinOpenAngle >= cfg.ultOpenAngle) reach = t;
                peak = Mathf.Max(peak, MaxLeafAngle(g));
                yield return null;
            }
            bool toward = true;
            foreach (var leaf in new[] { g.LeftLeaf, g.RightLeaf })
            {
                var r = leaf ? leaf.GetComponentInChildren<Renderer>() : null;
                if (!r || Vector3.Dot(Flat(r.bounds.center - g.BottomCenter), g.Facing) < 0.5f) toward = false;
            }
            Check(reach >= 0f && reach <= 1f && peak <= cfg.ultLeafLimit + 1f && g.IsOpen && toward,
                  $"문 밀기 Push({cfg.ultYankSpeed}) → 1초 안에 두 문짝 {cfg.ultOpenAngle}도 넘음, {cfg.ultLeafLimit}도 안, 플레이어 쪽으로 열림 (넘은 때 {reach:0.00}초, 최대 {peak:0.0}도, 지금 {g.MinOpenAngle:0.0}도)");
        }

        // 임시 허수아비 (가로세로 0.6m, 키 1.8m). 발 자리를 준다
        static HealerTestDummy UltTempDummy(string name, Vector3 feet, List<GameObject> temps, float health = 100f, bool boss = false)
        {
            var go = new GameObject(name);
            go.SetActive(false);   // maxHealth를 Awake 전에
            go.transform.position = feet + Vector3.up * 0.9f;
            go.AddComponent<BoxCollider>().size = new Vector3(0.6f, 1.8f, 0.6f);
            var d = go.AddComponent<HealerTestDummy>();
            d.maxHealth = health;
            d.boss = boss;
            go.SetActive(true);
            temps.Add(go);
            return d;
        }

        // 12/10 네 문 (계획 2차 Task 1): 범위 안 보스가 있으면 보스 쪽, 없으면 시선. 앞문 = 시선에 제일 가까운 문. 문만 세워 본다 (궁 흐름 X)
        IEnumerator UltFourGateChecks(HealerController h)
        {
            var cfg = h.cfg;
            SaveDummies();
            foreach (var (d, _, _) in dummySaved) d.gameObject.SetActive(false);
            Vector3 eye = h.Head.position;
            Vector3 fwd = Flat(h.Head.forward).normalized;
            Vector3 feet = new Vector3(eye.x, h.Origin ? h.Origin.position.y : eye.y - 1.6f, eye.z);
            var temps = new List<GameObject>();
            UltFourGates ring = null;
            float Deg(Vector3 dir) => Mathf.Repeat(Vector3.SignedAngle(fwd, Flat(dir), Vector3.up) + 0.5f, 360f) - 0.5f;   // 시선 0, 오른쪽 90
            try
            {
                var cases = new (string name, (float deg, float dist, float up, bool boss)[] foes, float first, float front)[]
                {
                    ("적 없음", new (float, float, float, bool)[0], 0f, 0f),
                    ("30° 옆 6m 보스", new[] { (30f, 6f, 0f, true) }, 30f, 30f),
                    ("60° 옆 6m 보스", new[] { (60f, 6f, 0f, true) }, 60f, 330f),
                    ("45° 옆 6m 보스 (두 문이 똑같이 45°)", new[] { (45f, 6f, 0f, true) }, 45f, 45f),
                    ("뒤 6m 보스", new[] { (180f, 6f, 0f, true) }, 180f, 0f),
                    ("20° 옆 6m 보통 적", new[] { (20f, 6f, 0f, false) }, 0f, 0f),
                    ("30° 옆 12m 보스 (범위 밖)", new[] { (30f, 12f, 0f, true) }, 0f, 0f),
                    ("30° 옆 6m, 8m 위 보스 (범위 밖)", new[] { (30f, 6f, 8f, true) }, 0f, 0f),
                    ("보스 둘 (50° 4m, 20° 8m)", new[] { (50f, 4f, 0f, true), (20f, 8f, 0f, true) }, 20f, 20f),
                };
                foreach (var (name, foes, first, front) in cases)
                {
                    foreach (var (deg, dist, up, boss) in foes)
                        UltTempDummy("UltTestRingDummy", feet + Quaternion.AngleAxis(deg, Vector3.up) * fwd * dist + Vector3.up * up, temps, 100f, boss);
                    Physics.SyncTransforms();
                    ring = UltFourGates.Spawn(h, eye, h.Head.forward);
                    float offR = 0f, offA = 0f, offF = 0f;
                    var degs = new System.Text.StringBuilder();
                    for (int i = 0; i < ring.Gates.Count; i++)
                    {
                        Vector3 to = Flat(ring.Gates[i].BottomCenter - feet);
                        float a = Deg(to);
                        degs.Append($" {a:0}");
                        offR = Mathf.Max(offR, Mathf.Abs(to.magnitude - cfg.ultRingRadius));
                        offA = Mathf.Max(offA, Mathf.Abs(Mathf.DeltaAngle(a, first + 90f * i)));
                        offF = Mathf.Max(offF, Vector3.Angle(Flat(ring.Gates[i].Facing), -to));
                    }
                    float fa = ring.Front ? Deg(ring.Front.BottomCenter - feet) : -1f;
                    Check(ring.Gates.Count == 4 && offR <= 0.1f && offA <= 1f && offF <= 1f && ring.Front && Mathf.Abs(Mathf.DeltaAngle(fa, front)) <= 1f && Flat(ring.Center - feet).magnitude <= 0.01f,
                          $"네 문: {name} → {first:0}°부터 시계 방향 90°씩 {cfg.ultRingRadius}m에 서서 나를 봄, 앞문 {front:0}° (문 {ring.Gates.Count}개, 방향{degs}, 거리 어긋남 {offR:0.00}m, 보는 쪽 어긋남 {offF:0.0}°, 앞문 {fa:0}°)");
                    Destroy(ring.gameObject);
                    foreach (var go in temps) { go.SetActive(false); Destroy(go); }
                    temps.Clear();
                    yield return null;
                }

                // 1차 리뷰 M5: 위에서 처음 맞는 면(지붕)이 아니라 내 발 높이에 가까운 면
                Vector3 spot = feet + fwd * cfg.ultRingRadius;
                float Stand(float feetY)
                {
                    var g = UltGate.Spawn(h, spot, -fwd, feetY);
                    float y = g ? g.BottomCenter.y : float.NaN;
                    if (g) Destroy(g.gameObject);
                    return y;
                }
                float plain = Stand(feet.y);
                var roof = new GameObject("UltTestRoof");
                temps.Add(roof);
                roof.transform.position = new Vector3(spot.x, plain + 5f, spot.z);
                roof.AddComponent<BoxCollider>().size = new Vector3(8f, 0.3f, 8f);
                Physics.SyncTransforms();
                float under = Stand(feet.y);
                Check(Mathf.Abs(under - plain) <= 0.05f, $"문 자리 5m 위에 지붕 → 지붕이 아니라 땅에 섬 (지붕 없을 때 {plain:0.00}, 있을 때 {under:0.00})");
                roof.SetActive(false);

                // 팀 맵(MountainPass)은 걷는 땅에 콜라이더가 없다(발 높이 0 고정): 위에 있는 지붕이나 상자를 땅으로 잡으면 안 된다
                var lone = new GameObject("UltTestLone");
                temps.Add(lone);
                var loneBox = lone.AddComponent<BoxCollider>();
                loneBox.size = new Vector3(8f, 0.3f, 8f);
                float air = plain + 40f, worstUp = 0f;
                foreach (float up in new[] { 5f, 1f })
                {
                    lone.transform.position = new Vector3(spot.x, air + up, spot.z);
                    Physics.SyncTransforms();
                    worstUp = Mathf.Max(worstUp, Mathf.Abs(Stand(air) - air));
                }
                Check(worstUp <= 0.05f, $"땅 콜라이더가 없는 자리, 5m 위 지붕이나 1m 위 상자만 있음 → 내 발 높이에 섬 (발에서 최대 {worstUp:0.00}m)");
                lone.SetActive(false);

                // 지붕과 바닥이 한 메시인 건물: 한 콜라이더에서 첫 면만 보면 바닥을 놓친다
                var two = new GameObject("UltTestTwoFloors");
                temps.Add(two);
                two.transform.position = new Vector3(spot.x, plain, spot.z);
                var tm = new Mesh();
                tm.vertices = new[] { new Vector3(-4, 3, -4), new Vector3(-4, 3, 4), new Vector3(4, 3, 4), new Vector3(4, 3, -4), new Vector3(-4, 7, -4), new Vector3(-4, 7, 4), new Vector3(4, 7, 4), new Vector3(4, 7, -4) };
                tm.triangles = new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 };
                two.AddComponent<MeshCollider>().sharedMesh = tm;
                Physics.SyncTransforms();
                float floor2 = Stand(plain + 3.2f);
                Check(Mathf.Abs(floor2 - (plain + 3f)) <= 0.05f, $"바닥(3m)과 지붕(7m)이 한 메시, 내 발 3.2m → 바닥에 섬 (땅 위 {floor2 - plain:0.00}m)");
                two.SetActive(false);
                Destroy(tm);
                Physics.SyncTransforms();

                // 절벽: 문 자리 땅이 발에서 6m 넘게 다르면 발 높이에 세운다 (안 그러면 절벽 밑으로 내려가 안 보임)
                float cliff = Stand(plain + 20f);
                Check(Mathf.Abs(cliff - (plain + 20f)) <= 0.05f, $"문 자리 땅이 20m 아래(절벽) → 내 발 높이에 섬 (발 기준 {cliff - plain - 20f:0.00}m)");

                ring = UltFourGates.Spawn(h, eye, h.Head.forward);
                ring.Push(cfg.ultYankSpeed);
                float openAt = -1f;
                for (float t = 0f; t < 1.5f && openAt < 0f; t += Time.deltaTime)
                {
                    int open = 0;
                    foreach (var g in ring.Gates) if (g.IsOpen) open++;
                    if (open == 4) openAt = t;
                    yield return null;
                }
                Check(openAt >= 0f && openAt <= 1f, $"한 번 밀면(Push {cfg.ultYankSpeed}) 네 문이 다 1초 안에 열림 (열린 때 {openAt:0.00}초)");
                ring.Dissolve(0.2f);
                var gone = new List<UltGate>(ring.Gates);
                yield return new WaitForSeconds(0.35f);
                int left = 0;
                foreach (var g in gone) if (g) left++;
                Check(gone.Count == 4 && left == 0 && !ring, $"흩으면(0.2초) 네 문 다 없어짐 (문 {gone.Count}개 중 남은 것 {left}, 묶음 {(ring ? "남음" : "없음")})");
            }
            finally
            {
                if (ring) Destroy(ring.gameObject);
                foreach (var go in temps) if (go) Destroy(go);
                RestoreDummies();
            }
        }

        // 작은 카메라로 찍어 색을 센다 (하늘 자홍, 안쪽 문 초록, 세상 파랑, 땅 회색, 벽 빨강)
        class InsideEye
        {
            public const int N = 256;
            public Camera cam;
            public RenderTexture rt;
            Texture2D tex;
            public Color32[] px;

            public InsideEye()
            {
                cam = new GameObject("UltTestInsideCam").AddComponent<Camera>();
                cam.enabled = false;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.blue;
                cam.allowHDR = cam.allowMSAA = false;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 280f;
                cam.fieldOfView = 70f;
                rt = new RenderTexture(N, N, 24);
                tex = new Texture2D(N, N, TextureFormat.RGB24, false);
            }

            public void Look(Transform gate, Vector3 fromLocal, Vector3 atLocal)
            {
                cam.transform.position = gate.TransformPoint(fromLocal);
                cam.transform.LookAt(gate.TransformPoint(atLocal));
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = null;
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, N, N), 0, 0);
                RenderTexture.active = prev;
                px = tex.GetPixels32();
            }

            public static bool Sky(Color32 c) => c.r > 220 && c.g < 40 && c.b > 220;
            public static bool Gates(Color32 c) => c.r < 40 && c.g > 220 && c.b < 40;
            public static bool World(Color32 c) => c.r < 25 && c.g < 25 && c.b > 230;
            public static bool Red(Color32 c) => c.r > 200 && c.g < 60 && c.b < 60;
            public static bool Ground(Color32 c) => Mathf.Abs(c.r - 128) < 4 && Mathf.Abs(c.g - 128) < 4 && Mathf.Abs(c.b - 128) < 4;
            public static bool Inside(Color32 c) => Sky(c) || Gates(c);
            public static bool Stone(Color32 c) => !Inside(c) && !World(c) && !Red(c) && !Ground(c);   // 문틀·문짝

            public int Count(System.Func<Color32, bool> f) { int n = 0; foreach (var c in px) if (f(c)) n++; return n; }
            public int CountIn(bool[] mask, System.Func<Color32, bool> f) { int n = 0; for (int i = 0; i < px.Length; i++) if (mask[i] && f(px[i])) n++; return n; }

            // 화면 가장자리에서 파랑으로 이어진 곳 = 문틀 윤곽 바깥
            public bool[] Outside()
            {
                var o = new bool[px.Length];
                var q = new Queue<int>();
                void Add(int x, int y) { if (x < 0 || y < 0 || x >= N || y >= N) return; int i = y * N + x; if (o[i] || !World(px[i])) return; o[i] = true; q.Enqueue(i); }
                for (int k = 0; k < N; k++) { Add(k, 0); Add(k, N - 1); Add(0, k); Add(N - 1, k); }
                while (q.Count > 0) { int i = q.Dequeue(); int x = i % N, y = i / N; Add(x + 1, y); Add(x - 1, y); Add(x, y + 1); Add(x, y - 1); }
                return o;
            }

            // 문 구멍으로 뒤 세상이 보이는 자리 (안쪽을 끄고 찍은 그림에서). 문틀 양옆 장식 아치의 틈은 뺀다
            public bool[] Hole(Transform gate, float w)
            {
                var m = new bool[px.Length];
                Vector3 o = gate.InverseTransformPoint(cam.transform.position);
                for (int i = 0; i < m.Length; i++)
                {
                    if (!World(px[i])) continue;
                    Vector3 d = gate.InverseTransformDirection(cam.ViewportPointToRay(new Vector3((i % N + 0.5f) / N, (i / N + 0.5f) / N, 0f)).direction);
                    Vector3 p = o + d * (-o.z / d.z);
                    m[i] = Mathf.Abs(p.x) <= 1.1f * w && p.y >= 0f && p.y <= 4.4f * w;
                }
                return m;
            }

            public void Free() { if (cam) Destroy(cam.gameObject); rt.Release(); Destroy(rt); Destroy(tex); }
        }

        // 12/10 문 안쪽 (계획 2차 Task 3): 맵에서 먼 하늘에 문 하나를 세우고 단색 그림으로 본다
        IEnumerator UltInsideChecks(HealerController h)
        {
            var cfg = h.cfg;
            var temps = new List<UnityEngine.Object>();
            var eye = new InsideEye();
            UltGate g = null;
            UltFourGates ring = null;
            float w = 0.5f * cfg.ultGateWidth;
            Vector3 front = new Vector3(0f, 1.6f, 10f), mid = new Vector3(0f, 1.7f * w, 0f);
            Vector3 air = new Vector3(0f, 600f, 0f);
            Texture2D Flat1(Color c) { var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); temps.Add(t); return t; }
            GameObject Board(string shader, Color c, int queue, Vector3 local, Vector2 size, Quaternion rot)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(g.transform, false);
                go.transform.localPosition = local;
                go.transform.localRotation = rot;
                go.transform.localScale = new Vector3(size.x, size.y, 1f);
                var m = new Material(Shader.Find(shader)) { renderQueue = queue, color = c };
                if (shader != "Unlit/Color") m.mainTexture = Flat1(c);
                go.GetComponent<MeshRenderer>().sharedMaterial = m;
                temps.Add(m);
                temps.Add(go);
                return go;
            }
            var face = Quaternion.Euler(0f, 180f, 0f);   // 문 앞에서 보이는 쪽
            bool FadeArtOn(UltGate q) { var fr = UltFrameArt(q, UltGateArt.Load()); return fr && fr.sharedMaterial.renderQueue >= 3000; }
            void Paint(UltGate q)
            {
                var sky = Flat1(Color.magenta);
                var green = Flat1(Color.green);
                foreach (var r in q.Inside.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.sharedMaterial.shader.name.EndsWith("UltGateInside")) r.sharedMaterial.mainTexture = sky;
                    if (r.sharedMaterial.shader.name.EndsWith("UltGateInner")) r.sharedMaterial.mainTexture = green;
                }
            }
            IEnumerator NewGate()
            {
                if (g) Destroy(g.gameObject);
                yield return null;
                g = UltGate.Spawn(h, air, Vector3.forward, air.y);
                UltGateInside.Attach(g, 0, 16);
                Paint(g);
                Board("Unlit/Color", new Color32(128, 128, 128, 255), 2000, new Vector3(0f, -0.01f, 0f), new Vector2(60f, 60f), Quaternion.Euler(90f, 0f, 0f));
                yield return new WaitForSeconds(cfg.ultGateDropTime + 0.1f);
            }
            IEnumerator Open()
            {
                g.Push(cfg.ultYankSpeed);
                for (float t = 0f; t < 2f && !g.IsOpen; t += Time.deltaTime) yield return null;
                yield return new WaitForSeconds(0.6f);
            }
            try
            {
                yield return NewGate();
                eye.Look(g.transform, front, mid);
                int closedIn = eye.Count(InsideEye.Inside), stone = eye.Count(InsideEye.Stone);
                Check(closedIn == 0 && stone > 2000 && !g.Inside.Shown, $"문 안쪽: 닫힌 문에선 안 보임 (안쪽 {closedIn}픽셀, 문 {stone}픽셀)");
                yield return Open();

                // 문틀만 (안쪽·문짝 끄고) 윤곽을 잰다 → 안쪽은 어느 자리에서도 윤곽 밖에 없다
                bool[] straight = null;
                foreach (float side in new[] { 0f, 3f, 6f })
                {
                    Vector3 at = front + Vector3.right * side;
                    var leaves = new List<Renderer>();
                    foreach (var rb in new[] { g.LeftLeaf, g.RightLeaf }) leaves.AddRange(rb.GetComponentsInChildren<Renderer>());
                    float keep = g.Inside.Fade;
                    g.Inside.SetFade(0f);
                    foreach (var r in leaves) r.enabled = false;
                    eye.Look(g.transform, at, mid);
                    var outside = eye.Outside();
                    var opening = eye.Hole(g.transform, w);
                    if (side == 0f) straight = opening;
                    int hole = eye.CountIn(opening, InsideEye.World);
                    g.Inside.SetFade(keep);
                    eye.Look(g.transform, at, mid);
                    int spill = eye.CountIn(outside, InsideEye.Inside);
                    foreach (var r in leaves) r.enabled = true;
                    eye.Look(g.transform, at, mid);
                    int skyN = eye.Count(InsideEye.Sky), gateN = eye.Count(InsideEye.Gates), world = eye.CountIn(opening, InsideEye.World);
                    Check(hole > 500 && skyN > 100 && gateN > 100 && spill == 0 && world == 0,
                          $"문 안쪽: 열린 문, 옆 {side:0}m → 구멍에 하늘과 안쪽 문, 문틀 윤곽 밖엔 없음, 구멍으로 뒤 세상이 안 비침 (구멍 {hole}, 하늘 {skyN}, 안쪽 문 {gateN}, 윤곽 밖 {spill}, 비친 세상 {world}픽셀)");
                }

                // 문 앞뒤 물건
                foreach (var (name, z, shaderName, queue, show) in new[]
                {
                    ("2m 뒤 반투명 판", -2f, "Unlit/Transparent", 3000, false), ("2m 뒤 컷아웃 판(나뭇잎)", -2f, "Unlit/Transparent Cutout", 2450, false),
                    ("0.5m 뒤(문틀 두께 안) 불투명 벽", -0.5f, "Unlit/Color", 2000, false),
                    ("2m 앞 반투명 판", 2f, "Unlit/Transparent", 3000, true), ("2m 앞 컷아웃 판", 2f, "Unlit/Transparent Cutout", 2450, true),
                })
                {
                    var b = Board(shaderName, Color.red, queue, new Vector3(0f, 2f * w, z), new Vector2(2f * w, 5f * w), face);
                    eye.Look(g.transform, front, mid);
                    int red = eye.CountIn(straight, InsideEye.Red), inN = eye.Count(InsideEye.Inside);
                    Check(show ? red > 500 : red == 0 && inN > 500, $"문 안쪽: {name} → {(show ? "구멍 앞에 보임" : "구멍으로 안 보임")} (빨강 {red}픽셀, 안쪽 {inN}픽셀)");
                    b.SetActive(false);
                }

                eye.Look(g.transform, new Vector3(0.5f, 1.6f, -8f), mid);
                int back = eye.Count(InsideEye.Inside);
                eye.Look(g.transform, front, mid);
                var near = (Color32[])eye.px.Clone();
                eye.cam.farClipPlane = 1000f;
                eye.Look(g.transform, front, mid);
                eye.cam.farClipPlane = 280f;
                int diff = 0, inside = eye.Count(InsideEye.Inside);
                for (int i = 0; i < near.Length; i++) if (InsideEye.Gates(near[i]) != InsideEye.Gates(eye.px[i])) diff++;
                Check(back == 0 && inside > 500 && diff <= inside / 100, $"문 안쪽: 문 뒤에서 보면 없음({back}픽셀), 카메라 끝 280m와 1000m 그림이 같음 (다른 픽셀 {diff} / 안쪽 {inside})");

                // 열린 채 취소: 안쪽이 먼저 사라지고 그다음 문틀이 흐려진다
                int stone0 = eye.Count(InsideEye.Stone);
                g.Dissolve(cfg.ultDissolveTime);
                int atSwapIn = -1, atSwapStone = -1;
                int frames = 0;
                float swapAt = -1f, d0 = Time.time, mid01 = -1f;
                while (g && Time.time - d0 < cfg.ultDissolveTime)
                {
                    yield return null;
                    if (!g) break;
                    if (++frames == 4) mid01 = g.Inside.Fade;
                    if (!FadeArtOn(g)) continue;
                    eye.Look(g.transform, front, mid);
                    atSwapIn = eye.Count(InsideEye.Inside);
                    atSwapStone = eye.Count(InsideEye.Stone);
                    swapAt = Time.time - d0;
                    break;
                }
                Check(swapAt > 0.1f && swapAt < 0.35f && atSwapIn == 0 && atSwapStone >= 0.9f * stone0 && mid01 > 0f && mid01 < 1f,
                      $"문 안쪽: 열린 채 취소 → 안쪽이 먼저 옅어져 없어지고 그때부터 문틀이 흐려짐 (네 프레임 뒤 진하기 {mid01:0.00}, 문틀 바뀐 때 {swapAt:0.00}초, 안쪽 {atSwapIn}픽셀, 문 {atSwapStone}/{stone0}픽셀)");
                yield return new WaitForSeconds(cfg.ultDissolveTime + 0.1f);
                Check(!g, "문 안쪽: 취소 뒤 문이 제때 없어짐");

                // 나타남 → 닫힘 → 흩어짐
                yield return NewGate();
                g.Push(cfg.ultYankSpeed);
                float half = -1f, fullAt = -1f, seenAt = -1f;
                for (float t = 0f; t < 1.5f; t += Time.deltaTime)
                {
                    yield return null;
                    if (seenAt < 0f && g.ShownAngle > 1f) seenAt = Time.time;
                    if (seenAt >= 0f && half < 0f && Time.time - seenAt > 0.12f) half = g.Inside.Fade;
                    if (fullAt < 0f && g.Inside.Fade >= 1f) fullAt = Time.time - seenAt;
                }
                Check(half > 0.1f && half < 0.9f && fullAt > 0.2f && fullAt < 0.45f, $"문 안쪽: 문짝이 벌어지면 0.3초에 나타남 (0.12초 {half:0.00}, 다 보인 때 {fullAt:0.00}초)");
                var wall = Board("Unlit/Color", Color.red, 2000, new Vector3(0f, 2f * w, -6f), new Vector2(4f * w, 6f * w), face);
                g.Inside.SetFade(0f);
                eye.Look(g.transform, front, mid);
                int gone = eye.Count(InsideEye.Inside), seeThrough = eye.Count(InsideEye.Red);
                wall.SetActive(false);
                g.Inside.SetFade(1f);
                Check(gone == 0 && seeThrough > 500, $"문 안쪽: 진하기 0이면 없고 구멍으로 뒤 세상이 보임 (안쪽 {gone}, 뒤 벽 {seeThrough}픽셀)");
                g.Close(cfg.ultGateCloseTime);
                yield return new WaitForSeconds(0.5f * cfg.ultGateCloseTime);
                float closing = g.Inside.Fade;
                yield return new WaitForSeconds(0.5f * cfg.ultGateCloseTime + 0.02f);
                float closed = g.Inside.Fade;
                g.Dissolve(cfg.ultDissolveTime);
                yield return null;
                Check(closing > 0.1f && closing < 0.9f && closed == 0f && FadeArtOn(g), $"문 안쪽: 문이 닫히는 동안 옅어져 다 닫히면 없고, 문틀은 바로 흐려지기 시작 (반쯤 {closing:0.00}, 닫힘 {closed:0.00})");

                // 네 문의 그림: 앞문부터 시계 방향 dusk1·night1·dusk2·night2 (앞문이 첫 문이 아닐 때도)
                SaveDummies();
                foreach (var (d, _, _) in dummySaved) d.gameObject.SetActive(false);
                Vector3 head = h.Head.position, fwd = Flat(h.Head.forward).normalized;
                var bossGo = new List<GameObject>();
                UltTempDummy("UltTestInsideBoss", new Vector3(head.x, h.Origin.position.y, head.z) + Quaternion.AngleAxis(60f, Vector3.up) * fwd * 6f, bossGo, 100f, true);
                temps.Add(bossGo[0]);
                Physics.SyncTransforms();
                ring = UltFourGates.Spawn(h, head, fwd);
                var names = new List<string>();
                int f0 = 0;
                for (int i = 0; i < 4; i++) if (ring.Gates[i] == ring.Front) f0 = i;
                var refs = new HashSet<float>();
                for (int i = 0; i < 4; i++)
                {
                    var q = ring.Gates[(f0 + i) % 4];
                    string one = "없음";
                    if (q.Inside)
                        foreach (var r in q.Inside.GetComponentsInChildren<MeshRenderer>(true))
                        {
                            var tx = r.sharedMaterial.HasProperty("_MainTex") ? r.sharedMaterial.mainTexture : null;
                            if (!tx) continue;
                            refs.Add(r.sharedMaterial.GetFloat("_Ref"));
                            if (r.sharedMaterial.shader.name.EndsWith("UltGateInside")) one = tx.name;
                            else if (tx.name != one.Replace("_bare", "_full")) one = "하늘 " + one + " ≠ 문 " + tx.name;
                        }
                    names.Add(one);
                }
                Check(f0 == 3 && string.Join(" ", names) == "dusk1_bare night1_bare dusk2_bare night2_bare" && refs.Count == 4,
                      $"문 안쪽: 앞문(첫 문에서 {f0}번째)부터 시계 방향으로 분홍 노을·푸른 밤·금빛 노을·보랏빛 밤, 구멍 표시 값은 문마다 다름 ({string.Join(", ", names)}, 표시 {refs.Count}가지)");

                // 최종 리뷰 I2: 펜던트 가림막(비트 64)이 열린 문 앞에 있어도 펜던트가 안 지워지고, 광채가 펜던트 앞면을 안 덮는다
                yield return new WaitForSeconds(cfg.ultGateDropTime);
                ring.Push(cfg.ultYankSpeed);
                yield return new WaitForSeconds(1.2f);
                var kept = new List<string>();
                bool keptOk = true;
                for (int i = 0; i < 4; i++)
                {
                    g = ring.Gates[(f0 + i) % 4];
                    Paint(g);
                    Vector3 at = new Vector3(0f, 1.6f, 3f), from = new Vector3(0f, 1.6f, 6f), to = new Vector3(0f, 1.6f, 0f);
                    Board("Unlit/Color", Color.red, 2000, at, Vector2.one, face);
                    var mask = Board("BladeTrail/Healer/PendantHaloMask", Color.white, 2001, at, Vector2.one, face);
                    var halo = Board("UI/Default", Color.green, 3000, at + Vector3.forward * 0.02f, Vector2.one, face);   // 광채 대신: 비트 64가 없는 곳에만 초록
                    var hm = halo.GetComponent<MeshRenderer>().sharedMaterial;
                    hm.SetFloat("_Stencil", 64f);
                    hm.SetFloat("_StencilReadMask", 64f);
                    hm.SetFloat("_StencilWriteMask", 0f);
                    hm.SetFloat("_StencilComp", (float)UnityEngine.Rendering.CompareFunction.NotEqual);
                    int Red(bool m, bool l) { mask.SetActive(m); halo.SetActive(l); eye.Look(g.transform, from, to); return eye.Count(InsideEye.Red); }
                    int plain = Red(false, false), covered = Red(false, true), face1 = Red(true, false), face2 = Red(true, true);
                    keptOk &= plain > 500 && covered < plain / 10 && face1 >= 0.98f * plain && face2 >= 0.98f * plain;
                    kept.Add($"{i + 1}번 문 {face1}·{face2}/{plain}");
                }
                Check(keptOk, $"문 안쪽: 열린 문 앞에 든 펜던트가 안 지워지고 광채가 앞면을 안 덮음 (펜던트 픽셀 문 그린 뒤·광채까지/전체: {string.Join(", ", kept)})");
            }
            finally
            {
                eye.Free();
                if (g) Destroy(g.gameObject);
                if (ring) Destroy(ring.gameObject);
                foreach (var o in temps) if (o) Destroy(o);
                RestoreDummies();
            }
            yield return null;
        }

        static float SegmentDistance(Vector3 p, Vector3 a, Vector3 b)
        {
            float k = Mathf.Clamp01(Vector3.Dot(p - a, b - a) / Mathf.Max((b - a).sqrMagnitude, 1e-6f));
            return Vector3.Distance(p, a + (b - a) * k);
        }

        // 12/10 묶는 사슬 (계획 2차 Task 4, 기획 "오 오 오 C다 C"): 문·묶기·사슬만 세워서 본다
        IEnumerator UltBindChainChecks(HealerController h)
        {
            var cfg = h.cfg;
            SaveDummies();
            foreach (var (d, _, _) in dummySaved) d.gameObject.SetActive(false);
            Vector3 eye = h.Head.position, fwd = Flat(h.Head.forward).normalized, right = Vector3.Cross(Vector3.up, fwd);
            Vector3 feet = new Vector3(eye.x, h.Origin.position.y, eye.z);
            float w = 0.5f * cfg.ultGateWidth;
            Vector3 home = rig.origin.transform.position;
            var temps = new List<GameObject>();
            var pts = new List<Vector3>();
            var near = new List<Matrix4x4>();
            var deep = new List<Matrix4x4>();
            UltFourGates ring = null;
            UltBind bind = null;
            UltBindChains chains = null;
            var prevHeal = HealerCombat.HealPlayer;
            HealerCombat.HealPlayer = _ => { };
            InsideEye cam = null;
            void Clear()
            {
                if (chains) Destroy(chains.gameObject);
                if (bind) Destroy(bind.gameObject);
                if (ring) Destroy(ring.gameObject);
                foreach (var go in temps) if (go) { go.SetActive(false); Destroy(go); }
                temps.Clear();
            }
            void Make(params Vector3[] foes)   // 내 발 기준 (오른쪽, 위, 앞)
            {
                Clear();
                foreach (var f in foes) UltTempDummy("ChainFoe", feet + right * f.x + fwd * f.z + Vector3.up * f.y, temps, 100000f);
                Physics.SyncTransforms();
                ring = UltFourGates.Spawn(h, eye, fwd);
            }
            void Bind()
            {
                bind = UltBind.Spawn(h, ring);
                chains = UltBindChains.Spawn(h, ring, bind);
            }
            // 가닥마다: 내 몸과의 거리(감긴 데는 빼고), 제 문 면을 지나는 자리
            void Paths(out float body, out float overhead, out float wide, out float low, out float high, out int through)
            {
                body = overhead = low = float.MaxValue; wide = high = 0f; through = 0;
                Vector3 hd = h.Head.position, ft = new Vector3(hd.x, h.Origin.position.y, hd.z);
                for (int i = 0; i < chains.StrandCount; i++)
                {
                    chains.GetStrand(i, pts, out int gi, out int ti);
                    var gt = ring.Gates[gi].transform;
                    var b = bind.Targets[ti].body.bounds;
                    bool crossed = false;
                    for (int k = 0; k < pts.Count; k++)
                    {
                        Vector3 l = gt.InverseTransformPoint(pts[k]);
                        if (l.z > 0f && Flat(pts[k] - b.center).magnitude > b.extents.x + 0.5f)
                        {
                            float d = SegmentDistance(pts[k], ft, hd);
                            body = Mathf.Min(body, d);
                            if (gi == 2) overhead = Mathf.Min(overhead, Flat(pts[k] - hd).magnitude < 1f ? pts[k].y - hd.y : float.MaxValue);
                        }
                        if (k == 0 || crossed) continue;
                        Vector3 q = gt.InverseTransformPoint(pts[k - 1]);
                        if (q.z >= 0f || l.z < 0f) continue;
                        crossed = true;
                        Vector3 at = Vector3.Lerp(q, l, -q.z / (l.z - q.z));
                        wide = Mathf.Max(wide, Mathf.Abs(at.x) / w); low = Mathf.Min(low, at.y / w); high = Mathf.Max(high, at.y / w);
                    }
                    if (crossed) through++;
                }
            }
            // 구멍 앞뒤 3m의 방향 차이(허공에서 꺾임), 문틀 두께(z -3.2m ~ 0) 안에서 옆으로 제일 벗어난 자리 (구멍 반폭 배수)
            void Bends(out float bend, out float jamb)
            {
                bend = jamb = 0f;
                for (int i = 0; i < chains.StrandCount; i++)
                {
                    chains.GetStrand(i, pts, out int gi, out _);
                    var gt = ring.Gates[gi].transform;
                    Vector3 back = Vector3.zero, hole = Vector3.zero, ahead = Vector3.zero;
                    float far = 0f;
                    bool haveBack = false, haveHole = false, haveAhead = false;
                    for (int k = 1; k < pts.Count; k++)
                    {
                        Vector3 a = gt.InverseTransformPoint(pts[k - 1]), b = gt.InverseTransformPoint(pts[k]);
                        bool Cross(float z, out Vector3 at) { at = Vector3.Lerp(a, b, (z - a.z) / Mathf.Max(b.z - a.z, 1e-5f)); return a.z < z && b.z >= z; }
                        if (!haveBack && Cross(-3f, out Vector3 q)) { back = q; haveBack = true; }
                        if (Cross(-3.2f, out q)) far = Mathf.Abs(q.x);
                        if (!haveHole && Cross(0f, out q)) { hole = q; haveHole = true; far = Mathf.Max(far, Mathf.Abs(q.x)); }
                        if (haveHole && !haveAhead && Vector3.Distance(hole, b) >= 2f) { ahead = b; haveAhead = true; }
                    }
                    if (haveHole && !haveAhead) ahead = pts[pts.Count - 1];   // 적이 구멍에서 2m 안: 잴 길이가 없다
                    bend = Mathf.Max(bend, haveBack && haveHole ? haveAhead ? Vector3.Angle(hole - back, ahead - hole) : 0f : 180f);
                    jamb = Mathf.Max(jamb, far / w);
                }
            }
            // 지금 보이는 길이 네 문의 문짝 여덟 중 하나라도 지나는 가닥 수 (위에서 본 문짝 선과 교차)
            int ThroughLeaf()
            {
                int n = 0;
                for (int i = 0; i < chains.StrandCount; i++)
                {
                    chains.GetStrand(i, pts, out _, out _);
                    bool hit = false;
                    foreach (var g in ring.Gates)
                    foreach (var (leaf, sign) in new[] { (g.LeftLeaf, 1f), (g.RightLeaf, -1f) })
                    {
                        Vector3 h0 = g.transform.InverseTransformPoint(leaf.transform.position), h1 = g.transform.InverseTransformPoint(leaf.transform.position + leaf.transform.right * (sign * w));
                        Vector2 A = new Vector2(h0.x, h0.z), B = new Vector2(h1.x, h1.z);
                        for (int k = 1; k < pts.Count && !hit; k++)
                        {
                            Vector3 p0 = g.transform.InverseTransformPoint(pts[k - 1]), p1 = g.transform.InverseTransformPoint(pts[k]);
                            if (Mathf.Min(p0.y, p1.y) > cfg.ultGateHeight) continue;
                            float Side(Vector2 u, Vector2 v, Vector2 q) => (v.x - u.x) * (q.y - u.y) - (v.y - u.y) * (q.x - u.x);
                            Vector2 C = new Vector2(p0.x, p0.z), D = new Vector2(p1.x, p1.z);
                            hit = Side(A, B, C) * Side(A, B, D) < 0f && Side(C, D, A) * Side(C, D, B) < 0f;
                        }
                    }
                    if (hit) n++;
                }
                return n;
            }
            // 다른 적 몸을 뚫고 지나가는 가닥 수 (감긴 데는 빼고 5cm마다), 같은 문에서 같은 자리로 겹쳐 나오는 쌍
            int Pierce(out int twins)
            {
                int n = 0;
                twins = 0;
                var holes = new List<(int gate, int target, Vector3 at)>();
                for (int i = 0; i < chains.StrandCount; i++)
                {
                    chains.GetStrand(i, pts, out int gi, out int ti);
                    var own = bind.Targets[ti].body.bounds;
                    bool hit = false, hole = false;
                    for (int k = 1; k < pts.Count; k++)
                    {
                        float za = ring.Gates[gi].transform.InverseTransformPoint(pts[k - 1]).z, zb = ring.Gates[gi].transform.InverseTransformPoint(pts[k]).z;
                        if (!hole && za < 0f && zb >= 0f)
                        {
                            hole = true;
                            Vector3 at = Vector3.Lerp(pts[k - 1], pts[k], -za / (zb - za));
                            foreach (var o in holes) if (o.gate == gi && o.target == ti && Vector3.Distance(o.at, at) < 0.1f) twins++;
                            holes.Add((gi, ti, at));
                        }
                        if (zb < 0f) continue;
                        int steps = Mathf.CeilToInt(Vector3.Distance(pts[k - 1], pts[k]) / 0.05f);
                        for (int q = 0; q < steps && !hit; q++)
                        {
                            Vector3 p = Vector3.Lerp(pts[k - 1], pts[k], q / (float)steps);
                            if (Flat(p - own.center).magnitude < own.extents.x + 0.5f) continue;
                            for (int o = 0; o < bind.Targets.Count; o++) hit |= o != ti && bind.Targets[o].body.bounds.SqrDistance(p) < 0.05f * 0.05f;
                        }
                    }
                    if (hit) n++;
                }
                return n;
            }
            try
            {
                var front = new Vector3(0f, 0f, 6f);
                var crowd = new List<Vector3>();
                for (int i = 0; i < 10; i++) crowd.Add(Quaternion.AngleAxis(36f * i, Vector3.up) * Vector3.forward * (i % 2 == 0 ? 5f : 7.5f));
                var got = new List<string>();
                var pierced = new List<string>();
                int few = 0;
                bool countOk = true;
                foreach (var (n, want) in new[] { (1, 24), (3, 36), (5, 30), (10, 40) })
                {
                    Make(crowd.GetRange(0, n).ToArray());
                    Bind();
                    int thick = 0;
                    var per = new int[4];
                    for (int i = 0; i < chains.StrandCount; i++) { if (chains.IsThick(i)) thick++; chains.GetStrand(i, pts, out int gi, out _); per[gi]++; }
                    countOk &= chains.StrandCount == want && Mathf.Min(per) > 0 && (n > 1 || (thick == 7 && Mathf.Min(per) >= 3));
                    yield return new WaitForSeconds(0.45f);
                    int through = Pierce(out int twins);
                    got.Add($"{n}마리 {chains.StrandCount}(굵은 것 {thick}, 문마다 {string.Join("·", per)})");
                    pierced.Add($"{n}마리 {through}/{chains.StrandCount}(겹침 {twins})");
                    if (n <= 3) few += through + twins;
                }
                Check(countOk, $"묶는 사슬 수: 1·3·5·10마리 → 24·36·30·40가닥, 네 문에서 다 나옴, 하나면 굵은 것 7 ({string.Join(", ", got)})");

                Check(few == 0, $"묶는 사슬이 다른 적 몸을 안 뚫고, 같은 자리로 겹쳐 안 나옴 (1~3마리. 더 많으면 기록만: {string.Join(", ", pierced)})");

                // 길: 내 몸을 안 지나고, 제 문 구멍으로만 나온다
                foreach (var (name, foe, me) in new[]
                {
                    ("앞 6m 적", front, Vector3.zero), ("옆 6m 적", new Vector3(6f, 0f, 0f), Vector3.zero), ("뒤 6m 적", new Vector3(0f, 0f, -6f), Vector3.zero),
                    ("앞 3m 적, 나는 적 너머 앞문 쪽 6m", new Vector3(0f, 0f, 3f), new Vector3(0f, 0f, 6f)), ("앞오른쪽 9m 적, 나는 왼쪽 3m", new Vector3(6f, 0f, 6.5f), new Vector3(-3f, 0f, 0f)),
                })
                {
                    Make(foe);
                    rig.origin.transform.position = home + right * me.x + fwd * me.z;
                    yield return null;
                    Bind();
                    yield return new WaitForSeconds(0.45f);
                    Paths(out float body, out float overhead, out float wide, out float low, out float high, out int through);
                    Pierce(out int twin);
                    Bends(out float bend, out float jamb);
                    Check(chains.StrandCount == 24 && bend <= 10f && jamb <= 0.95f, $"묶는 사슬: {name} → 문 구멍에서 허공에 안 꺾이고 문틀을 안 뚫음 (최대 꺾임 {bend:0}° / 10, 문틀 두께 안 가로 {jamb:0.00}w / 0.95)");
                    bool over = foe != front || (overhead < 10f && overhead > 1f);
                    Check(chains.StrandCount == 24 && body >= 1f && over && twin == 0 && through == 24 && wide <= 0.9f && low >= 0f && high <= 2.9f,
                          $"묶는 사슬 길: {name} → 내 몸에서 1m 넘게 떨어짐{(foe == front ? ", 뒷문 사슬은 머리 위로" : "")}, 다 제 문 구멍으로 나옴 (몸까지 {body:0.00}m{(foe == front ? $", 머리 위 {overhead:0.00}m" : "")}, 구멍으로 {through}/24, 겹침 {twin}, 가로 {wide:0.00}w / 0.9, 높이 {low:0.00}~{high:0.00}w / 0~2.9)");
                    rig.origin.transform.position = home;
                }
                yield return null;

                // 진짜 흐름처럼 문짝이 60°가 되자마자: 아직 도는 문짝을 사슬이 뚫으면 안 된다
                Make(new Vector3(0.9f, 0f, 6f));
                yield return new WaitForSeconds(cfg.ultGateDropTime);
                ring.Push(cfg.ultYankSpeed);
                for (float t = 0f; t < 2f; t += Time.deltaTime)
                {
                    bool open = true;
                    foreach (var g in ring.Gates) open &= g.IsOpen;
                    if (open) break;
                    yield return null;
                }
                Bind();
                int cut = 0, cutFrames = 0;
                float cutLast = 0f, t0 = Time.time, angle0 = ring.Gates[1].ShownAngle;
                while (Time.time - t0 < 1f)
                {
                    yield return null;
                    int n = ThroughLeaf();
                    if (n > 0) { cutFrames++; cutLast = Time.time - t0; }
                    cut = Mathf.Max(cut, n);
                }
                Check(chains.StrandCount == 24 && cut == 0, $"묶는 사슬: 문이 열리자마자 나와도 도는 문짝을 안 뚫음 (뚫은 가닥 최대 {cut}, {cutFrames}프레임, 마지막 {cutLast:0.00}초, 나올 때 문짝 {angle0:0}° → {ring.Gates[1].ShownAngle:0}°)");

                // 감김, 따라가기, 그리기
                Make(front, new Vector3(5f, 0f, -3f));
                yield return new WaitForSeconds(cfg.ultGateDropTime);
                ring.Push(cfg.ultYankSpeed);
                yield return new WaitForSeconds(1.2f);
                Bind();
                chains.GetLinks(near, deep);
                int firstLinks = near.Count;
                yield return new WaitForSeconds(0.42f);
                void Ends(out float worst, out int onHead, out int wrapped)
                {
                    worst = 0f; onHead = wrapped = 0;
                    for (int i = 0; i < chains.StrandCount; i++)
                    {
                        chains.GetStrand(i, pts, out _, out int ti);
                        var c = bind.Targets[ti].body;
                        if (pts.Count > 0) worst = Mathf.Max(worst, Vector3.Distance(pts[pts.Count - 1], c.ClosestPoint(pts[pts.Count - 1]))); else worst = 99f;
                    }
                    chains.GetLinks(near, deep);
                    foreach (var t in bind.Targets)
                    {
                        if (!t.body) continue;
                        var b = t.body.bounds;
                        foreach (var m in near)
                        {
                            Vector3 p = m.GetColumn(3);
                            float half = UltChainMesh.HalfWidth * m.lossyScale.x;
                            if (Flat(p - b.center).magnitude > b.extents.x + 0.35f) continue;
                            wrapped++;
                            if (p.y + half > b.min.y + 0.75f * b.size.y && p.y - half < b.max.y + 0.1f && Flat(p - b.center).magnitude < b.extents.x) onHead++;
                        }
                    }
                }
                Ends(out float worst0, out int head0, out int wrap0);
                int two = Pierce(out int twoTwins);
                Check(chains.StrandCount == 24 && two == 0 && twoTwins == 0, $"묶는 사슬: 앞 6m 적 너머로 다른 적을 묶어도 앞 적 몸을 안 뚫음 (뚫는 가닥 {two}/24, 겹침 {twoTwins})");
                int strands0 = chains.StrandCount;
                Check(strands0 == 24 && worst0 <= 0.3f && head0 == 0 && wrap0 > 200 && near.Count > firstLinks, $"묶는 사슬: 0.4초 뒤 다 감김, 머리는 안 가림 (끝에서 적까지 최대 {worst0:0.00}m / 0.3, 머리 앞 고리 {head0}, 몸에 감긴 고리 {wrap0}, 고리 {firstLinks} → {near.Count})");

                cam = new InsideEye();
                cam.cam.clearFlags = CameraClearFlags.Skybox;
                var lit = new Color32[0];
                int Changed(Vector3 from, Vector3 at, out int deepIn, out int deepDrawn)
                {
                    var gt = ring.Front.transform;
                    cam.Look(gt, from, at);
                    lit = (Color32[])cam.px.Clone();
                    chains.enabled = false;
                    cam.Look(gt, from, at);
                    chains.enabled = true;
                    bool Diff(int i) => Mathf.Abs(lit[i].r - cam.px[i].r) + Mathf.Abs(lit[i].g - cam.px[i].g) + Mathf.Abs(lit[i].b - cam.px[i].b) > 24;
                    int n = 0;
                    for (int i = 0; i < lit.Length; i++) if (Diff(i)) n++;
                    deepIn = deepDrawn = 0;
                    foreach (var m in deep)
                    {
                        Vector3 v = cam.cam.WorldToViewportPoint(m.GetColumn(3));
                        if (v.z <= 0f || v.x <= 0f || v.x >= 1f || v.y <= 0f || v.y >= 1f) continue;
                        deepIn++;
                        if (Diff((int)(v.y * InsideEye.N) * InsideEye.N + (int)(v.x * InsideEye.N))) deepDrawn++;
                    }
                    return n;
                }
                int seen = Changed(new Vector3(0f, 1.6f, 9f), new Vector3(0f, 3f, 0f), out int inFront, out int drawnFront);
                int leak = Changed(new Vector3(14f, 3f, -4f), new Vector3(0f, 3f, -14f), out int inSide, out _);
                Check(seen > 500 && drawnFront > 20 && inSide > 50 && leak == 0, $"묶는 사슬: 문 앞에서는 문 안 깊은 데까지 보이고, 문 옆 바깥 들판에서는 문 뒤쪽 고리가 안 보임 (앞에서 바뀐 픽셀 {seen}, 깊은 고리 {drawnFront}/{inFront}, 바깥에서 바뀐 픽셀 {leak}, 거기 있을 고리 {inSide})");

                bind.Targets[0].root.position += right * 1f;
                Physics.SyncTransforms();
                yield return null;
                yield return null;
                Ends(out float worst1, out _, out _);
                Check(worst1 <= 0.3f && chains.StrandCount == 24, $"묶는 사슬: 적이 1m 움직여도 끝이 따라감 (최대 {worst1:0.00}m)");

                int onFirst = 0, onSecond = 0;
                for (int i = 0; i < chains.StrandCount; i++) { chains.GetStrand(i, pts, out _, out int ti); if (ti == 0) onFirst++; else onSecond++; }
                Destroy(bind.Targets[0].root.gameObject);
                yield return new WaitForSeconds(0.65f);
                int left0 = 0, left1 = 0;
                for (int i = 0; i < chains.StrandCount; i++) { chains.GetStrand(i, pts, out _, out int ti); if (ti == 0) left0++; else left1++; }
                Check(onFirst == 12 && onSecond == 12 && left0 == 0 && left1 == 12, $"묶는 사슬: 적 하나가 사라지면 그 적 사슬만 흐려져 없어짐 ({onFirst}·{onSecond}가닥 → {left0}·{left1}가닥)");
                chains.Release(0.3f);
                yield return new WaitForSeconds(0.45f);
                Check(!chains, "묶는 사슬: 풀면 흐려진 뒤 없어짐");

                // 최종 리뷰 I1: 팀 적은 죽는 순간 꺼진다(SetActive(false)). 검기에 죽으면 UltBind는 다음 프레임에야 알고, 꺼진 콜라이더의 bounds는 크기가 0이다
                Make(front, new Vector3(5f, 0f, -3f));
                Bind();
                yield return new WaitForSeconds(0.45f);
                chains.GetLinks(near, deep);
                int linksLive = near.Count + deep.Count, linksOff = 0, offFrames = 0, offStrands = 0;
                yield return null;
                var endsLive = new List<Vector3>();
                for (int i = 0; i < chains.StrandCount; i++) { chains.GetStrand(i, pts, out _, out int ti); if (ti == 0) endsLive.Add(pts[pts.Count - 1]); }
                bind.Targets[0].root.gameObject.SetActive(false);   // 코루틴은 Update 뒤, LateUpdate 앞
                float strayed = 0f;
                for (float t = Time.time; Time.time - t < 0.3f; offFrames++)
                {
                    yield return null;
                    offStrands = 0;
                    for (int i = 0; i < chains.StrandCount; i++)
                    {
                        chains.GetStrand(i, pts, out _, out int ti);
                        if (ti != 0) continue;
                        strayed = Mathf.Max(strayed, Vector3.Distance(endsLive[offStrands++], pts[pts.Count - 1]));
                    }
                    chains.GetLinks(near, deep);
                    linksOff = Mathf.Max(linksOff, near.Count + deep.Count);
                }
                Check(offFrames > 3 && offStrands == 12 && strayed <= 0.1f && linksOff <= 1.1f * linksLive,
                      $"묶는 사슬: 검기에 맞아 꺼진 적의 사슬은 감긴 모양 그대로 흐려짐 (끝이 옮겨 간 거리 {strayed:0.00}m / 0.1, 고리 {linksLive} → 최대 {linksOff}, {offStrands}가닥, {offFrames}프레임)");

                // 최종 리뷰 I3: 팀 문지기는 몸이 트리거 캡슐 셋(골반·가슴·머리, GuardianTarget). 제일 큰 것 하나가 아니라 몸 전체에 감는다
                Make();
                var knight = new GameObject("ChainFoeParts");
                knight.SetActive(false);
                knight.transform.position = feet + fwd * 6f;
                foreach (var (up, tall, rad) in new[] { (0.63f, 1.25f, 0.27f), (1.31f, 0.78f, 0.32f), (1.67f, 0.42f, 0.2f) })
                {
                    var part = new GameObject("Hitbox").transform;
                    part.SetParent(knight.transform, false);
                    part.localPosition = Vector3.up * up;
                    var cap = part.gameObject.AddComponent<CapsuleCollider>();
                    cap.isTrigger = true;
                    cap.height = tall;
                    cap.radius = rad;
                }
                knight.AddComponent<HealerTestDummy>().maxHealth = 100000f;
                knight.SetActive(true);
                temps.Add(knight);
                Physics.SyncTransforms();
                Bind();
                yield return new WaitForSeconds(0.45f);
                float endHigh = 0f, linkBig = 0f;
                for (int i = 0; i < chains.StrandCount; i++) { chains.GetStrand(i, pts, out _, out _); endHigh = Mathf.Max(endHigh, (pts[pts.Count - 1].y - feet.y) / 1.88f); }
                chains.GetLinks(near, deep);
                foreach (var m in near) linkBig = Mathf.Max(linkBig, m.lossyScale.x);
                Check(bind.Targets.Count == 1 && chains.StrandCount == 24 && endHigh >= 0.55f && endHigh <= 0.78f && linkBig >= 0.41f,
                      $"묶는 사슬: 몸이 콜라이더 셋인 적(팀 문지기)은 몸 전체에 감김 (제일 높은 끝 키의 {endHigh:0.00} / 0.55~0.78, 굵은 고리 {linkBig * 100f:0}cm / 42)");

                // 12/10 기획 "그냥 문끼리 적당하게 나눌순 없나?": 두 문 사이에 선 적도 네 문이 고루 맡는다. 길을 막는 문짝만 더 젖히고, 정면 적이면 문짝은 그대로
                // 문에서 1m 앞에 선 적은 가닥이 2~3m뿐이라 감기며 휘는 만큼(20°까지) 봐준다. 전에 보인 V자 꺾임은 48°
                // least: 문마다 적어도 몇 가닥. (4, 9)와 (2, 9.3)은 앞문 문짝 바로 옆이라 안 나오는 문이 있어도 된다. 문짝에 몸이 닿은 적(3.5, 9)은 감긴 고리가 문짝에 걸린다(그대로 둠)
                foreach (var (name, foe, least, most, wideLeaf) in new[]
                {
                    ("정면", new Vector3(0.9f, 0f, 6f), 3, 8, false), ("모서리", new Vector3(5f, 0f, 5f), 5, 8, true), ("왼쪽 모서리", new Vector3(-5f, 0f, 5f), 5, 8, true), ("먼 모서리", new Vector3(6.36f, 0f, 6.36f), 5, 8, true),
                    ("앞문 옆", new Vector3(4f, 0f, 7f), 3, 9, true), ("앞문 문짝 옆", new Vector3(4f, 0f, 9f), 0, 13, true), ("앞문 앞", new Vector3(0f, 0f, 9f), 3, 12, true), ("앞문 문짝 안쪽", new Vector3(2f, 0f, 9.3f), 0, 12, true),
                })
                {
                    Make(foe);
                    ring.Push(cfg.ultYankSpeed);
                    for (float t = 0f; t < 2f && !(ring.Gates[0].IsOpen && ring.Gates[1].IsOpen && ring.Gates[2].IsOpen && ring.Gates[3].IsOpen); t += Time.deltaTime) yield return null;
                    Bind();
                    int cutMost = 0;
                    float cutAt = 0f;
                    for (float t = Time.time; Time.time - t < 0.5f;)
                    {
                        yield return null;
                        int n = ThroughLeaf();
                        if (n > 0) cutAt = Time.time - t;
                        cutMost = Mathf.Max(cutMost, n);
                    }
                    var per = new int[4];
                    for (int i = 0; i < chains.StrandCount; i++) { chains.GetStrand(i, pts, out int gi, out _); per[gi]++; }
                    // 문틀 메시(제 문 구멍 앞 5cm부터 적까지)에 닿는 가닥
                    int stone = 0;
                    var frames = new List<MeshCollider>();
                    foreach (var g in ring.Gates)
                    {
                        var fr = UltFrameArt(g, UltGateArt.Load());
                        if (!fr) continue;
                        var mc = fr.gameObject.AddComponent<MeshCollider>();
                        mc.sharedMesh = fr.GetComponent<MeshFilter>().sharedMesh;
                        frames.Add(mc);
                    }
                    Physics.SyncTransforms();
                    for (int i = 0; i < chains.StrandCount; i++)
                    {
                        chains.GetStrand(i, pts, out int gi, out _);
                        bool hit = false;
                        for (int k = 1; k < pts.Count && !hit; k++)
                        {
                            if (ring.Gates[gi].transform.InverseTransformPoint(pts[k]).z < 0.05f) continue;
                            Vector3 d = pts[k] - pts[k - 1];
                            foreach (var mc in frames) hit |= mc.Raycast(new Ray(pts[k - 1], d), out _, d.magnitude);
                        }
                        if (hit) stone++;
                    }
                    float widest = 0f;
                    int pushedLeaves = 0;
                    var angles = new List<string>();
                    foreach (var g in ring.Gates)
                    {
                        float a = Quaternion.Angle(Quaternion.identity, g.LeftLeaf.transform.localRotation), b = Quaternion.Angle(Quaternion.identity, g.RightLeaf.transform.localRotation);
                        widest = Mathf.Max(widest, a, b);
                        pushedLeaves += (a > 101f ? 1 : 0) + (b > 101f ? 1 : 0);
                        angles.Add($"{a:0}/{b:0}");
                    }
                    Paths(out float body, out _, out _, out _, out _, out int through);
                    Pierce(out int twins);
                    Bends(out float bend, out float jamb);
                    Check(chains.StrandCount == 24 && Mathf.Min(per) >= least && Mathf.Max(per) <= most && cutMost == 0 && stone == 0 && body >= 1f && through == 24 && twins == 0 && bend <= (foe.z > 8f ? 20f : 10f) && jamb <= 0.95f && frames.Count == 4 && widest <= 132f && pushedLeaves <= (wideLeaf ? 2 : 0),
                          $"묶는 사슬 나누기: {name} ({foe.x:0.0}, {foe.z:0.0}) 적도 네 문이 고루 맡고 문짝·문틀을 안 뚫음, 막는 문짝만 더 젖힘 (문마다 {string.Join("·", per)} / {least}~{most}, 문짝 뚫음 {cutMost}(마지막 {cutAt:0.00}초), 문틀 {stone}, 문짝 각도 {string.Join(" ", angles)}, 몸까지 {body:0.0}m, 겹침 {twins}, 꺾임 {bend:0}°, 문틀 안 {jamb:0.00}w)");
                }

                // 적이 여럿이고 모서리에도 있을 때: 젖힌 문짝을 다른 적의 사슬도 안 뚫는다
                foreach (var (name, foes) in new[] { ("모서리 + 정면 + 왼쪽 3마리", new[] { new Vector3(5f, 0f, 5f), new Vector3(0f, 0f, 6f), new Vector3(-6f, 0f, 2f) }), ("10마리", crowd.ToArray()) })
                {
                    Make(foes);
                    ring.Push(cfg.ultYankSpeed);
                    for (float t = 0f; t < 2f && !(ring.Gates[0].IsOpen && ring.Gates[1].IsOpen && ring.Gates[2].IsOpen && ring.Gates[3].IsOpen); t += Time.deltaTime) yield return null;
                    Bind();
                    int cutMost = 0;
                    for (float t = Time.time; Time.time - t < 0.5f;) { yield return null; cutMost = Mathf.Max(cutMost, ThroughLeaf()); }
                    int stabbed = Pierce(out int twins);
                    var per = new int[4];
                    for (int i = 0; i < chains.StrandCount; i++) { chains.GetStrand(i, pts, out int gi, out _); per[gi]++; }
                    var angles = new List<string>();
                    foreach (var g in ring.Gates) angles.Add($"{Quaternion.Angle(Quaternion.identity, g.LeftLeaf.transform.localRotation):0}/{Quaternion.Angle(Quaternion.identity, g.RightLeaf.transform.localRotation):0}");
                    Check(cutMost == 0 && stabbed == 0 && Mathf.Min(per) >= chains.StrandCount / 8, $"묶는 사슬 나누기: {name} → 어느 사슬도 문짝과 다른 적을 안 뚫음 (문짝 {cutMost}, 적 {stabbed}, 겹침 {twins}, 문마다 {string.Join("·", per)}, 문짝 각도 {string.Join(" ", angles)})");
                }

                // 적이 없으면 사슬도 없다
                Make();
                Bind();
                yield return null;
                Check(bind.Targets.Count == 0 && chains.StrandCount == 0, "묶는 사슬: 문 범위에 적이 없으면 0가닥");
            }
            finally
            {
                rig.origin.transform.position = home;
                HealerCombat.HealPlayer = prevHeal;
                cam?.Free();
                Clear();
                RestoreDummies();
            }
            yield return null;
        }

        // F) 게이지 가득 알림 (설계 5 흐름 0)
        IEnumerator UltFlowF(HealerController h, HealerUlt ult)
        {
            var cfg = h.cfg;
            yield return rig.UltReset();
            h.SetGauge(cfg.gaugeMax - 1f);
            int r0 = ult.ReadyCount;
            h.AddGauge(1f);
            int r1 = ult.ReadyCount;
            h.AddGauge(5f);
            h.SetGauge(cfg.gaugeMax);
            int r2 = ult.ReadyCount;
            h.SetGauge(0f);
            h.SetGauge(cfg.gaugeMax);
            int r3 = ult.ReadyCount;
            Check(r1 == r0 + 1 && r2 == r1 && r3 == r2 + 1,
                  $"게이지 {cfg.gaugeMax - 1:0}→{cfg.gaugeMax:0} 순간 알림 1번, 가득에서 더 채워도 안 울림, 0에서 다시 채우면 또 1번 (알림 {r0}→{r1}→{r2}→{r3})");
            yield return new WaitForSeconds(0.4f);
        }

        // 궁 뒤에 평소 기술이 다 돌아오는지 (Review Focus 1). Task 5·6도 다시 쓴다
        IEnumerator AfterUltChecks(HealerController h, HealerUlt ult, string label, UltPhase phase = UltPhase.Idle)
        {
            yield return rig.UltReset();
            Check(ult.Phase == phase && !h.RightHand.UltLock && !h.LeftHand.UltLock && !h.RightHand.UltSpearBlock && !h.LeftHand.UltSpearBlock,
                  $"{label}: 궁 {phase}, 양손 잠금·창 막기 꺼짐 (궁 {ult.Phase})");
            rig.R.gripToggle = true;
            for (float t = 0f; t < 0.3f && !h.RightHand.IsLit; t += Time.deltaTime) yield return null;
            Check(h.RightHand.IsLit, $"{label}: 오른손 빈손 그립 → 빛 켜짐");
            yield return rig.UltReset();
            int s0 = slashes;
            yield return SlashTracked();
            Check(slashes == s0 + 1, $"{label}: 검기 나감 ({slashes - s0}번)");
            yield return rig.UltReset();
            yield return rig.GuardToggle();
            yield return new WaitForSeconds(0.1f);
            Check(h.Guard.IsUp, $"{label}: 가드 펼침");
            yield return rig.UltReset();
            yield return new WaitForSeconds(0.3f);
            pendantTakenBy = null;
            yield return rig.PendantSwap();
            Check(ReferenceEquals(pendantTakenBy, rig.rightInteractor) && ult.Phase == phase, $"{label}: 빛손 트리거로 펜던트 바꿔 쥐기 (궁 {ult.Phase})");
            yield return rig.UltReset();
        }

        // A) 본 흐름 뒤쪽: Gate 들어간 뒤 (Task 2)
        IEnumerator UltGateChecks(HealerController h, HealerUlt ult)
        {
            var cfg = h.cfg;
            var p = h.Pendant;
            float gate0 = ult.GateStartTime;
            Vector3 fwd = Vector3.ProjectOnPlane(h.Head.forward, Vector3.up).normalized;
            Vector3 want = h.Head.position + fwd * cfg.ultFloatForward + Vector3.down * cfg.ultFloatDown;
            yield return new WaitForSeconds(cfg.ultFloatTime + 0.1f);
            Check(ult.Ring && !ult.Ring.Shown, $"궁 시작 → 0.3초 안에 올린 고리 사라짐 ({cfg.ultFloatTime + 0.1f:0.0}초 뒤 {(ult.Ring && ult.Ring.Shown ? "보임" : "안 보임")})");
            Check(ult.Ring && ult.Ring.HaloRenderer && !ult.Ring.HaloShown, "궁 시작 → 올린 고리 광채도 사라짐");
            float d = Vector3.Distance(p.transform.position, want);
            Check(d <= 0.03f && p.HandCount == 0 && !(p.socket && p.socket.hasSelection) && p.UltHolding,
                  $"궁 시작 → {cfg.ultFloatTime}초 뒤 펜던트가 가슴 앞 {cfg.ultFloatForward}·눈 아래 {cfg.ultFloatDown}에 뜸 (어긋남 {d * 100f:0.0}cm, 쥔 손 {p.HandCount}, 소켓 {(p.socket && p.socket.hasSelection ? "O" : "X")})");
            Check(h.RightHand.UltLock && h.LeftHand.UltLock, "궁 동안 양손 잠금(UltLock) 켜짐");
            yield return new WaitForSeconds(1f);
            d = Vector3.Distance(p.transform.position, want);
            Check(d <= 0.03f && !p.Seated && p.HandCount == 0, $"1초 더 지나도 가슴으로 안 돌아가고 떠 있음 (어긋남 {d * 100f:0.0}cm)");

            // Review Focus 5: 궁 중 빈손 그립 → 빛 안 생김 (양손 다 그립을 새로 누름)
            rig.R.gripToggle = false;
            rig.L.gripToggle = false;
            yield return rig.Move(rig.R, rig.R.rest, 0.25f);
            yield return rig.Move(rig.L, rig.L.rest, 0.25f);
            yield return null;
            rig.R.gripToggle = true;
            rig.L.gripToggle = true;
            yield return new WaitForSeconds(0.3f);
            Check(!h.RightHand.IsLit && !h.LeftHand.IsLit, "궁 중 빈손 그립 → 양손 다 빛 안 생김");
            rig.R.gripToggle = false;
            rig.L.gripToggle = false;
            yield return new WaitForSeconds(0.1f);

            // 최종 리뷰 I2: 궁 직전에 그어 떠 있던 빛의 창 (설계 실패 목록 "궁 도중에 … 창 … 잘못 터진다") → 궁 중 그립으로 안 잡히고 안 날아감
            var spear = LightSpear.Create(h, h.RightHand, 1, h.spearVisualPrefab);
            yield return new WaitForSeconds(0.2f);
            bool floated = spear && spear.Floating;
            rig.R.gripToggle = true;
            yield return new WaitForSeconds(0.2f);
            bool grabbed = spear && spear.isSelected;
            rig.R.gripToggle = false;
            yield return new WaitForSeconds(0.1f);
            Check(floated && !grabbed && spear && spear.Floating && spear.ReleaseSpeed < 0f,
                  $"궁 중 떠 있는 빛의 창 자리에서 그립 → 안 잡히고 떠 있는 그대로 (뜸 {(floated ? "O" : "X")}, 잡힘 {(grabbed ? "O" : "X")}, 던져짐 {(spear && spear.ReleaseSpeed < 0f ? "X" : "O")})");
            if (spear) Destroy(spear.gameObject);
            yield return null;

            // 떠 있는 펜던트: 왼손이 먼저 쥐고 오른손도 쥠 → 나중 손 무시
            yield return rig.Move(rig.L, rig.ToBody(p.transform.position), 0.3f);
            yield return null;
            rig.L.gripToggle = true;
            yield return new WaitForSeconds(0.15f);
            bool lHeld = p.HeldBy(rig.L.ix);
            yield return rig.Move(rig.R, rig.ToBody(p.transform.position) + new Vector3(0.03f, 0f, 0f), 0.3f);
            yield return null;
            rig.R.gripToggle = true;
            yield return new WaitForSeconds(0.2f);
            Check(lHeld && p.HandCount == 1 && p.HeldBy(rig.L.ix) && !h.RightHand.IsLit,
                  $"떠 있는 펜던트를 왼손이 쥔 뒤 오른손도 쥠 → 왼손만 쥠 (쥔 손 {p.HandCount}, 왼손 {(p.HeldBy(rig.L.ix) ? "O" : "X")})");
            // 쥐었다 놓으면 다시 떠오른 자리로
            rig.R.gripToggle = false;
            yield return rig.Move(rig.L, rig.ToBody(p.transform.position) + new Vector3(0f, -0.1f, -0.05f), 0.25f);
            rig.L.gripToggle = false;
            yield return new WaitForSeconds(cfg.ultFloatTime + 0.15f);
            d = Vector3.Distance(p.transform.position, ult.FloatAnchor);
            Check(p.HandCount == 0 && !p.Seated && d <= 0.03f, $"Gate에서 떠 있는 펜던트를 쥐었다 놓음 → 가슴으로 안 가고 떠 있던 자리로 (어긋남 {d * 100f:0.0}cm)");

            // 정면 공격은 무효, 뒤 공격은 그대로
            var front = rig.AttackFrom(null, false, "정면");
            var backGo = new GameObject("UltTestBackAttacker");
            backGo.transform.position = rig.ToWorld(new Vector3(0f, 0f, -4f));
            var back = rig.AttackFrom(backGo.transform, true, "뒤");
            Destroy(backGo);
            Check(front == HealerDefenseResult.Nullified && back == HealerDefenseResult.None,
                  $"궁 중 정면 공격(패링 불가) → 무효, 뒤 공격 → 맞음 (정면 {front}, 뒤 {back})");
            // 최종 리뷰 I4: 기획 "정면공격은 다 막히게" — 바로 앞(1~1.5m)에서도 머리에서 잰 ±60° 안이면 막힘, 75°는 맞음
            var nearGo = new GameObject("UltTestNearAttacker");
            var nearMsg = new System.Text.StringBuilder();
            bool nearOk = true;
            foreach (var (dist, deg, block) in new[] { (4f, 0f, true), (1.5f, 50f, true), (1.5f, -50f, true), (1f, 50f, true), (0.4f, 0f, true), (1.5f, 75f, false), (4f, 75f, false) })
            {
                nearGo.transform.position = h.Head.position + Quaternion.AngleAxis(deg, Vector3.up) * ult.Forward * dist;
                var res = rig.AttackFrom(nearGo.transform, false, "가까운");
                nearOk &= (res == HealerDefenseResult.Nullified) == block;
                nearMsg.Append($" {dist}m {deg:0}° {res}");
            }
            Destroy(nearGo);
            Check(nearOk, $"궁 중 가까운 공격: 머리에서 ±{cfg.ultFrontAngle:0}° 안은 1m 앞에서도 무효, 75°는 맞음 ({nearMsg.ToString().Trim()})");
            Check(ult.Phase == UltPhase.Gate && Mathf.Approximately(ult.GateStartTime, gate0), $"여기까지 Gate 유지 (지금 {ult.Phase})");
        }

        // D) Gate 시간 초과 → 취소, 끄기
        IEnumerator UltFlowD(HealerController h, HealerUlt ult)
        {
            var cfg = h.cfg;
            float keep = cfg.ultTimeout;
            cfg.ultTimeout = 3f;
            bool empty = EmptyScene;
            if (empty)
            {
                SaveDummies();
                foreach (var (d, _, _) in dummySaved) d.gameObject.SetActive(false);
                Physics.SyncTransforms();
            }
            try
            {
                yield return rig.UltPrep(rig.L, rig.R);
                yield return rig.UltWrap(rig.R, 0, 1.2f);
                bool gate = ult.Phase == UltPhase.Gate;
                var door = ult.Gate;
                bool hadDoor = door;
                float t0 = ult.GateStartTime;
                while (ult.Phase == UltPhase.Gate && Time.time - t0 < 5f) yield return null;
                float cancelAt = Time.time - t0;
                var phase = ult.Phase;
                yield return new WaitForSeconds(cfg.ultDissolveTime * 0.5f);
                float dis = door ? door.DissolveAmount : -1f;
                Check(dis > 0.2f && dis < 0.8f, $"취소 → 문이 흩어지는 중 (흩어짐 시간 절반에 {dis:0.00})");
                var artD = UltGateArt.Load();
                if (artD && door)
                {
                    // 12/10 기획 "사라질때는 그냥 흐릿하게 페이드 아웃으로 처리해": 줄어들지 않고 제 크기 그대로 반투명(Fade 재질)으로 흐려진다
                    var msD = UltDoorArtMidSize(door, artD);
                    Check(Mathf.Abs(msD.y - cfg.ultGateHeight) <= 0.15f, $"취소 → 문짝은 제 크기 그대로 흐려짐, 안 줄어듦 (절반에 높이 {msD.y:0.00}m / {cfg.ultGateHeight}m)");
                    if (artD.HasFrame)
                    {
                        var frD = UltFrameArt(door, artD);
                        var fm = artD.frame.bounds;
                        float full = 0.5f * cfg.ultGateWidth * artD.frameOuter / Mathf.Max(0.5f * fm.size.x, 1e-4f) * fm.size.y;
                        Check(frD && Mathf.Abs(frD.bounds.size.y - full) <= 0.3f, $"취소 → 문틀도 제 크기 그대로 흐려짐 (절반에 높이 {(frD ? frD.bounds.size.y : -1f):0.0}m / {full:0.0}m)");
                    }
                    int artR = 0, faded = 0, shadowOn = 0;
                    float aMin = 9f, aMax = -9f;
                    var mpbD = new MaterialPropertyBlock();
                    foreach (var r in door.GetComponentsInChildren<MeshRenderer>())
                    {
                        var mf = r.GetComponent<MeshFilter>();
                        var mm = mf ? mf.sharedMesh : null;
                        if (!mm || (mm != artD.frame && mm != artD.leftLeaf && mm != artD.rightLeaf)) continue;
                        artR++;
                        bool fadeMat = r.sharedMaterials.Length > 0;
                        foreach (var m in r.sharedMaterials) fadeMat &= m && m.renderQueue >= 3000 && m.IsKeywordEnabled("_ALPHABLEND_ON");
                        r.GetPropertyBlock(mpbD);
                        float al = mpbD.isEmpty ? 1f : mpbD.GetColor("_Color").a;
                        aMin = Mathf.Min(aMin, al); aMax = Mathf.Max(aMax, al);
                        if (fadeMat && al > 0.2f && al < 0.8f) faded++;
                        if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) shadowOn++;
                    }
                    Check(artR >= 3 && faded == artR && shadowOn == 0,
                          $"취소 → 문틀·문짝 그림이 다 반투명 재질로 반쯤 흐림 (그림 {artR}개 중 {faded}개, 진하기 {aMin:0.00}~{aMax:0.00} / 0.2~0.8, 그림자 켠 것 {shadowOn} = 0)");
                    bool fadeAssets = artD.leafFadeMaterials != null && artD.leafFadeMaterials.Length > 0 && (!artD.HasFrame || (artD.frameFadeMaterials != null && artD.frameFadeMaterials.Length > 0));
                    if (fadeAssets)
                    {
                        foreach (var m in artD.leafFadeMaterials) fadeAssets &= m && m.IsKeywordEnabled("_ALPHABLEND_ON") && m.renderQueue >= 3000;
                        if (artD.frameFadeMaterials != null) foreach (var m in artD.frameFadeMaterials) fadeAssets &= m && m.IsKeywordEnabled("_ALPHABLEND_ON") && m.renderQueue >= 3000;
                    }
                    bool sharedClean = true;
                    foreach (var m in artD.leafMaterials) sharedClean &= m && m.renderQueue < 3000 && !m.IsKeywordEnabled("_ALPHABLEND_ON");
                    if (artD.frameMaterials != null) foreach (var m in artD.frameMaterials) sharedClean &= m && m.renderQueue < 3000 && !m.IsKeywordEnabled("_ALPHABLEND_ON");
                    Check(fadeAssets && sharedClean,
                          $"흐려지는 재질은 UltGateArt에 에셋으로 있음(빌드에 반투명 변형이 들어가게) {(fadeAssets ? "O" : "X")}, 원래 불투명 재질은 안 바뀜 {(sharedClean ? "O" : "X")}");
                }
                yield return new WaitForSeconds(cfg.ultDissolveTime * 0.5f + 0.1f);
                var p = h.Pendant;
                Check(gate && phase == UltPhase.Dissolving && cancelAt <= 3.2f && p.Seated && Mathf.Approximately(h.Gauge, cfg.gaugeMax) && ult.Phase == UltPhase.Idle,
                      $"시간 제한(3초로 줄임) → 취소: 펜던트 가슴, 게이지 {h.Gauge:0} 그대로, {cfg.ultDissolveTime + 0.1f:0.0}초 뒤 Idle (취소 {cancelAt:0.0}초, 지금 {ult.Phase}, 가슴 {(p.Seated ? "O" : "X")})");
                Check(gate && hadDoor && !door && !ult.Gate, $"취소 → {cfg.ultDissolveTime + 0.1f:0.0}초 안에 문 없어짐");
            }
            finally
            {
                cfg.ultTimeout = keep;
                if (empty) RestoreDummies();
            }
            yield return AfterUltChecks(h, ult, "시간 초과 취소 뒤");

            // Review Focus 1: Gate 중 HealerUlt 끄기 → 바로 정리
            yield return rig.UltPrep(rig.L, rig.R);
            yield return rig.UltWrap(rig.R, 0, 1.2f);
            bool gate2 = ult.Phase == UltPhase.Gate;
            yield return UltPushChecks(h, ult);
            var door2 = ult.Gate;
            bool hadDoor2 = door2;
            ult.enabled = false;
            bool locksOff = !h.RightHand.UltLock && !h.LeftHand.UltLock && ult.Phase == UltPhase.Idle;
            yield return null;
            Check(hadDoor2 && !door2, "Gate 중 HealerUlt 끄기 → 문 바로 없어짐");
            for (float t = 0f; t < 0.6f && !h.Pendant.Seated; t += Time.deltaTime) yield return null;
            bool seated = h.Pendant.Seated;
            ult.enabled = true;
            Check(gate2 && locksOff && seated && !h.Pendant.UltHolding,
                  $"Gate 중 HealerUlt 끄기 → 잠금 바로 꺼짐·Idle, 0.6초 안에 펜던트 가슴 (잠금 꺼짐 {(locksOff ? "O" : "X")}, 가슴 {(seated ? "O" : "X")})");
            yield return rig.UltReset();
        }

        // E) 트리거로 바꿔 쥔 펜던트(수동 잡기)로 궁 시작 → 강제 놓기 뒤 그 손이 다시 안 쥠
        IEnumerator UltFlowE(HealerController h, HealerUlt ult)
        {
            yield return rig.UltPrepSwap();
            var p = h.Pendant;
            bool ready = p.HeldBy(rig.R.ix) && h.LeftHand.IsLit;
            if (!ready) Debug.Log($"[SelfTest] 정보 흐름 E 준비: 오른손 쥠 {p.HeldBy(rig.R.ix)}, 쥔 손 {p.HandCount}, 왼손 빛 {h.LeftHand.IsLit}(단계 {h.LeftHand.Stage}), 오른손 빛 {h.RightHand.IsLit}, 가슴 {p.Seated}");
            yield return rig.UltWrap(rig.L, 1, 1.2f);
            bool gate = ult.Phase == UltPhase.Gate;
            yield return new WaitForSeconds(h.cfg.ultFloatTime + 0.3f);
            Check(ready && gate && p.HandCount == 0 && !p.HeldBy(rig.R.ix) && rig.R.Grip,
                  $"트리거로 바꿔 쥔 펜던트로 궁 시작 → 펜던트가 뜨고 0.3초 뒤에도 그 손(그립 쥔 채)이 다시 안 쥠 (준비 {(ready ? "O" : "X")}, {ult.Phase}, 쥔 손 {p.HandCount})");
            ult.Cancel();
            yield return rig.UltReset();
        }

        // C) 좌우 반대: 오른손 펜던트 · 나눠 받은 왼손 빛, 칸 9~17
        IEnumerator UltFlowC(HealerController h, HealerUlt ult)
        {
            yield return rig.UltPrep(rig.R, rig.L);
            bool ready = h.LeftHand.IsLit && h.Pendant.HeldBy(rig.R.ix);
            yield return rig.UltWrap(rig.L, 1, 1.2f);
            Check(ready && ult.Phase == UltPhase.Gate && !h.LeftHand.IsLit,
                  $"좌우 반대: 오른손 펜던트 + 나눠 받은 왼손 빛으로 칸 9~17 → 궁 시작 (준비 {(ready ? "O" : "X")}, 지금 {ult.Phase})");
            if (ult.Phase != UltPhase.Gate) yield break;
            // Review Focus 3·4: 오른손으로 떠 있는 펜던트를 쥐고 반대 방향(-90°)
            var k = ult.Keyhole;
            yield return rig.UltGrabFloat(rig.R);
            yield return rig.UltInsert(rig.R, 20f);
            for (float t = 0f; t < 0.3f && k && !k.Inserted; t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(h.cfg.ultInsertSnapTime + 0.05f);
            yield return rig.UltTwist(rig.R, -90f, 0.8f);
            for (float t = 0f; t < 0.3f && ult.Phase == UltPhase.Gate; t += Time.deltaTime) yield return null;
            Check(k && ult.Phase == UltPhase.Chained && ult.KeyHand == h.RightHand && h.Gauge <= 0.001f,
                  $"좌우 반대: 오른손으로 떠 있는 펜던트를 쥐고 -90° → Chained, 돌린 손 = 오른손, 게이지 0 ({ult.Phase}, 각도 {(k ? k.Angle : 0f):0.0}°)");
            yield return null;
            Check(ult.Chains && ult.Chains.Wrist == h.RightHand.HandTransform, "좌우 반대: 오른손으로 돌렸으면 사슬도 오른손");
            if (ult.Phase == UltPhase.Chained) yield return UltChainTimeoutChecks(h, ult);
            else ult.Cancel();
        }
    }
}
