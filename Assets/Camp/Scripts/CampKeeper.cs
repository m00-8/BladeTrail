using UnityEngine;

namespace BladeTrail
{
    // A shopkeeper: the camp's character model with its own colours, a hat and a tool. Left alone
    // the keeper works at a trade, hammering at the anvil or stirring the cauldron; when a customer
    // comes up, the keeper walks over to the counter and turns to look at them.
    // In the editor, out of play, the same figure is stood at its work so the camp can be seen as it will be;
    // that figure is never saved with the scene.
    [ExecuteAlways]
    [SelectionBase]
    [DisallowMultipleComponent]
    public sealed class CampKeeper : MonoBehaviour
    {
        public enum Craft { None, Hammer, Stir }

        public string title = "상인";
        [Tooltip("손님이 다가왔을 때 화면에 나오는 말")] public string line = "";
        public Color tint = Color.white;
        [Min(.5f)] public float build = 1f, stature = 1f;
        public Mesh hat; public Material[] hatMaterials;
        [Tooltip("머리뼈에서 모자 밑단까지, 위쪽으로")] public float hatLift = .1f;
        public Mesh tool; public Material[] toolMaterials;
        public Vector3 toolOffset; public Vector3 toolTurn;
        [Tooltip("왼손에 드는 것. 대장장이의 집게 같은")] public Mesh grip; public Material[] gripMaterials;
        [Tooltip("몸에 걸치는 것. 가슴과 골반 뼈에 건다")] public Mesh bib, skirt; public Material[] garbMaterials;
        [Min(.5f)] public float notice = 3.4f;
        [Range(0, 80)] public float turn = 55f;

        [Header("일")]
        public Craft craft;
        [Tooltip("손님을 맞는 계산대 자리와 그때 바라보는 방향. 가게 기준. 일하는 자리는 이 오브젝트가 놓인 곳이다")] public Vector3 serveSpot; public float serveTurn;
        [Tooltip("계산대와 일하는 자리 사이에 거쳐 가는 곳")] public bool detour; public Vector3 via;
        [Tooltip("망치가 떨어질 때 튀는 불티")] public ParticleSystem strike;
        [Tooltip("모루 윗면의 한가운데. 망치와 달군 쇠가 정확히 여기에 닿는다")] public Transform anvil;
        [Min(.5f)] public float attend = 3.8f;

        Transform head, neck, upperArm, forearm, thighL, thighR;
        Transform pelvis, spine, chest, upperArmL, forearmL, shinL, shinR, footL, footR;
        Vector3 pelvisRest; float leg;
        Transform handR, handL, toolR, toolL;
        // What a hand holds is not hung on the hand itself: the figure is made broader than it is tall,
        // and a thing turned under such a bone is drawn stretched. It stands beside the figure and is
        // carried to the hand each frame, by where and how it sat in the hand to begin with.
        Quaternion turnR = Quaternion.identity, turnL = Quaternion.identity; Vector3 offR, offL;
        // The hammer's head sits this far down its haft and its faces this far from the middle of the head;
        // the bar in the tongs lies this far from the hand and is this thick.
        const float HaftReach = .41f, HeadHalf = .113f, BarReach = .66f, BarHalf = .0105f;
        float yaw, pitch;
        static readonly int Tint = Shader.PropertyToID("_Color");

        // The way from the counter to the work, in the shop's own space.
        Vector3[] path;
        float total, walked, facing, homeTurn, workTurn, working, stride, beat;
        Vector3 workSpot;
        bool serving, struck;

        // ---- a customer's work

