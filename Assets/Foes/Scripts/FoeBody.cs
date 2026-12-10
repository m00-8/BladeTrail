using UnityEngine;

namespace BladeTrail
{
    // What the succubus queen can be told to do with her whole body (FoeBody.Perform), besides walking,
    // throwing and swatting, which she does of her own accord.
    public enum FoeAct { None, Point, Call, Spread, Soar, Dive, Land, Reign, Spent, Wake, Fall, Beckon, Gaze }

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
        // The queen is the same body built larger: lengths that are counted in metres grow with her.
        public float Scale
        {
            get => scale;
            set { scale = Mathf.Max(.1f, value); if (glamour) glamour.range = glamourReach * scale; }
        }
        float scale = 1, glamourReach;
        // How far off the ground she flies, in metres.
        public float Lift;
        // The head joint of a rigged body (it sits at the base of the neck), for effects that belong to the face.
        public Transform Head => head;
        float liftWas;
        // The pose of an act: where each arm points (upper and fore, in the chest's frame), how the wings
        // are set and how hard they beat, how she leans, and what her legs do when they are not walking.
        struct Shape
        {
            public Vector3 rh, rl, lh, ll;
            public float sweep, lift, curl, flap, heave, rate;
            public float lean, twist, nod, rise, glow, wrist;
            public float legs, thigh, shin, foot;
            public void Both(Vector3 high, Vector3 low) { rh = high; rl = low; lh = new Vector3(-high.x, high.y, high.z); ll = new Vector3(-low.x, low.y, low.z); }
            public static Shape Blend(in Shape a, in Shape b, float t)
            {
                Shape s;
                s.rh = Vector3.Slerp(a.rh, b.rh, t); s.rl = Vector3.Slerp(a.rl, b.rl, t); s.lh = Vector3.Slerp(a.lh, b.lh, t); s.ll = Vector3.Slerp(a.ll, b.ll, t);
                s.sweep = Mathf.Lerp(a.sweep, b.sweep, t); s.lift = Mathf.Lerp(a.lift, b.lift, t); s.curl = Mathf.Lerp(a.curl, b.curl, t);
                s.flap = Mathf.Lerp(a.flap, b.flap, t); s.heave = Mathf.Lerp(a.heave, b.heave, t); s.rate = Mathf.Lerp(a.rate, b.rate, t);
                s.lean = Mathf.Lerp(a.lean, b.lean, t); s.twist = Mathf.Lerp(a.twist, b.twist, t); s.nod = Mathf.Lerp(a.nod, b.nod, t);
                s.rise = Mathf.Lerp(a.rise, b.rise, t); s.glow = Mathf.Lerp(a.glow, b.glow, t); s.wrist = Mathf.Lerp(a.wrist, b.wrist, t);
                s.legs = Mathf.Lerp(a.legs, b.legs, t); s.thigh = Mathf.Lerp(a.thigh, b.thigh, t); s.shin = Mathf.Lerp(a.shin, b.shin, t); s.foot = Mathf.Lerp(a.foot, b.foot, t);
                return s;
            }
        }
        FoeAct act; float actClock, actPower, acting; bool acted; Shape shape;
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
            if (lit && lit.TryGetComponent(out glamour)) { glamourRest = lit.localPosition; glamourPower = glamour.intensity; glamourReach = glamour.range; glamour.range = glamourReach * scale; }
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

        // For whoever directs the queen: what she is doing this frame, how long she has been at it, and how
        // far through it or how hard (what `power` means is the act's own). It has to be said again every
        // frame; left unsaid, she eases back into her own walk.
        public void Perform(FoeAct what, float clock, float power = 0)
        {
            act = what; actClock = clock; actPower = power; acted = what != FoeAct.None;
        }

