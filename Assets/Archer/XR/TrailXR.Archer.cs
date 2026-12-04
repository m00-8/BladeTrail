using UnityEngine;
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

        void MakeString(CampBow bow)
        {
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
            nock.selectFilters.Add(new XRSelectFilterDelegate((hand, _) =>
                Held && Bow && hand is XRDirectInteractor && !ReferenceEquals(hand, gripOwner)));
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
