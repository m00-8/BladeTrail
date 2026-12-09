using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

namespace BladeTrail.Lobby.Mage
{
    // In the game scene, when the chosen class is Mage (MageInGame): gives the player the staff (Resources/LobbyMage/Staff).
    // Headset (the team rig is TrailXR): the staff sits in the right hand the rig tracks ("Right palm", which
    // TrailXR re-parents under its XR origin with a TrackedPoseDriver); the hand model is held in its Grip pose
    // and a flick casts. Desk (TrailDesktop): the same palm, which TrailDesktop poses in front of the camera
    // every frame, holds the staff in the Grip pose and G casts.
    // Holster: bring the right hand over the shoulder behind the head and press the grip (the controller's side
    // button) to put the staff on the back; with the hand empty, the same move draws it again. Desk: B.
    // Blink (StaffBlink): hold the right trigger, point the staff (a straight beam, a magic circle), release. Desk: V.
    // Barrier (MageShield): hold the left grip, draw a star in the air, release. Desk: N.
    // Meteor (MeteorCall): raise the staff over the head ~1 s, point at the ground, strike down. Desk: hold M.
    // Bolts damage the field slimes through their public TakeDamage. No team script or scene is changed.
    public sealed class MageArms : MonoBehaviour
    {
        const string StaffPrefab = "LobbyMage/Staff";
        const float StaffBottom = -.8f, StaffTop = .875f;   // MageStaffForge.Bottom/Top, in the prefab's units

        // Off by default (renamed from holdInFist so scenes holding the old "on" drop it): in the headset the fist-axis hold set the staff square to the forearm and the hand
        // looked bent; the owner chose the controller-axis hold (gripEuler), with the staff in line with the forearm.
        [Tooltip("Hold the staff through the hand model's fist (its finger joints in the Grip pose) rather than by the controller's axes.")]
        public bool fistHold = false;
        [Tooltip("Fist hold: extra lean of the staff, applied in the staff's own frame (its long axis is +Y).")]
        public Vector3 fistTilt = Vector3.zero;
        [Tooltip("Staff rotation in the right palm (the controller's grip pose), used unless fistHold. Its long axis is +Y; (65,0,0) runs it along the forearm, tipped up a little.")]
        public Vector3 gripEuler = new Vector3(65, 0, 0);
        [Tooltip("Desk: where the fist closes, as a fraction of the staff from the bottom.")]
        [Range(0, 1)] public float holdFraction = 1f / 3f;
        [Tooltip("Headset: where the fist closes. High on the shaft, under the head, so the long staff stays easy to aim and flick.")]
        [Range(0, 1)] public float headsetHoldFraction = .62f;
        [Tooltip("Shift of the held point in the palm's space (the team hand model's palm centre ≈ palm origin).")]
        public Vector3 gripOffset = Vector3.zero;
        [Tooltip("Headset: turn of both hand models about their fingers (degrees), so the palms face each other as the hands do around the controllers. 0 = the team's pose (palms down, seen from the back).")]
        [Range(-180, 180)] public float handRoll = 90f;

        StaffCaster staff;
        Transform palm, hand, otherHand;
        FistGrip fist;
        Animation handAnimation;
        RigDriver rig;
        Camera eye;
        bool vr;
        float giveUp = 8f;
        StaffHolster holster;
        MeteorCall meteor;
        StaffBlink blink;
        MageShield shield;
        Grimoire book;
        AudioSource voice;
        readonly Dictionary<string, AudioClip> bank = new Dictionary<string, AudioClip>();

        public StaffCaster Staff => staff;
        public Transform Palm => palm;
        public bool Headset => vr;
        public bool Holstered => holster && holster.Holstered;
        // The rig holds another class's weapon (the sword, the bow). The staff from the camp rack (MageRackLink)
        // is held by the rig too, but it is this staff, so it does not block the spells.
        bool TeamWeapon => rig.Held && !(rig.HeldItem && rig.HeldItem.job == JobId.Mage);

        void Update()
        {
            if (!staff) { TryArm(); return; }
            if (!vr)
            {
                var k = Keyboard.current;
                if (k != null && k.bKey.wasPressedThisFrame) holster.Toggle();
                if (k != null && k.gKey.wasPressedThisFrame && eye && !Holstered && !(meteor && meteor.Busy) && !(blink && blink.Aiming))
                    staff.Fire(eye.transform.forward);
            }
            if (!Holstered) KeepGrip();
        }

        // Re-applied each frame so the pose fields can be tuned live in the Inspector.
        void LateUpdate()
        {
            if (staff && vr) TurnHands();
            if (staff && !Holstered) Place();
        }

