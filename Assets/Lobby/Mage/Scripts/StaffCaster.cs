using System;
using UnityEngine;

namespace BladeTrail.Lobby.Mage
{
    // Staff basic attack, "휘둘러 쏘기": flick the staff forward like snapping a whip. Only the crystal's motion
    // toward where the player faces counts, measured in the player's tracking space (so walking and snap turns
    // are not swings): when that forward speed rises past flickSpeed, the crystal has travelled minTravel
    // forward, and it then snaps to a stop (drops below releaseRatio of its peak), a bolt leaves the crystal
    // along the aim line and is helped onto a target inside assistAngle.
    // The aim line (headset): a thin line from the crystal where the hand points (aimSource: the controller's
    // aim pose, like the Quest's own rays; the staff itself sits tilted up in the grip) shows where the bolt goes, brighter
    // and ending on the foe it will be helped onto. While the crystal moves fast (the wind-up and the flick) the
    // line holds still, so the bolt goes where the line pointed before the flick, not where the wrist ends it.
    // Sideways, backward and small shakes never cast. No button: the swing is the cast. With castOnSwing off
    // (the mage in the headset: MageArms fires on a tap of the trigger instead) the swing casts nothing and the
    // aim line simply follows the hand.
    [DisallowMultipleComponent]
    public sealed class StaffCaster : MonoBehaviour
    {
        [Header("Parts")]
        [Tooltip("The crystal at the head of the staff: bolts leave from here and its speed is the swing.")]
        public Transform tip;
        [Tooltip("The player's head (camera): casts must go forward of it.")]
        public Transform head;
        [Tooltip("Read the swing every frame (headset). Off on the desk, where Cast is called from the mouse.")]
        public bool detectSwing = true;
        [Tooltip("A flick casts the bolt. Off: only Fire casts (the owner's button); the aim line still shows and follows the hand.")]
        public bool castOnSwing = true;

        [Tooltip("The player's tracking space the swing is measured in. Empty: the head's parent (the rig's Camera Offset).")]
        public Transform space;

        [Header("Swing")]
        // Replaces fireSpeed (3 m/s in any direction), so saved scenes and prefabs take the new value.
        [Tooltip("Forward speed of the crystal (m/s, toward where the player faces) that arms a cast.")]
        [Min(.5f)] public float flickSpeed = 2.4f;
        [Tooltip("How far the crystal must move forward in one flick (m). Small shakes never get this far.")]
        [Min(0)] public float minTravel = .2f;
        [Tooltip("How far the flick may stray from straight ahead (degrees, up/down included). Sideways and backward shakes do not cast.")]
        [Range(10, 90)] public float maxFlickAngle = 55f;
        [Range(.2f, .9f)] public float releaseRatio = .55f;
        [Tooltip("Seconds between bolts.")]
        [Min(0)] public float cooldown = 1.5f;

        [Header("Aim line (headset)")]
        [Tooltip("Headset: a thin line from the crystal shows where a flick sends the bolt.")]
        public bool aimLine = true;
        [Tooltip("The line's length when it meets nothing (m).")]
        [Min(1)] public float aimLineLength = 12f;
        [Tooltip("Crystal speed (m/s) above which the line holds still: the flick fires where it pointed before.")]
        [Min(.1f)] public float holdAimSpeed = .7f;
        // Set by the owner each frame: the line may show (the staff in hand, no other spell using it).
        [NonSerialized] public bool showAim = true;
        // Set by the owner: where the staff hand points (the headset: the controller's aim pose). Empty: the staff's
        // own axis, which the grip tilts up from where the hand points.
        [NonSerialized] public Func<Vector3> aimSource;

        [Header("Bolt")]
        public float boltSpeed = 22f, boltRange = 32f;
        public int damage = 10;
        [Range(0, 30)] public float assistAngle = 12f;
        public Color core = new Color(.86f, 1f, .98f);
        public Color glow = new Color32(124, 104, 226, 255);

        public Action<float, float> buzz;    // amplitude, seconds
        public Action<string, Vector3> sound;
        public event Action<MageBolt> Cast;

        Vector3 last; bool hasLast; Transform lastFrame;
        float speed, peak, armedFor, cool, travel;
        bool spoiled;   // a long fast sweep: wait for the staff to slow down before arming again
        Vector3 restAxis; bool hasRest;   // the aim: the staff's direction, held still while the crystal moves fast
        TrialFx aimFx; LineRenderer aimRenderer; Collider aimTarget; float lookAimAt;
        Material crystal; Color crystalBase; float flare, spell;

