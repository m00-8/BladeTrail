using UnityEngine;

namespace BladeTrail.Healer
{
    // 궁의 하늘 문 하나 (설계 6.4, 13장). UltFourGates가 네 개를 만든다.
    // 자리와 보는 쪽은 UltFourGates가 정한다 (12/10 전엔 여기서 적을 찾아 그 뒤에 세웠다).
    //   그 아래 땅을 찾아 문 아래 변을 땅 위 ultGateUp에 둔다(설계 "땅 위 6m 하늘" → 12/10 기획 "땅에서 솟게 해야할거같은데?"로 0: 땅 위에 섬). 문은 플레이어 쪽(Facing = 문 +z)을 본다. 월드에 고정.
    // 문짝 두 개: Rigidbody + HingeJoint(문틀 kinematic Rigidbody), 바깥 변이 경첩, 플레이어 쪽으로 0~ultLeafLimit 열림.
    // 콜라이더 없음: hitMask = ~0이라 콜라이더를 달면 검기·창·조준이 문에 걸린다.
    // 무게중심은 경첩 선 위(문짝 원점이 경첩 선 아래 끝): VelocityChange 회전은 무게중심 둘레로 들어가서, 폭 가운데면 경첩이 대부분 먹어 버린다.
    //   관성은 가장자리 축 판(세로축 m·w²/3). 콜라이더가 없어 자동 관성도 없다.
    // 모양 (Task 8, 설계 7 "하늘 갈라지고 문 내려옴"): 금빛 문틀(기둥 둘 + 위 가로대, 코드 판·HealerUltGate 셰이더) + 문짝 그림(아래 12/9 단락: 팀 성문 메시).
    //   UltGateArt가 없을 때만 예전 문짝: 반투명 흰 판 두 장, 두 문짝에 걸친 십자 문양(닫히면 하나, 열리면 갈라짐).
    //   나타날 때 그림만 땅 밑에서 솟는다(아래 "나타남" 단락. 12/9 "하늘에서 떨어짐" → 12/10 기획 "땅에서 솟게 해야할거같은데?"; 셰이더 _Drop·_Appear)
    //   — 물리(문틀·경첩 문짝·BottomCenter)는 처음부터 제자리라 재끼기·통로 판정은 그대로. 없어질 때는 그냥 흐려진다(12/10 기획 "흐릿하게 페이드 아웃", 아래 FadeArt)
    // 문짝 그림 (12/9 기획 "문이나 사슬 에셋 있으면 그거 써라" → 비교 뒤 "조금 더 큰 버전"): 팀 맵 성문 문짝 메시(UltGateArt → Warrior/Valley LDoor·RDoor, 재질 그대로)를
    //   문 크기(폭 ultGateWidth/2, 높이 ultGateHeight)에 맞춰 늘린다(가로·두께 같은 배율, 세로는 높이에 맞춤 — 12/9 "크게 한 다음 띄워보고"로 12m×14.4m라 원래 비율과 0.3% 차이).
    //   위 가로대는 문짝 앞면(FrontZ) 앞이라 아래서 올려봐도 안 가려진다. 기둥은 z 0(열린 문짝이 지나가지 않게). 불투명 재질이라 셰이더 _Drop·_Dissolve가 없어서
    //   그림 자리(DoorPivot, 문짝 가운데)를 LookDrop만큼 올려 둔다. 떨어지는 동안은 제 크기(커지며 오면 다가오는 걸로 보여 떨어지는 게 안 읽힘), 흩어질 때 1→0배로 줄어든다. UltGateArt가 없으면 예전 코드 판 문짝
    // 천상의 문 A안 (12/10 기획 "a로 해"): UltGateArt.HasFrame이면 Tripo 대리석·금 문틀(문 구멍 반폭 = ultGateWidth/2, 바닥 = 문 아래 변,
    //   양옆 기둥 앞면 = 경첩 줄 z 0, 몸통은 z < 0)을 코드 판 문틀 대신 그린다. 문짝은 문 구멍을 채우게(높이 ultGateHeight = 트레이서리 아래 끝) 늘리고,
    //   원래 뒷면이 무늬 없는 판이라 앞면을 z 거울로 한 장 더 붙인다(뒤에서 봐도 장식). 문틀도 문짝처럼 그림 자리를 LookDrop만큼 올리고 흩어질 때 줄인다.
    //   사슬은 문짝에만 붙는다(12/10 기획 "사슬 위치는 문에만 달려있어야지").
    // 나타남 (12/10 기획 "땅에서 솟게" → "처음을 느리게"): 그림 전체(문틀 꼭대기 + 0.3m = RiseDepth)가 땅 밑에서 ultGateDropTime의 85% 동안 천천히 출발해 빨라졌다 느려지며(S자) 솟아
    //   제자리를 RiseOver(0.3m) 넘었다가 나머지 15%에 내려앉는다. 땅(지형)이 아래를 가린다. 물리 자리는 처음부터 제자리(위 단락과 같음).
    //   LookDrop = 그림 높이 차이(m, 솟는 동안 음수). 위 12/9 "떨어진다" 단락은 이걸로 바뀜
    public class UltGate : MonoBehaviour
    {
        HealerConfig cfg;
        Rigidbody frame, left, right;
        HingeJoint leftJoint, rightJoint;
        Vector3 ground;
        Material frameMat, leafMat;
        readonly System.Collections.Generic.List<Mesh> meshes = new System.Collections.Generic.List<Mesh>();
        float bornAt, dissolveAt, dissolveFor;
        bool dissolving, artFading;
        readonly System.Collections.Generic.List<MeshRenderer> artRends = new System.Collections.Generic.List<MeshRenderer>();   // 문틀·문짝 그림 (흐려질 때 Fade 재질로 바꿔 낌)
        MaterialPropertyBlock fadeBlock;
        UltGateArt art;
        readonly System.Collections.Generic.List<Transform> doors = new System.Collections.Generic.List<Transform>();
        readonly System.Collections.Generic.List<Vector3> doorRest = new System.Collections.Generic.List<Vector3>();
        public const float RisePart = 0.85f;  // 솟는 몫(나머지는 제자리 넘었다 내려앉음)
        public const float RiseOver = 0.3f;   // 제자리 위로 넘는 높이(m)
        public float RiseDepth { get; private set; }   // 처음 그림이 땅 밑으로 들어가 있는 깊이(m) = 그림 꼭대기 + 0.3
        static readonly int DropId = Shader.PropertyToID("_Drop"), AppearId = Shader.PropertyToID("_Appear"), DissolveId = Shader.PropertyToID("_Dissolve"), ColorId = Shader.PropertyToID("_Color");

