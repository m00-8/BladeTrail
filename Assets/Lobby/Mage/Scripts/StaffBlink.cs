using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace BladeTrail.Lobby.Mage
{
    // The mage's blink (teleport), used by MageArms in the game scene.
    // Headset: hold the staff hand's trigger: a straight beam of arcane light leaves the crystal along the staff and
    // a turning magic circle (rings, runes, a hexagram) marks where it lands. Release: the circle flares, the
    // player is there (instant: no motion, so no sickness), sparks rise where they stood. Desk: hold V and look.
    // Landing only on walkable ground and within range: the owner passes `constrain`, which in the game scene is
    // the team's ValleyWalk.Move, so the team rig's own walk check (TrailXR.ConstrainRoomWalk) agrees with it.
    public sealed class StaffBlink : MonoBehaviour
    {
        [Tooltip("Farthest blink, on the ground from the head (m).")]
        [Min(1)] public float range = 16f;
        [Tooltip("Shorter blinks than this are refused (m).")]
        [Min(0)] public float minRange = .8f;
        [Min(0)] public float cooldown = 1.2f;
        [Tooltip("Headset: the circle first appears this far straight ahead (m), whatever the staff's angle.")]
        [Min(0)] public float startDistance = 5f;
        [Tooltip("Headset: metres the circle moves out (staff tipped up) or in (tipped down) per degree from where it was when the trigger went down.")]
        [Min(.01f)] public float metersPerDegree = .25f;
        [Tooltip("Headset: how far the circle swings sideways for the staff turned left or right (1 = the same angle).")]
        [Min(.1f)] public float turnGain = 1.2f;
        [Tooltip("Diameter of the magic circle (m).")]
        [Min(.2f)] public float circleSize = 1.5f;
        public Color arcane = new Color32(150, 120, 255, 255);
        public Color glint = new Color32(150, 245, 255, 255);
        public Color refused = new Color32(255, 128, 101, 255);  // TrailHud Blood
        [Tooltip("Log the blink's steps to the Console.")]
        public bool log = true;

        StaffCaster staff;
        Transform body, eye;
        bool headset;
        InputAction trigger;
        Func<Vector3, Vector3, Vector3> constrain;
        Func<bool> blocked;
        Action<string> sound;

        GameObject aimRoot;
        LineRenderer beam;
        Transform circle, inner, spark;
        Material beamMat, circleMat, innerMat, glowMat, shadeMat;
        ParticleSystem motes;
        bool aiming, valid;
        Vector3 landing;
        float readyAt, shown, spin;
        float refPitch, refYaw, baseYaw;   // the hand's pointing and the view's heading when the trigger went down

        public bool Aiming => aiming;
        public event Action<Vector3, Vector3> Blinked;   // from, to (ground points under the head)

        public void Setup(StaffCaster staff, Transform body, Transform eye, bool headset, bool leftHand,
            Func<Vector3, Vector3, Vector3> constrain, Func<bool> blocked, Action<string> sound)
        {
            this.staff = staff; this.body = body; this.eye = eye; this.headset = headset;
            this.constrain = constrain; this.blocked = blocked; this.sound = sound;
            if (headset && trigger == null)
            {
                // The team binds this trigger only to its sword's activate while this hand holds the sword (the
                // owner blocks the blink then). Same OpenXR paths as TrailXR.BindButton.
                string device = leftHand ? "<XRController>{LeftHand}/" : "<XRController>{RightHand}/";
                trigger = new InputAction("Mage blink", InputActionType.Button, device + "triggerPressed");
                trigger.AddBinding(device + "trigger");
                trigger.Enable();
            }
            if (!aimRoot) BuildAim();
        }

        void OnDestroy()
        {
            if (trigger != null) { trigger.Disable(); trigger.Dispose(); }
            if (aimRoot) Destroy(aimRoot);
            foreach (var m in new[] { beamMat, circleMat, innerMat, glowMat, shadeMat }) if (m) Destroy(m);
        }

        void OnDisable() => StopAim();

        bool Held()
        {
            if (headset) return trigger != null && trigger.IsPressed();
            var k = Keyboard.current;
            return k != null && Application.isFocused && k.vKey.isPressed;
        }

        void Update()
        {
            if (!staff || !body || !eye) return;
            bool can = blocked == null || !blocked();
            bool held = can && Held();
            if (held && !aiming) StartAim();
            if (aiming && !held)
            {
                bool go = can && valid && Time.unscaledTime >= readyAt;
                var to = landing;
                StopAim();
                if (go) Blink(to);
                else if (can) { staff.buzz?.Invoke(.15f, .03f); Log(valid ? "cooling down" : "no place to land"); }
            }
        }

        void LateUpdate()
        {
            if (aiming) Aim();
        }

        void StartAim()
        {
            aiming = true; shown = 0;
            // Whatever the angle the staff is held at, this is the start: the circle appears ahead and moves from
            // there as the staff moves.
            Pointing(out refPitch, out refYaw);
            var f = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
            baseYaw = f.sqrMagnitude > 1e-6f ? Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg : body.eulerAngles.y;
            staff.detectSwing = false;   // pointing the staff around must not flick bolts
            aimRoot.SetActive(true);
            staff.buzz?.Invoke(.12f, .02f);
        }

        void StopAim()
        {
            if (!aiming) return;
            aiming = false;
            if (aimRoot) aimRoot.SetActive(false);
            if (staff)
            {
                staff.ResetSwing();
                staff.detectSwing = headset && staff.transform.parent != null && !(blocked != null && blocked());
            }
        }

        // ---------- aiming ----------

        void Aim()
        {
            float dt = Time.unscaledDeltaTime;
            shown += dt;
            float floor = body.position.y;
            var head = new Vector3(eye.position.x, floor, eye.position.z);
            Vector3 from = headset ? (staff.tip ? staff.tip.position : staff.transform.position) : eye.position;
            Vector3 point, beamEnd;
            bool found;
            if (headset)
            {
                // Relative to the trigger press: tip the staff up = farther, down = nearer, turn it = sideways.
                Pointing(out var pitch, out var yaw);
                float distance = Mathf.Clamp(startDistance + (pitch - refPitch) * metersPerDegree, 0, range);
                float heading = (baseYaw + Mathf.DeltaAngle(refYaw, yaw) * turnGain) * Mathf.Deg2Rad;
                point = head + new Vector3(Mathf.Sin(heading), 0, Mathf.Cos(heading)) * distance;
                beamEnd = point;
                found = true;
            }
            else
            {
                var dir = eye.forward;
                float reach = range * 1.8f;
                found = false;
                point = beamEnd = from + dir * 4f;
                if (Physics.Raycast(from, dir, out var hit, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    && !hit.transform.IsChildOf(body) && !hit.transform.IsChildOf(staff.transform))
                {
                    beamEnd = hit.point;
                    point = hit.normal.y > .6f ? hit.point : hit.point + Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized * .4f;
                    found = true;
                }
                else if (dir.y < -.02f)
                {
                    float t = (floor - from.y) / dir.y;
                    if (t <= reach) { point = beamEnd = from + dir * t; found = true; }
                }
            }

            valid = false;
            if (found)
            {
                var delta = point - head; delta.y = 0;
                delta = Vector3.ClampMagnitude(delta, range);
                var end = constrain != null ? constrain(head, delta) : head + delta;
                end.y = floor;
                var travel = end - head; travel.y = 0;
                valid = travel.magnitude >= minRange;
                landing = end;
            }
            bool ready = valid && Time.unscaledTime >= readyAt;

            // The beam: straight from the crystal, energy flowing along it.
            var tint = ready ? arcane : refused;
            beamEnd = valid ? landing + Vector3.up * .05f : Vector3.Lerp(from, beamEnd, .5f);
            beam.SetPosition(0, from);
            beam.SetPosition(1, beamEnd);
            beam.startColor = new Color(glint.r, glint.g, glint.b, ready ? 1f : .6f);
            beam.endColor = new Color(tint.r, tint.g, tint.b, ready ? 1f : .4f);
            beam.widthMultiplier = ready ? .04f : .02f;
            beamMat.mainTextureOffset = new Vector2(-Time.unscaledTime * 2.2f, 0);
            beamMat.mainTextureScale = new Vector2(Mathf.Max(1, Vector3.Distance(from, beamEnd) * 1.5f), 1);

            // The circle: grows in when it first appears, turns, breathes; dim while the blink cools down.
            bool showCircle = valid;
            circle.gameObject.SetActive(showCircle);
            spark.gameObject.SetActive(showCircle);
            if (showCircle)
            {
                float grow = Mathf.SmoothStep(0, 1, Mathf.Clamp01(shown / .25f));
                float breathe = 1 + .03f * Mathf.Sin(Time.unscaledTime * 5f);
                spin += dt;
                var at = landing + Vector3.up * .03f;
                circle.position = at;
                circle.rotation = Quaternion.Euler(90, spin * 25f, 0);
                circle.localScale = Vector3.one * circleSize * grow * breathe;
                inner.localRotation = Quaternion.Euler(0, 0, -spin * 70f);
                spark.position = landing;
                float a = ready ? 1f : .35f;
                SetTint(circleMat, arcane, a);
                SetTint(innerMat, glint, a);
                SetTint(glowMat, arcane, .7f * a);
                shadeMat.SetColor("_TintColor", new Color(.07f, .03f, .16f, .45f * a));
                var em = motes.emission; em.rateOverTime = ready ? 45 : 6;
            }
        }

        // Where the staff hand points (the controller's forward, steady at any slant of the staff): pitch above
        // the horizon and heading, in degrees.
        void Pointing(out float pitch, out float yaw)
        {
            var hand = staff.transform.parent;
            var f = hand ? hand.forward : staff.transform.up;
            pitch = Mathf.Asin(Mathf.Clamp(f.y, -1, 1)) * Mathf.Rad2Deg;
            var flat = new Vector2(f.x, f.z);
            yaw = flat.sqrMagnitude > 1e-4f ? Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg : refYaw;
        }

        // ---------- the jump ----------

        void Blink(Vector3 to)
        {
            var head = eye.position;
            var from = new Vector3(head.x, to.y, head.z);
            var shift = to - from; shift.y = 0;
            body.position += shift;
            readyAt = Time.unscaledTime + cooldown;
            Log("blink " + shift.magnitude.ToString("0.0") + " m to " + to.ToString("F1"));

            BlinkFx.Departure(from, arcane, glint, circleSize);
            BlinkFx.Arrival(to, arcane, glint, circleSize, spin * 25f);
            BlinkFx.Veil(eye, arcane);
            sound?.Invoke("Teleport");
            staff.buzz?.Invoke(.55f, .08f);
            Blinked?.Invoke(from, to);
        }

        void Log(string what) { if (log) Debug.Log("[Mage] Blink: " + what); }

        // ---------- building the aim visuals ----------

        void BuildAim()
        {
            aimRoot = new GameObject("Mage blink aim");
            aimRoot.SetActive(false);

            beamMat = BlinkFx.Additive(BlinkFx.FlowTexture);
            beamMat.SetColor("_TintColor", Color.white);   // twice as bright as neutral
            beam = new GameObject("Beam").AddComponent<LineRenderer>();
            beam.transform.SetParent(aimRoot.transform, false);
            beam.sharedMaterial = beamMat;
            beam.useWorldSpace = true; beam.positionCount = 2;
            beam.textureMode = LineTextureMode.Stretch;
            beam.numCapVertices = 4;
            beam.shadowCastingMode = ShadowCastingMode.Off; beam.receiveShadows = false;

            circleMat = BlinkFx.Additive(BlinkFx.CircleTexture);
            innerMat = BlinkFx.Additive(BlinkFx.CircleTexture);
            glowMat = BlinkFx.Additive(BlinkFx.DotTexture);
            circle = BlinkFx.Quad("Magic circle", aimRoot.transform, circleMat).transform;
            inner = BlinkFx.Quad("Inner circle", circle, innerMat).transform;
            inner.localScale = Vector3.one * .5f;
            inner.localPosition = new Vector3(0, 0, -.01f);   // a hair above (the quad faces -Z, up after the turn)
            var glow = BlinkFx.Quad("Glow", circle, glowMat).transform;
            glow.localScale = Vector3.one * 1.5f;
            glow.localPosition = new Vector3(0, 0, .005f);
            // A dark violet print of the circle under the light, so it reads on sunlit grass and stone too.
            shadeMat = BlinkFx.Blended(BlinkFx.CircleTexture);
            var shade = BlinkFx.Quad("Shade", circle, shadeMat).transform;
            shade.localScale = Vector3.one * 1.04f;
            shade.localPosition = new Vector3(0, 0, .008f);

            spark = new GameObject("Rising motes").transform;
            spark.SetParent(aimRoot.transform, false);
            motes = BlinkFx.Motes(spark, arcane, glint, circleSize * .45f);
        }

        static void SetTint(Material m, Color c, float a)
        {
            // Legacy additive particle shader: final = 2 * tint * texture, so a full tint is twice as bright.
            m.SetColor("_TintColor", new Color(c.r, c.g, c.b, Mathf.Clamp01(a)));
        }
    }

    // The blink's textures, materials and one-shot effects, made in code and shared.
    static class BlinkFx
    {
        static Texture2D circleTex, dotTex, flowTex;

        public static Texture2D CircleTexture => circleTex ? circleTex : circleTex = MakeCircle(512);
        public static Texture2D DotTexture => dotTex ? dotTex : dotTex = Make("Blink dot", 64, 64, (u, v) =>
        {
            float r = Radius(u, v);
            return new Color(1, 1, 1, Mathf.Pow(Mathf.Clamp01(1 - r), 2f));
        });
        // Soft across the beam, pulses of light along it (scrolled by the beam's material offset).
        public static Texture2D FlowTexture => flowTex ? flowTex : flowTex = Make("Blink flow", 64, 16, (u, v) =>
        {
            float across = Mathf.Sin(v * Mathf.PI); across *= across;
            float along = .55f + .45f * Mathf.Sin(u * Mathf.PI * 2);
            return new Color(1, 1, 1, across * along);
        }, TextureWrapMode.Repeat);

        public static Material Additive(Texture2D tex)
        {
            var saved = Resources.Load<Material>("LobbyMage/MeteorAdditive");
            Material m;
            if (saved) m = new Material(saved);
            else
            {
                var shader = Shader.Find("Legacy Shaders/Particles/Additive");
                m = new Material(shader ? shader : Shader.Find("Sprites/Default"));
            }
            m.mainTexture = tex;
            if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", new Color(.5f, .5f, .5f, .5f));
            return m;
        }

        // Alpha blended (darkens what is under it), tinted by _TintColor.
        public static Material Blended(Texture2D tex)
        {
            var saved = Resources.Load<Material>("LobbyMage/MeteorSmoke");
            Material m;
            if (saved) m = new Material(saved);
            else
            {
                var shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
                m = new Material(shader ? shader : Shader.Find("Sprites/Default"));
            }
            m.mainTexture = tex;
            return m;
        }

        public static GameObject Quad(string name, Transform parent, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            UnityEngine.Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return go;
        }

        // Small lights drifting up from the circle's rim.
        public static ParticleSystem Motes(Transform at, Color a, Color b, float radius)
        {
            var go = new GameObject("Motes");
            go.SetActive(false);
            go.transform.SetParent(at, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true; main.playOnAwake = true; main.duration = 1;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.8f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.02f, .15f);
            main.startSize = new ParticleSystem.MinMaxCurve(.04f, .1f);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.maxParticles = 200; main.gravityModifier = -.05f;
            var e = ps.emission; e.rateOverTime = 20;
            var s = ps.shape; s.enabled = true; s.shapeType = ParticleSystemShapeType.Circle; s.radius = radius;
            s.radiusThickness = .15f; s.rotation = new Vector3(-90, 0, 0);
            var rise = ps.velocityOverLifetime; rise.enabled = true; rise.space = ParticleSystemSimulationSpace.World;
            rise.x = new ParticleSystem.MinMaxCurve(0, 0); rise.y = new ParticleSystem.MinMaxCurve(.35f, .9f); rise.z = new ParticleSystem.MinMaxCurve(0, 0);
            FadeOut(ps);
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = Additive(DotTexture);
            go.SetActive(true);
            return ps;
        }

        // Where the player stood: a column of sparks shoots up and the circle there shrinks away.
        public static void Departure(Vector3 at, Color arcane, Color light, float size)
        {
            var root = new GameObject("Blink departure");
            root.transform.position = at;
            var mats = new System.Collections.Generic.List<Material>();
            var ps = Burst(root.transform, arcane, light, 46, mats);
            var main = ps.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.5f);
            main.gravityModifier = -.15f;
            var s = ps.shape; s.enabled = true; s.shapeType = ParticleSystemShapeType.Cone; s.angle = 8; s.radius = .25f;
            s.rotation = new Vector3(-90, 0, 0);
            ps.gameObject.SetActive(true);
            Fading(root.transform, at + Vector3.up * .03f, arcane, size, 1f, .15f, .45f, 0, mats);
            Cleanup(root, mats, 1.8f);
        }

        // Where the player lands: the circle flares and spreads, a ring of sparks runs out along the ground.
        public static void Arrival(Vector3 at, Color arcane, Color light, float size, float turn)
        {
            var root = new GameObject("Blink arrival");
            root.transform.position = at;
            var mats = new System.Collections.Generic.List<Material>();
            Fading(root.transform, at + Vector3.up * .03f, arcane, size, 1f, 1.7f, .6f, turn, mats);
            Fading(root.transform, at + Vector3.up * .04f, light, size * .5f, 1f, 2.4f, .45f, -turn, mats);
            var ps = Burst(root.transform, light, arcane, 36, mats);
            var main = ps.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
            main.gravityModifier = .1f;
            var s = ps.shape; s.enabled = true; s.shapeType = ParticleSystemShapeType.Circle; s.radius = size * .3f;
            s.rotation = new Vector3(-90, 0, 0);
            ps.gameObject.SetActive(true);
            var lamp = new GameObject("Flash").AddComponent<Light>();
            lamp.transform.SetParent(root.transform, false);
            lamp.transform.localPosition = Vector3.up * .6f;
            lamp.type = LightType.Point; lamp.color = arcane; lamp.range = 5f; lamp.shadows = LightShadows.None;
            root.AddComponent<Tween>().Run(.5f, p => { if (lamp) lamp.intensity = Mathf.Lerp(3f, 0, p); });
            Cleanup(root, mats, 1.8f);
        }

        // A short wash of arcane light over the eyes as the view jumps.
        public static void Veil(Transform eye, Color c)
        {
            var cam = eye.GetComponent<Camera>();
            float near = cam ? cam.nearClipPlane : .05f;
            var m = Additive(Texture2D.whiteTexture);
            var q = Quad("Blink veil", eye, m);
            q.transform.localPosition = new Vector3(0, 0, near + .02f);
            q.transform.localRotation = Quaternion.identity;
            q.transform.localScale = Vector3.one * (near + .02f) * 6f;
            q.AddComponent<Tween>().Run(.3f, p =>
            {
                float a = .45f * (1 - p) * (1 - p);
                m.SetColor("_TintColor", new Color(c.r, c.g, c.b, a));
            });
            UnityEngine.Object.Destroy(q, .32f);
            UnityEngine.Object.Destroy(m, .35f);
        }

        // A flat circle that scales from `from` to `to` times size and fades out over life.
        static GameObject Fading(Transform parent, Vector3 at, Color c, float size, float from, float to, float life, float turn,
            System.Collections.Generic.List<Material> mats)
        {
            var m = Additive(CircleTexture); mats.Add(m);
            var q = Quad("Circle", parent, m);
            q.transform.position = at;
            q.transform.rotation = Quaternion.Euler(90, turn, 0);
            q.AddComponent<Tween>().Run(life, p =>
            {
                q.transform.localScale = Vector3.one * size * Mathf.Lerp(from, to, 1 - (1 - p) * (1 - p));
                q.transform.rotation = Quaternion.Euler(90, turn + p * 90f, 0);
                float a = 1 - p;
                m.SetColor("_TintColor", new Color(c.r, c.g, c.b, a));
            });
            return q;
        }

        static ParticleSystem Burst(Transform parent, Color a, Color b, int count, System.Collections.Generic.List<Material> mats)
        {
            var go = new GameObject("Sparks");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false; main.playOnAwake = true; main.duration = .2f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.5f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(.03f, .09f);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.maxParticles = count;
            var e = ps.emission; e.rateOverTime = 0; e.SetBursts(new[] { new ParticleSystem.Burst(0, (short)count) });
            FadeOut(ps);
            var m = Additive(DotTexture); mats.Add(m);
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = m;
            return ps;
        }

        static void FadeOut(ParticleSystem ps)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .15f), new GradientAlphaKey(0, 1) });
            var col = ps.colorOverLifetime; col.enabled = true; col.color = new ParticleSystem.MinMaxGradient(g);
        }

        static void Cleanup(GameObject root, System.Collections.Generic.List<Material> mats, float after)
        {
            UnityEngine.Object.Destroy(root, after);
            foreach (var m in mats) UnityEngine.Object.Destroy(m, after + .05f);
        }

        // ---------- the magic circle, drawn once ----------

        // White lines on transparent, tinted by the material: two outer rings with a band of runes between them,
        // a hexagram inside a third ring with small circles on its points, an inner ring and a bright core.
        static Texture2D MakeCircle(int size)
        {
            var hex = new Vector2[6];
            for (int i = 0; i < 6; i++)
            {
                float a = Mathf.PI / 2 + i * Mathf.PI / 3;
                hex[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * .64f;
            }
            return Make("Blink circle", size, size, (u, v) =>
            {
                var p = new Vector2(u * 2 - 1, v * 2 - 1);
                float r = p.magnitude;
                if (r > 1) return Color.clear;
                float ang = Mathf.Atan2(p.y, p.x);
                float d = 1e3f;
                d = Mathf.Min(d, Mathf.Abs(r - .95f) - .018f);
                d = Mathf.Min(d, Mathf.Abs(r - .80f) - .009f);
                d = Mathf.Min(d, Mathf.Abs(r - .64f) - .010f);
                d = Mathf.Min(d, Mathf.Abs(r - .30f) - .009f);
                // Runes: in 28 cells round the band, each a small mark picked from a few shapes.
                if (r > .82f && r < .93f)
                {
                    float cells = 28;
                    float c = (ang / (Mathf.PI * 2) + 1) % 1 * cells;
                    int cell = Mathf.FloorToInt(c);
                    float x = (c - cell - .5f) * (Mathf.PI * 2 * .875f / cells);   // across the cell (m in uv units)
                    float y = r - .875f;                                          // along the radius
                    int kind = (cell * 7 + 3) % 5;
                    float g = 1e3f;
                    if (kind == 0) g = Mathf.Max(Mathf.Abs(x) - .004f, Mathf.Abs(y) - .04f);                    // bar
                    else if (kind == 1) g = Mathf.Abs(new Vector2(x, y).magnitude - .022f) - .004f;              // ring
                    else if (kind == 2) g = Mathf.Min(Mathf.Abs(x - y * .6f), Mathf.Abs(x + y * .6f)) - .004f;   // cross
                    else if (kind == 3) g = Mathf.Min(Mathf.Max(Mathf.Abs(x) - .004f, Mathf.Abs(y) - .04f),
                                                      Mathf.Max(Mathf.Abs(y - .02f) - .004f, Mathf.Abs(x) - .02f)); // T
                    else g = Mathf.Max(Mathf.Abs(Mathf.Abs(x) + Mathf.Abs(y) - .025f) - .004f, 0);               // diamond
                    if (kind == 2) g = Mathf.Max(g, new Vector2(x, y).magnitude - .035f);
                    d = Mathf.Min(d, g);
                }
                // Hexagram: two triangles on the third ring.
                for (int i = 0; i < 6; i++)
                    d = Mathf.Min(d, Segment(p, hex[i], hex[(i + 2) % 6]) - .009f);
                // Small circles on its points.
                for (int i = 0; i < 6; i++)
                    d = Mathf.Min(d, Mathf.Abs((p - hex[i]).magnitude - .055f) - .005f);
                // Spokes in the inner ring.
                float spoke = Mathf.Abs(Mathf.Sin(ang * 6)) * r;
                if (r < .3f && r > .08f) d = Mathf.Min(d, spoke - .004f);
                float line = Mathf.Clamp01(1 - d / .006f);          // crisp line
                float glow = Mathf.Exp(-Mathf.Max(d, 0) / .035f) * .5f; // soft halo
                float core = Mathf.Exp(-r / .08f) * .6f;
                float a = Mathf.Clamp01(Mathf.Max(line, glow) + core);
                return new Color(1, 1, 1, a);
            });
        }

        static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }

        static float Radius(float u, float v) { float x = u - .5f, y = v - .5f; return Mathf.Sqrt(x * x + y * y) * 2; }

        static Texture2D Make(string name, int w, int h, Func<float, float, Color> f, TextureWrapMode wrap = TextureWrapMode.Clamp)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name, wrapMode = wrap };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = f((x + .5f) / w, (y + .5f) / h);
            t.SetPixels(px);
            t.Apply(true);
            return t;
        }

        // Runs step(0..1) over life seconds (unscaled time).
        sealed class Tween : MonoBehaviour
        {
            float born, life; Action<float> step;
            public void Run(float life, Action<float> step) { this.life = life; this.step = step; born = Time.unscaledTime; step(0); }
            void Update()
            {
                float p = Mathf.Clamp01((Time.unscaledTime - born) / life);
                step?.Invoke(p);
                if (p >= 1) Destroy(this);
            }
        }
    }
}
