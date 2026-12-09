using UnityEngine;

namespace BladeTrail
{
    // Moves a foe's body. The golem is sculpted in separate meshes with their pivots at the joints (Core,
    // Head, ArmL, ArmR). The succubus is one skinned mesh on a skeleton (FoeBuilder.Succubus.cs): hips,
    // chest, head and hair; each arm in three with the cloth that hangs from it; each wing in three
    // stretches; a tail of six; each leg in three; and eight bones round the skirt.
    public sealed class FoeBody : MonoBehaviour
    {
        Transform core, head, armL, armR, wingL, wingR, tail;
        float phase, walk;

        Transform hips, chest, hair;
        Transform[] arms, fores, hands, drapes, wings, tails, skirts, thighs, shins, feet;
        Vector3[] upperRest, lowerRest;
        Quaternion[] hang;
        Renderer skin; MaterialPropertyBlock tint; Color glowRest;
        Light glamour; Vector3 glamourRest; float glamourPower;
        Vector3 before, drift; bool placed; float beat, whip, bob, gait, afoot;
        Transform claw, shock; MeshRenderer clawSkin, shockSkin; MaterialPropertyBlock shockTint;
        Mesh clawMesh; Color[] clawTint;
        static Mesh shockMesh; static Material clawLook, shockLook;
        // The path of her swat, seen from above: the hand comes round from her left to past her right.
        const int ClawCuts = 30; const float ClawFrom = -62, ClawTo = 104;
        // How large the succubus is built: the model stands 1.67 tall as it was made. The moves below
        // were set out when she stood at 1.2, and the lengths in them grow with her.
        public const float Size = 1.5f;
        const float Grown = Size / 1.2f;
        // Her swat: when the back of her hand lands, counted from the start of the blow, and how far
        // from her middle it still catches someone.
        public const float SwatLands = .3f, SwatReach = 3.8f;
        // Where she stands: the soles of her shoes are this far above the lowest fold of her gown.
        const float Ground = -.029f * Size;
        static readonly Color Slash = new Color(1f, .16f, .14f);
        static readonly int Emission = Shader.PropertyToID("_EmissionColor"), Tint = Shader.PropertyToID("_Color");

        void Awake()
        {
            core = transform.Find("Core"); head = transform.Find("Head");
            armL = transform.Find("ArmL"); armR = transform.Find("ArmR");
            wingL = transform.Find("WingL"); wingR = transform.Find("WingR"); tail = transform.Find("Tail");
            phase = Mathf.Abs(GetInstanceID() % 100) * .37f;
            hips = transform.Find("Hips");
            if (hips) Skeleton();
        }

        void Skeleton()
        {
            chest = hips.Find("Chest"); head = chest.Find("Head"); hair = chest.Find("Hair");
            arms = new Transform[2]; fores = new Transform[2]; hands = new Transform[2]; drapes = new Transform[2]; wings = new Transform[6];
            upperRest = new Vector3[2]; lowerRest = new Vector3[2]; hang = new Quaternion[2];
            for (int s = 0; s < 2; s++)
            {
                string n = s == 0 ? "L" : "R";
                arms[s] = chest.Find("Arm" + n); fores[s] = arms[s].Find("Fore" + n); hands[s] = fores[s].Find("Hand" + n); drapes[s] = arms[s].Find("Drape" + n);
                // Nothing is turned at rest, so a joint's place under its parent is the way that bone points.
                upperRest[s] = fores[s].localPosition.normalized; lowerRest[s] = hands[s].localPosition.normalized;
                wings[s * 3] = chest.Find("Wing" + n); wings[s * 3 + 1] = wings[s * 3].Find("Wing" + n + "2"); wings[s * 3 + 2] = wings[s * 3 + 1].Find("Wing" + n + "3");
            }
            thighs = new Transform[2]; shins = new Transform[2]; feet = new Transform[2];
            for (int s = 0; s < 2; s++)
            {
                string n = s == 0 ? "L" : "R";
                thighs[s] = hips.Find("Thigh" + n); shins[s] = thighs[s].Find("Shin" + n); feet[s] = shins[s].Find("Foot" + n);
            }
            var chain = new System.Collections.Generic.List<Transform>();
            for (Transform t = hips.Find("Tail"); t; t = t.Find("Tail" + (chain.Count + 1))) chain.Add(t);
            tails = chain.ToArray();
            var ring = new System.Collections.Generic.List<Transform>();
            for (Transform t = hips.Find("Skirt0"); t; t = hips.Find("Skirt" + ring.Count)) ring.Add(t);
            skirts = ring.ToArray();
            skin = GetComponentInChildren<SkinnedMeshRenderer>();
            if (skin) { tint = new MaterialPropertyBlock(); glowRest = skin.sharedMaterial.GetColor(Emission); }
            Transform lit = transform.Find("Glamour");
            if (lit && lit.TryGetComponent(out glamour)) { glamourRest = lit.localPosition; glamourPower = glamour.intensity; }
            beat = phase * 3; whip = phase * 5;
            Swipe();
        }