        // A spell being charged (0..1, e.g. the meteor): the crystal glows hot while it builds.
        public void SetCharge(float amount) => spell = Mathf.Clamp01(amount);

        public float Speed => speed;
        public bool Armed => peak > 0;

        void Start()
        {
            // The staff is one mesh; its crystal is the submesh with the MageCrystal material.
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                var shared = r.sharedMaterials;
                for (int i = 0; i < shared.Length; i++)
                    if (shared[i] && shared[i].name.StartsWith("MageCrystal"))
                    {
                        var mats = r.materials;   // instances, owned by this renderer
                        crystal = mats[i];
                        crystalBase = crystal.HasProperty("_EmissionColor") ? crystal.GetColor("_EmissionColor") : Color.black;
                    }
            }
        }

        void Update()
        {
            if (detectSwing && tip) Sample(tip.position, Time.deltaTime);
            else { cool -= Time.deltaTime; hasRest = false; }   // not sampled (the blink aims): Aim follows the hand live
            flare = Mathf.MoveTowards(flare, 0, Time.deltaTime * 4f);
            DrawAim();
        }

        void OnDisable() { if (aimFx) aimFx.gameObject.SetActive(false); }
        void OnDestroy() { if (aimFx) Destroy(aimFx.gameObject); }

        // Where a flick would send the bolt now.
        public Vector3 Aim => hasRest ? restAxis : Pointing;

        Vector3 Pointing
        {
            get
            {
                var d = aimSource != null ? aimSource() : transform.up;
                return d.sqrMagnitude > 1e-6f ? d.normalized : transform.up;
            }
        }