        void TurnHands()
        {
            if (hand) hand.localRotation = PalmsIn(false, handRoll);
            if (otherHand) otherHand.localRotation = PalmsIn(true, handRoll);
        }

        // The team hand models sit on the controller palm down (-Y), fingers along +Z (TrailWalker, identity
        // rotation), so with the controllers held up the player sees the backs of the hands. Turned about the
        // fingers by roll, the palms face each other (right palm to -X, left to +X), thumbs up.
        public static Quaternion PalmsIn(bool left, float roll) => Quaternion.Euler(0, 0, left ? roll : -roll);

        void TryArm()
        {
            rig = FindFirstObjectByType<RigDriver>();
            eye = Camera.main;
            var go = GameObject.Find("Right palm");
            palm = go ? go.transform : null;
            if (!rig || !palm || !eye)
            {
                if ((giveUp -= Time.unscaledDeltaTime) <= 0)
                {
                    Debug.LogWarning("[Mage] The team rig or the player's right palm was not found.");
                    enabled = false;
                }
                return;
            }
            var prefab = Resources.Load<GameObject>(StaffPrefab);
            if (!prefab) { Debug.LogWarning("[Mage] Staff prefab missing: Tools > Blade Trail > Mage > Build Mage Staff Prefab."); enabled = false; return; }

            staff = Instantiate(prefab).GetComponent<StaffCaster>();
            staff.name = "Mage staff";
            staff.head = eye.transform;
            voice = eye.gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false; voice.spatialBlend = 0;
            foreach (var c in Resources.LoadAll<AudioClip>("TrailSounds")) bank[c.name] = c;
            staff.sound = (key, where) => { if (bank.TryGetValue(key, out var clip)) voice.PlayOneShot(clip, .6f); };
            staff.buzz = (gain, seconds) => { if (rig) rig.Buzz(false, gain, seconds); };

            // The team picks the mode once, in TrailWalker.Start: TrailXR tracks the palms, TrailDesktop poses
            // them in front of the camera. Follow its choice and check that the palm really is tracked.
            bool teamHeadset = rig is TrailXR;
            bool tracked = palm.GetComponent<TrackedPoseDriver>();
            vr = teamHeadset && tracked;
            if (XrRunning() && !vr)
                Debug.LogWarning("[Mage] The headset is on but the team rig is " + rig.GetType().Name +
                                 " (right palm tracked: " + tracked + "), so the staff stays on the desk view.");

            // Both modes hold the staff in the right palm: TrailXR tracks it with the controller, TrailDesktop
            // poses it in front of the camera every frame (TrailDesktop.Pose), so the hand and staff stay together.
            staff.transform.SetParent(palm, false);
            staff.detectSwing = vr;
            hand = palm.Find("Hand_R");
            handAnimation = hand ? hand.GetComponentInChildren<Animation>(true) : null;
            fist = FistGrip.Of(hand);
            if (hand && fist == null) Debug.LogWarning("[Mage] The hand model has no finger bones; the staff uses the controller-based hold.");
            if (!hand) Debug.LogWarning("[Mage] Hand_R not found under the right palm; the hand will not close on the staff.");
            if (vr)
            {
                var leftPalm = GameObject.Find("Left palm");
                otherHand = leftPalm ? leftPalm.transform.Find("Hand_L") : null;
                TurnHands();
            }
            Place();
            KeepGrip();
            holster = gameObject.AddComponent<StaffHolster>();
            holster.Setup(staff, palm, eye.transform, hand ? hand.gameObject : null, vr, false, Place,
                () => (rig.Held && !rig.LeftHeld) || rig.PotionHeld,
                key => { if (bank.TryGetValue(key, out var clip)) voice.PlayOneShot(clip, .55f); });
            // Meteor: hold the left trigger and point the left hand at the spot, raise the staff and strike down.
            // Desk: M. Not while either hand holds the team sword (its trigger is the sword's then).
            meteor = gameObject.AddComponent<MeteorCall>();
            meteor.Setup(staff, rig.transform, eye.transform, vr,
                () => Holstered || TeamWeapon || rig.PotionHeld || ValleyWalk.Finished || (blink && blink.Aiming) || (shield && shield.Drawing),
                key => { if (bank.TryGetValue(key, out var clip)) voice.PlayOneShot(clip, .7f); },
                LeftPalm());   // the free left hand picks the spot
            // Blink: hold the right trigger and point the staff: a straight beam and a magic circle on the ground;
            // release to jump there. Desk: V. The rig's transform carries the player (TrailXR is on the XR origin,
            // TrailDesktop on the desk body); ground moves go through the team's walk check, run twice so TrailXR's
            // own check of the jump lands on the same spot.
            blink = gameObject.AddComponent<StaffBlink>();
            blink.Setup(staff, rig.transform, eye.transform, vr, false,
                (start, delta) => { var end = ValleyWalk.Move(start, delta); return ValleyWalk.Move(start, end - start); },
                () => Holstered || (TeamWeapon && !rig.LeftHeld) || rig.PotionHeld || ValleyWalk.Finished || (meteor && meteor.Busy),
                key => { if (bank.TryGetValue(key, out var clip)) voice.PlayOneShot(clip, .6f); });
            // Barrier: hold the left grip and draw a star in the air; release to raise it. Desk: N. It works with
            // the staff on the back too (it is the free hand's spell), but not while the left hand holds something
            // or the meteor is being aimed with it.
            // Grimoire: in the right breast of the robe, drawn with the left hand (hold the grip at the chest).
            // Desk: X. Made before the barrier: the left grip at the chest takes the book, elsewhere draws a star.
            book = gameObject.AddComponent<Grimoire>();
            book.Setup(rig.transform, eye.transform, LeftPalm(), vr,
                () => (rig.Held && rig.LeftHeld) || rig.PotionHeld || ValleyWalk.Finished || (shield && shield.Drawing),
                key => { if (bank.TryGetValue(key, out var clip)) voice.PlayOneShot(clip, .6f); },
                (gain, seconds) => { if (rig) rig.Buzz(true, gain, seconds); });
            shield = gameObject.AddComponent<MageShield>();
            shield.Setup(rig.transform, eye.transform, LeftPalm(), vr,
                () => (rig.Held && rig.LeftHeld) || rig.PotionHeld || ValleyWalk.Finished || (meteor && meteor.Busy)
                      || (book && (book.Held || book.HandAtChest)),
                key => { if (bank.TryGetValue(key, out var clip)) voice.PlayOneShot(clip, .7f); },
                (gain, seconds) => { if (rig) rig.Buzz(true, gain, seconds); },
                (gain, seconds) => { if (rig) rig.Buzz(false, gain, seconds); }, staff);
            Debug.Log("[Mage] Staff given: " + (vr ? "right controller (" + (palm.parent ? palm.parent.name + "/" : "") + palm.name + ")" : "desk hand (TrailDesktop right palm)") +
                      ", team rig " + rig.GetType().Name + ", XR running " + XrRunning());
        }

