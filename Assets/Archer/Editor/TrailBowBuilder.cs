#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Object = UnityEngine.Object;

namespace BladeTrail.Editors
{
    // The archer's equipment is authored here: the short bow and arrow meshes, the bow
    // prefab with its grab and string parts, its place on the camp rack and three sounds.
    [InitializeOnLoad]
    public static class TrailBowBuilder
    {
        const string Gear = "Assets/BladeTrail/Equipment/";
        const string Own = "Assets/Archer/Equipment/";
        const string Meshes = Own + "Bow.asset";
        const string Prefab = Own + "Bow.prefab";
        const string Rack = Gear + "CampEquipmentRack.prefab";
        const string Cord = Own + "Bowstring.mat";
        const string Sounds = "Assets/Archer/Resources/TrailSounds/";
        const int Oak = 0, Leather = 1, Brass = 2, Stone = 3;
        // Where the limbs leave the grip, and the string groove measured from there.
        const float Joint = .10f;
        // The arrow leaves through a brass collar set in the grip: its height above the middle of the
        // grip, the bore that just clears the nock, and the collar's radius and half length.
        const float Shelf = .035f, Bore = .0058f, Collar = .016f, CollarHalf = .0195f;
        // Raised whenever the shapes here change, so that a bow from an older build is made again.
        const int Build = 2;
        static readonly Vector3 Tip = new Vector3(0, .465f, -.15f);
        static readonly string[] Clips = { "Draw", "Loose", "Arrow" };
        static bool running;

