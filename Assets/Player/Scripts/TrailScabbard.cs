using UnityEngine;

namespace BladeTrail
{
    // The swordsman's scabbard, on the left hip of the body the headset wears. It hangs down and a
    // little back, its flat against the leg. The sword is kept in it instead of on the back; the
    // rig holds it there and lets the hand feel where it is (TrailXR.Sword.cs).
    //
    // The scabbard's own pose is the pose of a sword at rest in it: its up runs down the blade.
    public sealed class TrailScabbard : MonoBehaviour
    {
        public static TrailScabbard Instance { get; private set; }

        // From the eyes of the body's frame to the mouth of the scabbard, and the way the blade points.
        // Behind the left hip: the flask rides on the belt at the side, and a hand reaching for one must not find the other.
        static readonly Vector3 Hip = new Vector3(-.24f, -.64f, -.05f), Down = new Vector3(-.05f, -.92f, -.38f);
        const float Long = .98f;

        TrailRanger ranger; Transform head; int placed = -1;

        public static TrailScabbard Create(TrailRanger ranger, Transform head)
        {
            var go = new GameObject("Scabbard");
            var made = go.AddComponent<TrailScabbard>();
            made.ranger = ranger; made.head = head;
            var leather = new Material(Shader.Find("Standard")) { color = new Color(.17f, .1f, .07f) };
            leather.SetFloat("_Glossiness", .25f);
            var brass = new Material(Shader.Find("Standard")) { color = new Color(.78f, .6f, .27f) };
            brass.SetFloat("_Metallic", .85f); brass.SetFloat("_Glossiness", .6f);
            Part(go.transform, "Body", new Vector3(0, Long * .5f, 0), new Vector3(.085f, Long, .034f), leather);
            Part(go.transform, "Throat", new Vector3(0, .03f, 0), new Vector3(.1f, .06f, .046f), brass);
            // A wide locket where it hangs from the belt: it takes the place of the flask cup on that hip.
            var locket = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            locket.name = "Locket"; Destroy(locket.GetComponent<Collider>());
            locket.transform.SetParent(go.transform, false);
            locket.transform.localPosition = new Vector3(0, .075f, 0); locket.transform.localScale = new Vector3(.165f, .085f, .165f);
            locket.GetComponent<MeshRenderer>().sharedMaterial = leather;
            var rim = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rim.name = "Locket rim"; Destroy(rim.GetComponent<Collider>());
            rim.transform.SetParent(go.transform, false);
            rim.transform.localPosition = new Vector3(0, -.008f, 0); rim.transform.localScale = new Vector3(.175f, .012f, .175f);
            rim.GetComponent<MeshRenderer>().sharedMaterial = brass;
            Part(go.transform, "Band", new Vector3(0, Long * .42f, 0), new Vector3(.092f, .03f, .04f), brass);
            Part(go.transform, "Chape", new Vector3(0, Long - .04f, 0), new Vector3(.092f, .1f, .04f), brass);
            Instance = made;
            made.Place();
            return made;
        }

        static void Part(Transform parent, string name, Vector3 at, Vector3 size, Material look)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at; go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = look;
        }

        // Asked for more than once a frame, it is only worked out the first time.
        public void Place()
        {
            if (placed == Time.frameCount) return;
            placed = Time.frameCount;
            Vector3 at; Quaternion facing; float size = 1;
            if (ranger) { var frame = ranger.Frame(); at = frame.position; facing = frame.rotation; size = frame.localScale.y; }
            else if (head)
            {
                Vector3 flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                at = head.position; facing = flat.sqrMagnitude > .01f ? Quaternion.LookRotation(flat) : Quaternion.identity;
            }
            else return;
            // On the body it hangs where the left flask cup is, at the front of the hip, its mouth just above the cup's rim.
            Vector3 mouth = ranger ? ranger.CupAt(-1) + Vector3.up * (.03f * size) : at + facing * (Hip * size);
            transform.SetPositionAndRotation(mouth, facing * Quaternion.LookRotation(Vector3.right, Down.normalized));
            transform.localScale = Vector3.one * size;
        }

        // Where the sword's grip lies when it is home, and the middle of its hilt, for a hand to find.
        public Vector3 SwordAt { get { Place(); return transform.position - transform.up * (.03f * transform.localScale.y); } }
        public Quaternion SwordTurn { get { Place(); return transform.rotation; } }
        public Vector3 Hilt { get { Place(); return transform.position - transform.up * (.13f * transform.localScale.y); } }

        void LateUpdate() { Place(); }
        void OnDestroy() { if (Instance == this) Instance = null; }
    }
}