        public Vector3 BottomCenter => transform.position;   // 문 아래 변 가운데 (공중)
        public Vector3 GroundBelow => ground;                 // 그 아래 땅
        public Vector3 Facing => transform.forward;           // 플레이어 쪽 수평
        // 12/10 기획 사슬 14개: 문짝 문양 자리 (문짝 로컬 = 경첩 원점, 문 다 솟은 제자리 기준). 그림이 없으면 0개
        readonly System.Collections.Generic.List<Rigidbody> ornLeaf = new System.Collections.Generic.List<Rigidbody>();
        readonly System.Collections.Generic.List<Vector3> ornLocal = new System.Collections.Generic.List<Vector3>();
        public int OrnamentCount => ornLocal.Count;
        public Rigidbody OrnamentLeaf(int i) => ornLeaf[i];
        public Vector3 OrnamentLocal(int i) => ornLocal[i];
        public Rigidbody LeftLeaf => left;
        public Rigidbody RightLeaf => right;
        public float MinOpenAngle => leftJoint && rightJoint ? Mathf.Min(Mathf.Abs(leftJoint.angle), Mathf.Abs(rightJoint.angle)) : 0f;
        public float HalfWidth => cfg ? 0.5f * cfg.ultGateWidth : 0f;   // 문 구멍 반폭
        public float ShownAngle => Mathf.Max(Turn(left), Turn(right));   // 지금 보이는 열린 각도 (더 열린 문짝)
        static float Turn(Rigidbody leaf) => leaf ? Quaternion.Angle(Quaternion.identity, leaf.transform.localRotation) : 0f;
        public bool IsOpen => cfg && MinOpenAngle >= cfg.ultOpenAngle;
        float closeAt, closeFor, swingAt, swingFor, dissolveWait;
        Quaternion leftFrom, rightFrom, leftWide, rightWide;
        public const float PushedAngle = 130f;   // 사슬 길을 막는 문짝만 더 젖힌 각도. 문틀 메시에 138°부터 닿고 130°면 7cm 남는다 (Blender로 잼)
        public const float WideAngle = 95f;   // 활짝 열린 문짝: 살살 재꼈을 때 저절로 멈추는 각도와 비슷 (ultOpenSpinMin ÷ ultLeafAngularDrag)
        public UltGateInside Inside { get; internal set; }   // 문 안쪽 그림 (UltGateInside.Attach가 넣음, 없을 수 있음)
        public float LookDrop { get; private set; }        // 지금 그림 높이 차이(m): 솟는 동안 음수(땅 밑), 다 솟으면 0
        public float LookAppear { get; private set; }      // 나타남 0~1
        public float DissolveAmount { get; private set; }  // 흩어짐 0~1
        public float FrontZ { get; private set; }           // 문짝 앞면(플레이어 쪽) 로컬 z + 2cm. 위 가로대·사슬 붙는 자리 (문짝 그림이 없으면 0)

