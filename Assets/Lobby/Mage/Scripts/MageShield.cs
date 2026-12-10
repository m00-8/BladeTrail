using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace BladeTrail.Lobby.Mage
{
    // The mage's barrier, used by MageArms in the game scene.
    // Headset: squeeze the left grip: a guide star appears in front of the hand (its top point at the hand). Keep
    // the grip and trace it in one stroke, point to point (the next point pulses; traced lines light up). Back at
    // the top: a disc of light with a pentagram rises in front of you for a few seconds. Desk: hold N: the guide
    // appears in the middle of the screen; trace it with the mouse pointer. No star can be drawn while the barrier
    // stands nor through its cooldown after it fades.
    // While it stands:
    //  - field slimes in front are held off at the barrier (and stung when they leap at it);
    //  - any hunt foe's blow or charm that still reaches the player is stopped, from every side (TryBlock):
    //    the team's TrailWalker asks the job through IJobWard (MageModule) before it applies the hit;
    //  - the guardian's strikes count as guarded: the team's MageModule reports this barrier through
    //    IJobDefense (TrailWalker reads that when the mage job is active).
    public sealed class MageShield : MonoBehaviour
    {
        [Tooltip("Seconds the barrier stands.")]
        [Min(.5f)] public float duration = 6f;
        [Min(0)] public float cooldown = 8f;
        [Tooltip("The guide star: width (m), and how near the hand must pass each point (m).")]
        public float guideSize = .5f, hitRadius = .08f;
        [Tooltip("Headset guide: distance in front of the eyes and height below them (m).")]
        public float guideDistance = .5f, guideDrop = .05f;
        [Tooltip("Barrier brightness once it has risen (0..1): low enough to see through.")]
        [Range(0, 1)] public float opacity = .12f;
        [Tooltip("Barrier: distance in front of the eyes, height below them, and diameter (m).")]
        public float distance = .8f, drop = .2f, size = 1.5f;
        [Tooltip("Slimes in front closer than this to the eyes (on the ground, m) are held back to it.")]
        [Min(.5f)] public float holdOff = 2.4f;
        [Tooltip("While it stands, foes' blows and charms are stopped from up to this many degrees off the front (180 = from every side, 90 = the front half).")]
        [Range(0, 180)] public float guardArc = 180f;
        [Tooltip("Damage to a slime that leaps at the barrier.")]
        public int sting = 4;
        public Color ward = new Color32(101, 236, 212, 255);    // TrailHud Aqua
        public Color arcane = new Color32(150, 120, 255, 255);
        [Tooltip("Log the drawing's measures and the barrier's steps to the Console.")]
        public bool log = true;
        [Tooltip("Test aid (desk): tick in Play to raise the barrier at once, as if a star were drawn. It unticks itself.")]
        public bool raiseNow;

        public static MageShield Current { get; private set; }
        public bool Up => Time.unscaledTime < upUntil;
        public bool Drawing => drawing;
        public float CooldownLeft => Mathf.Max(0, readyAt - Time.unscaledTime);
        // A star can be drawn: the barrier is down and its cooldown (counted from when it fades) is over.
        public bool Ready => !Up && Time.unscaledTime >= readyAt;
        // For the team's guard check: a strike that lands within this long after the barrier rose is perfect.
        public bool Perfect => Up && Time.unscaledTime - raisedAt < .3f;
        // While it stands, every strike counts as newly guarded (TrailWalker compares this with its last impact).
        public float GuardClock => Up ? Time.unscaledTime : raisedAt;
        public event Action<bool> Changed;

        Transform body, eye, hand;
        StaffCaster staff;
        bool headset;
        InputAction grip, gripValue;
        float letGo;   // how long the grip has been released while drawing (short slips are ignored)
        // The guide: a star facing the eyes, its top point where the grip was squeezed. The hand traces it point
        // by point (either way round): top, a lower point, the opposite upper point, ... back to the top.
        GameObject guideRoot;
        Pose guidePose;
        readonly Vector3[] tips = new Vector3[5];        // in the guide's plane (x, y)
        readonly LineRenderer[] edges = new LineRenderer[5], marks = new LineRenderer[5];
        Material guideMat, guideBackMat;
        Transform guideBack;
        int[] route;          // the tips in drawing order, once the first stroke shows which way round
        int reached;          // how many of the route's tips the hand has passed (the top counts as the first)
        static readonly int[] Forward = { 0, 2, 4, 1, 3, 0 }, Backward = { 0, 3, 1, 4, 2, 0 };
        static readonly int[,] EdgeTips = { { 0, 2 }, { 2, 4 }, { 4, 1 }, { 1, 3 }, { 3, 0 } };
        Func<bool> blocked;
        Action<string> sound;
        Action<float, float> buzzLeft, buzzRight;

        bool drawing, wasUp, refused;
        readonly List<Vector3> path = new List<Vector3>();
        LineRenderer ink;
        Material inkMat;

        GameObject barrier;
        Transform disc, inner;
        Material discMat, innerMat, shadeMat, rippleMat;
        LineRenderer ripple;
        float upUntil, readyAt, raisedAt, rippleAt = -9, scan;
        readonly List<FieldSlime> foes = new List<FieldSlime>();
        readonly Dictionary<FieldSlime, float> stung = new Dictionary<FieldSlime, float>();
        readonly List<FieldSlime> stingLater = new List<FieldSlime>();

        public void Setup(Transform body, Transform eye, Transform leftHand, bool headset, Func<bool> blocked,
            Action<string> sound, Action<float, float> buzzLeft, Action<float, float> buzzRight, StaffCaster staff = null)
        {
            this.staff = staff;
            this.body = body; this.eye = eye; hand = leftHand; this.headset = headset && leftHand;
            this.blocked = blocked; this.sound = sound; this.buzzLeft = buzzLeft; this.buzzRight = buzzRight;
            Current = this;
            if (this.headset && grip == null)
            {
                // The left grip: the team uses it only to take its sword or potion when the hand is at one.
                const string device = "<XRController>{LeftHand}/";
                grip = new InputAction("Mage barrier", InputActionType.Button, device + "gripPressed");
                grip.AddBinding(device + "grip");
                grip.Enable();
                // The grip's travel too, so a light squeeze is enough.
                gripValue = new InputAction("Mage barrier squeeze", InputActionType.Value, device + "grip", expectedControlType: "Axis");
                gripValue.Enable();
            }
            if (!ink) Build();
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
            if (grip != null) { grip.Disable(); grip.Dispose(); }
            if (gripValue != null) { gripValue.Disable(); gripValue.Dispose(); }
            if (guideRoot) Destroy(guideRoot);
            if (guideMat) Destroy(guideMat);
            if (guideBackMat) Destroy(guideBackMat);
            if (ink) Destroy(ink.gameObject);
            if (barrier) Destroy(barrier);
            foreach (var m in new[] { inkMat, discMat, innerMat, shadeMat, rippleMat }) if (m) Destroy(m);
        }

        void OnDisable() { StopDrawing(false); Lower(); }

        void Update()
        {
            if (!body || !eye) return;
            if (stingLater.Count > 0)
            {
                foreach (var s in stingLater) if (s && s.Alive) MageHit.Deal(s, sting);
                stingLater.Clear();
            }
            if (raiseNow) { raiseNow = false; TryRaise("the Inspector toggle"); }
            bool can = blocked == null || !blocked();
            Draw(can);
            if (Up) Hold();
            else if (wasUp) Lower();
        }

        void LateUpdate()
        {
            if (Up) Place();
        }

        // ---------- drawing ----------

        void Draw(bool can)
        {
            bool squeezed;
            if (headset) squeezed = grip != null && (grip.IsPressed() || (gripValue != null && gripValue.ReadValue<float>() > .3f));
            else { var k = Keyboard.current; squeezed = k != null && Application.isFocused && (k.nKey.isPressed || k.digit2Key.isPressed || k.numpad2Key.isPressed); }   // N, or 2 (skill 2 of 3)
            bool held = can && squeezed;
            // While the barrier stands and through its cooldown the guide does not open: one short buzz per squeeze.
            if (!squeezed) refused = false;
            if (held && !drawing && !Ready)
            {
                if (!refused)
                {
                    refused = true;
                    Log(Up ? "already up: no drawing until it fades and cools down"
                           : "cooling down (" + CooldownLeft.ToString("0.0") + " s): no drawing yet");
                    buzzLeft?.Invoke(.15f, .03f);
                }
                return;
            }
            if (held && !drawing)
            {
                drawing = true; path.Clear(); letGo = 0;
                ShowGuide();
                ink.positionCount = 0; ink.enabled = true;
                // Drawing with the left hand moves the body, and the staff with it: no bolts meanwhile.
                if (staff) { staff.detectSwing = false; staff.ResetSwing(); }
                buzzLeft?.Invoke(.2f, .03f);
                Log("guide shown: trace the star from its top point");
            }
            if (!drawing) return;
            if (!can) { StopDrawing(false); return; }
            // A slip of the grip shorter than .2 s does not end the drawing.
            if (!held) { if ((letGo += Time.unscaledDeltaTime) > .2f) StopDrawing(true); return; }
            letGo = 0;
            var p = Pen();
            if (path.Count == 0 || (p - path[path.Count - 1]).sqrMagnitude > .008f * .008f)
            {
                if (path.Count < 600) path.Add(p);
                ink.positionCount = path.Count;
                ink.SetPosition(path.Count - 1, p);
            }
            Trace(p);
            if (drawing) DrawGuide();
        }

        // The pen: the left hand in the headset; at the desk, where the mouse pointer meets the guide's plane.
        Vector3 Pen()
        {
            if (headset) return hand.position;
            var cam = eye.GetComponent<Camera>();
            var m = Mouse.current;
            if (!cam || m == null) return guidePose.position;
            var ray = cam.ScreenPointToRay(m.position.ReadValue());
            var plane = new Plane(guidePose.rotation * Vector3.forward, guidePose.position);
            return plane.Raycast(ray, out float t) ? ray.GetPoint(t) : guidePose.position;
        }

        // The hand reaching the next point of the star.
        void Trace(Vector3 at)
        {
            var local = Quaternion.Inverse(guidePose.rotation) * (at - guidePose.position);
            if (Mathf.Abs(local.z) > .3f) return;   // too far in front of or behind the guide
            var flat = new Vector2(local.x, local.y);
            bool Near(int tip) => (flat - (Vector2)tips[tip]).sqrMagnitude < hitRadius * hitRadius;
            if (route == null)
            {
                if (Near(Forward[1])) route = Forward;
                else if (Near(Backward[1])) route = Backward;
                else return;
                reached = 2;
            }
            else if (reached < route.Length && Near(route[reached])) reached++;
            else return;
            buzzLeft?.Invoke(.3f + .08f * reached, .04f);
            if (reached >= route.Length)
            {
                Log("star traced");
                StopDrawing(true);
            }
        }

        void StopDrawing(bool judge)
        {
            if (!drawing) return;
            drawing = false;
            bool star = route != null && reached >= route.Length;
            int got = route == null ? 1 : reached;
            if (guideRoot) guideRoot.SetActive(false);
            if (staff)
            {
                staff.ResetSwing();
                staff.detectSwing = headset && staff.transform.parent != null;
            }
            // The drawing fades where it was: in the barrier's colour when it worked, red when it did not.
            if (ink) StartCoroutine(FadeInk(ink, ink.startColor, !judge || star ? ward : new Color32(255, 128, 101, 255)));
            if (!judge) return;
            if (star) TryRaise("traced star");
            else
            {
                Log("star not finished: " + (got - 1) + " of 5 strokes (let go of the grip before the end)");
                buzzLeft?.Invoke(.25f, .08f);
            }
        }

        System.Collections.IEnumerator FadeInk(LineRenderer trail, Color start, Color end)
        {
            for (float t = 0; t < .5f; t += Time.unscaledDeltaTime)
            {
                if (drawing) yield break;
                float a = 1 - t / .5f;
                trail.startColor = trail.endColor = new Color(end.r, end.g, end.b, a);
                yield return null;
            }
            trail.enabled = false;
            trail.startColor = start; trail.endColor = ward;
        }

        // The guide star: in the middle of the view, facing the eyes, upright.
        void ShowGuide()
        {
            if (!guideRoot) BuildGuide();
            route = null; reached = 1;
            float r = guideSize * .5f;
            Quaternion rot;
            if (headset)
            {
                // Straight ahead of the eyes (turned only about the vertical), within reach of the left hand.
                var f = Facing;
                rot = Quaternion.LookRotation(f, Vector3.up);
                guidePose = new Pose(eye.position + f * guideDistance + Vector3.down * guideDrop, rot);
            }
            else
            {
                // Desk: square to the view, in the middle of the screen; the mouse pointer is the pen.
                rot = Quaternion.LookRotation(eye.forward, eye.up);
                guidePose = new Pose(eye.position + eye.forward * .8f, rot);
            }
            for (int i = 0; i < 5; i++)
            {
                float a = Mathf.PI / 2 + i * Mathf.PI * 2 / 5;
                tips[i] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * r;
            }
            guideRoot.SetActive(true);
            // The picture: the guide's plane, a hair behind the lines (quads face -Z, toward the eyes).
            guideBack.SetPositionAndRotation(guidePose.position + rot * Vector3.forward * .01f, rot);
            guideBack.localScale = Vector3.one * guideSize * 1.25f;
            guideBackMat.SetColor("_TintColor", new Color(ward.r, ward.g, ward.b, .35f));
            DrawGuide();
        }

        Vector3 Tip(int i) => guidePose.position + guidePose.rotation * tips[i];

        // Lines not yet traced are dim, traced ones bright; the next point to reach pulses.
        void DrawGuide()
        {
            float pulse = .5f + .5f * Mathf.Sin(Time.unscaledTime * 10f);
            for (int e = 0; e < 5; e++)
            {
                int a = EdgeTips[e, 0], b = EdgeTips[e, 1];
                bool done = route != null && Traced(a, b);
                edges[e].SetPosition(0, Tip(a));
                edges[e].SetPosition(1, Tip(b));
                edges[e].widthMultiplier = done ? .03f : .018f;
                var c = done ? Color.Lerp(ward, Color.white, .5f) : new Color(ward.r, ward.g, ward.b, .85f);
                edges[e].startColor = edges[e].endColor = c;
            }
            int next = route == null ? -1 : reached < route.Length ? route[reached] : -1;
            for (int i = 0; i < 5; i++)
            {
                bool isNext = route == null ? (i == Forward[1] || i == Backward[1]) : i == next;
                bool passed = route != null && Passed(i);
                float size = hitRadius * (isNext ? .8f + .35f * pulse : .6f);
                TrialFx.Circle(marks[i], Tip(i), guidePose.rotation * Vector3.forward, size);
                var c = isNext ? Color.Lerp(new Color(1f, .85f, .3f), Color.white, pulse * .6f) : passed || i == 0 ? ward : new Color(ward.r, ward.g, ward.b, .7f);
                marks[i].startColor = marks[i].endColor = c;
                marks[i].widthMultiplier = isNext ? .022f : .014f;
            }
        }

        bool Passed(int tip)
        {
            for (int k = 0; k < reached && k < route.Length; k++) if (route[k] == tip) return true;
            return false;
        }

        bool Traced(int a, int b)
        {
            for (int k = 1; k < reached && k < route.Length; k++)
                if ((route[k - 1] == a && route[k] == b) || (route[k - 1] == b && route[k] == a)) return true;
            return false;
        }

        void BuildGuide()
        {
            guideRoot = new GameObject("Mage barrier guide");
            // Plain sprite lines (the material of the meteor's ring, which shows in the headset), drawn over the
            // world so the guide is never hidden behind the hand or the ground.
            guideMat = new Material(Shader.Find("Sprites/Default"));
            guideMat.renderQueue = 3500;
            // A faint picture of the star behind the lines.
            guideBackMat = BlinkFx.Additive(StarTexture);
            guideBack = BlinkFx.Quad("Picture", guideRoot.transform, guideBackMat).transform;
            for (int i = 0; i < 5; i++)
            {
                edges[i] = GuideLine("Line " + i, 2, false);
                marks[i] = GuideLine("Point " + i, 24, true);
            }
            guideRoot.SetActive(false);
        }

        LineRenderer GuideLine(string name, int points, bool loop)
        {
            var lr = new GameObject(name).AddComponent<LineRenderer>();
            lr.transform.SetParent(guideRoot.transform, false);
            lr.sharedMaterial = guideMat;
            lr.useWorldSpace = true; lr.positionCount = points; lr.loop = loop;
            lr.numCapVertices = 3;
            lr.shadowCastingMode = ShadowCastingMode.Off; lr.receiveShadows = false;
            return lr;
        }

        // ---------- the barrier ----------


        void TryRaise(string how)
        {
            if (Up) { upUntil = Time.unscaledTime + duration; Log("renewed by " + how); return; }
            if (Time.unscaledTime < readyAt)
            {
                Log("cooling down (" + CooldownLeft.ToString("0.0") + " s), " + how);
                buzzLeft?.Invoke(.15f, .03f);
                return;
            }
            raisedAt = Time.unscaledTime;
            upUntil = raisedAt + duration;
            wasUp = true;
            barrier.SetActive(true);
            Place();
            Log("raised by " + how);
            sound?.Invoke("Guard");
            buzzLeft?.Invoke(.6f, .1f); buzzRight?.Invoke(.3f, .06f);
            Changed?.Invoke(true);
        }

        void Lower()
        {
            if (!wasUp) return;
            wasUp = false;
            upUntil = 0;
            readyAt = Time.unscaledTime + cooldown;
            if (barrier) barrier.SetActive(false);
            stung.Clear();
            Log("faded");
            sound?.Invoke("Pop");
            Changed?.Invoke(false);
        }

        Vector3 Facing
        {
            get
            {
                var f = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
                return f.sqrMagnitude > 1e-4f ? f.normalized : body.forward;
            }
        }

        // In front of the eyes, turned with the head (only about the vertical), standing upright.
        void Place()
        {
            var f = Facing;
            float age = Time.unscaledTime - raisedAt, left = upUntil - Time.unscaledTime;
            float grow = Mathf.SmoothStep(0, 1, Mathf.Clamp01(age / .22f));
            float flare = 1 + .25f * Mathf.Clamp01(1 - age / .3f);
            barrier.transform.SetPositionAndRotation(eye.position + f * distance + Vector3.down * drop, Quaternion.LookRotation(f));
            disc.localScale = Vector3.one * size * grow;
            disc.localRotation = Quaternion.Euler(0, 0, age * 18f);
            inner.localRotation = Quaternion.Euler(0, 0, -age * 50f);
            // Bright as it rises, steady, flickering in its last second.
            float a = left < 1f ? (.55f + .45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 22f))) * Mathf.Clamp01(left / .25f) : 1f;
            // A bright flash as it rises, then it settles faint so the view stays clear.
            float settle = Mathf.Lerp(.5f, opacity, Mathf.SmoothStep(0, 1, Mathf.Clamp01((age - .15f) / .3f)));
            Tint(discMat, ward, .85f * a * flare * settle);
            Tint(innerMat, arcane, .4f * a * settle);
            // No dark underlay: nothing darkens the view behind the barrier.
            shadeMat.SetColor("_TintColor", new Color(.03f, .12f, .14f, 0f));
            float r = Time.unscaledTime - rippleAt;
            ripple.enabled = r < .35f;
            if (ripple.enabled)
            {
                TrialFx.Circle(ripple, barrier.transform.position - f * .01f, -f, size * (.2f + .35f * r / .35f));
                ripple.startColor = ripple.endColor = new Color(1, 1, 1, 1 - r / .35f);
            }
        }

        // A hunt foe's blow or charm reaching the player, asked through MageModule.Wards before the team applies
        // it: stopped while the barrier stands, from any side within guardArc (all round by default: the golems
        // circle the player and strike from behind). Holding the slimes off is not enough on its own: the quarry
        // golems reach 3.7 m and the succubi charm from afar.
        public bool TryBlock(FieldSlime foe)
        {
            if (!Up || !foe || !eye || !body) return false;
            var off = foe.transform.position - eye.position; off.y = 0;
            float facing = off.sqrMagnitude > 1e-4f ? Vector3.Dot(off.normalized, Facing) : 1f;
            float angle = Mathf.Acos(Mathf.Clamp(facing, -1, 1)) * Mathf.Rad2Deg;
            if (angle > guardArc)
            {
                Log("a " + foe.Kind + " hit landed outside the guard arc (" + angle.ToString("0") + "° off the front)");
                return false;
            }
            rippleAt = Time.unscaledTime;
            // One sound and sting per attack: a slime stung as it leapt (Hold) is not stung again at the impact.
            if (!stung.TryGetValue(foe, out var t) || Time.unscaledTime - t > 1.5f)
            {
                stung[foe] = Time.unscaledTime;
                stingLater.Add(foe);   // dealt next frame, not inside the foe's own update
                sound?.Invoke("Guard");
                buzzLeft?.Invoke(.45f, .06f);
            }
            Log("blocked a " + foe.Kind + (foe.Kind == SlimeKind.Succubus ? " charm" : " blow"));
            return true;
        }

        // Slimes in front are held at the barrier; one that leaps at it is stung (once per leap).
        void Hold()
        {
            if ((scan -= Time.unscaledDeltaTime) <= 0)
            {
                scan = .25f;
                foes.Clear();
                foes.AddRange(FindObjectsByType<FieldSlime>(FindObjectsSortMode.None));
            }
            var f = Facing;
            var centre = new Vector3(eye.position.x, 0, eye.position.z);
            foreach (var s in foes)
            {
                if (!s || !s.Alive) continue;
                var at = s.transform.position;
                var off = new Vector3(at.x, 0, at.z) - centre;
                float d = off.magnitude;
                if (d >= holdOff || d < 1e-3f) continue;
                var dir = off / d;
                if (Vector3.Dot(dir, f) < .25f) continue;   // only what is in front of the barrier
                var to = new Vector3(eye.position.x, at.y, eye.position.z) + dir * holdOff;
                var agent = s.GetComponent<NavMeshAgent>();
                if (agent && agent.enabled && agent.isOnNavMesh) agent.Warp(to);
                else s.transform.position = to;
                if (s.State == SlimeState.Attack && (!stung.TryGetValue(s, out var t) || Time.unscaledTime - t > .8f))
                {
                    stung[s] = Time.unscaledTime;
                    MageHit.Deal(s, sting);
                    rippleAt = Time.unscaledTime;
                    sound?.Invoke("Guard");
                    buzzLeft?.Invoke(.45f, .06f);
                    Log("held off a " + s.Kind + " slime");
                }
            }
        }

        // ---------- visuals ----------

        void Build()
        {
            inkMat = new Material(Shader.Find("Sprites/Default"));
            ink = new GameObject("Mage barrier ink").AddComponent<LineRenderer>();
            ink.sharedMaterial = inkMat;
            ink.useWorldSpace = true; ink.widthMultiplier = .028f;
            ink.numCapVertices = 4; ink.numCornerVertices = 3;
            ink.startColor = new Color(1, 1, 1, .95f); ink.endColor = ward;
            ink.shadowCastingMode = ShadowCastingMode.Off; ink.receiveShadows = false;
            ink.enabled = false;

            barrier = new GameObject("Mage barrier");
            barrier.SetActive(false);
            disc = new GameObject("Disc").transform;
            disc.SetParent(barrier.transform, false);
            discMat = BlinkFx.Additive(StarTexture);
            innerMat = BlinkFx.Additive(BlinkFx.CircleTexture);
            shadeMat = BlinkFx.Blended(StarTexture);
            // Quads face -Z (toward the player, who looks along the barrier's +Z).
            BlinkFx.Quad("Star", disc, discMat);
            var shade = BlinkFx.Quad("Shade", disc, shadeMat).transform;
            shade.localPosition = new Vector3(0, 0, .004f); shade.localScale = Vector3.one * 1.03f;
            inner = BlinkFx.Quad("Inner", barrier.transform, innerMat).transform;
            inner.localScale = Vector3.one * size * .42f;
            inner.localPosition = new Vector3(0, 0, -.006f);
            rippleMat = BlinkFx.Additive(BlinkFx.FlowTexture);
            rippleMat.SetColor("_TintColor", Color.white);
            ripple = new GameObject("Ripple").AddComponent<LineRenderer>();
            ripple.transform.SetParent(barrier.transform, false);
            ripple.sharedMaterial = rippleMat;
            ripple.useWorldSpace = true; ripple.loop = true; ripple.positionCount = 40; ripple.widthMultiplier = .03f;
            ripple.shadowCastingMode = ShadowCastingMode.Off; ripple.receiveShadows = false;
            ripple.enabled = false;
        }

        static void Tint(Material m, Color c, float a) => m.SetColor("_TintColor", new Color(c.r, c.g, c.b, Mathf.Clamp01(a)));

        void Log(string what) { if (log) Debug.Log("[Mage] Barrier: " + what); }

        // A pentagram in a double ring with short marks between the rings, drawn once.
        static Texture2D star;
        static Texture2D StarTexture
        {
            get
            {
                if (star) return star;
                const int n = 512;
                var tip = new Vector2[5];
                for (int i = 0; i < 5; i++)
                {
                    float a = Mathf.PI / 2 + i * Mathf.PI * 2 / 5;
                    tip[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * .8f;
                }
                var px = new Color[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        var p = new Vector2((x + .5f) / n * 2 - 1, (y + .5f) / n * 2 - 1);
                        float r = p.magnitude;
                        if (r > 1) { px[y * n + x] = Color.clear; continue; }
                        float d = Mathf.Min(Mathf.Abs(r - .95f) - .016f, Mathf.Abs(r - .82f) - .01f);
                        float ang = Mathf.Atan2(p.y, p.x);
                        if (r > .84f && r < .93f)
                        {
                            float cell = (ang / (Mathf.PI * 2) + 1) % 1 * 40;
                            float across = (cell - Mathf.Floor(cell) - .5f) * (Mathf.PI * 2 * .885f / 40);
                            d = Mathf.Min(d, Mathf.Max(Mathf.Abs(across) - .005f, Mathf.Abs(r - .885f) - (Mathf.FloorToInt(cell) % 2 == 0 ? .03f : .015f)));
                        }
                        for (int i = 0; i < 5; i++) d = Mathf.Min(d, Segment(p, tip[i], tip[(i + 2) % 5]) - .012f);
                        float line = Mathf.Clamp01(1 - d / .008f);
                        float glow = Mathf.Exp(-Mathf.Max(d, 0) / .04f) * .5f;
                        float fill = .12f * Mathf.Clamp01((.95f - r) / .1f);   // a faint film over the whole disc
                        px[y * n + x] = new Color(1, 1, 1, Mathf.Clamp01(Mathf.Max(line, glow) + fill));
                    }
                star = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Barrier star", wrapMode = TextureWrapMode.Clamp };
                star.SetPixels(px);
                star.Apply(true);
                return star;
            }
        }

        static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }
    }
}
