using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace BladeTrail
{
    // The opening. The player starts in their own room, seen through the headset's passthrough camera,
    // and lets the valley in with their own hands:
    //
    //   1  A crack of light hangs in the air. A hand laid on it cracks the wall ahead, and a first
    //      piece of it falls out.
    //   2  Fireflies drift in through the gap and grass comes up through the real floor.
    //   3  A slime jumps in through the gap and hops about. Caught (grip) and thrown, it smashes a
    //      window into whatever wall it hits. The third throw brings the rest of the room down.
    //
    // The walls are the ones the headset knows from its room scan (AR planes). Until they arrive, or
    // when there is no scan, a plain box of the same kind stands round the player instead.
    // Nothing here is in the scene: it builds itself at play, as the rest of the game does, and it
    // does nothing without a headset. Enter moves on a step, for when something will not happen.
    //
    // PlayerPrefs "BladeTrail.SkipOpening" = 1 leaves it out.
    // PlayerPrefs "BladeTrail.OpeningDesktopTest" = 1 runs it without a headset.
    public sealed class TrailOpening : MonoBehaviour
    {
        public static bool Running { get; private set; }
        const string SkipKey = "BladeTrail.SkipOpening", DesktopKey = "BladeTrail.OpeningDesktopTest";

        const float Cell = .3f;           // the size of a piece of wall
        const float Spread = .42f;        // seconds the cracks take to run a metre
        const float Warn = .3f;           // a piece glows this long before it breaks
        const int Throws = 2;             // windows smashed before the room gives way
        static readonly Color Teal = new Color(.25f, 1f, .9f, 1f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Running = false;
            if (PlayerPrefs.GetInt(SkipKey, 0) == 1) return;
            if (!FindFirstObjectByType<TrailWalker>()) return;
            new GameObject("Blade Trail • opening").AddComponent<TrailOpening>();
        }

        enum Stage { Crack, Seep, Slime, Fall }

        sealed class Pane
        {
            public Transform t; public Mesh mesh; public int kind; public float w, h; // 0 wall, 1 floor, 2 ceiling
            public Vector3[] rest, now; public Color32[] tint; public Shard[] shards; public Vector3 fall; public float outward;
        }
        // at is when a piece breaks away; a piece that has not been told to has none.
        struct Shard { public Vector3 middle, push, axis; public float at, spin, life; public bool set, gone; }
        sealed class Hand { public Transform t; public Vector3 last, speed; public InputAction grip; public bool left; }
        sealed class Tuft { public Transform t; public float born, size; }

        Camera eye; XROrigin origin; RigDriver rig; bool headset;
        Transform room, signs;
        Material window, paint, glow;
        readonly List<Pane> panes = new List<Pane>();
        int pieces, loose; Vector3 firstGap;
        readonly Hand[] hands = new Hand[2];
        ARSession session; ARCameraManager see; ARPlaneManager planeFinder;
        bool hadHdr, scanned, locked;
        int scanMark; float scanSaid;
        Stage stage; float stageAt, shownAt, lastScan, endAt;
        TextMesh caption; TextMesh[] title;
        Font font;
        AudioSource voice, wind;
        // The sword and the bow to choose from wait until the room is gone.
        readonly List<GameObject> held = new List<GameObject>();
        readonly List<Canvas> sheets = new List<Canvas>();
        static readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();

        static bool Headset()
        {
            if (XRSettings.isDeviceActive) return true;
            SubsystemManager.GetSubsystems(displays);
            return displays.Count > 0;
        }

        IEnumerator Start()
        {
            headset = Headset();
            if (!headset && PlayerPrefs.GetInt(DesktopKey, 0) != 1) { Destroy(gameObject); yield break; }
            // The walker builds the rig in its own Start; wait for it, and for the head to be tracked.
            float until = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < until)
            {
                origin = FindFirstObjectByType<XROrigin>();
                eye = origin && origin.Camera ? origin.Camera : Camera.main ? Camera.main : FindFirstObjectByType<Camera>();
                if (eye && (!headset || (origin && eye.transform.localPosition.sqrMagnitude > .01f))) break;
                yield return null;
            }
            if (!eye) { Destroy(gameObject); yield break; }

            var shader = Resources.Load<Shader>("TrailOpening/RealityWindow");
            if (!shader) { Debug.LogWarning("[TrailOpening] RealityWindow shader is missing; the opening is skipped."); Destroy(gameObject); yield break; }
            window = new Material(shader);
            window.SetColor("_Edge", Teal);
            paint = new Material(Shader.Find("Sprites/Default")) { color = Teal };
            glow = new Material(Shader.Find("Sprites/Default"));
            font = Resources.Load<Font>("TrailHud/TrailHangul");
            rig = FindFirstObjectByType<RigDriver>();

            // The room hangs in tracking space, so it stays round the player whatever the rig does.
            room = new GameObject("Opening • real room").transform;
            Transform space = headset && eye.transform.parent ? eye.transform.parent : null;
            room.SetParent(space, false);
            if (!space)
            {
                Vector3 feet = eye.transform.position; feet.y -= 1.6f;
                Vector3 ahead = Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up);
                room.SetPositionAndRotation(feet, ahead.sqrMagnitude > .01f ? Quaternion.LookRotation(ahead) : Quaternion.identity);
            }

            if (headset) See();
            Box();
            for (int i = 0; i < 2; i++)
            {
                var go = GameObject.Find(i == 0 ? "Left palm" : "Right palm");
                var grip = new InputAction("Opening grip", InputActionType.Button, "<XRController>{" + (i == 0 ? "LeftHand" : "RightHand") + "}/gripPressed");
                grip.Enable();
                hands[i] = new Hand { t = go ? go.transform : null, grip = grip, left = i == 0, last = go ? go.transform.position : Vector3.zero };
            }
            voice = gameObject.AddComponent<AudioSource>(); voice.spatialBlend = 0; voice.playOnAwake = false;
            wind = gameObject.AddComponent<AudioSource>(); wind.spatialBlend = 0; wind.playOnAwake = false; wind.loop = true; wind.volume = 0;
            Signs();
            Crack();
            shownAt = Time.unscaledTime;
            Running = true;
            Weapons(false);
            Go(Stage.Crack, "빛나는 균열에 손을 대 보세요");
            Debug.Log("[TrailOpening] Started. Passthrough " + (headset ? "requested" : "off (desktop test)") + ".");
        }

        void Go(Stage next, string words)
        {
            stage = next; stageAt = Time.time;
            if (caption) caption.text = words ?? "";
            Debug.Log("[TrailOpening] Stage: " + next);
        }

        Vector3 Head => eye.transform.position;
        Vector3 Ahead
        {
            get
            {
                Vector3 flat = Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up);
                return flat.sqrMagnitude > .01f ? flat.normalized : room.forward;
            }
        }

        // ---------------------------------------------------------------- passthrough and the room scan

        void See()
        {
            session = new GameObject("Opening • AR Session").AddComponent<ARSession>();
            session.transform.SetParent(transform, false);
            see = eye.GetComponent<ARCameraManager>();
            if (!see) see = eye.gameObject.AddComponent<ARCameraManager>();
            see.enabled = true;
            // The picture's alpha has to reach the compositor untouched.
            hadHdr = eye.allowHDR; eye.allowHDR = false;
            if (origin)
            {
                planeFinder = origin.GetComponent<ARPlaneManager>();
                if (!planeFinder) planeFinder = origin.gameObject.AddComponent<ARPlaneManager>();
                planeFinder.enabled = true;
            }
            AskForRoom();
        }

        // On the headset itself the room scan is the player's to give: Android asks them once.
        // Passthrough needs no asking. Over Link there is nothing to ask.
        const string RoomPermission = "com.oculus.permission.USE_SCENE";

        void AskForRoom()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (UnityEngine.Android.Permission.HasUserAuthorizedPermission(RoomPermission)) return;
            var asked = new UnityEngine.Android.PermissionCallbacks();
            asked.PermissionGranted += _ =>
            {
                // Plane detection started without the permission finds nothing until it is started again.
                if (planeFinder && !locked) { planeFinder.enabled = false; planeFinder.enabled = true; }
                Debug.Log("[TrailOpening] Room scan allowed.");
            };
            asked.PermissionDenied += _ => Debug.Log("[TrailOpening] Room scan refused: the box round the player is used.");
            UnityEngine.Android.Permission.RequestUserPermission(RoomPermission, asked);
