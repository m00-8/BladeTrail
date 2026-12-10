using UnityEngine;

namespace BladeTrail.Healer
{
    // 12/7 38차 빛의 창 둘레 빛 실 (기획 "우리 팔에 신성력 두른 것처럼 계속 일렁여야"). 팔 빛줄기(HealerHandStreaks)와 같은 셰이더(HandStreak, 한 메시·_Billboard 1)를 쓰지만
    // 길은 팔 모델을 재는 대신 창 축 둘레로 간단히 만든다: 실 하나가 창 면에서 몇 mm 떠서 창 끝 쪽으로 감아 올라가며 생겼다 사라진다.
    // 메시 정점 형식은 팔과 같다: 정점 = 실 중심선(두 개씩), normal = 실 방향, uv0 = (머리 0 → 꼬리 1, 폭 0/1), uv1 = (반폭, 띠마다 랜덤 값, 주인공 줄기는 +2), 색 = 정점 색
    // 좌표는 창 좌표(이 오브젝트가 창 모양 HealerSpearVisual 바로 아래, 단위 변환 없음). 랜덤은 자체 System.Random (UnityEngine.Random 순서를 안 건드림: 같은 씨앗 촬영이 그대로)
    // 멀어지면 창이 몇 픽셀이라 실이 자글거려서 눈에서 farFade 거리부터 옅게 한다
    // 38차 2회 기획 "일렁임이랑 광채도 지금 너무 얇다. 좀 흘러나온다 같은 느낌이 안 듦": 실이 창 면에 붙어 감기기만 하던 걸, 머리 쪽이 바깥으로 벗겨지며(outward) 짧게 흘러나가게.
    //   색은 팔처럼 2단계는 금빛만, 3단계(mixColors)만 크림·주황 섞기. 개수·굵기는 단계 배수(HealerSpearVisual.SetStage)
    [DisallowMultipleComponent]
    public class HealerSpearThreads : MonoBehaviour
    {
        [Tooltip("띠 개수 (띠 하나에 가는 실 여러 가닥은 셰이더 _Strands). 실제 개수 = 이 값 × countScale")] public int count = 48;
        [Tooltip("실 하나가 생겨서 사라지기까지 (초)")] public Vector2 life = new Vector2(0.8f, 1.4f);
        [Tooltip("창 면에서 실까지 (m)")] public Vector2 clearance = new Vector2(0.003f, 0.012f);
        [Tooltip("clearance 안에서 고를 때 u^이 값 (클수록 창 가까이에 몰림)")] public float clearancePow = 2f;
        [Tooltip("실이 창 끝 쪽으로 흐르는 길이 (창 길이 비율)")] public Vector2 travel = new Vector2(0.12f, 0.3f);
        [Tooltip("38차 2회: 실 머리 쪽이 창 면에서 바깥으로 벗겨지는 거리 (m, 굵기 배수 radialScale을 곱함)")] public Vector2 outward = new Vector2(0.015f, 0.045f);
        [Tooltip("실이 감기는 바퀴 수")] public Vector2 turns = new Vector2(0.2f, 0.6f);
        [Tooltip("길 중 꼬리로 보이는 부분")] public float tail = 0.5f;
        [Tooltip("띠 폭 (m)")] public float width = 0.014f;
        [Range(0f, 1f)] public float widthVar = 1f;
        [Range(0f, 1f)] public float brightVar = 0.6f;
        [Tooltip("주인공 줄기 비율 (굵고 또렷한 심 하나)")] [Range(0f, 0.5f)] public float heroShare = 0.08f;
        public float heroWidth = 1.5f;
        [Tooltip("눈에서 이 거리(m)부터 옅어져 y에서 0")] public Vector2 farFade = new Vector2(2.5f, 5f);
        [Tooltip("실 색: 금빛(팔 실 머리·가운데·꼬리), 크림, 주황 (팔 3단계 섞기와 같은 색)")]
        public Color goldHead = new Color(1f, 0.84f, 0.3f), goldMid = new Color(1f, 0.78f, 0.2f), goldTail = new Color(1f, 0.89f, 0.6f);
        public Color cream = new Color(0.74f, 0.71f, 0.55f), orange = new Color(1f, 0.4f, 0.08f);
        [Tooltip("실 색 몫: x 금빛, y 크림→금빛→주황 (나머지는 한 색 크림·주황 반반). mixColors일 때만 (아니면 다 금빛)")] public Vector2 colorShare = new Vector2(0.5f, 0.25f);
        [Tooltip("켜면 colorShare대로 색을 섞는다 (팔처럼 3단계만)")] public bool mixColors;
        [Tooltip("개수·굵기 배수 (HealerSpearVisual이 단계마다 넣는다)")] public float countScale = 1f, widthScale = 1f;
        [Range(0f, 1f)] public float fade = 1f;

