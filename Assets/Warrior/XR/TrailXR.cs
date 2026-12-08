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
    public sealed class TrailXR : RigDriver
    {
        const string L = "<XRController>{LeftHand}/";
        const string R = "<XRController>{RightHand}/";
        const int RelicMask = 1, PotionMask = 2, AreaMask = 4, AnchorMask = 8;
        const int CampPhysicsLayer = 30;
        const float StickThreshold = 0.68f, NeutralThreshold = 0.36f;
        readonly TeleportationAnchor[] anchors = new TeleportationAnchor[3];
        XRInteractionManager manager;
        TeleportationProvider teleporter;
        SnapTurnProvider turn;
        XRDirectInteractor leftInteractor;
        XRGrabInteractable potionGrab;
        TrackedPoseDriver leftPose,rightPose;
        bool trackedGrip;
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
        bool turnLatched, aiming, ready;
        Vector3 previousView;
        bool observedView;
        float allowedWarpUntil;
        Vector3 warpTarget;
        float restartHeld;
        bool restartNeedsRelease=true;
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
            var hand = go.AddComponent<XRDirectInteractor>();
            hand.interactionManager = manager;
            hand.handedness = left ? InteractorHandedness.Left : InteractorHandedness.Right;
            hand.interactionLayers = RelicMask | PotionMask;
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

        public override void Setup(Camera eye, Transform left, Transform right, GameObject relic,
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
            node.SetActive(true);
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;

            primary=relic?relic.GetComponent<JobEquipment>():null;
            directPhysicsMask=1 << potion.layer;
            if(Host){foreach(var item in Host.Catalog)directPhysicsMask|=1<<item.gameObject.layer;}
            else if(relic)directPhysicsMask|=1<<relic.layer;
            leftInteractor = MakeHand(left, true, out leftHaptic);
            MakeHand(right, false, out rightHaptic);
            if(Host){foreach(var item in Host.Catalog)BindEquipment(item,MakeGrab(item.gameObject,RelicMask));}
            else if(primary)BindEquipment(primary,MakeGrab(relic,RelicMask));
            potionGrab = MakeGrab(potion, PotionMask);
            potionGrab.selectFilters.Add(new XRSelectFilterDelegate((who,_) =>
                !(who is XRDirectInteractor hand) || !Held || (hand==leftInteractor)!=LeftHeld));
            InputDevices.deviceDisconnected+=ControllerLost;
            potionGrab.selectEntered.AddListener(e =>
            {
                if(!(e.interactorObject is XRDirectInteractor hand))return;
                PotionLeft=hand==leftInteractor;
                if(Held && LeftHeld==PotionLeft){manager.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)potionGrab);return;}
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
            dashButton = Read("Evade", L + "secondaryButton", true);
            rightStick = Read("Turn", R + "thumbstick", false);
            advance = Read("Next location", R + "primaryButton", true);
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
                who is XRDirectInteractor hand && CanTake(item) && (!PotionHeld || (hand==leftInteractor)!=PotionLeft)));
            relicGrab.firstHoverEntered.AddListener(_ => {HoverItem=item;Hovering=true;});
            relicGrab.lastHoverExited.AddListener(_ => {if(HoverItem==item){HoverItem=null;Hovering=false;}});
            relicGrab.selectEntered.AddListener(e =>
            {
                if (!(e.interactorObject is XRDirectInteractor hand)) return;
                uint acquired=TryEquip(item,hand,ReferenceEquals(hand,leftInteractor));
                if(acquired==0){manager.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)relicGrab);return;}
                generation=acquired;
                trackedGrip=Tracks(LeftHeld?XRNodeHint.Left:XRNodeHint.Right);
                waitForNeutral=!TriggersNeutral(hand);
                Buzz(LeftHeld, 0.22f, 0.045f);
            });
            relicGrab.selectExited.AddListener(e =>
            {
                // XRI removes a live selection before its exit notification. A late exit
                // from the same hand must not cancel a selection XRI still owns.
                if (HeldItem==item && !relicGrab.interactorsSelecting.Contains(e.interactorObject))
                    Detach(e.interactorObject,generation);
            });
            relicGrab.activated.AddListener(e =>
            {
                if (HeldItem==item && ReferenceEquals(e.interactorObject,gripOwner) && !waitForNeutral){Charging=item.job!=JobId.Rogue;Button(JobButton.Activate,true);}
            });
            relicGrab.deactivated.AddListener(e =>
            {
                if (HeldItem!=item || !ReferenceEquals(e.interactorObject,gripOwner)) return;
                Charging=false;Button(JobButton.Activate,false);
                if (gripOwner is XRDirectInteractor hand && TriggersNeutral(hand)) waitForNeutral=false;
            });
        }

        bool supportBlocked;
        bool TriggersNeutral(XRDirectInteractor hand)
        {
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
            if (Held && (LeftHeld ? left : right)) ReturnRelic();
            if (!PotionHeld || !potionGrab) return;
            var hand=potionGrab.firstInteractorSelecting as XRDirectInteractor;
            if (hand!=null && (ReferenceEquals(hand,leftInteractor) ? left : right)) ReturnPotion();
        }

        void OnApplicationFocus(bool focus)
        {
            if (!focus && ready)
            {
                restartHeld=0;restartNeedsRelease=true;
                if(Held)ReturnRelic();else CancelInput();
            }
        }

        void UpdateHip()
        {
            Vector3 flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            Quaternion facing = flat.sqrMagnitude < 0.01f ? transform.rotation : Quaternion.LookRotation(flat);
            Vector3 pos = head.position + facing * new Vector3(-0.235f, -0.54f, 0.16f);
            pos.y = Mathf.Max(transform.position.y + 0.28f, pos.y);
            hip.SetPositionAndRotation(pos, facing);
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
            if(Held)
            {
                bool tracked=Tracks(LeftHeld?XRNodeHint.Left:XRNodeHint.Right);
                if(trackedGrip && !tracked)ReturnRelic();
                trackedGrip=tracked;
            }
            var auxiliary=LeftHeld?rightTrigger:leftTrigger;
            if (waitForNeutral && gripOwner is XRDirectInteractor hand && TriggersNeutral(hand))
                waitForNeutral=false;
            if(Held)
            {
                bool occupied=PotionHeld && PotionLeft!=LeftHeld && HeldItem.job==JobId.Rogue;
                if(occupied && auxiliary.IsPressed())supportBlocked=true;
                if(!auxiliary.IsPressed())supportBlocked=false;
                Button(JobButton.Auxiliary,!waitForNeutral && !occupied && !supportBlocked && auxiliary.IsPressed());
            }
            turn.rightHandTurnInput.manualValue=Vector2.zero;
            if(RestartRequested()){Restart();return;}
            if (!Lab && ValleyWalk.Finished)
            {
                aiming=false;
                if(pointer && pointer.gameObject.activeSelf)pointer.gameObject.SetActive(false);
                return;
            }
            ConstrainRoomWalk();
            var r = rightStick.ReadValue<Vector2>();
            var l = Vector2.ClampMagnitude(leftStick.ReadValue<Vector2>(),1f);
            if (Mathf.Abs(r.x) < NeutralThreshold) turnLatched = false;
            if (!turnLatched && Mathf.Abs(r.x) > StickThreshold)
            {
                turn.rightHandTurnInput.manualValue = new Vector2(Mathf.Sign(r.x), 0);
                turnLatched = true;
            }
            bool inCamp = head.position.z < 17f;
            if (pointer && pointer.gameObject.activeSelf != inCamp)
            {
                pointer.gameObject.SetActive(inCamp);
                camp.gameObject.SetActive(inCamp);
            }
            bool aim = pointer && inCamp && campAim.IsPressed();
            if(pointer){
            var press = pointer.selectInput;
            press.manualPerformed = aim;
            press.manualValue = aim ? 1f : 0f;
            if (aim && !aiming) press.manualFramePerformed = Time.frameCount;
            if (!aim && aiming) press.manualFrameCompleted = Time.frameCount;
            }
            aiming = aim;
            bool advanceNow=!aim && Held && destination >= 0 && (destination!=2 || ValleyWalk.DoorOpen)
                && advance.WasPressedThisFrame() && anchors[destination].isActiveAndEnabled;
            if(advanceNow)
            {
                anchors[destination].RequestTeleport();
                Buzz(false, 0.21f, 0.045f);
            }
            else if(!aim && dashButton.WasPressedThisFrame())
            {
                Dash(l.x<-.1f?-1:1);
            }
            else if(!aim && l.sqrMagnitude>.0225f)
            {
                Vector3 f=Vector3.ProjectOnPlane(head.forward,Vector3.up);
                f=f.sqrMagnitude>.001f?f.normalized:transform.forward;
                Vector3 side=Vector3.Cross(Vector3.up,f);
                float dt=Mathf.Min(Time.unscaledDeltaTime,.08f);
                Vector3 delta=(side*l.x+f*l.y)*2.65f*dt*MovementMultiplier;
                Vector3 start=head.position;
                transform.position+=MoveOnGround(start,delta)-start;
            }
            previousView=head.position;
            UpdateHip();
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

        void OnDestroy()
        {
            Application.onBeforeRender -= SyncTrackingHeight;
            InputDevices.deviceDisconnected-=ControllerLost;
            leftStick?.Dispose();
            campAim?.Dispose();
            dashButton?.Dispose();
            rightStick?.Dispose();
            advance?.Dispose();
            restart?.Dispose();
            leftTrigger?.Dispose();rightTrigger?.Dispose();
            if (pointerMat) Destroy(pointerMat);
            if (camp) Destroy(camp.gameObject);
        }
    }
}