        // 발에서 아래로 GroundReach, 위로 GroundStep 안의 땅만 본다. 없으면(절벽, 콜라이더 없는 땅) 발 높이에 세운다 — 절벽 밑으로 가면 안 보인다.
        // 위로 많이 안 보는 이유: 팀 맵은 걷는 땅에 콜라이더가 없어서 지붕이나 상자만 잡힌다 (오르막에서는 문 아래가 조금 묻힌다)
        const float GroundReach = 6f, GroundStep = 0.3f;

        // spot(수평 자리)에 facing 쪽을 보고 선다. 높이 = 내 발(feetY)에 제일 가까운 땅
        public static UltGate Spawn(HealerController h, Vector3 spot, Vector3 facing, float feetY)
        {
            var cfg = h.cfg;
            facing = Vector3.ProjectOnPlane(facing, Vector3.up);
            float gy = GroundAt(h, cfg, spot, feetY);
            var go = new GameObject("UltGate");
            go.transform.SetPositionAndRotation(new Vector3(spot.x, gy + cfg.ultGateUp, spot.z), Quaternion.LookRotation(facing, Vector3.up));
            var g = go.AddComponent<UltGate>();
            g.Build(cfg, new Vector3(spot.x, gy, spot.z));
            return g;
        }

        // 위에서 아래로 훑어 만나는 '땅'(적·내 몸·트리거 아님) 중 feetY에 제일 가까운 높이.
        // 맞은 자리 바로 밑에서 다시 쏜다: RaycastAll은 콜라이더마다 첫 면만 줘서 지붕과 바닥이 한 메시면 바닥을 놓친다
        static float GroundAt(HealerController h, HealerConfig cfg, Vector3 spot, float feetY)
        {
            float best = float.MaxValue, y = feetY;
            Vector3 from = new Vector3(spot.x, feetY + GroundStep, spot.z);
            float bottom = feetY - GroundReach;
            for (int i = 0; i < 32 && from.y > bottom; i++)
            {
                if (!Physics.Raycast(from, Vector3.down, out var hit, from.y - bottom, cfg.hitMask, QueryTriggerInteraction.Ignore)) break;
                from.y = hit.point.y - 0.02f;
                if (h.IsOwn(hit.collider.transform) || HealerCombat.IsDamageable(hit.collider)) continue;
                float d = Mathf.Abs(hit.point.y - feetY);
                if (d < best) { best = d; y = hit.point.y; }
            }
            return y;
        }