        // What her blow leaves in the air: a red streak where the hand has just been, and a crescent that
        // runs out over the ground the way she struck.
        void Swipe()
        {
            var shader = Resources.Load<Shader>("TrailFX/SkillGlow");
            if (!shader) return;
            if (!clawLook)
            {
                clawLook = new Material(shader) { name = "Succubus claw", hideFlags = HideFlags.DontSave };
                clawLook.SetFloat("_Vertex", 1); clawLook.SetFloat("_Soft", 1.6f);
                clawLook.SetColor(Tint, new Color(Slash.r, Slash.g, Slash.b, .46f));
                shockLook = new Material(clawLook) { name = "Succubus shock", hideFlags = HideFlags.DontSave };
                shockLook.SetFloat("_Soft", .8f);
            }
            // The streak is the whole of the hand's path, drawn once; each frame only says how much of it
            // is alight. It is a narrow band, bright along its outer edge as if cut by her claws: a wide
            // one reads as a pale plate from where the player stands, almost level with it.
            {
                var v = new Vector3[(ClawCuts + 1) * 2]; var uv = new Vector2[v.Length]; var t = new int[ClawCuts * 6];
                clawTint = new Color[v.Length];
                for (int i = 0; i <= ClawCuts; i++)
                {
                    float k = i / (float)ClawCuts, a = Mathf.Lerp(ClawFrom, ClawTo, k) * Mathf.Deg2Rad;
                    Vector3 way = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                    v[i * 2] = way * .97f; v[i * 2 + 1] = way * 1.32f;
                    uv[i * 2] = new Vector2(k, 0); uv[i * 2 + 1] = new Vector2(k, .58f);
                    if (i == ClawCuts) break;
                    int q = i * 6, b = i * 2;
                    t[q] = b; t[q + 1] = b + 1; t[q + 2] = b + 3; t[q + 3] = b; t[q + 4] = b + 3; t[q + 5] = b + 2;
                }
                clawMesh = new Mesh { name = "Succubus claw", hideFlags = HideFlags.DontSave, vertices = v, uv = uv, colors = clawTint, triangles = t };
                clawMesh.MarkDynamic(); clawMesh.RecalculateBounds();
                claw = new GameObject("Claw").transform;
                claw.SetParent(transform, false);
                claw.gameObject.AddComponent<MeshFilter>().sharedMesh = clawMesh;
                clawSkin = claw.gameObject.AddComponent<MeshRenderer>();
                clawSkin.sharedMaterial = clawLook; clawSkin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; clawSkin.receiveShadows = false;
                clawSkin.enabled = false;
            }

            if (!shockMesh)
            {
                // A crescent a little over a third of the way round, of radius one, thin at its horns.
                const int cuts = 28; const float spread = 68 * Mathf.Deg2Rad;
                var v = new Vector3[(cuts + 1) * 2]; var uv = new Vector2[v.Length]; var tint = new Color[v.Length]; var t = new int[cuts * 6];
                for (int i = 0; i <= cuts; i++)
                {
                    float k = i / (float)cuts, a = Mathf.Lerp(-spread, spread, k), full = Mathf.Sin(k * Mathf.PI);
                    Vector3 way = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                    v[i * 2] = way * (1 - .3f * full); v[i * 2 + 1] = way;
                    uv[i * 2] = new Vector2(k, 0); uv[i * 2 + 1] = new Vector2(k, 1);
                    tint[i * 2] = tint[i * 2 + 1] = new Color(1, 1, 1, full);
                    if (i == cuts) break;
                    int q = i * 6, b = i * 2;
                    t[q] = b; t[q + 1] = b + 1; t[q + 2] = b + 3; t[q + 3] = b; t[q + 4] = b + 3; t[q + 5] = b + 2;
                }
                shockMesh = new Mesh { name = "Succubus shock", hideFlags = HideFlags.DontSave, vertices = v, uv = uv, colors = tint, triangles = t };
                shockMesh.RecalculateBounds();
            }
            shock = new GameObject("Shock").transform;
            shock.SetParent(transform, false);
            shock.gameObject.AddComponent<MeshFilter>().sharedMesh = shockMesh;
            shockSkin = shock.gameObject.AddComponent<MeshRenderer>();
            shockSkin.sharedMaterial = shockLook; shockSkin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; shockSkin.receiveShadows = false;
            shockSkin.enabled = false; shockTint = new MaterialPropertyBlock();
        }

