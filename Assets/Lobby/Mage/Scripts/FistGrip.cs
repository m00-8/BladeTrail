using UnityEngine;

namespace BladeTrail.Lobby.Mage
{
    // Where a held staff goes, read from the team hand model (TrailArt "Hand_R"/"Hand_L") in its Grip pose
    // instead of from the controller's axes: the fist's tube runs across the knuckles, from the little finger's
    // first joint to the index finger's, and its centre is the middle of the curled finger joints.
    public sealed class FistGrip
    {
        static readonly string[] Fingers = { "Index", "Middle", "Ring", "Pinky" };

        readonly Transform[] joints;
        readonly Transform indexBase, pinkyBase;

        FistGrip(Transform[] joints, Transform indexBase, Transform pinkyBase)
        {
            this.joints = joints; this.indexBase = indexBase; this.pinkyBase = pinkyBase;
        }

        // Null when the hand has no finger bones (then the caller keeps the controller-based hold).
        public static FistGrip Of(Transform hand)
        {
            if (!hand) return null;
            var found = new System.Collections.Generic.Dictionary<string, Transform>();
            foreach (var t in hand.GetComponentsInChildren<Transform>(true)) found[t.name] = t;
            string side = hand.name.EndsWith("_L") ? ".L" : ".R";
            var list = new System.Collections.Generic.List<Transform>();
            foreach (var f in Fingers)
                for (int i = 1; i <= 3; i++)
                    if (found.TryGetValue(f + ".0" + i + side, out var bone)) list.Add(bone);
            found.TryGetValue("Index.01" + side, out var index);
            found.TryGetValue("Pinky.01" + side, out var pinky);
            if (!index || !pinky || list.Count < 8) return null;
            return new FistGrip(list.ToArray(), index, pinky);
        }

        // The tube's centre and its axis (little finger → index side, where a staff's head goes), in space's
        // local frame.
        public void Solve(Transform space, out Vector3 centre, out Vector3 axis)
        {
            var sum = Vector3.zero;
            foreach (var j in joints) sum += j.position;
            centre = space.InverseTransformPoint(sum / joints.Length);
            axis = space.InverseTransformDirection(indexBase.position - pinkyBase.position).normalized;
        }

        // The middle of the knuckles and the line across them (little finger → index), in world space.
        public void Knuckles(out Vector3 middle, out Vector3 across)
        {
            middle = (indexBase.position + pinkyBase.position) * .5f;
            across = indexBase.position - pinkyBase.position;
        }

        // Puts staff (a child of palm, long axis +Y) through the fist: the point holdFraction up the shaft at the
        // tube's centre, the head out of the index side, tilted by tiltEuler about the fist, then nudged by offset.
        public void Hold(Transform staff, Transform palm, float bottom, float top, float holdFraction, Vector3 tiltEuler, Vector3 offset)
        {
            Solve(palm, out var centre, out var axis);
            var rotation = Quaternion.FromToRotation(Vector3.up, axis) * Quaternion.Euler(tiltEuler);
            var held = new Vector3(0, Mathf.Lerp(bottom, top, holdFraction), 0);
            staff.localRotation = rotation;
            staff.localPosition = centre + offset - rotation * held;
        }
    }
}