        void Build(HealerConfig c, Vector3 groundPoint)
        {
            cfg = c;
            ground = groundPoint;
            float H = c.ultGateHeight, w = c.ultGateWidth * 0.5f;
            art = UltGateArt.Load();
            bool framed = art && art.HasFrame;
            float post = Mathf.Max(0.4f, 0.05f * c.ultGateWidth);
            RiseDepth = (framed ? FrameScale(w) * art.frame.bounds.max.y : H + post) + 0.3f;
            frameMat = framed ? null : UltGateMesh.NewMaterial("M_UltGateFrame (runtime)");
            if (frameMat)
            {
                frameMat.SetColor("_BodyColor", new Color(1f, 0.78f, 0.34f, 0.85f));
                frameMat.SetColor("_RimColor", new Color(1f, 0.93f, 0.65f, 1f));
                frameMat.SetFloat("_RimWidth", 0.06f);
            }
            FrontZ = art ? Mathf.Max(DoorFront(art.leftLeaf, -1f, H, w), DoorFront(art.rightLeaf, 1f, H, w)) + 0.02f : 0f;
            leafMat = art ? null : UltGateMesh.NewMaterial("M_UltGateLeaf (runtime)");
            if (leafMat) leafMat.SetVector("_Cross", new Vector4(0.18f, H * 0.66f, Mathf.Min(2.4f, w * 0.6f), Mathf.Min(1.5f, H * 0.12f)));

            frame = gameObject.AddComponent<Rigidbody>();
            frame.isKinematic = true;
            frame.useGravity = false;
            if (framed) FrameArt(w);
            else
            {
                Panel("FrameL", transform, frameMat, -w - post, -w, 0f, H + post, false);
                Panel("FrameR", transform, frameMat, w, w + post, 0f, H + post, false);
                // 위 가로대만 문짝 두께 앞으로: 아래서 올려다봐도 안 가려진다. 기둥은 z 0 그대로(열린 문짝이 기둥을 지나가지 않게)
                Panel("FrameTop", transform, frameMat, -w - post, w + post, H, H + post, false).transform.localPosition = new Vector3(0f, 0f, FrontZ);
            }
            left = Leaf("LeafL", -1f, H, w, out leftJoint);
            right = Leaf("LeafR", 1f, H, w, out rightJoint);
            bornAt = Time.time;
            UpdateLook();
        }

        MeshRenderer Panel(string name, Transform parent, Material m, float x0, float x1, float y0, float y1, bool cross)
        {
            var mesh = UltGateMesh.Panel(name, x0, x1, y0, y1, RiseDepth);
            meshes.Add(mesh);
            return UltGateMesh.Attach(name, parent, mesh, m, new Vector2(x1 - x0, y1 - y0), cross);
        }

        // 성문 문짝 메시 하나: 경첩(메시 원점)이 문짝 원점, 안쪽 변이 가운데에서 2.5cm, 위 변이 H. 그림 자리(DoorPivot)는 문짝 가운데라 거기를 기준으로 키우고 줄인다
        static void DoorScale(Mesh mesh, float side, float H, float w, out float sx, out float sy)
        {
            var mb = mesh.bounds;
            float inner = side < 0f ? mb.max.x : -mb.min.x;
            sx = (w - 0.025f) / Mathf.Max(inner, 1e-3f);
            sy = H / Mathf.Max(mb.max.y, 1e-3f);
        }

        float FrameScale(float w) => w * art.frameOuter / Mathf.Max(0.5f * art.frame.bounds.size.x, 1e-4f);

        // 천상의 문 문틀: 메시 원점(바닥 가운데, 기둥 앞면 z 0)이 문 원점. 배율은 메시 단위와 상관없이 문틀 반폭 ÷ frameOuter = w
        void FrameArt(float w)
        {
            var mb = art.frame.bounds;
            float s = FrameScale(w);
            var mid = mb.center * s;
            var pivot = new GameObject("FramePivot").transform;
            pivot.gameObject.layer = gameObject.layer;
            pivot.SetParent(transform, false);
            pivot.localPosition = mid;
            var go = new GameObject("FrameArt");
            go.layer = gameObject.layer;
            go.transform.SetParent(pivot, false);
            go.transform.localPosition = -mid;
            go.transform.localScale = Vector3.one * s;
            go.AddComponent<MeshFilter>().sharedMesh = art.frame;
            var fr = go.AddComponent<MeshRenderer>();
            fr.sharedMaterials = art.frameMaterials;
            artRends.Add(fr);
            doors.Add(pivot);
            doorRest.Add(mid);
        }