        static TrailBowBuilder()
        {
            EditorApplication.delayCall += EnsureReady;
            // Scripts that change during play are only loaded on the way in, when nothing can be built.
            EditorApplication.playModeStateChanged += change =>
            {
                if (change == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += EnsureReady;
            };
        }

        public static void EnsureReady()
        {
            if (running || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += EnsureReady;
                return;
            }
            var rack = AssetDatabase.LoadAssetAtPath<GameObject>(Rack);
            var made = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            bool ready = made && rack && rack.GetComponentInChildren<CampBow>(true);
            ready = ready && made.GetComponent<CampBow>() && made.GetComponent<CampBow>().build == Build;
            foreach (var clip in Clips) ready &= File.Exists(Sounds + clip + ".wav");
            if (!ready) Rebuild();
        }

        [MenuItem("Tools/Blade Trail/Rebuild Bow")]
        public static void Rebuild()
        {
            if (running || EditorApplication.isPlayingOrWillChangePlaymode) return;
            running = true;
            try
            {
                var riser = Store(Riser());
                var limb = Store(Limb());
                var arrow = Store(Arrow());
                AssetDatabase.SaveAssets();
                var bow = Assemble(riser, limb, arrow);
                Hang(bow);
                Voice();
                AssetDatabase.SaveAssets();
                Debug.Log("Blade Trail | 활, 화살, 진열대 배치와 음원 3개 준비 완료");
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Debug.LogError("Blade Trail | 오류를 해결하고 Tools > Blade Trail > Rebuild Bow 를 다시 실행하세요.");
            }
            finally { running = false; }
        }

        // ---- meshes -------------------------------------------------------------------

        sealed class Pen
        {
            readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
            readonly List<Vector2> coords = new List<Vector2>();
            readonly List<int>[] faces;
            public Pen(int parts) { faces = new List<int>[parts]; for (int i = 0; i < parts; i++) faces[i] = new List<int>(); }

            // An elliptical section around c. The seam is doubled so the wrap of a texture closes.
            public int Ring(Vector3 c, Vector3 across, Vector3 through, float a, float b, float along, int sides)
            {
                int first = points.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float t = i * Mathf.PI * 2 / sides, x = Mathf.Cos(t), y = Mathf.Sin(t);
                    points.Add(c + across * (a * x) + through * (b * y));
                    normals.Add((across * (x * b) + through * (y * a)).normalized);
                    coords.Add(new Vector2(i * 2f / sides, along));
                }
                return first;
            }

            // Unity's front face is clockwise; pick the winding from the normals instead of the caller.
            void Face(int a, int b, int c, int part)
            {
                Vector3 facing = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
                if (Vector3.Dot(facing, normals[a] + normals[b] + normals[c]) < 0) { int swap = b; b = c; c = swap; }
                faces[part].Add(a); faces[part].Add(b); faces[part].Add(c);
            }

            public void Join(int lower, int upper, int part, int sides)
            {
                for (int i = 0; i < sides; i++)
                {
                    Face(lower + i, upper + i, lower + i + 1, part);
                    Face(lower + i + 1, upper + i, upper + i + 1, part);
                }
            }

            public void Cap(int ring, Vector3 outward, int part, int sides)
            {
                int first = points.Count;
                Vector3 centre = Vector3.zero;
                for (int i = 0; i < sides; i++) centre += points[ring + i];
                centre /= sides;
                for (int i = 0; i <= sides; i++)
                {
                    points.Add(points[ring + i]); normals.Add(outward);
                    coords.Add(new Vector2(.5f, .5f) + (Vector2)(points[ring + i] - centre) * 20);
                }
                int hub = points.Count;
                points.Add(centre); normals.Add(outward); coords.Add(new Vector2(.5f, .5f));
                for (int i = 0; i < sides; i++) Face(hub, first + i, first + i + 1, part);
            }

            // A straight piece between two stations, optionally closed at both ends.
            public void Tube(Vector3 from, Vector3 to, float a0, float b0, float a1, float b1,
                Vector3 across, Vector3 through, int part, int sides, bool closed)
            {
                float length = Vector3.Distance(from, to) * 6;
                int lower = Ring(from, across, through, a0, b0, 0, sides);
                int upper = Ring(to, across, through, a1, b1, length, sides);
                Join(lower, upper, part, sides);
                if (!closed) return;
                Vector3 axis = (to - from).normalized;
                Cap(lower, -axis, part, sides); Cap(upper, axis, part, sides);
            }

            // A sleeve with a hole down its middle: the outside, the lining and a flat face at each end.
            public void Sleeve(Vector3 from, Vector3 to, float outer, float inner, Vector3 across, Vector3 through, int part, int lining, int sides)
            {
                Vector3 axis = (to - from).normalized;
                Tube(from, to, outer, outer, outer, outer, across, through, part, sides, false);
                int near = Ring(from, across, through, inner, inner, 0, sides);
                int far = Ring(to, across, through, inner, inner, Vector3.Distance(from, to) * 6, sides);
                for (int i = near; i < points.Count; i++) normals[i] = -normals[i];
                Join(near, far, lining, sides);
                for (int end = 0; end < 2; end++)
                {
                    Vector3 at = end == 0 ? from : to;
                    int rim = Ring(at, across, through, outer, outer, 0, sides);
                    int lip = Ring(at, across, through, inner, inner, (outer - inner) * 6, sides);
                    for (int i = rim; i < points.Count; i++) normals[i] = end == 0 ? -axis : axis;
                    Join(rim, lip, part, sides);
                }
            }

            // A thin flat face seen from both sides.
            public void Blade(Vector3[] outline, Vector3 normal, int part)
            {
                for (int side = 0; side < 2; side++)
                {
                    int first = points.Count;
                    foreach (var p in outline)
                    {
                        points.Add(p); normals.Add(side == 0 ? normal : -normal);
                        coords.Add(new Vector2(p.z * 8, p.magnitude * 8));
                    }
                    for (int i = 1; i < outline.Length - 1; i++) Face(first, first + i, first + i + 1, part);
                }
            }

            public void Gem(Vector3 centre, Vector3 size, int part)
            {
                Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
                for (int x = -1; x <= 1; x += 2) for (int y = -1; y <= 1; y += 2) for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 facet = Vector3.Scale(new Vector3(x, y, z), new Vector3(1 / size.x, 1 / size.y, 1 / size.z)).normalized;
                    int first = points.Count;
                    for (int i = 0; i < 3; i++)
                    {
                        float sign = i == 0 ? x : i == 1 ? y : z;
                        points.Add(centre + Vector3.Scale(axes[i] * sign, size));
                        normals.Add(facet); coords.Add(new Vector2(i * .5f, i == 1 ? 1 : 0));
                    }
                    Face(first, first + 1, first + 2, part);
                }
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetUVs(0, coords);
                mesh.subMeshCount = faces.Length;
                for (int i = 0; i < faces.Length; i++) mesh.SetTriangles(faces[i], i);
                mesh.RecalculateBounds(); mesh.RecalculateTangents();
                return mesh;
            }
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }

        // The grip: a leather wrap between two oak shoulders, bound and capped in brass.
        static Mesh Riser()
        {
            const int sides = 14;
            var pen = new Pen(4);
            Vector3 x = Vector3.right, z = Vector3.forward;
            Func<float, Vector3> centre = y => new Vector3(0, y, .008f * Mathf.Cos(Mathf.PI * y / (Joint * 2)));
            Func<float, float> wide = y => Mathf.Lerp(.0145f, .019f, Ease((Mathf.Abs(y) - .045f) / .055f));
            Func<float, float> deep = y => Mathf.Lerp(.018f, .0125f, Ease((Mathf.Abs(y) - .045f) / .055f));
            Action<float, float, int, int> run = (from, to, steps, part) =>
            {
                int last = -1;
                for (int i = 0; i <= steps; i++)
                {
                    float y = Mathf.Lerp(from, to, (float)i / steps);
                    int ring = pen.Ring(centre(y), x, z, wide(y), deep(y), y * 6, sides);
                    if (last >= 0) pen.Join(last, ring, part, sides);
                    last = ring;
                }
            };
            // The grip stops inside the collar on either side of the bore, so the hole is clear. The
            // bore is lined dark, so that it reads as a hole against the brass even seen from above.
            float gap = Bore + .0005f;
            run(-.045f, Shelf - gap, 6, Leather);
            run(Shelf + gap, .045f, 1, Leather);
            run(.045f, Joint, 5, Oak);
            run(-Joint, -.045f, 5, Oak);
            foreach (float sign in new[] { -1f, 1f })
            {
                Action<float, float, float> band = (from, to, proud) =>
                    pen.Tube(centre(sign * from), centre(sign * to), wide(from) + proud, deep(from) + proud,
                        wide(to) + proud, deep(to) + proud, x, z, Brass, sides, true);
                // Above the hand the collar takes the place of the inner band.
                if (sign < 0) band(.040f, .054f, .0022f);
                band(.087f, .105f, .0026f);
            }
            pen.Sleeve(centre(Shelf) - z * CollarHalf, centre(Shelf) + z * CollarHalf, Collar, Bore, x, Vector3.up, Brass, Leather, 20);
            pen.Gem(centre(.071f) + z * (deep(.071f) + .0005f), new Vector3(.0058f, .0105f, .0042f), Stone);
            return pen.Build("Bow");
        }