        // For the builder: stands her in one pose and leaves her there, so a statue can be cast from it.
        // cast and blow are the two clocks Pose is given; wing is where in their beat the wings are.
        public void Stand(float time, float cast, float blow, float wing)
        {
            if (!hips) Awake();
            if (!hips) return;
            placed = false; beat = wing; whip = 1.3f; gait = 0; afoot = 0;
            Succubus(time, cast, blow, 0, 0, .016f);
        }

        // One turn from a to b by way of mid, so an arm comes round in front of her and not over her head.
        static Vector3 Round(Vector3 a, Vector3 mid, Vector3 b, float t) => t < .5f ? Vector3.Slerp(a, mid, t * 2) : Vector3.Slerp(mid, b, t * 2 - 1);

        static void Turn(Transform t, float x, float y, float z) { if (t) t.localRotation = Quaternion.Euler(x, y, z); }
        static float Ease(float a, float b, float v) { float t = Mathf.Clamp01((v - a) / (b - a)); return t * t * (3 - 2 * t); }
        // A turn about a level axis that carries what hangs below a joint towards `way`.
        static Quaternion Lean(Vector3 way, float degrees) => Quaternion.AngleAxis(degrees, new Vector3(-way.z, 0, way.x));

        // attack runs from 0 while a blow or a cast is under way, and is negative otherwise. With swat
        // set, the succubus strikes with the back of her hand instead of throwing.
        public void Pose(SlimeKind kind, float attack, float flash, float moving, float dt, bool swat = false)
        {
            float time = Time.time + phase;
            walk += dt * moving;
            if (kind == SlimeKind.Golem) Golem(time, attack, flash, moving);
            else if (hips) Succubus(time, swat ? -1 : attack, swat ? attack : -1, flash, moving, dt);
            else Sculpted(time, attack, flash, moving);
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

        // The palm of the hand she throws with, for the charm to leave from.
        public bool Palm(out Vector3 at)
        {
            at = hands != null ? hands[1].TransformPoint(lowerRest[1] * (.12f * Grown)) : Vector3.zero;
            return hands != null;
        }

        // The succubus walks: long steps whichever way she is going, hips and shoulders turning against
        // each other, the gown swinging with her legs and trailing behind her. Her wings beat in a wave
        // that runs out along them and her tail winds. A cast: she rises off the ground as the right arm
        // goes up and back with the wings flared and the runes flaring, comes through as the charm leaves
        // her hand (.55 s in), and settles.
        void Succubus(float time, float attack, float blow, float flash, float moving, float dt)
        {
            // How she is drifting over the ground, in her own frame.
            Transform owner = transform.parent ? transform.parent : transform;
            Vector3 here = owner.position;
            bool fresh = !placed || (here - before).sqrMagnitude > 9;
            if (fresh) { before = here; drift = Vector3.zero; placed = true; }
            if (dt > 1e-4f)
            {
                Vector3 v = owner.InverseTransformDirection((here - before) / dt); v.y = 0;
                drift = Vector3.Lerp(drift, Vector3.ClampMagnitude(v, 5), 1 - Mathf.Exp(-dt * 5));
            }
            before = here;
            float speed = drift.magnitude;
            Vector3 trail = speed > .01f ? -drift / speed : Vector3.back;

            float raise = 0, through = 0, back = 0;
            if (attack >= 0) { raise = Ease(0, .32f, attack); through = Ease(.44f, .58f, attack); back = Ease(.66f, .95f, attack); }
            float casting = raise * (1 - back), wound = casting * (1 - through), thrown = casting * through;
            // The swat: the hand is drawn across to the far shoulder, comes round flat in front of her
            // and carries on past, and she steps into it.
            float gather = 0, cut = 0, settle = 0;
            if (blow >= 0) { gather = Ease(0, .2f, blow); cut = Ease(.2f, .36f, blow); settle = Ease(.48f, .8f, blow); }
            float swatting = gather * (1 - settle), coiled = swatting * (1 - cut), struck = swatting * cut;

            // Her walk. A stride is two steps; it lengthens with her speed, and its pace stops rising at a
            // brisk walk. `step` is the left leg: forward of her at 1, behind at -1; the right is its opposite.
            afoot = Mathf.MoveTowards(afoot, moving > 0 ? 1 : 0, dt * 4);
            float walking = Ease(.15f, .9f, speed) * afoot;
            Vector3 way = -trail;
            if (walking > 0) gait += dt * Mathf.Clamp(speed / (1.5f * Grown), .6f, 1.3f) * 2 * Mathf.PI;
            float reach = Mathf.Min(30, 15 + speed * 5.5f) * walking * Mathf.Lerp(.6f, 1, Mathf.Abs(way.z)) * (way.z < 0 ? Mathf.Lerp(1, .8f, -way.z) : 1);
            float step = Mathf.Sin(gait);

            // She sinks a little with her legs apart, and lifts off the ground as she winds up.
            float hover = Ground + (Mathf.Sin(time * 1.7f) * .012f * (1 - walking) + wound * .14f - walking * .045f * step * step - struck * .05f) * Grown;
            float rising = dt > 1e-4f && !fresh ? (hover - bob) / dt : 0; bob = hover;
            // She leans into a walk forwards, and stays upright backing away.
            float lean = 3 + Mathf.Clamp(drift.z * 3.5f, -3, 9) - wound * 5 + thrown * 9 - coiled * 5 + struck * 13;
            transform.localPosition = new Vector3(0, hover, (struck * .3f - coiled * .08f) * Grown);
            transform.localRotation = Quaternion.Euler(lean, 0, Mathf.Sin(time * 1.3f) * 1.5f - drift.x * 4);
            float squeeze = 1 + flash * .3f;
            transform.localScale = new Vector3(squeeze, 1 - flash * .18f, squeeze);

            // The hips turn with the leading leg and tip towards the one that carries her; the shoulders go
            // the other way. The chest winds back with the arm and comes round with the throw. The head
            // stays on her mark through all of it.
            float turn = 6 * step * walking * way.z, tilt = 3.5f * Mathf.Cos(gait) * walking;
            hips.localRotation = Quaternion.Euler(0, turn - coiled * 9 + struck * 11, tilt);
            float breath = Mathf.Sin(time * 1.5f), twist = wound * 20 - thrown * 16 - coiled * 26 + struck * 30;
            Turn(chest, breath * 1.2f - wound * 4 + thrown * 6, twist - turn * 1.5f, -tilt * .8f);
            Turn(head, -lean * .5f + wound * 3 - thrown * 4, -twist * .85f + turn * .5f + Mathf.Sin(time * .8f) * 6 * (1 - casting) * (1 - swatting), Mathf.Sin(time * .53f + 1) * 2.5f - tilt * .2f);

            for (int s = 0; s < 2; s++)
            {
                // A leg swings the way she is going while its foot is off the ground, knee bent and toes
                // down, and straightens to carry her back over it. Standing, the bare leg shifts its weight.
                float phase = gait + s * Mathf.PI, swing = Mathf.Sin(phase), lifted = Mathf.Max(0, Mathf.Cos(phase + .6f));
                float ease = s == 0 ? (1 - walking) * (3 + 3 * Mathf.Sin(time * .7f)) : 0;
                thighs[s].localRotation = Lean(way, reach * (swing + .12f)) * Quaternion.Euler(-lifted * 8 * walking - ease * .5f, 0, 0);
                shins[s].localRotation = Quaternion.Euler(walking * (5 + 42 * lifted * lifted) + ease, 0, 0);
                feet[s].localRotation = Quaternion.Euler(walking * (lifted * 22 - Mathf.Max(0, swing) * 10) - ease * .5f, 0, 0);
            }
            hair.localRotation = Lean(trail, Mathf.Min(speed * 5, 12)) * Quaternion.Euler(Mathf.Sin(time * 1.1f) * 1.5f - wound * 4, 0, Mathf.Sin(time * .9f + 1) * 1.5f);

            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1 : 1;
                // Both turns in the chest's frame: the upper arm's, and the forearm's on top of it.
                // An arm swings against the leg on its own side.
                Quaternion upper = Quaternion.Euler(Mathf.Sin(time * 1.5f + s) * 2.5f - drift.z * 4 + Mathf.Sin(gait + s * Mathf.PI) * 9 * walking * way.z, 0, side * (2 + breath * 1.5f + speed * 2));
                Quaternion lower = upper * Quaternion.Euler(-5 + Mathf.Sin(time * 1.9f + s * 2) * 3, 0, 0);
                if (casting > 0)
                {
                    // The right arm throws; the left swings back against it.
                    Vector3 high, low;
                    if (s == 1)
                    {
                        high = Vector3.Slerp(new Vector3(.73f, .33f, -.59f), new Vector3(.05f, .3f, .95f), through);
                        low = Vector3.Slerp(new Vector3(.1f, .96f, .25f), new Vector3(-.05f, .22f, .97f), through);
                    }
                    else
                    {
                        high = Vector3.Slerp(new Vector3(-.49f, -.8f, .33f), new Vector3(-.6f, -.62f, -.5f), through);
                        low = Vector3.Slerp(new Vector3(-.3f, -.74f, .6f), new Vector3(-.55f, -.8f, -.2f), through);
                    }
                    upper = Quaternion.Slerp(upper, Quaternion.FromToRotation(upperRest[s], high), casting);
                    lower = Quaternion.Slerp(lower, Quaternion.FromToRotation(lowerRest[s], low), casting);
                }
                if (swatting > 0)
                {
                    // The right arm strikes backhanded; the left is thrown out behind to balance it.
                    Vector3 high, low;
                    if (s == 1)
                    {
                        high = Round(new Vector3(-.46f, .12f, .88f), new Vector3(.2f, .14f, .97f), new Vector3(.86f, .1f, .5f), cut);
                        low = Round(new Vector3(-.82f, .5f, -.28f), new Vector3(-.1f, .2f, .97f), new Vector3(.97f, .06f, .24f), cut);
                    }
                    else
                    {
                        high = Vector3.Slerp(new Vector3(-.5f, -.78f, .38f), new Vector3(-.7f, -.52f, -.5f), cut);
                        low = Vector3.Slerp(new Vector3(-.2f, -.7f, .68f), new Vector3(-.6f, -.74f, -.3f), cut);
                    }
                    upper = Quaternion.Slerp(upper, Quaternion.FromToRotation(upperRest[s], high), swatting);
                    lower = Quaternion.Slerp(lower, Quaternion.FromToRotation(lowerRest[s], low), swatting);
                }
                arms[s].localRotation = upper;
                fores[s].localRotation = Quaternion.Inverse(upper) * lower;
                hands[s].localRotation = s == 1 ? Quaternion.Euler(wound * -25 + thrown * 30 - struck * 18, 0, 0) : Quaternion.identity;
                // The cloth on the arm keeps hanging straight down wherever the arm goes, a moment behind it.
                Quaternion down = transform.rotation * Lean(trail, Mathf.Min(speed * 7, 18)) * Quaternion.Euler(Mathf.Sin(time * 1.6f + s * 1.7f) * 3, 0, Mathf.Sin(time * 1.25f + s) * 3);
                hang[s] = fresh ? down : Quaternion.Slerp(hang[s], down, 1 - Mathf.Exp(-dt * 9));
                drapes[s].rotation = hang[s];

                // Each stretch of the wing follows the one inside it a little late. They flare as she winds
                // up, beat hard as she throws, and flinch back when she is hit.
                int w = s * 3;
                // For a swat they fold back with the hand and snap wide open as it lands.
                float sweep = 6 + 13 * Mathf.Sin(beat) * (1 - swatting) + drift.z * 5 - side * drift.x * 4 - wound * 18 + thrown * 30 + flash * 60 + coiled * 20 - struck * 24;
                float lift = 3 + 5 * Mathf.Sin(beat - .6f) + wound * 12 - thrown * 4 + struck * 14;
                wings[w].localRotation = Quaternion.Euler(wound * -6 - struck * 5, side * sweep, side * lift);
                wings[w + 1].localRotation = Quaternion.Euler(0, side * (4 + 12 * Mathf.Sin(beat - 1f) * (1 - swatting) + drift.z * 4 - wound * 6 + thrown * 18 + coiled * 12 - struck * 12), 0);
                wings[w + 2].localRotation = Quaternion.Euler(0, side * (3 + 12 * Mathf.Sin(beat - 2f) * (1 - swatting) + drift.z * 4 - wound * 4 + thrown * 16 + coiled * 10 - struck * 10), 0);
            }
            beat += dt * (4.2f + casting * 5 + speed * .6f);

            for (int k = 0; k < tails.Length; k++)
            {
                Quaternion wind = Quaternion.Euler(Mathf.Sin(whip * 1.7f - k * .6f) * (3 + 1.6f * k), Mathf.Sin(whip * 1.15f - k * .75f) * (5 + 2.4f * k), Mathf.Sin(whip * 1.4f + 1 - k * .5f) * (2 + k));
                tails[k].localRotation = k == 0 ? Lean(trail, Mathf.Min(speed * 5, 14)) * wind : wind;
            }
            whip += dt * (1 + casting * 1.6f + swatting * 3);

            // The skirt: a slow swell running round the hem, a puff as she sinks or throws, the front of it
            // swinging with the leg on its own side, and the whole of it trailing behind her, most on the
            // side away from where she is going (and less of it when she backs into her own train).
            float drag = Mathf.Min(speed * 5, 12) * (trail.z > 0 ? 1 - .5f * trail.z : 1), puff = Mathf.Clamp(-rising * 14, -5, 6) + thrown * 5 + struck * 7 + flash * 20 + walking * 2.5f * Mathf.Abs(step);
            for (int k = 0; k < skirts.Length; k++)
            {
                float bearing = k * Mathf.PI * 2 / skirts.Length;
                Vector3 outward = new Vector3(Mathf.Sin(bearing), 0, Mathf.Cos(bearing));
                float flare = 1.6f * Mathf.Sin(time * 1.3f - bearing * 2) + 1.2f * Mathf.Sin(time * 2.1f + bearing) + puff;
                float follow = Mathf.Max(0, outward.z) * (Mathf.Clamp01(.5f - outward.x) - Mathf.Clamp01(.5f + outward.x)) * reach * step * .35f;
                skirts[k].localRotation = Lean(trail, drag * (1 + .35f * Vector3.Dot(outward, trail))) * Lean(way, follow) * Lean(outward, flare);
            }

            // Her red light gathers in the raised hand and goes out with the charm; it rides the hand
            // that strikes, too.
            if (glamour)
            {
                Vector3 held = transform.InverseTransformPoint(hands[1].position) + new Vector3(0, .12f, .1f) * Grown;
                glamour.transform.localPosition = Vector3.Lerp(glamourRest, held, Mathf.Max(casting, swatting));
                glamour.intensity = glamourPower * (1 + wound * 2.2f + thrown * 1.2f + struck * 1.1f + flash * 3);
            }
            if (skin)
            {
                tint.SetColor(Emission, glowRest * (1 + .22f * Mathf.Sin(time * 2.4f) + casting * 1.6f + swatting * 1.3f + flash * 9));
                skin.SetPropertyBlock(tint);
            }
            // The streak lights up behind the hand as it comes round, and is gone a moment after. The
            // crescent leaves her as the blow lands and runs out along the ground, fading as it goes.
            if (claw)
            {
                bool shown = blow >= .2f && blow < .52f;
                if (clawSkin.enabled != shown) clawSkin.enabled = shown;
                if (shown)
                {
                    float head = Ease(.2f, .37f, blow) * 1.08f, life = 1 - Ease(.36f, .52f, blow);
                    for (int i = 0; i <= ClawCuts; i++)
                    {
                        float k = i / (float)ClawCuts, behind = head - k;
                        float tail = Mathf.Clamp01(1 - behind / .46f);
                        float lit = behind < 0 ? 0 : tail * tail * Mathf.Clamp01(behind / .05f) * life;
                        clawTint[i * 2] = clawTint[i * 2 + 1] = new Color(1, 1, 1, lit);
                    }
                    clawMesh.colors = clawTint;
                    // Level with her shoulders and tipped down a little towards her right, where the hand ends.
                    claw.SetPositionAndRotation(owner.TransformPoint(new Vector3(0, 1.27f * Size, (.12f + struck * .3f) * Grown)), owner.rotation * Quaternion.Euler(-4, 0, -9));
                    claw.localScale = new Vector3(Grown / transform.lossyScale.x, 1, Grown / transform.lossyScale.z);
                }
            }
            if (shock)
            {
                float run = blow >= SwatLands ? (blow - SwatLands) / .3f : -1;
                bool shown = run >= 0 && run < 1;
                if (shockSkin.enabled != shown) shockSkin.enabled = shown;
                if (shown)
                {
                    float wide = Mathf.Lerp(1.1f, SwatReach + .6f, 1 - (1 - run) * (1 - run));
                    // Kept level and on the ground whatever her body is doing.
                    shock.SetPositionAndRotation(owner.position + Vector3.up * .07f, owner.rotation);
                    shock.localScale = new Vector3(wide / transform.lossyScale.x, 1, wide / transform.lossyScale.z);
                    shockTint.SetColor(Tint, new Color(Slash.r, Slash.g, Slash.b, .75f * (1 - run) * (1 - run)));
                    shockSkin.SetPropertyBlock(shockTint);
                }
            }
        }

        // The sculpted succubus this replaced: separate parts (Core, Head, ArmL, ArmR, WingL, WingR, Tail).
        void Sculpted(float time, float attack, float flash, float moving)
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
            // The tail sways slowly behind her, faster while she casts.
            float lash = attack >= 0 ? 2.6f : 1f;
            Turn(tail, Mathf.Sin(time * 1.7f * lash) * 7, Mathf.Sin(time * 1.15f * lash) * 16, Mathf.Sin(time * 1.7f + 1) * 5);
        }
    }
}
