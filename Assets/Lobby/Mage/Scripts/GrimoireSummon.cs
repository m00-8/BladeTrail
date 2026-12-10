using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace BladeTrail.Lobby.Mage
{
    // The grimoire's own magic: the ice golem (Resources/LobbyMage/IceGolem, built by MageGolemForge from the
    // owner's model, with its own animations).
    // Calling it: the book open in the left hand, the right hand empty (the staff on the back: the book and the
    // staff are never held together, MageArms), hold the open right hand over the pages. While it stays there the
    // pages burn brighter and colder, a ring of light fills round them and the hum and the buzz grow; take the
    // hand away and the ring drains. Full: a circle of frost opens on the ground in front of the player and the
    // golem rises out of it (its Summon, a strong buzz). Desk: hold Z with the book open (X), or hold 3, which
    // takes the book out and puts it back after the call.
    // Commanding it: while it stands, the staff in hand throws a line from its crystal. Point it at a foe and pull
    // the trigger (desk: look at it and press V): the golem walks up to that foe and smashes it with both fists
    // until it falls, then comes back beside the player. Pulled off a foe, the trigger stays the golem's: keep it
    // held and sweep the line onto one, or let go and pull again; another foe pulled on later takes the golem
    // off the first. While the line shows, the trigger does not blink. It picks no fights by itself. Its time up, it falls
    // (Death) and shatters. One at a time; a cooldown between calls.
    [DefaultExecutionOrder(50)]   // LateUpdate after the grimoire and the staff are posed for the frame
    public sealed class GrimoireSummon : MonoBehaviour
    {
        const string PrefabPath = "LobbyMage/IceGolem";

        [Tooltip("Golems at once, seconds each one lasts, and seconds between calls.")]
        public int maxGolems = 1;
        public float lifetime = 30f, cooldown = 12f;
        [Tooltip("Seconds of the hand over the pages to fill the book with mana, and seconds for a full book to drain once the hand leaves.")]
        public float fillTime = 3f, drainTime = 2f;
        [Tooltip("Headset: how far the right hand may be from the middle of the open pages, across them (m), and how high over them (m).")]
        public float handAcross = .17f, handAbove = .16f;
        [Tooltip("Where it rises, straight ahead of the player (m).")]
        public float front = 3f;
        [Tooltip("Where the golem keeps, from the player in the head's yaw frame (m): right, forward. Out of the way of the view.")]
        public Vector2 post = new Vector2(1.3f, 1.5f);
        [Tooltip("Its height (m), and its walking speed (m/s).")]
        public float golemHeight = 1.9f, walkSpeed = 2.2f;
        [Tooltip("Its body's radius on the ground (m): slimes and the golem never pass into each other closer than this plus the slime's own radius.")]
        public float bodyRadius = .5f;
        [Tooltip("Its entrance: seconds before it starts to rise (the circle opens, the ice spikes grow), and seconds to rise out of the ground.")]
        public float riseDelay = .5f, riseTime = 1f;
        [Tooltip("Turn the model on its own axis (degrees) if it comes out facing away.")]
        public float modelYaw;
        [Tooltip("Commands: how far the staff's line reaches (m), and how forgiving the pointing is (degrees beyond the foe's own size).")]
        public float commandRange = 30f, aimAssist = 6f;
        [Tooltip("Its blows: seconds between them, how far its fist reaches beyond the foe's edge (m), " +
                 "how far from the player it will follow a foe (m), and its speed when it goes for one (m/s).")]
        public float attackEvery = 2f, reach = 1.1f, leash = 36f, chargeSpeed = 4f;
        public int damage = 25;
        [Tooltip("When in the Attack animation the fist lands (0-1).")]
        [Range(0, 1)] public float releaseAt = .45f;
        public Color frost = new Color32(130, 205, 255, 255);
        public Color core = new Color(.9f, .97f, 1f);
        public bool log = true;

        Grimoire book;
        StaffCaster staff;
        Transform body, eye, rightPalm;
        bool headset;
        Func<bool> blocked, handFree, staffReady;
        Action<string> sound;
        Action<float, float> buzzLeft, buzzRight;
        InputAction trigger;
        float readyAt;
        bool warned;
        // Calling: the mana in the book (0-1), the hand on it, a full book waiting for the hand to leave before
        // it fills again, the desk's hand reaching over the pages (0-1), the desk's 3 (a book it took out goes back).
        float mana, pulseAt, deskReach, stowAt;
        bool handOn, spent, quick;
        // Commanding: the foe under the staff's line, a trigger pulled while the line showed and still down (it
        // orders the first foe the line sweeps onto), and a trigger that gave an order and is still down.
        FieldSlime aimed;
        bool triggerArmed, triggerTaken;
        float lineFlash;
        GameObject prefab;
        readonly List<Golem> golems = new List<Golem>();
        Material circleMat;

        public int Count => golems.Count;
        public float CooldownLeft => Mathf.Max(0, readyAt - Time.unscaledTime);
        public float Mana => mana;
        // The staff's trigger belongs to the golem while its command line shows (a golem stands, the staff in hand),
        // and while a trigger pulled for it is still down. The blink (same trigger) waits meanwhile (MageArms).
        public bool HoldsTrigger => triggerTaken || triggerArmed || aimed != null || (aimRoot && aimRoot.activeSelf);
        // The golem's command line shows (along the staff, from its crystal).
        public bool Commanding => aimRoot && aimRoot.activeSelf;

        // rightPalm: the hand that pours the mana (the desk moves it over the pages). handFree: that hand holds
        // nothing (the staff on the back). staffReady: the staff is in hand and free to point.
        public void Setup(Grimoire book, StaffCaster staff, Transform body, Transform eye, bool headset, Func<bool> blocked,
            Action<string> sound, Action<float, float> buzzLeft, Action<float, float> buzzRight,
            Transform rightPalm, Func<bool> handFree, Func<bool> staffReady)
        {
            this.book = book; this.staff = staff; this.body = body; this.eye = eye; this.headset = headset;
            this.blocked = blocked; this.sound = sound; this.buzzLeft = buzzLeft; this.buzzRight = buzzRight;
            this.rightPalm = rightPalm; this.handFree = handFree; this.staffReady = staffReady;
            if (headset && trigger == null)
            {
                // The staff hand's trigger, on the same OpenXR paths as the blink (StaffBlink).
                trigger = new InputAction("Mage golem command", InputActionType.Button, "<XRController>{RightHand}/triggerPressed");
                trigger.AddBinding("<XRController>{RightHand}/trigger");
                trigger.Enable();
            }
            if (!manaRoot) BuildMana();
            if (!aimRoot) BuildAim();
        }

        void OnDestroy()
        {
            if (trigger != null) { trigger.Disable(); trigger.Dispose(); }
            foreach (var g in golems) if (g.root) Destroy(g.root.gameObject);
            if (manaRoot) Destroy(manaRoot);
            if (aimRoot) Destroy(aimRoot);
            if (orderMark) Destroy(orderMark.gameObject);
            foreach (var m in new[] { circleMat, ringMat, lineMat, aimMarkMat, orderMarkMat }) if (m) Destroy(m);
            if (book) book.Glow = 0;
        }

        void Update()
        {
            if (!book || !eye) return;
            Call(Time.unscaledDeltaTime);
            Order();
            Tend(Time.deltaTime);
        }

        void LateUpdate()
        {
            // The animation has moved the bones: keep the walk on the spot (Tend moves the golem itself).
            foreach (var g in golems)
            {
                if (!g.root || !g.rootBone) continue;
                var p = g.rootBone.localPosition;
                g.rootBone.localPosition = new Vector3(g.rootHome.x, p.y, g.rootHome.z);
            }
            if (!book || !eye) return;
            DeskHand();
            Aim();
            Marks();
        }

        // ---------- calling: mana from the empty hand into the open book ----------

        void Call(float dt)
        {
            bool free = handFree == null || handFree();
            bool open = book.Ready && (blocked == null || !blocked());
            bool on;
            if (headset) on = open && free && rightPalm && OverPages(rightPalm.position);
            else
            {
                var k = Keyboard.current;
                bool focused = k != null && Application.isFocused;
                bool three = focused && (k.digit3Key.isPressed || k.numpad3Key.isPressed);
                // 3 (like the team's skill keys): the book comes out by itself while it is held, and goes back
                // after the call, or when 3 is let go before the book is full.
                if (focused && (k.digit3Key.wasPressedThisFrame || k.numpad3Key.wasPressedThisFrame))
                {
                    if (golems.Count >= maxGolems || CooldownLeft > 0) Refuse();
                    else if (book.InRobe && (blocked == null || !blocked())) { book.Bring(); quick = true; }
                }
                if (quick && !three) { quick = false; if (stowAt <= 0) book.Stow(); }
                bool held = focused && (k.zKey.isPressed || three);
                deskReach = Mathf.MoveTowards(deskReach, held && open && free ? 1 : 0, dt / .25f);
                on = deskReach >= 1;
            }

            if (on && !handOn)
            {
                if (golems.Count >= maxGolems || CooldownLeft > 0) Refuse();
                else buzzRight?.Invoke(.25f, .04f);   // a light tap: the hand is on the pages
            }
            handOn = on;
            if (!on) spent = false;
            bool filling = on && !spent && golems.Count < maxGolems && CooldownLeft <= 0;
            mana = filling ? Mathf.Min(1, mana + dt / Mathf.Max(.1f, fillTime)) : Mathf.Max(0, mana - dt / Mathf.Max(.1f, drainTime));
            if (!book.Held) mana = 0;   // put away: the mana goes with it
            // The buzz grows with the mana, in both hands (the book's and the pouring one).
            if (filling && Time.unscaledTime >= pulseAt)
            {
                pulseAt = Time.unscaledTime + .1f;
                buzzRight?.Invoke(.1f + .6f * mana, .12f);
                buzzLeft?.Invoke(.06f + .4f * mana, .12f);
            }
            if (mana >= 1) { mana = 0; spent = true; Summon(); }
            if (stowAt > 0 && Time.unscaledTime >= stowAt) { stowAt = 0; book.Stow(); }
            ShowMana(filling);
        }

        // Headset: the hand over the open pages, near their middle, not under them.
        bool OverPages(Vector3 hand)
        {
            var d = hand - book.PageCenter;
            var n = book.PageNormal;
            float above = Vector3.Dot(d, n);
            var across = d - n * above;
            return above > -.05f && above < handAbove && across.magnitude < handAcross;
        }

        void Refuse()
        {
            if (golems.Count >= maxGolems) Log("the golem is already here");
            else Log("not ready (" + CooldownLeft.ToString("0.0") + " s)");
            buzzRight?.Invoke(.15f, .03f);
        }

        // The book is full: the mana bursts out of the pages and the golem rises in front of the player.
        void Summon()
        {
            if (!prefab) prefab = Resources.Load<GameObject>(PrefabPath);
            if (!prefab)
            {
                if (!warned) Debug.LogWarning("[Mage] Resources/" + PrefabPath + " is missing: run Tools > Blade Trail > Mage > Build Ice Golem Summon.");
                warned = true;
                buzzRight?.Invoke(.15f, .03f);
                return;
            }
            readyAt = Time.unscaledTime + cooldown;
            golems.Add(MakeGolem(Front()));
            sound?.Invoke("GolemSummon");   // Resources/LobbyMage/Sounds, timed to the entrance (rise at .5 s, burst at 1.5 s)
            buzzLeft?.Invoke(1f, .35f);
            buzzRight?.Invoke(1f, .35f);
            var kit = TrialFx.Create("Grimoire release");
            kit.Burst(book.PageCenter, core, frost, 26, .9f);
            Destroy(kit.gameObject, 1.5f);
            if (quick) { quick = false; stowAt = Time.unscaledTime + .6f; }
            Log("ice golem summoned");
        }

        // Desk: while Z (or 3) is held the right hand reaches over the open pages, palm down onto them. The team rig
        // poses the hand every frame (TrailDesktop); this replaces that pose afterwards.
        void DeskHand()
        {
            if (headset || !rightPalm || deskReach <= 0 || !book.Held) return;
            var n = book.PageNormal;
            var up = Vector3.ProjectOnPlane(book.PageUp, n);
            if (up.sqrMagnitude < 1e-6f) return;
            // The team hands lie palm down (-Y), fingers along +Z: the palm onto the pages, the fingers up them.
            var turn = Quaternion.LookRotation(up.normalized, n);
            float t = Mathf.SmoothStep(0, 1, deskReach);
            rightPalm.SetPositionAndRotation(Vector3.Lerp(rightPalm.position, book.PageCenter + n * .065f, t),
                                             Quaternion.Slerp(rightPalm.rotation, turn, t));
        }

        // ---------- the mana, seen, heard and felt ----------

        GameObject manaRoot;
        LineRenderer ring;
        Light manaLight;
        ParticleSystem motes;
        AudioSource hum;
        Material ringMat;
        float ringSpin;
        static AudioClip humClip;

        void BuildMana()
        {
            manaRoot = new GameObject("Grimoire mana");
            ringMat = BlinkFx.Additive(BlinkFx.FlowTexture);
            ring = new GameObject("Mana ring").AddComponent<LineRenderer>();
            ring.transform.SetParent(manaRoot.transform, false);
            ring.sharedMaterial = ringMat;
            ring.useWorldSpace = false; ring.positionCount = 0;
            ring.textureMode = LineTextureMode.Tile;
            ring.numCapVertices = 3;
            ring.shadowCastingMode = ShadowCastingMode.Off; ring.receiveShadows = false;
            manaLight = new GameObject("Mana light").AddComponent<Light>();
            manaLight.transform.SetParent(manaRoot.transform, false);
            manaLight.transform.localPosition = new Vector3(0, 0, .06f);
            manaLight.type = LightType.Point; manaLight.color = frost; manaLight.range = .9f; manaLight.intensity = 0;
            manaLight.shadows = LightShadows.None;
            // Motes rising off the pages (the circle they start from turned flat onto the page).
            motes = BlinkFx.Motes(manaRoot.transform, frost, core, .09f);
            motes.transform.localRotation = Quaternion.Euler(90, 0, 0);
            var em = motes.emission; em.rateOverTime = 0;
            hum = manaRoot.AddComponent<AudioSource>();
            hum.clip = Hum(); hum.loop = true; hum.playOnAwake = false;
            hum.spatialBlend = .5f; hum.minDistance = 1f; hum.maxDistance = 10f; hum.volume = 0;
            manaRoot.SetActive(false);
        }

        // The runes brighten (Grimoire.Glow), a ring of cold light fills round the pages clockwise from the top,
        // a light and motes rise off them, and a hum swells and climbs.
        void ShowMana(bool filling)
        {
            book.Glow = mana;
            bool show = mana > 0 || filling;
            if (manaRoot.activeSelf != show) manaRoot.SetActive(show);
            if (!show) return;
            manaRoot.transform.SetPositionAndRotation(book.PageCenter, Quaternion.LookRotation(book.PageNormal, book.PageUp));
            float dt = Time.unscaledDeltaTime;
            ringSpin += dt * (40f + 200f * mana);
            float pulse = .8f + .2f * Mathf.Sin(ringSpin * .15f);
            int count = Mathf.Max(2, Mathf.CeilToInt(64 * mana) + 1);
            ring.positionCount = count;
            const float r = .12f;
            for (int i = 0; i < count; i++)
            {
                float a = Mathf.PI * .5f - mana * Mathf.PI * 2 * i / (count - 1);
                ring.SetPosition(i, new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, .02f));
            }
            var c = new Color(frost.r, frost.g, frost.b, Mathf.Clamp01(.35f + .65f * mana) * pulse);
            ring.startColor = ring.endColor = c;
            ring.widthMultiplier = .008f + .012f * mana;
            ringMat.mainTextureOffset = new Vector2(-ringSpin * .02f, 0);
            manaLight.intensity = 3f * mana * pulse;
            var em = motes.emission; em.rateOverTime = filling ? 10 + 70 * mana : 0;
            if (!hum.isPlaying) hum.Play();
            hum.volume = Mathf.Clamp01(.08f + .7f * mana) * (filling ? 1 : .6f);
            hum.pitch = .75f + .75f * mana;
        }

        // A low two-second loop made here: a drone on 110 Hz with its fifth and a beating octave, and a shimmer
        // that trembles four times a second. Every part completes whole cycles, so it loops without a click.
        static AudioClip Hum()
        {
            if (humClip) return humClip;
            const int rate = 44100, length = rate * 2;
            var data = new float[length];
            const float tau = Mathf.PI * 2;
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / rate;
                float s = .5f * Mathf.Sin(tau * 110f * t) + .3f * Mathf.Sin(tau * 165f * t) + .2f * Mathf.Sin(tau * 220.5f * t)
                        + .12f * Mathf.Sin(tau * 441f * t) * (.5f + .5f * Mathf.Sin(tau * 4f * t));
                data[i] = s * .35f;
            }
            humClip = AudioClip.Create("Grimoire mana hum", length, 1, rate, false);
            humClip.SetData(data, 0);
            return humClip;
        }

        // ---------- commanding: the staff's line ----------

        GameObject aimRoot;
        LineRenderer line;
        Transform aimMark, orderMark;
        Material lineMat, aimMarkMat, orderMarkMat;
        float markSpin;

        void BuildAim()
        {
            aimRoot = new GameObject("Golem command line");
            lineMat = BlinkFx.Additive(BlinkFx.FlowTexture);
            lineMat.SetColor("_TintColor", Color.white);
            line = aimRoot.AddComponent<LineRenderer>();
            line.sharedMaterial = lineMat;
            line.useWorldSpace = true; line.positionCount = 2;
            line.textureMode = LineTextureMode.Stretch;
            line.numCapVertices = 3;
            line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
            aimMarkMat = BlinkFx.Additive(BlinkFx.CircleTexture);
            orderMarkMat = BlinkFx.Additive(BlinkFx.CircleTexture);
            aimMark = BlinkFx.Quad("Pointed foe", aimRoot.transform, aimMarkMat).transform;
            orderMark = BlinkFx.Quad("Golem's foe", null, orderMarkMat).transform;   // shown with the line put away too
            orderMark.gameObject.SetActive(false);
            aimRoot.SetActive(false);
        }

        // The golem that can take orders: risen or rising, not falling.
        Golem Standing()
        {
            foreach (var g in golems) if (g.root && g.diedAt < 0) return g;
            return null;
        }

        // While a golem stands and the staff is in hand: a line from the crystal along the staff (desk: from the
        // crystal to where the view looks), bright and cold on a foe, a ring under it.
        void Aim()
        {
            aimed = null;
            bool show = Standing() != null && staff && staff.gameObject.activeInHierarchy && (staffReady == null || staffReady());
            if (!show) { if (aimRoot.activeSelf) aimRoot.SetActive(false); return; }
            var from = staff.tip ? staff.tip.position : staff.transform.position;
            var origin = headset ? from : eye.position;
            var dir = headset ? staff.Aim : eye.forward;   // the staff's aim, held still through a flick
            aimed = Pick(origin, dir);
            Vector3 end;
            if (aimed) end = Center(aimed);
            else if (Physics.Raycast(origin, dir, out var hit, commandRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                     && !hit.transform.IsChildOf(body) && !hit.transform.IsChildOf(staff.transform))
                end = hit.point;
            else end = origin + dir * 6f;
            if (!aimRoot.activeSelf) aimRoot.SetActive(true);

            bool on = aimed;
            float dt = Time.unscaledDeltaTime;
            lineFlash = Mathf.MoveTowards(lineFlash, 0, dt * 3f);
            line.SetPosition(0, from);
            line.SetPosition(1, end);
            var tint = on ? frost : core;
            line.startColor = new Color(core.r, core.g, core.b, on ? .95f : .55f);
            line.endColor = new Color(tint.r, tint.g, tint.b, on ? 1f : .2f);
            line.widthMultiplier = (on ? .022f : .012f) + .03f * lineFlash;
            lineMat.mainTextureOffset = new Vector2(-Time.unscaledTime * 2.5f, 0);
            lineMat.mainTextureScale = new Vector2(Mathf.Max(1, Vector3.Distance(from, end) * 1.5f), 1);

            aimMark.gameObject.SetActive(on);
            if (on)
            {
                markSpin += dt;
                aimMark.position = aimed.transform.position + Vector3.up * .05f;
                aimMark.rotation = Quaternion.Euler(90, markSpin * 60f, 0);
                aimMark.localScale = Vector3.one * (aimed.HitRadius * 2 + .5f) * (1 + .05f * Mathf.Sin(markSpin * 8f));
                aimMarkMat.SetColor("_TintColor", new Color(core.r, core.g, core.b, .55f));
            }
        }

        // The live foe nearest the line, within its reach, its own size plus aimAssist off the line.
        FieldSlime Pick(Vector3 origin, Vector3 dir)
        {
            Refresh();
            FieldSlime best = null;
            float bestScore = 1;
            foreach (var slime in slimes)
            {
                if (!slime || !slime.Alive) continue;
                var to = Center(slime) - origin;
                float d = to.magnitude;
                if (d > commandRange || d < .3f) continue;
                float allow = Mathf.Atan2(Mathf.Max(slime.AimSize, .3f), d) * Mathf.Rad2Deg + aimAssist;
                float score = Vector3.Angle(dir, to) / allow;
                if (score < bestScore) { bestScore = score; best = slime; }
            }
            return best;
        }

        static Vector3 Center(FieldSlime slime) => slime.transform.position + Vector3.up * slime.AimHeight;

        // The trigger (desk: V) on a foe sends every standing golem after it.
        void Order()
        {
            bool down, pressed;
            if (headset)
            {
                down = trigger != null && trigger.IsPressed();
                pressed = trigger != null && trigger.WasPressedThisFrame();
            }
            else
            {
                var k = Keyboard.current;
                bool focused = k != null && Application.isFocused;
                down = focused && k.vKey.isPressed;
                pressed = focused && k.vKey.wasPressedThisFrame;
            }
            if (!down) triggerTaken = triggerArmed = false;
            bool lineShown = aimRoot && aimRoot.activeSelf;
            if (pressed && lineShown && !triggerTaken)
            {
                triggerArmed = true;
                if (!aimed) { buzzRight?.Invoke(.12f, .03f); Log("no foe under the line: keep the trigger held and sweep onto one"); }
            }
            // Pulled on a foe, or held since a pull and now swept onto one. Once per pull.
            if (!triggerArmed || triggerTaken || !aimed || !aimed.Alive) return;
            var target = aimed;
            Golem first = null;
            foreach (var g in golems)
            {
                if (!g.root || g.diedAt >= 0) continue;
                g.prey = target;
                if (first == null) first = g;
            }
            if (first == null) return;
            triggerTaken = true;
            lineFlash = 1;
            sound?.Invoke("Select");
            Heavy("GolemCrumble", first.chest.position, .55f, .5f);   // it answers with a grind of ice
            buzzRight?.Invoke(.6f, .1f);
            Log("ordered at a " + target.Kind + " slime " + Flat(target.transform.position - first.root.position).magnitude.ToString("0.0") + " m away");
        }

        // A cold ring turning under the foe a golem is after.
        void Marks()
        {
            var g = Standing();
            var prey = g != null ? g.prey : null;
            bool show = prey && prey.Alive;
            if (orderMark.gameObject.activeSelf != show) orderMark.gameObject.SetActive(show);
            if (!show) return;
            float t = Time.unscaledTime;
            orderMark.position = prey.transform.position + Vector3.up * .04f;
            orderMark.rotation = Quaternion.Euler(90, -t * 90f, 0);
            orderMark.localScale = Vector3.one * (prey.HitRadius * 2 + .8f);
            orderMarkMat.SetColor("_TintColor", new Color(frost.r, frost.g, frost.b, .6f + .25f * Mathf.Sin(t * 6f)));
        }

        // ---------- where it stands ----------

        Quaternion Facing
        {
            get
            {
                var f = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
                return f.sqrMagnitude < 1e-4f ? Quaternion.LookRotation(Vector3.ProjectOnPlane(body.forward, Vector3.up) + Vector3.forward * 1e-3f)
                                              : Quaternion.LookRotation(f.normalized);
            }
        }

        // Beside the player, forward and to the right, on the ground.
        Vector3 Post()
        {
            var p = new Vector3(eye.position.x, body.position.y, eye.position.z) + Facing * new Vector3(post.x, 0, post.y);
            return Ground(p);
        }

        // Where it rises: on the ground straight ahead of the player.
        Vector3 Front()
        {
            var p = new Vector3(eye.position.x, body.position.y, eye.position.z) + Facing * new Vector3(0, 0, front);
            return Ground(p);
        }

        Vector3 Ground(Vector3 p)
        {
            float floor = body.position.y;
            if (Physics.Raycast(new Vector3(p.x, floor + 1.5f, p.z), Vector3.down, out var hit, 4f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && !hit.collider.GetComponentInParent<FieldSlime>()
                && !hit.collider.transform.IsChildOf(body))
                floor = hit.point.y;
            return new Vector3(p.x, floor, p.z);
        }

        // ---------- the golem ----------

        sealed class Golem
        {
            public Transform root, model, hand, chest, rootBone, circle;
            public Vector3 rootHome;
            public Animation anim;
            public string idle, walk, summon, attack, death;
            public Light lamp;
            public float born, formedAt, nextAttack, attackAt = -1, diedAt = -1;
            public bool thrown, walking, settled;
            public FieldSlime prey;
            // The entrance.
            public TrialFx kit;
            public Vector3 modelHome;
            public float riseAt, riseEnd, flash;
            public bool shown, risen;
            public Renderer[] skins;
            public Transform pillar;
            public readonly List<Transform> spikes = new List<Transform>();
        }

        Golem MakeGolem(Vector3 at)
        {
            if (!circleMat) circleMat = BlinkFx.Additive(BlinkFx.CircleTexture);
            var kit = TrialFx.Create("Ice golem");
            var g = new Golem { root = kit.transform, kit = kit, born = Time.time };
            g.root.position = at;
            g.root.rotation = Facing * Quaternion.Euler(0, 180, 0);   // rises facing the player, then turns to the field

            // The circle on the ground (a quad facing up).
            g.circle = BlinkFx.Quad("Summoning circle", g.root, circleMat).transform;
            g.circle.localPosition = Vector3.up * .03f;
            g.circle.localRotation = Quaternion.Euler(90, 0, 0);
            g.circle.localScale = Vector3.one * .01f;

            var go = Instantiate(prefab, g.root);
            go.name = "Ice golem model";
            foreach (var c in go.GetComponentsInChildren<Collider>()) c.enabled = false;   // keeps clear of the player's rays
            g.model = go.transform;
            g.model.localPosition = Vector3.zero;
            g.model.localRotation = Quaternion.Euler(0, modelYaw, 0);
            Fit(g);
            // Hidden under the ground until it rises (Rise).
            g.modelHome = g.model.localPosition;
            g.model.localPosition = g.modelHome + Vector3.down * golemHeight * 1.05f;
            g.skins = go.GetComponentsInChildren<Renderer>();
            foreach (var r in g.skins) r.enabled = false;
            g.riseAt = g.born + riseDelay;
            g.riseEnd = g.riseAt + riseTime;

            g.hand = Find(g.model, "Hand.R") ?? Find(g.model, "Forearm.R") ?? g.model;
            g.chest = Find(g.model, "Chest") ?? g.model;
            g.rootBone = Find(g.model, "Root");
            if (g.rootBone) g.rootHome = g.rootBone.localPosition;

            g.anim = go.GetComponent<Animation>();
            if (g.anim)
            {
                g.anim.cullingType = AnimationCullingType.AlwaysAnimate;
                g.idle = Clip(g.anim, "Idle"); g.walk = Clip(g.anim, "Walk"); g.summon = Clip(g.anim, "Summon");
                g.attack = Clip(g.anim, "Attack"); g.death = Clip(g.anim, "Death");
                foreach (var n in new[] { g.idle, g.walk }) if (n != null) g.anim[n].wrapMode = WrapMode.Loop;
                foreach (var n in new[] { g.summon, g.attack, g.death }) if (n != null) g.anim[n].wrapMode = WrapMode.ClampForever;
                Log("clips: idle " + g.idle + ", walk " + g.walk + ", summon " + g.summon + ", attack " + g.attack + ", death " + g.death);
            }
            else Debug.LogWarning("[Mage] The ice golem has no Animation: it will stand still. Rebuild it (Tools > Blade Trail > Mage > Build Ice Golem Summon).");
            g.formedAt = Mathf.Max(g.riseEnd, g.riseAt + Length(g, g.summon, 1.2f)) + .1f;
            g.nextAttack = g.formedAt + .3f;

            // A cold light from its chest.
            g.lamp = new GameObject("Frost light").AddComponent<Light>();
            g.lamp.transform.SetParent(g.chest, false);
            g.lamp.type = LightType.Point; g.lamp.color = frost; g.lamp.range = 3.5f; g.lamp.intensity = 0;
            g.lamp.shadows = LightShadows.None; g.lamp.renderMode = LightRenderMode.ForceVertex;

            kit.Burst(at + Vector3.up * .2f, core, frost, 16, .5f);
            Entrance(g, at);
            return g;
        }

        // A ring of ice spikes breaking out of the circle, and a pale pillar of light the golem rises through.
        void Entrance(Golem g, Vector3 at)
        {
            var kit = g.kit;
            var up = g.root.up;
            const int count = 8;
            for (int i = 0; i < count; i++)
            {
                float a = (i + .5f) * 360f / count + UnityEngine.Random.Range(-12f, 12f);
                var outward = Quaternion.AngleAxis(a, up) * g.root.forward;
                var foot = at + outward * UnityEngine.Random.Range(.75f, .95f);
                var dir = Quaternion.AngleAxis(UnityEngine.Random.Range(18f, 32f), Vector3.Cross(up, outward)) * up;
                float length = UnityEngine.Random.Range(.45f, .8f), width = UnityEngine.Random.Range(.08f, .13f);
                var spike = kit.Shape(PrimitiveType.Cube, foot, Vector3.zero, new Color(frost.r, frost.g, frost.b, .85f), g.root);
                spike.rotation = Quaternion.LookRotation(dir) * Quaternion.Euler(90, 45, 0);
                float delay = UnityEngine.Random.Range(0f, .25f);
                var s = spike;
                kit.Animate(delay + .3f, p =>
                {
                    if (!s) return;
                    float k = Mathf.Clamp01((p * (delay + .3f) - delay) / .3f);
                    k = 1 - (1 - k) * (1 - k);
                    s.localScale = new Vector3(width, length * k, width);
                    s.position = foot + dir * length * k * .5f;
                });
                g.spikes.Add(spike);
            }
            g.pillar = kit.Shape(PrimitiveType.Cylinder, at, new Vector3(1.3f, 0, 1.3f), new Color(frost.r, frost.g, frost.b, 0), g.root);
        }

        // The golem rises out of the ground through the pillar of light, playing its summon; at the top the ice
        // spikes shatter in a flash.
        void Rise(Golem g, float now, float dt)
        {
            if (g.risen) return;
            if (!g.shown && now >= g.riseAt)
            {
                g.shown = true;
                foreach (var r in g.skins) if (r) r.enabled = true;
                Restart(g, g.summon ?? g.idle, 0);
            }
            float t = Mathf.Clamp01((now - g.riseAt) / Mathf.Max(riseTime, .01f));
            float e = 1 - Mathf.Pow(1 - t, 3);
            g.model.localPosition = g.modelHome + Vector3.down * golemHeight * 1.05f * (1 - e);

            // The pillar: up before the golem, gone as it arrives.
            if (g.pillar)
            {
                float open = Mathf.Clamp01((now - g.born) / Mathf.Max(riseDelay, .01f));
                float fade = 1 - Mathf.Clamp01((now - g.riseEnd + .1f) / .35f);
                float h = 3.2f * open;
                g.pillar.localScale = new Vector3(1.3f * (1 - .3f * t), h * .5f, 1.3f * (1 - .3f * t));
                g.pillar.position = g.root.position + g.root.up * h * .5f;
                var m = g.pillar.GetComponent<Renderer>().sharedMaterial;
                m.color = new Color(frost.r, frost.g, frost.b, .28f * open * fade * (.85f + .15f * Mathf.Sin(now * 30f)));
            }
            if (t < 1) return;

            g.risen = true;
            g.flash = 1;
            g.kit.Burst(g.root.position + g.root.up * golemHeight * .45f, core, frost, 30, 1.3f);
            foreach (var s in g.spikes)
            {
                if (!s) continue;
                g.kit.Burst(s.position, core, frost, 5, .35f);
                Destroy(s.gameObject);
            }
            g.spikes.Clear();
            if (g.pillar) Destroy(g.pillar.gameObject, .4f);
            buzzLeft?.Invoke(.9f, .25f);   // it stands: a strong shake in both hands
            buzzRight?.Invoke(.9f, .25f);
        }

        // Scales the model to golemHeight with its feet on the root.
        void Fit(Golem g)
        {
            if (!Bounds(g.model, out var b) || b.size.y < 1e-3f) return;
            g.model.localScale *= golemHeight / b.size.y;
            if (Bounds(g.model, out b)) g.model.position += Vector3.up * (g.root.position.y - b.min.y);
        }

        static bool Bounds(Transform t, out Bounds b)
        {
            b = default;
            bool any = false;
            foreach (var r in t.GetComponentsInChildren<Renderer>())
            {
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any;
        }

        static Transform Find(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var f = Find(c, name); if (f) return f; }
            return null;
        }

        // The take's name in the Animation ("Idle", or "Armature|Idle" and the like).
        static string Clip(Animation anim, string name)
        {
            string loose = null;
            foreach (AnimationState s in anim)
            {
                if (s.name == name) return s.name;
                if (loose == null && s.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) loose = s.name;
            }
            return loose;
        }

        static float Length(Golem g, string clip, float fallback) => g.anim && clip != null ? g.anim[clip].length : fallback;

        static void Play(Golem g, string clip, float fade)
        {
            if (!g.anim || clip == null) return;
            if (fade <= 0) g.anim.Play(clip);
            else g.anim.CrossFade(clip, fade);
        }

        static void Restart(Golem g, string clip, float fade)
        {
            if (!g.anim || clip == null) return;
            g.anim[clip].time = 0;
            g.anim.CrossFade(clip, fade);
        }

        // ---------- each frame ----------

        void Tend(float dt)
        {
            if (dt <= 0) return;
            Knockback(dt);
            float now = Time.time;
            for (int i = golems.Count - 1; i >= 0; i--)
            {
                var g = golems[i];
                if (!g.root) { golems.RemoveAt(i); continue; }
                float age = now - g.born;

                if (g.diedAt >= 0) { Falling(g, now); if (!g.root) golems.RemoveAt(i); continue; }
                if (age >= lifetime) { Die(g, now); continue; }

                Rise(g, now, dt);
                bool formed = now >= g.formedAt;
                bool striking = g.attackAt >= 0;

                // Goes for the foe the staff sent it after (Order) until that one falls or the player leaves it far
                // behind, else keeps its post beside the player. It picks no fights by itself.
                if (g.prey && (!g.prey.Alive || Flat(g.prey.transform.position - eye.position).sqrMagnitude > leash * leash))
                {
                    Log(g.prey.Alive ? "its foe is too far from the player: back to its post" : "its foe is down: back to its post");
                    g.prey = null;
                }
                Vector3 aim = default;
                FieldSlime prey = null;
                bool hunting = false;
                if (formed && g.prey)
                {
                    prey = g.prey; aim = Center(prey); hunting = true;
                }
                float gap = hunting ? Flat(aim - g.root.position).magnitude - prey.HitRadius : 0;
                bool inReach = hunting && gap <= reach;

                // Walks to its post or charges up to its prey; stands still to strike.
                float moved = 0;
                var post = Post();
                if (formed && !striking)
                {
                    Vector3 flat;
                    float speed;
                    if (hunting)
                    {
                        // Up to the slime, stopping with it at arm's length.
                        flat = Flat(aim - g.root.position);
                        flat = flat.normalized * Mathf.Max(0, gap - reach * .7f);
                        speed = chargeSpeed;
                    }
                    else
                    {
                        flat = Flat(post - g.root.position);
                        if (flat.magnitude <= (g.walking ? .25f : .7f)) flat = Vector3.zero;
                        // Left far behind (a blink): it hurries to catch up.
                        speed = flat.magnitude > 6f ? walkSpeed * 2.5f : walkSpeed;
                    }
                    if (flat.sqrMagnitude > 1e-6f)
                    {
                        var step = Vector3.ClampMagnitude(flat, speed * dt);
                        g.root.position += step;
                        moved = step.magnitude;
                    }
                    var p = g.root.position;
                    p.y = Mathf.Lerp(p.y, Ground(p).y, 1 - Mathf.Exp(-8f * dt));
                    g.root.position = p;
                }
                if (g.shown) Separate(g);
                Vector3 heading;
                if (hunting) heading = aim - g.root.position;
                else if (moved > 0) heading = post - g.root.position;
                else heading = Facing * Vector3.forward;
                heading.y = 0;
                if (formed && heading.sqrMagnitude > 1e-4f)
                    g.root.rotation = Quaternion.Slerp(g.root.rotation, Quaternion.LookRotation(heading.normalized), 1 - Mathf.Exp(-5f * dt));

                // Idle or walk, once it has risen.
                if (formed && !striking)
                {
                    bool walk = moved > 0;
                    if (!g.settled || walk != g.walking) Play(g, walk ? g.walk ?? g.idle : g.idle, .25f);
                    g.walking = walk;
                    g.settled = true;
                }

                // Strikes once its prey is in reach and in front of it.
                if (inReach && !striking && now >= g.nextAttack &&
                    Vector3.Angle(g.root.forward, Flat(aim - g.root.position)) < 35f)
                {
                    g.attackAt = now; g.thrown = false; g.walking = false; g.settled = false;
                    Restart(g, g.attack ?? g.idle, .12f);
                }
                if (g.attackAt >= 0)
                {
                    float len = Length(g, g.attack, .8f);
                    if (!g.thrown && now >= g.attackAt + len * releaseAt)
                    {
                        g.thrown = true;
                        Smash(g);
                    }
                    if (now >= g.attackAt + len)
                    {
                        g.attackAt = -1;
                        g.nextAttack = now + Mathf.Max(0, attackEvery - len);
                    }
                }

                // The circle shines while it rises, then closes; the light breathes.
                float grown = Mathf.SmoothStep(0, 1, Mathf.Clamp01(age / .4f));
                float circleUp = Mathf.Clamp01(1 - (now - g.formedAt) / .8f);
                g.circle.gameObject.SetActive(circleUp > 0);
                g.circle.localScale = Vector3.one * 2.2f * grown;
                g.circle.localRotation = Quaternion.Euler(90, age * 40f, 0);
                circleMat.SetColor("_TintColor", new Color(frost.r, frost.g, frost.b, .75f * circleUp));
                g.flash = Mathf.MoveTowards(g.flash, 0, dt * 2.5f);
                float shown = g.shown ? 1 : 0;
                g.lamp.intensity = 1.2f * grown * shown * (.85f + .15f * Mathf.Sin(age * 3f)) + 6f * g.flash * g.flash;
            }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        // The fist lands: the prey takes the blow if it is still in reach (a little slack for a slime that moved).
        void Smash(Golem g)
        {
            var prey = g.prey;
            if (!prey || !prey.Alive) return;
            var target = prey.transform.position;
            var off = Flat(target - g.root.position);
            if (off.magnitude - prey.HitRadius > reach + .5f) return;
            if (!MageHit.Deal(prey, damage)) return;
            var dir = off.sqrMagnitude > 1e-4f ? off.normalized : g.root.forward;
            var at = Vector3.Lerp(g.hand.position, target + Vector3.up * Mathf.Min(prey.AimHeight, 1f), .5f);
            var ground = new Vector3(target.x, g.root.position.y, target.z);
            Impact(at, ground, dir);
            if (prey.Alive) knocks.Add(new Knock { slime = prey, dir = dir, left = knockTime });

            // Heavy: the blow and the ice breaking under it, pitched down, from where it lands.
            Heavy("GolemSmash", at, .78f, 1f);
            Heavy("GolemCrumble", at, .85f, .9f);
            Heavy("MageBoltHit", at, .6f, .7f);
            buzzLeft?.Invoke(.35f, .12f);
            buzzRight?.Invoke(.35f, .12f);
            Log("smashed a slime for " + damage);
        }

        // ---------- the weight of a blow ----------

        [Header("Blow")]
        [Tooltip("How far a blow throws the slime back (m) and over how long (s).")]
        public float knockBack = 1.4f, knockTime = .3f;

        sealed class Knock { public FieldSlime slime; public Vector3 dir; public float left; }
        readonly List<Knock> knocks = new List<Knock>();

        // A flash at the fist, a shockwave of frost along the ground, ice spikes bursting out of it and a spray of
        // shards, and a burst of cold light.
        void Impact(Vector3 at, Vector3 ground, Vector3 dir)
        {
            var kit = TrialFx.Create("Ice golem blow");
            kit.Burst(at, core, frost, 34, 1.1f);

            var flashMat = kit.Own(BlinkFx.Additive(BlinkFx.DotTexture));
            var flash = BlinkFx.Quad("Flash", kit.transform, flashMat).transform;
            flash.position = at;
            kit.Animate(.25f, p =>
            {
                if (!flash) return;
                flash.localScale = Vector3.one * Mathf.Lerp(.4f, 2.4f, Mathf.Sqrt(p));
                var cam = Camera.main;
                if (cam) flash.rotation = Quaternion.LookRotation(flash.position - cam.transform.position);
                flashMat.SetColor("_TintColor", new Color(core.r * .5f, core.g * .5f, core.b * .5f, .5f * (1 - p)));
            }, flash.gameObject);

            var ringMat = kit.Own(BlinkFx.Additive(BlinkFx.CircleTexture));
            var ring = BlinkFx.Quad("Shockwave", kit.transform, ringMat).transform;
            ring.position = ground + Vector3.up * .04f;
            ring.rotation = Quaternion.Euler(90, UnityEngine.Random.Range(0, 360f), 0);
            kit.Animate(.5f, p =>
            {
                if (!ring) return;
                float e = 1 - (1 - p) * (1 - p) * (1 - p);
                ring.localScale = Vector3.one * Mathf.Lerp(.3f, 4.2f, e);
                ringMat.SetColor("_TintColor", new Color(frost.r * .5f, frost.g * .5f, frost.b * .5f, .5f * (1 - p)));
            }, ring.gameObject);

            // Ice spikes thrust up around the spot, leaning away from the golem, then shatter.
            for (int i = 0; i < 7; i++)
            {
                var side = Quaternion.Euler(0, UnityEngine.Random.Range(-80f, 80f), 0) * dir;
                var foot = ground + side * UnityEngine.Random.Range(.2f, .75f);
                var lean = Quaternion.AngleAxis(UnityEngine.Random.Range(20f, 40f), Vector3.Cross(Vector3.up, side)) * Vector3.up;
                float length = UnityEngine.Random.Range(.35f, .75f), width = UnityEngine.Random.Range(.07f, .12f);
                var spike = kit.Shape(PrimitiveType.Cube, foot, Vector3.zero, new Color(frost.r, frost.g, frost.b, .9f));
                spike.rotation = Quaternion.LookRotation(lean) * Quaternion.Euler(90, 45, 0);
                var sp = spike;
                kit.Animate(.55f, p =>
                {
                    if (!sp) return;
                    float k = p < .2f ? 1 - Mathf.Pow(1 - p / .2f, 3) : 1 - Mathf.SmoothStep(0, 1, (p - .6f) / .4f);
                    sp.localScale = new Vector3(width, length * k, width);
                    sp.position = foot + lean * length * k * .5f;
                }, spike.gameObject);
            }

            var light = new GameObject("Blow light").AddComponent<Light>();
            light.transform.SetParent(kit.transform, false);
            light.transform.position = at;
            light.type = LightType.Point; light.color = frost; light.range = 6f;
            light.shadows = LightShadows.None; light.renderMode = LightRenderMode.ForceVertex;
            kit.Animate(.4f, p => { if (light) light.intensity = 7f * (1 - p) * (1 - p); });
            Destroy(kit.gameObject, 1.5f);
        }

        // Slimes struck by the golem slide back along the nav mesh, fast at first.
        void Knockback(float dt)
        {
            for (int i = knocks.Count - 1; i >= 0; i--)
            {
                var k = knocks[i];
                if (!k.slime || !k.slime.Alive || k.left <= 0) { knocks.RemoveAt(i); continue; }
                float speed = 2f * knockBack / Mathf.Max(knockTime, .01f) * (k.left / knockTime);   // falls to 0: covers knockBack
                k.left -= dt;
                var step = k.dir * speed * dt;
                var agent = k.slime.GetComponent<NavMeshAgent>();
                if (agent && agent.enabled && agent.isOnNavMesh) agent.Move(step);
                else k.slime.transform.position += step;
            }
        }

        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();

        // A one-shot from Resources/LobbyMage/Sounds at a point, pitched (lower is heavier), heard in the space.
        void Heavy(string key, Vector3 at, float pitch, float volume)
        {
            if (!clips.TryGetValue(key, out var clip)) clips[key] = clip = Resources.Load<AudioClip>("LobbyMage/Sounds/" + key);
            if (!clip) return;
            var go = new GameObject("Golem sound " + key);
            go.transform.position = at;
            var a = go.AddComponent<AudioSource>();
            a.clip = clip; a.pitch = pitch; a.volume = volume;
            a.spatialBlend = .6f;          // mostly in the space, still full when close
            a.minDistance = 4f; a.maxDistance = 40f;
            a.Play();
            Destroy(go, clip.length / pitch + .1f);
        }

        // Its time is up: it plays its fall, then shatters into frost.
        void Die(Golem g, float now)
        {
            g.diedAt = now;
            g.attackAt = -1;
            g.circle.gameObject.SetActive(false);
            Restart(g, g.death, .15f);
            Log("the ice golem is falling");
        }

        void Falling(Golem g, float now)
        {
            float len = Length(g, g.death, .6f), t = now - g.diedAt;
            g.lamp.intensity = 1.2f * Mathf.Clamp01(1 - t / len);
            if (t < len + .25f) return;
            var kit = TrialFx.Create("Ice golem shatters");
            kit.Burst(g.chest.position, core, frost, 24, .8f);
            Destroy(kit.gameObject, 1.5f);
            Destroy(g.root.gameObject);
            g.root = null;
            sound?.Invoke("Pop");
            Log("the ice golem shattered");
        }

        // The golem and the slimes are solid to each other: no slime passes through it and it does not pass through
        // them. Where they overlap, both give way (half each), the slime along the nav mesh (NavMeshAgent.Move
        // keeps it on the mesh), so the golem shoulders its way round rather than through.
        void Separate(Golem g)
        {
            Refresh();
            float r = bodyRadius * golemHeight / 1.9f;
            foreach (var slime in slimes)
            {
                if (!slime || !slime.Alive) continue;
                var off = Flat(slime.transform.position - g.root.position);
                float min = r + slime.HitRadius, d = off.magnitude;
                if (d >= min) continue;
                var dir = d > 1e-3f ? off / d : g.root.right;
                float push = min - d;
                var agent = slime.GetComponent<NavMeshAgent>();
                if (agent && agent.enabled && agent.isOnNavMesh) agent.Move(dir * push * .5f);
                else slime.transform.position += dir * push * .5f;
                g.root.position -= dir * push * .5f;
            }
        }

        void Refresh()
        {
            // The slimes are looked up twice a second, not every frame.
            if (Time.time >= lookAgain) { slimes = FindObjectsByType<FieldSlime>(FindObjectsSortMode.None); lookAgain = Time.time + .5f; }
        }

        FieldSlime[] slimes = new FieldSlime[0];
        float lookAgain;

        void Log(string what) { if (log) Debug.Log("[Mage] Grimoire summon: " + what); }
    }
}
