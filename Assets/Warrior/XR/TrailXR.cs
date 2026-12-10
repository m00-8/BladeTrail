using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Management;

namespace BladeTrail
{
    // Dynamic construction keeps scene references independent of package sample assets.
    // Input is sampled before the locomotion providers and the XRI interaction manager.
    [DefaultExecutionOrder(-310)]
    public sealed partial class TrailXR : RigDriver
    {
        const string L = "<XRController>{LeftHand}/";
        const string R = "<XRController>{RightHand}/";
        const int RelicMask = 1, PotionMask = 2, AreaMask = 4, AnchorMask = 8, StringMask = 16, ManaMask = 32, WareMask = 64;
        XRGrabInteractable manaGrab; XRSocketInteractor manaSocket; Transform hip2;

        public override void SetupMana(GameObject vial, Transform slot)
        {
            hip2 = slot;
            UpdateHip();
            manaGrab = MakeGrab(vial, ManaMask);
            manaGrab.selectFilters.Add(new XRSelectFilterDelegate((who,_) =>
                !(who is XRDirectInteractor hand) || HandFreeForFlask(hand,false)));
            manaGrab.selectEntered.AddListener(e =>
            {
                if(!(e.interactorObject is XRDirectInteractor hand))return;
                if(!HandFreeForFlask(hand,false)){manager.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)manaGrab);return;}
                ManaLeft=hand==leftInteractor;ManaHeld=true;
            });
            manaGrab.selectExited.AddListener(_ => ManaHeld = false);
            var pocket = Child("Mana • XR Socket", slot, false);
            var trigger = pocket.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = 0.095f;
            manaSocket = pocket.AddComponent<XRSocketInteractor>();
            manaSocket.interactionManager = manager;
            manaSocket.interactionLayers = ManaMask;
            manaSocket.attachTransform = pocket.transform;
            manaSocket.showInteractableHoverMeshes = false;
            manaSocket.recycleDelayTime = 0.08f;
            pocket.SetActive(true);
            ReturnMana();
        }

        public override void ReturnMana()
        {
            ManaHeld = false;
            if (!ready || !manaGrab || !manaSocket) return;
            if (manaGrab.isSelected) manager.CancelInteractableSelection((IXRSelectInteractable)manaGrab);
            UpdateHip();
            manaGrab.transform.SetPositionAndRotation(hip2.position, hip2.rotation);
            if (manaGrab.isActiveAndEnabled && manaSocket.isActiveAndEnabled)
                manager.SelectEnter((IXRSelectInteractor)manaSocket, (IXRSelectInteractable)manaGrab);
        }
        const int CampPhysicsLayer = 30;
        internal XRHandCalibration handCalibration = new XRHandCalibration();
        public override Quaternion GripCorrection(bool left) => WearsDaggers && WeaponInHand(left)
            ? aimInGrip[left ? 0 : 1] * handCalibration.DaggerTrim(left)
            : handCalibration.Equipment(left);
        readonly TeleportationAnchor[] anchors = new TeleportationAnchor[3];
        XRInteractionManager manager;
        TeleportationProvider teleporter;
        SnapTurnProvider turn;
        // Smooth turning as an alternative to the 30 degree snap. Toggled with the left menu button (or T on a keyboard).
        ContinuousTurnProvider smoothTurn;
        InputAction turnMode;
        const float SmoothTurnSpeed = 90f;
        public bool SmoothTurning { get; private set; }
        XRDirectInteractor leftInteractor, rightInteractor;
        XRGrabInteractable bowGrab;
        const float ReleaseGuard=.45f;
        float releasedAt=-9;
        readonly bool[] behind=new bool[2];
        InputAction stickPress;
        RightStickGesture stickGesture;
        bool HandFreeForFlask(XRDirectInteractor hand,bool healing)
        {
            bool left=hand==leftInteractor;
            return !WeaponInHand(left) && !(Pulling && stringHand==hand.transform) &&
                !(healing ? ManaHeld && ManaLeft==left : PotionHeld && PotionLeft==left);
        }
        XRGrabInteractable potionGrab;
        TrackedPoseDriver leftPose,rightPose;
        bool trackedGrip;
        XRGrabInteractable pairedGrab;
        public override bool Tracks(XRNodeHint node)
        {
            var driver=node==XRNodeHint.Head?headPose:node==XRNodeHint.Left?leftPose:rightPose;
            return driver && (driver.trackingStateInput.action.ReadValue<int>() & 3)==3;
        }
        XRSocketInteractor socket;
        XRRayInteractor pointer;
        TeleportationArea camp;
        HapticImpulsePlayer leftHaptic, rightHaptic;
        Transform head, hip;
        XROrigin origin;
        TrackedPoseDriver headPose;
        XRInputSubsystem trackingSubsystem;
        TrackingOriginModeFlags lastOrigin;
        bool hasTrackedHeight, useEyeOffset;
        float nextSubsystemCheck;
        Material pointerMat;
        LineRenderer rayLine, hoop;
        InputAction leftStick, rightStick, advance, restart, campAim, dashButton;
        InputAction leftTrigger,rightTrigger;
        int destination = -1, directPhysicsMask;
        bool aiming, ready;
        Vector3 previousView;
        // The stick walks; held at its rim, in any direction, it builds up to a run.
        const float WalkSpeed = 2.65f, RunSpeed = 7.2f;
        float run;
        bool observedView;
        float allowedWarpUntil;
        Vector3 warpTarget;
        float restartHeld;
        bool restartNeedsRelease=true;
        // The shops' wares, as XR Simple Interactables: a hand over one raises a Hover event, which shows
        // what it is and ticks the controller; squeezing the grip there raises a Select event, which buys it.
        struct Stall { public object key; public Transform node; public float length, lift; }
        readonly List<Stall> stalls = new List<Stall>();
        int wareLayer;
        InputAction recall;
        // When the right stick was pressed in, -1 when it is out; and whether this press is used up.
        const float UltimateHold = .55f;
        float stickDown = -1; bool stickSpent;
        public override void Offer(object key, Transform node, float length, float lift)
        {
            var stall = new Stall { key = key, node = node, length = length, lift = lift };
            if (ready) MakeWare(stall); else stalls.Add(stall);
        }
        void MakeWare(Stall stall)
        {
            var go = Child("Ware • XR Simple Interactable", stall.node, false);
            go.layer = wareLayer;
            go.transform.localPosition = Vector3.up * stall.lift;
            var shape = go.AddComponent<CapsuleCollider>();
            shape.isTrigger = true; shape.direction = 1;
            shape.radius = 0.13f; shape.height = stall.length + 0.16f;
            var ware = go.AddComponent<XRSimpleInteractable>();
            ware.interactionManager = manager;
            ware.interactionLayers = WareMask;
            ware.selectMode = InteractableSelectMode.Single;
            ware.colliders.Add(shape);
            object key = stall.key;
            ware.hoverEntered.AddListener(e =>
            {
                if (!(e.interactorObject is XRDirectInteractor hand)) return;
                Hovered = key;
                Buzz(hand.handedness == InteractorHandedness.Left, 0.16f, 0.025f);
            });
            ware.hoverExited.AddListener(e =>
            {
                if (ReferenceEquals(Hovered, key) && !ware.isHovered) Hovered = null;
            });
            ware.selectEntered.AddListener(e =>
            {
                if (!(e.interactorObject is XRDirectInteractor hand)) return;
                Taken = key;
                Buzz(hand.handedness == InteractorHandedness.Left, 0.4f, 0.06f);
            });
            go.SetActive(true);
        }

        // A scroll of return, or any other sudden move: an XRI teleport request, so room-scale offsets are kept.
        public override void Place(Vector3 at, float facing)
        {
            if (!ready) return;
            ExpectWarp(at);
            teleporter.QueueTeleportRequest(new TeleportRequest
            {
                destinationPosition = at,
                destinationRotation = Quaternion.Euler(0, facing, 0),
                matchOrientation = MatchOrientation.TargetUpAndForward
            });
            Buzz(true, 0.5f, 0.12f); Buzz(false, 0.5f, 0.12f);
        }

        static GameObject Child(string name, Transform parent, bool active = true)
        {
            var go = new GameObject(name);
            if (!active) go.SetActive(false);
            go.transform.SetParent(parent, false);
            return go;
        }

        static TrackedPoseDriver Track(Transform tracked, Transform offset, string device, bool camera)
        {
            tracked.SetParent(offset, false);
            var driver = tracked.gameObject.AddComponent<TrackedPoseDriver>();
            driver.positionInput = new InputActionProperty(new InputAction("Position", InputActionType.Value,
                device + (camera ? "centerEyePosition" : "devicePosition"), expectedControlType: "Vector3"));
            driver.rotationInput = new InputActionProperty(new InputAction("Rotation", InputActionType.Value,
                device + (camera ? "centerEyeRotation" : "deviceRotation"), expectedControlType: "Quaternion"));
            driver.trackingStateInput = new InputActionProperty(new InputAction("Tracking state", InputActionType.Value,
                device + "trackingState", expectedControlType: "Integer"));
            driver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            return driver;
        }

        void SyncTrackingHeight()
        {
            if (!ready || !isActiveAndEnabled) return;
            if (Time.unscaledTime >= nextSubsystemCheck)
            {
                nextSubsystemCheck = Time.unscaledTime + .5f;
                var loader = XRGeneralSettings.Instance?.Manager?.activeLoader;
                var subsystem = loader?.GetLoadedSubsystem<XRInputSubsystem>();
                if (subsystem != null && subsystem.running && subsystem != trackingSubsystem)
                {
                    trackingSubsystem = subsystem;
                    if (subsystem.GetTrackingOriginMode() != TrackingOriginModeFlags.Floor &&
                        (subsystem.GetSupportedTrackingOriginModes() & TrackingOriginModeFlags.Floor) != 0)
                        subsystem.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
                }
                else if (subsystem == null || !subsystem.running)
                    trackingSubsystem = null;
            }

            if ((headPose.trackingStateInput.action.ReadValue<int>() & (int)InputTrackingState.Position) == 0)
            {
                // Until the first position sample the scene camera still has its authored eye height.
                if (!hasTrackedHeight) SetTrackingOffset(0f);
                return;
            }
            var mode = trackingSubsystem != null ? trackingSubsystem.GetTrackingOriginMode() : TrackingOriginModeFlags.Unknown;
            ApplyTrackingHeight(mode, headPose.positionInput.action.ReadValue<Vector3>().y);
        }

        void ApplyTrackingHeight(TrackingOriginModeFlags mode, float trackedY)
        {
            // Device poses are relative to the initial head position. Floor poses already
            // contain the player's height. A running loader may initially report neither.
            if (mode == TrackingOriginModeFlags.Device || mode == TrackingOriginModeFlags.Unbounded)
                useEyeOffset = true;
            else if (mode == TrackingOriginModeFlags.Floor)
            {
                // Keep even a very low, valid floor pose. Some runtimes briefly send a
                // non-positive placeholder while switching from head space to floor space.
                if (!hasTrackedHeight || lastOrigin != mode)
                    useEyeOffset = trackedY <= 0f && (!hasTrackedHeight || useEyeOffset);
                else if (trackedY > 0f)
                    useEyeOffset = false;
            }
            else if (!hasTrackedHeight)
                useEyeOffset = trackedY <= .15f;
            else if (useEyeOffset && trackedY >= .75f)
                useEyeOffset = false; // The first floor-relative sample has arrived.

            hasTrackedHeight = true;
            lastOrigin = mode;
            SetTrackingOffset(useEyeOffset ? origin.CameraYOffset : 0f);
        }

        void SetTrackingOffset(float height)
        {
            var offset = origin.CameraFloorOffsetObject.transform;
            var local = offset.localPosition;
            if (!Mathf.Approximately(local.y, height))
                offset.localPosition = new Vector3(local.x, height, local.z);
        }

        static InputAction Read(string name, string path, bool button)
        {
            var a = new InputAction(name, button ? InputActionType.Button : InputActionType.Value, path);
            a.Enable();
            return a;
        }

        static void BindButton(XRInputButtonReader input, string device, string usage)
        {
            input.inputSourceMode = XRInputButtonReader.InputSourceMode.InputAction;
            // Set the embedded actions on the existing reader before Awake registers it.
            // Oculus Touch, Touch Plus and Touch Pro expose these OpenXR control paths.
            string axis = usage == "Grip" ? "grip" : "trigger";
            input.inputActionPerformed = new InputAction(usage, InputActionType.Button, device + axis + "Pressed");
            input.inputActionPerformed.AddBinding(device + axis);
            input.inputActionValue = new InputAction(usage + " Value", InputActionType.Value, device + axis);
        }

        XRDirectInteractor MakeHand(Transform controller, bool left, out HapticImpulsePlayer haptic)
        {
            string device = left ? L : R;
            var go = Child(left ? "Left Direct" : "Right Direct", controller, false);
            var touch = go.AddComponent<SphereCollider>();
            touch.radius = 0.115f;
            touch.isTrigger = true;
            var hand = go.AddComponent<StickyHand>();
            // Only the full bow needs a fixed grip. Lab equipment keeps ordinary hold-to-grab.
            hand.Keeps = item => bowGrab && ReferenceEquals(item,bowGrab);
            hand.PutsDown = hand.Keeps;
            hand.interactionManager = manager;
            hand.handedness = left ? InteractorHandedness.Left : InteractorHandedness.Right;
            hand.interactionLayers = RelicMask | PotionMask | StringMask | ManaMask | WareMask;
            hand.improveAccuracyWithSphereCollider = true;
            hand.physicsLayerMask = directPhysicsMask;
            hand.physicsTriggerInteraction = QueryTriggerInteraction.Collide;
            hand.attachTransform = Child("Grip Pose", go.transform).transform;
            hand.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.StateChange;
            BindButton(hand.selectInput, device, "Grip");
            BindButton(hand.activateInput, device, "Trigger");
            haptic = go.AddComponent<HapticImpulsePlayer>();
            haptic.hapticOutput.inputSourceMode = XRInputHapticImpulseProvider.InputSourceMode.InputAction;
            haptic.hapticOutput.inputAction = new InputAction("Impulse", InputActionType.PassThrough, device + "haptic");
            go.SetActive(true);
            return hand;
        }

        XRGrabInteractable MakeGrab(GameObject go, int mask)
        {
            bool active = go.activeSelf;
            go.SetActive(false);
            var item = go.GetComponent<XRGrabInteractable>();
            if(!item) item = go.AddComponent<XRGrabInteractable>();
            item.interactionManager = manager;
            item.enabled = true;
            item.interactionLayers = mask;
            item.selectMode = InteractableSelectMode.Single;
            if(item.colliders.Count==0)item.colliders.Add(go.GetComponent<Collider>());
            var equipment=go.GetComponent<JobEquipment>();
            if(equipment && equipment.mainGrip)item.attachTransform=equipment.mainGrip;
            else if(!item.attachTransform)item.attachTransform = Child("Attach Transform", go.transform).transform;
            item.throwOnDetach = false;
            item.attachEaseInTime = 0.055f;
            item.movementType = XRBaseInteractable.MovementType.Instantaneous;
            item.useDynamicAttach = false;
            go.SetActive(active);
            return item;
        }

        void MakeCamp(Transform controller)
        {
            // Keep the ray separate from both direct interactors, including while carrying the relic.
            var floor = new GameObject("Camp • Teleportation Area");
            floor.SetActive(false);
            floor.layer = CampPhysicsLayer;
            floor.transform.position = new Vector3(0f, -0.03f, 5.0f);
            var box = floor.AddComponent<BoxCollider>();
            // The landing strip skirts the camp guide on the left and leaves a margin to the porch.
            box.center = new Vector3(1.0f, 0f, 0f);
            box.size = new Vector3(2.9f, 0.06f, 20f);
            box.isTrigger = true;
            camp = floor.AddComponent<TeleportationArea>();
            camp.colliders.Add(box);
            camp.interactionManager = manager;
            camp.interactionLayers = AreaMask;
            camp.teleportationProvider = teleporter;
            camp.matchOrientation = MatchOrientation.WorldSpaceUp;
            camp.matchDirectionalInput = false;
            camp.teleportTrigger = BaseTeleportationInteractable.TeleportTrigger.OnSelectExited;
            camp.filterSelectionByHitNormal = true;
            camp.teleporting.AddListener(e =>
            {
                ExpectWarp(e.teleportRequest.destinationPosition);
                Buzz(true,0.22f,0.045f);
            });
            floor.SetActive(true);

            var go = Child("Camp • Left ray", controller, false);
            go.transform.localRotation = Quaternion.Euler(18f, 0f, 0f);
            pointer = go.AddComponent<XRRayInteractor>();
            pointer.interactionManager = manager;
            pointer.interactionLayers = AreaMask;
            pointer.enableUIInteraction = false;
            pointer.manipulateAttachTransform = false;
            pointer.maxRaycastDistance = 7f;
            pointer.raycastMask = 1 << CampPhysicsLayer;
            pointer.raycastTriggerInteraction = QueryTriggerInteraction.Collide;
            pointer.raycastSnapVolumeInteraction = XRRayInteractor.QuerySnapVolumeInteraction.Ignore;
            pointer.rayOriginTransform = go.transform;
            pointer.handedness = InteractorHandedness.Left;
            // Losing the aimed surface drops the selection. XRI also verifies the current
            // ray hit and its normal again when queuing an OnSelectExited request.
            pointer.keepSelectedTargetValid = false;
            pointer.blockInteractionsWithScreenSpaceUI = false;
            pointer.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.State;
            pointer.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
            pointer.activateInput.inputSourceMode = XRInputButtonReader.InputSourceMode.Unused;
            go.SetActive(true);

            pointerMat = new Material(Resources.Load<Shader>("TrailTeleport"));
            rayLine = Line("Camp aim", 2, 0.007f);
            hoop = Line("Landing ring", 32, 0.018f);
            hoop.loop = true;
        }

        LineRenderer Line(string label, int points, float width)
        {
            var line = Child(label, transform).AddComponent<LineRenderer>();
            line.sharedMaterial = pointerMat;
            line.useWorldSpace = true;
            line.widthMultiplier = width;
            line.positionCount = points;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return line;
        }

        public override void Setup(Camera eye, Transform left, Transform right, GameObject relic, GameObject bow,
            GameObject potion, Transform belt, Transform[] targets)
        {
            if (ready) return;
            head = eye.transform;
            hip = belt;
            // Configure objects before activation so XRI never searches for an unconfigured origin.
            var node = Child("XR Origin", transform, false);
            var offset = Child("Camera Offset", node.transform).transform;
            headPose = Track(head, offset, "<XRHMD>/", true);
            leftPose=Track(left, offset, L, false);
            rightPose=Track(right, offset, R, false);
            origin = node.AddComponent<XROrigin>();
            origin.Camera = eye;
            origin.Origin = gameObject;
            origin.CameraFloorOffsetObject = offset.gameObject;
            origin.CameraYOffset = 1.62f;
            manager = FindFirstObjectByType<XRInteractionManager>();
            if(!manager)manager=node.AddComponent<XRInteractionManager>();
            var body = node.AddComponent<XRBodyTransformer>();
            body.xrOrigin = origin;
            body.useCharacterControllerIfExists = false;
            var mediator = node.AddComponent<LocomotionMediator>();
            teleporter = node.AddComponent<TeleportationProvider>();
            teleporter.mediator = mediator;
            turn = node.AddComponent<SnapTurnProvider>();
            turn.mediator = mediator;
            turn.enableTurnAround = false;
            turn.turnAmount = 30;
            turn.debounceTime = 0.22f;
            turn.leftHandTurnInput.inputSourceMode = XRInputValueReader.InputSourceMode.Unused;
            turn.rightHandTurnInput.inputSourceMode = XRInputValueReader.InputSourceMode.ManualValue;
            smoothTurn = node.AddComponent<ContinuousTurnProvider>();
            smoothTurn.mediator = mediator;
            smoothTurn.turnSpeed = SmoothTurnSpeed;
            smoothTurn.enableTurnAround = false;
            smoothTurn.leftHandTurnInput.inputSourceMode = XRInputValueReader.InputSourceMode.Unused;
            smoothTurn.rightHandTurnInput.inputSourceMode = XRInputValueReader.InputSourceMode.ManualValue;
            smoothTurn.enabled = false;
            node.SetActive(true);
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;

            primary=relic?relic.GetComponent<JobEquipment>():null;
            wareLayer = relic ? relic.layer : potion.layer;
            directPhysicsMask=(1 << potion.layer) | (1 << wareLayer);
            if(Host){foreach(var item in Host.Catalog)directPhysicsMask|=1<<item.gameObject.layer;}
            else if(relic)directPhysicsMask|=1<<relic.layer;
            leftInteractor = MakeHand(left, true, out leftHaptic);
            rightInteractor=MakeHand(right, false, out rightHaptic);
            if(Host){foreach(var item in Host.Catalog)BindEquipment(item,MakeGrab(item.gameObject,RelicMask));}
            else if(primary)BindEquipment(primary,MakeGrab(relic,RelicMask));
            if(bow && bow.TryGetComponent<CampBow>(out var equippedBow))
            {
                bowGrab=bow.GetComponent<XRGrabInteractable>();
                MakeString(equippedBow);
                ReadAim();
            }
            potionGrab = MakeGrab(potion, PotionMask);
            potionGrab.selectFilters.Add(new XRSelectFilterDelegate((who,_) =>
                !(who is XRDirectInteractor hand) || HandFreeForFlask(hand,true)));
            InputDevices.deviceDisconnected+=ControllerLost;
            potionGrab.selectEntered.AddListener(e =>
            {
                if(!(e.interactorObject is XRDirectInteractor hand))return;
                PotionLeft=hand==leftInteractor;
                if(!HandFreeForFlask(hand,true)){manager.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)potionGrab);return;}
                PotionHeld=true;
            });
            potionGrab.selectExited.AddListener(_ => PotionHeld = false);

            UpdateHip();
            var pocket = Child("Potion • XR Socket", belt, false);
            var trigger = pocket.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = 0.095f;
            socket = pocket.AddComponent<XRSocketInteractor>();
            socket.interactionManager = manager;
            socket.interactionLayers = PotionMask;
            socket.attachTransform = pocket.transform;
            socket.showInteractableHoverMeshes = false;
            socket.recycleDelayTime = 0.08f;
            pocket.SetActive(true);

            if(targets.Length>0)MakeCamp(left);
            for (int i = 0; i < targets.Length && i < anchors.Length; i++)
            {
                var target = Child("Route • Teleportation Anchor " + (i + 1), targets[i], false);
                var triggerZone = target.AddComponent<SphereCollider>();
                triggerZone.radius = 0.2f;
                triggerZone.isTrigger = true;
                var anchor = target.AddComponent<TeleportationAnchor>();
                anchor.interactionManager = manager;
                anchor.colliders.Add(triggerZone);
                anchor.teleportationProvider = teleporter;
                anchor.teleportAnchorTransform = targets[i];
                anchor.interactionLayers = AnchorMask;
                anchor.matchOrientation = MatchOrientation.TargetUpAndForward;
                anchor.teleporting.AddListener(e => ExpectWarp(e.teleportRequest.destinationPosition));
                anchors[i] = anchor;
            }

            leftStick = Read("Free movement", L + "thumbstick", false);
            campAim = Read("Camp teleport", L + "primaryButton", true);
            dashButton = Read("Evade", R + "primaryButton", true);
            rightStick = Read("Turn", R + "thumbstick", false);
            advance = Read("Next location", L + "secondaryButton", true);
            stickPress=Read("Third skill", R+"thumbstickClicked", true);
            recall=Read("Scroll of return", L+"thumbstickClicked", true);
            // The left menu button opens the options panel (TrailOptions), where the turn is chosen. T is a shortcut.
            turnMode = Read("Turn mode", "<Keyboard>/t", true);
            foreach(var stall in stalls)MakeWare(stall);
            stalls.Clear();
            leftTrigger=Read("Left auxiliary",L+"triggerPressed",true);
            rightTrigger=Read("Right auxiliary",R+"triggerPressed",true);
            restart = Read("Restart", R + "secondaryButton", true);
            ready = true;
            Application.onBeforeRender += SyncTrackingHeight;
            ReturnPotion();
            SetDestination(destination);
        }

        void BindEquipment(JobEquipment item,XRGrabInteractable relicGrab)
        {
            uint generation=0;
            relicGrab.selectFilters.Add(new XRSelectFilterDelegate((who,_) =>
                who is XRDirectInteractor hand && !(WearsDaggers && HeldItem==item) && CanTake(item) && !FlaskInHand(hand==leftInteractor) &&
                (!(bowGrab && relicGrab==bowGrab && HeldItem==item) || ReferenceEquals(hand,gripOwner) ||
                    (!Pulling && OnGrip(hand))) && (!behind[hand==leftInteractor?0:1] || Time.unscaledTime-releasedAt>=ReleaseGuard)));
            relicGrab.firstHoverEntered.AddListener(_ => {HoverItem=item;Hovering=true;HoveringBow=item.job==JobId.Archer;});
            relicGrab.lastHoverExited.AddListener(_ => {if(HoverItem==item){HoverItem=null;Hovering=HoveringBow=false;}});
            relicGrab.selectEntered.AddListener(e =>
            {
                if (!(e.interactorObject is XRDirectInteractor hand)) return;
                uint acquired=TryEquip(item,hand,ReferenceEquals(hand,leftInteractor));
                if(acquired==0){manager.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)relicGrab);return;}
                generation=acquired;
                if(WearsDaggers)pairedGrab=relicGrab;
                trackedGrip=Tracks(LeftHeld?XRNodeHint.Left:XRNodeHint.Right);
                waitForNeutral=!TriggersNeutral(hand);
                Buzz(LeftHeld, 0.22f, 0.045f);
            });
            relicGrab.selectExited.AddListener(e =>
            {
                // XRI removes a live selection before its exit notification. A late exit
                // from the same hand must not cancel a selection XRI still owns.
                if(!WearsDaggers && HeldItem==item && !relicGrab.interactorsSelecting.Contains(e.interactorObject) &&
                    Detach(e.interactorObject,generation))releasedAt=Time.unscaledTime;
            });
            relicGrab.activated.AddListener(e =>
            {
                if(HeldItem==item && ReferenceEquals(e.interactorObject,gripOwner) && !waitForNeutral && relicGrab!=bowGrab && item.job!=JobId.Rogue)
                { Charging=item.job==JobId.Swordsman;Button(JobButton.Activate,true); }
            });
            relicGrab.deactivated.AddListener(e =>
            {
                if (HeldItem!=item || !ReferenceEquals(e.interactorObject,gripOwner)) return;
                Charging=false;Button(JobButton.Activate,false);
                if (gripOwner is XRDirectInteractor hand && TriggersNeutral(hand)) waitForNeutral=false;
            });
        }

        bool TriggersNeutral(XRDirectInteractor hand)
        {
            if (WearsDaggers) return !rightTrigger.IsPressed();
            var auxiliary=LeftHeld?rightTrigger:leftTrigger;
            return !hand.activateInput.ReadIsPerformed() && (auxiliary==null || !auxiliary.IsPressed());
        }

        public override void SetDestination(int index)
        {
            destination = index >= 0 && index < anchors.Length ? index : -1;
            if (!ready) return;
            for (int i = 0; i < anchors.Length; i++)
                if (anchors[i] && anchors[i].gameObject.activeSelf != (i == destination))
                    anchors[i].gameObject.SetActive(i == destination);
        }

        public override void Buzz(bool left, float gain, float seconds)
        {
            var h = left ? leftHaptic : rightHaptic;
            float a = Mathf.Clamp01(gain);
            if (seconds <= 0f || a <= 0f || (h != null && h.SendHapticImpulse(a, seconds))) return;
            var controller = InputDevices.GetDeviceAtXRNode(left ? XRNode.LeftHand : XRNode.RightHand);
            if (controller.isValid && controller.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse)
                controller.SendHapticImpulse(0, a, seconds);
        }

        public override void ReturnRelic()
        {
            var relicGrab=HeldItem?HeldItem.GetComponent<XRGrabInteractable>():null;
            if (relicGrab && relicGrab.isSelected)
                manager.CancelInteractableSelection((IXRSelectInteractable)relicGrab);
            Detach(gripOwner,GripGeneration);
        }

        public override void CancelInput()
        {
            stickGesture.RequireNeutral();
            castAt=-1;
            if(nock && nock.isSelected)
                manager.CancelInteractableSelection((IXRSelectInteractable)nock);
            base.CancelInput();
        }

        public override void ReturnPotion()
        {
            PotionHeld = false;
            if (!ready || !potionGrab || !socket) return;
            if (potionGrab.isSelected) manager.CancelInteractableSelection((IXRSelectInteractable)potionGrab);
            UpdateHip();
            potionGrab.transform.SetPositionAndRotation(hip.position, hip.rotation);
            if (potionGrab.isActiveAndEnabled && socket.isActiveAndEnabled)
                manager.SelectEnter((IXRSelectInteractor)socket, (IXRSelectInteractable)potionGrab);
        }

        void ControllerLost(UnityEngine.XR.InputDevice device)
        {
            var side = device.characteristics;
            bool left = (side & InputDeviceCharacteristics.Left)!=0;
            bool right = (side & InputDeviceCharacteristics.Right)!=0;
            ReleaseLostHand(left,right);
        }

        void ReleaseLostHand(bool left,bool right)
        {
            if (Held && !WearsDaggers && (LeftHeld ? left : right)) ReturnRelic();
            else if (Pulling && (LeftHeld ? right : left)) CancelInput();
            if (ManaHeld && manaGrab)
            {
                var other=manaGrab.firstInteractorSelecting as XRDirectInteractor;
                if (other!=null && (ReferenceEquals(other,leftInteractor) ? left : right)) ReturnMana();
            }
            if (!PotionHeld || !potionGrab) return;
            var hand=potionGrab.firstInteractorSelecting as XRDirectInteractor;
            if (hand!=null && (ReferenceEquals(hand,leftInteractor) ? left : right)) ReturnPotion();
        }

        void OnApplicationFocus(bool focus)
        {
            if (!focus && ready)
            {
                restartHeld=0;restartNeedsRelease=true;
                if(WearsDaggers)CancelInputForFocusLoss();
                else if(Held)ReturnRelic();else CancelInput();
                if(PotionHeld)ReturnPotion();
                if(ManaHeld)ReturnMana();
            }
        }

        void UpdateHip()
        {
            // The swordsman's left hip is the scabbard's: the red flask rides on the right instead.
            bool swap = SwordClass;
            if (Hip(!swap, hip)) { Hip(swap, hip2); return; }
            Vector3 flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            Quaternion facing = flat.sqrMagnitude < 0.01f ? transform.rotation : Quaternion.LookRotation(flat);
            Vector3 pos = head.position + facing * new Vector3(swap ? 0.235f : -0.235f, -0.54f, 0.16f);
            pos.y = Mathf.Max(transform.position.y + 0.28f, pos.y);
            hip.SetPositionAndRotation(pos, facing);
            if (!hip2) return;
            // The blue flask rides on the right hip.
            pos = head.position + facing * new Vector3(swap ? -0.235f : 0.235f, -0.54f, 0.16f);
            pos.y = Mathf.Max(transform.position.y + 0.28f, pos.y);
            hip2.SetPositionAndRotation(pos, facing);
        }

        // Back over the shoulder: behind the eyes, between the waist and a little above the head.
        bool OverShoulder(Transform hand)
        {
            Vector3 flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            Quaternion facing = flat.sqrMagnitude < 0.01f ? transform.rotation : Quaternion.LookRotation(flat);
            Vector3 local = Quaternion.Inverse(facing) * (hand.position - head.position);
            return local.z < -0.06f && local.y > -0.32f && local.y < 0.32f && Mathf.Abs(local.x) < 0.45f;
        }

        // `carried` is set out of camp, where the weapon rides on the body and a hand can take it or put it away.
        void Sling(bool carried)
        {
            for (int i = 0; i < 2; i++)
            {
                var hand = i == 0 ? leftInteractor : rightInteractor;
                if (!hand) continue;
                if(WearsDaggers)
                {
                    bool left=i==0;
                    Vector3 across=Vector3.Cross(Vector3.up,Vector3.ProjectOnPlane(head.forward,Vector3.up)).normalized;
                    bool shoulder=Tracks(left?XRNodeHint.Left:XRNodeHint.Right) && OverShoulder(hand.transform) &&
                        Vector3.Dot(hand.transform.position-head.position,across)*(left?-1:1)>.045f && !hand.hasSelection && !FlaskInHand(left);
                    if(shoulder && !behind[i])Buzz(left,.12f,.03f);
                    behind[i]=shoulder;
                    if(shoulder && hand.selectInput.ReadWasPerformedThisFrame() && ToggleDagger(left))Buzz(left,.3f,.05f);
                    continue;
                }
                bool holds = Held && ReferenceEquals(gripOwner, hand);
                bool free = !Held && !hand.hasSelection;
                // With the bow in the other hand, the quiver is there instead, wherever the archer stands.
                bool quiver = Reaching(hand, i) && OverShoulder(hand.transform);
                // The swordsman's sword lives in the scabbard at the hip, not on the back.
                bool near = quiver || (carried && Host && Host.SelectedEquipment && (holds || free) &&
                    (SwordClass ? AtScabbard(hand, holds) : OverShoulder(hand.transform)));
                // A tick as the hand comes where the weapon can be taken or put away.
                if (near && !behind[i]) Buzz(i == 0, 0.12f, 0.03f);
                behind[i] = near;
                if (!near || !hand.selectInput.ReadWasPerformedThisFrame()) continue;
                if (quiver) { DrawArrow(i); return; }
                if (Time.unscaledTime - releasedAt < ReleaseGuard) continue;
                if (holds) ReturnRelic();
                else
                {
                    var item=Host.SelectedEquipment;
                    if(!CanTake(item) || FlaskInHand(i==0))continue;
                    var grab = item.GetComponent<XRGrabInteractable>();
                    if (grab && grab.isActiveAndEnabled) manager.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)grab);
                }
                Buzz(i == 0, 0.3f, 0.05f);
                return;
            }
        }

        // Filming shortcut: the whole rig is set down somewhere else, and the walk is measured afresh from there.
        public void DemoWarp(Vector3 by)
        {
            by.y = 0; transform.position += by; observedView = false; allowedWarpUntil = 0;
        }

        void ExpectWarp(Vector3 target)
        {
            allowedWarpUntil = Time.unscaledTime + .55f;
            warpTarget=target;
        }

        void ConstrainRoomWalk()
        {
            // Preserve room-scale head offsets. Only an XRI teleport event may skip the
            // intervening geometry; walking and tracking recentering cannot cross the gate.
            Vector3 now=head.position;
            if(!observedView)
            {
                observedView=true;
                previousView=transform.position;
            }
            Vector3 error=warpTarget-now;error.y=0;
            if(allowedWarpUntil>0 && Time.unscaledTime<=allowedWarpUntil && error.sqrMagnitude<.45f &&
               ValleyWalk.Walkable(now.x,now.z))
            {
                previousView=now;allowedWarpUntil=0;
                return;
            }
            previousView.y=now.y;
            Vector3 bounded=MoveOnGround(previousView,now-previousView);
            transform.position+=bounded-now;
            previousView=bounded;
        }

        void Update()
        {
            if (!ready) return;
            SyncTrackingHeight();
            if(pairedGrab)
            {
                if(WearsDaggers && pairedGrab.isSelected)manager.CancelInteractableSelection((IXRSelectInteractable)pairedGrab);
                pairedGrab=null;
            }
            if(Held)
            {
                bool tracked=Tracks(LeftHeld?XRNodeHint.Left:XRNodeHint.Right);
                if(!WearsDaggers && trackedGrip && !tracked)ReturnRelic();
                trackedGrip=tracked;
            }
            var auxiliary=LeftHeld?rightTrigger:leftTrigger;
            if (waitForNeutral && gripOwner is XRDirectInteractor hand && TriggersNeutral(hand))
                waitForNeutral=false;
            if(Held && HeldItem.job!=JobId.Rogue)
                Button(JobButton.Auxiliary,!waitForNeutral && auxiliary.IsPressed());
            if(Pulling && stringHand)PullPoint=stringHand.position;
            MeasureAim();
            turn.rightHandTurnInput.manualValue=Vector2.zero;
            smoothTurn.rightHandTurnInput.manualValue=Vector2.zero;
            if (turnMode.WasPressedThisFrame()) SetSmoothTurning(!SmoothTurning);
            // A worn headset is focus enough: the editor window behind it need not be in front.
            if(WearsDaggers && !Application.isFocused && !UnityEngine.XR.XRSettings.isDeviceActive)return;
            if(RestartRequested()){Restart();return;}
            if (!Lab && ValleyWalk.Finished)
            {
                aiming=false;
                if(pointer && pointer.gameObject.activeSelf)pointer.gameObject.SetActive(false);
                return;
            }
            ConstrainRoomWalk();
            Sling(!Lab && !InCamp(head.position));
            NockStep();
            CastStep();
            SwordStep();
            var r = rightStick.ReadValue<Vector2>();
            var l = Vector2.ClampMagnitude(leftStick.ReadValue<Vector2>(),1f);
            // Up and down are the first two skills; sideways turns, by steps or smoothly as the options say.
            int slot=stickGesture.Read(r,stickPress.IsPressed(),false,out int snap);
            if (SmoothTurning)
            {
                // Sideways only, so a push up or down for a skill does not also spin the view.
                if (Mathf.Abs(r.x) > .36f && Mathf.Abs(r.x) > Mathf.Abs(r.y))
                    smoothTurn.rightHandTurnInput.manualValue = new Vector2(r.x, 0);
            }
            else turn.rightHandTurnInput.manualValue=new Vector2(snap,0);
            ReadSkillButtons(slot);
            if(!Lab && !Rooted && recall.WasPressedThisFrame())RecallRequest=true;
            bool inCamp = InCamp(head.position);
            if (pointer && pointer.gameObject.activeSelf != inCamp)
            {
                pointer.gameObject.SetActive(inCamp);
                camp.gameObject.SetActive(inCamp);
            }
            bool aim = pointer && inCamp && !Rooted && campAim.IsPressed();
            if(pointer){
            var press = pointer.selectInput;
            press.manualPerformed = aim;
            press.manualValue = aim ? 1f : 0f;
            if (aim && !aiming) press.manualFramePerformed = Time.frameCount;
            if (!aim && aiming) press.manualFrameCompleted = Time.frameCount;
            }
            aiming = aim;
            bool advanceNow=!aim && !Rooted && Held && destination >= 0 && (destination!=2 || ValleyWalk.DoorOpen)
                && advance.WasPressedThisFrame() && anchors[destination].isActiveAndEnabled;
            if(advanceNow)
            {
                anchors[destination].RequestTeleport();
                Buzz(true, 0.21f, 0.045f);
            }
            else if(!Rooted && !aim && dashButton.WasPressedThisFrame())
            {
                Dash(l);
            }
            else if(!Rooted && !aim && l.sqrMagnitude>.0225f)
            {
                Vector3 f=Vector3.ProjectOnPlane(head.forward,Vector3.up);
                f=f.sqrMagnitude>.001f?f.normalized:transform.forward;
                Vector3 side=Vector3.Cross(Vector3.up,f);
                float dt=Mathf.Min(Time.unscaledDeltaTime,.08f);
                float tilt=Mathf.Min(l.magnitude,1f);
                bool rim=tilt>.9f;
                run=Mathf.MoveTowards(run,rim?1f:0f,dt*(rim?3f:6f));
                float speed=Mathf.Lerp(WalkSpeed,RunSpeed,run)*Pace*MovementMultiplier*Mathf.Min(tilt/.9f,1f);
                Vector3 delta=(side*l.x+f*l.y)/tilt*speed*dt;
                Vector3 start=head.position;
                transform.position+=MoveOnGround(start,delta)-start;
            }
            else run=0;
            previousView=head.position;
            UpdateHip();
        }

        void ReadSkillButtons(int stickSlot)
        {
            if (WearsDaggers)
            {
                stickDown = -1;
                if (!waitForNeutral && !PotionHeld && !ManaHeld && rightTrigger.WasPressedThisFrame()) RequestSkill(0);
                return;
            }
            if (!waitForNeutral) RequestSkill(stickSlot);
            // A stick click casts the third skill on release, or the fourth once held.
            if (stickPress.WasPressedThisFrame()) { stickDown = Time.time; stickSpent = false; }
            if (stickDown < 0) return;
            if (!stickPress.IsPressed()) { if (!stickSpent && !waitForNeutral) RequestSkill(2); stickDown = -1; }
            else if (!stickSpent && Time.time - stickDown >= UltimateHold)
            {
                stickSpent = true;
                if (!waitForNeutral) RequestSkill(3);
            }
        }

        bool RestartRequested()
        {
            // A new scene can bind the same still-held physical button. Arm only
            // after observing a connected right controller in its released state.
            if(!Application.isFocused || restart.controls.Count==0){restartHeld=0;restartNeedsRelease=true;return false;}
            bool down=false;
            foreach(var control in restart.controls)
                if(control is UnityEngine.InputSystem.Controls.ButtonControl button && button.isPressed){down=true;break;}
            if(!down){restartHeld=0;restartNeedsRelease=false;return false;}
            if(restartNeedsRelease)return false;
            restartHeld+=Time.unscaledDeltaTime;
            if(restartHeld<1f)return false;
            restartNeedsRelease=true;
            return true;
        }

        void LateUpdate()
        {
            if (!ready || !rayLine) return;
            rayLine.enabled = aiming;
            if (!aiming) { hoop.enabled = false; return; }
            Transform start = pointer.rayOriginTransform;
            bool hit = pointer.TryGetCurrent3DRaycastHit(out var target) && target.collider &&
                       target.collider.gameObject == camp.gameObject && target.normal.y > 0.95f;
            pointerMat.color = hit ? new Color(0.17f, 1f, 0.8f) : new Color(1f, 0.34f, 0.18f);
            rayLine.SetPosition(0, start.position);
            rayLine.SetPosition(1, hit ? target.point : start.position + start.forward * 3f);
            hoop.enabled = hit;
            if (!hit) return;
            for (int i = 0; i < hoop.positionCount; i++)
            {
                float a = i * Mathf.PI * 2f / hoop.positionCount;
                hoop.SetPosition(i, target.point + new Vector3(0.19f * Mathf.Cos(a), 0.035f, 0.19f * Mathf.Sin(a)));
            }
        }

        /// <summary>Switches between XRI Snap Turn (30 degrees) and Continuous Turn.</summary>
        // For the options panel.
        public float SnapAngle { get { return turn ? turn.turnAmount : 30f; } set { if (turn) turn.turnAmount = value; } }
        public float SmoothTurnRate { get { return smoothTurn ? smoothTurn.turnSpeed : SmoothTurnSpeed; } set { if (smoothTurn) smoothTurn.turnSpeed = value; } }
        public bool TurnReady { get { return ready && turn && smoothTurn; } }

        public void SetSmoothTurning(bool on)
        {
            if (!ready) return;
            SmoothTurning = on;
            turn.enabled = !on;
            smoothTurn.enabled = on;
            stickGesture.RequireNeutral();
            // One pulse for snap, a longer one for smooth, so the change can be felt without looking.
            Buzz(true, 0.5f, on ? 0.25f : 0.08f);
            Buzz(false, 0.5f, on ? 0.25f : 0.08f);
            Debug.Log(on ? "[TrailXR] Turn mode: Continuous Turn" : "[TrailXR] Turn mode: Snap Turn (30 degrees)");
        }

        void OnDestroy()
        {
            Application.onBeforeRender -= SyncTrackingHeight;
            InputDevices.deviceDisconnected-=ControllerLost;
            ForgetAim();recall?.Dispose();stickPress?.Dispose();
            leftStick?.Dispose();
            campAim?.Dispose();
            dashButton?.Dispose();
            turnMode?.Dispose();
            rightStick?.Dispose();
            advance?.Dispose();
            restart?.Dispose();
            leftTrigger?.Dispose();rightTrigger?.Dispose();
            if (pointerMat) Destroy(pointerMat);
            if (camp) Destroy(camp.gameObject);
        }
    }
}
