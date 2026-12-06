using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    // The player's own body, worn in first person: the camp's ranger model hung under the camera.
    // The idle clip breathes underneath. On top of it, every frame, the torso follows the head,
    // the arms reach for the palms, and the legs walk over the ground that is covered.
    // Model space: +Z ahead, +X to the right, origin between the feet, built for an eye height of 1.62 m.
    [DefaultExecutionOrder(200)]
    [DisallowMultipleComponent]
    public sealed class TrailBody : MonoBehaviour
    {
        const float EyeHeight = 1.62f, Torso = .585f, NeckHeight = 1.445f, Dead = 28f;
        // Where a flask hangs, from the pelvis: against the coat beside the belt pouch, at the front of the hip.
        static readonly Vector3 HipRest = new Vector3(.215f, .05f, .15f);
        static readonly Vector3 Tiny = Vector3.one * .001f;

        struct Limb
        {
            public Transform a, b, c;
            public Vector3 restB, restC, hang;
            public Quaternion rest;
            public float reach, weight;
        }

        // The whole figure, arms and mantle included. Off, only what a look straight down should find
        // is left: the hips, the belt with its flasks, and the legs. The chest would hide all of that.
        public bool Whole;
        // Without the head and the hood, so the camera can sit where the eyes are.
        public bool FirstPerson = true;
        // 0 on the ground, 1 at the top of a leap: the legs tuck under.
        [System.NonSerialized] public float Air;

        Transform origin, head, palmL, palmR;
        Transform pelvis, spine, chest, neck, skull;
        Limb armL, armR, legL, legR;
        readonly Transform[] slots = new Transform[2];
        GameObject quiver, shade;
        readonly List<Object> owned = new List<Object>();
        Material[] kitMaterials;
        bool vr, ready, started;
        int stepped = -1;
        float stand = EyeHeight, scale = 1, yaw, gaze, rigYaw, lean, twist, gait, shuffle, phase, reach;
        Vector3 neckAt, pelvisAt, sway, last, velocity, heading = Vector3.forward;
        Quaternion pelvisRot = Quaternion.identity;

        public static TrailBody Create(Transform stage, Transform feet, Transform eye, Transform left, Transform right, bool headset, bool whole = false)
        {
            var model = TrailArt.Create("Adventurer", stage);
            if (!model) return null;
            model.name = "Player body";
            var body = model.AddComponent<TrailBody>();
            body.Whole = whole;
            body.Bind(feet, eye, left, right, headset);
            return body;
        }

        void Bind(Transform feet, Transform eye, Transform left, Transform right, bool headset)
        {
            origin = feet; head = eye; palmL = left; palmR = right; vr = headset;
            stand = vr ? 1.5f : EyeHeight;
            var bones = new Dictionary<string, Transform>();
            foreach (var t in GetComponentsInChildren<Transform>(true)) bones[t.name] = t;
            pelvis = Bone(bones, "Pelvis"); spine = Bone(bones, "Spine"); chest = Bone(bones, "Chest"); neck = Bone(bones, "Neck"); skull = Bone(bones, "Head");
            armL = Make(bones, "UpperArm.L", "Forearm.L", "Hand.L");
            armR = Make(bones, "UpperArm.R", "Forearm.R", "Hand.R");
            legL = Make(bones, "Thigh.L", "Shin.L", "Foot.L");
            legR = Make(bones, "Thigh.R", "Shin.R", "Foot.R");
            if (!pelvis || !spine || !chest || !neck || !skull || !armL.c || !armR.c || !legL.c || !legR.c)
            {
                Debug.LogWarning("Blade Trail: the player body is missing bones and stays hidden.");
                gameObject.SetActive(false);
                return;
            }
            foreach (var skin in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                skin.updateWhenOffscreen = true;
                // Half a figure would throw half a shadow.
                if (!Whole) skin.shadowCastingMode = ShadowCastingMode.Off;
            }
            Outfit();
            ready = true;
        }

        static Transform Bone(Dictionary<string, Transform> bones, string name)
        {
            return bones.TryGetValue(name, out var t) ? t : null;
        }

        Limb Make(Dictionary<string, Transform> bones, string a, string b, string c)
        {
            var limb = new Limb { a = Bone(bones, a), b = Bone(bones, b), c = Bone(bones, c) };
            if (!limb.a || !limb.b || !limb.c) { limb.c = null; return limb; }
            limb.restB = limb.b.localPosition; limb.restC = limb.c.localPosition;
            limb.reach = Vector3.Distance(limb.a.position, limb.b.position) + Vector3.Distance(limb.b.position, limb.c.position);
            limb.hang = transform.InverseTransformPoint(limb.c.position);
            limb.rest = Quaternion.Inverse(transform.rotation) * limb.c.rotation;
            return limb;
        }

        // ---------------------------------------------------------------- belt

        // The rig hands over the transform a flask rests on. It is placed now, and again after the pose.
        public void Hold(bool left, Transform slot)
        {
            slots[left ? 0 : 1] = slot;
            if (!ready || !slot) return;
            Place();
            Rest(left ? 0 : 1);
        }

        void Rest(int i)
        {
            Vector3 at = HipRest; if (i == 0) at.x = -at.x;
            slots[i].SetPositionAndRotation(pelvisAt + pelvisRot * (at * scale), pelvisRot);
        }

        public bool Quiver
        {
            get { return quiver && quiver.activeSelf; }
            set { if (quiver) quiver.SetActive(value); }
        }

        // ---------------------------------------------------------------- placement

        // Cheap, and safe to ask for more than once a frame: time only moves on the first call.
        void Place()
        {
            float floor = origin.position.y;
            if (vr) stand = Mathf.Clamp(Mathf.Max(stand, head.position.y - floor), 1.4f, 1.95f);
            scale = stand / EyeHeight;
            // The head nods about the top of the neck, below the eyes and far enough behind them
            // that the chest does not hide the belt from a glance down.
            neckAt = head.position + head.rotation * (new Vector3(0, -.085f, Whole ? -.15f : -.085f) * scale) + Vector3.down * (.09f * scale);
            // Looking down, the chest draws back from under the eyes while the hips stay where they are,
            // so the belt and its flasks show past the mantle.
            float back = Whole ? .2f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.35f, .85f, -head.forward.y)) : 0;
            sway = Quaternion.Euler(0, gaze, 0) * Vector3.forward * (back * scale);
            neckAt -= sway;
            // A camera that only tilts, as on the desktop, must not lift the body off its feet.
            neckAt.y = Mathf.Min(neckAt.y, floor + NeckHeight * scale);
            if (stepped != Time.frameCount) { stepped = Time.frameCount; Step(); }
            float height = neckAt.y - floor, torso = Torso * scale, low = .36f * scale;
            lean = Mathf.Clamp01(Mathf.Max(0, NeckHeight * scale - height) / (.6f * scale)) * .6f;
            if (height - Mathf.Cos(lean) * torso < low) lean = Mathf.Acos(Mathf.Clamp((height - low) / torso, -.2f, 1f));
            lean -= Mathf.Asin(back / Torso);
            pelvisRot = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(lean * Mathf.Rad2Deg, 0, 0);
            pelvisAt = neckAt - pelvisRot * (new Vector3(0, Torso, -.005f) * scale);
        }

        void Step()
        {
            float raw = Time.unscaledDeltaTime, dt = Mathf.Min(raw, .05f);
            Vector3 look = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            // Looking straight down or up, the top of the head says where the body faces.
            if (look.sqrMagnitude < .25f) look = Vector3.ProjectOnPlane(head.forward.y < 0 ? head.up : -head.up, Vector3.up);
            if (look.sqrMagnitude > .0001f) gaze = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
            Vector3 flat = new Vector3(neckAt.x + sway.x, 0, neckAt.z + sway.z);
            if (!started || (flat - last).sqrMagnitude > 1f)
            {
                // The first frame, a teleport or a dash: nothing was walked.
                started = true; velocity = Vector3.zero; yaw = gaze; rigYaw = origin.eulerAngles.y;
            }
            else if (raw > .00001f) velocity = Vector3.Lerp(velocity, (flat - last) / raw, 1 - Mathf.Exp(-dt * 12f));
            last = flat;
            float speed = velocity.magnitude, before = yaw, rig = origin.eulerAngles.y;
            if (!vr) yaw = gaze;
            else
            {
                // A snap turn turns the whole body with the rig.
                yaw += Mathf.DeltaAngle(rigYaw, rig);
                // The hips turn after the head has turned far enough, and settle under it while walking.
                float delta = Mathf.DeltaAngle(yaw, gaze);
                if (Mathf.Abs(delta) > Dead) yaw += delta - Mathf.Sign(delta) * Dead;
                yaw = Mathf.LerpAngle(yaw, gaze, 1 - Mathf.Exp(-dt * (speed > .4f ? 5f : .8f)));
            }
            rigYaw = rig;
            float spin = raw > .00001f ? Mathf.Abs(Mathf.DeltaAngle(before, yaw)) / raw : 0;
            shuffle = Mathf.Max(Mathf.Clamp01((spin - 50f) / 150f), shuffle - dt * 3f);
            gait = Mathf.MoveTowards(gait, Mathf.Clamp01((speed - .3f) / .6f), dt * 6f);
            if (speed > .3f) heading = Vector3.Slerp(heading, velocity / speed, 1 - Mathf.Exp(-dt * 14f));
            float stride = Mathf.Lerp(1.2f, 2.4f, Mathf.Clamp01(speed / 7f)) * scale;
            reach = Mathf.Min(stride * .25f, .36f * scale);
            phase = Mathf.Repeat(phase + dt * Mathf.PI * 2f * (speed / stride * gait + 1.7f * shuffle * (1 - gait)), Mathf.PI * 2f);
        }

        // ---------------------------------------------------------------- pose

        void LateUpdate()
        {
            if (!ready || !head || !origin) return;
            Place();
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            Quaternion turn = Quaternion.Euler(0, yaw, 0);
            transform.SetPositionAndRotation(new Vector3(pelvisAt.x, origin.position.y, pelvisAt.z), turn);
            transform.localScale = Vector3.one * scale;
            pelvis.rotation = Quaternion.AngleAxis(lean * Mathf.Rad2Deg, turn * Vector3.right) * pelvis.rotation;

            if (!Whole)
            {
                pelvis.position += neckAt - neck.position;
                // Everything above the belt folds away into the waist.
                spine.localScale = Tiny;
                Stride(ref legL, -1, turn);
                Stride(ref legR, 1, turn);
                for (int i = 0; i < 2; i++) if (slots[i]) Rest(i);
                return;
            }
            Vector3 wristL = Wrist(ref armL, palmL, -1, dt), wristR = Wrist(ref armR, palmR, 1, dt);
            // The shoulders follow the eyes, and a far reach brings its shoulder forward: the archer's stance.
            float want = Mathf.DeltaAngle(yaw, gaze) * .4f + Lead(wristL, -1) - Lead(wristR, 1);
            twist = Mathf.Lerp(twist, Mathf.Clamp(want, -35f, 35f), 1 - Mathf.Exp(-dt * 10f));
            chest.rotation = Quaternion.AngleAxis(twist, (neck.position - pelvis.position).normalized) * chest.rotation;
            pelvis.position += neckAt - neck.position;

            Reach(ref armL, wristL, -1, turn);
            Reach(ref armR, wristR, 1, turn);
            Stride(ref legL, -1, turn);
            Stride(ref legR, 1, turn);

            // The gloves on the palms are the hands. The head would sit around the camera.
            armL.c.localScale = armR.c.localScale = Tiny;
            skull.localScale = FirstPerson ? Tiny : Vector3.one;
            if (shade && shade.activeSelf != FirstPerson) shade.SetActive(FirstPerson);

            for (int i = 0; i < 2; i++) if (slots[i]) Rest(i);
        }

        Vector3 Shoulder(float side)
        {
            return pelvisAt + pelvisRot * (new Vector3(side * .18f, .57f, -.004f) * scale);
        }

        // The wrist the arm goes to: under the glove, or hanging at the side while the controller is lost.
        Vector3 Wrist(ref Limb arm, Transform palm, float side, float dt)
        {
            Vector3 tracked = palm.TransformPoint(0, 0, -.075f);
            bool live = (palm.position - origin.position).sqrMagnitude > .01f &&
                (tracked - Shoulder(side)).sqrMagnitude < 1.5f * scale * scale;
            arm.weight = Mathf.MoveTowards(arm.weight, live ? 1 : 0, dt * 5f);
            return Vector3.Lerp(transform.TransformPoint(arm.hang), tracked, Mathf.SmoothStep(0, 1, arm.weight));
        }

        // Degrees of chest turn asked for by a wrist that is ahead and out of the arm's reach.
        float Lead(Vector3 wrist, float side)
        {
            Vector3 to = wrist - Shoulder(side);
            float span = to.magnitude;
            if (span < .001f) return 0;
            float over = Mathf.Clamp(span - (side < 0 ? armL : armR).reach * scale * .92f, 0, .3f);
            return over / .18f * Mathf.Rad2Deg * Mathf.Clamp01(Vector3.Dot(to / span, Quaternion.Euler(0, yaw, 0) * Vector3.forward));
        }

        void Reach(ref Limb arm, Vector3 wrist, float side, Quaternion turn)
        {
            Vector3 shoulder = arm.a.position;
            // Past its length the sleeve gives a little rather than leaving the glove behind.
            float give = Mathf.Clamp((wrist - shoulder).magnitude / (arm.reach * scale * .985f), 1f, 1.35f);
            arm.b.localPosition = arm.restB * give; arm.c.localPosition = arm.restC * give;
            // The elbow hangs down for a low hand and swings out and back for a raised one.
            float high = Mathf.Clamp01((wrist.y - shoulder.y) / (.3f * scale) + .55f);
            Vector3 pole = turn * Vector3.Lerp(new Vector3(side * .5f, -.8f, -.35f), new Vector3(side * .95f, -.1f, -.45f), high);
            Solve(arm.a, arm.b, arm.c, wrist, pole);
        }

        void Stride(ref Limb leg, float side, Quaternion turn)
        {
            leg.b.localPosition = leg.restB; leg.c.localPosition = leg.restC;
            float p = phase + (side < 0 ? 0 : Mathf.PI);
            // The feet stay under the weight, between the hips and the head.
            Vector3 foot = Vector3.Lerp(pelvisAt, neckAt + sway, .4f) + turn * (new Vector3(side * .118f, 0, -.01f - .1f * Air) * scale)
                + heading * (Mathf.Sin(p) * reach * gait * (1 - Air));
            float lift = (Mathf.Max(0, Mathf.Cos(p)) * (.11f * gait + .05f * shuffle * (1 - gait)) * (1 - Air) + .17f * Air) * scale;
            foot.y = origin.position.y + .13f * scale + lift;
            Solve(leg.a, leg.b, leg.c, foot, turn * new Vector3(side * .1f, .1f, 1f));
            leg.c.rotation = turn * Quaternion.Euler(lift / scale * 130f, 0, 0) * leg.rest;
        }

        // Two bones from a through b to c: c goes to the target, and b bends towards the pole.
        static void Solve(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole)
        {
            Vector3 root = a.position;
            float l1 = (b.position - root).magnitude, l2 = (c.position - b.position).magnitude;
            Vector3 to = target - root;
            float d = Mathf.Clamp(to.magnitude, Mathf.Abs(l1 - l2) + .001f, l1 + l2 - .0005f);
            Vector3 dir = to.sqrMagnitude > .00000001f ? to.normalized : Vector3.down;
            float along = (l1 * l1 - l2 * l2 + d * d) / (2 * d);
            float out_ = Mathf.Sqrt(Mathf.Max(0, l1 * l1 - along * along));
            Vector3 bend = Vector3.ProjectOnPlane(pole, dir);
            if (bend.sqrMagnitude < .000001f) bend = Vector3.ProjectOnPlane(new Vector3(.3f, 0, 1f), dir);
            Vector3 joint = root + dir * along + bend.normalized * out_;
            a.rotation = Quaternion.FromToRotation(b.position - root, joint - root) * a.rotation;
            b.rotation = Quaternion.FromToRotation(c.position - b.position, root + dir * d - b.position) * b.rotation;
        }

        // ---------------------------------------------------------------- outfit

        const int Leather = 0, Wood = 1, Feather = 2, Brass = 3;

        Material Paint(Color colour, float metal, float gloss)
        {
            var material = new Material(Shader.Find("Standard")) { color = colour };
            material.SetFloat("_Metallic", metal); material.SetFloat("_Glossiness", gloss);
            owned.Add(material);
            return material;
        }

        GameObject Wear(string name, Transform bone, TrailKit kit)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var mesh = kit.Bake(name, kitMaterials, out var worn); owned.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = worn;
            go.transform.SetParent(bone, true);
            return go;
        }

        // What the model does not carry itself: a holster on each hip for the flasks, and the archer's quiver.
        void Outfit()
        {
            kitMaterials = new[]
            {
                Paint(new Color(.37f, .21f, .11f), 0, .28f), Paint(new Color(.58f, .43f, .25f), 0, .2f),
                Paint(new Color(.3f, .78f, .72f), 0, .15f), Paint(new Color(.78f, .58f, .28f), .85f, .62f)
            };
            Vector3 hips = transform.InverseTransformPoint(pelvis.position);
            var belt = new TrailKit(4);
            for (int i = -1; i <= 1; i += 2)
            {
                Vector3 at = hips + new Vector3(HipRest.x * i, HipRest.y, HipRest.z);
                // A shallow leather cradle under the flask, and the strap that hangs it from the belt behind.
                belt.Tube(at + Vector3.down * .092f, at + Vector3.down * .052f, .046f, .06f, 14, Leather);
                belt.Slab(at + new Vector3(0, -.005f, -.058f), Quaternion.Euler(-4f, 0, 0), new Vector3(.034f, .12f, .01f), Leather);
                belt.Tube(at + new Vector3(0, .045f, -.066f), at + new Vector3(0, .045f, -.052f), .009f, .009f, 8, Brass);
            }
            Wear("Flask holsters", pelvis, belt);

            var pack = new TrailKit(4);
            Vector3 foot = new Vector3(-.11f, 1.03f, -.25f), mouth = new Vector3(.16f, 1.47f, -.275f);
            Vector3 axis = (mouth - foot).normalized;
            Quaternion along = Quaternion.LookRotation(axis, Vector3.back);
            pack.Tube(foot, mouth, .05f, .06f, 16, Leather);
            pack.Tube(foot - axis * .012f, foot + axis * .03f, .054f, .054f, 16, Brass);
            pack.Tube(mouth - axis * .035f, mouth + axis * .006f, .064f, .064f, 16, Brass);
            pack.Tube(foot + axis * .2f, foot + axis * .225f, .058f, .058f, 16, Brass);
            for (int i = 0; i < 6; i++)
            {
                float angle = i * 60f + 15f, length = .15f + .022f * ((i * 5) % 4);
                Vector3 nock = mouth + along * (Quaternion.Euler(0, 0, angle) * new Vector3(.03f, 0, 0)) + axis * length;
                pack.Tube(mouth - axis * .05f, nock, .0048f, .0048f, 6, Wood);
                Quaternion vane = along * Quaternion.Euler(0, 0, angle);
                pack.Slab(nock - axis * .052f, vane, new Vector3(.034f, .0018f, .078f), Feather);
                pack.Slab(nock - axis * .052f, vane, new Vector3(.0018f, .034f, .078f), Feather);
            }
            quiver = Wear("Quiver", chest, pack);
            quiver.SetActive(false);

            // The hidden head still throws its shadow.
            shade = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            shade.name = "Head shadow";
            var ball = shade.GetComponent<Collider>(); ball.enabled = false; Destroy(ball);
            shade.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            shade.transform.SetParent(transform, false);
            shade.transform.localPosition = transform.InverseTransformPoint(skull.position) + new Vector3(0, .1f, .01f);
            shade.transform.localScale = new Vector3(.25f, .29f, .27f);
            shade.transform.SetParent(neck, true);
            if (!Whole) shade.SetActive(false);
        }

        void OnDestroy()
        {
            foreach (var item in owned) if (item) Destroy(item);
        }
    }
}
