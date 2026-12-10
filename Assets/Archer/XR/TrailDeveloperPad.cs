#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.InputSystem;

namespace BladeTrail
{
    // The developer's run for a headset player, who has no key 7: on the class choice, with both hands
    // empty, both grips (the middle fingers) squeezed together and held turn it on, and the same again
    // turns it off. It asks the rig exactly what key 7 asks on the desktop, so everything after that is
    // the shared code. It stands apart from the rig's own file and makes itself, so nothing else needs
    // to know about it.
    public sealed class TrailDeveloperPad : MonoBehaviour
    {
        const float Hold = 1.2f;
        const string L = "<XRController>{LeftHand}/", R = "<XRController>{RightHand}/";
        InputAction left, right;
        TrailXR rig;
        float held; bool spent;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Make()
        {
            var pad = new GameObject("Developer pad") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(pad);
            pad.AddComponent<TrailDeveloperPad>();
        }

        void OnEnable()
        {
            left = new InputAction("Developer left grip", InputActionType.Button, L + "gripPressed");
            right = new InputAction("Developer right grip", InputActionType.Button, R + "gripPressed");
            left.Enable(); right.Enable();
        }

        void OnDisable()
        {
            left?.Dispose(); right?.Dispose();
            left = right = null;
        }

        void Update()
        {
            if (!rig) { rig = FindAnyObjectByType<TrailXR>(); held = 0; if (!rig) return; }
            bool both = left.IsPressed() && right.IsPressed();
            if (!both) { held = 0; spent = false; return; }
            // Only before a class is taken, and never with a weapon or a flask in the hand: a grip
            // squeezed there is a grab.
            if (spent || !rig.Choosing || rig.Held || rig.PotionHeld || rig.ManaHeld) { held = 0; return; }
            float before = held;
            held += Time.unscaledDeltaTime;
            // A light tick at the halfway point tells the hands the hold is being counted.
            if (before < Hold * .5f && held >= Hold * .5f) { rig.Buzz(true, .15f, .03f); rig.Buzz(false, .15f, .03f); }
            if (held < Hold) return;
            spent = true; held = 0;
            rig.DeveloperRequest = true;
            rig.Buzz(true, .55f, .14f); rig.Buzz(false, .55f, .14f);
        }
    }
}
#endif