        static float DoorFront(Mesh mesh, float side, float H, float w)
        {
            DoorScale(mesh, side, H, w, out float sx, out _);
            return mesh.bounds.max.z * sx;
        }

        void Door(Transform leaf, Mesh mesh, float side, float H, float w)
        {
            var mb = mesh.bounds;
            DoorScale(mesh, side, H, w, out float sx, out float sy);
            var mid = new Vector3(mb.center.x * sx, mb.center.y * sy, mb.center.z * sx);
            var pivot = new GameObject("DoorPivot").transform;
            pivot.gameObject.layer = gameObject.layer;
            pivot.SetParent(leaf, false);
            pivot.localPosition = mid;
            var go = new GameObject("Door");
            go.layer = gameObject.layer;
            go.transform.SetParent(pivot, false);
            go.transform.localPosition = -mid;
            go.transform.localScale = new Vector3(sx, sy, sx);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = art.leafMaterials;
            artRends.Add(r);
            if (art.HasFrame)
            {
                // 뒷면: 앞면을 메시 z 0(판 뒷면)에서 거울로 (Unity가 음수 배율이면 감김을 뒤집어 그린다)
                var back = new GameObject("DoorBack");
                back.layer = gameObject.layer;
                back.transform.SetParent(pivot, false);
                back.transform.localPosition = -mid;
                back.transform.localScale = new Vector3(sx, sy, -sx);
                back.AddComponent<MeshFilter>().sharedMesh = mesh;
                var br = back.AddComponent<MeshRenderer>();
                br.sharedMaterials = art.leafMaterials;
                artRends.Add(br);
            }
            doors.Add(pivot);
            doorRest.Add(mid);
        }

        void Update()
        {
            if (closeFor > 0f) UpdateClose();
            else if (swingFor > 0f) UpdateSwing();
            UpdateLook();
        }

        // 나타남(땅 밑에서 천천히 출발해 S자로 솟아 제자리를 살짝 넘었다 내려앉음, 진해짐)·흩어짐을 두 머티리얼에 넣는다
        void UpdateLook()
        {
            if (!cfg) return;
            float k = cfg.ultGateDropTime > 0f ? Mathf.Clamp01((Time.time - bornAt) / cfg.ultGateDropTime) : 1f;
            if (k >= 1f) LookDrop = 0f;
            else if (k < RisePart)
            {
                float f = k / RisePart;   // 12/10 기획 "처음을 느리게": 처음·끝이 느린 S자 (smoothstep)
                LookDrop = -RiseDepth + (RiseDepth + RiseOver) * f * f * (3f - 2f * f);
            }
            else
            {
                float s = (k - RisePart) / (1f - RisePart);
                LookDrop = RiseOver * (1f - s * s * (3f - 2f * s));
            }
            LookAppear = k;
            if (dissolving) DissolveAmount = dissolveFor > dissolveWait ? Mathf.Clamp01((Time.time - dissolveAt - dissolveWait) / (dissolveFor - dissolveWait)) : 1f;
            SetLook(frameMat);
            SetLook(leafMat);
            if (dissolving && Time.time - dissolveAt >= dissolveWait)
            {
                if (Inside && Inside.Shown) Inside.SetFade(0f);   // 안쪽이 남은 채 문틀을 반투명으로 바꾸면 트레이서리가 잘린다
                FadeArt(1f - DissolveAmount);
            }
            for (int i = 0; i < doors.Count; i++)
            {
                if (!doors[i]) continue;
                doors[i].localPosition = doorRest[i] + Vector3.up * LookDrop;   // 문짝 원점 기준 위 = 월드 위 (경첩이 세로라 열려도 그대로)
            }
        }

        void SetLook(Material m)
        {
            if (!m) return;
            m.SetFloat(DropId, LookDrop);
            m.SetFloat(AppearId, LookAppear * (1f - DissolveAmount));   // 12/10 사라질 때도 그냥 흐려짐 (얼룩 흩어짐 X)
            m.SetFloat(DissolveId, 0f);
        }

