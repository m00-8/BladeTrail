using UnityEngine;

namespace BladeTrail
{
    internal sealed class RogueSkillGesture
    {
        enum Stance { None, Hips, Spread }
        Stance held;
        float since, previousTime;
        bool triggered;

        internal void Reset()
        {
            held = Stance.None;
            triggered = false;
        }

        // Hand positions are relative to the upright torso, with the origin at eye height.
        internal int Sample(float time, Vector3 left, Vector3 right)
        {
            if (time <= previousTime || time - previousTime > .12f) Reset();
            previousTime = time;
            var stance = Stance.None;
            if (AtHip(left, -1) && AtHip(right, 1)) stance = Stance.Hips;
            else if (ArmOut(left, -1) && ArmOut(right, 1)) stance = Stance.Spread;

            if (stance != held)
            {
                held = stance;
                since = time;
                triggered = false;
            }
            if (held == Stance.None || triggered || time - since < (held == Stance.Hips ? 1.5f : 1f))
                return -1;
            triggered = true;
            return held == Stance.Hips ? 1 : 2;
        }

        static bool AtHip(Vector3 hand, int side) =>
            side * hand.x >= .07f && (hand - TrailRanger.Flask(side)).sqrMagnitude <= .21f * .21f;

        static bool ArmOut(Vector3 hand, int side) => side * hand.x >= .46f &&
            hand.y >= -.42f && hand.y <= .12f && Mathf.Abs(hand.z) <= .35f;
    }
}