        // A weapon handed over the counter to be worked. The smith comes to the counter and holds the
        // tongs out (Offering); the piece is put in them (Hand); it is carried to the anvil and beaten the
        // number of times asked, Struck telling of each blow as it lands; then it is brought back and held
        // out again (Finished and Offering) until it is taken (Collect). While the smith has it, the piece
        // is moved here, after the bones, so that it sits in the jaws exactly.
        enum Job { None, Take, Carry, Beat, Return, Give }
        Job job; Transform piece; int blows, blow; float offer, carrying, lastBlow;
        MeshFilter tongs; Mesh tongsAndBar, tongsAlone;
        // The blow that has just landed, of how many, and where on the anvil.
        public event System.Action<int, int, Vector3> Struck;
        public bool CanWork => craft == Craft.Hammer && path != null && anvil && toolL && toolR && handL && handR && upperArmL && forearmL;
        public bool Busy => job != Job.None;
        public bool Offering => (job == Job.Take || job == Job.Give) && offer >= 1;
        public bool Finished => job == Job.Give;
        // Where the tongs hold a piece, in the tongs' own space: gripped at its middle, lying across them
        // with its back to the smith. On the anvil the part that is beaten lies this far to the side of the
        // jaws, and its middle this far above the face.
        static readonly Vector3 InJaws = new Vector3(0, -.43f, 0);
        static readonly Quaternion JawTurn = Quaternion.LookRotation(Vector3.up, Vector3.forward);
        const float JawReach = .43f, PieceAside = .16f, PieceHalf = .021f, PieceSlope = 12f;

        public bool Commission(int count)
        {
            if (!CanWork || Busy || count < 1) return false;
            job = Job.Take; blows = count; blow = 0; offer = 0;
            Bar(false);
            return true;
        }
        // Where a piece in the tongs is just now.
        public void Jaws(out Vector3 at, out Quaternion turn)
        {
            at = toolL.TransformPoint(InJaws); turn = toolL.rotation * JawTurn;
        }
        public void Hand(Transform work)
        {
            if (job != Job.Take || !work) return;
            piece = work; job = Job.Carry;
        }
        public Transform Collect()
        {
            if (job != Job.Give) return null;
            var work = piece;
            piece = null; job = Job.None; blows = blow = 0;
            Bar(true);
            return work;
        }
        // The bar from the fire is part of the tongs' own model, the second of its two materials. With a
        // customer's piece in the jaws it is left out.
        void Bar(bool shown)
        {
            if (!tongs && toolL) tongs = toolL.GetComponent<MeshFilter>();
            if (!tongs) return;
            if (!tongsAndBar) tongsAndBar = tongs.sharedMesh;
            if (!tongsAlone && tongsAndBar && tongsAndBar.isReadable && tongsAndBar.subMeshCount > 1)
            {
                tongsAlone = Instantiate(tongsAndBar);
                tongsAlone.name = tongsAndBar.name + " (empty)";
                tongsAlone.SetTriangles(new int[0], 1);
            }
            tongs.sharedMesh = shown || !tongsAlone ? tongsAndBar : tongsAlone;
        }
        void OnDestroy() { if (tongsAlone) Destroy(tongsAlone); }

        // The tongs held out in front with a piece in them: low and close while it is carried, out over
        // the counter and tipped towards the customer while it is given or taken.
        void Bear()
        {
            bool held = job != Job.None && job != Job.Beat;
            carrying = Mathf.MoveTowards(carrying, held && working <= 0 ? 1 : 0, Time.deltaTime * 4f);
            bool counter = (job == Job.Take || job == Job.Give) && walked <= 0 && Mathf.Abs(Mathf.DeltaAngle(facing, homeTurn)) < 4;
            offer = Mathf.MoveTowards(offer, counter ? 1 : 0, Time.deltaTime * 3.2f);
            if (carrying <= 0) return;
            float o = Mathf.SmoothStep(0, 1, offer);
            Vector3 grip = transform.TransformPoint(Vector3.Lerp(new Vector3(-.22f, 1.12f, .22f), new Vector3(-.14f, 1.3f, .3f), o));
            float down = Mathf.Lerp(30, 20, o) * Mathf.Deg2Rad;
            Vector3 way = transform.forward * Mathf.Cos(down) - transform.up * Mathf.Sin(down);
            Quaternion pointing = Quaternion.LookRotation(Vector3.Cross(transform.up, -way), -way);
            Reach(upperArmL, forearmL, handL, turnL, offL, grip, pointing, transform.rotation * new Vector3(-.7f, -.5f, -.4f), Mathf.SmoothStep(0, 1, carrying));
        }

