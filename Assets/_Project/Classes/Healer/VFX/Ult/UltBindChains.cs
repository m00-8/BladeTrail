using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail.Healer
{
    // 네 문 안에서 나와 적을 묶는 사슬 그림 (설계 13장). 판정은 UltBind가 하고 여기서는 그리기만 한다.
    // 12/10 기획 "사슬이 문마다 2개씩이라 너무 초라해보여" → 비교 사진에서 "오 오 오 C다 C": 굵은 사슬(고리 42cm) + 가는 사슬(20cm)을 네 문에서.
    //
    // 문 나누기: 적에게 가까운 문 셋이 돌아가며 맡고, 제일 먼 문은 굵은 것 1 + 가는 것 2까지만, 구멍 높은 데로 넘어온다(적 하나면 7·7·7·3).
    //   적이 두 문 사이에 있어 먼 두 문이 비슷하게 멀면 넷이 똑같이 나눈다 (12/10 기획 "그냥 문끼리 적당하게 나눌순 없나?").
    // 문짝: 활짝(95°) 열린 문짝이 제 문에서 적으로 가는 길을 막으면 그 문짝만 130°로 젖힌다(PlanLeaves). 문짝이 도는 자리에 적이나 내가 있으면 안 젖힌다.
    // 길: 적 → 제 문 구멍 안의 점 → 그 직선 그대로 문 안 12w까지. 문 안 가운데에서 나오면 구멍에서 허공에 V자로 꺾여 보였다(영상 ultdemo06, 옆문).
    //   구멍 점은 문틀 두께와 열린 문짝 사이로 지나가게 고르고, 적에서 올려다본 기울기 40°를 안 넘는다. 그런 점이 없으면 다른 문을 먼저 쓴다.
    //   만들 때 내 몸(발~머리)에서 1m 안을 지나거나, 네 문의 문짝이나 다른 묶인 적의 몸을 뚫거나, 앞 가닥과 같은 자리로 나오면 같은 문의 높은 자리, 그다음 다른 문.
    //   다 막히면 내 몸을 피하는 게 먼저, 그다음 적게 뚫는 길.
    // 문 면 뒤쪽 고리(deep)는 그 문의 구멍 표시(UltGateInside) 자리에만 그린다: 문 옆 들판에서는 안 보이게.
    // 문짝이 60°만 열려도 묶기가 시작되니까 사슬이 나오면서 문짝을 마저 민다(UltGate.SwingWide).
    // 움직임: FlyTime에 날아와 감기고, UltBind 박자마다 ShakeTime 조이며 떨린다. 적이 움직이면 따라간다.
    // 풀림: 풀린 적의 사슬만 FreeTime에 흐려진다(_Fade, 손 사슬과 같음). 그리기는 UltChains처럼 카메라마다 RenderMeshInstanced.
    public class UltBindChains : MonoBehaviour
    {
        const float ThickLink = 0.42f, ThinLink = 0.2f;
        const float FlyTime = 0.3f, DeepPart = 0.35f, Spread = 0.06f, ShakeTime = 0.15f, FreeTime = 0.5f;
        const float Deep = 12f, MaxSlope = 40f, FrameDeep = 1.07f, SwingTime = 0.15f, Sag = 0.15f, BodyClear = 1.1f, FoeClear = 0.1f, Twin = 0.2f, HeadFree = 0.74f, EvenFar = 1.2f;
        const float TickGlow = 0.15f;   // 박자 때 밝아지는 정도. 1이면 금색이 흰노랑으로 날아가고 0.5초마다 화면이 번쩍인다 (촬영 bind01)
        const int Batch = 250;

        // 문 구멍에서 지나는 자리 (구멍 반폭 배수). 비교 사진 C안과 같은 자리
        static readonly Vector2[] ThickSpots = { new Vector2(-0.45f, 0.8f), new Vector2(0.5f, 1.9f) };
        static readonly Vector2[] ThinSpots = { new Vector2(-0.62f, 0.45f), new Vector2(0.62f, 0.6f), new Vector2(-0.3f, 1.35f), new Vector2(0.4f, 1.7f), new Vector2(-0.66f, 2.1f) };
        static readonly Vector2[] HighSpots = { new Vector2(0.3f, 2.6f), new Vector2(-0.5f, 2.5f), new Vector2(0.65f, 2.3f), new Vector2(-0.2f, 2.3f), new Vector2(0.05f, 2.5f) };
        static readonly int PulseId = Shader.PropertyToID("_Pulse"), FadeId = Shader.PropertyToID("_Fade");

        class Strand
        {
            public int gate, target;
            public bool thick;
            public float size, at, tilt, turns, hand, delay;
            public Vector2 spot;
            public readonly List<Vector3> deep = new List<Vector3>();   // 문 면 → 문 안 깊은 데
            public readonly List<Vector3> near = new List<Vector3>();   // 문 면 → 적, 감긴 끝까지
            public bool blocked;   // 문틀과 문짝 사이로 곧게 지나갈 자리가 없음
            public float deepLen, nearLen, deepShown, nearShown;
        }

        // 적 하나의 사슬 묶음 (따로 흐려진다)
        class Bundle
        {
            public UltBind.Target target;
            public Bounds body, builtDeep, builtNear;
            public Quaternion lean;
            public bool built, shook;
            public float fade = 1f, outAt, outFor, outFrom;
            public readonly List<Strand> strands = new List<Strand>();
            public readonly List<Matrix4x4> near = new List<Matrix4x4>();
            public readonly List<Matrix4x4>[] deep = { new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>() };
            public Bounds nearBox;
            public readonly Bounds[] deepBox = new Bounds[4];
            public readonly MaterialPropertyBlock look = new MaterialPropertyBlock();
        }

        readonly List<Bundle> bundles = new List<Bundle>();
        readonly List<Strand> all = new List<Strand>();
        Bounds[] bodies;   // 길을 고를 때 적들의 몸
        readonly Transform[] gates = new Transform[4];
        readonly bool[,] pushed = new bool[4, 2];   // 더 젖힐 문짝 (문, 0 = 문 로컬 -x 왼쪽 · 1 = +x 오른쪽)
        float leafTop;
        UltBind bind;
        float w, spawnTime, shakeAt = -1f;
        Mesh link;
        Material nearMat, nearFade;
        readonly Material[] deepMat = new Material[4], deepFade = new Material[4];

        public int StrandCount => all.Count;
        public bool IsThick(int i) => all[i].thick;

        // 적이 많으면 한 마리에 감기는 수를 줄인다 (기획 "많아지면 좀 퀄리티가 떨어져도 괜찮지 않을까?")
        public static void StrandsPerTarget(int targets, out int thick, out int thin)
        {
            (thick, thin) = targets <= 1 ? (7, 17) : targets <= 3 ? (4, 8) : targets <= 7 ? (2, 4) : (1, 3);
        }

        public static UltBindChains Spawn(HealerController h, UltFourGates ring, UltBind bind)
        {
            var c = new GameObject("UltBindChains").AddComponent<UltBindChains>();
            c.bind = bind;
            c.w = 0.5f * h.cfg.ultGateWidth;
            c.leafTop = h.cfg.ultGateHeight;
            c.spawnTime = Time.time;
            for (int g = 0; g < 4; g++) c.gates[g] = ring.Gates[g].transform;
            c.link = UltChainMesh.Link();
            c.NewMaterials(ring);
            Vector3 head = h.Head ? h.Head.position : ring.Center + Vector3.up * 1.6f;
            Vector3 feet = new Vector3(head.x, h.Origin ? h.Origin.position.y : head.y - 1.6f, head.z);
            StrandsPerTarget(bind.Targets.Count, out int thick, out int thin);
            c.bodies = new Bounds[bind.Targets.Count];
            for (int t = 0; t < c.bodies.Length; t++) bind.Targets[t].TryBounds(out c.bodies[t]);
            c.PlanLeaves(feet);
            for (int t = 0; t < bind.Targets.Count; t++) c.Plan(t, thick, thin, feet, head);
            if (c.all.Count > 0)
                for (int g = 0; g < 4; g++) ring.Gates[g].SwingWide(SwingTime, c.pushed[g, 0] ? UltGate.PushedAngle : UltGate.WideAngle, c.pushed[g, 1] ? UltGate.PushedAngle : UltGate.WideAngle);
            bind.Ticked += c.OnTick;
            c.LateUpdate();
            return c;
        }

        void NewMaterials(UltFourGates ring)
        {
            nearMat = Mat(2020, 0, false);
            nearFade = Mat(3000, 0, true);
            for (int g = 0; g < 4; g++)
            {
                int hole = ring.Gates[g].Inside ? ring.Gates[g].Inside.Stencil : 0;
                deepMat[g] = Mat(2020, hole, false);
                deepFade[g] = Mat(2020, hole, true);   // 흐려져도 닫는 판(2030)보다 먼저
            }
        }

        static Material Mat(int queue, int hole, bool fade)
        {
            var m = UltChainMesh.NewMaterial();
            m.renderQueue = queue;
            if (hole > 0)
            {
                m.SetFloat("_HoleRef", hole);
                m.SetFloat("_HoleComp", (float)UnityEngine.Rendering.CompareFunction.Equal);
            }
            if (fade)
            {
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
            }
            return m;
        }

        // 어느 문짝을 더 젖힐지 먼저 다 정한다 (가닥 순서에 안 휘둘리게)
        void PlanLeaves(Vector3 feet)
        {
            for (int g = 0; g < 4; g++)
                for (int side = 0; side < 2; side++)
                {
                    bool want = false;
                    foreach (var b in bodies)
                    {
                        Vector3 m = gates[g].InverseTransformPoint(b.center);
                        if (m.x >= 0f != (side == 1)) continue;
                        float wide = Room(m, false), more = Room(m, true);
                        want |= wide < 0.3f * w && more > Mathf.Max(wide, 0f);
                    }
                    if (!want || InSweep(g, side, feet, w + 0.4f)) continue;
                    bool free = true;
                    foreach (var b in bodies) free &= !InSweep(g, side, b.center, w - 0.35f + Mathf.Max(b.extents.x, b.extents.z));   // 끝이 어깨를 스치는 것까지는 둔다
                    pushed[g, side] = free;
                }
        }

        // 문짝이 활짝(95°)에서 더 젖혀질 때 지나는 부채꼴 안인가
        bool InSweep(int g, int side, Vector3 p, float reach)
        {
            Vector3 l = gates[g].InverseTransformPoint(p);
            float x = (side == 1 ? l.x : -l.x) - w;
            float a = Mathf.Atan2(l.z, -x) * Mathf.Rad2Deg;
            return x * x + l.z * l.z < reach * reach && a > UltGate.WideAngle - 10f && a < UltGate.PushedAngle + 10f;
        }

        // 문 로컬의 점 m으로 가는 사슬이 지날 수 있는 구멍 x의 폭 (음수 = 길이 없음)
        float Room(Vector3 m, bool push) => Span(m, push, out float lo, out float hi) ? hi - lo : -1f;

        // 구멍 x 범위: 문틀 두께(FrameDeep) 안에서 옆 기둥에 안 닿고, m 쪽 문짝 끝 안으로 지나간다
        bool Span(Vector3 m, bool push, out float lo, out float hi)
        {
            float mz = Mathf.Max(m.z, 0.5f), kIn = FrameDeep * w / mz;
            lo = Mathf.Max(-0.7f * w, (m.x * kIn - 0.85f * w) / (1f + kIn));
            hi = Mathf.Min(0.7f * w, (m.x * kIn + 0.85f * w) / (1f + kIn));
            float sign = m.x >= 0f ? 1f : -1f, mx = Mathf.Abs(m.x);
            float px = (push ? 1.58f : 0.9f) * w, pz = (push ? 0.77f : 1f) * w, k = pz / mz;   // 문짝 끝에서 조금 안쪽
            if (k < 0.9f)
            {
                float limit = (px - mx * k) / (1f - k);
                if (sign > 0f) hi = Mathf.Min(hi, limit); else lo = Mathf.Max(lo, -limit);
            }
            else if (mx > (push ? 0.85f * w + 0.84f * mz : 0.9f * w)) return false;   // 문짝 끝보다 문에 가까운데 문짝 바깥쪽
            return lo <= hi;
        }

        // 위에서 본 가닥(감기기 전까지)이 네 문의 문짝 여덟 중 몇 개를 지나나
        int LeavesCut(Strand s, int last)
        {
            int n = 0;
            for (int g = 0; g < 4; g++)
                for (int side = 0; side < 2; side++)
                {
                    float a = (pushed[g, side] ? UltGate.PushedAngle : UltGate.WideAngle) * Mathf.Deg2Rad, sign = side == 1 ? 1f : -1f;
                    Vector2 A = new Vector2(sign * w, 0f), B = new Vector2(sign * w * (1f - 1.03f * Mathf.Cos(a)), 1.03f * w * Mathf.Sin(a));
                    Vector3 p = gates[g].InverseTransformPoint(s.near[0]);
                    for (int q = 0; q < last - 1;)
                    {
                        q = Mathf.Min(q + 4, last - 1);
                        Vector3 to = gates[g].InverseTransformPoint(s.near[q]);
                        Vector2 C = new Vector2(p.x, p.z), D = new Vector2(to.x, to.z);
                        bool cut = Mathf.Min(p.y, to.y) < leafTop && Turn(A, B, C) * Turn(A, B, D) < 0f && Turn(C, D, A) * Turn(C, D, B) < 0f;
                        p = to;
                        if (!cut) continue;
                        n++;
                        break;
                    }
                }
            return n;
        }

        static float Turn(Vector2 a, Vector2 b, Vector2 p) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);

        // 적 하나: 가닥마다 문·자리·감는 높이를 정한다 (한 번만)
        void Plan(int t, int thick, int thin, Vector3 feet, Vector3 head)
        {
            var target = bind.Targets[t];
            var b = new Bundle { target = target, body = bodies[t] };
            b.lean = Quaternion.Euler(0f, target.root ? target.root.eulerAngles.y : 0f, 0f);
            bundles.Add(b);
            var order = new List<int> { 0, 1, 2, 3 };
            float Away(int g) => Vector3.ProjectOnPlane(gates[g].position - b.body.center, Vector3.up).sqrMagnitude;
            order.Sort((x, y) => Away(x) != Away(y) ? Away(x).CompareTo(Away(y)) : x.CompareTo(y));
            float small = Mathf.Clamp(b.body.size.y / 1.8f, 0.4f, 1f);   // 작은 적엔 고리도 작게
            bool even = Away(order[3]) <= EvenFar * EvenFar * Away(order[2]);   // 먼 두 문이 비슷하게 멀다
            var used = new int[2, 4];
            for (int k = 0, turn = 0; k < thick + thin; k++)
            {
                bool big = k < thick;
                if (k == thick && thick >= 4) turn = 0;   // 적은 수면 가는 것이 굵은 것 다음 문부터 이어 맡는다
                int kind = big ? 0 : 1;
                while (!even && turn % 4 == 3 && used[kind, 3] >= (big ? 1 : 2)) turn++;   // 제일 먼 문은 굵은 것 1, 가는 것 2까지
                int n = turn++ % 4, i = used[kind, n]++;
                var s = new Strand
                {
                    target = t, thick = big, size = (big ? ThickLink : ThinLink) * small, hand = i % 2 == 0 ? 1f : -1f,
                    delay = Spread * ((k * 0.618034f) % 1f),
                };
                if (n == 3 && !even)
                {
                    s.spot = HighSpots[big ? 0 : 1 + i % 2];
                    s.at = big ? 0.62f : i == 0 ? 0.6f : 0.5f;
                    s.tilt = big ? 10f : i == 0 ? -8f : 12f;
                    s.turns = 0.5f;
                }
                else if (big)
                {
                    s.spot = ThickSpots[i % 2];
                    s.at = 0.3f + 0.12f * i + 0.05f * n;
                    s.tilt = (i % 2 == 0 ? 14f : -18f) + 4f * n;
                    s.turns = i == 0 ? 1.25f : 0.5f;
                }
                else
                {
                    s.spot = ThinSpots[i % 5];
                    s.at = 0.2f + 0.075f * i + 0.02f * n;
                    s.tilt = (i % 2 == 0 ? 1f : -1f) * (8f + 4f * i);
                    s.turns = i % 3 == 0 ? 1.25f : 0.5f;
                }
                PickWay(b, s, order, n, feet, head);
                b.strands.Add(s);
                all.Add(s);
            }
        }

        // 안 막힌 길: 제 문의 제 자리 → 제 문의 높은 자리 → 이 적의 사슬이 적게 나온 문부터 (모서리 쪽 적은 가까운 두 문이 문짝에 막힌다. 한 문에 안 몰리게)
        void PickWay(Bundle b, Strand s, List<int> order, int n, Vector3 feet, Vector3 head)
        {
            float best = -1f;
            int bestGate = order[n], bestBad = int.MaxValue;
            Vector2 own = s.spot, bestSpot = own;
            var load = new int[4];
            foreach (var o in b.strands) load[o.gate]++;
            var ranks = new List<int> { 0, 1, 2, 3 };
            ranks.Sort((x, y) => x == y ? 0 : x == n ? -1 : y == n ? 1 : load[order[x]] != load[order[y]] ? load[order[x]].CompareTo(load[order[y]]) : x.CompareTo(y));
            for (int round = 0; round < 2; round++)   // 두 번째 바퀴: 그래도 막히면(문짝에 붙어 선 적) 구멍을 촘촘히 훑는다
            foreach (int rank in ranks)
            {
                int j = (rank - n + 4) % 4;
                s.gate = order[rank];
                for (int k = round == 0 ? -1 : 0; k < (round == 0 ? HighSpots.Length : 20); k++)
                {
                    s.spot = round == 1 ? new Vector2(-0.6f + 0.3f * (k % 5), 0.6f + 0.5f * (k / 5)) : k >= 0 ? HighSpots[k] : new Vector2(own.x > 0f ? own.x - 0.11f * j : own.x + 0.11f * j, own.y + 0.16f * j);   // 옮겨 간 문의 제 가닥과 안 겹치게
                    BuildPath(b, s, 0f);
                    float clear = Mathf.Min(BodyClear, Clearance(b, s, feet, head, out int bad));   // 1.1m 넘으면 다 같다
                    if (clear < best || (clear == best && bad >= bestBad)) continue;
                    best = clear; bestBad = bad; bestGate = s.gate; bestSpot = s.spot;
                    if (best >= BodyClear && bad == 0) return;
                }
            }
            s.gate = bestGate;
            s.spot = bestSpot;
        }

        // 감기기 전까지의 길이 내 몸에서 떨어진 거리. bad = 같은 구멍 자리로 나오는 앞 가닥 수 + 10 × (뚫는 문틀·문짝·다른 적 수)
        float Clearance(Bundle b, Strand s, Vector3 feet, Vector3 head, out int bad)
        {
            bad = s.blocked ? 10 : 0;
            foreach (var o in b.strands) if (o.gate == s.gate && (o.near[0] - s.near[0]).sqrMagnitude < Twin * Twin) bad++;
            float clear = float.MaxValue, d = 0f, until = s.nearLen - WrapLength(b, s);
            int last = 0;
            for (; last < s.near.Count; last++)
            {
                if (last > 0) d += Vector3.Distance(s.near[last - 1], s.near[last]);
                if (d > until) break;
                clear = Mathf.Min(clear, ToSegment(s.near[last], feet, head));
            }
            bad += 10 * LeavesCut(s, last);
            for (int t = 0; t < bind.Targets.Count; t++)
            {
                if (t == s.target || !bind.Targets[t].body) continue;
                var box = bodies[t];
                box.Expand(2f * (FoeClear + UltChainMesh.HalfWidth * s.size));
                for (int q = 1; q < last; q++)
                {
                    Vector3 a = s.near[q - 1], to = s.near[q] - a;
                    if (!box.Contains(a) && !(box.IntersectRay(new Ray(a, to), out float at) && at <= to.magnitude)) continue;
                    bad += 10;
                    break;
                }
            }
            return clear;
        }

        static float ToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            float k = Mathf.Clamp01(Vector3.Dot(p - a, b - a) / Mathf.Max((b - a).sqrMagnitude, 1e-6f));
            return Vector3.Distance(p, a + (b - a) * k);
        }

        static float WrapRadius(Bundle b, Strand s) => Mathf.Clamp(Mathf.Max(b.body.extents.x, b.body.extents.z) + 0.05f, 0.3f, 1.2f) + UltChainMesh.HalfWidth * s.size;
        static float WrapLength(Bundle b, Strand s) => 2f * Mathf.PI * s.turns * WrapRadius(b, s);

        // 가닥 하나의 길. shake 1 → 0: 박자 직후 조이며 떨림 (문 면에서는 0이라 문 안쪽 고리는 그대로)
        void BuildPath(Bundle b, Strand s, float shake)
        {
            var gt = gates[s.gate];
            float tall = b.body.size.y, rad = WrapRadius(b, s), climb = 0.8f * s.size * s.turns;
            float top = HeadFree * tall - climb - rad * Mathf.Abs(Mathf.Sin(s.tilt * Mathf.Deg2Rad)) - UltChainMesh.HalfWidth * s.size;
            Vector3 mid = new Vector3(b.body.center.x, b.body.min.y + Mathf.Max(0.12f * tall, Mathf.Min(s.at * tall, top)), b.body.center.z);

            // 구멍 점 (문 로컬)과 감기기 시작하는 점. 문 바로 앞이나 비스듬한 적은 몸 가운데와 닿는 점의 방향이 많이 달라서 닿는 점으로 다시 고른다
            var lean = Quaternion.AngleAxis(s.tilt, b.lean * Vector3.forward);
            float r = rad * (1f - 0.06f * shake);
            Vector3 m = gt.InverseTransformPoint(mid), way = default, toGate = default, side = default;
            for (int again = m.z < w || Mathf.Abs(m.x) > m.z ? 3 : 1; again > 0; again--)
            {
                s.blocked = !Span(m, pushed[s.gate, m.x >= 0f ? 1 : 0], out float lo, out float hi) || m.z < 0.3f;
                float x = lo <= hi ? Mathf.Lerp(lo, hi, 0.5f + 0.5f * s.spot.x / 0.7f) : Mathf.Clamp(0.5f * (lo + hi), -0.7f * w, 0.7f * w), kIn = FrameDeep * w / Mathf.Max(m.z, 0.5f);
                float y = Mathf.Min(s.spot.y * w, m.y + Mathf.Tan(MaxSlope * Mathf.Deg2Rad) * new Vector2(m.x - x, m.z).magnitude, (2.8f * w + m.y * kIn) / (1f + kIn));
                way = gt.TransformPoint(new Vector3(x, Mathf.Max(0.15f * w, y), 0f));
                toGate = Vector3.ProjectOnPlane(way - mid, Vector3.up).normalized;
                if (toGate.sqrMagnitude < 0.5f) toGate = -gt.forward;
                side = Vector3.Cross(Vector3.up, toGate) * s.hand;
                m = gt.InverseTransformPoint(mid + lean * (side * rad));
            }
            Vector3 touch = mid + lean * (side * r);

            // 구멍 → 적: 끝이 감기는 방향으로 닿는 삼차 곡선, 살짝 처짐, 떨림
            Vector3 dir = (touch - way).normalized;
            float len = Vector3.Distance(way, touch);
            Vector3 arrive = lean * -toGate, c1 = way + dir * (len / 3f), c2 = touch - arrive * Mathf.Min(len / 3f, 0.8f);
            Vector3 across = Vector3.Cross(dir, Vector3.up).normalized;
            s.near.Clear();
            s.near.Add(way);
            for (int k = 1; k <= 32; k++)
            {
                float q = k / 32f, u = 1f - q;
                Vector3 p = u * u * u * way + 3f * u * u * q * c1 + 3f * u * q * q * c2 + q * q * q * touch;
                p += Vector3.down * (4f * Sag * q * u);
                if (shake > 0f) p += (across * Mathf.Sin(18f * q + 90f * Time.time) + Vector3.up * Mathf.Cos(15f * q + 80f * Time.time)) * (0.05f * shake * Mathf.Sin(Mathf.PI * q));
                s.near.Add(p);
            }
            // 문 안: 구멍에서의 방향 그대로 뒤로 곧게
            s.deep.Clear();
            s.deep.Add(way);
            s.deep.Add(way - (dir * len + Vector3.down * (4f * Sag)).normalized * (Deep * w));
            int steps = Mathf.CeilToInt(28f * s.turns);
            for (int k = 1; k <= steps; k++)
            {
                float a = 2f * Mathf.PI * s.turns * k / steps;
                s.near.Add(mid + lean * ((side * Mathf.Cos(a) - toGate * Mathf.Sin(a)) * r) + Vector3.up * (climb * k / steps));
            }
            s.deepLen = Length(s.deep);
            s.nearLen = Length(s.near);
        }

        static float Length(List<Vector3> p)
        {
            float d = 0f;
            for (int k = 1; k < p.Count; k++) d += Vector3.Distance(p[k - 1], p[k]);
            return d;
        }

        void OnTick(int _) => shakeAt = Time.time;

        void LateUpdate()
        {
            float age = Time.time - spawnTime;
            float shake = shakeAt >= 0f ? Mathf.Clamp01(1f - (Time.time - shakeAt) / ShakeTime) : 0f;
            bool flying = age < FlyTime + Spread + 0.05f;
            for (int i = bundles.Count - 1; i >= 0; i--)
            {
                var b = bundles[i];
                if (b.target.Released && b.outFor <= 0f) Free(b, FreeTime);
                if (b.outFor > 0f) b.fade = b.outFrom * Mathf.Clamp01(1f - (Time.time - b.outAt) / b.outFor);
                if (b.fade <= 0f)
                {
                    foreach (var s in b.strands) all.Remove(s);
                    bundles.RemoveAt(i);
                    continue;
                }
                if (!b.target.Released && b.target.TryBounds(out var now)) b.body = now;
                // 안 움직이고 안 떨리면 놓아둔 고리를 그대로 쓴다. 문 안쪽 고리는 떨려도 그대로
                bool deep = flying || !b.built || Moved(b.body, b.builtDeep, 0.02f);
                bool near = deep || shake > 0f || b.shook || Moved(b.body, b.builtNear, 0.001f);
                if (near) Rebuild(b, age, shake, deep);
                b.look.SetFloat(FadeId, b.fade);
                b.look.SetFloat(PulseId, TickGlow * shake * shake);
            }
        }

        static bool Moved(Bounds a, Bounds b, float by) => (a.center - b.center).sqrMagnitude > by * by || (a.size - b.size).sqrMagnitude > by * by;

        void Rebuild(Bundle b, float age, float shake, bool deep)
        {
            b.built = true;
            b.shook = shake > 0f;
            b.builtNear = b.body;
            b.near.Clear();
            b.nearBox = b.body;
            if (deep)
            {
                b.builtDeep = b.body;
                for (int g = 0; g < 4; g++) { b.deep[g].Clear(); b.deepBox[g] = new Bounds(gates[g].position, Vector3.one); }
            }
            foreach (var s in b.strands)
            {
                BuildPath(b, s, shake);
                // 날아오기: 문 안 깊은 데서 문까지 DeepPart, 문에서 적을 감는 데까지 나머지
                float k = Mathf.Clamp01((age - s.delay) / FlyTime);
                s.deepShown = s.deepLen * Mathf.Clamp01(k / DeepPart);
                s.nearShown = s.nearLen * Mathf.Clamp01((k - DeepPart) / (1f - DeepPart));
                Place(s.near, s.size, 0, 0f, s.nearShown, b.near, ref b.nearBox);
                if (deep) Place(s.deep, s.size, 1, s.deepLen - s.deepShown, s.deepLen, b.deep[s.gate], ref b.deepBox[s.gate]);
            }
            b.nearBox.Expand(2f * ThickLink);
            if (deep) for (int g = 0; g < 4; g++) b.deepBox[g].Expand(2f * ThickLink);
        }

        // 길을 따라 from~to 길이 안에 고리를 놓는다: 고리마다 길 둘레 90° 번갈아 (odd: 첫 고리가 돌아간 쪽인가 — 문 면에서 두 토막이 이어지게)
        static void Place(List<Vector3> p, float size, int odd, float from, float to, List<Matrix4x4> into, ref Bounds box)
        {
            float pitch = UltChainMesh.Pitch * size, start = 0f;
            Vector3 T = (p[1] - p[0]).normalized;
            Vector3 N = Vector3.Cross(T, Vector3.up);
            N = (N.sqrMagnitude > 1e-6f ? N.normalized : Vector3.right) + Vector3.up;
            var scale = Vector3.one * size;
            int n = 0;
            for (int k = 1; k < p.Count; k++)
            {
                Vector3 d = p[k] - p[k - 1];
                float len = d.magnitude;
                if (len < 1e-5f) continue;
                T = d / len;
                N = Vector3.ProjectOnPlane(N, T);
                N = N.sqrMagnitude > 1e-8f ? N.normalized : Vector3.ProjectOnPlane(Vector3.up, T).normalized;
                box.Encapsulate(p[k]);
                for (float mid = (n + 0.5f) * pitch; mid <= start + len; mid = (++n + 0.5f) * pitch)
                {
                    if (mid > to) return;
                    if (mid < from) continue;
                    Vector3 up = ((n + odd) & 1) == 0 ? N : Vector3.Cross(T, N);
                    into.Add(Matrix4x4.TRS(p[k - 1] + T * (mid - start), Quaternion.LookRotation(T, up), scale));
                }
                start += len;
            }
        }

        // 지금 보이는 길: 문 안 깊은 데 → 적에게 감긴 끝
        public void GetStrand(int i, List<Vector3> into, out int gate, out int target)
        {
            into.Clear();
            var s = all[i];
            gate = s.gate;
            target = s.target;
            for (int k = s.deep.Count - 1; k > 0; k--) into.Add(s.deep[k]);
            float left = s.nearShown;
            into.Add(s.near[0]);
            for (int k = 1; k < s.near.Count && left > 0f; k++)
            {
                float len = Vector3.Distance(s.near[k - 1], s.near[k]);
                into.Add(len <= left ? s.near[k] : Vector3.Lerp(s.near[k - 1], s.near[k], left / len));
                left -= len;
            }
        }

        // 놓인 고리 (시험·촬영용). near = 문 밖, deep = 문 안
        public int GetLinks(List<Matrix4x4> near, List<Matrix4x4> deep)
        {
            near.Clear();
            deep.Clear();
            foreach (var b in bundles)
            {
                near.AddRange(b.near);
                foreach (var d in b.deep) deep.AddRange(d);
            }
            return near.Count + deep.Count;
        }

        // 다 풀고 seconds 동안 흐려진 뒤 지운다. 풀리는 중이면 지금 진하기에서 다시
        public void Release(float seconds)
        {
            foreach (var b in bundles) Free(b, seconds);
            Destroy(gameObject, Mathf.Max(0f, seconds));
        }

        static void Free(Bundle b, float seconds)
        {
            b.outFrom = b.fade;
            b.outAt = Time.time;
            b.outFor = Mathf.Max(0.01f, seconds);
        }

        void OnEnable() => Camera.onPreCull += DrawFor;
        void OnDisable() => Camera.onPreCull -= DrawFor;

        void DrawFor(Camera cam)
        {
            if (!cam || !link) return;
            foreach (var b in bundles)
            {
                bool fading = b.fade < 1f;
                Draw(cam, b.near, fading ? nearFade : nearMat, b.nearBox, b.look);
                for (int g = 0; g < 4; g++) Draw(cam, b.deep[g], fading ? deepFade[g] : deepMat[g], b.deepBox[g], b.look);
            }
        }

        void Draw(Camera cam, List<Matrix4x4> links, Material m, Bounds box, MaterialPropertyBlock look)
        {
            if (links.Count == 0 || !m) return;
            var rp = new RenderParams(m)
            {
                camera = cam,
                layer = gameObject.layer,
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                receiveShadows = false,
                worldBounds = box,
                matProps = look,
            };
            for (int s = 0; s < links.Count; s += Batch) Graphics.RenderMeshInstanced(rp, link, 0, links, Mathf.Min(Batch, links.Count - s), s);
        }

        void OnDestroy()
        {
            if (bind) bind.Ticked -= OnTick;
            if (link) Destroy(link);
            if (nearMat) Destroy(nearMat);
            if (nearFade) Destroy(nearFade);
            for (int g = 0; g < 4; g++) { if (deepMat[g]) Destroy(deepMat[g]); if (deepFade[g]) Destroy(deepFade[g]); }
        }
    }
}