        const int Points = 16;
        float back, tip, headBase, rs, kr = 1f;
        Mesh mesh;
        MeshRenderer mr;
        MaterialPropertyBlock mpb;
        System.Random rng;
        Vector3[] verts, norms;
        Color[] cols;
        readonly Vector3[] pts = new Vector3[Points];
        Line[] lines;
        static readonly int BillboardId = Shader.PropertyToID("_Billboard"), FadeId = Shader.PropertyToID("_Fade");

        struct Line { public float age, life, z0, z1, th0, turns, cl, peel, bright; public int colType; }

        public bool Built => mesh != null;
        public Renderer Rend => mr;

        // radialScale: 창 굵기 배수 (3단계). 창 면에서 떠 있는 거리·벗겨지는 거리에 곱한다
        public void Build(float backZ, float tipZ, float headLength, float shaftRadius, float radialScale, Material mat)
        {
            back = backZ; tip = tipZ; headBase = tipZ - headLength; rs = shaftRadius; kr = radialScale;
            rng ??= new System.Random(GetInstanceID());
            if (mesh) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); mesh = null; }   // 단계 바꿔 다시 만들 때
            int lineCount = Mathf.Max(1, Mathf.RoundToInt(count * countScale));
            int n = lineCount * Points * 2;
            verts = new Vector3[n]; norms = new Vector3[n]; cols = new Color[n];
            var uv0 = new Vector2[n]; var uv1 = new Vector2[n];
            lines = new Line[lineCount];
            for (int i = 0; i < lineCount; i++)
            {
                float wMul = Mathf.Lerp(1f, Mathf.Lerp(0.6f, 1.6f, R()), widthVar);
                float seed = R();
                bool hero = R() < heroShare;
                if (hero) { seed += 2f; wMul *= heroWidth; }
                for (int k = 0; k < Points; k++)
                {
                    float u = k / (float)(Points - 1);
                    int v = 2 * (i * Points + k);
                    uv0[v] = new Vector2(u, 0f); uv0[v + 1] = new Vector2(u, 1f);
                    uv1[v] = uv1[v + 1] = new Vector2(width * widthScale * 0.5f * wMul, seed);
                    norms[v] = norms[v + 1] = Vector3.forward;
                }
                Respawn(ref lines[i], true);
            }
            var tris = new int[lineCount * (Points - 1) * 6];
            int t = 0;
            for (int i = 0; i < lineCount; i++)
                for (int k = 0; k < Points - 1; k++)
                {
                    int v = 2 * (i * Points + k);
                    tris[t++] = v; tris[t++] = v + 2; tris[t++] = v + 1;
                    tris[t++] = v + 1; tris[t++] = v + 2; tris[t++] = v + 3;
                }
            mesh = new Mesh { name = "창 빛 실" };
            mesh.MarkDynamic();
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetColors(cols);
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(1, uv1);
            mesh.SetTriangles(tris, 0);
            mesh.bounds = new Bounds(new Vector3(0f, 0f, (back + tip) * 0.5f), new Vector3(0.3f, 0.3f, tip - back + 0.2f));
            var mf = GetComponent<MeshFilter>();
            if (!mf) mf = gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            mr = GetComponent<MeshRenderer>();
            if (!mr) mr = gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            mpb ??= new MaterialPropertyBlock();
        }

        float R() => (float)rng.NextDouble();
        float Rr(Vector2 r) => Mathf.Lerp(r.x, r.y, R());

        void Respawn(ref Line L, bool first)
        {
            L.life = Rr(life);
            L.age = first ? R() * L.life : 0f;   // 처음엔 수명 곳곳에서 시작 (한꺼번에 생겼다 사라지지 않게)
            float len = tip - back;
            L.z0 = Mathf.Lerp(back + 0.03f, tip - 0.12f, R());
            L.z1 = Mathf.Min(L.z0 + Rr(travel) * len, tip - 0.01f);
            L.th0 = R() * Mathf.PI * 2f;
            L.turns = Rr(turns) * (R() < 0.5f ? -1f : 1f);
            L.cl = Mathf.Lerp(clearance.x, clearance.y, Mathf.Pow(R(), clearancePow)) * kr;
            L.peel = Rr(outward) * kr;
            L.bright = Mathf.Lerp(1f, Mathf.Lerp(0.3f, 1f, R()), brightVar);
            float c = R();
            L.colType = !mixColors || c < colorShare.x ? 0 : c < colorShare.x + colorShare.y ? 1 : (R() < 0.5f ? 2 : 3);
        }

        // 창 면 반지름 (자루 → 머리 받침 → 끝으로 가늘어짐). 실은 여기서 cl만큼 떠서 지난다
        float Surface(float z)
        {
            if (z < headBase) return rs + 0.002f;
            return Mathf.Lerp(rs + 0.004f, 0.003f, Mathf.Clamp01((z - headBase) / Mathf.Max(tip - headBase, 1e-3f)));
        }

        Color ColorAt(int type, float u)
        {
            switch (type)
            {
                case 0: return u < 0.25f ? Color.Lerp(goldHead, goldMid, u / 0.25f) : Color.Lerp(goldMid, goldTail, (u - 0.25f) / 0.75f);
                case 1: return u < 0.25f ? Color.Lerp(cream, goldMid, u / 0.25f) : Color.Lerp(goldMid, orange, (u - 0.25f) / 0.75f);
                case 2: return Color.Lerp(cream, Color.Lerp(cream, Color.white, 0.5f), Mathf.Clamp01((u - 0.25f) / 0.75f));
                default: return Color.Lerp(orange, Color.Lerp(orange, Color.white, 0.5f), Mathf.Clamp01((u - 0.25f) / 0.75f));
            }
        }

        void LateUpdate()
        {
            if (!mesh || lines == null) return;
            float far = 1f;
            var cam = Camera.main;
            if (cam) far = 1f - Mathf.Clamp01((Vector3.Distance(cam.transform.position, transform.position) - farFade.x) / Mathf.Max(farFade.y - farFade.x, 0.01f));
            float total = fade * far;
            mr.enabled = total > 0.001f;
            if (!mr.enabled) return;
            float dt = Time.deltaTime;
            for (int i = 0; i < lines.Length; i++)
            {
                ref var L = ref lines[i];
                L.age += dt;
                if (L.age >= L.life) Respawn(ref L, false);
                float a01 = L.age / L.life;
                float h = a01 * (1f + tail);
                float s1 = Mathf.Min(h, 1f), s0 = Mathf.Clamp01(h - tail);
                float env = Mathf.SmoothStep(0f, 1f, a01 / 0.12f) * (1f - Mathf.SmoothStep(0f, 1f, (a01 - 0.8f) / 0.2f));
                for (int k = 0; k < Points; k++)
                {
                    float u = k / (float)(Points - 1);
                    float s = Mathf.Lerp(s1, s0, u);   // k = 0 머리
                    float z = Mathf.Lerp(L.z0, L.z1, s);
                    float th = L.th0 + L.turns * Mathf.PI * 2f * s;
                    float r = Surface(z) + L.cl + L.peel * Mathf.SmoothStep(0f, 1f, s);   // 머리 쪽(앞서 간 쪽)일수록 바깥으로 벗겨짐
                    pts[k] = new Vector3(Mathf.Cos(th) * r, Mathf.Sin(th) * r, z);
                }
                int v0 = 2 * i * Points;
                for (int k = 0; k < Points; k++)
                {
                    float u = k / (float)(Points - 1);
                    var tan = pts[Mathf.Max(k - 1, 0)] - pts[Mathf.Min(k + 1, Points - 1)];   // 머리 쪽 = 흐르는 방향
                    if (tan.sqrMagnitude < 1e-12f) tan = Vector3.forward;
                    var col = ColorAt(L.colType, u);
                    col.a = Mathf.Pow(1f - u, 1.5f) * env * L.bright * total;
                    int v = v0 + 2 * k;
                    verts[v] = verts[v + 1] = pts[k];
                    norms[v] = norms[v + 1] = tan;
                    cols[v] = cols[v + 1] = col;
                }
            }
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetColors(cols);
            mr.GetPropertyBlock(mpb);
            mpb.SetFloat(BillboardId, 1f);
            mpb.SetFloat(FadeId, 1f);   // 세기는 정점 알파에 이미 곱함
            mr.SetPropertyBlock(mpb);
        }
    }
}