        // Where a customer stands: in front of the counter, wherever the keeper is just now.
        public Vector3 Front
        {
            get
            {
                // Out of play the path has not been laid yet.
                bool works = craft != Craft.None;
                Vector3 spot = works ? serveSpot : transform.localPosition;
                Quaternion way = Quaternion.Euler(0, works ? serveTurn : transform.localEulerAngles.y, 0);
                var parent = transform.parent;
                Vector3 p = parent ? parent.TransformPoint(spot) + parent.rotation * way * Vector3.forward * 1.6f : spot + way * Vector3.forward * 1.6f;
                p.y = 0; return p;
            }
        }

#if UNITY_EDITOR
        const string PreviewName = "Keeper preview";
        void OnEnable()
        {
            // A keeper that a builder has only just made stands alone and is not yet filled in.
            if (Application.isPlaying || !transform.parent) return;
            Preview();
        }
        void OnDisable()
        {
            if (!Application.isPlaying) Unpreview();
        }
        void Unpreview()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
                if (transform.GetChild(i).name == PreviewName) DestroyImmediate(transform.GetChild(i).gameObject);
        }
        void Preview()
        {
            if (!this || Application.isPlaying || UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode || !isActiveAndEnabled) return;
            if (UnityEditor.EditorUtility.IsPersistent(this)) return;
            Unpreview();
            var body = Dress();
            if (!body) return;
            body.name = PreviewName;
            foreach (var thing in new[] { toolR, toolL })
                if (thing) { thing.name = PreviewName; thing.gameObject.hideFlags = HideFlags.DontSave; }
            foreach (var part in body.GetComponentsInChildren<Transform>(true)) part.gameObject.hideFlags = HideFlags.DontSave;
        }
#endif

        void Start()
        {
            if (!Application.isPlaying) return;
            homeTurn = facing = transform.localEulerAngles.y;
            if (craft != Craft.None)
            {
                // The keeper is set down in the scene where it works; the counter is told apart.
                workSpot = transform.localPosition; workTurn = transform.localEulerAngles.y; homeTurn = serveTurn;
                path = detour ? new[] { serveSpot, via, workSpot } : new[] { serveSpot, workSpot };
                for (int i = 1; i < path.Length; i++) total += Vector3.Distance(path[i - 1], path[i]);
                // The day starts at the work.
                walked = total; facing = workTurn; working = 1;
            }
            Dress();
        }

