using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BladeTrail
{
    // The bowstring as an XRI interactable.
    public sealed partial class TrailXR
    {
        XRSimpleInteractable nock;
        Transform stringHand;
        CampBow campBow;

        // A skill is shot from the bow in the hand, as on the desktop: the string comes back by itself
        // and is let go, and the skill leaves at that moment. Nothing moves the view.
        const float CastDraw = 0.2f;
        float castAt = -1;
        public override float SkillCast(int skill)
        {
            if (!Held || !Bow || !campBow || Pulling) return 0;
            castAt = Time.time;
            Buzz(!LeftHeld, 0.18f, CastDraw);
            return CastDraw;
        }

        void CastStep()
        {
            if (castAt < 0) return;
            // The player's own draw comes first; a bow put away is let down.
            if (Pulling) { castAt = -1; return; }
            float since = Time.time - castAt;
            if (!Held || !Bow || since >= CastDraw) { castAt = -1; campBow.Relax(); return; }
            float drawn = Mathf.SmoothStep(0, 1, since / CastDraw);
            Vector3 rest = campBow.transform.TransformPoint(0, campBow.shelf, 0);
            campBow.Pull(rest - campBow.transform.forward * (campBow.braceHeight + campBow.fullDraw * drawn));
        }

        // The bow stands in the hand the way the controller points, as it does while the string is
        // drawn: its arrow along the controller's aim, upright with it, not along the handle, which
        // laid it down. A controller reports where it is held, the grip, whose forward runs along the
        // handle, and where it points, the aim. The turn between the two is fixed for a controller,
        // so it is read from each hand while it is tracked; until then the bow follows the grip.
        InputAction[] gripTurn, aimTurn;
        readonly Quaternion[] aimInGrip = { Quaternion.identity, Quaternion.identity };

        static InputAction Turn(string name, string path)
        {
            var action = new InputAction(name, InputActionType.Value, path, expectedControlType: "Quaternion");
            action.Enable();
            return action;
        }

        void ReadAim()
        {
            gripTurn = new[] { Turn("Left grip", L + "deviceRotation"), Turn("Right grip", R + "deviceRotation") };
            aimTurn = new[] { Turn("Left aim", L + "pointerRotation"), Turn("Right aim", R + "pointerRotation") };
        }

        void MeasureAim()
        {
            if (gripTurn == null) return;
            for (int i = 0; i < 2; i++)
            {
                Quaternion grip = gripTurn[i].ReadValue<Quaternion>(), aim = aimTurn[i].ReadValue<Quaternion>();
                // An untracked controller reports nothing, or the same for both.
                if (Unit(grip) && Unit(aim) && Quaternion.Angle(grip, aim) > 1f)
                    aimInGrip[i] = Quaternion.Inverse(grip) * aim;
            }
            AimBow();
        }

        static bool Unit(Quaternion q)
        {
            float m = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
            return m > 0.5f && m < 1.5f;
        }

        // The grab keeps the bow's grip on the hand's attach point and turns it with that point every
        // frame, so the point turns in the hand that holds the bow; for anything else it lies straight.
        void AimBow()
        {
            bool bow = Held && Bow, sword = Held && !Bow;
            Grip(leftInteractor, bow && LeftHeld ? aimInGrip[0] : sword && LeftHeld ? SwordInPalm(true) : Quaternion.identity);
            Grip(rightInteractor, bow && !LeftHeld ? aimInGrip[1] : sword && !LeftHeld ? SwordInPalm(false) : Quaternion.identity);
        }

        static void Grip(XRDirectInteractor hand, Quaternion turn)
        {
            if (hand && hand.attachTransform) hand.attachTransform.localRotation = turn;
        }

        public override Quaternion BowInPalm(bool left) { return aimInGrip[left ? 0 : 1]; }

        void ForgetAim()
        {
            if (gripTurn == null) return;
            foreach (var action in gripTurn) action.Dispose();
            foreach (var action in aimTurn) action.Dispose();
        }

        // The other hand closing on the bow takes the grip, and the bow moves over to it, when it is
        // nearer the grip than the string and within a hand's breadth of it; otherwise it takes the string.
        bool OnGrip(IXRInteractor hand)
        {
            if (!campBow || hand == null) return false;
            Vector3 at = hand.transform.position;
            float grip = (at - campBow.transform.position).sqrMagnitude;
            float home = (at - campBow.transform.TransformPoint(campBow.NockRest)).sqrMagnitude;
            return grip < 0.13f * 0.13f && grip < home;
        }

        void MakeString(CampBow bow)
        {
            campBow = bow;
            // The free hand takes the string with its grip. Letting go looses the arrow.
            var go = Child("Bow • String nock", bow.transform, false);
            go.layer = bow.gameObject.layer;
            go.transform.localPosition = bow.NockRest;
            var touch = go.AddComponent<SphereCollider>();
            touch.radius = 0.085f;
            touch.isTrigger = true;
            nock = go.AddComponent<XRSimpleInteractable>();
            nock.interactionManager = manager;
            nock.interactionLayers = StringMask;
            nock.selectMode = InteractableSelectMode.Single;
            nock.colliders.Add(touch);
            // A hand already on the string keeps it, wherever the draw takes it.
            nock.selectFilters.Add(new XRSelectFilterDelegate((hand, _) =>
                Held && Bow && hand is XRDirectInteractor && !ReferenceEquals(hand, gripOwner) &&
                ((Pulling && stringHand == hand.transform) || !OnGrip(hand))));
            nock.selectEntered.AddListener(e =>
            {
                stringHand = e.interactorObject.transform;
                PullPoint = stringHand.position;
                Pulling = true;
                Buzz(!LeftHeld, 0.3f, 0.04f);
            });
            nock.selectExited.AddListener(e =>
            {
                // A cancelled grip lets the string down without a shot.
                if (e.isCanceled) CancelInput();
                Pulling = false; stringHand = null;
            });
            go.SetActive(true);
        }
    }
}