        // One limb, drawn upwards from the joint. The lower limb is its mirror image.
        static Mesh Limb()
        {
            const int sides = 12, steps = 7;
            Vector2[] path =
            {
                new Vector2(0, 0), new Vector2(.12f, -.035f), new Vector2(.26f, -.095f),
                new Vector2(.37f, -.150f), new Vector2(.435f, -.166f), new Vector2(.478f, -.140f)
            };
            var line = new List<Vector3>();
            for (int i = 0; i < path.Length - 1; i++)
            {
                Vector2 a = path[Mathf.Max(0, i - 1)], b = path[i], c = path[i + 1], d = path[Mathf.Min(path.Length - 1, i + 2)];
                for (int s = 0; s < steps; s++)
                {
                    float t = (float)s / steps;
                    Vector2 p = .5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
                    line.Add(new Vector3(0, p.x, p.y));
                }
            }
            line.Add(new Vector3(0, path[path.Length - 1].x, path[path.Length - 1].y));
            float total = 0;
            var travelled = new float[line.Count];
            for (int i = 1; i < line.Count; i++) travelled[i] = total += Vector3.Distance(line[i - 1], line[i]);

            var pen = new Pen(3);
            int last = -1, tipFrom = -1;
            for (int i = 0; i < line.Count; i++)
            {
                float t = travelled[i] / total;
                Vector3 along = (line[Mathf.Min(line.Count - 1, i + 1)] - line[Mathf.Max(0, i - 1)]).normalized;
                Vector3 through = new Vector3(0, -along.z, along.y);
                float wide = Mathf.Lerp(.019f, .0105f, Mathf.Pow(t, 1.2f)), deep = Mathf.Lerp(.0115f, .0056f, t);
                bool brass = t > .9f;
                if (brass && tipFrom < 0)
                {
                    // The nock is a separate brass sleeve, proud of the wood and closed at both ends.
                    pen.Join(last, pen.Ring(line[i], Vector3.right, through, wide, deep, travelled[i] * 6, sides), Oak, sides);
                    tipFrom = pen.Ring(line[i], Vector3.right, through, wide + .0016f, deep + .0016f, travelled[i] * 6, sides);
                    pen.Cap(tipFrom, -along, Brass, sides);
                    last = tipFrom;
                    continue;
                }
                float proud = brass ? .0016f : 0;
                if (i == line.Count - 1) { wide *= .62f; deep *= .8f; }
                int ring = pen.Ring(line[i], Vector3.right, through, wide + proud, deep + proud, travelled[i] * 6, sides);
                if (last >= 0) pen.Join(last, ring, brass ? Brass : Oak, sides);
                if (i == line.Count - 1) pen.Cap(ring, along, Brass, sides);
                last = ring;
            }
            return pen.Build("BowLimb");
        }

        // Nock at the origin, point along +Z. Parts: shaft, head, fletching, nock.
        static Mesh Arrow()
        {
            const int sides = 8;
            var pen = new Pen(4);
            Vector3 x = Vector3.right, y = Vector3.up, z = Vector3.forward;
            pen.Tube(z * .008f, z * .692f, .0042f, .0042f, .0042f, .0042f, x, y, 0, sides, false);
            pen.Tube(z * -.004f, z * .013f, .0054f, .0054f, .0054f, .0054f, x, y, 3, sides, true);
            int neck = pen.Ring(z * .686f, x, y, .0046f, .0046f, 0, sides);
            int barb = pen.Ring(z * .700f, x, y, .0115f, .0062f, .1f, sides);
            int point = pen.Ring(z * .752f, x, y, .0006f, .0006f, .5f, sides);
            pen.Join(neck, barb, 1, sides); pen.Join(barb, point, 1, sides);
            pen.Cap(neck, -z, 1, sides);
            for (int i = 0; i < 3; i++)
            {
                var turn = Quaternion.Euler(0, 0, 90 + i * 120);
                Vector3 up = turn * y, flat = turn * x;
                pen.Blade(new[]
                {
                    up * .0038f + z * .030f, up * .0275f + z * .024f, up * .0225f + z * .098f, up * .0038f + z * .142f
                }, flat, 2);
            }
            return pen.Build("Arrow");
        }

        // Keeps the object, and with it every reference to it, when the shape is rebuilt.
        static Mesh Store(Mesh built)
        {
            Mesh kept = null;
            foreach (var item in AssetDatabase.LoadAllAssetsAtPath(Meshes))
                if (item is Mesh mesh && mesh.name == built.name) kept = mesh;
            if (kept)
            {
                EditorUtility.CopySerialized(built, kept);
                kept.name = built.name;
                EditorUtility.SetDirty(kept);
                Object.DestroyImmediate(built);
                return kept;
            }
            if (!AssetDatabase.LoadMainAssetAtPath(Meshes)) AssetDatabase.CreateAsset(built, Meshes);
            else AssetDatabase.AddObjectToAsset(built, Meshes);
            return built;
        }

