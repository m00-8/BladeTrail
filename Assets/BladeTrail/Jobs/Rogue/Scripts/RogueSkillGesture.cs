using UnityEngine;

namespace BladeTrail
{
    internal sealed class RogueSkillGesture
    {
        enum Stance { None, Cross, Hips, Spread }
        Stance held;
        float since, previousTime;
        bool triggered, crossReady;

        internal void Reset()
        {
            held = Stance.None;
            triggered = crossReady = false;
        }

        // Grip and tip coordinates are relative to the upright torso, with the origin at eye height.
        internal int Sample(float time, RogueSwing.Blade left, RogueSwing.Blade right, bool bothDrawn, bool swung)
        {
            if (time <= previousTime || time - previousTime > .12f) Reset();
            previousTime = time;
            var stance = Stance.None;
            if (bothDrawn && ChestCross(left, right)) stance = Stance.Cross;
            else if (AtHip(left.grip, -1) && AtHip(right.grip, 1)) stance = Stance.Hips;
            else if (ArmOut(left.grip, -1) && ArmOut(right.grip, 1)) stance = Stance.Spread;

            if (!bothDrawn) crossReady = false;
            if (stance != held)
            {
                held = stance;
                since = time;
                triggered = false;
            }
            if (crossReady && swung)
            {
                crossReady = false;
                return 0;
            }
            if (held == Stance.None || triggered || time - since < (held == Stance.Hips ? 1.5f : 1f))
                return -1;
            triggered = true;
            if (held == Stance.Cross)
            {
                crossReady = true;
                return -1;
            }
            crossReady = false;
            return held == Stance.Hips ? 1 : 2;
        }

        static bool AtHip(Vector3 hand, int side) =>
            side * hand.x >= .07f && (hand - TrailRanger.Flask(side)).sqrMagnitude <= .21f * .21f;

        static bool ArmOut(Vector3 hand, int side) => side * hand.x >= .46f &&
            hand.y >= -.42f && hand.y <= .12f && Mathf.Abs(hand.z) <= .35f;

        static bool AtChest(Vector3 hand) => Mathf.Abs(hand.x) <= .42f &&
            hand.y >= -.55f && hand.y <= .02f && hand.z >= .025f && hand.z <= .50f;

        static bool ChestCross(RogueSwing.Blade left, RogueSwing.Blade right)
        {
            if (!AtChest(left.grip) || !AtChest(right.grip)) return false;
            var a = left.tip - left.grip;
            var b = right.tip - right.grip;
            // Opposite diagonals in the chest plane. Parallel blades or a horizontal T do not form an X.
            if (Mathf.Abs(a.x) < .12f || Mathf.Abs(a.y) < .12f ||
                Mathf.Abs(b.x) < .12f || Mathf.Abs(b.y) < .12f || a.x * a.y * b.x * b.y >= 0) return false;
            var gap = right.grip - left.grip;
            float determinant = a.x * b.y - a.y * b.x;
            float alongLeft = (gap.x * b.y - gap.y * b.x) / determinant;
            float alongRight = (gap.x * a.y - gap.y * a.x) / determinant;
            // Crossed wrists can meet at the hilts. Permit a little clearance there and in depth.
            if (alongLeft < -.12f || alongLeft > 1 || alongRight < -.12f || alongRight > 1) return false;
            var crossing = left.grip + alongLeft * a;
            return Mathf.Abs(crossing.x) <= .30f && crossing.y >= -.53f && crossing.y <= .07f &&
                Mathf.Abs(crossing.z - (right.grip.z + alongRight * b.z)) <= .16f;
        }
    }
}
