using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail.Healer
{
    // 4단계 사슬 (설계 6.5 논리, 모양은 Task 9).
    // 문짝 앞면에서 날아와(ultChainFlyTime) 돌린 손목에 감긴다(ultChainCoilTime).
    // 한꺼번에 안 온다(12/9 기획 "1~2개씩 무작위로 와서 묶으면"): Spawn 때 가닥 순서를 섞어 1~2가닥씩 묶고,
    // 묶음마다 0초 ~ ultChainStagger초에 고르게 출발한다. 다 감기는 때 = 마지막 묶음 출발 + 날기 + 감기.
    //
    // 붙은 자리 (12/10 기획 "한 문짝씩 십자가 정 중앙에 1개, 십자가 근처에 3개, 십자가 아래쪽 다른 문양에 2개, 문짝 윗쪽 반원과 십자가 사이 틈에 있는
    //   경첩에서 먼 문양에 1개씩. 총 14개네 사슬이"):
    // - 문짝마다 문양 7자리(십자가 가운데·위 끝·양 팔 끝, 아래 마름모 양쪽 잎, 이음매 쪽 꽃 장식) = 14가닥. 자리는 문짝 메시에서 잰 점(UltGateArt.left/rightLeafOrnaments,
    //   UltGate.OrnamentLocal)에서 3cm 앞, 그 문짝에 붙어 같이 돈다. 문짝 그림이 없을 때만 예전 아치(160°→20°, ultChainCount가닥)로 놓는다.
    //
    // 손목에서 빠지는 자리 (부채꼴의 꼭짓점):
    // - 모든 가닥이 손목 한곳에 모여 나가 문양 자리로 퍼진다. 손목에서 넓게 펼치면 눈에서 손목 폭과 문 쪽 폭이 같아 부채꼴이 아니라 커튼으로 보였다(12/9).
    // - 모인 자리 가운데 = 붙은 자리들 방향(팔 축 둘레 평균)을 손등 기준 ±73° 안으로 묶은 곳. 손바닥 쪽으로는 안 나가서 가슴·펜던트 쪽을 덜 지난다(설계 6.5).
    // - 빠진 점들 = 붙은 자리 배치를 그대로 줄인 닮은꼴(가로 반폭 2.5cm). 곧게 펴지면 원래 배치와 닮은꼴을 잇는 직선이 모두 한 점을 지나 어느 눈에서도 안 엇갈린다.
    //   (문짝 그림이 없을 때는 예전처럼 문짝 가로 순서대로 가닥마다 1.2cm씩 옆.)
    //
    // 끊김 (12/9 기획 "끊기는건 어느 한 지점이 끊기게 해. 저렇게 와르르 하지말고. 그리고 끊기고 나선 흐릿해지다가 사라져야해"):
    // - 재끼면(Break) 가닥마다 문에서 40~55% 지점(눈에서 화면 가운데쯤) 한 군데가 끊긴다. 문 토막은 문짝에, 손 토막은 손목 감김에 매달린 채 늘어진다.
    // - 토막은 위치 기반 줄(점 48개, 길이 고정, 중력)로 움직인다. 끊긴 끝은 눈에서 보이게 시선과 사슬에 수직으로 서로 반대쪽(4m/s)과
    //   제 쪽으로(1.5m/s, 더 세면 손 토막이 손목 밑에 뭉쳐 큰 고리가 눈앞에 쌓인다) 튕긴다. 눈에서는 사슬이 거의 정면으로 뻗어 있어 사슬 방향으로만 튕기면 끊긴 게 안 보인다.
    // - 문 토막은 문짝 앞면 앞에 머문다(열리는 문짝을 안 뚫음).
    // - 고리 크기는 그대로, 셰이더 _Fade로 ultChainBreakTime 동안 흐려져 사라진다(반투명, ZWrite 끔).
    // - 사슬 물체는 고리 없이 궁 끝(Dissolve)까지 남는다(HealerUlt가 Chains를 계속 본다).
    // 문이 아직 솟는 중이면(UltGate.LookDrop) 붙은 자리도 그림을 따라 그만큼 아래다.
    //
    // 그리기:
    // - 코드로 만든 금 고리(UltChainMesh.Link)를 길을 따라 이어 붙인다. 고리마다 90°씩 번갈아 돌린다.
    // - Graphics.RenderMeshInstanced로 그린다. 카메라마다 Camera.onPreCull에서 그려서, 촬영 도구가 프레임 끝에 직접 Render해도 보인다.
    // - 콜라이더 없음.
    //
    // 손목:
    // - 손목 = 손 모델(HealerHandAuraSetup.FindHandModel)의 rootBone. 없으면 모델, 모델도 없으면 컨트롤러 뒤 7.5cm.
    // - 팔 축 = 잡는 자리 → 손목. 손등 = 손 +Y.
    //
    // 감는 반지름:
    // - Spawn 때 손 모델을 굽는다.
    // - 팔 축을 따라 1cm 칸마다 축에서 제일 먼 정점을 잰다(감김 폭 ±3.5cm).
    // - 거기에 3mm와 고리 반 폭을 더한다. 칸마다 반지름이 달라서 손 모양을 따라 감긴다.
    //
    // 감김:
    // - 가닥마다 시작 각도가 360°/가닥 수씩 다르고(14가닥이면 25.7°), 끝은 그 가닥이 빠지는 자리라 감은 바퀴 수가 엇갈린다.
    // - 감긴 폭은 3~5cm. 가닥마다 3mm씩 바깥으로 감는다.
    // - 감김 끝(손 쪽)에서 빠지는 방향으로 8cm 나간 뒤 문으로 간다.
    //
    // 고리 크기와 느슨·팽팽:
    // - 고리 크기는 손목에서 2.5cm, 감김 밖 1.5m에 걸쳐 14cm까지 커진다. 멀리서도 보이고 고리 수가 준다.
    // - 느슨: 가운데가 길이 × min(0.15, 3m ÷ 가장 긴 가닥) 처지고(모든 가닥 같은 비율), ultSlackPulse마다 빛 맥박이 친다.
    //   땅(문이 선 땅) 밑으로 갈 곳은 땅 위 5cm에 얹혀 늘어진다 (12/10 마름모 자리 가닥이 낮아서). 단 그 가닥의 낮은 쪽 끝보다 위로는 안 올림.
    //   취소로 안 끊긴 채 사라질 때도 고리 크기 그대로 _Fade로 흐려진다(12/10 "사라질때는 그냥 흐릿하게 페이드 아웃").
    // - 팽팽: 곧게 펴진다.
    public class UltChains : MonoBehaviour
    {
        const float LinkNear = 0.025f, LinkFar = 0.14f, GrowLen = 1.5f, BackOut = 0.08f, Clear = 0.003f;
        const float SliceStep = 0.01f, SliceHalf = 0.006f, CoilSpan = 0.035f, StrandGap = 0.003f;
        const int Batch = 250, HelixPerTurn = 24, LongPoints = 32, MaxLinks = 8000;   // 12/10 14가닥 ≈ 4천 고리
        // 12/10 기획 "사슬 위치는 문에만 달려있어야지" + "부채꼴이 더 넓었으면": 문짝 안에서 넓힘 (바깥 가닥이 가운데에서 92%·cos 12° = 5.4m, 경첩에서 0.6m).
        //   가로는 고르게 나누고(각도로 고르게 나누면 바깥 두 가닥이 가로로 몰려, 손을 한쪽으로 든 눈에서 그쪽 두 가닥이 거의 한 줄로 겹침 — 12/10 시험 4.2°·순서 뒤집힘),
        //   높이는 아치(가로 x의 각 θ = acos(x / (ArchX·w)), 높이 H·(0.3 + 0.5·sin θ))
        const float ArchEnd = 12f, ArchX = 0.92f, ArchBaseY = 0.3f, ArchRiseY = 0.5f, SeamGap = 0.6f;
        const float ExitSpread = 12f, BackHalf = 85f, LatStep = 0.012f;
        // 12/10 기획 사슬 14개(문양 자리): 문양 자리는 문짝 앞면에서 OrnOut 앞. 빠진 점들 = 붙은 자리 배치를 줄인 닮은꼴(가로 반폭 ExitHalf) —
        //   닮은꼴과 원래 배치를 잇는 직선은 다 한 점을 지나서 어느 눈에서 봐도 안 엇갈린다
        const float OrnOut = 0.03f, ExitHalf = 0.025f, GroundClear = 0.05f;   // GroundClear ≈ 먼 고리(14cm) 반 폭 4.2cm + 여유: 땅에 얹힌 고리
        const int RopeSegs = 48, RopeIters = 12;
        const float BreakFrom = 0.4f, BreakTo = 0.55f, KickSide = 4f, KickAlong = 1.5f, RopeDamp = 0.985f;
        static readonly float[] CoilWidths = { 0.03f, 0.04f, 0.05f, 0.035f, 0.045f };
        static readonly int PulseId = Shader.PropertyToID("_Pulse"), FadeId = Shader.PropertyToID("_Fade");
        static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend"), DstBlendId = Shader.PropertyToID("_DstBlend"), ZWriteId = Shader.PropertyToID("_ZWrite");
        static readonly Vector3[] ropePrev = new Vector3[RopeSegs + 1];
        static readonly Vector3[] ropeTmp = new Vector3[RopeSegs + 1];

        class Strand
        {
            public Transform leaf;
            public Vector3 anchorLocal;
            public readonly List<Vector3> path = new List<Vector3>();   // 문 → 끝(손목 감김 시작)
            public int longEnd;     // path[0..longEnd] = 긴 구간 (문 → 손등 쪽으로 빠진 점)
            public float nearLen;   // 끝에서 손등 쪽으로 빠진 점까지 길이 (이 안은 작은 고리)
            public float exitPhi;   // 손목에서 빠지는 각도(라디안, 손등 0, 손등 → 옆 +), 프레임마다
            public Vector3 exitLat; // 나간 끝을 문짝 가로로 옆에 놓는 만큼, 프레임마다 (문양 자리가 없을 때)
            public Vector3 exitOff; // 문양 자리일 때: 빠진 점 = 모인 가운데 + 붙은 자리 배치 닮은꼴 (프레임마다)
            // 끊긴 뒤: 문 토막 [0] = 붙은 자리 … 끝 = 끊긴 끝, 손 토막 [0] = 끊긴 끝 … 끝 = 빠진 점
            public Vector3[] door, doorVel, hand, handVel;
            public float seg;
            public readonly List<Vector3> doorPath = new List<Vector3>();
        }

        HealerConfig cfg;
        HandLight hand;
        UltGate gate;
        Transform head;
        Strand[] strands;
        float[] psi, startAt;   // startAt: 가닥마다 출발(초, Spawn 기준)
        bool ornaments;         // 12/10 붙은 자리 = 문짝 문양 자리 (gate.OrnamentCount)
        float exitScale;        // 붙은 자리 배치 → 빠진 점 닮은꼴 배율
        Vector3 exitCenter;     // 빠진 점들 가운데 (프레임마다)
        float sagRatio = 0.15f; // 느슨할 때 처짐 ÷ 길이, 모든 가닥 같음 (프레임마다: min(0.15, 3m ÷ 가장 긴 가닥))
        float lastStart;
        Mesh linkMesh;
        Material mat;
        Transform wristBone;
        float[] profile;   // 팔 축 칸(-CoilSpan..+CoilSpan)마다 손 반지름
        float spawnTime, slackFrom = -1f, dissolveAt, dissolveFor, brokeAt;
        bool dissolving, broken;
        readonly List<int> linkStrand = new List<int>();          // 고리마다 가닥 번호
        Bounds drawBounds;
        readonly List<Matrix4x4> links = new List<Matrix4x4>();
        readonly List<Vector3> rev = new List<Vector3>();
        readonly List<float> cum = new List<float>();

        public bool Coiled => cfg && Time.time - spawnTime >= lastStart + cfg.ultChainFlyTime + cfg.ultChainCoilTime;
        public float Coil01 => cfg ? Mathf.Clamp01((Time.time - spawnTime) / Mathf.Max(0.01f, lastStart + cfg.ultChainFlyTime + cfg.ultChainCoilTime)) : 1f;
        public float Age => Time.time - spawnTime;   // 생긴 뒤 초
        public float StrandStart(int i) => startAt != null && i >= 0 && i < startAt.Length ? startAt[i] : 0f;
        public bool Taut { get; set; }
        public int StrandCount => strands != null ? strands.Length : 0;
        public Transform Wrist => hand ? hand.HandTransform : null;
        public int LinkCount => links.Count;
        public IReadOnlyList<Matrix4x4> Links => links;   // 촬영 도구가 고리 크기까지 볼 때
        public Mesh LinkMesh => linkMesh;
        public Material LinkMaterial => mat;
        public float LinkHalfWidthNear => UltChainMesh.HalfWidth * LinkNear;
        public Vector3 CoilCenter { get; private set; }
        public Vector3 CoilAxis { get; private set; }   // 손 → 팔꿈치
        public Vector3 BackDir { get; private set; }    // 손등 쪽
        public float CoilRadius { get; private set; }   // 칸 평균
        public float Pulse { get; private set; }
        public float DissolveAmount { get; private set; }

        public bool Broken => broken;
        public float Fade { get; private set; } = 1f;            // 끊긴 뒤 흐려짐 (1 = 진함, 0 = 사라짐)
        public static float LinkSizeFar => LinkFar;
        public float MaxLinkScale { get; private set; }          // 지금 놓인 고리 중 가장 큰 크기

        // 가닥 i의 고리 가운데를 손목 끝 → 문 쪽 순서로 (끊긴 뒤: 손 토막 → 끊긴 틈 → 문 토막)
        public void GetStrandLinkCenters(int i, List<Vector3> into)
        {
            into.Clear();
            for (int k = 0; k < links.Count && k < linkStrand.Count; k++)
                if (linkStrand[k] == i) into.Add(links[k].GetColumn(3));
        }

        // 끊긴 두 끝 (손 토막 끝, 문 토막 끝). 안 끊겼으면 false
        public bool GetBreakEnds(int i, out Vector3 handEnd, out Vector3 doorEnd)
        {
            handEnd = doorEnd = Vector3.zero;
            if (!broken || strands == null || i < 0 || i >= strands.Length) return false;
            var st = strands[i];
            if (st.hand == null || st.door == null) return false;
            handEnd = st.hand[0];
            doorEnd = st.door[st.door.Length - 1];
            return true;
        }

        // 문짝에 붙은 자리 (지금 위치, 문짝 따라 움직임)
        public Vector3 StrandAnchor(int i)
        {
            if (strands == null || i < 0 || i >= strands.Length || !gate) return Vector3.zero;
            return Anchor(strands[i]);
        }

        Vector3 Anchor(Strand s) => (s.leaf ? s.leaf.TransformPoint(s.anchorLocal) : gate.BottomCenter) + Vector3.up * gate.LookDrop;

        public Vector3 StrandTip(int i)
        {
            if (strands == null || i < 0 || i >= strands.Length) return Vector3.zero;
            var p = strands[i].path;
            return p.Count > 0 ? p[p.Count - 1] : Vector3.zero;
        }

        public Vector3 StrandLongStart(int i)
        {
            if (strands == null || i < 0 || i >= strands.Length) return Vector3.zero;
            var s = strands[i];
            return s.longEnd < s.path.Count ? s.path[s.longEnd] : Vector3.zero;
        }

        // 긴 구간: 문 → 손등 쪽으로 빠진 점
        public void GetLongSection(int i, List<Vector3> into)
        {
            into.Clear();
            if (strands == null || i < 0 || i >= strands.Length) return;
            var s = strands[i];
            for (int k = 0; k <= s.longEnd && k < s.path.Count; k++) into.Add(s.path[k]);
        }

        // 마지막으로 놓은 고리 가운데 중 near에서 within 안
        public void GetLinkCenters(List<Vector3> into, Vector3 near, float within)
        {
            into.Clear();
            float w2 = within * within;
            foreach (var m in links)
            {
                Vector3 p = m.GetColumn(3);
                if ((p - near).sqrMagnitude <= w2) into.Add(p);
            }
        }

        public static UltChains Spawn(HealerUlt ult, HandLight hand, UltGate gate)
        {
            var go = new GameObject("UltChains");
            var c = go.AddComponent<UltChains>();
            c.cfg = ult.healer.cfg;
            c.head = ult.healer.Head;
            c.hand = hand;
            c.gate = gate;
            c.spawnTime = Time.time;
            c.Build();
            c.LateUpdate();
            return c;
        }

        void Build()
        {
            linkMesh = UltChainMesh.Link();
            mat = UltChainMesh.NewMaterial();
            MeasureHand();
            float sum = 0f;
            foreach (var r in profile) sum += r;
            CoilRadius = sum / profile.Length + Clear + LinkHalfWidthNear;
            ornaments = gate.OrnamentCount > 0;
            int n = ornaments ? gate.OrnamentCount : Mathf.Max(1, cfg.ultChainCount);
            strands = new Strand[n];
            psi = new float[n];
            float w = 0.5f * cfg.ultGateWidth, H = cfg.ultGateHeight;
            if (ornaments)
            {
                // 12/10 기획 "한 문짝씩 십자가 정 중앙에 1개, 십자가 근처에 3개, 십자가 아래쪽 다른 문양에 2개, … 경첩에서 먼 문양에 1개씩. 총 14개"
                float xMin = float.MaxValue, xMax = float.MinValue;
                for (int i = 0; i < n; i++)
                {
                    var rb = gate.OrnamentLeaf(i);
                    var st = new Strand { leaf = rb ? rb.transform : gate.transform, anchorLocal = gate.OrnamentLocal(i) + Vector3.forward * OrnOut };
                    strands[i] = st;
                    float x = gate.transform.InverseTransformPoint(st.leaf.TransformPoint(st.anchorLocal)).x;
                    xMin = Mathf.Min(xMin, x); xMax = Mathf.Max(xMax, x);
                }
                exitScale = ExitHalf / Mathf.Max(0.5f * (xMax - xMin), 0.1f);
                Stagger(n);
                return;
            }
            for (int i = 0; i < n; i++)
            {
                float k = n > 1 ? i / (float)(n - 1) : 0.5f;
                float r = ArchX * w, xMax = r * Mathf.Cos(ArchEnd * Mathf.Deg2Rad);
                float x = Mathf.Lerp(-xMax, xMax, k);
                float c = Mathf.Clamp(x / r, -1f, 1f), sinTh = Mathf.Sqrt(1f - c * c);
                if (Mathf.Abs(x) < SeamGap) x = x < -1e-4f ? -SeamGap : SeamGap;
                var local = new Vector3(x, H * (ArchBaseY + ArchRiseY * sinTh), gate.FrontZ);
                var st = new Strand();
                Vector3 world = gate.transform.TransformPoint(local);
                var leaf = local.x < 0f ? gate.LeftLeaf : gate.RightLeaf;
                st.leaf = leaf ? leaf.transform : gate.transform;
                st.anchorLocal = st.leaf.InverseTransformPoint(world);
                strands[i] = st;
            }
            Stagger(n);
        }

        // 가닥 순서를 섞어 1~2가닥씩 묶고, 묶음마다 0 ~ ultChainStagger초에 고르게 출발
        void Stagger(int n)
        {
            startAt = new float[n];
            var order = new int[n];
            for (int i = 0; i < n; i++) order[i] = i;
            for (int i = n - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            var sizes = new List<int>();
            for (int left = n; left > 0;)
            {
                int g = left >= 2 && Random.value < 0.5f ? 2 : 1;
                sizes.Add(g);
                left -= g;
            }
            float W = Mathf.Max(0f, cfg.ultChainStagger);
            int at = 0;
            lastStart = 0f;
            for (int gi = 0; gi < sizes.Count; gi++)
            {
                float t = sizes.Count > 1 ? W * gi / (sizes.Count - 1) : 0f;
                for (int m = 0; m < sizes[gi]; m++) startAt[order[at++]] = t;
                lastStart = Mathf.Max(lastStart, t);
            }
        }

        // 손목 자리·팔 축·손등
        void Frame(out Vector3 c, out Vector3 a, out Vector3 up)
        {
            Transform ht = hand ? hand.HandTransform : transform;
            Vector3 at = hand ? hand.AttachPoint.position : ht.position;
            c = wristBone ? wristBone.position : ht.TransformPoint(0f, 0f, -0.075f);
            a = c - at;
            a = a.sqrMagnitude > 0.02f * 0.02f ? a.normalized : -ht.forward;
            up = Vector3.ProjectOnPlane(ht.up, a);
            if (up.sqrMagnitude < 1e-6f) up = Vector3.ProjectOnPlane(Vector3.up, a);
            up.Normalize();
        }

        // Spawn 때 한 번: 손 모델을 구워 팔 축 칸마다 축에서 제일 먼 정점 거리
        void MeasureHand()
        {
            int slices = Mathf.RoundToInt(2f * CoilSpan / SliceStep) + 1;
            profile = new float[slices];
            for (int k = 0; k < slices; k++) profile[k] = 0.035f;   // 손 모델이 없을 때
            GameObject model = null;
            if (hand && hand.interactor)
            {
                var other = hand.otherHand && hand.otherHand.interactor ? hand.otherHand.interactor.transform : null;
                model = HealerHandAuraSetup.FindHandModel(hand.interactor.transform, other);
            }
            if (!model) return;
            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>();
            foreach (var sk in skins)
                if (sk.rootBone) { wristBone = sk.rootBone; break; }
            if (!wristBone) wristBone = model.transform;
            Frame(out var c, out var a, out _);
            var got = new float[slices];
            var mesh = new Mesh();
            var verts = new List<Vector3>();
            foreach (var sk in skins)
            {
                sk.BakeMesh(mesh, true);
                mesh.GetVertices(verts);
                var m = Matrix4x4.TRS(sk.transform.position, sk.transform.rotation, Vector3.one);
                foreach (var v in verts)
                {
                    Vector3 d = m.MultiplyPoint3x4(v) - c;
                    float ax = Vector3.Dot(d, a);
                    if (Mathf.Abs(ax) > CoilSpan + SliceHalf) continue;
                    float r = (d - a * ax).magnitude;
                    for (int k = 0; k < slices; k++)
                        if (Mathf.Abs(ax - (-CoilSpan + k * SliceStep)) <= SliceHalf) got[k] = Mathf.Max(got[k], r);
                }
            }
            Destroy(mesh);
            float any = 0f;
            foreach (var r in got) any = Mathf.Max(any, r);
            if (any <= 0f) return;
            for (int k = 0; k < slices; k++) profile[k] = got[k] > 0f ? got[k] : any;
        }

        // 팔 축 자리 ax(m, 손 → 팔꿈치 +)에서 감김 반지름
        float RadiusAt(float ax)
        {
            float f = Mathf.Clamp((ax + CoilSpan) / SliceStep, 0f, profile.Length - 1);
            int i = Mathf.Min((int)f, profile.Length - 2);
            return Mathf.Lerp(profile[i], profile[i + 1], f - i) + Clear + LinkHalfWidthNear;
        }

        static float LinkScale(float x) => x <= 0f ? LinkNear : Mathf.Lerp(LinkNear, LinkFar, Mathf.SmoothStep(0f, 1f, x / GrowLen));

        void LateUpdate()
        {
            links.Clear();
            linkStrand.Clear();
            MaxLinkScale = 0f;
            if (strands == null || !gate || !hand || !cfg) return;
            if (broken && !UpdateFade()) return;
            Frame(out var c, out var a, out var up);
            Vector3 side = Vector3.Cross(a, up);
            CoilCenter = c;
            CoilAxis = a;
            BackDir = up;
            UpdateExits(c, a, up);
            float longest = 0f;
            for (int i = 0; i < strands.Length; i++) longest = Mathf.Max(longest, Vector3.Distance(Anchor(strands[i]), c));
            sagRatio = Mathf.Min(0.15f, 3f / Mathf.Max(longest, 1e-3f));   // 3m 상한도 가닥마다 따로 두면 20m 넘을 때 비율이 갈려 엉킨다
            drawBounds = new Bounds(c, Vector3.one * 0.2f);
            if (broken)
            {
                float dt = Mathf.Clamp(Time.deltaTime, 1e-4f, 0.05f);
                for (int i = 0; i < strands.Length; i++)
                {
                    var st = strands[i];
                    BuildPath(i, c, a, up, side, 1f, 1f);   // 손 쪽(빠진 점·감김)은 손을 따라간다
                    if (st.door == null || st.hand == null) continue;
                    StepRope(st.door, st.doorVel, st.seg, true, Anchor(st), false, Vector3.zero, dt);
                    KeepInFront(st);
                    StepRope(st.hand, st.handVel, st.seg, false, Vector3.zero, true, st.path[st.longEnd], dt);
                    // 손 토막: 끊긴 끝 → 빠진 점(rope) + 빠진 점 뒤(감김)
                    var path = st.path;
                    rev.Clear();
                    for (int k = st.longEnd + 1; k < path.Count; k++) rev.Add(path[k]);
                    path.Clear();
                    path.AddRange(st.hand);
                    path.AddRange(rev);
                    st.longEnd = st.hand.Length - 1;
                    PlaceLinks(path, st.nearLen, c, i, 1f);
                    st.doorPath.Clear();
                    st.doorPath.AddRange(st.door);
                    PlaceLinks(st.doorPath, -2f * GrowLen, c, i, 1f);
                }
            }
            else
            {
                if (dissolving) DissolveAmount = dissolveFor > 0f ? Mathf.Clamp01((Time.time - dissolveAt) / dissolveFor) : 1f;
                UpdatePulse();
                // 12/10 기획 "사라질때는 그냥 흐릿하게 페이드 아웃": 취소로 안 끊긴 채 사라질 때도 고리 크기 그대로 _Fade로 흐려짐 (전엔 고리가 줄어듦)
                if (dissolving)
                {
                    Fade = 1f - DissolveAmount;
                    MakeTransparent();
                    if (mat) mat.SetFloat(FadeId, Fade);
                }
                for (int i = 0; i < strands.Length; i++)
                {
                    float t = Time.time - spawnTime - startAt[i];
                    float fly = t <= 0f ? 0f : cfg.ultChainFlyTime > 0f ? Mathf.Clamp01(t / cfg.ultChainFlyTime) : 1f;
                    float coil = fly < 1f ? 0f : cfg.ultChainCoilTime > 0f ? Mathf.Clamp01((t - cfg.ultChainFlyTime) / cfg.ultChainCoilTime) : 1f;
                    BuildPath(i, c, a, up, side, fly, coil);
                    PlaceLinks(strands[i].path, strands[i].nearLen, c, i, Fade > 0f ? 1f : 0f);
                }
            }
            drawBounds.Expand(LinkFar * 2f);
        }

        // 끊긴 뒤 흐려짐. 다 흐려졌으면 false (고리 없음)
        bool UpdateFade()
        {
            float T = Mathf.Max(0.01f, cfg.ultChainBreakTime);
            float k = Mathf.Clamp01((Time.time - brokeAt) / T);
            if (dissolving) DissolveAmount = dissolveFor > 0f ? Mathf.Clamp01((Time.time - dissolveAt) / dissolveFor) : 1f;
            Fade = (1f - Mathf.SmoothStep(0f, 1f, k)) * (1f - DissolveAmount);
            Pulse = 0f;
            if (mat)
            {
                mat.SetFloat(FadeId, Fade);
                mat.SetFloat(PulseId, 0f);
            }
            return k < 1f && Fade > 0f;
        }

        // 빠지는 자리: 붙은 자리들 방향(팔 축 둘레 평균)을 손등 쪽 반 안으로 묶은 곳에 모으고, 문짝 가로 순서대로 ±ExitSpread 안에 놓는다
        void UpdateExits(Vector3 c, Vector3 a, Vector3 up)
        {
            int n = strands.Length;
            Vector2 sum = Vector2.zero;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = Vector3.ProjectOnPlane(Anchor(strands[i]) - c, a);
                psi[i] = d.sqrMagnitude > 1e-8f ? Vector3.SignedAngle(up, d, a) : 0f;
                sum += new Vector2(Mathf.Cos(psi[i] * Mathf.Deg2Rad), Mathf.Sin(psi[i] * Mathf.Deg2Rad));
            }
            float mean = sum.sqrMagnitude > 1e-8f ? Mathf.Atan2(sum.y, sum.x) * Mathf.Rad2Deg : 0f;
            float center = Mathf.Clamp(mean, -(BackHalf - ExitSpread), BackHalf - ExitSpread);
            // 빠지는 각도가 커질 때 빠진 점이 움직이는 방향 t와 문짝 가로가 같은 쪽이면 가닥 번호(문짝 가로 순서) 따라 각도를 키운다
            float cr = center * Mathf.Deg2Rad;
            Vector3 side = Vector3.Cross(a, up);
            Vector3 t = -up * Mathf.Sin(cr) + side * Mathf.Cos(cr);
            float k = Mathf.Clamp(2f * Vector3.Dot(t, gate.transform.right), -1f, 1f);
            Vector3 outC = up * Mathf.Cos(cr) + side * Mathf.Sin(cr);
            Vector3 lat = Vector3.ProjectOnPlane(gate.transform.right, outC);
            lat = lat.sqrMagnitude > 1e-6f ? lat.normalized : Vector3.zero;
            if (ornaments)
            {
                // 빠진 점 = 모인 가운데 + (붙은 자리 − 붙은 자리 평균) × exitScale. 빠지는 각도는 그 가닥의 문짝 가로 자리(−1~1) 따라 ±ExitSpread
                Vector3 aMean = Vector3.zero;
                for (int i = 0; i < n; i++) aMean += Anchor(strands[i]);
                aMean /= n;
                float axMid = -0.5f * 0.04f;
                exitCenter = c + a * axMid + outC * (RadiusAt(axMid) + 0.5f * (n - 1) * StrandGap + BackOut);
                float half = ExitHalf / Mathf.Max(exitScale, 1e-6f);
                for (int i = 0; i < n; i++)
                {
                    Vector3 off = Anchor(strands[i]) - aMean;
                    float u = Mathf.Clamp(Vector3.Dot(off, gate.transform.right) / half, -1f, 1f);
                    strands[i].exitPhi = (center + k * ExitSpread * u) * Mathf.Deg2Rad;
                    strands[i].exitOff = off * exitScale;
                }
                return;
            }
            for (int i = 0; i < n; i++)
            {
                float u = n > 1 ? 2f * i / (n - 1) - 1f : 0f;
                strands[i].exitPhi = (center + k * ExitSpread * u) * Mathf.Deg2Rad;
                strands[i].exitLat = lat * (LatStep * u * (n - 1) * 0.5f);
            }
        }

        // 문(문짝에 붙은 자리) → 긴 구간 → 빠진 점 → 감김 끝 → 감김을 거꾸로 따라 끝까지
        void BuildPath(int i, Vector3 c, Vector3 a, Vector3 up, Vector3 side, float fly, float coil)
        {
            var st = strands[i];
            var path = st.path;
            path.Clear();
            Vector3 anchor = Anchor(st);
            float width = CoilWidths[i % CoilWidths.Length];
            float extra = i * StrandGap;
            float axEnd = -0.5f * width;   // 감김 끝 = 손 쪽 끝
            float phi = st.exitPhi;
            Vector3 outDir = up * Mathf.Cos(phi) + side * Mathf.Sin(phi);
            Vector3 exit = c + a * axEnd + outDir * (RadiusAt(axEnd) + extra);
            Vector3 e = ornaments ? exitCenter + st.exitOff : exit + outDir * BackOut + st.exitLat;
            float len = Vector3.Distance(anchor, e);
            // 처짐 = 모든 가닥 같은 비율(sagRatio) × 길이: 손목에서 다 같은 기울기로 처져서 손목 근처에서 순서가 안 바뀐다
            //   (12/10: 낮은 가닥만 덜 처지게 했더니 손목 0.1~0.3m에서 엉킴). 땅 밑으로 갈 곳은 땅 위 GroundClear에 얹힌다(느슨한 사슬이 땅에 늘어짐).
            //   손목 끝이 이미 그 선 밑이면 그 끝 높이까지만
            float sag = Taut || broken ? 0f : sagRatio * len;
            float floorY = Mathf.Min(gate.GroundBelow.y + GroundClear, Mathf.Min(anchor.y, e.y));
            float reach = fly < 1f ? fly : 1f;
            for (int k = 0; k <= LongPoints; k++)
            {
                float u = reach * k / LongPoints;
                Vector3 p = Vector3.Lerp(anchor, e, u) + Vector3.down * (sag * reach * 4f * u * (1f - u));
                if (sag > 0f && p.y < floorY) p.y = floorY;
                path.Add(p);
            }
            st.longEnd = path.Count - 1;
            st.nearLen = 0f;
            if (fly < 1f) return;
            path.Add(exit);
            float nearLen = BackOut;
            if (coil > 0f)
            {
                float th0 = i * (360f / strands.Length) * Mathf.Deg2Rad, th1 = 4f * Mathf.PI + phi;   // 시작은 손목 둘레에 고르게(12/10 14가닥: 72°씩이면 5가닥마다 겹침), 끝 = 두 바퀴째, 빠지는 각도
                int steps = Mathf.Max(2, Mathf.CeilToInt((th1 - th0) / (2f * Mathf.PI) * HelixPerTurn * coil));
                Vector3 prev = exit;
                for (int k = 1; k <= steps; k++)
                {
                    float u = 1f - coil * k / steps;   // 1 = 감김 끝, 0 = 가닥 끝 (감김이 끝 쪽에서부터 늘어남)
                    float th = Mathf.Lerp(th0, th1, u);
                    float ax = (0.5f - u) * width;
                    Vector3 p = c + a * ax + (up * Mathf.Cos(th) + side * Mathf.Sin(th)) * (RadiusAt(ax) + extra);
                    nearLen += Vector3.Distance(prev, p);
                    prev = p;
                    path.Add(p);
                }
            }
            st.nearLen = nearLen;
        }

        // 끝(path 마지막)에서부터 고리를 놓는다: 크기는 끝에서 멀수록 커지고, 고리마다 길 둘레 90° 번갈아 (기준 방향은 길 따라 평행 이동)
        void PlaceLinks(List<Vector3> path, float nearLen, Vector3 c, int strandIndex, float shrink)
        {
            rev.Clear();
            cum.Clear();
            for (int k = path.Count - 1; k >= 0; k--)
            {
                Vector3 p = path[k];
                if (rev.Count > 0 && (p - rev[rev.Count - 1]).sqrMagnitude < 1e-8f) continue;
                cum.Add(rev.Count == 0 ? 0f : cum[cum.Count - 1] + Vector3.Distance(rev[rev.Count - 1], p));
                rev.Add(p);
                drawBounds.Encapsulate(p);
            }
            if (rev.Count < 2 || shrink <= 0f) return;
            float total = cum[cum.Count - 1];
            Vector3 T = (rev[1] - rev[0]).normalized;
            Vector3 N = Vector3.ProjectOnPlane(rev[0] - c, T);
            if (N.sqrMagnitude < 1e-8f) N = Vector3.ProjectOnPlane(Vector3.up, T);
            if (N.sqrMagnitude < 1e-8f) N = Vector3.ProjectOnPlane(Vector3.right, T);
            N.Normalize();
            int seg = 0, n = 0;
            float d = 0f;
            while (links.Count < MaxLinks)
            {
                float s = LinkScale(d - nearLen);
                float pitch = UltChainMesh.Pitch * s;
                float mid = d + pitch * 0.5f;
                if (mid > total) break;
                while (seg < rev.Count - 2 && cum[seg + 1] < mid) seg++;
                float segLen = cum[seg + 1] - cum[seg];
                if (segLen > 1e-6f) T = (rev[seg + 1] - rev[seg]) / segLen;
                N = Vector3.ProjectOnPlane(N, T);
                if (N.sqrMagnitude < 1e-8f) N = Vector3.ProjectOnPlane(Vector3.up, T);
                N.Normalize();
                Vector3 pos = rev[seg] + T * (mid - cum[seg]);
                Vector3 up2 = (n & 1) == 0 ? N : Vector3.Cross(T, N);
                links.Add(Matrix4x4.TRS(pos, Quaternion.LookRotation(T, up2), Vector3.one * (s * shrink)));
                linkStrand.Add(strandIndex);
                MaxLinkScale = Mathf.Max(MaxLinkScale, s * shrink);
                d += pitch;
                n++;
            }
        }

        // 느슨하고 다 감긴 동안 ultSlackPulse초마다 빛 맥박 (꼭대기에서 1)
        void UpdatePulse()
        {
            if (Taut || !Coiled || dissolving)
            {
                slackFrom = -1f;
                Pulse = 0f;
            }
            else
            {
                if (slackFrom < 0f) slackFrom = Time.time;
                float period = Mathf.Max(0.1f, cfg.ultSlackPulse);
                float ph = ((Time.time - slackFrom) % period) / period;
                float b = 0.5f + 0.5f * Mathf.Cos(ph * Mathf.PI * 2f);
                Pulse = b * b * b;
            }
            if (mat) mat.SetFloat(PulseId, Pulse);
        }

        void OnEnable() => Camera.onPreCull += DrawFor;
        void OnDisable() => Camera.onPreCull -= DrawFor;

        void DrawFor(Camera cam)
        {
            if (links.Count == 0 || !linkMesh || !mat || !cam) return;
            var rp = new RenderParams(mat)
            {
                camera = cam,
                layer = gameObject.layer,
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                receiveShadows = false,
                worldBounds = drawBounds,
            };
            for (int s = 0; s < links.Count; s += Batch)
                Graphics.RenderMeshInstanced(rp, linkMesh, 0, links, Mathf.Min(Batch, links.Count - s), s);
        }

        // 재끼기 성공: 가닥마다 문에서 40~55% 지점 한 군데가 끊긴다. 두 토막은 매달린 채 줄로 움직이고 흐려진다
        public void Break()
        {
            if (broken || dissolving || strands == null) return;
            broken = true;
            brokeAt = Time.time;
            Vector3 eye = head ? head.position : CoilCenter + Vector3.up * 0.4f;
            for (int i = 0; i < strands.Length; i++)
            {
                var st = strands[i];
                if (st.path.Count < 2 || st.longEnd < 1) continue;
                Resample(st.path, st.longEnd, ropeTmp, out float total);
                st.seg = total / RopeSegs;
                float f = Mathf.Lerp(BreakFrom, BreakTo, (i * 0.618034f) % 1f);
                int kb = Mathf.Clamp(Mathf.RoundToInt(f * RopeSegs), 2, RopeSegs - 2);
                st.door = new Vector3[kb + 1];
                st.doorVel = new Vector3[kb + 1];
                st.hand = new Vector3[RopeSegs - kb + 1];
                st.handVel = new Vector3[RopeSegs - kb + 1];
                for (int j = 0; j <= kb; j++) st.door[j] = ropeTmp[j];
                for (int j = kb; j <= RopeSegs; j++) st.hand[j - kb] = ropeTmp[j];
                Vector3 along = (ropeTmp[kb + 1] - ropeTmp[kb - 1]).normalized;   // 문 → 손
                Vector3 kick = Vector3.Cross(along, (ropeTmp[kb] - eye).normalized);
                if (kick.sqrMagnitude < 1e-6f) kick = Vector3.Cross(along, Vector3.up);
                kick = kick.normalized * ((i & 1) == 0 ? 1f : -1f);
                for (int j = 0; j <= kb; j++)
                    st.doorVel[j] = (kick * KickSide - along * KickAlong) * (j / (float)kb);
                int m = st.hand.Length - 1;
                for (int j = 0; j <= m; j++)
                    st.handVel[j] = (-kick * KickSide + along * KickAlong) * (1f - j / (float)m);
            }
            MakeTransparent();
        }

        // 흐려지는 동안 반투명(뒤가 비침, ZWrite 끔) — 끊길 때·안 끊긴 채 사라질 때
        void MakeTransparent()
        {
            if (!mat || mat.renderQueue >= (int)UnityEngine.Rendering.RenderQueue.Transparent) return;
            mat.SetFloat(SrcBlendId, (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat(DstBlendId, (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat(ZWriteId, 0f);
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }

        // path[0..last] 꺾은선을 길이 따라 RopeSegs칸으로 고르게
        static void Resample(List<Vector3> path, int last, Vector3[] into, out float total)
        {
            total = 0f;
            for (int k = 1; k <= last; k++) total += Vector3.Distance(path[k - 1], path[k]);
            int seg = 0;
            float acc = 0f;
            for (int j = 0; j <= RopeSegs; j++)
            {
                float want = total * j / RopeSegs;
                while (seg < last - 1 && acc + Vector3.Distance(path[seg], path[seg + 1]) < want)
                {
                    acc += Vector3.Distance(path[seg], path[seg + 1]);
                    seg++;
                }
                float sl = Vector3.Distance(path[seg], path[seg + 1]);
                into[j] = sl > 1e-6f ? Vector3.Lerp(path[seg], path[seg + 1], Mathf.Clamp01((want - acc) / sl)) : path[seg];
            }
        }

        // 위치 기반 줄 한 걸음: 중력 → 예측 → 칸 길이 맞추기(양 끝 고정은 무게 0) → 속도 = 움직인 만큼
        static void StepRope(Vector3[] p, Vector3[] v, float seg, bool pinFirst, Vector3 first, bool pinLast, Vector3 last, float dt)
        {
            int n = p.Length;
            Vector3 g = Physics.gravity * dt;
            for (int j = 0; j < n; j++)
            {
                v[j] += g;
                ropePrev[j] = p[j];
                p[j] += v[j] * dt;
            }
            for (int it = 0; it < RopeIters; it++)
            {
                if (pinFirst) p[0] = first;
                if (pinLast) p[n - 1] = last;
                for (int j = 0; j < n - 1; j++)
                {
                    Vector3 d = p[j + 1] - p[j];
                    float len = d.magnitude;
                    if (len < 1e-6f) continue;
                    float wa = pinFirst && j == 0 ? 0f : 1f;
                    float wb = pinLast && j + 1 == n - 1 ? 0f : 1f;
                    if (wa + wb <= 0f) continue;
                    Vector3 corr = d * ((len - seg) / len / (wa + wb));
                    p[j] += corr * wa;
                    p[j + 1] -= corr * wb;
                }
            }
            if (pinFirst) p[0] = first;
            if (pinLast) p[n - 1] = last;
            for (int j = 0; j < n; j++) v[j] = (p[j] - ropePrev[j]) / dt * RopeDamp;
        }

        // 문 토막은 문짝 앞면(붙은 자리 깊이) 앞에 둔다: 열리는 문짝을 안 뚫게
        void KeepInFront(Strand st)
        {
            if (!st.leaf) return;
            for (int j = 1; j < st.door.Length; j++)
            {
                Vector3 l = st.leaf.InverseTransformPoint(st.door[j]);
                if (l.z >= st.anchorLocal.z) continue;
                l.z = st.anchorLocal.z;
                st.door[j] = st.leaf.TransformPoint(l);
                st.doorVel[j] = Vector3.ProjectOnPlane(st.doorVel[j], st.leaf.forward);
            }
        }

        // 취소·마무리 끝: 안 끊겼으면 고리가 dissolve초에 줄어들며, 끊겼으면 흐려지며 사라진다
        public void Dissolve(float seconds)
        {
            if (dissolving) return;
            dissolving = true;
            dissolveAt = Time.time;
            dissolveFor = Mathf.Max(0f, seconds);
            Destroy(gameObject, dissolveFor);
        }

        void OnDestroy()
        {
            Camera.onPreCull -= DrawFor;
            if (mat) Destroy(mat);
            if (linkMesh) Destroy(linkMesh);
        }
    }
}