        // ---- prefab -------------------------------------------------------------------

        static Material Skin(string name)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(Gear + name + ".mat");
            if (!material) throw new FileNotFoundException(Gear + name + ".mat");
            return material;
        }

        static GameObject Part(string name, Transform parent, Mesh mesh, params Material[] skins)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            if (!mesh) return go;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = skins;
            return go;
        }

        static GameObject Assemble(Mesh riser, Mesh limb, Mesh arrow)
        {
            Material oak = Skin("Oiled oak"), leather = Skin("Wrapped leather"), brass = Skin("Engraved brass"),
                stone = Skin("Moonstone"), steel = Skin("Polished steel");
            var cord = AssetDatabase.LoadAssetAtPath<Material>(Cord);
            if (!cord)
            {
                cord = new Material(Shader.Find("Unlit/Color")) { color = new Color(.83f, .77f, .62f) };
                AssetDatabase.CreateAsset(cord, Cord);
            }

            var root = new GameObject("Bow");
            try
            {
                var anchor = Part("GripAnchor", root.transform, null);
                var pivot = Part("BowVisual", root.transform, null).transform;
                var grip = Part("Riser", pivot, riser, oak, leather, brass, stone);
                var upper = Part("UpperLimb", pivot, limb, oak, leather, brass).transform;
                var lower = Part("LowerLimb", pivot, limb, oak, leather, brass).transform;
                upper.localPosition = new Vector3(0, Joint, 0);
                lower.localPosition = new Vector3(0, -Joint, 0);
                lower.localScale = new Vector3(1, -1, 1);

                const float brace = .15f, shelf = Shelf;
                Vector3 top = upper.localPosition + Tip, nock = new Vector3(0, shelf, -brace);
                var line = Part("String", pivot, null).AddComponent<LineRenderer>();
                line.useWorldSpace = false;
                line.sharedMaterial = cord;
                line.widthMultiplier = .0036f;
                line.positionCount = 3;
                line.SetPositions(new[] { top, nock, new Vector3(top.x, -top.y, top.z) });
                line.numCornerVertices = 2;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;

                var shaft = Part("Arrow", pivot, arrow, oak, steel, stone, brass);
                shaft.transform.localPosition = nock;
                shaft.SetActive(false);

                var body = root.AddComponent<Rigidbody>();
                body.isKinematic = true; body.useGravity = false;
                var touch = root.AddComponent<SphereCollider>();
                touch.radius = .09f;

                // The rack behaviour is shared with the sword: resting, highlight and recovery.
                var rest = root.AddComponent<CampSword>();
                rest.equipmentId = "camp-bow";
                rest.job = JobId.Archer;
                rest.displayName = "활";
                rest.visualRoot = pivot;
                rest.mainGrip = anchor.transform;
                rest.pickupDistance = 1.65f;
                rest.highlightBand = grip.GetComponent<Renderer>();
                rest.highlightMaterialIndex = Brass;

                var bow = root.AddComponent<CampBow>();
                bow.pivot = pivot; bow.upperLimb = upper; bow.lowerLimb = lower;
                bow.arrow = shaft.transform; bow.bowString = line;
                bow.limbTip = Tip; bow.braceHeight = brace; bow.shelf = shelf; bow.arrowPass = Bore; bow.build = Build;

                // Left disabled like the sword's. TrailXR enables it once a headset drives the rig.
                var grab = root.AddComponent<XRGrabInteractable>();
                grab.colliders.Add(touch);
                grab.interactionLayers = 1;
                grab.selectMode = InteractableSelectMode.Single;
                grab.attachTransform = anchor.transform;
                grab.useDynamicAttach = false;
                grab.throwOnDetach = false;
                grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
                grab.enabled = false;

                var saved = PrefabUtility.SaveAsPrefabAsset(root, Prefab);
                if (!saved) throw new IOException("프리팹 생성 실패 " + Prefab);
                return saved;
            }
            finally { Object.DestroyImmediate(root); }
        }

        // The middle slot of the camp rack. The bow shows its profile, string towards the sword.
        static void Hang(GameObject bow)
        {
            var rack = PrefabUtility.LoadPrefabContents(Rack);
            try
            {
                var slot = rack.transform.Find("ArcherSlot");
                if (!slot) throw new InvalidDataException("ArcherSlot");
                // MountainPass references the nested components by their prefab instance ID.
                var existing = slot.GetComponentInChildren<CampBow>(true);
                var hung = existing ? existing.gameObject : (GameObject)PrefabUtility.InstantiatePrefab(bow, slot);
                hung.name = "Bow";
                hung.transform.localPosition = new Vector3(.07f, .02f, 0);
                hung.transform.localRotation = Quaternion.Euler(0, 0, -7) * Quaternion.Euler(0, 90, 0);
                PrefabUtility.SaveAsPrefabAsset(rack, Rack);
            }
            finally { PrefabUtility.UnloadPrefabContents(rack); }
        }

        // ---- sounds -------------------------------------------------------------------

        const int Rate = 32000;

        static void Voice()
        {
            var noise = new System.Random(7);
            Func<float> hiss = () => (float)(noise.NextDouble() * 2 - 1);
            // Wood and sinew taking the strain: slow stick-slip ticks that climb in pitch.
            Write("Draw", .52f, t =>
            {
                float rate = 46 + 78 * t, phase = (rate * t) % 1f;
                float tick = Mathf.Exp(-phase * 9) * Mathf.Sin(2 * Mathf.PI * (410 + 260 * t) * t);
                return (tick * .42f + hiss() * .05f) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / .52f)) * .8f;
            });
            // The string snapping home, with the air the arrow pushes aside.
            float low = 0;
            Write("Loose", .42f, t =>
            {
                float pitch = 168 + 60 * Mathf.Exp(-t * 30);
                float twang = Mathf.Sin(2 * Mathf.PI * pitch * t) * .6f + Mathf.Sin(2 * Mathf.PI * pitch * 2.02f * t) * .25f
                    + Mathf.Sin(2 * Mathf.PI * pitch * 3.1f * t) * .12f;
                float raw = hiss();
                low += (raw - low) * .35f;
                return twang * Mathf.Exp(-t * 13) * .7f + (raw - low) * Mathf.Exp(-t * 20) * .32f;
            });
            // A dull knock as the point goes in, and the shaft ringing on after it.
            Write("Arrow", .3f, t =>
                Mathf.Sin(2 * Mathf.PI * 118 * t) * Mathf.Exp(-t * 34) * .75f
                + Mathf.Sin(2 * Mathf.PI * 520 * t) * Mathf.Exp(-t * 48) * .22f
                + hiss() * Mathf.Exp(-t * 190) * .4f);
        }

        static void Write(string name, float seconds, Func<float, float> wave)
        {
            string path = Sounds + name + ".wav";
            if (File.Exists(path)) return;
            int count = Mathf.RoundToInt(seconds * Rate);
            using (var file = new BinaryWriter(File.Create(path)))
            {
                file.Write(new[] { 'R', 'I', 'F', 'F' }); file.Write(36 + count * 2);
                file.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' }); file.Write(16);
                file.Write((short)1); file.Write((short)1); file.Write(Rate); file.Write(Rate * 2);
                file.Write((short)2); file.Write((short)16);
                file.Write(new[] { 'd', 'a', 't', 'a' }); file.Write(count * 2);
                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / Rate;
                    // A short fade at both ends keeps the clip free of clicks.
                    float edge = Mathf.Clamp01(i / 64f) * Mathf.Clamp01((count - 1 - i) / 320f);
                    file.Write((short)Mathf.RoundToInt(Mathf.Clamp(wave(t) * edge, -1, 1) * 32000));
                }
            }
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is AudioImporter importer && !importer.forceToMono)
            {
                importer.forceToMono = true;
                importer.SaveAndReimport();
            }
        }
    }
}
#endif