        // Whether a headset is running (Link/desktop or a standalone Quest build), for the warning above.
        static bool XrRunning()
        {
            if (UnityEngine.XR.XRSettings.isDeviceActive) return true;
            if (Application.platform == RuntimePlatform.Android && UnityEngine.XR.XRSettings.enabled) return true;
            var general = UnityEngine.XR.Management.XRGeneralSettings.Instance;
            return general && general.Manager && general.Manager.activeLoader;
        }

        static Transform LeftPalm()
        {
            var go = GameObject.Find("Left palm");
            return go ? go.transform : null;
        }

        void Place() => HoldInHand(staff.transform, palm, fistHold ? fist : null, gripEuler, fistTilt,
            vr ? headsetHoldFraction : holdFraction, gripOffset);

        // Through the fist of the hand model when there is one, else by the controller's axes (Hold).
        public static void HoldInHand(Transform staff, Transform palm, FistGrip fist, Vector3 euler, Vector3 tilt,
            float holdFraction, Vector3 offset)
        {
            if (fist != null) fist.Hold(staff, palm, StaffBottom, StaffTop, holdFraction, tilt, offset);
            else Hold(staff, euler, holdFraction, offset);
        }

        // Poses a staff parented to a palm (the controller's grip pose, or TrailDesktop's stand-in for it): the
        // point holdFraction up the staff sits at offset, the staff turned by euler. The team hand model's fingers
        // point along the palm's +Z (TrailArtBuilder.Calibrate) and the team sword lies along +Z, so euler (65,0,0)
        // runs the staff along the forearm, tipped up; a small X angle aims it back at the body.
        public static void Hold(Transform staff, Vector3 euler, float holdFraction, Vector3 offset)
        {
            var rotation = Quaternion.Euler(euler);
            var held = new Vector3(0, Mathf.Lerp(StaffBottom, StaffTop, holdFraction), 0);
            staff.localRotation = rotation;
            staff.localPosition = offset - rotation * held;
        }

        // TrailWalker sets the right hand to Grip only while it holds the sword or a potion and back to Open
        // after. Re-apply Grip only when it is not playing, so the clip is never restarted while it holds.
        void KeepGrip()
        {
            if (!hand) return;
            if (handAnimation && handAnimation.IsPlaying("Grip")) return;
            TrailArt.Play(hand.gameObject, "Grip");
        }
    }
}
