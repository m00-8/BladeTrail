using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BladeTrail.Lobby.Mage
{
    // The mage's meteor, used by the game scene (MageArms).
    // Headset with a free hand (pointer): hold that hand's trigger and point it: a ray from the hand marks the spot
    // on the ground. Keep holding, raise the staff over the head and strike it down: the meteors fall on the spot.
    // Releasing the trigger cancels. Headset without one: raise the staff straight up over the head and hold it (the crystal flares, "Charge" sounds, a
    // buzz says it is ready). Then point the staff at the ground: a fiery ring follows where it points. Strike
    // the staff down: count meteors fall one after another inside the ring (the aim is the last one before the
    // strike) and burst (MeteorShower), hurting everything around. Desk: hold M and look at the spot; release
    // to call them.
    public sealed class MeteorCall : MonoBehaviour
    {
        [Tooltip("Seconds the staff must stay raised to charge.")]
        [Min(.05f)] public float chargeTime = .3f;
        [Tooltip("Raised: the staff's long axis at least this far up (1 = straight up, .6 ≈ 37° from vertical).")]
        [Range(0, 1)] public float raisedUp = .6f;
        [Tooltip("Raised: the crystal at least this far above the eyes (m).")]
        public float raisedAbove = .1f;
        [Tooltip("Seconds a charge waits for the strike before it fades.")]
        [Min(.5f)] public float chargedFor = 4f;
        [Tooltip("Farthest aim, on the ground from the head (m).")]
        [Min(2)] public float range = 16f;
        [Tooltip("Downward speed of the crystal that counts as the strike (m/s).")]
        [Min(.5f)] public float strikeSpeed = 1.8f;
        [Tooltip("Where the meteor falls when the staff does not point at the ground: this far ahead (m).")]
        [Min(1)] public float defaultDistance = 7f;
        [Tooltip("Log the meteor's steps to the Console.")]
        public bool log = true;
        [Tooltip("Seconds each meteor takes from the sky to the ground.")]
        [Min(.2f)] public float fallTime = 1.1f;
        [Tooltip("The aimed circle (m): the meteors land inside it.")]
        [Min(.5f)] public float radius = 3.5f;
        [Tooltip("Meteors per cast, falling one after another.")]
        [Range(1, 8)] public int count = 4;
        [Tooltip("Seconds between one meteor and the next.")]
        [Min(0)] public float interval = .35f;
        [Tooltip("Blast radius of each meteor (m).")]
        [Min(.5f)] public float blastRadius = 2.2f;
        [Tooltip("Damage of each meteor at its centre; it falls to half at the edge of its blast.")]
        public int damage = 40;
        [Min(0)] public float cooldown = 10f;
        public Color fire = new Color(1f, .45f, .16f);
        public Color heat = new Color(1f, .88f, .55f);

        enum Phase { Idle, Aiming, Raising, Charged }

        StaffCaster staff;
        Transform body, eye, pointer;
        bool headset;
        InputAction aimButton;
        Func<bool> blocked;
        Action<string> sound;

        Phase phase;
        float phaseTime, readyAt, tick;
        Vector3 lastTip;
        bool hasTip, aimValid;
        Vector3 aim;
        TrialFx fx;
        LineRenderer ring, beam, hint;
        [Tooltip("Left-hand aim: turn of the pointing ray about the hand's sideways axis (degrees, + = lower).")]
        public float pointerTilt = 0f;
        [Tooltip("Seconds a fixed spot waits for the staff strike before it fades.")]
        [Min(1)] public float lockTime = 8f;
        bool locked;
        float lockedFor;

        public bool Busy => phase != Phase.Idle;
        // The staff raised or charged to strike (not only a spot aimed or fixed).
        public bool Striking => phase == Phase.Raising || phase == Phase.Charged;
        public float CooldownLeft => Mathf.Max(0, readyAt - Time.unscaledTime);
        public event Action<Vector3> Called;

        // pointer: the free hand (the left controller) that picks the spot while charged; null = aim with the staff.
        public void Setup(StaffCaster staff, Transform body, Transform eye, bool headset, Func<bool> blocked, Action<string> sound,
            Transform pointer = null, bool pointerIsLeft = true)
        {
            this.staff = staff; this.body = body; this.eye = eye; this.headset = headset; this.pointer = headset ? pointer : null;
            if (this.pointer && aimButton == null)
            {
                // The free hand's trigger: the team binds it only to the sword's activate while that hand holds the
                // sword (the owner blocks the meteor then). Same OpenXR paths as TrailXR.BindButton.
                string device = pointerIsLeft ? "<XRController>{LeftHand}/" : "<XRController>{RightHand}/";
                aimButton = new InputAction("Meteor aim", InputActionType.Button, device + "triggerPressed");
                aimButton.AddBinding(device + "trigger");
                aimButton.Enable();
            }
            this.blocked = blocked; this.sound = sound;
            if (!fx)
            {
                fx = TrialFx.Create("Meteor aim");
                ring = fx.Line("Meteor ring", .03f, fire, 40, true);
                beam = fx.Line("Meteor beam", .01f, fire, 2);
                hint = fx.Line("Meteor pointer", .006f, fire, 2);
                ring.enabled = beam.enabled = hint.enabled = false;
            }
            MeteorFx.Warm();   // the meteor's textures, materials and sounds now, not as it is cast
        }

        void OnDestroy()
        {
            if (fx) Destroy(fx.gameObject);
            if (aimButton != null) { aimButton.Disable(); aimButton.Dispose(); }
        }
        void OnDisable() => SetPhase(Phase.Idle);

        Vector3 Tip => staff.tip ? staff.tip.position : staff.transform.position;

        void Update()
        {
            if (!staff || !body || !eye) return;
            float dt = Time.deltaTime;
            if (dt <= 0) return;
#if UNITY_EDITOR
            // Editor test: O drops the meteors 8 m ahead of the view, with no gesture and no cooldown.
            // (Not N: N is the barrier at the desk.)
            var keys = Keyboard.current;
            if (keys != null && keys.oKey.wasPressedThisFrame)
            {
                var flat = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
                if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
                var spot = new Vector3(eye.position.x, body.position.y, eye.position.z) + flat.normalized * 8f;
                Log("editor test (O) at " + spot.ToString("F1"));
                MeteorShower.Spawn(spot, eye.position, count, interval, radius, blastRadius, fallTime, damage, fire, heat, staff.buzz);
            }
#endif
            bool can = (blocked == null || !blocked()) && Time.unscaledTime >= readyAt;
            if (!can && phase != Phase.Idle) { Log("cancelled (staff on the back, hand busy or another spell)"); SetPhase(Phase.Idle); return; }
            if (headset && pointer) Pointed(dt, can);
            else if (headset) Headset(dt, can);
            else Desk(can);
        }

        void Headset(float dt, bool can)
        {
            var tip = Tip;
            var velocity = hasTip ? (tip - lastTip) / dt : Vector3.zero;
            lastTip = tip; hasTip = true;
            phaseTime += dt;
            switch (phase)
            {
                case Phase.Idle:
                    if (can && Raised()) { SetPhase(Phase.Raising); Log("charging"); }
                    break;
                case Phase.Raising:
                    staff.SetCharge(Mathf.Clamp01(phaseTime / chargeTime));
                    // Light ticks, faster as it fills, so the charge can be felt without seeing the crystal.
                    if ((tick -= dt) <= 0) { staff.buzz?.Invoke(.1f + .2f * phaseTime / chargeTime, .02f); tick = Mathf.Lerp(.22f, .08f, phaseTime / chargeTime); }
                    if (!Raised()) { Log("charge broken: staff lowered after " + phaseTime.ToString("0.00") + " s"); SetPhase(Phase.Idle); }
                    else if (phaseTime >= chargeTime)
                    {
                        SetPhase(Phase.Charged);
                        Log(pointer ? "charged: point the left hand at the spot and strike the staff down" : "charged: point at the ground and strike down");
                        sound?.Invoke("Charge");
                        staff.buzz?.Invoke(.7f, .12f);
                    }
                    break;
                case Phase.Charged:
                    staff.SetCharge(1);
                    // The aim follows the staff only while the crystal is steady, so the strike keeps the spot
                    // the player chose instead of sliding toward their feet.
                    // Aim: the free hand points at the spot (it stays still while the staff strikes), else the staff
                    // while its crystal is steady.
                    if (pointer) UpdateAim(pointer.position, pointer.rotation * Quaternion.Euler(pointerTilt, 0, 0) * Vector3.forward);
                    else if (velocity.y > -1f) UpdateAim(tip, staff.transform.up);
                    // A strike: the crystal coming down fast, the staff no longer upright. One motion from over
                    // the head to the ground works too: the aim is then the default spot ahead.
                    if (velocity.y < -strikeSpeed && staff.transform.up.y < .75f)
                    {
                        if (!aimValid && !pointer) UpdateAim(tip, staff.transform.up);
                        if (aimValid) Cast();
                    }
                    else if (phaseTime > chargedFor) { Log("charge faded (no strike in " + chargedFor + " s)"); SetPhase(Phase.Idle); staff.buzz?.Invoke(.15f, .04f); }
                    break;
            }
        }

        // Free hand aims while its trigger is held; the staff raised then struck down casts.
        void Pointed(float dt, bool can)
        {
            var tip = Tip;
            var velocity = hasTip ? (tip - lastTip) / dt : Vector3.zero;
            lastTip = tip; hasTip = true;
            phaseTime += dt;
            bool held = aimButton != null && aimButton.IsPressed();
            bool pressed = aimButton != null && aimButton.WasPressedThisFrame();
            if (phase == Phase.Idle)
            {
                if (can && held) { locked = false; SetPhase(Phase.Aiming); Log("aiming with the free hand: release the trigger to fix the spot"); staff.buzz?.Invoke(.15f, .03f); }
                else return;
            }
            // Trigger held: the spot follows the hand. Released: the spot is fixed where it was. Pressed again: aim anew.
            if (locked && pressed) { locked = false; lockedFor = 0; Log("aiming again"); }
            if (!locked)
            {
                UpdateAim(pointer.position, pointer.rotation * Quaternion.Euler(pointerTilt, 0, 0) * Vector3.forward);
                if (!held)
                {
                    if (!aimValid) { Log("aim released with no spot, cancelled"); SetPhase(Phase.Idle); return; }
                    locked = true; lockedFor = 0;
                    Log("spot fixed at " + aim.ToString("F1") + ": raise the staff and strike down");
                    sound?.Invoke("Select");
                    staff.buzz?.Invoke(.35f, .05f);
                }
            }
            if (locked)
            {
                DrawLocked();
                if ((lockedFor += dt) > lockTime) { Log("fixed spot expired (" + lockTime + " s)"); SetPhase(Phase.Idle); return; }
            }
            switch (phase)
            {
                case Phase.Aiming:
                    if (Raised()) SetPhase(Phase.Raising);
                    break;
                case Phase.Raising:
                    staff.SetCharge(Mathf.Clamp01(phaseTime / chargeTime));
                    if (!Raised()) SetPhase(Phase.Aiming);
                    else if (phaseTime >= chargeTime)
                    {
                        SetPhase(Phase.Charged);
                        Log("staff raised: strike down");
                        sound?.Invoke("Charge");
                        staff.buzz?.Invoke(.6f, .1f);
                    }
                    break;
                case Phase.Charged:
                    staff.SetCharge(1);
                    if (velocity.y < -strikeSpeed && staff.transform.up.y < .75f && aimValid) Cast();
                    else if (phaseTime > chargedFor) { Log("no strike in " + chargedFor + " s; raise the staff again"); SetPhase(Phase.Aiming); }
                    break;
            }
        }

        void Desk(bool can)
        {
            var k = Keyboard.current;
            bool held = can && k != null && Application.isFocused && (k.mKey.isPressed || k.digit1Key.isPressed || k.numpad1Key.isPressed);   // M, or 1 (skill 1 of 3, like the team's skill keys)
            if (held && phase == Phase.Idle) { SetPhase(Phase.Charged); sound?.Invoke("Charge"); }
            if (phase == Phase.Charged)
            {
                staff.SetCharge(1);
                UpdateAim(eye.position, eye.forward);
                if (!held)
                {
                    if (aimValid) Cast(); else SetPhase(Phase.Idle);
                }
            }
        }

        // Staff held up over the head: its long axis near vertical, the crystal well above the eyes, and the
        // hand in front of the head's back plane (so the reach for the back holster does not charge it).
        bool Raised()
        {
            if (staff.transform.parent == null) return false;
            var up = staff.transform.up;
            if (up.y < raisedUp) return false;
            if (Tip.y < eye.position.y + raisedAbove) return false;
            var f = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
            var hand = staff.transform.parent.position - eye.position;
            return f.sqrMagnitude < 1e-4f || Vector3.Dot(hand, f.normalized) > -.08f;
        }

        void UpdateAim(Vector3 from, Vector3 dir)
        {
            float floor = body.position.y;
            aimValid = false;
            Vector3 point;
            var head = new Vector3(eye.position.x, floor, eye.position.z);
            if (dir.y < -.05f && Physics.Raycast(from, dir, out var hit, range + 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(body) && !hit.transform.IsChildOf(staff.transform))
                point = new Vector3(hit.point.x, floor, hit.point.z);
            else if (dir.y < -.05f)
                point = from + dir * ((floor - from.y) / dir.y);
            else
            {
                // Pointing level or up (or still over the head): the default spot ahead, along the staff's
                // heading, or the view's when the staff is upright.
                var flatDir = Vector3.ProjectOnPlane(dir, Vector3.up);
                if (flatDir.sqrMagnitude < .09f) flatDir = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
                if (flatDir.sqrMagnitude < 1e-4f) { ring.enabled = beam.enabled = hint.enabled = false; return; }
                point = head + flatDir.normalized * defaultDistance;
            }
            // Never on the caster's own feet.
            var away = point - head; away.y = 0;
            if (away.magnitude < radius + .5f)
                point = head + (away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized) * (radius + .5f);
            var flat = Vector3.ClampMagnitude(point - head, range);
            aim = head + flat;
            aimValid = true;
            float pulse = 1 + .05f * Mathf.Sin(Time.unscaledTime * 10f);
            ring.enabled = beam.enabled = true;
            TrialFx.Circle(ring, aim + Vector3.up * .05f, Vector3.up, radius * pulse);
            beam.SetPosition(0, aim + Vector3.up * .05f);
            beam.SetPosition(1, aim + Vector3.up * 6f);
            ring.startColor = ring.endColor = fire;
            beam.startColor = new Color(fire.r, fire.g, fire.b, .7f);
            beam.endColor = new Color(fire.r, fire.g, fire.b, 0);
            hint.enabled = pointer;
            if (pointer)
            {
                hint.SetPosition(0, pointer.position);
                hint.SetPosition(1, aim + Vector3.up * .05f);
                hint.startColor = new Color(fire.r, fire.g, fire.b, .8f);
                hint.endColor = new Color(fire.r, fire.g, fire.b, .2f);
            }
        }

        // The fixed spot: the ring turns hot and steady, the hand's ray goes away.
        void DrawLocked()
        {
            ring.enabled = beam.enabled = true;
            hint.enabled = false;
            float pulse = 1 + .03f * Mathf.Sin(Time.unscaledTime * 6f);
            TrialFx.Circle(ring, aim + Vector3.up * .05f, Vector3.up, radius * pulse);
            ring.startColor = ring.endColor = heat;
            beam.SetPosition(0, aim + Vector3.up * .05f);
            beam.SetPosition(1, aim + Vector3.up * 8f);
            beam.startColor = new Color(heat.r, heat.g, heat.b, .9f);
            beam.endColor = new Color(fire.r, fire.g, fire.b, 0);
        }

        void Log(string what) { if (log) Debug.Log("[Mage] Meteor: " + what); }

        void SetPhase(Phase next)
        {
            phase = next; phaseTime = 0; tick = 0;
            if (next == Phase.Idle) locked = false;
            if (staff)
            {
                staff.detectSwing = next == Phase.Idle && headset && staff.transform.parent != null;
                staff.ResetSwing();
                if (next == Phase.Idle) staff.SetCharge(0);
            }
            if (next == Phase.Idle || (next != Phase.Charged && !pointer))
            {
                aimValid = false;
                if (ring) ring.enabled = false;
                if (beam) beam.enabled = false;
                if (hint) hint.enabled = false;
            }
        }

        void Cast()
        {
            var target = aim;
            Log("cast at " + target.ToString("F1"));
            SetPhase(Phase.Idle);
            readyAt = Time.unscaledTime + cooldown;
            sound?.Invoke("Trace");
            staff.buzz?.Invoke(.8f, .1f);
            MeteorShower.Spawn(target, eye.position, count, interval, radius, blastRadius, fallTime, damage, fire, heat, staff.buzz);
            Called?.Invoke(target);
        }
    }
}