        // The figure itself, in its colours, with what it wears and holds.
        GameObject Dress()
        {
            var body = TrailArt.Create("Adventurer", transform);
            if (!body) return null;
            body.transform.localScale = new Vector3(build, stature, build);
            var block = new MaterialPropertyBlock();
            foreach (var r in body.GetComponentsInChildren<Renderer>(true))
            {
                r.GetPropertyBlock(block);
                block.SetColor(Tint, tint);
                r.SetPropertyBlock(block);
            }
            foreach (var bone in body.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name == "Head") head = bone;
                else if (bone.name == "Neck") neck = bone;
                else if (bone.name == "UpperArm.R") upperArm = bone;
                else if (bone.name == "Forearm.R") forearm = bone;
                else if (bone.name == "Thigh.L") thighL = bone;
                else if (bone.name == "Thigh.R") thighR = bone;
                else if (bone.name == "Pelvis") { pelvis = bone; pelvisRest = bone.localPosition; if (skirt) Wear("Skirt", bone, skirt, garbMaterials, bone.position, transform.rotation, body.transform.localScale); }
                else if (bone.name == "Spine") spine = bone;
                else if (bone.name == "Chest") { chest = bone; if (bib) Wear("Bib", bone, bib, garbMaterials, bone.position, transform.rotation, body.transform.localScale); }
                else if (bone.name == "UpperArm.L") upperArmL = bone;
                else if (bone.name == "Forearm.L") forearmL = bone;
                else if (bone.name == "Shin.L") shinL = bone;
                else if (bone.name == "Shin.R") shinR = bone;
                else if (bone.name == "Foot.L") footL = bone;
                else if (bone.name == "Foot.R") footR = bone;
                else if (bone.name == "Hand.L") { handL = bone; if (grip) toolL = Wear("Grip", bone, grip, gripMaterials, bone.position, transform.rotation); }
                else if (bone.name == "Hand.R") { handR = bone; if (tool) toolR = Wear("Tool", bone, tool, toolMaterials, bone.position + transform.rotation * toolOffset, transform.rotation * Quaternion.Euler(toolTurn)); }
            }
            if (thighL && shinL && footL) leg = Vector3.Distance(thighL.position, shinL.position) + Vector3.Distance(shinL.position, footL.position);
            if (head && hat) Wear("Hat", head, hat, hatMaterials, head.position + transform.up * (hatLift * stature), transform.rotation);
            if (toolR) Held(toolR, handR, out turnR, out offR);
            if (toolL) Held(toolL, handL, out turnL, out offL);
            return body;
        }

        void Held(Transform thing, Transform hand, out Quaternion turn, out Vector3 off)
        {
            thing.SetParent(transform, true);
            thing.localScale = Vector3.one;
            turn = Quaternion.Inverse(hand.rotation) * thing.rotation;
            off = Quaternion.Inverse(hand.rotation) * (thing.position - hand.position);
        }
        void Carry()
        {
            if (toolR && handR) toolR.SetPositionAndRotation(handR.position + handR.rotation * offR, handR.rotation * turnR);
            if (toolL && handL) toolL.SetPositionAndRotation(handL.position + handL.rotation * offL, handL.rotation * turnL);
        }

        static Transform Wear(string name, Transform bone, Mesh mesh, Material[] materials, Vector3 at, Quaternion facing, Vector3? size = null)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = materials;
            go.transform.SetPositionAndRotation(at, facing);
            if (size.HasValue) go.transform.localScale = size.Value;
            go.transform.SetParent(bone, true);
            return go.transform;
        }

        // An arm bent so that what the hand holds lies exactly where it is wanted: the hand is put where
        // the held thing's grip must be and turned so the thing points as asked. The elbow goes towards the pole.
        static void Reach(Transform upper, Transform fore, Transform hand, Quaternion turn, Vector3 off, Vector3 grip, Quaternion pointing, Vector3 pole, float weight)
        {
            Quaternion upper0 = upper.rotation, fore0 = fore.rotation, hand0 = hand.rotation;
            // The held thing's own origin may sit a little off the wrist.
            Quaternion wrist = pointing * Quaternion.Inverse(turn);
            Vector3 goal = grip - wrist * off;
            float a = Vector3.Distance(upper.position, fore.position), b = Vector3.Distance(fore.position, hand.position);
            Vector3 to = goal - upper.position;
            float far = Mathf.Clamp(to.magnitude, Mathf.Abs(a - b) + .01f, a + b - .005f);
            Vector3 along = to.normalized;
            float cos = Mathf.Clamp((a * a + far * far - b * b) / (2 * a * far), -1, 1);
            Vector3 side = (pole - along * Vector3.Dot(pole, along)).normalized;
            Vector3 elbow = upper.position + along * (a * cos) + side * (a * Mathf.Sqrt(1 - cos * cos));
            upper.rotation = Quaternion.FromToRotation(fore.position - upper.position, elbow - upper.position) * upper.rotation;
            fore.rotation = Quaternion.FromToRotation(hand.position - fore.position, upper.position + along * far - fore.position) * fore.rotation;
            hand.rotation = wrist;
            if (weight >= 1) return;
            // Each bone is eased in the frame of the one above it.
            Quaternion upper1 = upper.rotation, fore1 = fore.rotation, hand1 = hand.rotation;
            upper.rotation = Quaternion.Slerp(upper0, upper1, weight);
            fore.rotation = Quaternion.Slerp(fore0, fore1, weight);
            hand.rotation = Quaternion.Slerp(hand0, hand1, weight);
        }

        // How far a hand's goal lies beyond the reach of its arm, as the way the shoulder must move to close on it.
        static Vector3 Short(Transform upper, Transform fore, Transform hand, Vector3 goal)
        {
            float arm = Vector3.Distance(upper.position, fore.position) + Vector3.Distance(fore.position, hand.position) - .012f;
            Vector3 to = goal - upper.position;
            return to.magnitude > arm ? to.normalized * (to.magnitude - arm) : Vector3.zero;
        }

        // Hammer and tongs brought to the anvil itself, wherever the smith's shoulders are just then.
        void Forge(float raise, float jolt, float w)
        {
            Vector3 up = Vector3.up, face = anvil.position;
            // The hot end of the bar rests on the face, the tongs sloping down to it from the smith's left
            // hand, held out to the side of the apron; it is turned a little between blows.
            // A customer's piece is held across the anvil instead, nearly level, the tongs gripping it
            // beside the face and the part that is beaten lying on it; it is rolled a little between blows.
            bool work = piece;
            Vector3 fromLeft = face - upperArmL.position; fromLeft.y = 0; fromLeft = Quaternion.AngleAxis(work ? -6 : 22, up) * fromLeft.normalized;
            Vector3 lie = Quaternion.AngleAxis(work ? PieceSlope : 24, Vector3.Cross(up, fromLeft)) * fromLeft;
            Vector3 barMiddle = work ? face + up * (PieceHalf + .003f) + Vector3.Cross(up, -lie).normalized * PieceAside + lie * (raise * .012f)
                : face + up * (BarHalf + .004f) + lie * (raise * .02f);
            Quaternion barTurn = Quaternion.LookRotation(Vector3.Cross(up, -lie), -lie) *
                (work ? Quaternion.AngleAxis(Mathf.Sin(beat * 2.5f) * 7f * raise, Vector3.forward) : Quaternion.AngleAxis(Mathf.Sin(beat * 2.5f) * 14f * raise, Vector3.up));
            float thick = work ? PieceHalf : BarHalf, reach = work ? JawReach : BarReach;

            // The hammer swings in the upright plane through the right shoulder and the work. Down, its
            // haft lies almost level and the lower face of the head is flat on the bar.
            Vector3 ahead = face - upperArm.position; ahead.y = 0; ahead.Normalize();
            float tilt = Mathf.Lerp(-10, 112, raise) * Mathf.Deg2Rad;
            Vector3 haft = ahead * Mathf.Cos(tilt) + up * Mathf.Sin(tilt), under = ahead * Mathf.Sin(tilt) - up * Mathf.Cos(tilt);
            Vector3 struckAt = face + up * (thick * 2 - jolt * .004f);
            Vector3 low = struckAt - under * HeadHalf - haft * HaftReach;
            Vector3 high = upperArm.position + up * .2f + ahead * .2f;
            // Out and over rather than straight up, so the head comes down from above the work.
            Vector3 grip = Vector3.Lerp(low, high, raise) + ahead * (Mathf.Sin(raise * Mathf.PI) * .08f);
            // Where an arm would fall short, the smith bends that much closer to the work.
            Vector3 hold = barMiddle - lie * reach;
            if (pelvis)
                for (int pass = 0; pass < 2; pass++)
                {
                    pelvis.position += Short(upperArmL, forearmL, handL, hold) * w;
                    pelvis.position += Short(upperArm, forearm, handR, grip) * w;
                }
            Reach(upperArmL, forearmL, handL, turnL, offL, hold, barTurn, transform.rotation * new Vector3(-.7f, -.5f, -.4f), w);
            Reach(upperArm, forearm, handR, turnR, offR, grip, Quaternion.LookRotation(-under, -haft), transform.rotation * new Vector3(.7f, -.6f, -.3f), w);
        }

        Vector3 Along(float d, out Vector3 way)
        {
            for (int i = 1; i < path.Length; i++)
            {
                float leg = Vector3.Distance(path[i - 1], path[i]);
                if (d <= leg || i == path.Length - 1)
                {
                    way = (path[i] - path[i - 1]).normalized;
                    return Vector3.Lerp(path[i - 1], path[i], leg > 0 ? Mathf.Clamp01(d / leg) : 1);
                }
                d -= leg;
            }
            way = Vector3.forward; return path[0];
        }

        // Between the counter and the work, as the customer comes and goes.
        void Walk(Camera eye)
        {
            float dt = Time.deltaTime;
            if (eye)
            {
                Vector3 gap = eye.transform.position - Front; gap.y = 0;
                serving = gap.sqrMagnitude < (serving ? (attend + 1.4f) * (attend + 1.4f) : attend * attend);
            }
            // A customer's work comes before the customer: to the anvil with it, and back to the counter.
            bool errand = job != Job.None;
            bool toWork = errand ? job == Job.Carry || job == Job.Beat : !serving;
            float goal = toWork ? total : 0;
            bool moving = !Mathf.Approximately(walked, goal);
            if (job == Job.Carry && !moving) job = Job.Beat;
            // The tool is lifted clear before the keeper steps away from the work.
            working = Mathf.MoveTowards(working, !moving && toWork && job != Job.Carry && Mathf.Abs(Mathf.DeltaAngle(facing, workTurn)) < 4 ? 1 : 0, dt * 3f);
            if (job == Job.Return && !moving && working <= 0 && Mathf.Abs(Mathf.DeltaAngle(facing, homeTurn)) < 4) job = Job.Give;
            float want;
            if (moving && working <= 0)
            {
                float before = walked;
                // With work in hand the smith does not dawdle.
                walked = Mathf.MoveTowards(walked, goal, dt * (errand ? 2.4f : 1.5f));
                transform.localPosition = Along(walked, out Vector3 way);
                if (walked < before) way = -way;
                want = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
                stride += dt * (errand ? 12f : 9f);
            }
            else
            {
                want = toWork ? workTurn : homeTurn;
                stride = 0;
            }
            facing = Mathf.MoveTowardsAngle(facing, want, dt * 300f);
            transform.localRotation = Quaternion.Euler(0, facing, 0);
        }

        static void Point(Transform bone, Vector3 along, float weight)
        {
            bone.rotation = Quaternion.Slerp(bone.rotation, Quaternion.FromToRotation(bone.up, along) * bone.rotation, weight);
        }

        // Knees bent by an angle with the feet left flat, and the hips lowered to match.
        void Crouch(float angle)
        {
            if (!pelvis || !shinL || !shinR || !footL || !footR) return;
            Vector3 right = transform.right;
            pelvis.localPosition = pelvisRest;
            pelvis.position -= transform.up * (leg * (1 - Mathf.Cos(angle * Mathf.Deg2Rad)));
            foreach (var thigh in new[] { thighL, thighR }) thigh.rotation = Quaternion.AngleAxis(-angle, right) * thigh.rotation;
            foreach (var shin in new[] { shinL, shinR }) shin.rotation = Quaternion.AngleAxis(angle * 2, right) * shin.rotation;
            foreach (var foot in new[] { footL, footR }) foot.rotation = Quaternion.AngleAxis(-angle, right) * foot.rotation;
        }

        // The back bent forward and the shoulders turned, before the arms are aimed.
        void Lean(float forward, float twist, float nod)
        {
            if (spine) spine.rotation = Quaternion.AngleAxis(forward * .6f, transform.right) * spine.rotation;
            if (chest) chest.rotation = Quaternion.AngleAxis(twist, transform.up) * Quaternion.AngleAxis(forward * .4f, transform.right) * chest.rotation;
            if (head) head.rotation = Quaternion.AngleAxis(nod, transform.right) * head.rotation;
        }

        // The whole body at work, laid over the idle pose.
        void Work()
        {
            if (pelvis) pelvis.localPosition = pelvisRest;
            if (working <= 0 || !upperArm || !forearm) { beat = 0; struck = false; return; }
            Quaternion body = transform.rotation;
            float w = Mathf.SmoothStep(0, 1, working);
            beat += Time.deltaTime;
            if (craft == Craft.Hammer)
            {
                // Up slowly, down fast, and a breath on the iron before the next blow. A customer's piece is
                // beaten quicker, and after the last blow the hammer rests on it until it is lifted away.
                bool beating = job == Job.Beat;
                float period = beating ? .92f : 1.25f;
                float p = beat % period / period;
                if (blows > 0 && blow >= blows && (beating || job == Job.Return)) p = Mathf.Min(.999f, .75f + (Time.time - lastBlow) / period);
                float raise = p < .62f ? Mathf.SmoothStep(0, 1, p / .62f) : p < .75f ? 1 - (p - .62f) / .13f : 0;
                raise = raise * raise * (3 - 2 * raise);
                // The blow comes from the legs and the back: up on straight legs with the shoulders
                // wound back, down into the knees with the weight behind the hammer, and a jolt as it lands.
                float jolt = p >= .75f && p < .9f ? Mathf.Sin((p - .75f) / .15f * Mathf.PI) : 0;
                Crouch(w * (Mathf.Lerp(18, 3, raise) + jolt * 3));
                Lean(w * (Mathf.Lerp(19, -7, raise) + jolt * 3), w * Mathf.Lerp(-9, 16, raise), w * Mathf.Lerp(16, -4, raise));
                // With an anvil to work at, both hands are brought exactly to it.
                bool exact = anvil && handR && handL && toolR && toolL && upperArmL && forearmL;
                if (exact) Forge(raise, jolt, w);
                // The other hand holds the work on the anvil with the tongs, turning it between blows.
                if (!exact && upperArmL && forearmL)
                {
                    float shift = Mathf.Sin(beat * 2.5f) * .05f;
                    Point(upperArmL, body * new Vector3(-.05f, -.85f, .5f).normalized, w);
                    Point(forearmL, body * new Vector3(.3f + shift, -.5f - jolt * .05f, .8f).normalized, w);
                }
                if (!exact)
                {
                    Point(upperArm, body * Vector3.Lerp(new Vector3(.15f, -.9f, .42f), new Vector3(.25f, -.2f, .85f), raise).normalized, w);
                    Point(forearm, body * Vector3.Lerp(new Vector3(0, -.68f, .73f), new Vector3(.05f, .9f, .35f), raise).normalized, w);
                }
                if (p >= .75f && !struck && working >= 1)
                {
                    struck = true;
                    if (beating && blow < blows)
                    {
                        blow++; lastBlow = Time.time;
                        if (strike) strike.Emit(blow == blows ? 70 : 26);
                        if (Struck != null) Struck(blow, blows, anvil ? anvil.position + Vector3.up * (PieceHalf * 2) : transform.position);
                    }
                    else if (!beating && strike) strike.Emit(14);
                }
                else if (p < .5f) struck = false;
                // The last blow is left to ring before the piece is taken up.
                if (beating && blow >= blows && Time.time - lastBlow > .55f) job = Job.Return;
            }
            else
            {
                float a = beat * 2.6f;
                // Bent over the pot, swaying round with the ladle, the other hand out over the brew
                // and now and then dropping something in.
                Crouch(w * (5 + Mathf.Sin(a) * 2));
                Lean(w * (15 + Mathf.Sin(a) * 4), w * Mathf.Cos(a) * 9, w * 14);
                if (upperArmL && forearmL)
                {
                    float pinch = Mathf.Clamp01(Mathf.Sin(beat * .9f) * 3 - 2);
                    Point(upperArmL, body * Vector3.Lerp(new Vector3(-.35f, -.9f, .15f), new Vector3(-.1f, -.6f, .7f), pinch).normalized, w);
                    Point(forearmL, body * Vector3.Lerp(new Vector3(.1f, -.55f, .6f), new Vector3(.25f, .1f, .9f), pinch).normalized, w);
                }
                Point(upperArm, body * new Vector3(.15f, -.85f, .5f).normalized, w);
                Point(forearm, body * new Vector3(.26f * Mathf.Cos(a), -.62f, .72f + .26f * Mathf.Sin(a)).normalized, w);
            }
        }

        // After the idle pose is written: the walk, the work, and the head that follows a customer
        // who is close and in front.
        void LateUpdate()
        {
            if (!Application.isPlaying) return;
            var eye = Camera.main;
            if (path != null)
            {
                Walk(eye);
                if (stride > 0 && thighL && thighR)
                {
                    float swing = Mathf.Sin(stride) * 24f;
                    thighL.rotation = Quaternion.AngleAxis(swing, transform.right) * thighL.rotation;
                    thighR.rotation = Quaternion.AngleAxis(-swing, transform.right) * thighR.rotation;
                    // Arms swing against the legs.
                    if (upperArm) upperArm.rotation = Quaternion.AngleAxis(swing * .7f, transform.right) * upperArm.rotation;
                    if (upperArmL) upperArmL.rotation = Quaternion.AngleAxis(-swing * .7f, transform.right) * upperArmL.rotation;
                    if (chest) chest.rotation = Quaternion.AngleAxis(Mathf.Sin(stride) * 5f, transform.up) * chest.rotation;
                }
                Work();
                // The arm is let down again by itself once the piece has been taken.
                if ((job != Job.None || carrying > 0) && upperArmL && forearmL && handL && toolL) Bear();
            }
            Carry();
            if (piece && toolL)
            {
                Jaws(out Vector3 at, out Quaternion lying);
                piece.SetPositionAndRotation(at, lying);
            }
            if (!head) return;
            float wantYaw = 0, wantPitch = 0;
            if (eye)
            {
                Vector3 to = eye.transform.position - head.position;
                Vector3 flat = Vector3.ProjectOnPlane(to, transform.up);
                if (flat.sqrMagnitude < notice * notice && flat.sqrMagnitude > .04f)
                {
                    float side = Vector3.SignedAngle(transform.forward, flat, transform.up);
                    if (Mathf.Abs(side) < 110)
                    {
                        wantYaw = Mathf.Clamp(side, -turn, turn);
                        wantPitch = Mathf.Clamp(-Mathf.Atan2(Vector3.Dot(to, transform.up), flat.magnitude) * Mathf.Rad2Deg, -22, 22);
                    }
                }
            }
            float ease = 1 - Mathf.Exp(-Time.unscaledDeltaTime * 5f);
            yaw = Mathf.Lerp(yaw, wantYaw, ease); pitch = Mathf.Lerp(pitch, wantPitch, ease);
            if (Mathf.Abs(yaw) < .05f && Mathf.Abs(pitch) < .05f) return;
            var look = Quaternion.AngleAxis(yaw, transform.up) * Quaternion.AngleAxis(pitch, transform.right);
            if (neck)
            {
                var part = Quaternion.Slerp(Quaternion.identity, look, .35f);
                neck.rotation = part * neck.rotation;
                head.rotation = Quaternion.Slerp(Quaternion.identity, look, .65f) * head.rotation;
            }
            else head.rotation = look * head.rotation;
        }
    }
}
