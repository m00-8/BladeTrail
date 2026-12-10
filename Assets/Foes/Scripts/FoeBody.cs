using UnityEngine;

namespace BladeTrail
{
    // Moves the parts of a sculpted foe. The parts are separate meshes with their pivots at the joints:
    // Core, Head, ArmL, ArmR and, for the succubus, WingL and WingR.
    public sealed class FoeBody : MonoBehaviour
    {
        Transform core, head, armL, armR, wingL, wingR;
        float phase, walk;

        void Awake()
        {
            core = transform.Find("Core"); head = transform.Find("Head");
            armL = transform.Find("ArmL"); armR = transform.Find("ArmR");
            wingL = transform.Find("WingL"); wingR = transform.Find("WingR");
            phase = Mathf.Abs(GetInstanceID() % 100) * .37f;
        }

        static void Turn(Transform t, float x, float y, float z) { if (t) t.localRotation = Quaternion.Euler(x, y, z); }

        // attack runs from 0 while a blow or a cast is under way, and is negative otherwise.
        public void Pose(SlimeKind kind, float attack, float flash, float moving, float dt)
        {
            float time = Time.time + phase;
            walk += dt * moving;
            if (kind == SlimeKind.Golem) Golem(time, attack, flash, moving);
            else Succubus(time, attack, flash, moving);
        }

        void Golem(float time, float attack, float flash, float moving)
        {
            float stride = Mathf.Sin(walk * 2.6f), breathe = Mathf.Sin(time * 1.4f);
            float lean = 0, raise = 0, sink = 0;
            if (attack >= 0)
            {
                // Both fists go up slowly, come down fast, and stay planted a moment.
                if (attack < 1.0f) { float t = attack / 1.0f; raise = -165 * (1 - (1 - t) * (1 - t)); lean = -10 * t; }
                else if (attack < 1.15f) { float t = (attack - 1.0f) / .15f; raise = Mathf.Lerp(-165, 35, t * t); lean = Mathf.Lerp(-10, 22, t); sink = .12f * t; }
                else { float t = Mathf.Clamp01((attack - 1.15f) / .75f); raise = Mathf.Lerp(35, 0, t); lean = Mathf.Lerp(22, 0, t); sink = .12f * (1 - t); }
            }
            transform.localPosition = new Vector3(0, -sink + Mathf.Abs(stride) * .05f * moving, 0);
            transform.localRotation = Quaternion.Euler(lean, 0, stride * 3.5f * moving);
            float squeeze = 1 + flash * .5f;
            transform.localScale = new Vector3(squeeze, 1 - flash * .3f, squeeze);
            Turn(armL, raise + stride * 18 * moving + breathe * 2, 0, -4 - breathe);
            Turn(armR, raise - stride * 18 * moving + breathe * 2, 0, 4 + breathe);
            Turn(head, lean * -.4f + breathe * 1.5f, Mathf.Sin(time * .6f) * 8 * (attack >= 0 ? 0 : 1), 0);
        }

        void Succubus(float time, float attack, float flash, float moving)
        {
            float hover = .28f + Mathf.Sin(time * 1.9f) * .1f, flap = Mathf.Sin(time * 6.5f);
            float cast = 0, lean = 4 + moving * 6;
            if (attack >= 0)
            {
                // The hand draws back, then throws.
                if (attack < .5f) { float t = attack / .5f; cast = -150 * t; lean = -8 * t; }
                else { float t = Mathf.Clamp01((attack - .5f) / .25f); cast = Mathf.Lerp(-150, -70, t); lean = Mathf.Lerp(-8, 14, t); }
                flap = Mathf.Sin(time * 11f);
            }
            transform.localPosition = new Vector3(0, hover, 0);
            transform.localRotation = Quaternion.Euler(lean, 0, Mathf.Sin(time * 1.3f) * 2.5f);
            float squeeze = 1 + flash * .6f;
            transform.localScale = new Vector3(squeeze, 1 - flash * .35f, squeeze);
            Turn(wingL, 0, -28 - flap * 20, 6 + flap * 5);
            Turn(wingR, 0, 28 + flap * 20, -6 - flap * 5);
            Turn(armR, cast, 0, 6);
            Turn(armL, Mathf.Sin(time * 1.9f) * 5 - 6, 0, -8);
            Turn(head, -lean * .5f, Mathf.Sin(time * .8f) * 6, 0);
        }
    }
}
