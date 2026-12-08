using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BladeTrail.Lobby.Mage
{
    // The staff's back holster, used by the game scene (MageArms).
    // Headset: bring the staff hand over the shoulder behind the head (a light buzz says it is there) and press
    // the controller's side (grip) button: the staff goes on the back; with the hand empty, the same move draws
    // it. Desk: the owner calls Toggle (key B).
    public sealed class StaffHolster : MonoBehaviour
    {
        [Tooltip("The hand counts as behind the shoulder when, in the head's yaw frame, it is this far behind the eyes (m)...")]
        public float backBehind = .03f;
        [Tooltip("...no lower than this below the eyes (m)...")]
        public float backBelow = .4f;
        [Tooltip("...and no further to the side than this (m).")]
        public float backSide = .5f;
        [Tooltip("Where the holstered staff hangs, in the head's yaw frame from the eyes (m).")]
        public Vector3 backPosition = new Vector3(.02f, -.5f, -.2f);
        [Tooltip("Its lean: the crystal over the right shoulder.")]
        public Vector3 backEuler = new Vector3(-10, 0, -32);

        StaffCaster staff;
        Transform palm, eye;
        GameObject hand;
        bool headset, holstered, inZone;
        InputAction grip;
        Action placeInHand;
        Func<bool> handBusy;
        Action<string> sound;

        public bool Holstered => holstered;
        public bool HandInZone => inZone;
        public event Action<bool> Changed;

        // palm: the tracked hand the staff is held in. placeInHand poses the staff once it is parented there.
        // handBusy: true while something else (the team sword or a potion) closes that hand.
        public void Setup(StaffCaster staff, Transform palm, Transform eye, GameObject hand, bool headset, bool leftHand,
            Action placeInHand, Func<bool> handBusy, Action<string> sound)
        {
            this.staff = staff; this.palm = palm; this.eye = eye; this.hand = hand; this.headset = headset;
            this.placeInHand = placeInHand; this.handBusy = handBusy; this.sound = sound;
            if (headset)
            {
                string device = leftHand ? "<XRController>{LeftHand}/" : "<XRController>{RightHand}/";
                // The same OpenXR grip paths the team rig binds for grabbing.
                grip = new InputAction("Mage holster", InputActionType.Button, device + "gripPressed");
                grip.AddBinding(device + "grip");
                grip.Enable();
            }
        }

        void OnDestroy()
        {
            if (grip != null) { grip.Disable(); grip.Dispose(); }
        }

        void Update()
        {
            if (!staff || !headset) return;
            bool zone = HandBehindShoulder();
            if (zone && !inZone) staff.buzz?.Invoke(.25f, .04f);   // a light tap: the hand is at the holster
            inZone = zone;
            if (zone && grip != null && grip.WasPressedThisFrame()) Toggle();
        }

        void LateUpdate()
        {
            if (staff && holstered) PlaceOnBack();
        }

        public void Toggle() => SetHolstered(!holstered);

        public void SetHolstered(bool value)
        {
            if (!staff || holstered == value) return;
            holstered = value;
            var t = staff.transform;
            if (holstered)
            {
                t.SetParent(null, true);
                staff.detectSwing = false;
                PlaceOnBack();
                if (hand && (handBusy == null || !handBusy())) TrailArt.Play(hand, "Open");
                sound?.Invoke("Pop");
            }
            else
            {
                t.SetParent(palm, false);
                placeInHand?.Invoke();
                staff.ResetSwing();   // the jump from the back is not a flick
                staff.detectSwing = headset;
                if (hand) TrailArt.Play(hand, "Grip");
                sound?.Invoke("Select");
            }
            staff.buzz?.Invoke(.6f, .08f);
            Changed?.Invoke(holstered);
        }

        // Head yaw frame: the eyes, turned only about the vertical, so the back follows where the player faces.
        Quaternion Facing
        {
            get
            {
                var f = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
                return f.sqrMagnitude < 1e-4f ? Quaternion.identity : Quaternion.LookRotation(f.normalized);
            }
        }

        public Vector3 HandInHeadFrame => Quaternion.Inverse(Facing) * (palm.position - eye.position);

        bool HandBehindShoulder()
        {
            var local = HandInHeadFrame;
            return local.z < -backBehind && local.y > -backBelow && Mathf.Abs(local.x) < backSide;
        }

        void PlaceOnBack()
        {
            var facing = Facing;
            staff.transform.SetPositionAndRotation(eye.position + facing * backPosition, facing * Quaternion.Euler(backEuler));
        }
    }
}