        // 12/10 기획 "사라질때는 그냥 흐릿하게 페이드 아웃": 그림을 제 크기 그대로 UltGateArt의 Fade 재질로 바꿔 끼고 _Color 알파만 내린다
        //   (공유 재질 에셋은 안 건드림: 알파는 MaterialPropertyBlock). 흐린 그림이 진한 그림자를 남기지 않게 그림자 끔
        void FadeArt(float alpha)
        {
            if (artRends.Count == 0 || !art) return;
            if (!artFading)
            {
                artFading = true;
                fadeBlock = new MaterialPropertyBlock();
                foreach (var r in artRends)
                {
                    if (!r) continue;
                    var mf = r.GetComponent<MeshFilter>();
                    bool isFrame = mf && mf.sharedMesh == art.frame;
                    var fm = isFrame ? art.frameFadeMaterials : art.leafFadeMaterials;
                    if (fm != null && fm.Length > 0) r.sharedMaterials = fm;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
            fadeBlock.SetColor(ColorId, new Color(1f, 1f, 1f, Mathf.Clamp01(alpha)));
            foreach (var r in artRends) if (r) r.SetPropertyBlock(fadeBlock);
        }

        // side -1 = 왼쪽(경첩 x = -w), +1 = 오른쪽(경첩 x = +w). 판은 가운데 쪽으로 뻗는다.
        // 축: 오른쪽 위(+y), 왼쪽 아래(-y) → 두 문짝 다 '축 둘레 + 회전 = 플레이어 쪽(+z)으로 열림'
        Rigidbody Leaf(string name, float side, float H, float w, out HingeJoint joint)
        {
            var leaf = new GameObject(name);
            leaf.transform.SetParent(transform, false);
            leaf.transform.localPosition = new Vector3(side * w, 0f, 0f);
            if (art) Door(leaf.transform, side < 0f ? art.leftLeaf : art.rightLeaf, side, H, w);
            else Panel("Panel", leaf.transform, leafMat, 0f, -side * (w - 0.025f), 0f, H, true);   // u 0 = 경첩, 1 = 안쪽 변(십자 가운데)

            var rb = leaf.AddComponent<Rigidbody>();
            float m = cfg.ultLeafMass;
            rb.useGravity = false;
            rb.mass = m;
            rb.angularDamping = cfg.ultLeafAngularDrag;
            rb.automaticCenterOfMass = false;
            rb.centerOfMass = new Vector3(0f, H * 0.5f, 0f);
            rb.automaticInertiaTensor = false;
            rb.inertiaTensorRotation = Quaternion.identity;
            rb.inertiaTensor = new Vector3(m * H * H / 12f, m * w * w / 3f, m * (w * w / 3f + H * H / 12f));

            // 문양 자리: 문짝 그림은 문짝 원점 = 메시 원점(경첩)이고 배율 (sx, sy, sx)라 문짝 로컬 = 메시 점 × 배율 (그림 자리의 솟음·흐려짐과 상관없이 제자리 기준)
            var orn = art && art.HasFrame ? (side < 0f ? art.leftLeafOrnaments : art.rightLeafOrnaments) : null;
            if (orn != null)
            {
                DoorScale(side < 0f ? art.leftLeaf : art.rightLeaf, side, H, w, out float sx, out float sy);
                foreach (var p in orn)
                {
                    ornLeaf.Add(rb);
                    ornLocal.Add(new Vector3(p.x * sx, p.y * sy, p.z * sx));
                }
            }

            joint = leaf.AddComponent<HingeJoint>();
            joint.connectedBody = frame;
            joint.anchor = Vector3.zero;
            joint.axis = side > 0f ? Vector3.up : Vector3.down;
            joint.useLimits = true;
            joint.limits = new JointLimits { min = 0f, max = cfg.ultLeafLimit, bounciness = 0.2f, bounceMinVelocity = 0.2f };
            rb.Sleep();
            return rb;
        }

        // 재끼기 → 두 문짝에 플레이어 쪽 회전 속도 (재끼기 속도에 비례, 최소 ultOpenSpinMin)
        public void Push(float yankSpeed)
        {
            if (!cfg || dissolving) return;
            float spin = cfg.ultOpenSpinMin + cfg.ultOpenSpinPerSpeed * Mathf.Max(0f, yankSpeed - cfg.ultYankSpeed);
            Spin(left, leftJoint, spin);
            Spin(right, rightJoint, spin);
        }

        // 묶는 사슬이 튀어나오며 덜 열린 문짝을 seconds 동안 마저 민다: 60°에서 저절로 더 열리길 기다리면 0.5초 넘게 사슬이 문짝을 뚫는다.
        // 세게 밀면 경첩 한계에서 튕겨 돌아와서 Close처럼 각도를 직접 돌린다. 닫힌 문(5° 안)은 그대로
        public void SwingWide(float seconds, float leftTo = WideAngle, float rightTo = WideAngle)
        {
            if (swingFor > 0f || closeFor > 0f || dissolving || !left || !right || Mathf.Min(Turn(left), Turn(right)) < 5f) return;
            swingFor = Mathf.Max(0.01f, seconds);
            swingAt = Time.time;
            foreach (var rb in new[] { left, right }) rb.isKinematic = true;
            leftFrom = left.transform.localRotation;
            rightFrom = right.transform.localRotation;
            leftWide = Wide(leftFrom, leftTo);
            rightWide = Wide(rightFrom, rightTo);
        }

        static Quaternion Wide(Quaternion now, float to)
        {
            now.ToAngleAxis(out float a, out Vector3 axis);
            if (a > 180f) { a = 360f - a; axis = -axis; }
            return Quaternion.AngleAxis(Mathf.Max(a, to), axis);
        }

        void UpdateSwing()
        {
            float k = Mathf.Clamp01((Time.time - swingAt) / swingFor);
            k = 1f - (1f - k) * (1f - k);
            left.transform.localRotation = Quaternion.Slerp(leftFrom, leftWide, k);
            right.transform.localRotation = Quaternion.Slerp(rightFrom, rightWide, k);
        }

        // 묶기가 끝남: 두 문짝이 지금 각도에서 seconds 동안 부드럽게 닫힌다. 힘으로 밀면 닫히는 때가 들쭉날쭉해서 각도를 직접 돌린다
        public void Close(float seconds)
        {
            if (closeFor > 0f || dissolving) return;
            closeFor = Mathf.Max(0.01f, seconds);
            closeAt = Time.time;
            if (Inside) Inside.FadeOut(closeFor);
            foreach (var rb in new[] { left, right }) if (rb) rb.isKinematic = true;
            leftFrom = left ? left.transform.localRotation : Quaternion.identity;
            rightFrom = right ? right.transform.localRotation : Quaternion.identity;
        }

        void UpdateClose()
        {
            float k = Mathf.SmoothStep(0f, 1f, (Time.time - closeAt) / closeFor);
            if (left) left.transform.localRotation = Quaternion.Slerp(leftFrom, Quaternion.identity, k);
            if (right) right.transform.localRotation = Quaternion.Slerp(rightFrom, Quaternion.identity, k);
        }

        static void Spin(Rigidbody rb, HingeJoint j, float spin)
        {
            if (!rb || !j) return;
            rb.WakeUp();
            rb.AddTorque(rb.transform.TransformDirection(j.axis) * spin, ForceMode.VelocityChange);
        }

        // 취소·끝: seconds 동안 제 크기 그대로 흐려지며(페이드 아웃) 없어진다 (12/10 전엔 줄어들며 얼룩져 흩어짐)
        public void Dissolve(float seconds)
        {
            if (dissolving) return;
            dissolving = true;
            dissolveAt = Time.time;
            dissolveFor = Mathf.Max(0f, seconds);
            // 안쪽이 보이는 채 취소되면 안쪽을 먼저 지우고 남은 시간에 문을 흐린다
            dissolveWait = Inside && Inside.Fade > 0.05f ? Mathf.Min(UltGateInside.CancelTime, 0.5f * dissolveFor) : 0f;
            if (dissolveWait > 0f) Inside.FadeOut(dissolveWait);
            UpdateLook();
            Destroy(gameObject, dissolveFor);
        }

        void OnDestroy()
        {
            if (frameMat) Destroy(frameMat);
            if (leafMat) Destroy(leafMat);
            foreach (var m in meshes) if (m) Destroy(m);
        }
    }
}
