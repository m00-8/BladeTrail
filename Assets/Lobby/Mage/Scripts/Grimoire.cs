using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace BladeTrail.Lobby.Mage
{
    // The mage's grimoire, carried in the right breast of the robe and drawn across the body with the left hand.
    // Headset: bring the left hand to the right side of the chest (a light buzz says it is at the book) and press
    // the grip: the book comes out and opens on the open hand, and stays there when the grip is let go. Press the
    // grip again (anywhere) and it closes and goes back into the robe.
    // Desk: X. The left hand reaches across to the chest, takes the book by its spine, pulls it out and holds it
    // open in front of the view; X again puts it back the same way.
    // An open book lies on the open hand, the back of its spine along the fingers, which carry its lower half;
    // the palm shows below it. In the headset it rides on the tracked hand.
    // The book and the staff are never held together: taking the book out puts the staff on the back, and the
    // staff comes back to the hand when the book goes away (MageArms, through Taking and Stowed).
    // Its spell, the ice golem, is called by holding the empty right hand over the open pages (GrimoireSummon).
    public sealed class Grimoire : MonoBehaviour
    {
        [Tooltip("Where the book rests in the robe, in the head's yaw frame from the eyes (m): right, down, forward.")]
        public Vector3 chestPosition = new Vector3(.1f, -.36f, .1f);
        [Tooltip("How close the left hand must come to the book to take it (m).")]
        public float reach = .15f;
        [Tooltip("Desk: where the open book's spine (its middle) is held, from the eyes in the view's frame (m): the whole book stays on screen.")]
        public Vector3 deskHold = new Vector3(0, -.1f, .42f);
        [Tooltip("On the hand without finger bones: the back of the book sits this far out from the palm (m).")]
        public float palmSkin = .02f;
        [Tooltip("On the hand (read from the finger bones): the fingertips end at least this far inside the book's top edge, and the back of the book clears the fingers by this much (m).")]
        public float tipMargin = .025f, fingerClearance = .012f;
        [Tooltip("On the hand: where the book's bottom edge sits, from the knuckles toward the fingertips (m). The fingers carry its lower half and the palm stays in sight below it, so the book is seen held; lower values cover more of the palm.")]
        public float edgeOnHand = -.015f;
        [Tooltip("Desk: the open book leans back on the hand by this many degrees from facing the eyes.")]
        public float deskLean = 25f;
        [Tooltip("Desk: seconds for the hand to reach the chest, to pull the book out, and to come back.")]
        public float reachTime = .28f, pullTime = .4f, returnTime = .22f;
        [Tooltip("Seconds to open (and to close) the book.")]
        public float openTime = .35f;
        [Tooltip("Headset: seconds for the book to fly back into the robe when let go.")]
        public float stowTime = .2f;
        public Color leather = new Color(.24f, .1f, .3f);
        public Color parchment = new Color(.93f, .87f, .72f);
        public Color arcane = new Color32(150, 120, 255, 255);
        [Tooltip("The runes' colour once the book is full of mana (Glow 1).")]
        public Color charged = new Color32(130, 205, 255, 255);
        public bool log = true;

        enum Phase { Robe, Reaching, Pulling, Held, Returning, Releasing }

        Transform body, eye, palm;
        GameObject handModel;
        FistGrip fist;
        bool headset, inZone;
        bool gripClaimed;   // this squeeze took the book out or put it away: not the barrier's until let go
        Func<bool> blocked;
        Action<string> sound;
        Action<float, float> buzz;
        InputAction grip, gripValue;

        Phase phase;
        float phaseTime;
        Vector3 handFrom; Quaternion handFromRot;     // desk: where the hand's move of this phase started
        Vector3 handLast; Quaternion handLastRot;     // desk: where this last put the hand
        Vector3 bookFrom; Quaternion bookFromRot;     // the book's pose when it was let go (its flight back)

        Transform root, leftHalf, rightHalf;
        Material coverMat, pageMat, glowMat, gemMat;
        float open;
        Transform[] fingerMid, fingerEnd;           // each finger's last two joints (MeasureHand)
        bool[] isThumb;
        float bookTop, handLift, handAlong;         // the book's top edge above its spine's middle; where it sits on the hand
        bool measured;
        float runePhase;

        public bool Held => phase != Phase.Robe;
        // The left grip is the book's, not the barrier's: the hand is at the book, or the squeeze that took it out
        // or put it away is still held.
        public bool ClaimsGrip => inZone || gripClaimed;
        public float Open => open;
        // Open in the hand: the pages can be touched (GrimoireSummon).
        public bool Ready => phase == Phase.Held && open > .9f && root;
        // The middle of the open pages (over the spine) and the way they face.
        public Vector3 PageCenter => root ? root.position + root.forward * (Pages + .01f) : Vector3.zero;
        public Vector3 PageNormal => root ? root.forward : Vector3.forward;
        // Along the spine, away from the reader's side of the hand.
        public Vector3 PageUp => root ? root.up : Vector3.up;
        // Mana poured into the open pages (GrimoireSummon, 0-1): the runes burn brighter, faster and colder.
        public float Glow { get; set; }
        // The book is about to come out of the robe; it has left the hand for the robe.
        public event Action Taking, Stowed;

        public void Setup(Transform body, Transform eye, Transform leftPalm, bool headset, Func<bool> blocked,
            Action<string> sound, Action<float, float> buzzLeft)
        {
            this.body = body; this.eye = eye; palm = leftPalm; this.headset = headset && leftPalm;
            this.blocked = blocked; this.sound = sound; buzz = buzzLeft;
            var model = palm ? palm.Find("Hand_L") : null;
            handModel = model ? model.gameObject : null;
            fist = FistGrip.Of(model);
            FindFingers(model);
            if (!palm) Debug.LogWarning("[Mage] Grimoire: the left palm was not found; the book floats in front of the view.");
            else if (fist == null) Debug.LogWarning("[Mage] Grimoire: the left hand model has no finger bones; the book is held by the palm.");
            if (this.headset)
            {
                // The same OpenXR grip paths the team rig binds for grabbing (as the barrier and the holster).
                grip = new InputAction("Mage grimoire", InputActionType.Button, "<XRController>{LeftHand}/gripPressed");
                grip.AddBinding("<XRController>{LeftHand}/grip");
                grip.Enable();
                gripValue = new InputAction("Mage grimoire value", InputActionType.Value, "<XRController>{LeftHand}/grip");
                gripValue.Enable();
            }
            Build();
            bookTop = TopEdge();
            MeasureHand(0);
            PlaceInRobe();
        }

        // The mage's kit put away (the staff back on the camp rack): the book goes with it, not left in the air.
        void OnDisable()
        {
            // Only hidden here (no change of parent while objects are being switched off); back at the chest when
            // the kit comes back.
            if (root) root.gameObject.SetActive(false);
            phase = Phase.Robe; phaseTime = 0; open = 0; inZone = false; gripClaimed = false; Glow = 0;
        }

        void OnDestroy()
        {
            if (grip != null) { grip.Disable(); grip.Dispose(); }
            if (gripValue != null) { gripValue.Disable(); gripValue.Dispose(); }
            if (root) Destroy(root.gameObject);
            foreach (var m in new[] { coverMat, pageMat, glowMat, gemMat }) if (m) Destroy(m);
        }

        void Update()
        {
            if (!eye || !root) return;
            bool can = blocked == null || !blocked();
            if (headset)
            {
                bool zone = phase == Phase.Robe && can && Vector3.Distance(palm.position, ChestSpot) < reach;
                if (zone && !inZone) buzz?.Invoke(.25f, .04f);   // a light tap: the hand is at the book
                inZone = zone;
                bool squeezed = grip.IsPressed() || gripValue.ReadValue<float>() > .3f;
                if (!squeezed) gripClaimed = false;
                // A press takes it and a press puts it back: letting go of the grip leaves it in the hand.
                if (phase == Phase.Robe && zone && grip.WasPressedThisFrame()) { gripClaimed = true; Take(); }
                else if (phase == Phase.Held && grip.WasPressedThisFrame()) { gripClaimed = true; PutAway(); }
                else if (phase == Phase.Held && !can) PutAway();
            }
            else
            {
                var k = Keyboard.current;
                if (k != null && Application.isFocused && k.xKey.wasPressedThisFrame)
                {
                    if (phase == Phase.Held || phase == Phase.Pulling) PutAway();
                    else if (phase == Phase.Robe && can) Take();
                }
                if ((phase == Phase.Held || phase == Phase.Pulling) && !can) PutAway();
            }
        }

        // After the team rig has posed the hands (TrailDesktop.Pose runs in TrailWalker.Update).
        void LateUpdate()
        {
            if (!eye || !root) return;
            float dt = Time.unscaledDeltaTime;
            phaseTime += dt;
            MeasureHand(dt);
            bool opening = phase == Phase.Pulling || phase == Phase.Held;
            open = Mathf.MoveTowards(open, opening ? 1 : 0, dt / Mathf.Max(.01f, openTime));
            Hinge(Mathf.SmoothStep(0, 1, open));

            switch (phase)
            {
                case Phase.Robe:   // at the chest, where the hand takes it
                    Carry(false);
                    PlaceInRobe();
                    if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
                    break;
                case Phase.Reaching:   // desk: the empty hand goes to the chest
                {
                    float t = Ease(phaseTime / reachTime);
                    MoveHand(Vector3.Lerp(handFrom, ChestSpot + Facing * new Vector3(.04f, -.03f, 0), t),
                             Quaternion.Slerp(handFromRot, ChestHand, t));
                    PlaceInRobe();
                    if (phaseTime >= reachTime) Grab();
                    break;
                }
                case Phase.Pulling:    // desk: out of the robe and up in front of the view, opening
                {
                    float t = Ease(phaseTime / pullTime);
                    var target = HandForBook();
                    MoveHand(Vector3.Lerp(handFrom, target, t), Quaternion.Slerp(handFromRot, ReadingHand, t));
                    InHand();
                    if (phaseTime >= pullTime) Opened();
                    break;
                }
                case Phase.Held:
                    if (!headset) MoveHand(HandForBook(), ReadingHand);
                    InHand();
                    Carry(true);
                    break;
                case Phase.Returning:  // desk: the hand brings the closing book back to the chest
                {
                    float t = Ease(phaseTime / returnTime);
                    MoveHand(Vector3.Lerp(handFrom, ChestSpot + Facing * new Vector3(.04f, -.03f, 0), t),
                             Quaternion.Slerp(handFromRot, ChestHand, t));
                    InHand();
                    if (phaseTime >= returnTime) Release();
                    break;
                }
                case Phase.Releasing:  // the book back into the robe; at the desk the hand goes back to its rest
                {
                    Carry(false);
                    float fly = headset ? stowTime : .12f;
                    float t = Ease(phaseTime / fly);
                    RobePose(out var p, out var r);
                    root.SetPositionAndRotation(Vector3.Lerp(bookFrom, p, t), Quaternion.Slerp(bookFromRot, r, t));
                    if (!headset)
                    {
                        // From the chest back to where the team rig keeps the hand (posed this frame).
                        float h = Ease(phaseTime / returnTime);
                        MoveHand(Vector3.Lerp(handFrom, palm.position, h), Quaternion.Slerp(handFromRot, palm.rotation, h));
                    }
                    if (phaseTime >= Mathf.Max(fly, headset ? 0 : returnTime)) SetPhase(Phase.Robe);
                    break;
                }
            }
            // The runes on the pages breathe while it is open, faster, brighter and colder as mana fills it.
            float mana = Mathf.Clamp01(Glow);
            runePhase += dt * (3f + 9f * mana);
            float glow = open * (.75f + .25f * Mathf.Sin(runePhase));
            var tint = Color.Lerp(arcane, charged, mana);
            glowMat.SetColor("_TintColor", new Color(tint.r, tint.g, tint.b, Mathf.Clamp01(.6f * glow + .4f * mana * open)));
        }

        // ---------- taking and putting away ----------

        // The desk's 3 (GrimoireSummon): the book comes out by itself and goes back after the call. Stow also
        // puts it away when the staff is drawn (MageArms).
        public bool InRobe => phase == Phase.Robe;
        public void Bring() { if (phase == Phase.Robe && root && (blocked == null || !blocked())) Take(); }
        public void Stow() { if (phase == Phase.Held || phase == Phase.Pulling) PutAway(); }

        void Take()
        {
            Taking?.Invoke();
            inZone = false;
            if (headset || !palm) { Grab(); return; }
            HandStart();
            SetPhase(Phase.Reaching);
        }

        // The hand closes on the book's edge.
        void Grab()
        {
            if (handModel) TrailArt.Play(handModel, "Grip");
            sound?.Invoke("Open");
            buzz?.Invoke(.5f, .06f);
            Log("taken out of the robe");
            HandStart();
            if (headset || !palm) Opened();
            else SetPhase(Phase.Pulling);
        }

        // The book lies open: the fingers open under it.
        void Opened()
        {
            if (handModel) TrailArt.Play(handModel, "Open");
            SetPhase(Phase.Held);
        }

        void PutAway()
        {
            if (headset || !palm) { Release(); return; }
            HandStart();
            // The fingers close round the spine to carry it back.
            if (handModel) TrailArt.Play(handModel, "Grip");
            SetPhase(Phase.Returning);
        }

        // The hand opens; the book goes into the robe.
        void Release()
        {
            if (handModel) TrailArt.Play(handModel, "Open");
            bookFrom = root.position; bookFromRot = root.rotation;
            sound?.Invoke("Pop");
            buzz?.Invoke(.3f, .04f);
            Log("put back in the robe");
            HandStart();
            SetPhase(Phase.Releasing);
            Stowed?.Invoke();
        }

        void SetPhase(Phase p) { phase = p; phaseTime = 0; }

        // Where the hand is now: while this moves it (desk), its own last pose, which the team rig may already
        // have replaced this frame.
        void HandStart()
        {
            if (!palm) return;
            bool moving = !headset && phase != Phase.Robe;
            handFrom = moving ? handLast : palm.position;
            handFromRot = moving ? handLastRot : palm.rotation;
        }

        static float Ease(float t) => Mathf.SmoothStep(0, 1, Mathf.Clamp01(t));

        // Headset: while it is in the hand the book rides on the tracked palm, so it moves with the hand when the
        // rig updates the controller pose again just before rendering (a free object would trail it by a frame).
        void Carry(bool onHand)
        {
            var parent = onHand && headset ? palm : null;
            if (root.parent != parent) root.SetParent(parent, true);
        }

        // Desk only: the team rig poses the hand every frame; this frame's pose is replaced after it.
        void MoveHand(Vector3 position, Quaternion rotation)
        {
            if (headset || !palm) return;
            palm.SetPositionAndRotation(position, rotation);
            handLast = position; handLastRot = rotation;
        }

        // ---------- poses ----------

        Quaternion Facing
        {
            get
            {
                var f = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
                if (f.sqrMagnitude < 1e-4f) f = Vector3.ProjectOnPlane(body.forward, Vector3.up);
                return f.sqrMagnitude < 1e-4f ? Quaternion.identity : Quaternion.LookRotation(f.normalized);
            }
        }

        Vector3 ChestSpot => eye.position + Facing * chestPosition;
        Vector3 HoldSpot => eye.position + eye.rotation * deskHold;

        // Desk: where the hand goes so the book on it sits at HoldSpot (the book's offset from the palm is rigid:
        // measured by posing the hand there once).
        Vector3 HandForBook()
        {
            MoveHand(HoldSpot, ReadingHand);
            InHand();
            return HoldSpot - (root.position - HoldSpot);
        }

        // Desk hand poses. At the chest: the palm turned to the left against the book's spine, fingers up. Reading:
        // the palm up under the spine, turned to the eyes, fingers along the spine.
        Quaternion ChestHand => PalmPose(Facing * Vector3.left, Vector3.up);
        Quaternion ReadingHand
        {
            get
            {
                // Facing the eyes, leaned back deskLean so it rests on the hand (its top edge away from the eyes).
                var toEye = (eye.position - HoldSpot).normalized;
                var up = Vector3.ProjectOnPlane(Vector3.up, toEye).normalized;
                float lean = deskLean * Mathf.Deg2Rad;
                return PalmPose(toEye * Mathf.Cos(lean) + up * Mathf.Sin(lean), up * Mathf.Cos(lean) - toEye * Mathf.Sin(lean));
            }
        }

        // The palm's rotation that turns its inside to normal and its fingers along fingers.
        Quaternion PalmPose(Vector3 normal, Vector3 fingers)
        {
            HandFrame(out _, out var n, out var f, local: true);
            var model = Quaternion.LookRotation(f, n);
            return Quaternion.LookRotation(fingers.normalized, normal.normalized) * Quaternion.Inverse(model);
        }

        // The hand's knuckles, the inside of the palm (its normal) and the fingers' direction, read from the hand
        // model's bones (the fingers run along the palm's +Z, as for the team sword). local: in the palm's frame.
        void HandFrame(out Vector3 knuckles, out Vector3 normal, out Vector3 fingers, bool local = false)
        {
            if (fist != null)
            {
                fist.Knuckles(out knuckles, out var across);
                fingers = palm.forward;
                // A left hand: little finger → index crossed with the fingers points out of the palm.
                normal = Vector3.Cross(across, fingers).normalized;
            }
            else
            {
                knuckles = palm ? palm.position : HoldSpot;
                fingers = palm ? palm.forward : Vector3.up;
                normal = palm ? -palm.up : -eye.forward;
            }
            fingers = Vector3.ProjectOnPlane(fingers, normal).normalized;
            if (local && palm)
            {
                knuckles = palm.InverseTransformPoint(knuckles);
                normal = palm.InverseTransformDirection(normal);
                fingers = palm.InverseTransformDirection(fingers);
            }
        }

        // Closed, upright against the right breast, its covers flat to the chest (the stack of pages runs forward).
        void RobePose(out Vector3 position, out Quaternion rotation)
        {
            position = ChestSpot;
            // Local +X (the stack) forward, the pages reaching toward the middle of the chest.
            rotation = Facing * Quaternion.LookRotation(Vector3.left, Vector3.up);
        }

        void PlaceInRobe()
        {
            RobePose(out var p, out var r);
            root.SetPositionAndRotation(p, r);
        }

        // On the open hand: the back of the spine in the palm, the spine along the fingers, the pages facing out
        // of the palm. Closed, the book stands on its spine in the hand; opening, both halves fall open to the sides.
        void InHand()
        {
            HandFrame(out var knuckles, out var normal, out var fingers);
            // On the fingers, clear of them, far enough up them that their tips end under the book (MeasureHand).
            var surface = knuckles + fingers * handAlong + normal * handLift;
            var rotation = Quaternion.LookRotation(normal, fingers);
            root.SetPositionAndRotation(surface - rotation * new Vector3(0, 0, -Cover), rotation);
        }

        static readonly string[] FingerNames = { "Thumb", "Index", "Middle", "Ring", "Pinky" };

        // Each finger's last two joints in the team hand model ("Index.02.L", "Index.03.L", ...).
        void FindFingers(Transform hand)
        {
            if (!hand) return;
            var found = new System.Collections.Generic.Dictionary<string, Transform>();
            foreach (var t in hand.GetComponentsInChildren<Transform>(true)) found[t.name] = t;
            string side = hand.name.EndsWith("_L") ? ".L" : ".R";
            var mid = new System.Collections.Generic.List<Transform>();
            var end = new System.Collections.Generic.List<Transform>();
            var thumb = new System.Collections.Generic.List<bool>();
            foreach (var f in FingerNames)
                if (found.TryGetValue(f + ".02" + side, out var a) && found.TryGetValue(f + ".03" + side, out var b))
                {
                    mid.Add(a); end.Add(b); thumb.Add(f == "Thumb");
                }
            if (mid.Count < 4) return;
            fingerMid = mid.ToArray(); fingerEnd = end.ToArray(); isThumb = thumb.ToArray();
        }

        // Where the book sits on the hand, read from the finger joints as the hand model is posed now. Off the palm
        // past the highest joint (the Open pose bends the fingers a little toward the book, a fist a lot). Along
        // the fingers its bottom edge sits at edgeOnHand, so the palm shows below it, and never so low that the
        // fingertips pass its top edge (tipMargin). Without finger bones: palmSkin off the palm. Eased, so the book
        // does not jump while the hand's pose blends.
        void MeasureHand(float dt)
        {
            // The bottom edge at edgeOnHand from the knuckles: the spine's middle bookTop further up the fingers.
            float lift = palmSkin, along = bookTop + edgeOnHand;
            if (fingerMid != null && palm)
            {
                HandFrame(out var knuckles, out var normal, out var fingers);
                float high = float.MinValue, reachTip = float.MinValue;
                for (int i = 0; i < fingerMid.Length; i++)
                {
                    var a = fingerMid[i].position; var b = fingerEnd[i].position;
                    var tip = b + (b - a) * .85f;   // the last joint starts the fingertip, about this long
                    high = Mathf.Max(high, Mathf.Max(Vector3.Dot(a - knuckles, normal),
                        Mathf.Max(Vector3.Dot(b - knuckles, normal), Vector3.Dot(tip - knuckles, normal))));
                    if (!isThumb[i]) reachTip = Mathf.Max(reachTip, Vector3.Dot(tip - knuckles, fingers));
                }
                lift = Mathf.Max(palmSkin, high + fingerClearance);
                // Never so low that the fingertips pass the top edge.
                along = Mathf.Max(along, reachTip + tipMargin - bookTop);
            }
            float k = measured ? 1 - Mathf.Exp(-12f * dt) : 1;
            handLift = Mathf.Lerp(handLift, lift, k);
            handAlong = Mathf.Lerp(handAlong, along, k);
            measured = true;
        }

        // The book's top edge above its spine's middle. Run once built, while the book is still at the origin,
        // unturned; the halves turn about the spine (Y), which leaves it the same open or closed.
        float TopEdge()
        {
            float top = 0;
            foreach (var r in root.GetComponentsInChildren<Renderer>()) top = Mathf.Max(top, r.bounds.max.y - root.position.y);
            return top > 0 ? top : H * .5f;
        }

        // Each half turns on the spine: open, both lie flat (pages toward +Z); closed, they meet along +Z.
        void Hinge(float a)
        {
            float angle = 90f * (1 - a);
            leftHalf.localRotation = Quaternion.Euler(0, angle, 0);
            rightHalf.localRotation = Quaternion.Euler(0, -angle, 0);
        }

        // ---------- the book ----------

        const float W = .15f, H = .21f, Cover = .007f, Pages = .012f, Spine = .014f;

        void Build()
        {
            root = new GameObject("Mage grimoire").transform;
            var standard = Shader.Find("Standard");
            coverMat = new Material(standard ? standard : Shader.Find("Sprites/Default")) { color = leather };
            if (coverMat.HasProperty("_Glossiness")) coverMat.SetFloat("_Glossiness", .35f);
            pageMat = new Material(standard ? standard : Shader.Find("Sprites/Default")) { color = parchment };
            if (pageMat.HasProperty("_Glossiness")) pageMat.SetFloat("_Glossiness", .05f);
            gemMat = new Material(standard ? standard : Shader.Find("Sprites/Default")) { color = arcane };
            if (gemMat.HasProperty("_EmissionColor"))
            {
                gemMat.EnableKeyword("_EMISSION");
                gemMat.SetColor("_EmissionColor", arcane * 1.6f);
            }
            glowMat = BlinkFx.Additive(BlinkFx.CircleTexture);
            if (MeshyBook()) return;

            Box("Spine", root, new Vector3(0, 0, -Cover * .5f), new Vector3(Spine * 2 + Cover, H + .006f, Cover), coverMat);
            leftHalf = Half("Left half", -1);
            rightHalf = Half("Right half", 1);
            // The clasp gem on the front cover (the right half's outside).
            var gem = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            gem.name = "Gem";
            Destroy(gem.GetComponent<Collider>());
            gem.transform.SetParent(rightHalf, false);
            gem.transform.localPosition = new Vector3(W * .5f, 0, -Cover - .003f);
            gem.transform.localScale = new Vector3(.022f, .022f, .01f);
            Quiet(gem.GetComponent<MeshRenderer>(), gemMat);
            Hinge(0);
        }

        // The owner's Meshy spellbook, once built (Tools > Blade Trail > Mage > Build Grimoire From Meshy saves
        // Resources/LobbyMage/Grimoire): the same two halves turning on the spine, in its own look, with the
        // glowing runes laid on its pages. Without it, the box book below.
        bool MeshyBook()
        {
            var prefab = Resources.Load<GameObject>("LobbyMage/Grimoire");
            if (!prefab) return false;
            var book = Instantiate(prefab, root, false).transform;
            leftHalf = book.Find("Left half");
            rightHalf = book.Find("Right half");
            if (!leftHalf || !rightHalf)
            {
                Debug.LogWarning("[Mage] Grimoire: the Meshy book has no Left half / Right half; using the box book.");
                Destroy(book.gameObject);
                leftHalf = rightHalf = null;
                return false;
            }
            foreach (var half in new[] { leftHalf, rightHalf })
            {
                var spot = half.Find("Runes spot");
                if (spot) BlinkFx.Quad("Runes", spot, glowMat).transform.localRotation = Quaternion.Euler(0, 180, 0);
            }
            Hinge(0);
            return true;
        }

        // side -1: the left half (back cover), +1: the right half (front cover). Its pivot is on the spine's edge.
        Transform Half(string name, int side)
        {
            var half = new GameObject(name).transform;
            half.SetParent(root, false);
            half.localPosition = new Vector3(side * Spine, 0, 0);
            Box("Cover", half, new Vector3(side * W * .5f, 0, -Cover * .5f), new Vector3(W, H + .006f, Cover), coverMat);
            Box("Pages", half, new Vector3(side * (W * .5f - .003f), 0, Pages * .5f), new Vector3(W - .008f, H - .006f, Pages), pageMat);
            // A glowing circle of runes on the page (quads face -Z: turned to face +Z, the reader).
            var runes = BlinkFx.Quad("Runes", half, glowMat).transform;
            runes.localPosition = new Vector3(side * (W * .5f - .003f), 0, Pages + .0008f);
            runes.localRotation = Quaternion.Euler(0, 180, side * 15f);
            runes.localScale = Vector3.one * (W - .03f);
            return half;
        }

        static void Box(string name, Transform parent, Vector3 position, Vector3 size, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            Quiet(go.GetComponent<MeshRenderer>(), m);
        }

        static void Quiet(MeshRenderer r, Material m)
        {
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        void Log(string what) { if (log) Debug.Log("[Mage] Grimoire: " + what); }
    }
}
