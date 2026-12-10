using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    // What a hit did, shown where it landed: the number rising off the enemy and a health bar over its head.
    // Both turn to the viewer, so in a headset they are read without looking away from the fight.
    public sealed class TrailDamage : MonoBehaviour
    {
        sealed class Number
        {
            public Transform t; public TextMesh face, shade;
            public float start, life, size; public Vector3 from, drift; public Color colour; public bool busy, head;
            public float lateral,vertical,halfHeight;
            public Renderer glyph;
            public Transform subject;
            public DamageOrigin origin;
        }
        sealed class Gauge
        {
            public Transform t, fill; public MeshRenderer back, front;
            public Transform target; public float lift, until, shown, value; public bool busy;
        }
        readonly List<Number> numbers = new List<Number>(24);
        readonly List<Gauge> gauges = new List<Gauge>(12);
        Camera eye; Font type; Material ink, shadow, dark, red;
        Mesh quad;
        int stagger;
        const float GaugeTime = 4f, GaugeWidth = .9f;

        public void Build(Camera view)
        {
            eye = view;
            type = Resources.Load<Font>("TrailHud/TrailHangul");
            if (!type) type = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            ink = new Material(type.material) { name = "Damage • numerals" };
            ink.renderQueue = 3990;
            // The outline is its own material so it is always laid down before the numerals.
            shadow = new Material(type.material) { name = "Damage • outline" };
            shadow.renderQueue = 3989;
            var plain = Resources.Load<Shader>("TrailFX/Sigil");
            dark = new Material(plain) { color = new Color(.03f, .05f, .07f, .82f), renderQueue = 3980 };
            red = new Material(plain) { color = new Color(1f, .2f, .14f, 1), renderQueue = 3981 };
            quad = new Mesh { name = "Damage | bar" };
            quad.vertices = new[] { new Vector3(0, -.5f, 0), new Vector3(1, -.5f, 0), new Vector3(1, .5f, 0), new Vector3(0, .5f, 0) };
            quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            quad.RecalculateBounds();
        }

        // amount is what the enemy lost. heavy hits are written larger and in gold.
        // A headshot is written larger still, in red, under its own name, and lands white-hot.
        static readonly Color HeadRed = new Color(1f, .17f, .12f);
        const float HeadLift = 3.4f;
        public void Pop(Vector3 where, int amount, bool heavy, DamageOrigin origin=DamageOrigin.Default, Transform subject=null, bool head=false)
        {
            if (amount <= 0 || !eye) return;
            Number n = null;
            foreach (var old in numbers) if (!old.busy) { n = old; break; }
            if (n == null)
            {
                n = new Number { t = new GameObject("Damage • number").transform };
                n.t.SetParent(transform, false);
                n.shade = Face(n.t, new Vector3(.55f, -.55f, 0), shadow);
                n.face = Face(n.t, Vector3.zero, ink);
                n.glyph=n.face.GetComponent<Renderer>();
                numbers.Add(n);
            }
            string text = head ? "<size=50>헤드샷</size>\n" + amount : amount.ToString();
            n.face.text = n.shade.text = text;
            n.busy = true; n.head = head; n.start = Time.unscaledTime; n.life = head ? 1.35f : heavy ? 1.15f : .9f;
            n.colour = head ? HeadRed : heavy ? new Color(1f, .82f, .25f) : new Color(1f, 1f, .96f);
            // Hits that come together fan out instead of stacking on one spot.
            float side = ((stagger++ % 5) - 2) * .16f;
            Vector3 right = eye.transform.right;
            n.drift = Vector3.up * (head ? 1.25f : heavy ? 1.1f : .85f) + right * side * .8f;
            float distance = Vector3.Distance(eye.transform.position, where);
            // Kept readable from across the field without filling the view up close.
            n.size = (head ? .018f : heavy ? .016f : .012f) * Mathf.Clamp(distance, 2.2f, 16f);
            // Two lines stand about their own middle: lifted by half a line, the figure stays where a
            // figure alone would be and the name rides above it, clear of the foe's health.
            n.from = where + right * side + (head ? Vector3.up * (n.size * HeadLift) : Vector3.zero);
            n.lateral=n.vertical=0;n.subject=subject;n.origin=origin;
            n.t.gameObject.SetActive(true);
            if(origin!=DamageOrigin.Default)
            {
                // Reserve the full glyph width at peak scale on either side of the target.
                // The camera-right offset is recomputed at draw time when the viewer turns.
                var half=n.glyph.localBounds.extents*(n.size*1.35f);
                float halfWidth=half.x;n.halfHeight=half.y;
                n.lateral=(halfWidth+.07f+distance*.012f)*(origin==DamageOrigin.Shadow?1:-1);
                n.from=where;n.drift=Vector3.up*(heavy?1.1f:.85f);
                // Keep the newest hit on the base line. Lift earlier hits in this target's
                // column together so a fast melee/skill pair remains readable as it rises.
                float lift=n.halfHeight+.08f+distance*.008f;
                foreach(var prior in numbers)
                {
                    if(prior==n || !prior.busy || prior.origin!=origin)continue;
                    if(subject?prior.subject!=subject:(prior.from-where).sqrMagnitude>.1f)continue;
                    prior.vertical+=lift+prior.halfHeight;
                }
                if(origin==DamageOrigin.Shadow)n.colour=new Color(.85f,.68f,1);
            }
            Place(n, 0);
        }

        TextMesh Face(Transform parent, Vector3 offset, Material material)
        {
            var go = new GameObject("Numerals");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = offset;
            var mesh = go.AddComponent<TextMesh>();
            mesh.font = type; mesh.fontSize = 96; mesh.characterSize = 1f; mesh.fontStyle = FontStyle.Bold;
            mesh.anchor = TextAnchor.MiddleCenter; mesh.alignment = TextAlignment.Center;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return mesh;
        }

        void Place(Number n, float p)
        {
            float rise = 1 - (1 - p) * (1 - p);
            // A quick swell as it lands, then it settles and lifts away.
            float punch = p < .14f ? Mathf.Lerp(.5f, 1.35f, p / .14f) : Mathf.Lerp(1.35f, 1f, Mathf.Clamp01((p - .14f) / .2f));
            n.t.position = n.from + n.drift * rise + eye.transform.right*n.lateral + eye.transform.up*n.vertical;
            n.t.rotation = eye.transform.rotation;
            n.t.localScale = Vector3.one * (n.size * punch);
            float alpha = p < .65f ? 1 : 1 - (p - .65f) / .35f;
            var c = n.head ? Color.Lerp(Color.white, n.colour, Mathf.Clamp01(p / .16f)) : n.colour; c.a = alpha; n.face.color = c;
            n.shade.color = new Color(.02f, .02f, .03f, alpha * .9f);
        }

        // Shows the enemy's health over its head for a few seconds after each hit.
        public void Bar(Transform target, float lift, int health, int maximum)
        {
            if (!target || maximum <= 0 || !eye) return;
            Gauge g = null;
            foreach (var old in gauges) if (old.busy && old.target == target) { g = old; break; }
            if (g == null) foreach (var old in gauges) if (!old.busy) { g = old; break; }
            if (g == null)
            {
                g = new Gauge { t = new GameObject("Damage • health").transform };
                g.t.SetParent(transform, false);
                g.back = Strip(g.t, dark, out _);
                g.back.transform.localScale = new Vector3(GaugeWidth + .04f, .15f, 1);
                g.back.transform.localPosition = new Vector3(-(GaugeWidth + .04f) * .5f, 0, .002f);
                g.front = Strip(g.t, red, out g.fill);
                g.fill.localPosition = new Vector3(-GaugeWidth * .5f, 0, 0);
                gauges.Add(g);
            }
            if (!g.busy || g.target != target) g.shown = Mathf.Clamp01((float)health / maximum);
            g.busy = true; g.target = target; g.lift = lift; g.until = Time.unscaledTime + GaugeTime;
            g.value = Mathf.Clamp01((float)health / maximum);
            g.t.gameObject.SetActive(true);
        }

        MeshRenderer Strip(Transform parent, Material material, out Transform node)
        {
            var go = new GameObject("Strip");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = quad;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            node = go.transform;
            return r;
        }

        public void Clear()
        {
            foreach (var n in numbers) { n.busy = false; if (n.t) n.t.gameObject.SetActive(false); }
            foreach (var g in gauges) { g.busy = false; if (g.t) g.t.gameObject.SetActive(false); }
        }

        void LateUpdate()
        {
            if (!eye) return;
            float now = Time.unscaledTime;
            foreach (var n in numbers)
            {
                if (!n.busy) continue;
                float p = (now - n.start) / n.life;
                if (p >= 1) { n.busy = false; n.t.gameObject.SetActive(false); continue; }
                Place(n, p);
            }
            foreach (var g in gauges)
            {
                if (!g.busy) continue;
                bool gone = !g.target || !g.target.gameObject.activeInHierarchy;
                // An emptied bar stays a moment so the last blow can be read.
                if (now >= g.until || (gone && g.shown <= .005f)) { g.busy = false; g.t.gameObject.SetActive(false); continue; }
                if (gone) g.value = 0;
                else g.t.position = g.target.position + Vector3.up * g.lift;
                g.shown = Mathf.MoveTowards(g.shown, g.value, Time.unscaledDeltaTime * 1.6f);
                g.t.rotation = eye.transform.rotation;
                float distance = Vector3.Distance(eye.transform.position, g.t.position);
                g.t.localScale = Vector3.one * Mathf.Clamp(distance * .16f, .8f, 2.6f);
                g.fill.localScale = new Vector3(GaugeWidth * Mathf.Max(.0001f, g.shown), .11f, 1);
            }
        }

        void OnDestroy()
        {
            foreach (var m in new Object[] { ink, shadow, dark, red, quad }) if (m) Destroy(m);
        }
    }
}
