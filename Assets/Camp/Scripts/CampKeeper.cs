using UnityEngine;

namespace BladeTrail
{
    // A shopkeeper: the camp's character model with its own colours, a hat and a tool,
    // who turns to look at whoever comes up to the counter.
    [DisallowMultipleComponent]
    public sealed class CampKeeper : MonoBehaviour
    {
        public string title = "상인";
        [Tooltip("손님이 다가왔을 때 화면에 나오는 말")] public string line = "";
        public Color tint = Color.white;
        [Min(.5f)] public float build = 1f, stature = 1f;
        public Mesh hat; public Material[] hatMaterials;
        [Tooltip("머리뼈에서 모자 밑단까지, 위쪽으로")] public float hatLift = .1f;
        public Mesh tool; public Material[] toolMaterials;
        public Vector3 toolOffset; public Vector3 toolTurn;
        [Min(.5f)] public float notice = 3.4f;
        [Range(0, 80)] public float turn = 55f;

        Transform head, neck;
        float yaw, pitch;
        static readonly int Tint = Shader.PropertyToID("_Color");

        // Where a customer stands: in front of the keeper, at the counter.
        public Vector3 Front { get { var p = transform.position + transform.forward * 1.6f; p.y = 0; return p; } }

        void Start()
        {
            var body = TrailArt.Create("Adventurer", transform);
            if (!body) return;
            body.transform.localScale = new Vector3(build, stature, build);
            var block = new MaterialPropertyBlock();
            foreach (var r in body.GetComponentsInChildren<Renderer>(true))
            {
                r.GetPropertyBlock(block);
                block.SetColor(Tint, tint);
                r.SetPropertyBlock(block);
            }
            foreach (var bone in body.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name == "Head") head = bone;
                else if (bone.name == "Neck") neck = bone;
                else if (bone.name == "Hand.R" && tool) Wear("Tool", bone, tool, toolMaterials, bone.position + transform.rotation * toolOffset, transform.rotation * Quaternion.Euler(toolTurn));
            }
            if (head && hat) Wear("Hat", head, hat, hatMaterials, head.position + transform.up * (hatLift * stature), transform.rotation);
        }

        static void Wear(string name, Transform bone, Mesh mesh, Material[] materials, Vector3 at, Quaternion facing)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = materials;
            go.transform.SetPositionAndRotation(at, facing);
            go.transform.SetParent(bone, true);
        }

        // After the idle pose is written: the head follows a customer who is close and in front.
        void LateUpdate()
        {
            if (!head) return;
            var eye = Camera.main;
            float wantYaw = 0, wantPitch = 0;
            if (eye)
            {
                Vector3 to = eye.transform.position - head.position;
                Vector3 flat = Vector3.ProjectOnPlane(to, transform.up);
                if (flat.sqrMagnitude < notice * notice && flat.sqrMagnitude > .04f)
                {
                    float side = Vector3.SignedAngle(transform.forward, flat, transform.up);
                    if (Mathf.Abs(side) < 110)
                    {
                        wantYaw = Mathf.Clamp(side, -turn, turn);
                        wantPitch = Mathf.Clamp(-Mathf.Atan2(Vector3.Dot(to, transform.up), flat.magnitude) * Mathf.Rad2Deg, -22, 22);
                    }
                }
            }
            float ease = 1 - Mathf.Exp(-Time.unscaledDeltaTime * 5f);
            yaw = Mathf.Lerp(yaw, wantYaw, ease); pitch = Mathf.Lerp(pitch, wantPitch, ease);
            if (Mathf.Abs(yaw) < .05f && Mathf.Abs(pitch) < .05f) return;
            var look = Quaternion.AngleAxis(yaw, transform.up) * Quaternion.AngleAxis(pitch, transform.right);
            if (neck)
            {
                var part = Quaternion.Slerp(Quaternion.identity, look, .35f);
                neck.rotation = part * neck.rotation;
                head.rotation = Quaternion.Slerp(Quaternion.identity, look, .65f) * head.rotation;
            }
            else head.rotation = look * head.rotation;
        }
    }
}
