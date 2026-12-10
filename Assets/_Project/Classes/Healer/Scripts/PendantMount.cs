using UnityEngine;

namespace BladeTrail.Healer
{
    // 펜던트가 걸리는 자리.
    // 팀 몸통(TrailRanger: 본 게임에서 모든 직업이 쓰는 1인칭 몸)이 있으면 그 가슴 앞(cfg.pendantChestOffset, 기본 10cm 띄움)에 걸려 몸과 같이 돈다(12/9).
    // 없으면 예전처럼 머리 아래·앞에 붙어 다니고 좌우 회전(yaw)만 따라간다. 어느 쪽이든 고개를 숙여도 펜던트는 가슴에 그대로 있다.
    // 구성: PendantMount(이 컴포넌트) / Anchor(Rigidbody Kinematic) / SwingArm(HingeJoint, 선택) / SocketAttach(XR Socket Interactor)
    // 끈 두 끝(목 둘레)도 여기서 준다(NeckPoints): 진짜 펜던트 모양이면 PendantCord가 그 자리로 끈을 건다
    [DefaultExecutionOrder(220)]   // 팀 몸통(TrailRanger, 210)이 이번 프레임 자세를 잡은 뒤에 따라간다
    public class PendantMount : MonoBehaviour
    {
        public HealerConfig cfg;
        [Tooltip("머리(Main Camera). 비우면 Camera.main")]
        public Transform head;
        [Tooltip("팀 몸통(TrailRanger). 비우면 시작 뒤 bodySearchSeconds 동안 0.5초마다 씬에서 이름(BladeTrail.TrailRanger)으로 찾는다. 없으면 머리 기준 자리")]
        public Transform body;
        public float bodySearchSeconds = 10f;
        [Tooltip("흔들림 Hinge가 붙는 Kinematic Rigidbody. 비우면 이 Transform만 옮긴다")]
        public Rigidbody anchorBody;

        public bool OnBody => body;

        // 팀 코드는 이름으로만 찾는다: 그쪽 클래스가 바뀌거나 빠져도 우리 컴파일은 안 깨지고 머리 기준으로 돌아간다
        static System.Type bodyType;
        static bool bodyTypeLooked;
        float searchUntil, nextSearch;

        void Start()
        {
            if (!head && Camera.main) head = Camera.main.transform;
            searchUntil = Time.time + bodySearchSeconds;
        }

        void FindBody()
        {
            if (body || Time.time > searchUntil || Time.time < nextSearch) return;
            nextSearch = Time.time + 0.5f;
            if (!bodyTypeLooked)
            {
                bodyTypeLooked = true;
                foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
                {
                    bodyType = asm.GetType("BladeTrail.TrailRanger");
                    if (bodyType != null) break;
                }
            }
            if (bodyType == null) { searchUntil = 0f; return; }
            if (FindAnyObjectByType(bodyType) is Component c)
            {
                body = c.transform;
                Debug.Log("[Pendant] 팀 몸통(TrailRanger) 가슴에 건다", this);
            }
        }

        bool Pose(out Vector3 pos, out Quaternion rot)
        {
            if (body)
            {
                // 몸통 기준점 = 몸 위 눈 높이(헤드셋에선 목 축으로 고개를 숙여도 그대로), 크기는 플레이어 키를 따라간다
                Vector3 c = cfg ? cfg.pendantChestOffset : new Vector3(0f, -0.34f, 0.09f);
                float tilt = cfg ? cfg.pendantChestTilt : 60f;
                rot = body.rotation * Quaternion.Euler(-tilt, 0f, 0f);   // 앞면을 위로 젖힘 = 아래 끝이 앞으로
                pos = body.TransformPoint(c);
                return true;
            }
            if (!head) { pos = transform.position; rot = transform.rotation; return false; }
            rot = HeadYaw();
            Vector3 o = cfg ? cfg.pendantOffset : new Vector3(0f, -0.35f, 0.15f);
            pos = head.position + Vector3.up * o.y + rot * new Vector3(o.x, 0f, o.z);
            return true;
        }

        Quaternion HeadYaw()
        {
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(head.up, Vector3.up);   // 천장/바닥을 볼 때
            return Quaternion.LookRotation(fwd.normalized, Vector3.up);
        }

        // 펜던트 끈 두 끝 (월드, 목 둘레 양옆). 몸통이면 몸통 맨 위(y -0.12) 조금 아래 목 반폭·앞면 (12/9 몸통 촬영과 같은 자리),
        // 없으면 머리에서 16cm 아래·3cm 뒤 (펜던트 시안 촬영과 같은 자리)
        public static readonly Vector3 NeckRight = new Vector3(0.055f, -0.15f, -0.09f);

        public bool NeckPoints(out Vector3 left, out Vector3 right)
        {
            if (body)
            {
                left = body.TransformPoint(new Vector3(-NeckRight.x, NeckRight.y, NeckRight.z));
                right = body.TransformPoint(NeckRight);
                return true;
            }
            if (!head) { left = right = default; return false; }
            Quaternion yaw = HeadYaw();
            Vector3 neck = head.position - Vector3.up * 0.16f - yaw * Vector3.forward * 0.03f;
            left = neck - yaw * Vector3.right * 0.055f;
            right = neck + yaw * Vector3.right * 0.055f;
            return true;
        }

        void FixedUpdate()
        {
            if (!anchorBody) return;
            if (!Pose(out var p, out var r)) return;
            anchorBody.MovePosition(p);
            anchorBody.MoveRotation(r);
        }

        void LateUpdate()
        {
            FindBody();
            if (!Pose(out var p, out var r)) return;
            transform.SetPositionAndRotation(p, r);
        }
    }
}