        // The aim line: to the foe the bolt would be helped onto, else to what it meets, else aimLineLength.
        void DrawAim()
        {
            bool show = aimLine && showAim && detectSwing && tip;
            if (!show) { if (aimFx && aimFx.gameObject.activeSelf) aimFx.gameObject.SetActive(false); return; }
            if (!aimFx) { aimFx = TrialFx.Create("Staff aim line"); aimRenderer = aimFx.Line("Line", .006f, glow); }
            if (!aimFx.gameObject.activeSelf) aimFx.gameObject.SetActive(true);
            var from = tip.position;
            var dir = Aim;
            if (Time.unscaledTime >= lookAimAt) { aimTarget = Assist(from, dir); lookAimAt = Time.unscaledTime + .1f; }
            bool on = aimTarget && aimTarget.enabled && aimTarget.gameObject.activeInHierarchy;
            Vector3 end;
            if (on) end = aimTarget.bounds.center;
            else if (Physics.Raycast(from, dir, out var hit, aimLineLength, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                     && !hit.transform.IsChildOf(transform))
                end = hit.point;
            else end = from + dir * aimLineLength;
            aimRenderer.SetPosition(0, from);
            aimRenderer.SetPosition(1, end);
            aimRenderer.widthMultiplier = on ? .011f : .006f;
            aimRenderer.startColor = new Color(core.r, core.g, core.b, on ? .9f : .55f);
            aimRenderer.endColor = new Color(glow.r, glow.g, glow.b, on ? .95f : 0f);
        }

        Transform Frame() => space ? space : head ? head.parent : null;

        // Where the player faces, level. Looking straight down, the top of the head points ahead instead.
        Vector3 Ahead()
        {
            if (!head) return Vector3.forward;
            var f = head.forward; f.y = 0;
            if (f.sqrMagnitude < .01f) { f = head.up; f.y = 0; }
            return f.sqrMagnitude < 1e-6f ? Vector3.forward : f.normalized;
        }

        void Disarm() { peak = 0; armedFor = 0; travel = 0; }

        // Forget the swing so far: after the staff jumps (drawn from the back), its first move is not a flick.
        public void ResetSwing()
        {
            hasLast = false; speed = peak = armedFor = 0; spoiled = false; hasRest = false;
        }

        // One frame of the crystal's path. Returns the bolt when this frame fired one.
        public MageBolt Sample(Vector3 position, float dt)
        {
            if (dt <= 0) return null;
            cool -= dt;
            // Measure in the tracking space, so the rig moving or turning does not move the crystal.
            var frame = Frame();
            var local = frame ? frame.InverseTransformPoint(position) : position;
            if (!hasLast || frame != lastFrame) { last = local; hasLast = true; lastFrame = frame; return null; }
            var step = local - last;
            last = local;
            if (frame) step = frame.TransformVector(step);   // back to world directions, without the rig's motion
            var velocity = step / dt;
            if (velocity.sqrMagnitude > 30f * 30f) { Disarm(); speed = 0; return null; }   // a tracking jump
            // The aim follows the staff (smoothed) while the crystal is nearly still and holds while it moves fast.
            if (!hasRest) { restAxis = Pointing; hasRest = true; }
            else if (!castOnSwing || (velocity.magnitude < holdAimSpeed && peak <= 0))
                restAxis = Vector3.Slerp(restAxis, Pointing, 1 - Mathf.Exp(-25f * dt)).normalized;

            // Only the part of the motion toward where the player faces, and only when the motion is mostly that way.
            float ahead = Vector3.Dot(velocity, Ahead());
            bool forward = ahead > 0 && ahead >= Mathf.Cos(maxFlickAngle * Mathf.Deg2Rad) * velocity.magnitude;
            float drive = forward ? ahead : 0;
            speed = Mathf.Lerp(speed, drive, .6f);

            if (spoiled)
            {
                if (speed < flickSpeed * .5f) spoiled = false;
                return null;
            }
            // Forward travel of this push, from when the crystal starts moving ahead.
            if (drive > .5f) travel += drive * dt;
            else if (peak <= 0) travel = 0;

            if (speed >= flickSpeed)
            {
                armedFor += dt;
                if (speed > peak) peak = speed;
                if (armedFor > .45f) { Disarm(); spoiled = true; }   // a long sweep, not a flick
                return null;
            }
            if (peak > 0 && speed < peak * releaseRatio)
            {
                bool far = travel >= minTravel;
                Disarm();
                if (!far || cool > 0 || !castOnSwing) return null;
                return Fire(Aim);
            }
            if (peak <= 0) armedFor = 0;
            return null;
        }

        // Fires along a direction (the desk calls this with the mouse ray). Null when it would go backward.
        public MageBolt Fire(Vector3 aim)
        {
            if (cool > 0) return null;   // still recovering from the last bolt (the desk's key comes straight here)
            if (head)
            {
                var forward = head.forward; forward.y = 0; forward.Normalize();
                var flat = aim; flat.y = 0;
                if (flat.sqrMagnitude > 1e-4f && Vector3.Dot(flat.normalized, forward) < -.1f) return null;   // behind the player
            }
            if (aim.y < -.5f) { aim.y = -.5f; aim.Normalize(); }   // an over-swing into the floor still flies
            var from = tip ? tip.position : transform.position;
            var target = Assist(from, aim);
            if (target) aim = Vector3.Slerp(aim, (target.bounds.center - from).normalized, .6f);
            var bolt = MageBolt.Spawn(from, aim, boltSpeed, boltRange, damage, target, core, glow);
            cool = cooldown;
            flare = 1;
            buzz?.Invoke(.55f, .06f);
            sound?.Invoke("MageBolt", from);   // Resources/LobbyMage/Sounds/MageBolt.wav
            Cast?.Invoke(bolt);
            return bolt;
        }

        // The nearest-to-aim target inside assistAngle: lab dummies and live field slimes.
        Collider Assist(Vector3 from, Vector3 aim)
        {
            Collider best = null; float bestAngle = assistAngle;
            void Consider(Collider c)
            {
                if (!c || !c.enabled || !c.gameObject.activeInHierarchy) return;
                var to = c.bounds.center - from;
                if (to.magnitude > boltRange) return;
                float a = Vector3.Angle(aim, to);
                if (a < bestAngle) { bestAngle = a; best = c; }
            }
            foreach (var t in MageTarget.All) if (t) Consider(t.GetComponent<Collider>());
            foreach (var s in FindObjectsByType<FieldSlime>(FindObjectsSortMode.None)) if (s.Alive) Consider(s.GetComponent<Collider>());
            return best;
        }

        // The crystal brightens as the swing builds and flashes on the cast (needs an emissive material).
        void LateUpdate()
        {
            if (!crystal || !crystal.HasProperty("_EmissionColor")) return;
            float charge = Mathf.Clamp01(speed / flickSpeed);
            var hot = new Color(1f, .45f, .16f) * (spell * (2f + .8f * Mathf.Sin(Time.time * 14f)));
            crystal.SetColor("_EmissionColor", crystalBase + glow * (.6f * charge + 2.5f * flare) + hot);
        }
    }
}
