using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    // Finishes a glove's "Grip". The clip on its own leaves the thumb pointing straight down beside
    // the fist, so while the hand is closed the thumb is folded across the fingertips instead. Round
    // the grip of a bow the clip's fist is too small and the fingers would sink into the leather, so
    // there every joint is set to lie on the grip: the knuckles close, the fingers open round it and
    // the thumb comes round the other side, below the arrow. It runs after the glove's own animation
    // and adds to whatever pose that left.
    [DisallowMultipleComponent]
    public sealed class TrailGrasp : MonoBehaviour
    {
        // Set while the hand is closed.
        public bool Held;
        // Set while the hand is closed round the grip of the bow.
        public bool Tight;
        // Set while the open hand draws a bowstring: the first three fingers hooked round the string at
        // the nock, the index above the arrow and the other two under it, the little finger curled in
        // and the thumb tucked down out of the way, never a fist on the string.
        public bool Hook;

        sealed class Joint { public Transform bone; public Quaternion hold, grasp, wrote, under; public int finger, joint; public float side; }
        readonly List<Joint> joints = new List<Joint>();
        float held, tight, hooked;

        // Degrees away from the open hand, per joint from the knuckle outwards: the curl about X, then
        // the turn about Y and the spread about Z (on the right hand a negative Z spreads a finger up);
        // the thumb's three joints after them. Measured on the desktop string with the hand where
        // TrailDesktop.StringHand puts it: the string lies in the last joint of the first three
        // fingers, the index finger about 2 cm over the nock, the middle and ring under it, their
        // knuckles curled further so that all three tips come round the string together.
        public static readonly Vector3[,] Draw =
        {
            { new Vector3(2f, 0, -5f), new Vector3(-72f, 0, 0), new Vector3(-38f, 0, 0) },
            { new Vector3(-34f, 0, 6f), new Vector3(-78f, 0, 0), new Vector3(-40f, 0, 0) },
            { new Vector3(-38f, 0, 9f), new Vector3(-90f, 0, 0), new Vector3(-42f, 0, 0) },
            { new Vector3(-55f, 0, 10f), new Vector3(-85f, 0, 0), new Vector3(-55f, 0, 0) }
        };
        public static readonly Vector3[] ThumbDraw = { new Vector3(-10f, 18f, 12f), new Vector3(-30f, 0f, 0f), new Vector3(-25f, 0f, 0f) };

        // Degrees away from the clip, per joint from the knuckle outwards. A negative X curls further.
        // Measured against the grip of the bow as TrailDesktop holds it; they go with its numbers.
        static readonly string[] Fingers = { "Index", "Middle", "Ring", "Pinky" };
        static readonly float[,] Round = { { -14f, 11f, 3f }, { -17f, 12f, 9f }, { -8.5f, 22.5f, 8f }, { 12.5f, 30.5f, 20.5f } };
        static readonly Vector3[] ThumbHeld = { new Vector3(1f, 7f, 2f), new Vector3(-38f, 2f, 2f), new Vector3(-11f, 0f, 1f) };
        static readonly Vector3[] ThumbRound = { new Vector3(-5.5f, 3f, -12f), new Vector3(30.5f, 2f, -.5f), new Vector3(5f, 0f, 0f) };

        // The palm on the grip of a bow, in the bow's own space, that the joints above are measured
        // against: knuckles up the bow, the back of the hand outward, the hand turned round degrees
        // about the bow from its arrow (between MinRound and MaxRound the fingers fit), the leather in
        // the palm and the index finger just under the arrow pass. side is -1 for the left hand and
        // 1 for the right, its mirror image. TrailDesktop sets the bow hand from it, and in the headset
        // the glove that holds the bow is set from it.
        public const float MinRound = 18f, MaxRound = 40f;
        public static Quaternion BowTurn(float round, int side)
        {
            return Quaternion.Euler(0, -side * round, -side * 90f);
        }
        public static Vector3 BowPalm(Quaternion turn, int side)
        {
            return new Vector3(0, 0, .0075f) - turn * new Vector3(-side * .0215f, -.0327f, -.0044f);
        }

        float bowBlend;
        static readonly Vector3 WristOffset=new Vector3(0,0,-.075f);

        // Adjust the rendered glove only. Tracking, ray and direct-interactor transforms
        // stay in the controller's native grip frame.
        public void TrackedPose(XRHandCalibration calibration,bool left,Quaternion bowInPalm)
        {
            int side=left?-1:1;
            // A controller's grip pose runs up its handle: a glove left on it stands on end. The free glove
            // lies along where the controller points instead (bowInPalm is that turn, once it is measured).
            Quaternion flat=calibration.Glove(left);
            Quaternion neutral=Quaternion.Angle(bowInPalm,Quaternion.identity)>=1f?bowInPalm*flat:flat;
            bowBlend=Mathf.MoveTowards(bowBlend,Tight?1f:0f,Time.unscaledDeltaTime/.12f);
            if(bowBlend==0)
            {
                transform.SetLocalPositionAndRotation(neutral*WristOffset,neutral);
                return;
            }
            Quaternion trim=flat*Quaternion.Inverse(Quaternion.Euler(0,0,-side*90f));
            Quaternion round=trim*BowTurn(22,side);
            var at=bowInPalm*(BowPalm(round,side)+round*WristOffset);
            float k=Mathf.SmoothStep(0,1,bowBlend);
            transform.SetLocalPositionAndRotation(Vector3.Lerp(neutral*WristOffset,at,k),
                Quaternion.Slerp(neutral,bowInPalm*round,k));
        }

        void Start()
        {
            foreach (var bone in GetComponentsInChildren<Transform>(true))
            {
                // Names read "Index.02.L".
                string[] parts = bone.name.Split('.');
                if (parts.Length != 3 || parts[1].Length != 2 || parts[1][0] != '0') continue;
                int joint = parts[1][1] - '1';
                if (joint < 0 || joint > 2) continue;
                // The two gloves are mirror images: a curl about X is the same on both, the rest flips.
                float side = parts[2] == "L" ? -1f : 1f;
                Vector3 hold = Vector3.zero, grasp;
                int finger = System.Array.IndexOf(Fingers, parts[0]);
                if (parts[0] == "Thumb") { hold = ThumbHeld[joint]; grasp = ThumbRound[joint]; }
                else if (finger >= 0) grasp = new Vector3(Round[finger, joint], 0, 0);
                else continue;
                joints.Add(new Joint
                {
                    bone = bone, wrote = bone.localRotation, under = bone.localRotation, finger = finger, joint = joint, side = side,
                    hold = Quaternion.Euler(hold.x, hold.y * side, hold.z * side),
                    grasp = Quaternion.Euler(grasp.x, grasp.y * side, grasp.z * side)
                });
            }
        }

        void LateUpdate()
        {
            held = Mathf.MoveTowards(held, Held ? 1 : 0, Time.deltaTime * 8f);
            tight = Mathf.MoveTowards(tight, Tight ? 1 : 0, Time.deltaTime * 8f);
            hooked = Mathf.MoveTowards(hooked, Hook ? 1 : 0, Time.deltaTime * 10f);
            foreach (var joint in joints)
            {
                // A clip that has stopped no longer writes the bone: what is there is then our own pose
                // from the last frame, and the pose under it is the one to add to.
                Quaternion now = joint.bone.localRotation;
                if (now != joint.wrote) joint.under = now;
                Quaternion more = Quaternion.Slerp(Quaternion.Slerp(Quaternion.identity, joint.hold, held), joint.grasp, tight);
                if (hooked > 0)
                {
                    Vector3 e = joint.finger >= 0 ? Draw[joint.finger, joint.joint] : ThumbDraw[joint.joint];
                    more = Quaternion.Slerp(more, Quaternion.Euler(e.x, e.y * joint.side, e.z * joint.side), hooked);
                }
                joint.wrote = joint.under * more;
                joint.bone.localRotation = joint.wrote;
            }
        }
    }
}
