using UnityEngine;

namespace BladeTrail
{
    // The bow hangs on the rack through the CampSword on the same object, which only
    // knows about resting, highlighting and recovery. This component is the string.
    // Local axes match the sword: +Y runs along the limbs, +Z is where the arrow flies.
    [DisallowMultipleComponent]
    public sealed class CampBow : MonoBehaviour
    {
        [Tooltip("Limbs, string and arrow turn on this child while the string is drawn.")]
        public Transform pivot;
        public Transform upperLimb, lowerLimb;
        [Tooltip("The arrow on the string. Its copies are the arrows in flight.")]
        public Transform arrow;
        public LineRenderer bowString;
        [Tooltip("String groove of the upper limb, in the limb's own space.")]
        public Vector3 limbTip = new Vector3(0, .465f, -.15f);
        [Min(.02f)] public float braceHeight = .15f;
        [Min(.1f)] public float fullDraw = .42f;
        [Tooltip("Height of the arrow above the grip.")]
        public float shelf = .035f;
        [Range(5, 45)] public float limbFlex = 30f;
        [Tooltip("Radius of the hole in the grip that the arrow leaves through.")]
        public float arrowPass;
        [HideInInspector] public int build;

        public float Draw { get; private set; }
        public bool Drawn { get; private set; }
        public Vector3 Aim => pivot.forward;
        public Vector3 Nock => pivot.TransformPoint(0, shelf, -length);
        public Vector3 NockRest => new Vector3(0, shelf, -braceHeight);

        float length, halfString, released = -1, recoil;
        Quaternion settleFrom = Quaternion.identity;

        void Awake()
        {
            length = braceHeight;
            halfString = Vector3.Distance(Tip(0), new Vector3(0, shelf, -braceHeight));
            if (arrow) arrow.gameObject.SetActive(false);
            Shape();
        }

        Vector3 Tip(float degrees)
        {
            return upperLimb.localPosition + Quaternion.Euler(-degrees, 0, 0) * limbTip;
        }

        // hand is the world position of the fingers on the string. Returns the draw, 0 to 1.
        public float Pull(Vector3 hand)
        {
            Vector3 rest = transform.TransformPoint(0, shelf, 0);
            Vector3 line = rest - hand;
            float reach = line.magnitude;
            // Close to the grip the line between the hands says little about the aim.
            float trust = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(braceHeight * .55f, braceHeight * 1.15f, reach));
            Vector3 forward = Vector3.Slerp(transform.forward, reach > .001f ? line / reach : transform.forward, trust);
            Vector3 up = Vector3.ProjectOnPlane(transform.up, forward);
            if (up.sqrMagnitude < .0001f) up = Vector3.ProjectOnPlane(Vector3.up, forward);
            pivot.rotation = Quaternion.LookRotation(forward, up);
            length = Mathf.Clamp(reach, braceHeight, braceHeight + fullDraw);
            Draw = (length - braceHeight) / fullDraw;
            Drawn = true; released = -1;
            if (arrow && !arrow.gameObject.activeSelf) arrow.gameObject.SetActive(true);
            Shape();
            return Draw;
        }

        // The string snaps home and the limbs settle over a few frames.
        public void Relax()
        {
            if (!Drawn) return;
            Drawn = false; Draw = 0;
            recoil = length - braceHeight;
            released = Time.unscaledTime;
            settleFrom = pivot.localRotation;
            if (arrow) arrow.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (Drawn || released < 0) return;
            float t = Time.unscaledTime - released;
            if (t > .5f)
            {
                released = -1; length = braceHeight;
                pivot.localRotation = Quaternion.identity;
            }
            else
            {
                length = braceHeight + recoil * Mathf.Exp(-t * 34) * Mathf.Cos(t * 96);
                pivot.localRotation = Quaternion.Slerp(settleFrom, Quaternion.identity, Mathf.SmoothStep(0, 1, t / .16f));
            }
            Shape();
        }

        void Shape()
        {
            var nock = new Vector3(0, shelf, -length);
            // The string keeps its length, so the limbs bend until the tips meet it.
            float low = 0, high = limbFlex;
            for (int i = 0; i < 12; i++)
            {
                float mid = (low + high) * .5f;
                if (Vector3.Distance(Tip(mid), nock) > halfString) low = mid; else high = mid;
            }
            float flex = (low + high) * .5f;
            upperLimb.localRotation = Quaternion.Euler(-flex, 0, 0);
            lowerLimb.localRotation = Quaternion.Euler(flex, 0, 0);
            Vector3 top = Tip(flex);
            if (bowString)
            {
                bowString.SetPosition(0, top);
                bowString.SetPosition(1, nock);
                bowString.SetPosition(2, new Vector3(top.x, -top.y, top.z));
            }
            if (arrow) arrow.localPosition = nock;
        }

        void OnDisable()
        {
            Drawn = false; Draw = 0; released = -1; length = braceHeight;
            if (pivot) pivot.localRotation = Quaternion.identity;
            if (arrow) arrow.gameObject.SetActive(false);
            if (upperLimb && lowerLimb) Shape();
        }
    }
}
