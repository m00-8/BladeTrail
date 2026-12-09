using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeTrail.Foes
{
    // The succubus: a modelled demoness in a torn crimson gown, with great rune-written wings, horns, clawed
    // gauntlets and a bladed tail (Assets/Foes/Art/SuccubusModel, made with Meshy). The model arrives as one
    // fused surface with no skeleton, so this file gives it one: the joints are placed by hand below, and
    // every vertex takes its weights from where it lies on the surface. Wings, arms and tail are found by
    // growing over the surface from their tips; the cloth that hangs from the arms is whatever lies nearer
    // to an arm than to the middle of the body, measured along the surface; the legs are what lies about
    // their bones, with the cloth near them following; the rest is body, head, hair and skirt by height
    // and bearing. FoeBody moves the bones.
    public static partial class FoeBuilder
    {
        [MenuItem("Tools/Blade Trail/Rebuild Succubus")]
        public static void RebuildSuccubus()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("Blade Trail: leave play mode before rebuilding the succubus."); return; }
            try { BuildSuccubus(); }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.SaveAssets();
            Debug.Log("Blade Trail: succubus rigged.");
        }

        const string Model = Art + "SuccubusModel/";
        // Model units are the ones the mesh arrives in: centred on its box, about 1.67 tall, facing +z.
        // In the game she is this many times that, with her feet on the ground under her own axis.
        // FoeBody keeps her size, since the way she moves is measured against it.
        const float SuccubusScale = FoeBody.Size, AxisZ = .22f;
        const int Skirts = 8, TailBones = 6;
        const float ArmRadius = .07f, Softening = .6f;
        const int Softenings = 3;
        // Shoulder, elbow, wrist and fingertips of the right arm; the left is its mirror.
        static readonly Vector3[] ArmPath = { V(.17f, .47f, .2f), V(.245f, .24f, .2f), V(.32f, .06f, .25f), V(.385f, -.09f, .28f) };
        // The tail from its root at the back of the gown to the point of its blade.
        static readonly Vector3[] TailPath = { V(.02f, .07f, .11f), V(-.1f, 0, .06f), V(-.25f, -.07f, .04f), V(-.37f, -.2f, .08f), V(-.44f, -.33f, .16f), V(-.47f, -.45f, .2f), V(-.36f, -.635f, .25f) };
        // Root, wrist and a joint out along the leading finger of the right wing.
        static readonly Vector3[] WingPath = { V(.13f, .42f, .1f), V(.42f, .76f, -.02f), V(.72f, .5f, -.08f) };
        // Hip, knee, ankle and toes. The left leg is bare in the slit of the gown; the right is only a shape
        // under the cloth, which follows it as cloth over a leg would.
        static readonly Vector3[][] LegPaths =
        {
            new[] { V(-.11f, .1f, .33f), V(-.057f, -.3f, .36f), V(-.01f, -.66f, .335f), V(0, -.8f, .41f) },
            new[] { V(.11f, .1f, .3f), V(.1f, -.3f, .31f), V(.09f, -.66f, .29f), V(.09f, -.8f, .36f) },
        };
        // What glows, and how brightly at rest (FoeBody pulses it).
        static readonly Color SuccubusGlow = new Color(1.5f, 1.5f, 1.5f);

        struct Joint { public string name; public int parent; public Vector3 at; }

        static float Ease(float a, float b, float v) { float t = Mathf.Clamp01((v - a) / (b - a)); return t * t * (3 - 2 * t); }

        // ---------------------------------------------------------------- the surface as a graph

        // The model's surface with vertices at the same place joined, to measure along.
        sealed class Surface
        {
            public Vector3[] at; public int[] weld, piece; public int[][] next; public bool[] main;
            public int Count => at.Length;
        }

        static Surface Join(Vector3[] vertices, int[] triangles)
        {
            var index = new Dictionary<Vector3Int, int>(); var at = new List<Vector3>(); var weld = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = vertices[i];
                var key = new Vector3Int(Mathf.RoundToInt(p.x * 20000), Mathf.RoundToInt(p.y * 20000), Mathf.RoundToInt(p.z * 20000));
                if (!index.TryGetValue(key, out int j)) { j = at.Count; index[key] = j; at.Add(p); }
                weld[i] = j;
            }
            var sets = new HashSet<int>[at.Count];
            for (int i = 0; i < sets.Length; i++) sets[i] = new HashSet<int>();
            for (int t = 0; t < triangles.Length; t += 3)
            {
                int a = weld[triangles[t]], b = weld[triangles[t + 1]], c = weld[triangles[t + 2]];
                sets[a].Add(b); sets[a].Add(c); sets[b].Add(a); sets[b].Add(c); sets[c].Add(a); sets[c].Add(b);
            }
            var s = new Surface { at = at.ToArray(), weld = weld, next = new int[at.Count][], main = new bool[at.Count] };
            for (int i = 0; i < sets.Length; i++) { s.next[i] = new int[sets[i].Count]; sets[i].CopyTo(s.next[i]); }
            // The body is the largest connected piece; loose strands of hair are tiny pieces of their own.
            var piece = new int[s.Count]; for (int i = 0; i < piece.Length; i++) piece[i] = -1;
            int pieces = 0, largest = 0, most = 0; var stack = new Stack<int>();
            for (int i = 0; i < s.Count; i++)
            {
                if (piece[i] >= 0) continue;
                int size = 0; piece[i] = pieces; stack.Push(i);
                while (stack.Count > 0) { int a = stack.Pop(); size++; foreach (int b in s.next[a]) if (piece[b] < 0) { piece[b] = pieces; stack.Push(b); } }
                if (size > most) { most = size; largest = pieces; }
                pieces++;
            }
            for (int i = 0; i < s.Count; i++) s.main[i] = piece[i] == largest;
            s.piece = piece;
            return s;
        }

        // Distance along the surface from the seeds, through vertices that pass `open`. Infinity where it cannot reach.
        static float[] Grow(Surface s, List<int> seeds, Func<int, bool> open)
        {
            var d = new float[s.Count]; for (int i = 0; i < d.Length; i++) d[i] = float.PositiveInfinity;
            var heap = new SortedSet<(float, int)>();
            foreach (int seed in seeds) { d[seed] = 0; heap.Add((0, seed)); }
            while (heap.Count > 0)
            {
                var top = heap.Min; heap.Remove(top);
                int i = top.Item2; if (top.Item1 > d[i]) continue;
                foreach (int j in s.next[i])
                {
                    if (open != null && !open(j)) continue;
                    float reach = top.Item1 + Vector3.Distance(s.at[i], s.at[j]);
                    if (reach < d[j]) { d[j] = reach; heap.Add((reach, j)); }
                }
            }
            return d;
        }

        // For every vertex a growth reached, the seed it was reached from.
        static int[] Sources(Surface s, List<int> seeds, float[] d)
        {
            var from = new int[s.Count]; for (int i = 0; i < from.Length; i++) from[i] = -1;
            foreach (int seed in seeds) from[seed] = seed;
            var order = new List<int>(); for (int i = 0; i < s.Count; i++) if (!float.IsPositiveInfinity(d[i])) order.Add(i);
            order.Sort((a, b) => d[a].CompareTo(d[b]));
            foreach (int i in order)
            {
                if (from[i] >= 0) continue;
                int best = -1; float nearest = float.PositiveInfinity;
                foreach (int j in s.next[i]) if (from[j] >= 0 && d[j] < d[i] && d[j] < nearest) { nearest = d[j]; best = j; }
                from[i] = best >= 0 ? from[best] : -1;
            }
            return from;
        }

        // The vertex of the body that passes `test` and scores highest.
        static int Pick(Surface s, Func<Vector3, bool> test, Func<Vector3, float> score)
        {
            int best = -1; float top = float.NegativeInfinity;
            for (int i = 0; i < s.Count; i++)
            {
                if (!s.main[i] || !test(s.at[i])) continue;
                float v = score(s.at[i]);
                if (v > top) { top = v; best = i; }
            }
            if (best < 0) throw new InvalidOperationException("The succubus model has changed: a part of it was not found where it used to be.");
            return best;
        }

        // Distance from p to a path, and how far along the path (0 to 1 by length) the nearest point is.
        static float PathDistance(Vector3 p, Vector3[] path, out float along)
        {
            float total = 0; for (int k = 0; k + 1 < path.Length; k++) total += Vector3.Distance(path[k], path[k + 1]);
            float best = float.PositiveInfinity, run = 0; along = 0;
            for (int k = 0; k + 1 < path.Length; k++)
            {
                Vector3 ab = path[k + 1] - path[k]; float length = ab.magnitude;
                float t = Mathf.Clamp01(Vector3.Dot(p - path[k], ab) / (length * length));
                float d = Vector3.Distance(p, path[k] + ab * t);
                if (d < best) { best = d; along = (run + t * length) / total; }
                run += length;
            }
            return best;
        }

        static Vector3[] Mirror(Vector3[] path, int side)
        {
            var m = new Vector3[path.Length];
            for (int k = 0; k < m.Length; k++) m[k] = V(path[k].x * side, path[k].y, path[k].z);
            return m;
        }

        // ---------------------------------------------------------------- skeleton and weights

        const int Body = 0, WingLeft = 1, WingRight = 2, ArmLeft = 3, ArmRight = 4, TailPart = 5, DrapeLeft = 6, DrapeRight = 7;

        // Places the joints and weighs every vertex of the model (in model units) to at most four of them.
        static BoneWeight[] Rig(Vector3[] vertices, int[] triangles, out List<Joint> joints)
        {
            var s = Join(vertices, triangles);
            var bones = new List<Joint>();
            int Bone(string name, string parent, Vector3 at)
            {
                bones.Add(new Joint { name = name, parent = parent == null ? -1 : bones.FindIndex(b => b.name == parent), at = at });
                return bones.Count - 1;
            }
            int hips = Bone("Hips", null, V(0, .12f, AxisZ)), chest = Bone("Chest", "Hips", V(0, .2f, AxisZ));
            int head = Bone("Head", "Chest", V(0, .53f, AxisZ)), hair = Bone("Hair", "Chest", V(0, .5f, .15f));
            // Per side (0 left, 1 right): upper arm, forearm, hand, hanging cloth, and the wing in three.
            var arm = new int[2]; var fore = new int[2]; var hand = new int[2]; var drape = new int[2]; var wing = new int[2, 3];
            for (int k = 0; k < 2; k++)
            {
                int side = k == 0 ? -1 : 1; string n = k == 0 ? "L" : "R";
                var a = Mirror(ArmPath, side); var w = Mirror(WingPath, side);
                arm[k] = Bone("Arm" + n, "Chest", a[0]); fore[k] = Bone("Fore" + n, "Arm" + n, a[1]); hand[k] = Bone("Hand" + n, "Fore" + n, a[2]);
                drape[k] = Bone("Drape" + n, "Arm" + n, a[1]);
                wing[k, 0] = Bone("Wing" + n, "Chest", w[0]); wing[k, 1] = Bone("Wing" + n + "2", "Wing" + n, w[1]); wing[k, 2] = Bone("Wing" + n + "3", "Wing" + n + "2", w[2]);
            }
            var tail = new int[TailBones];
            for (int k = 0; k < TailBones; k++) tail[k] = Bone(k == 0 ? "Tail" : "Tail" + (k + 1), k == 0 ? "Hips" : k == 1 ? "Tail" : "Tail" + k, TailPath[k]);
            var skirt = new int[Skirts];
            for (int k = 0; k < Skirts; k++) skirt[k] = Bone("Skirt" + k, "Hips", V(0, .1f, AxisZ));
            // Legs, and how far down each the knee and the ankle sit.
            var thigh = new int[2]; var shin = new int[2]; var foot = new int[2]; var knee = new float[2]; var ankle = new float[2];
            for (int k = 0; k < 2; k++)
            {
                string n = k == 0 ? "L" : "R"; var l = LegPaths[k];
                thigh[k] = Bone("Thigh" + n, "Hips", l[0]); shin[k] = Bone("Shin" + n, "Thigh" + n, l[1]); foot[k] = Bone("Foot" + n, "Shin" + n, l[2]);
                float upper = Vector3.Distance(l[0], l[1]), lower = Vector3.Distance(l[1], l[2]), whole = upper + lower + Vector3.Distance(l[2], l[3]);
                knee[k] = upper / whole; ankle[k] = (upper + lower) / whole;
            }
            // How much of a point a leg carries: all of what lies within the leg, less with distance out into
            // the cloth, and nothing at the hip itself. The hidden leg takes the cloth over it, but not the hem.
            float LegShare(Vector3 p, int k, out float along)
            {
                float away = PathDistance(p, LegPaths[k], out along), top = Ease(0, .14f, along);
                if (k == 0) { float within = along < ankle[k] ? .078f - .03f * along / ankle[k] : .07f; return Ease(within + .1f, within, away) * top; }
                return Ease(.2f, .05f, away) * top * Ease(-.8f, -.62f, p.y) * .85f;
            }

            // Which part each vertex belongs to.
            var part = new int[s.Count]; var armAlong = new float[s.Count]; var tailAlong = new float[s.Count];
            for (int k = 0; k < 2; k++)
            {
                int side = k == 0 ? -1 : 1;
                // A wing is everything reached from its tip without coming in to the back.
                int tip = Pick(s, p => p.x * side > .8f, p => p.x * side);
                var d = Grow(s, new List<int> { tip }, i => s.at[i].x * side > .13f && s.at[i].z < .135f);
                for (int i = 0; i < s.Count; i++) if (!float.IsPositiveInfinity(d[i])) part[i] = k == 0 ? WingLeft : WingRight;
            }
            for (int k = 0; k < 2; k++)
            {
                // An arm is what lies within a sleeve's width of its bones, reached from the hand.
                var path = Mirror(ArmPath, k == 0 ? -1 : 1);
                int seed = Pick(s, p => PathDistance(p, path, out _) < .03f && p.y < .05f, p => -PathDistance(p, path, out _));
                var d = Grow(s, new List<int> { seed }, i => part[i] == Body && PathDistance(s.at[i], path, out float t) < ArmRadius && t > .04f);
                for (int i = 0; i < s.Count; i++) if (!float.IsPositiveInfinity(d[i])) { part[i] = k == 0 ? ArmLeft : ArmRight; PathDistance(s.at[i], path, out armAlong[i]); }
            }
            {
                // The tail likewise, wider at the blade.
                int seed = Pick(s, p => PathDistance(p, TailPath, out _) < .03f && p.y < -.4f, p => -PathDistance(p, TailPath, out _));
                var d = Grow(s, new List<int> { seed }, i => { if (part[i] != Body) return false; float away = PathDistance(s.at[i], TailPath, out float t); return away < (t > .7f ? .13f : .06f) && t > .02f; });
                for (int i = 0; i < s.Count; i++) if (!float.IsPositiveInfinity(d[i])) { part[i] = TailPart; PathDistance(s.at[i], TailPath, out tailAlong[i]); }
            }
            // Cloth that hangs from an arm: nearer to the arm, over the surface, than to the middle of the body.
            var armSeeds = new List<int>(); var middle = new List<int>();
            for (int i = 0; i < s.Count; i++)
            {
                if (!s.main[i]) continue;
                if (part[i] == ArmLeft || part[i] == ArmRight) armSeeds.Add(i);
                else if (part[i] == Body && Mathf.Abs(s.at[i].x) < .08f) middle.Add(i);
            }
            Func<int, bool> through = i => part[i] == Body || part[i] == ArmLeft || part[i] == ArmRight;
            var toArm = Grow(s, armSeeds, through); var toMiddle = Grow(s, middle, through);
            var hungFrom = Sources(s, armSeeds, toArm);
            var drapeFrom = new int[s.Count];
            for (int i = 0; i < s.Count; i++)
            {
                drapeFrom[i] = -1;
                if (part[i] != Body || !s.main[i] || !(toArm[i] < toMiddle[i]) || !(toArm[i] < .8f) || !(s.at[i].y < .44f) || hungFrom[i] < 0) continue;
                drapeFrom[i] = hungFrom[i];
            }
            for (int i = 0; i < s.Count; i++) if (drapeFrom[i] >= 0) part[i] = part[drapeFrom[i]] == ArmLeft ? DrapeLeft : DrapeRight;

            // Weights.
            var weights = new Dictionary<int, float>[s.Count];
            for (int i = 0; i < weights.Length; i++) weights[i] = new Dictionary<int, float>();
            void Add(int i, int bone, float w) { if (w > 1e-5f) { weights[i].TryGetValue(bone, out float had); weights[i][bone] = had + w; } }
            // Shoulder to fingertips: chest, upper arm, forearm, hand. Elbow and wrist sit at .40 and .73 of the way.
            void Limb(int i, int k, float along, float scale)
            {
                float share = Ease(.02f, .12f, along), lower = Ease(.34f, .46f, along), palm = Ease(.68f, .78f, along);
                Add(i, chest, (1 - share) * scale); Add(i, arm[k], share * (1 - lower) * scale);
                Add(i, fore[k], share * lower * (1 - palm) * scale); Add(i, hand[k], share * lower * palm * scale);
            }
            // Head above the neck; the hair down the back below it; the legs; the skirt, more with every step down,
            // shared between the two skirt bones whose bearings it lies between; hips and chest for the rest.
            void Trunk(int i, float scale)
            {
                Vector3 p = s.at[i];
                float up = Ease(.49f, .57f, p.y);
                float locks = (1 - up) * Ease(.5f, .27f, p.y) * Ease(.2f, .13f, p.z) * Ease(.26f, .2f, Mathf.Abs(p.x)) * Ease(.12f, .2f, p.y) * .85f;
                float hem = Ease(.12f, -.45f, p.y), ribs = Ease(.1f, .26f, p.y);
                Add(i, head, up * scale); Add(i, hair, locks * scale);
                float rest = (1 - up - locks) * scale;
                if (p.y < .2f)
                {
                    float left = LegShare(p, 0, out float alongLeft), right = LegShare(p, 1, out float alongRight);
                    float both = left + right; if (both > 1) { left /= both; right /= both; }
                    for (int k = 0; k < 2; k++)
                    {
                        float share = k == 0 ? left : right, along = k == 0 ? alongLeft : alongRight;
                        if (share <= 0) continue;
                        float below = Ease(knee[k] - .05f, knee[k] + .05f, along), sole = Ease(ankle[k] - .035f, ankle[k] + .035f, along);
                        Add(i, thigh[k], rest * share * (1 - below)); Add(i, shin[k], rest * share * below * (1 - sole)); Add(i, foot[k], rest * share * below * sole);
                    }
                    rest *= 1 - left - right;
                }
                if (hem > 0)
                {
                    float bearing = Mathf.Atan2(p.x, p.z - AxisZ) / (2 * Mathf.PI) * Skirts; int k0 = Mathf.FloorToInt(bearing); float f = bearing - k0;
                    int b0 = ((k0 % Skirts) + Skirts) % Skirts, b1 = (b0 + 1) % Skirts;
                    Add(i, skirt[b0], rest * hem * (1 - f)); Add(i, skirt[b1], rest * hem * f);
                }
                Add(i, hips, rest * (1 - hem) * (1 - ribs)); Add(i, chest, rest * (1 - hem) * ribs);
            }
            // Where along the tail each of its joints sits.
            var jointAt = new float[TailPath.Length];
            {
                float total = 0; for (int k = 0; k + 1 < TailPath.Length; k++) total += Vector3.Distance(TailPath[k], TailPath[k + 1]);
                float run = 0; for (int k = 0; k + 1 < TailPath.Length; k++) { run += Vector3.Distance(TailPath[k], TailPath[k + 1]); jointAt[k + 1] = run / total; }
            }
            for (int i = 0; i < s.Count; i++)
            {
                if (!s.main[i]) continue;
                Vector3 p = s.at[i];
                switch (part[i])
                {
                    case WingLeft: case WingRight:
                    {
                        // Three stretches across the span, hinged where the wing would fold.
                        int k = part[i] == WingLeft ? 0 : 1; float span = Mathf.Abs(p.x);
                        float share = Ease(.13f, .22f, span), far = Ease(.62f, .8f, span), mid = Ease(.34f, .5f, span) * (1 - far);
                        Trunk(i, 1 - share);
                        Add(i, wing[k, 2], share * far); Add(i, wing[k, 1], share * mid); Add(i, wing[k, 0], share * (1 - mid - far));
                        break;
                    }
                    case ArmLeft: case ArmRight: Limb(i, part[i] == ArmLeft ? 0 : 1, armAlong[i], 1); break;
                    case TailPart:
                    {
                        float t = tailAlong[i], share = Ease(.03f, .14f, t);
                        Trunk(i, 1 - share);
                        for (int k = 0; k < TailBones; k++)
                        {
                            float above = k == 0 ? 1 : Ease(jointAt[k] - .04f, jointAt[k] + .04f, t), below = k == TailBones - 1 ? 0 : Ease(jointAt[k + 1] - .04f, jointAt[k + 1] + .04f, t);
                            Add(i, tail[k], share * (above - below));
                        }
                        break;
                    }
                    case DrapeLeft: case DrapeRight:
                    {
                        // Held by the arm where it is sewn on, hanging free a hand's breadth out from there.
                        int k = part[i] == DrapeLeft ? 0 : 1; float free = Ease(.015f, .11f, toArm[i]);
                        Add(i, drape[k], free);
                        Limb(i, k, armAlong[drapeFrom[i]], 1 - free);
                        break;
                    }
                    default: Trunk(i, 1); break;
                }
            }
            // Soften: each vertex shares its weights with its neighbours on the surface, three times over, so
            // that no joint is a hard line and a lock of hair lying on a shoulder is not torn by the arm.
            for (int pass = 0; pass < Softenings; pass++)
            {
                var softer = new Dictionary<int, float>[s.Count];
                for (int i = 0; i < s.Count; i++)
                {
                    if (!s.main[i]) continue;
                    var mixed = softer[i] = new Dictionary<int, float>();
                    foreach (var e in weights[i]) { mixed.TryGetValue(e.Key, out float had); mixed[e.Key] = had + e.Value * (1 - Softening); }
                    float each = Softening / s.next[i].Length;
                    foreach (int j in s.next[i]) foreach (var e in weights[j]) { mixed.TryGetValue(e.Key, out float had); mixed[e.Key] = had + e.Value * each; }
                }
                for (int i = 0; i < s.Count; i++) if (s.main[i]) weights[i] = softer[i];
            }
            // A loose strand moves as one piece, with the vertex of the body nearest to any of it.
            var holds = new Dictionary<int, (int vertex, float away)>();
            for (int i = 0; i < s.Count; i++)
            {
                if (s.main[i]) continue;
                int best = -1; float nearest = float.PositiveInfinity;
                for (int j = 0; j < s.Count; j++) { if (!s.main[j]) continue; float d = (s.at[i] - s.at[j]).sqrMagnitude; if (d < nearest) { nearest = d; best = j; } }
                if (!holds.TryGetValue(s.piece[i], out var held) || nearest < held.away) holds[s.piece[i]] = (best, nearest);
            }
            for (int i = 0; i < s.Count; i++) if (!s.main[i]) weights[i] = weights[holds[s.piece[i]].vertex];
            // The four strongest bones of each.
            var packed = new BoneWeight[s.Count];
            for (int i = 0; i < s.Count; i++)
            {
                var list = new List<KeyValuePair<int, float>>(weights[i]);
                list.Sort((a, b) => b.Value.CompareTo(a.Value));
                if (list.Count > 4) list.RemoveRange(4, list.Count - 4);
                float sum = 0; foreach (var e in list) sum += e.Value;
                if (sum <= 0) { list.Clear(); list.Add(new KeyValuePair<int, float>(hips, 1)); sum = 1; }
                var w = new BoneWeight();
                if (list.Count > 0) { w.boneIndex0 = list[0].Key; w.weight0 = list[0].Value / sum; }
                if (list.Count > 1) { w.boneIndex1 = list[1].Key; w.weight1 = list[1].Value / sum; }
                if (list.Count > 2) { w.boneIndex2 = list[2].Key; w.weight2 = list[2].Value / sum; }
                if (list.Count > 3) { w.boneIndex3 = list[3].Key; w.weight3 = list[3].Value / sum; }
                packed[i] = w;
            }
            var result = new BoneWeight[vertices.Length];
            for (int i = 0; i < result.Length; i++) result[i] = packed[s.weld[i]];
            joints = bones;
            return result;
        }

        // ---------------------------------------------------------------- textures

        static Texture2D ReadPicture(string path)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            if (!File.Exists(path) || !t.LoadImage(File.ReadAllBytes(path))) throw new InvalidOperationException("Missing " + path);
            return t;
        }

        static Texture2D SavePicture(Texture2D picture, string path, bool colour)
        {
            File.WriteAllBytes(path, picture.EncodeToPNG());
            Object.DestroyImmediate(picture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.sRGBTexture != colour || importer.anisoLevel != 4 || importer.maxTextureSize != 2048)
            {
                importer.sRGBTexture = colour; importer.anisoLevel = 4; importer.maxTextureSize = 2048;
                importer.alphaSource = TextureImporterAlphaSource.FromInput; importer.alphaIsTransparency = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // The Standard shader wants metal in red and smoothness in alpha of one picture; the model brings
        // metal and roughness apart.
        static Texture2D MetalAndGloss()
        {
            var metal = ReadPicture(Model + "SuccubusMetallic.png"); var rough = ReadPicture(Model + "SuccubusRoughness.png");
            if (metal.width != rough.width || metal.height != rough.height) throw new InvalidOperationException("The succubus's metal and roughness pictures differ in size.");
            var m = metal.GetPixels32(); var r = rough.GetPixels32();
            for (int i = 0; i < m.Length; i++) m[i] = new Color32(m[i].r, m[i].r, m[i].r, (byte)(255 - r[i].r));
            var both = new Texture2D(metal.width, metal.height, TextureFormat.RGBA32, false, true);
            both.SetPixels32(m);
            Object.DestroyImmediate(metal); Object.DestroyImmediate(rough);
            return SavePicture(both, Model + "SuccubusMetalGloss.png", false);
        }

        // What burns: the runes on her wings, her eyes, the gems and the edges of the tail's blade. They are the
        // only bright, saturated reds and oranges in her colours, so they are cut out of those, at half the size.
        static Texture2D GlowMap()
        {
            var colour = ReadPicture(Model + "SuccubusColor.png");
            int w = colour.width / 2, h = colour.height / 2;
            var from = colour.GetPixels32(); var to = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float red = 0, green = 0, blue = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        Color32 c = from[(y * 2 + (k >> 1)) * colour.width + x * 2 + (k & 1)];
                        float r = c.r / 255f, g = c.g / 255f, b = c.b / 255f, most = Mathf.Max(r, Mathf.Max(g, b)), least = Mathf.Min(r, Mathf.Min(g, b));
                        if (r < g || r < b || most <= 0) continue;
                        float hot = Ease(.52f, .85f, r) * Ease(.42f, .68f, (most - least) / most);
                        red += r * hot; green += g * hot; blue += b * hot;
                    }
                    to[y * w + x] = new Color32((byte)Mathf.RoundToInt(red * 63.75f), (byte)Mathf.RoundToInt(green * 63.75f), (byte)Mathf.RoundToInt(blue * 63.75f), 255);
                }
            var glowing = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            glowing.SetPixels32(to);
            Object.DestroyImmediate(colour);
            return SavePicture(glowing, Model + "SuccubusGlow.png", true);
        }

        // ---------------------------------------------------------------- the prefab

        static void BuildSuccubus()
        {
            EditorUtility.DisplayProgressBar("Blade Trail", "Rigging the succubus", .2f);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Model + "SuccubusSource.fbx");
            var filter = source ? source.GetComponentInChildren<MeshFilter>() : null;
            if (!filter || !filter.sharedMesh) throw new InvalidOperationException("Missing " + Model + "SuccubusSource.fbx");
            Mesh raw = filter.sharedMesh;
            if (!raw.isReadable) throw new InvalidOperationException("Turn on Read/Write for " + Model + "SuccubusSource.fbx");
            // Into model units, as the file's own node places it.
            Matrix4x4 place = filter.transform.localToWorldMatrix;
            var vertices = raw.vertices; var normals = raw.normals; var tangents = raw.tangents; var triangles = raw.triangles;
            float floor = float.PositiveInfinity;
            for (int i = 0; i < vertices.Length; i++) { vertices[i] = place.MultiplyPoint3x4(vertices[i]); floor = Mathf.Min(floor, vertices[i].y); }
            var weights = Rig(vertices, triangles, out var joints);

            // Into the game: feet on the ground, her own axis over the origin.
            Vector3 origin = V(0, floor, AxisZ);
            Vector3 Placed(Vector3 p) => (p - origin) * SuccubusScale;
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = Placed(vertices[i]);
                normals[i] = place.MultiplyVector(normals[i]).normalized;
                Vector3 along = place.MultiplyVector(tangents[i]).normalized;
                tangents[i] = new Vector4(along.x, along.y, along.z, tangents[i].w);
            }
            var poses = new Matrix4x4[joints.Count];
            for (int k = 0; k < poses.Length; k++) poses[k] = Matrix4x4.Translate(-Placed(joints[k].at));
            var mesh = new Mesh { name = "Succubus", indexFormat = UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.vertices = vertices; mesh.normals = normals; mesh.tangents = tangents; mesh.uv = raw.uv; mesh.triangles = triangles;
            mesh.boneWeights = weights; mesh.bindposes = poses;
            mesh.RecalculateBounds();
            string library = Art + "Succubus.asset";
            // Written over the mesh already there, so the prefab keeps hold of it. (The sculpted succubus
            // kept a whole set of meshes in this file; that one is cleared away first.)
            if (AssetDatabase.LoadAllAssetsAtPath(library).Length > 1) AssetDatabase.DeleteAsset(library);
            mesh = Keep(mesh, library);

            EditorUtility.DisplayProgressBar("Blade Trail", "Painting the succubus", .6f);
            var look = new Material(Shader.Find("Standard")) { name = "FoeSuccubus" };
            look.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(Model + "SuccubusColor.png"));
            look.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Model + "SuccubusNormal.png")); look.EnableKeyword("_NORMALMAP");
            look.SetTexture("_MetallicGlossMap", MetalAndGloss()); look.EnableKeyword("_METALLICGLOSSMAP"); look.SetFloat("_GlossMapScale", .7f);
            look.SetTexture("_EmissionMap", GlowMap()); look.SetColor("_EmissionColor", SuccubusGlow); look.EnableKeyword("_EMISSION");
            look.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            look = Keep(look, Art + "FoeSuccubus.mat");
            // The sculpted succubus this one replaces had finishes of her own.
            foreach (string old in new[] { "FoeSatin", "FoeGold", "FoeObsidian", "FoeHair" }) AssetDatabase.DeleteAsset(Art + old + ".mat");

            var root = new GameObject("Succubus");
            root.AddComponent<FoeBody>();
            var bones = new Transform[joints.Count];
            for (int k = 0; k < bones.Length; k++)
            {
                var j = joints[k];
                bones[k] = new GameObject(j.name).transform;
                bones[k].SetParent(j.parent < 0 ? root.transform : bones[j.parent], false);
                bones[k].localPosition = Placed(j.at) - (j.parent < 0 ? Vector3.zero : Placed(joints[j.parent].at));
            }
            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            var drawn = body.AddComponent<SkinnedMeshRenderer>();
            drawn.sharedMesh = mesh; drawn.bones = bones; drawn.rootBone = bones[0]; drawn.sharedMaterial = look;
            drawn.quality = SkinQuality.Bone4; drawn.updateWhenOffscreen = false; drawn.skinnedMotionVectors = false;
            // Room for the wings to beat and the arm to rise, measured from the hips.
            var box = mesh.bounds; box.center -= bones[0].localPosition; box.Expand(V(1.2f, .7f, 1.6f) * (SuccubusScale / 1.2f));
            drawn.localBounds = box;

            var light = new GameObject("Glamour").AddComponent<Light>();
            light.transform.SetParent(root.transform, false);
            // Low and in front, so it reddens her gown and the ground and leaves her face its own colour.
            // FoeBody carries it up into her hand while she casts.
            light.transform.localPosition = V(0, .58f, .75f) * SuccubusScale;
            light.type = LightType.Point; light.color = new Color(1f, .22f, .14f); light.intensity = .9f; light.range = 2.7f * SuccubusScale; light.shadows = LightShadows.None;
            PrefabUtility.SaveAsPrefabAsset(root, Loaded + "Succubus.prefab");
            Object.DestroyImmediate(root);
        }
    }
}
