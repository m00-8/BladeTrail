using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BladeTrail
{
    // Keeps the status panels out of the player's face in the headset.
    //
    // The HUD (TrailHud) is one sheet fixed in front of the eyes with every panel always on it. Here
    // it is left as it is built and only told where to be and what to show:
    //
    //   Nothing shows while nothing happens.
    //   A panel whose words or bars change comes up for a few seconds and fades again
    //   (struck: health; a skill: mana and the skill row; a blow landed: the opponent; a new goal).
    //   Health stays up while it is low.
    //   An empty hand raised with its palm or its back to the face brings the whole sheet down
    //   onto that hand, small, for as long as it is held there. The map is only seen this way.
    //   The sheet is smaller than it was built, so its corners are inside what the lenses show
    //   clearly (the size is set in the options panel).
    //   What does show stays where it is while the head turns a little, so a panel at the edge can
    //   be looked at by turning towards it. It only comes round again once the gaze has left it.
    //
    // The class choice, shop offers, messages and the result are the game speaking to the player
    // and are never hidden. "Always in view" in the options panel puts everything back in sight.
    [DefaultExecutionOrder(1000)]
    public sealed class TrailHudComfort : MonoBehaviour
    {
        const float Linger = 3f, LowHealth = .3f, WristWide = .52f, Reach = .58f;
        const float Leash = 20f;   // degrees the gaze may leave the sheet before it follows


        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!FindFirstObjectByType<TrailWalker>()) return;
            new GameObject("Blade Trail • HUD comfort").AddComponent<TrailHudComfort>();
        }

        sealed class Panel
        {
            public Transform t; public CanvasGroup group; public Text[] words; public Transform[] bars;
            public int mark; public bool read; public float until, shown, linger = Linger; public bool wristOnly, health;
            public float listed;
        }

        TrailHud hud; RigDriver rig; Transform sheet, head; Transform[] palms = new Transform[2];
        readonly List<Panel> panels = new List<Panel>();
        readonly HashSet<Transform> known = new HashSet<Transform>();
        Vector3 faceScale; float faceDistance; Quaternion anchor; bool anchored;
        float wrist, held, lost, scanned, read; int hand = -1; bool following;

        IEnumerator Start()
        {
            float until = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < until)
            {
                hud = FindFirstObjectByType<TrailHud>(); rig = FindFirstObjectByType<RigDriver>();
                if (hud && hud.Sheet && rig) break;
                yield return null;
            }
            // Only the headset needs it: on a screen the panels sit at the edges of the picture.
            if (!hud || !hud.Sheet || !(rig is TrailXR)) { Destroy(gameObject); yield break; }
            sheet = hud.Sheet;
            head = sheet.parent;
            if (!head) { Destroy(gameObject); yield break; }
            faceScale = sheet.localScale; faceDistance = sheet.localPosition.z;
            // Out from under the camera and into the space it moves in, so it can lag behind the gaze
            // and still go wherever the rig goes.
            sheet.SetParent(head.parent, true);
            var left = GameObject.Find("Left palm"); var right = GameObject.Find("Right palm");
            palms[0] = left ? left.transform : null; palms[1] = right ? right.transform : null;
            anchor = head.rotation; anchored = true;
        }

        // The panels are the children of the two groups the HUD keeps its status in. Some are only made
        // when they are first needed, so they are looked for again now and then.
        void Scan()
        {
            foreach (Transform group in sheet)
            {
                if (group.name != "Journey status" && group.name != "Controls") continue;
                foreach (Transform child in group)
                {
                    if (!known.Add(child)) continue;
                    var cg = child.GetComponent<CanvasGroup>();
                    if (!cg) cg = child.gameObject.AddComponent<CanvasGroup>();
                    cg.interactable = false; cg.blocksRaycasts = false;
                    var panel = new Panel { t = child, group = cg, shown = 1, until = Time.unscaledTime + 4f };
                    panel.wristOnly = child.name == "Map";
                    panel.health = child.name == "You";
                    if (child.name == "Objective") panel.linger = 5f;
                    if (child.name == "Guide") panel.linger = 6f;
                    panels.Add(panel);
                }
            }
        }

        static int Mark(Panel panel)
        {
            int mark = 17;
            foreach (var word in panel.words) if (word) mark = mark * 31 + (word.text != null ? word.text.GetHashCode() : 0);
            foreach (var bar in panel.bars) if (bar) mark = mark * 31 + Mathf.RoundToInt(bar.localScale.x * 200);
            return mark;
        }

        void Read(float now)
        {
            foreach (var panel in panels)
            {
                if (!panel.t || !panel.t.gameObject.activeInHierarchy) continue;
                if (panel.words == null || now - panel.listed > 2f)
                {
                    panel.listed = now;
                    panel.words = panel.t.GetComponentsInChildren<Text>(true);
                    var bars = new List<Transform>();
                    foreach (var part in panel.t.GetComponentsInChildren<Transform>(true)) if (part.name.EndsWith(" fill")) bars.Add(part);
                    panel.bars = bars.ToArray();
                }
                int mark = Mark(panel);
                if (panel.read && mark != panel.mark) panel.until = now + panel.linger;
                panel.mark = mark; panel.read = true;
            }
        }

        bool Low(Panel panel)
        {
            if (panel.bars == null) return false;
            foreach (var bar in panel.bars) if (bar && bar.name == "Health fill") return bar.localScale.x < LowHealth;
            return false;
        }

        // A free hand held up to be looked at: near, in view, and turned flat to the eyes.
        bool Raised(int i)
        {
            var palm = palms[i];
            if (!palm || !palm.gameObject.activeInHierarchy) return false;
            if (rig.Held && rig.LeftHeld == (i == 0)) return false;
            if (rig.Pulling || rig.PotionHeld || rig.ManaHeld) return false;
            Vector3 to = head.position - palm.position;
            float far = to.magnitude;
            if (far > Reach || far < .12f) return false;
            to /= far;
            if (Vector3.Dot(head.forward, -to) < .74f) return false;
            return Mathf.Abs(Vector3.Dot(palm.right, to)) > .62f;
        }

        void LateUpdate()
        {
            if (!anchored || !sheet || !head) return;
            float now = Time.unscaledTime, dt = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
            if (now - scanned > .5f) { scanned = now; Scan(); }
            if (now - read > .12f) { read = now; Read(now); }
            bool always = TrailOptions.HudAlways;

            // Which hand, if any, is being looked at. It takes a moment to count, and a moment to stop.
            bool choosing = false;
            foreach (Transform child in sheet) if (child.name == "Class choice" && child.gameObject.activeSelf) choosing = true;
            int up = -1;
            if (!always && !choosing && !TrailOpening.Running)
            {
                if (hand >= 0 && Raised(hand)) up = hand;
                else if (Raised(0)) up = 0;
                else if (Raised(1)) up = 1;
            }
            if (up >= 0) { held += dt; lost = 0; if (held > .2f) hand = up; }
            else { held = 0; lost += dt; if (lost > .35f) hand = -1; }
            wrist = Mathf.MoveTowards(wrist, hand >= 0 ? 1 : 0, dt * 5f);
            float w = Mathf.SmoothStep(0, 1, wrist);

            // In front of the eyes the sheet holds still while the head turns a little, so that its
            // edges can be looked at; past the leash it comes round and settles in front again.
            // With nothing of it showing it simply keeps in front, ready for what shows next.
            float seen = 0;
            foreach (var panel in panels) if (panel.t && panel.t.gameObject.activeInHierarchy) seen = Mathf.Max(seen, panel.shown);
            float off = Quaternion.Angle(anchor, head.rotation);
            if (off > Leash || seen < .05f) following = true;
            else if (off < 3f) following = false;
            if (following) anchor = Quaternion.Slerp(anchor, head.rotation, 1 - Mathf.Exp(-dt * (seen < .05f ? 14f : 6f)));
            Vector3 at = head.position + anchor * new Vector3(0, 0, faceDistance);
            Vector3 fit = faceScale * TrailOptions.HudSize;
            Quaternion turn = anchor; Vector3 size = fit;
            if (w > 0 && hand >= 0 && palms[hand])
            {
                Vector3 over = palms[hand].position + Vector3.up * .17f;
                Vector3 away = over - head.position;
                Quaternion facing = away.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(away, Vector3.up) : turn;
                float small = WristWide / Mathf.Max(.01f, 2f * faceDistance * Mathf.Tan(31.5f * Mathf.Deg2Rad));
                at = Vector3.Lerp(at, over, w); turn = Quaternion.Slerp(turn, facing, w); size = Vector3.Lerp(fit, faceScale * small, w);
            }
            sheet.SetPositionAndRotation(at, turn);
            // The sheet's parent is the tracking space, which is never scaled.
            sheet.localScale = size;

            foreach (var panel in panels)
            {
                if (!panel.t) continue;
                bool show = always || wrist > .5f || (!panel.wristOnly && (now < panel.until || (panel.health && Low(panel))));
                panel.shown = Mathf.MoveTowards(panel.shown, show ? 1 : 0, dt * (show ? 8f : 1.8f));
                if (panel.group.alpha != panel.shown) panel.group.alpha = panel.shown;
            }
        }
    }
}
