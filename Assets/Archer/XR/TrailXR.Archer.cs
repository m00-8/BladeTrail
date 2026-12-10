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
        // and is let go, and the skill leaves at that moment. Nothing moves the view. The storm and the
        // rain are snatched back and held while the arrow on the string is filled with the skill; the
        // piercing shot is drawn and held a breath on the aim; the ultimate is drawn slowly, the bow hand
        // trembling harder as it comes back.
        // The same draws as on the desktop (TrailDesktop.Archer.cs).
        const float CastDraw = 0.85f, CastPull = 0.55f, StormDraw = 1.6f, RainDraw = 2f, Snatch = 0.22f, UltimateDraw = 2.6f;
        float castAt = -1, castDraw = CastDraw, castPull = CastDraw;
        public override float SkillCast(int skill)
        {
            if (!Held || !Bow || !campBow || Pulling) return 0;
            castAt = Time.time;
            castDraw = skill == 3 ? UltimateDraw : skill == 1 ? StormDraw : skill == 2 ? RainDraw : CastDraw;
            castPull = skill == 1 || skill == 2 ? Mathf.Min(castDraw, Snatch) : skill == 0 ? CastPull : castDraw;
            Buzz(!LeftHeld, skill == 3 ? 0.45f : 0.18f, castDraw);
            if (skill == 3) Buzz(LeftHeld, 0.3f, castDraw);
            return castDraw;
        }

        void CastStep()
        {
            if (castAt < 0) return;
            // The player's own draw comes first; a bow put away is let down.
            if (Pulling) { castAt = -1; return; }
            float since = Time.time - castAt;
            if (!Held || !Bow || since >= castDraw) { castAt = -1; campBow.Relax(); return; }
            float drawn = Mathf.SmoothStep(0, 1, since / castPull);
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
            bool bow = Held && Bow, sword = Held && HeldItem.job == JobId.Swordsman;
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

        // Every arrow comes from the quiver on the back. The hand that does not hold the bow reaches
        // over the shoulder and closes its grip there to take one; still gripping, it brings the arrow
        // to the string, where it nocks and the same hand draws. Opening the grip before that puts the
        // arrow back. A hand that takes the string without an arrow does not draw.
        const float NockReach = 0.09f;

        // The empty hand that may take an arrow: the bow is in the other one and the string is free.
        bool Reaching(XRDirectInteractor hand, int side)
        {
            return Held && Bow && campBow && !ReferenceEquals(gripOwner, hand) && !hand.hasSelection && !Pulling && ArrowHand != side;
        }

        void DrawArrow(int side)
        {
            if (!ArrowsLeft) { QuiverEmpty = true; Buzz(side == 0, 0.08f, 0.02f); return; }
            ArrowHand = side;
            Buzz(side == 0, 0.35f, 0.05f);
        }

        bool HoldsArrow(IXRInteractor hand)
        {
            return ArrowHand >= 0 && ReferenceEquals(hand, ArrowHand == 0 ? leftInteractor : rightInteractor);
        }

        void NockStep()
        {
            if (!campBow) return;
            Vector3 home = campBow.transform.TransformPoint(campBow.NockRest);
            for (int i = 0; i < 2; i++)
            {
                var hand = i == 0 ? leftInteractor : rightInteractor;
                if (!hand) continue;
                bool atString = Held && Bow && !ReferenceEquals(gripOwner, hand) && (hand.transform.position - home).sqrMagnitude < NockReach * NockReach;
                if (ArrowHand != i)
                {
                    // An empty grip on the string: say where the arrows are.
                    if (atString && !Pulling && hand.selectInput.ReadWasPerformedThisFrame()) NoArrow = true;
                    continue;
                }
                // The bow put away or changing hands, or the grip let go: the arrow goes back.
                if (!Held || !Bow || ReferenceEquals(gripOwner, hand) || !hand.selectInput.ReadIsPerformed()) { ArrowHand = -1; continue; }
                if (!Pulling && !waitForNeutral && atString && nock && nock.isActiveAndEnabled && !hand.hasSelection)
                    manager.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)nock);
            }
        }

        void MakeString(CampBow bow)
        {
            campBow = bow;
            // The free hand brings an arrow to the string and draws with the same grip. Letting go looses it.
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
            // A hand already on the string keeps it, wherever the draw takes it. Only a hand with an
            // arrow takes it up.
            nock.selectFilters.Add(new XRSelectFilterDelegate((hand, _) =>
                Held && Bow && hand is XRDirectInteractor && !ReferenceEquals(hand, gripOwner) &&
                !FlaskInHand(ReferenceEquals(hand,leftInteractor)) && !waitForNeutral &&
                ((Pulling && stringHand == hand.transform) || (!OnGrip(hand) && HoldsArrow(hand)))));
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
