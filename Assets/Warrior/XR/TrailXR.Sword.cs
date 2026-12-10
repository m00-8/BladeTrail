using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BladeTrail
{
    // The swordsman's half of the rig: how the sword lies in the hand, the scabbard at the left hip,
    // and skills thrown with the sword instead of the stick.
    public sealed partial class TrailXR
    {
        // ---------------------------------------------------------------- the sword in the hand

        // A controller's grip pose has its forward up the handle, out of the thumb side of the fist,
        // and that is where a blade leaves a hand. Left there it stands a little too upright for a
        // controller, which is held tipped forward, so it leans part of the way to where the
        // controller points. Its flat lies across the palm, an edge leading.
        const float BladeLean = .35f;

        public override Quaternion SwordInPalm(bool left)
        {
            Vector3 aim = aimInGrip[left ? 0 : 1] * Vector3.forward;
            Vector3 blade = Vector3.Slerp(Vector3.forward, aim, BladeLean).normalized;
            return Quaternion.LookRotation(Vector3.right, blade);
        }

        // ---------------------------------------------------------------- the scabbard

        const float Feel = .42f;   // a hand this near the scabbard begins to feel it
        const float Seat = .25f;   // this near, a squeeze of the grip draws or sheathes: generous, the hip has nothing else on it
        const float Mouth = .21f;  // and only this near does a sword held still slide home by itself
        TrailScabbard scabbard;
        readonly float[] pulseAt = new float[2], dwell = new float[2];
        readonly bool[] away = new bool[2], seated = new bool[2];
        readonly Vector3[] handWas = new Vector3[2], handSpeed = new Vector3[2];
        float clackAt = -1; bool clackLeft, swordWasHeld;

        bool SwordClass => !Lab && Host && Host.Selected == JobId.Swordsman;

        // The hand with the sword at the mouth of the scabbard, or an empty hand on the hilt.
        bool AtScabbard(XRDirectInteractor hand, bool holds)
        {
            if (!scabbard) return false;
            return holds ? Vector3.Distance(hand.transform.position, scabbard.SwordAt) < Seat
                         : Vector3.Distance(hand.transform.position, scabbard.Hilt) < Seat + .05f;
        }

        void SwordStep()
        {
            bool worn = SwordClass;
            // Another job's equipment has been chosen: the scabbard is not worn with it.
            if (scabbard && scabbard.gameObject.activeSelf != worn) scabbard.gameObject.SetActive(worn);
            if (!worn || !head) { ShieldOut = ShieldTrigger = false; return; }
            ShieldHands();
            if (!scabbard) scabbard = TrailScabbard.Create(Ranger, head);
            float now = Time.unscaledTime, dt = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
            Vector3 flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            Quaternion facing = flat.sqrMagnitude < 0.01f ? transform.rotation : Quaternion.LookRotation(flat);
            Vector3 home = scabbard.SwordAt, hilt = scabbard.Hilt;
            bool swordHeld = Held && !Bow;

            for (int i = 0; i < 2; i++)
            {
                var hand = i == 0 ? leftInteractor : rightInteractor;
                if (!hand) continue;
                // Measured from the head, so that walking and turning are not a swing of the arm.
                Vector3 local = Quaternion.Inverse(facing) * (hand.transform.position - head.position);
                handSpeed[i] = Vector3.Lerp(handSpeed[i], (local - handWas[i]) / dt, .5f);
                handWas[i] = local;

                bool holds = swordHeld && ReferenceEquals(gripOwner, hand);
                bool free = !Held && !hand.hasSelection;
                float far = holds ? Vector3.Distance(hand.transform.position, home) : free ? Vector3.Distance(hand.transform.position, hilt) : 9f;
                // An empty hand feels it from closer in, so that reaching for a flask is not mistaken for reaching for the hilt.
                float feel = holds ? Feel : .34f;

                // The scabbard draws the hand in: a tick that quickens and hardens the nearer it comes.
                if (far < feel && now >= pulseAt[i])
                {
                    float k = far / feel;
                    Buzz(i == 0, Mathf.Lerp(holds ? .55f : .32f, .05f, k), .02f);
                    pulseAt[i] = now + Mathf.Lerp(.035f, .2f, k);
                }
                // One firm knock as the sword finds the mouth, or the hand the hilt.
                bool at = far < Seat;
                if (at && !seated[i]) Buzz(i == 0, .75f, .05f);
                seated[i] = at;

                if (!holds) { dwell[i] = 0; away[i] = false; continue; }
                // A sword just drawn has to leave before it can go home again.
                if (far > Feel + .05f) away[i] = true;
                dwell[i] = far < Mouth && away[i] && handSpeed[i].magnitude < 1.1f ? dwell[i] + dt : 0;
                // Held at the mouth for a moment, it slides home by itself.
                if (dwell[i] > .22f && now - releasedAt >= ReleaseGuard) { dwell[i] = 0; ReturnRelic(); }
            }

            // Home: a hard knock and a second, lighter one as it seats.
            if (swordWasHeld && !swordHeld)
            {
                for (int i = 0; i < 2; i++)
                {
                    var hand = i == 0 ? leftInteractor : rightInteractor;
                    if (!hand || Vector3.Distance(hand.transform.position, home) > Feel) continue;
                    Buzz(i == 0, .95f, .07f); clackAt = now + .12f; clackLeft = i == 0;
                }
            }
            if (clackAt > 0 && now >= clackAt) { clackAt = -1; Buzz(clackLeft, .5f, .04f); }
            swordWasHeld = swordHeld;

            Strokes(now);
        }

        // ---------------------------------------------------------------- the shield on the back

        readonly bool[] backNear = new bool[2];

        // A hand without the sword, reaching over a shoulder, feels the shield there; closing on it
        // takes it, and the same reach with the shield puts it back.
        void ShieldHands()
        {
            bool swordHeld = Held && !Bow;
            for (int i = 0; i < 2; i++)
            {
                var hand = i == 0 ? leftInteractor : rightInteractor;
                if (!hand) continue;
                bool left = i == 0;
                bool reach = !(swordHeld && ReferenceEquals(gripOwner, hand)) && !hand.hasSelection && !FlaskInHand(left) &&
                    !ShieldFlying && (!ShieldOut || ShieldLeft == left) && OverShoulder(hand.transform);
                if (reach && !backNear[i]) Buzz(left, .18f, .03f);
                backNear[i] = reach;
                if (!reach || !hand.selectInput.ReadWasPerformedThisFrame()) continue;
                ShieldOut = !ShieldOut;
                if (ShieldOut) ShieldLeft = left;
                Buzz(left, .65f, .07f);
            }
            // The sword taken in the shield's hand: the shield goes to the other.
            if (ShieldOut && swordHeld && LeftHeld == ShieldLeft) ShieldLeft = !ShieldLeft;
            ShieldTrigger = ShieldOut && (ShieldLeft ? leftTrigger : rightTrigger).IsPressed();
        }

        // ---------------------------------------------------------------- skills by the stroke

        // With the grip squeezed, the sword itself casts:
        //   a thrust straight ahead            the first skill
        //   a sweep from one side to the other  the second
        //   raised overhead and brought down    the third
        // Without the grip a stroke is only a stroke, so ordinary cuts never set one off.
        const float StrokeRest = .7f;
        float strokeAt = -9, raisedAt = -9; bool stance;

        void Strokes(float now)
        {
            if (!(Held && !Bow && gripOwner is XRDirectInteractor hand)) { stance = SwordStance = false; return; }
            int i = ReferenceEquals(hand, leftInteractor) ? 0 : 1;
            bool squeezed = hand.selectInput.ReadIsPerformed() && !Rooted && !AtScabbard(hand, true);
            // A tick as the stance is taken.
            if (squeezed && !stance) Buzz(i == 0, .2f, .03f);
            stance = SwordStance = squeezed;
            if (!squeezed) return;
            Vector3 at = handWas[i], speed = handSpeed[i];
            if (at.y > .05f) raisedAt = now;
            if (now - strokeAt < StrokeRest) return;
            float across = Mathf.Abs(speed.x), down = -speed.y, ahead = speed.z;
            int skill = -1;
            if (now - raisedAt < 1.1f && down > 1.6f && down > across) skill = 2;
            else if (across > 1.7f && across > Mathf.Abs(speed.y) * 1.2f && across > Mathf.Abs(ahead)) skill = 1;
            else if (ahead > 1.3f && ahead > across * 1.3f && ahead > Mathf.Abs(speed.y) * 1.3f) skill = 0;
            if (skill < 0) return;
            strokeAt = now; raisedAt = -9;
            if (!CanRequestSkill || waitForNeutral) return;
            SkillRequest = skill;
            // Each has its own feel: a jab, a long drag, a heavy blow.
            Buzz(i == 0, skill == 0 ? .7f : skill == 1 ? .5f : 1f, skill == 0 ? .06f : skill == 1 ? .28f : .18f);
        }
    }
}