        // The pose an act asks for now, and how quickly she should get to it.
        Shape Want(float time, out float quick)
        {
            var s = new Shape(); quick = 9;
            float c = actClock, p = actPower;
            Vector3 high = new Vector3(.32f, -.93f, .12f), low = new Vector3(.18f, -.9f, .38f);
            s.Both(high, low);
            s.sweep = 6; s.lift = 4; s.curl = 4; s.lean = 3; s.flap = 8; s.heave = 3;
            switch (act)
            {
                case FoeAct.Point:
                {
                    // A hand raised over her head, then brought down and levelled at the ground she means.
                    float raise = Ease(0, .26f, c), level = Ease(.3f, .46f, c);
                    s.rh = Vector3.Slerp(Vector3.Slerp(high, new Vector3(.34f, .86f, .3f), raise), new Vector3(.17f, -.2f, .97f), level);
                    s.rl = Vector3.Slerp(Vector3.Slerp(low, new Vector3(.1f, .98f, .12f), raise), new Vector3(.06f, -.3f, .95f), level);
                    s.lh = new Vector3(-.6f, -.62f, -.5f); s.ll = new Vector3(-.5f, -.8f, -.25f);
                    s.sweep = 10 - raise * 16 + level * 10; s.lift = 8 + raise * 14 - level * 8; s.flap = 4;
                    s.lean = 2 - raise * 6 + level * 13; s.twist = 10 * raise - 26 * level; s.nod = -6 * raise + 9 * level;
                    s.wrist = -20 * raise + 44 * level; s.glow = 1 + raise + level; s.rise = .05f * raise; quick = 16;
                    break;
                }
                case FoeAct.Call:
                {
                    // Both arms lifted to the sky and held there, head thrown back.
                    float up = Ease(0, .45f, c);
                    s.Both(Vector3.Slerp(high, new Vector3(.52f, .78f, .28f), up), Vector3.Slerp(low, new Vector3(.2f, .96f, .14f), up));
                    s.sweep = 6 - 12 * up; s.lift = 4 + 16 * up; s.heave = 3 + 4 * up; s.curl = 4 - 8 * up;
                    s.lean = 3 - 9 * up; s.nod = -14 * up; s.rise = .2f * up; s.glow = 1.8f * up + p; s.wrist = -24 * up; quick = 11;
                    break;
                }
                case FoeAct.Spread:
                {
                    // Wings wide and high; drawn back (power below 0) and then thrown forward (1) to send
                    // an edge of wind off them, her arms crossing in front of her with the stroke.
                    float back = Mathf.Clamp01(-p), on = Mathf.Clamp01(p);
                    s.Both(Vector3.Slerp(Vector3.Slerp(new Vector3(.88f, .18f, -.2f), new Vector3(.8f, .35f, -.5f), back), new Vector3(-.28f, .02f, .96f), on),
                           Vector3.Slerp(Vector3.Slerp(new Vector3(.84f, .5f, -.15f), new Vector3(.7f, .6f, -.4f), back), new Vector3(-.76f, .1f, .64f), on));
                    s.sweep = 2 + 34 * back - 56 * on; s.lift = 26 + 5 * back - 32 * on; s.curl = -4 + 16 * back - 24 * on; s.flap = 2; s.heave = 2;
                    s.lean = -7 - 5 * back + 26 * on; s.nod = -8 + 14 * on; s.rise = .28f - .2f * on; s.glow = 1.2f + 1.8f * on; quick = 30;
                    break;
                }
                case FoeAct.Soar:
                {
                    // In the air on long hard beats, legs trailing.
                    s.Both(new Vector3(.5f, -.8f, .22f), new Vector3(.36f, -.84f, .4f));
                    s.sweep = -3; s.lift = 9; s.flap = 11; s.heave = 27; s.rate = 3.2f; s.curl = 2;
                    s.lean = 10; s.nod = -5; s.glow = .9f;
                    s.legs = 1; s.thigh = 10; s.shin = 24; s.foot = 36; quick = 8;
                    break;
                }
                case FoeAct.Dive:
                {
                    // Stooping: wings back and up, the right hand cocked over her shoulder, then brought down.
                    float strike = Mathf.Clamp01(p);
                    s.rh = Vector3.Slerp(new Vector3(.55f, .6f, -.55f), new Vector3(.2f, -.55f, .82f), strike); s.rl = Vector3.Slerp(new Vector3(.15f, .95f, -.2f), new Vector3(.05f, -.85f, .5f), strike);
                    s.lh = new Vector3(-.7f, -.5f, -.5f); s.ll = new Vector3(-.6f, -.7f, -.4f);
                    s.sweep = 46; s.lift = 22; s.curl = 22; s.flap = 2; s.heave = 2;
                    s.lean = 52 - 24 * strike; s.nod = -24 + 10 * strike; s.glow = 2.2f;
                    s.legs = 1; s.thigh = 22; s.shin = 12; s.foot = 40; quick = 20;
                    break;
                }
                case FoeAct.Land:
                {
                    // Down on bent knees with a hand to the ground and the wings thrown open, then up again.
                    float crouch = 1 - Ease(.4f, 1.15f, c);
                    s.Both(Vector3.Slerp(high, new Vector3(.5f, -.78f, .38f), crouch), Vector3.Slerp(low, new Vector3(.18f, -.62f, .76f), crouch));
                    s.sweep = 6 - 20 * crouch; s.lift = 4 + 20 * crouch; s.curl = 4 - 8 * crouch; s.flap = 4;
                    s.lean = 3 + 22 * crouch; s.nod = -12 * crouch; s.rise = -.3f * crouch; s.glow = 1.6f * crouch;
                    s.legs = crouch; s.thigh = -40; s.shin = 66; s.foot = -24; quick = 22;
                    break;
                }
                case FoeAct.Reign:
                {
                    // Hung in the air over her shrine, arms rising slowly as the spell is wound (power 0 to 1).
                    float up = Ease(.03f, .9f, p);
                    s.Both(Vector3.Slerp(new Vector3(.72f, -.3f, .42f), new Vector3(.46f, .84f, .22f), up), Vector3.Slerp(new Vector3(.6f, -.1f, .76f), new Vector3(.2f, .97f, .1f), up));
                    s.sweep = -4 - 4 * p; s.lift = 16 + 10 * p; s.flap = 4; s.heave = 8; s.rate = -1.9f; s.curl = -5;
                    s.lean = -4 - 6 * p; s.nod = -8 - 13 * p; s.rise = .06f; s.glow = 1 + 4.5f * p; s.wrist = -26 * up;
                    s.legs = 1; s.thigh = 5; s.shin = 13; s.foot = 36; quick = 7;
                    break;
                }
                case FoeAct.Spent:
                {
                    // Emptied: bent over on loose knees, wings hanging, fighting for breath.
                    float pant = Mathf.Sin(time * 4.6f);
                    s.Both(new Vector3(.22f, -.9f, .36f), new Vector3(.05f, -.72f, .69f));
                    s.sweep = 19; s.lift = -17 + pant * 2; s.curl = 16; s.flap = 2; s.heave = 1; s.rate = -2.6f;
                    s.lean = 23 + pant * 2.2f; s.nod = 15 - pant * 2; s.rise = -.1f; s.glow = -.6f;
                    s.legs = 1; s.thigh = -17 - pant; s.shin = 36; s.foot = -17; quick = 6;
                    break;
                }
                case FoeAct.Wake:
                {
                    // Called up: folded in her own wings, which burst open (1.25 s in), and she glides down.
                    float open = Ease(1.22f, 1.42f, c), glide = Ease(1.8f, 2.7f, c);
                    Vector3 wrapHigh = new Vector3(-.42f, -.45f, .79f), wrapLow = new Vector3(-.72f, .5f, .46f);
                    Vector3 flungHigh = Vector3.Slerp(new Vector3(.86f, -.08f, -.5f), new Vector3(.6f, -.72f, .2f), glide), flungLow = Vector3.Slerp(new Vector3(.8f, -.3f, -.52f), new Vector3(.44f, -.8f, .4f), glide);
                    s.Both(Vector3.Slerp(wrapHigh, flungHigh, open), Vector3.Slerp(wrapLow, flungLow, open));
                    s.sweep = Mathf.Lerp(Mathf.Lerp(-74, 12, open), -2, glide); s.lift = Mathf.Lerp(Mathf.Lerp(3, 32, open), 10, glide);
                    s.curl = Mathf.Lerp(Mathf.Lerp(-46, 4, open), 2, glide); s.flap = 8 * glide; s.heave = 24 * glide; s.rate = 2 * glide;
                    s.lean = Mathf.Lerp(Mathf.Lerp(9, -13, open), 7, glide); s.nod = Mathf.Lerp(Mathf.Lerp(24, -20, open), -3, glide);
                    s.glow = 3 - 2.2f * glide; s.legs = 1; s.thigh = 8; s.shin = Mathf.Lerp(30, 20, open); s.foot = 38; quick = 24;
                    break;
                }
                case FoeAct.Beckon:
                {
                    // Arms opened low and wide, then one hand held out to the player and curled in, again
                    // and again, her hips turning with it. With power she folds shut: arms crossed on her
                    // breast and the wings wrapped round whatever she has drawn in.
                    float open = Ease(0, .55f, c), reach = Ease(.5f, 1.1f, c), shut = Mathf.Clamp01(p);
                    float come = .5f + .5f * Mathf.Sin(c * 3.1f - 1.2f), sway = Mathf.Sin(c * 1.55f);
                    Vector3 wideHigh = new Vector3(.78f, -.5f, .38f), wideLow = new Vector3(.66f, -.08f, .75f);
                    Vector3 handHigh = new Vector3(.3f, -.42f, .86f), handLow = Vector3.Slerp(new Vector3(.12f, .02f, .99f), new Vector3(.02f, .82f, .57f), come);
                    Vector3 wrapHigh = new Vector3(-.42f, -.45f, .79f), wrapLow = new Vector3(-.72f, .5f, .46f);
                    s.Both(Vector3.Slerp(Vector3.Slerp(high, wideHigh, open), wrapHigh, shut), Vector3.Slerp(Vector3.Slerp(low, wideLow, open), wrapLow, shut));
                    s.rh = Vector3.Slerp(Vector3.Slerp(Vector3.Slerp(high, wideHigh, open), handHigh, reach), wrapHigh, shut);
                    s.rl = Vector3.Slerp(Vector3.Slerp(Vector3.Slerp(low, wideLow, open), handLow, reach), wrapLow, shut);
                    s.sweep = Mathf.Lerp(2 - 5 * open, -74, shut); s.lift = Mathf.Lerp(4 + 13 * open, 3, shut); s.curl = Mathf.Lerp(4 - 6 * open, -46, shut);
                    s.flap = 5 * (1 - shut); s.heave = 6 * (1 - shut);
                    s.lean = Mathf.Lerp(3 - 8 * open, 9, shut); s.nod = Mathf.Lerp(5 * open, 22, shut); s.twist = 7 * sway * reach * (1 - shut);
                    s.wrist = 30 * come * reach * (1 - shut); s.rise = .06f * open; s.glow = 1.3f + .5f * come + 2 * shut; quick = Mathf.Lerp(8, 26, shut);
                    break;
                }
                case FoeAct.Gaze:
                {
                    // Drawn up tall off the floor, one hand raised beside her face and the other laid across
                    // her waist, chin down, looking out from under her brows; her wings climb behind her as
                    // the look gathers (power 0 to 1).
                    float up = Ease(0, .5f, c), g = Mathf.Clamp01(p);
                    s.rh = Vector3.Slerp(high, new Vector3(.46f, -.42f, .7f), up); s.rl = Vector3.Slerp(low, new Vector3(-.38f, .74f, .5f), up);
                    s.lh = Vector3.Slerp(new Vector3(-high.x, high.y, high.z), new Vector3(-.35f, -.78f, .52f), up); s.ll = Vector3.Slerp(new Vector3(-low.x, low.y, low.z), new Vector3(.5f, -.3f, .81f), up);
                    s.sweep = 8 - 12 * g; s.lift = 8 + 20 * g; s.curl = 2 - 6 * g; s.flap = 3; s.heave = 4;
                    s.lean = -5 * up; s.twist = -12 * up; s.nod = 11 * up - 9 * g; s.rise = .08f * up + .12f * g; s.wrist = -18 * up;
                    s.glow = 1 + 3.5f * g; s.legs = up; s.thigh = 6; s.shin = 14; s.foot = 34; quick = 9;
                    break;
                }
                case FoeAct.Fall:
                {
                    // Struck down: thrown back rigid with her wings shaking, then everything lets go.
                    float limp = Ease(.95f, 1.4f, c), shake = Mathf.Sin(c * 37f) * (1 - limp);
                    s.Both(Vector3.Slerp(new Vector3(.8f, .25f, -.55f), new Vector3(.3f, -.9f, .3f), limp), Vector3.Slerp(new Vector3(.7f, .55f, -.45f), new Vector3(.1f, -.8f, .6f), limp));
                    s.sweep = Mathf.Lerp(-6 + 11 * shake, 26, limp); s.lift = Mathf.Lerp(30 + 5 * shake, -24, limp); s.curl = Mathf.Lerp(-10, 22, limp); s.flap = 0; s.heave = 0;
                    s.lean = Mathf.Lerp(-21, 34, limp); s.nod = Mathf.Lerp(-27, 25, limp); s.rise = Mathf.Lerp(.32f, -.34f, limp); s.glow = 2 + 6 * c;
                    s.legs = 1; s.thigh = Mathf.Lerp(7, -32, limp); s.shin = Mathf.Lerp(15, 60, limp); s.foot = 20; quick = 18;
                    break;
                }
            }
            return s;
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
            // An arrow does not rock the queen the way it rocks one her old size.
            if (scale > 1.01f) flash *= .4f;
            bool fresh = !placed || (here - before).sqrMagnitude > 9 * scale * scale;
            if (fresh) { before = here; drift = Vector3.zero; placed = true; }
            if (dt > 1e-4f)
            {
                Vector3 v = owner.InverseTransformDirection((here - before) / dt) / scale; v.y = 0;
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

            // What a director has her doing, eased in over her own walk and out again.
            Shape want = Want(time, out float quick);
            if (acting <= .001f || fresh) shape = want; else shape = Shape.Blend(shape, want, 1 - Mathf.Exp(-dt * quick));
            acting = Mathf.MoveTowards(acting, acted ? 1 : 0, dt * (acted ? 5f : 2.6f));
            acted = false;
            if (acting <= 0) act = FoeAct.None;
            float A = acting * acting * (3 - 2 * acting);
            float climb = dt > 1e-4f && !fresh ? (Lift - liftWas) / dt / scale : 0; liftWas = Lift;

            // Her walk. A stride is two steps; it lengthens with her speed, and its pace stops rising at a
            // brisk walk. `step` is the left leg: forward of her at 1, behind at -1; the right is its opposite.
            afoot = Mathf.MoveTowards(afoot, moving > 0 ? 1 : 0, dt * 4);
            float walking = Ease(.15f, .9f, speed) * afoot;
            Vector3 way = -trail;
            if (walking > 0) gait += dt * Mathf.Clamp(speed / (1.5f * Grown), .6f, 1.3f) * 2 * Mathf.PI;
            float reach = Mathf.Min(30, 15 + speed * 5.5f) * walking * Mathf.Lerp(.6f, 1, Mathf.Abs(way.z)) * (way.z < 0 ? Mathf.Lerp(1, .8f, -way.z) : 1);
            float step = Mathf.Sin(gait);

            // She sinks a little with her legs apart, and lifts off the ground as she winds up.
            float hover = Ground + (Mathf.Sin(time * 1.7f) * .012f * (1 - walking) + wound * .14f - walking * .045f * step * step - struck * .05f + shape.rise * A) * Grown;
            float rising = dt > 1e-4f && !fresh ? (hover - bob) / dt : 0; bob = hover;
            // She leans into a walk forwards, and stays upright backing away.
            float lean = 3 + Mathf.Clamp(drift.z * 3.5f, -3, 9) - wound * 5 + thrown * 9 - coiled * 5 + struck * 13;
            lean = Mathf.Lerp(lean, shape.lean, A);
            transform.localPosition = new Vector3(0, hover + Lift / scale, (struck * .3f - coiled * .08f) * Grown);
            transform.localRotation = Quaternion.Euler(lean, 0, Mathf.Sin(time * 1.3f) * 1.5f - drift.x * 4);
            float squeeze = 1 + flash * .3f;
            transform.localScale = new Vector3(squeeze, 1 - flash * .18f, squeeze);

            // The hips turn with the leading leg and tip towards the one that carries her; the shoulders go
            // the other way. The chest winds back with the arm and comes round with the throw. The head
            // stays on her mark through all of it.
            float turn = 6 * step * walking * way.z, tilt = 3.5f * Mathf.Cos(gait) * walking;
            hips.localRotation = Quaternion.Euler(0, turn - coiled * 9 + struck * 11, tilt);
            float breath = Mathf.Sin(time * 1.5f), twist = wound * 20 - thrown * 16 - coiled * 26 + struck * 30;
            twist = Mathf.Lerp(twist, shape.twist, A);
            Turn(chest, breath * 1.2f - wound * 4 + thrown * 6, twist - turn * 1.5f, -tilt * .8f);
            Turn(head, Mathf.Lerp(-lean * .5f + wound * 3 - thrown * 4, shape.nod, A), -twist * .85f + turn * .5f + Mathf.Sin(time * .8f) * 6 * (1 - casting) * (1 - swatting) * (1 - A), Mathf.Sin(time * .53f + 1) * 2.5f - tilt * .2f);

            for (int s = 0; s < 2; s++)
            {
                // A leg swings the way she is going while its foot is off the ground, knee bent and toes
                // down, and straightens to carry her back over it. Standing, the bare leg shifts its weight.
                float phase = gait + s * Mathf.PI, swing = Mathf.Sin(phase), lifted = Mathf.Max(0, Mathf.Cos(phase + .6f));
                float ease = s == 0 ? (1 - walking) * (3 + 3 * Mathf.Sin(time * .7f)) : 0;
                thighs[s].localRotation = Lean(way, reach * (swing + .12f)) * Quaternion.Euler(-lifted * 8 * walking - ease * .5f, 0, 0);
                shins[s].localRotation = Quaternion.Euler(walking * (5 + 42 * lifted * lifted) + ease, 0, 0);
                feet[s].localRotation = Quaternion.Euler(walking * (lifted * 22 - Mathf.Max(0, swing) * 10) - ease * .5f, 0, 0);
                // In an act her legs leave the walk: trailing under her in the air, or bent to carry her low.
                // The two are never quite alike.
                float held = A * shape.legs;
                if (held > 0)
                {
                    float odd = s == 0 ? -1 : 1, sway = Mathf.Sin(time * 1.3f + s * 2.1f) * 2.5f;
                    thighs[s].localRotation = Quaternion.Slerp(thighs[s].localRotation, Quaternion.Euler(shape.thigh + odd * 5 + sway, 0, 0), held);
                    shins[s].localRotation = Quaternion.Slerp(shins[s].localRotation, Quaternion.Euler(Mathf.Max(0, shape.shin - odd * 9), 0, 0), held);
                    feet[s].localRotation = Quaternion.Slerp(feet[s].localRotation, Quaternion.Euler(shape.foot, 0, 0), held);
                }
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
                if (A > 0)
                {
                    upper = Quaternion.Slerp(upper, Quaternion.FromToRotation(upperRest[s], s == 1 ? shape.rh : shape.lh), A);
                    lower = Quaternion.Slerp(lower, Quaternion.FromToRotation(lowerRest[s], s == 1 ? shape.rl : shape.ll), A);
                }
                arms[s].localRotation = upper;
                fores[s].localRotation = Quaternion.Inverse(upper) * lower;
                hands[s].localRotation = Quaternion.Euler((s == 1 ? wound * -25 + thrown * 30 - struck * 18 : 0) + shape.wrist * A, 0, 0);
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
                float mid = 4 + 12 * Mathf.Sin(beat - 1f) * (1 - swatting) + drift.z * 4 - wound * 6 + thrown * 18 + coiled * 12 - struck * 12;
                float end = 3 + 12 * Mathf.Sin(beat - 2f) * (1 - swatting) + drift.z * 4 - wound * 4 + thrown * 16 + coiled * 10 - struck * 10;
                if (A > 0)
                {
                    // An act sets the wings itself: where they are held, and how they beat about that.
                    sweep = Mathf.Lerp(sweep, shape.sweep + shape.flap * Mathf.Sin(beat) + flash * 40, A);
                    lift = Mathf.Lerp(lift, shape.lift + shape.heave * Mathf.Sin(beat - .35f), A);
                    mid = Mathf.Lerp(mid, shape.curl + (shape.flap * .7f + shape.heave * .35f) * Mathf.Sin(beat - 1f), A);
                    end = Mathf.Lerp(end, shape.curl * .8f + (shape.flap * .7f + shape.heave * .45f) * Mathf.Sin(beat - 1.9f), A);
                }
                wings[w].localRotation = Quaternion.Euler(wound * -6 - struck * 5, side * sweep, side * lift);
                wings[w + 1].localRotation = Quaternion.Euler(0, side * mid, side * (A * shape.heave * .3f * Mathf.Sin(beat - 1.1f)));
                wings[w + 2].localRotation = Quaternion.Euler(0, side * end, side * (A * shape.heave * .35f * Mathf.Sin(beat - 1.9f)));
            }
            beat += dt * Mathf.Max(1.2f, 4.2f + casting * 5 + speed * .6f + A * shape.rate);

            for (int k = 0; k < tails.Length; k++)
            {
                Quaternion wind = Quaternion.Euler(Mathf.Sin(whip * 1.7f - k * .6f) * (3 + 1.6f * k), Mathf.Sin(whip * 1.15f - k * .75f) * (5 + 2.4f * k), Mathf.Sin(whip * 1.4f + 1 - k * .5f) * (2 + k));
                tails[k].localRotation = k == 0 ? Lean(trail, Mathf.Min(speed * 5, 14)) * wind : wind;
            }
            whip += dt * (1 + casting * 1.6f + swatting * 3 + A * Mathf.Max(0, shape.glow) * .9f);

            // The skirt: a slow swell running round the hem, a puff as she sinks or throws, the front of it
            // swinging with the leg on its own side, and the whole of it trailing behind her, most on the
            // side away from where she is going (and less of it when she backs into her own train).
            float drag = Mathf.Min(speed * 5, 12) * (trail.z > 0 ? 1 - .5f * trail.z : 1), puff = Mathf.Clamp(-rising * 14, -5, 6) + thrown * 5 + struck * 7 + flash * 20 + walking * 2.5f * Mathf.Abs(step) + Mathf.Clamp(-climb * 2.2f, -5, 13) + A * shape.legs * (3 + 2 * Mathf.Sin(time * 2.3f));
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
                glamour.intensity = glamourPower * Mathf.Max(.15f, 1 + wound * 2.2f + thrown * 1.2f + struck * 1.1f + flash * 3 + A * shape.glow * .8f);
            }
            if (skin)
            {
                tint.SetColor(Emission, glowRest * Mathf.Max(.12f, 1 + .22f * Mathf.Sin(time * 2.4f) + casting * 1.6f + swatting * 1.3f + flash * 9 + A * shape.glow));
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
                    claw.localScale = new Vector3(Grown * scale / transform.lossyScale.x, 1, Grown * scale / transform.lossyScale.z);
                }
            }
            if (shock)
            {
                float run = blow >= SwatLands ? (blow - SwatLands) / .3f : -1;
                bool shown = run >= 0 && run < 1;
                if (shockSkin.enabled != shown) shockSkin.enabled = shown;
                if (shown)
                {
                    float wide = Mathf.Lerp(1.1f, SwatReach + .6f, 1 - (1 - run) * (1 - run)) * scale;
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