#endif
        }

        void Unsee()
        {
            if (planeFinder) planeFinder.enabled = false;
            if (see) see.enabled = false;
            if (eye && headset) eye.allowHDR = hadHdr;
            if (session) session.enabled = false;
        }

        // The scanned walls, floor and ceiling replace the box as they come in, until the first hole is made.
        void Scan()
        {
            if (!planeFinder || locked || Time.unscaledTime - lastScan < .5f) return;
            lastScan = Time.unscaledTime;
            int walls = 0, mark = 17;
            foreach (var plane in planeFinder.trackables)
            {
                int kind = Kind(plane);
                if (kind < 0) continue;
                if (kind == 0) walls++;
                Vector2 size = plane.size;
                mark = mark * 31 + plane.trackableId.GetHashCode() + Mathf.RoundToInt(size.x * 20) * 7 + Mathf.RoundToInt(size.y * 20) * 13;
            }
            // Say now and then what the headset has given, so a scan that never arrives can be told from one that is not used.
            if (!scanned && Time.unscaledTime - scanSaid > 3f)
            {
                scanSaid = Time.unscaledTime;
                Debug.Log("[TrailOpening] Room scan: " + planeFinder.trackables.count + " planes from the headset, " + walls + " of them walls" +
                    (planeFinder.subsystem != null && planeFinder.subsystem.running ? "." : " (plane detection is not running)."));
            }
            if (walls < 2 || (scanned && mark == scanMark)) return;
            scanMark = mark; scanned = true;
            Clear();
            foreach (var plane in planeFinder.trackables)
            {
                int kind = Kind(plane);
                if (kind < 0) continue;
                Vector2 size = plane.size;
                if (size.x < .3f || size.y < .3f) continue;
                Transform p = plane.transform;
                // A plane lies in its own XZ with its normal up; a pane lies in XY with its normal forward.
                Vector3 at = plane.center + (kind == 1 ? Vector3.up * .02f : Vector3.zero);
                Slab(at, Quaternion.LookRotation(p.up, p.forward), size.x + .08f, size.y + .08f, kind);
            }
            Debug.Log("[TrailOpening] Room scan in use: " + panes.Count + " surfaces (" + walls + " walls).");
        }

        static int Kind(ARPlane plane)
        {
            if (plane.subsumedBy != null) return -1;
            var c = plane.classifications;
            if ((c & (PlaneClassifications.WallFace | PlaneClassifications.InvisibleWallFace | PlaneClassifications.InnerWallFace)) != 0) return 0;
            if ((c & PlaneClassifications.Floor) != 0) return 1;
            if ((c & PlaneClassifications.Ceiling) != 0) return 2;
            return -1;
        }

        // A room of 4.4 by 4.4 by 2.7 round the head, for before the scan arrives and for when there is none.
        void Box()
        {
            Vector3 head = room.InverseTransformPoint(Head);
            Vector3 mid = new Vector3(head.x, 0, head.z);
            const float w = 4.4f, h = 2.7f;
            for (int i = 0; i < 4; i++)
            {
                Quaternion turn = Quaternion.Euler(0, i * 90, 0);
                SlabLocal(mid + turn * new Vector3(0, h * .5f, w * .5f), turn, w, h, 0);
            }
            SlabLocal(mid + Vector3.up * .02f, Quaternion.Euler(90, 0, 0), w, w, 1);
            SlabLocal(mid + Vector3.up * h, Quaternion.Euler(-90, 0, 0), w, w, 2);
        }

        void Clear()
        {
            foreach (var pane in panes) { if (pane.mesh) Destroy(pane.mesh); if (pane.t) Destroy(pane.t.gameObject); }
            panes.Clear(); pieces = 0; loose = 0;
        }

        void Slab(Vector3 at, Quaternion turn, float w, float h, int kind)
        {
            SlabLocal(room.InverseTransformPoint(at), Quaternion.Inverse(room.rotation) * turn, w, h, kind);
        }

        // One surface, cut into triangles on a shaken grid. It is one mesh: the pieces are moved by
        // rewriting its corners, so a whole room is six draw calls however it breaks.
        void SlabLocal(Vector3 at, Quaternion turn, float w, float h, int kind)
        {
            var go = new GameObject(kind == 0 ? "Wall" : kind == 1 ? "Floor" : "Ceiling");
            go.transform.SetParent(room, false);
            go.transform.localPosition = at; go.transform.localRotation = turn;
            int nx = Mathf.Max(1, Mathf.RoundToInt(w / Cell)), ny = Mathf.Max(1, Mathf.RoundToInt(h / Cell));
            float cx = w / nx, cy = h / ny;
            var grid = new Vector3[(nx + 1) * (ny + 1)];
            for (int y = 0; y <= ny; y++)
                for (int x = 0; x <= nx; x++)
                {
                    float jx = x == 0 || x == nx ? 0 : Random.Range(-.32f, .32f) * cx;
                    float jy = y == 0 || y == ny ? 0 : Random.Range(-.32f, .32f) * cy;
                    grid[y * (nx + 1) + x] = new Vector3(-w * .5f + x * cx + jx, -h * .5f + y * cy + jy, 0);
                }
            int count = nx * ny * 2;
            var pane = new Pane { t = go.transform, kind = kind, w = w, h = h, rest = new Vector3[count * 3], now = new Vector3[count * 3], tint = new Color32[count * 3], shards = new Shard[count] };
            var bary = new List<Vector3>(count * 3);
            var index = new int[count * 3];
            int n = 0;
            for (int y = 0; y < ny; y++)
                for (int x = 0; x < nx; x++)
                {
                    Vector3 a = grid[y * (nx + 1) + x], b = grid[y * (nx + 1) + x + 1], c = grid[(y + 1) * (nx + 1) + x + 1], d = grid[(y + 1) * (nx + 1) + x];
                    bool flip = Random.value < .5f;
                    Put(pane, ref n, a, flip ? b : c, d, bary);
                    Put(pane, ref n, flip ? b : a, flip ? c : b, flip ? d : c, bary);
                }
            for (int i = 0; i < index.Length; i++) index[i] = i;
            System.Array.Copy(pane.rest, pane.now, pane.rest.Length);
            var mesh = new Mesh { name = "Reality" };
            mesh.MarkDynamic();
            mesh.vertices = pane.rest;
            mesh.SetUVs(0, bary);
            mesh.colors32 = pane.tint;
            mesh.triangles = index;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 60f);
            pane.mesh = mesh;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var draw = go.AddComponent<MeshRenderer>();
            draw.sharedMaterial = window;
            Plain(draw);
            panes.Add(pane);
            pieces += count;
        }

        static void Plain(Renderer draw)
        {
            draw.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            draw.receiveShadows = false;
            draw.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        }

        static void Put(Pane pane, ref int n, Vector3 a, Vector3 b, Vector3 c, List<Vector3> bary)
        {
            int v = n * 3;
            pane.rest[v] = a; pane.rest[v + 1] = b; pane.rest[v + 2] = c;
            bary.Add(new Vector3(1, 0, 0)); bary.Add(new Vector3(0, 1, 0)); bary.Add(new Vector3(0, 0, 1));
            pane.shards[n].middle = (a + b + c) / 3f;
            n++;
        }

        // Where a line from a point meets the room, and which surface it is.
        Vector3 Meet(Vector3 from, Vector3 way, out Pane met)
        {
            float best = float.MaxValue; met = null;
            foreach (var pane in panes)
            {
                Vector3 normal = pane.t.forward;
                float slope = Vector3.Dot(way, normal);
                if (Mathf.Abs(slope) < 1e-4f) continue;
                float far = Vector3.Dot(pane.t.position - from, normal) / slope;
                if (far < .02f || far >= best) continue;
                Vector3 local = pane.t.InverseTransformPoint(from + way * far);
                if (Mathf.Abs(local.x) <= pane.w * .5f + .05f && Mathf.Abs(local.y) <= pane.h * .5f + .05f) { best = far; met = pane; }
            }
            return from + way * (best < 50f ? best : 2.5f);
        }

        // ---------------------------------------------------------------- breaking

        void Launch(Pane pane, ref Shard s, float at)
        {
            s.set = true; s.at = at; loose++;
            s.axis = Random.onUnitSphere; s.spin = Random.Range(140f, 520f);
            // Walls go outwards, away from the player.
            if (pane.kind == 0) { s.life = Random.Range(1.2f, 1.7f); s.push = new Vector3(Random.Range(-.5f, .5f), Random.Range(0, 1.3f), pane.outward * Random.Range(.5f, 1.9f)); }
            else if (pane.kind == 1) { s.life = Random.Range(.7f, 1f); s.push = new Vector3(Random.Range(-.2f, .2f), Random.Range(-.2f, .2f), 0); }
            else { s.life = Random.Range(.6f, .9f); s.push = new Vector3(Random.Range(-.4f, .4f), Random.Range(-.4f, .4f), 0); }
            endAt = Mathf.Max(endAt, s.at + s.life);
        }

        void Aim(Pane pane)
        {
            pane.fall = pane.t.InverseTransformDirection(Vector3.down) * 7f;
            pane.outward = Vector3.Dot(pane.t.forward, pane.t.position - Head) < 0 ? -1 : 1;
        }

        // A window smashed out of the room at a point: the pieces within reach fall away, from the
        // middle outwards, and the wall round the gap is left cracked, fainter the further out.
        void Smash(Vector3 at, float reach)
        {
            locked = true;
            float now = Time.time, veined = reach * 2.1f;
            foreach (var pane in panes)
            {
                if (Mathf.Abs(Vector3.Dot(at - pane.t.position, pane.t.forward)) > veined) continue;
                Aim(pane);
                Vector3 local = pane.t.InverseTransformPoint(at);
                bool marked = false;
                for (int i = 0; i < pane.shards.Length; i++)
                {
                    ref Shard s = ref pane.shards[i];
                    if (s.set) continue;
                    float far = Vector3.Distance(s.middle, local);
                    if (far > veined) continue;
                    // The edge of the gap is ragged: some pieces hold on further in, some go further out.
                    if (far < reach * Random.Range(.72f, 1.12f)) { Launch(pane, ref s, now + far * .28f + Random.Range(0, .1f)); continue; }
                    // Cracks run out from the gap along some of the joints and not others.
                    float vein = (1 - Mathf.InverseLerp(reach * .8f, veined, far)) * (Random.value < .6f ? 1f : .25f);
                    byte lit = (byte)(235 * Mathf.Clamp01(vein));
                    int v = i * 3;
                    if (lit > pane.tint[v].a) { pane.tint[v].a = pane.tint[v + 1].a = pane.tint[v + 2].a = lit; marked = true; }
                }
                if (marked) pane.mesh.colors32 = pane.tint;
            }
            Sparks(at, 18);
        }

        void Loosen(float dt)
        {
            if (wind && wind.clip) wind.volume = Mathf.MoveTowards(wind.volume, stage == Stage.Fall ? .55f : .1f + .4f * Mathf.Clamp01(loose / Mathf.Max(1f, pieces * .35f)), dt * .4f);
        }

        // ---------------------------------------------------------------- words

        void Signs()
        {
            signs = new GameObject("Opening • signs").transform;
            signs.SetParent(room, false);
            signs.SetPositionAndRotation(Head + Ahead * .9f + Vector3.down * .34f, Quaternion.LookRotation(Ahead));
            caption = Word("", signs, Vector3.zero, .0046f, new Color(.85f, 1f, .97f));
            title = new[]
            {
                Word("BLADE TRAIL", signs, new Vector3(0, .62f, 0), .013f, Color.white),
                Word("벽 너머에 길이 있다", signs, new Vector3(0, .54f, 0), .0058f, new Color(.8f, 1f, .97f)),
            };
        }

        TextMesh Word(string text, Transform parent, Vector3 at, float size, Color colour)
        {
            var go = new GameObject("Words");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            var mesh = go.AddComponent<TextMesh>();
            mesh.text = text; mesh.anchor = TextAnchor.MiddleCenter; mesh.alignment = TextAlignment.Center;
            mesh.fontSize = 96; mesh.characterSize = size; mesh.color = colour;
            if (font) { mesh.font = font; go.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
            return mesh;
        }

        // The words keep in front of the player, below the line of sight, and come round slowly.
        void FollowSigns(float dt)
        {
            if (!signs) return;
            Vector3 want = Head + Ahead * .9f + Vector3.down * .34f;
            signs.position = Vector3.Lerp(signs.position, want, 1 - Mathf.Exp(-dt * 2.5f));
            Vector3 to = Vector3.ProjectOnPlane(signs.position - Head, Vector3.up);
            if (to.sqrMagnitude > .01f) signs.rotation = Quaternion.LookRotation(to);
        }

        void Weapons(bool shown)
        {
            if (!shown)
            {
                foreach (var item in FindObjectsByType<JobEquipment>(FindObjectsSortMode.None)) held.Add(item.gameObject);
                foreach (var bow in FindObjectsByType<CampBow>(FindObjectsSortMode.None)) held.Add(bow.gameObject);
            }
            foreach (var go in held) if (go && go.activeSelf != shown) go.SetActive(shown);
            // The game's own panels (class choice, health, tips) belong to the valley, not to the room.
            if (!shown) foreach (var sheet in FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (sheet.enabled) sheets.Add(sheet);
            foreach (var sheet in sheets) if (sheet) sheet.enabled = shown;
            if (shown) { held.Clear(); sheets.Clear(); }
        }

        // ---------------------------------------------------------------- hands

        void Hands(float dt)
        {
            foreach (var hand in hands)
            {
                if (hand == null || !hand.t) continue;
                Vector3 at = hand.t.position;
                if (dt > 1e-5f) hand.speed = Vector3.Lerp(hand.speed, (at - hand.last) / dt, .5f);
                hand.last = at;
            }
        }

        Hand Near(Vector3 point, float reach)
        {
            foreach (var hand in hands)
                if (hand != null && hand.t && hand.t.gameObject.activeInHierarchy && (hand.t.position - point).sqrMagnitude < reach * reach) return hand;
            return null;
        }

        void Buzz(Hand hand, float gain, float seconds)
        {
            if (!rig) return;
            if (hand != null) rig.Buzz(hand.left, gain, seconds);
            else { rig.Buzz(true, gain, seconds); rig.Buzz(false, gain, seconds); }
        }

        // Set from outside to move on a step, as Enter does.
        public static bool Step;

        static bool Enter()
        {
            if (Step) { Step = false; return true; }
            var keys = Keyboard.current;
            return keys != null && (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame);
        }

        // ---------------------------------------------------------------- 1  the crack

        // The crack is not a drawing: it is a slit in the room itself, hanging in the air, and the
        // valley is seen through it (RealityWindow.shader). It opens a little as a hand comes near.
        // Touched, it leaps away to the wall behind it and breaks that open.
        Transform crack; bool crackArmed; float crackWide = .008f, crackSize = 1, leapAt = -1; Vector3 leapFrom, leapTo;
        readonly Vector4[] crackLine = new Vector4[8];
        Hand toucher;

        void Crack()
        {
            crack = new GameObject("Opening • crack").transform;
            crack.SetParent(room, false);
            crack.SetPositionAndRotation(Head + Ahead * .5f + Vector3.down * .08f, Quaternion.LookRotation(Ahead));
            // A ragged line from top to bottom, shut at both ends and widest about the middle.
            for (int i = 0; i < 8; i++)
            {
                float k = i / 7f;
                float side = i == 0 || i == 7 ? 0 : (i % 2 == 0 ? -1 : 1) * Random.Range(.012f, .034f);
                float wide = Mathf.Sin(k * Mathf.PI) * Random.Range(.6f, 1.15f);
                crackLine[i] = new Vector4(side, Mathf.Lerp(.17f, -.17f, k), i == 0 || i == 7 ? 0 : wide, 0);
            }
            window.SetVectorArray("_CrackLine", crackLine);
        }

        void ShowCrack()
        {
            if (!crack) { window.SetVector("_CrackAt", Vector4.zero); return; }
            Vector3 at = crack.position, face = crack.forward;
            window.SetVector("_CrackAt", new Vector4(at.x, at.y, at.z, 1));
            window.SetVector("_CrackFace", face);
            window.SetVector("_CrackRight", crack.right / crackSize);
            window.SetVector("_CrackUp", crack.up / crackSize);
            window.SetFloat("_CrackWide", crackWide);
        }

        void CrackStep(float dt)
        {
            if (leapAt >= 0)
            {
                // Away to the wall, growing as it goes, and through it.
                float k = Mathf.Clamp01((Time.time - leapAt) / .45f);
                float ease = k * k;
                crack.position = Vector3.Lerp(room.TransformPoint(leapFrom), room.TransformPoint(leapTo), ease);
                crackSize = Mathf.Lerp(1, 5f, ease);
                crackWide = Mathf.Lerp(crackWide, .05f, 1 - Mathf.Exp(-dt * 12f));
                ShowCrack();
                if (k < 1) return;
                Vector3 wall = crack.position;
                Destroy(crack.gameObject); crack = null;
                window.SetVector("_CrackAt", Vector4.zero);
                Fireflies(wall);
                Smash(wall, .55f);
                Crash();
                Buzz(null, .7f, .2f);
                Wind();
                foreach (var word in title) if (word) Destroy(word.gameObject);
                Go(Stage.Seep, "");
                return;
            }
            // It breathes, and gapes as a hand comes near.
            float nearest = 1;
            foreach (var hand in hands) if (hand != null && hand.t) nearest = Mathf.Min(nearest, Vector3.Distance(hand.t.position, crack.position));
            float want = Mathf.Lerp(.03f, .008f, Mathf.InverseLerp(.12f, .45f, nearest)) + .0025f * Mathf.Sin(Time.unscaledTime * 3.5f);
            crackWide = Mathf.Lerp(crackWide, want, 1 - Mathf.Exp(-dt * 8f));
            ShowCrack();
            // A hand resting where the crack appears must leave it first.
            if (!crackArmed) { crackArmed = Time.unscaledTime - shownAt > .8f && Near(crack.position, .2f) == null; return; }
            toucher = Near(crack.position, .11f);
            if (toucher == null && !Enter()) return;
            locked = true;
            Vector3 from = Head, way = (crack.position - from).normalized;
            Vector3 wall0 = Meet(from, way, out _);
            firstGap = room.InverseTransformPoint(wall0);
            leapFrom = crack.localPosition; leapTo = firstGap; leapAt = Time.time;
            Chime(1f);
            Buzz(toucher, .6f, .15f);
        }

        // ---------------------------------------------------------------- 2  what comes in

        ParticleSystem flies; readonly List<Tuft> grass = new List<Tuft>(); Mesh[] blades; float sown;

        void Fireflies(Vector3 at)
        {
            var go = new GameObject("Opening • fireflies");
            go.transform.SetParent(room, false);
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation((Head - at).normalized));
            flies = go.AddComponent<ParticleSystem>();
            flies.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = flies.main;
            main.loop = true; main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.15f, .55f);
            main.startSize = new ParticleSystem.MinMaxCurve(.01f, .026f);
            main.startColor = new ParticleSystem.MinMaxGradient(Teal, new Color(1f, .93f, .55f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 260;
            var emit = flies.emission; emit.rateOverTime = 12;
            var shape = flies.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 32; shape.radius = .22f;
            var drift = flies.noise; drift.enabled = true; drift.strength = .32f; drift.frequency = .45f;
            var fade = flies.colorOverLifetime; fade.enabled = true;
            var ramp = new Gradient();
            ramp.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .15f), new GradientAlphaKey(1, .7f), new GradientAlphaKey(0, 1) });
            fade.color = ramp;
            var draw = go.GetComponent<ParticleSystemRenderer>();
            draw.sharedMaterial = glow; Plain(draw);
            flies.Play();
        }

        void Sparks(Vector3 at, int count)
        {
            if (!flies) return;
            var burst = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                burst.position = at + Random.insideUnitSphere * .2f;
                burst.velocity = (Head - at).normalized * Random.Range(.2f, .9f) + Random.insideUnitSphere * .35f;
                flies.Emit(burst, 1);
            }
        }

        // Grass through the real floor, thicker as the room opens.
        void Sow(float dt)
        {
            float now = Time.time;
            foreach (var tuft in grass)
                if (tuft.t) tuft.t.localScale = Vector3.one * (tuft.size * Mathf.SmoothStep(0, 1, (now - tuft.born) / .9f));
            if (stage == Stage.Crack || stage == Stage.Fall || grass.Count >= 110) return;
            sown += dt * (2.5f + 9f * Mathf.Clamp01(loose / Mathf.Max(1f, pieces * .3f)));
            while (sown >= 1 && grass.Count < 110)
            {
                sown -= 1;
                if (blades == null) blades = new[] { Blades(1), Blades(2), Blades(3) };
                float floor = .025f;
                foreach (var pane in panes) if (pane.kind == 1) { floor = pane.t.localPosition.y + .005f; break; }
                Vector3 head = room.InverseTransformPoint(Head);
                Vector2 spot = Random.insideUnitCircle.normalized * Mathf.Lerp(.35f, 2f, Mathf.Sqrt(Random.value));
                var go = new GameObject("Grass");
                go.transform.SetParent(room, false);
                go.transform.localPosition = new Vector3(head.x + spot.x, floor, head.z + spot.y);
                go.transform.localRotation = Quaternion.Euler(0, Random.Range(0, 360f), 0);
                go.transform.localScale = Vector3.zero;
                go.AddComponent<MeshFilter>().sharedMesh = blades[Random.Range(0, blades.Length)];
                var draw = go.AddComponent<MeshRenderer>(); draw.sharedMaterial = glow; Plain(draw);
                grass.Add(new Tuft { t = go.transform, born = now, size = Random.Range(.7f, 1.35f) });
            }
        }

        static Mesh Blades(int seed)
        {
            var dice = new System.Random(seed * 97);
            float Roll(float a, float b) => a + (float)dice.NextDouble() * (b - a);
            var points = new List<Vector3>(); var tints = new List<Color>(); var index = new List<int>();
            Color root = new Color(.1f, .34f, .16f), tip = new Color(.5f, .9f, .42f);
            for (int i = 0; i < 7; i++)
            {
                float turn = Roll(0, Mathf.PI * 2), out_ = Roll(0, .045f), tall = Roll(.08f, .17f), lean = Roll(.01f, .06f);
                Vector3 foot = new Vector3(Mathf.Cos(turn) * out_, 0, Mathf.Sin(turn) * out_);
                Vector3 side = new Vector3(-Mathf.Sin(turn), 0, Mathf.Cos(turn)) * .007f;
                Vector3 top = foot + new Vector3(Mathf.Cos(turn) * lean, tall, Mathf.Sin(turn) * lean);
                int v = points.Count;
                points.Add(foot - side); points.Add(foot + side); points.Add(top);
                tints.Add(root); tints.Add(root); tints.Add(tip);
                index.Add(v); index.Add(v + 1); index.Add(v + 2);
            }
            var mesh = new Mesh { name = "Grass" };
            mesh.SetVertices(points); mesh.SetColors(tints); mesh.SetTriangles(index, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---------------------------------------------------------------- 3  the slime

        Transform slime, slimeLook; Hand catcher; Vector3 hopFrom, hopTo, flight; float hopAt, hopFor, slimeHigh, thrownAt; int thrown; bool flying, landed;
        const float SlimeSize = .3f;

        void Slime()
        {
            slime = new GameObject("Opening • slime").transform;
            slime.SetParent(room, false);
            GameObject model = null;
            foreach (var t in Resources.FindObjectsOfTypeAll<Transform>())
                if (t.gameObject.scene.IsValid() && t.name.StartsWith("Meadow slime") && t.GetComponent<MeshRenderer>() && t.GetComponent<MeshFilter>())
                {
                    // Only the look of it: the mesh and its material.
                    model = new GameObject("Look");
                    model.AddComponent<MeshFilter>().sharedMesh = t.GetComponent<MeshFilter>().sharedMesh;
                    model.AddComponent<MeshRenderer>().sharedMaterials = t.GetComponent<MeshRenderer>().sharedMaterials;
                    float wide = Mathf.Max(.01f, model.GetComponent<MeshFilter>().sharedMesh.bounds.size.x * t.lossyScale.x);
                    model.transform.localScale = t.lossyScale * (SlimeSize / wide);
                    break;
                }
            if (!model)
            {
                model = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(model.GetComponent<Collider>());
                model.transform.localScale = new Vector3(SlimeSize, SlimeSize * .7f, SlimeSize);
                model.transform.localPosition = Vector3.up * SlimeSize * .35f;
                model.GetComponent<MeshRenderer>().sharedMaterial = new Material(Shader.Find("Sprites/Default")) { color = new Color(.45f, .95f, .75f) };
            }
            slimeLook = model.transform;
            slimeLook.SetParent(slime, false);
            slime.localPosition = firstGap;
            Hop(firstGap, Ground(Head + Ahead * .7f), .9f, .45f);
            Chime(1.26f);
        }

        void Hop(Vector3 from, Vector3 to, float seconds, float high)
        {
            hopFrom = from; hopTo = to; hopAt = Time.time; hopFor = seconds; slimeHigh = high; flying = false;
            slime.localScale = Vector3.one; slimeLook.localRotation = Quaternion.identity;
        }

        Vector3 Ground(Vector3 world)
        {
            Vector3 at = room.InverseTransformPoint(world);
            float floor = .025f;
            foreach (var pane in panes) if (pane.kind == 1) { floor = pane.t.localPosition.y; break; }
            at.y = floor;
            return at;
        }

        Vector3 SlimeBody => slime.position + Vector3.up * (SlimeSize * .3f);

        void SlimeStep(float dt)
        {
            if (!slime) return;
            float now = Time.time;
            if (catcher != null)
            {
                // In the hand it squirms; let go with a swing and it flies.
                if (catcher.t && catcher.grip.IsPressed())
                {
                    slime.position = catcher.t.position - Vector3.up * (SlimeSize * .3f);
                    float squirm = 1 + .12f * Mathf.Sin(now * 14f);
                    slime.localScale = new Vector3(2 - squirm, squirm, 2 - squirm);
                    return;
                }
                Vector3 swing = catcher.speed;
                Hand from = catcher; catcher = null;
                if (swing.magnitude < 1.1f) { Hop(slime.localPosition, Ground(slime.position), .35f, 0); return; }
                Throw(swing.normalized * Mathf.Clamp(swing.magnitude * 1.35f, 3f, 8f));
                Buzz(from, .7f, .08f);
                return;
            }
            if (flying)
            {
                flight += Vector3.down * (5f * dt);
                Vector3 step = flight * dt;
                Vector3 hit = Meet(SlimeBody, step.normalized, out Pane met);
                slimeLook.Rotate(640 * dt, 0, 0, Space.Self);
                if (met == null || (hit - SlimeBody).magnitude > step.magnitude + SlimeSize * .3f)
                {
                    slime.position += step;
                    // Lost somewhere out in the valley: it comes back the way it went.
                    if (now - thrownAt > 2.2f) Struck(slime.position, null);
                    return;
                }
                Struck(hit, met);
                return;
            }
            float k = Mathf.Clamp01((now - hopAt) / hopFor);
            Vector3 at = Vector3.Lerp(hopFrom, hopTo, k);
            at.y += Mathf.Sin(k * Mathf.PI) * slimeHigh;
            slime.localPosition = at;
            float squash = k >= 1 ? 1 - .22f * Mathf.Exp(-(now - hopAt - hopFor) * 9f) : 1 + .18f * Mathf.Sin(k * Mathf.PI);
            slime.localScale = new Vector3(2 - squash, squash, 2 - squash);
            Vector3 look = Vector3.ProjectOnPlane(Head - slime.position, Vector3.up);
            if (look.sqrMagnitude > .01f) slime.rotation = Quaternion.LookRotation(look);
            if (k >= 1 && now - hopAt - hopFor > .45f)
            {
                // It hops about in front of the player, high enough to be caught without stooping.
                if (!landed) { landed = true; if (caption) caption.text = "슬라임을 잡아서(그립) 벽에 던지세요"; }
                Hop(slime.localPosition, Ground(Head + Ahead * Random.Range(.45f, .75f) + eye.transform.right * Random.Range(-.4f, .4f)), 1f, Random.Range(.8f, 1.05f));
            }
            if (!landed) return;
            foreach (var hand in hands)
            {
                if (hand == null || !hand.t || !hand.grip.IsPressed()) continue;
                if ((hand.t.position - SlimeBody).sqrMagnitude > .2f * .2f) continue;
                catcher = hand; Buzz(hand, .5f, .1f); Chime(1.6f);
                return;
            }
            if (Enter()) Throw((Ahead + Vector3.up * .25f).normalized * 5f);
        }

        void Throw(Vector3 speed)
        {
            flight = speed; flying = true; thrownAt = Time.time;
            slime.localScale = Vector3.one;
        }

        void Struck(Vector3 at, Pane pane)
        {
            // The floor only stops it.
            if (pane != null && pane.kind == 1) { Hop(slime.localPosition, Ground(slime.position), .3f, .15f); return; }
            thrown++;
            Buzz(null, .8f, .15f);
            Crash();
            if (thrown >= Throws)
            {
                Sparks(at, 40);
                Destroy(slime.gameObject); slime = null;
                Break(at);
                return;
            }
            if (pane != null) Smash(at, 1f);
            if (caption) caption.text = thrown == Throws - 1 ? "한 번만 더!" : "한 번 더 던지세요";
            Hop(slime.localPosition, Ground(Head + Ahead * .65f), .9f, .5f);
        }

        // ---------------------------------------------------------------- 4  the collapse

        // Everything that still stands goes, from a point outwards.
        void Break(Vector3 from)
        {
            Go(Stage.Fall, "");
            locked = true;
            Buzz(null, .9f, .35f);
            Rumble();
            if (flies) { var emit = flies.emission; emit.rateOverTime = 0; }
            float now = Time.time;
            foreach (var pane in panes)
            {
                Aim(pane);
                for (int i = 0; i < pane.shards.Length; i++)
                {
                    ref Shard s = ref pane.shards[i];
                    if (s.set) continue;
                    float far = Vector3.Distance(pane.t.TransformPoint(s.middle), from);
                    Launch(pane, ref s, now + far * Spread + Random.Range(0, .22f) + (pane.kind == 1 ? 1.1f : pane.kind == 2 ? .2f : .1f));
                }
            }
        }

        void Fall()
        {
            float now = Time.time;
            foreach (var pane in panes)
            {
                bool moved = false;
                for (int i = 0; i < pane.shards.Length; i++)
                {
                    ref Shard s = ref pane.shards[i];
                    if (!s.set || s.gone) continue;
                    float u = now - s.at;
                    if (u < -Warn) continue;
                    moved = true;
                    int v = i * 3;
                    if (u < 0)
                    {
                        // The crack runs ahead of the break.
                        byte lit = (byte)(255 * (1 + u / Warn));
                        if (lit > pane.tint[v].a) pane.tint[v].a = pane.tint[v + 1].a = pane.tint[v + 2].a = lit;
                        continue;
                    }
                    float k = u / s.life;
                    if (k >= 1)
                    {
                        pane.now[v] = pane.now[v + 1] = pane.now[v + 2] = s.middle;
                        pane.tint[v].a = pane.tint[v + 1].a = pane.tint[v + 2].a = 0;
                        s.gone = true;
                        continue;
                    }
                    float size = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.4f, 1, k));
                    Quaternion roll = Quaternion.AngleAxis(s.spin * u, s.axis);
                    Vector3 at = s.middle + s.push * u + pane.fall * (.5f * u * u);
                    for (int j = 0; j < 3; j++) pane.now[v + j] = at + roll * ((pane.rest[v + j] - s.middle) * size);
                    pane.tint[v].a = pane.tint[v + 1].a = pane.tint[v + 2].a = 255;
                }
                if (!moved) continue;
                pane.mesh.vertices = pane.now;
                pane.mesh.colors32 = pane.tint;
            }
            if (stage == Stage.Fall && now > endAt + .1f) Finish();
        }

        void Finish()
        {
            Weapons(true);
            Unsee();
            Clear();
            if (room) Destroy(room.gameObject);
            Running = false;
            enabled = false;
            if (wind) wind.Stop();
            Debug.Log("[TrailOpening] Finished: passthrough off, the valley is open.");
            Destroy(gameObject, 4f);
        }

        void Update()
        {
            if (!Running) return;
            float dt = Time.deltaTime;
            Hands(dt);
            FollowSigns(dt);
            Sow(dt);
            Loosen(dt);
            switch (stage)
            {
                case Stage.Crack:
                    Scan();
                    CrackStep(dt);
                    break;
                case Stage.Seep:
                    // A moment to watch what comes in, then something else comes in.
                    if (Time.time - stageAt > 2.6f || Enter()) { Go(Stage.Slime, ""); Slime(); }
                    break;
                case Stage.Slime:
                    SlimeStep(dt);
                    break;
            }
            Fall();
        }

        // ---------------------------------------------------------------- sound

        static AudioClip Clip(string name, float seconds, System.Func<float, System.Random, float> wave)
        {
            const int rate = 44100;
            int n = (int)(rate * seconds);
            var data = new float[n];
            var dice = new System.Random(11);
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(wave(i / (float)rate, dice), -1, 1);
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        AudioClip chime;

        // A small bell: two partials dying away.
        void Chime(float pitch)
        {
            if (!voice) return;
            if (!chime) chime = Clip("Opening chime", 1.1f, (t, _) => (Mathf.Sin(t * 6.2832f * 880) * .5f + Mathf.Sin(t * 6.2832f * 1318.5f) * .3f) * Mathf.Exp(-t * 4.5f) * .5f);
            voice.pitch = pitch; voice.PlayOneShot(chime, .7f);
        }

        AudioClip crash;

        // A window going: a thump with a spray of bright splinters after it.
        void Crash()
        {
            if (!voice) return;
            float low = 0, last = 0;
            if (!crash) crash = Clip("Opening crash", 1.3f, (t, dice) =>
            {
                float white = (float)dice.NextDouble() * 2 - 1;
                low += (white - low) * .06f;
                float bright = white - last; last = white;
                float thump = (Mathf.Sin(t * 6.2832f * (75 - 50 * t)) * .7f + low * 2f) * Mathf.Exp(-t * 8f);
                float splinters = bright * .35f * Mathf.Exp(-t * 3.2f) * (.4f + .6f * Mathf.Abs(Mathf.Sin(t * 53f) * Mathf.Sin(t * 31f)));
                return thump + splinters;
            });
            voice.pitch = Random.Range(.92f, 1.08f); voice.PlayOneShot(crash, 1f);
        }

        // The valley's air through the holes: slow noise, looped.
        void Wind()
        {
            if (!wind || wind.clip) return;
            float low = 0, lower = 0;
            const float seconds = 6f;
            wind.clip = Clip("Opening wind", seconds, (t, dice) =>
            {
                low += ((float)dice.NextDouble() * 2 - 1 - low) * .035f;
                lower += (low - lower) * .08f;
                // The same at both ends, so the loop does not click.
                float gust = .55f + .45f * Mathf.Sin(t / seconds * 6.2832f * 2);
                float ends = Mathf.Clamp01(t / .3f) * Mathf.Clamp01((seconds - t) / .3f);
                return lower * 9f * gust * ends;
            });
            wind.Play();
        }

        // Stone giving way: a low roll of filtered noise with sharp cracks scattered over it.
        void Rumble()
        {
            if (!voice) return;
            const float seconds = 3.8f;
            float low = 0, mid = 0, snap = 0;
            var clip = Clip("Opening rumble", seconds, (t, dice) =>
            {
                float white = (float)dice.NextDouble() * 2 - 1;
                low += (white - low) * .012f; mid += (white - mid) * .12f;
                if (dice.NextDouble() < (t < 2.8f ? .0009 : .0002)) snap = 1;
                snap *= .9965f;
                float swell = Mathf.Clamp01(t / .15f) * Mathf.Clamp01((seconds - t) / 1.4f);
                return (low * 5.5f + mid * snap * 1.4f) * swell * .8f;
            });
            voice.pitch = 1; voice.PlayOneShot(clip, 1f);
        }

        void OnDestroy()
        {
            if (Running) { Unsee(); Running = false; }
            Weapons(true);
            foreach (var hand in hands) hand?.grip?.Dispose();
            if (room) Destroy(room.gameObject);
            if (window) Destroy(window);
            if (paint) Destroy(paint);
            if (glow) Destroy(glow);
        }
    }
}
