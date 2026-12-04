using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BladeTrail
{
    // A hand that keeps a weapon once it has taken it: the grip need not stay squeezed.
    // Everything else it touches (the potion, the bowstring) still follows the grip.
    public sealed class StickyHand : XRDirectInteractor
    {
        // What stays in the hand after the grip opens.
        public System.Func<IXRSelectInteractable, bool> Keeps;
        // What may be put down again by holding grip and trigger together.
        public System.Func<IXRSelectInteractable, bool> PutsDown;
        public const float HoldToPutDown = 1f;
        float both;
        bool letGo;

        bool Has(System.Func<IXRSelectInteractable, bool> test)
        {
            if (test == null || !hasSelection) return false;
            var held = interactablesSelected;
            for (int i = 0; i < held.Count; i++) if (test(held[i])) return true;
            return false;
        }

        public override bool isSelectActive => Has(Keeps) ? !letGo : base.isSelectActive;

        public override void ProcessInteractor(XRInteractionUpdateOrder.UpdatePhase updatePhase)
        {
            base.ProcessInteractor(updatePhase);
            if (updatePhase != XRInteractionUpdateOrder.UpdatePhase.Dynamic) return;
            if (!Has(Keeps)) { both = 0; letGo = false; return; }
            if (Has(PutsDown) && selectInput.ReadIsPerformed() && activateInput.ReadIsPerformed())
            {
                both += Time.unscaledDeltaTime;
                if (both >= HoldToPutDown) letGo = true;
            }
            else both = 0;
        }
    }
}
