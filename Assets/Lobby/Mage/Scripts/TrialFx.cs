using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail.Lobby
{
    // Runtime effect kit for the class trials: glowing shapes (the team's Sigil shader), lines, and short-lived
    // animations. Owns every material it makes; destroying the object cleans up.
    public sealed class TrialFx : MonoBehaviour
    {
        readonly List<Material> owned = new List<Material>();
        readonly List<Anim> anims = new List<Anim>();
        Shader sigil, sprite;

        sealed class Anim { public float born, life; public Action<float> step; public GameObject kill; }

        public static TrialFx Create(string name)
        {
            var fx = new GameObject(name).AddComponent<TrialFx>();
            fx.sigil = Resources.Load<Shader>("TrailFX/Sigil");
            fx.sprite = Shader.Find("Sprites/Default");
            return fx;
        }

        public Material Glow(Color c)
        {
            var m = new Material(sigil ? sigil : sprite) { color = c };
            owned.Add(m);
            return m;
        }

        // Takes a material made elsewhere (BlinkFx.Additive and the like), to destroy it with the kit.
        public Material Own(Material m)
        {
            if (m) owned.Add(m);
            return m;
        }

        public Transform Shape(PrimitiveType kind, Vector3 position, Vector3 size, Color c, Transform parent = null)
        {
            var g = GameObject.CreatePrimitive(kind);
            var col = g.GetComponent<Collider>();
            if (col) { col.enabled = false; Destroy(col); }
            g.transform.SetParent(parent ? parent : transform, false);
            g.transform.position = position;
            g.transform.localScale = size;
            var r = g.GetComponent<Renderer>();
            r.sharedMaterial = Glow(c);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return g.transform;
        }

        public LineRenderer Line(string name, float width, Color c, int points = 2, bool loop = false)
        {
            var lr = new GameObject(name).AddComponent<LineRenderer>();
            lr.transform.SetParent(transform, false);
            var m = new Material(sprite); owned.Add(m);
            lr.sharedMaterial = m;
            lr.useWorldSpace = true;
            lr.loop = loop;
            lr.positionCount = points;
            lr.widthMultiplier = width;
            lr.startColor = lr.endColor = c;
            lr.numCapVertices = 3;
            lr.numCornerVertices = 2;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }

        public TrailRenderer Trail(Transform at, float seconds, float width, Color c)
        {
            var tr = at.gameObject.AddComponent<TrailRenderer>();
            var m = new Material(sprite); owned.Add(m);
            tr.sharedMaterial = m;
            tr.time = seconds;
            tr.widthMultiplier = width;
            tr.widthCurve = AnimationCurve.Linear(0, 1, 1, 0);
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0), new GradientColorKey(c, 1) },
                      new[] { new GradientAlphaKey(.9f, 0), new GradientAlphaKey(0, 1) });
            tr.colorGradient = g;
            tr.minVertexDistance = .01f;
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;
            return tr;
        }

        public static void Circle(LineRenderer lr, Vector3 centre, Vector3 normal, float radius)
        {
            var q = Quaternion.FromToRotation(Vector3.forward, normal);
            int n = lr.positionCount;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2 / n;
                lr.SetPosition(i, centre + q * new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * radius);
            }
        }

        // Runs step(0..1) for life seconds, then destroys kill (if any).
        public void Animate(float life, Action<float> step, GameObject kill = null)
        {
            anims.Add(new Anim { born = Time.unscaledTime, life = life, step = step, kill = kill });
        }

        // Shards flying out of a point and falling, in the team's impact style.
        public void Burst(Vector3 where, Color a, Color b, int count = 14, float reach = .55f)
        {
            for (int i = 0; i < count; i++)
            {
                float ang = i * 2.39996f;
                var dir = Quaternion.Euler(UnityEngine.Random.Range(-60f, 60f), Mathf.Rad2Deg * ang, 0) * Vector3.forward;
                var t = Shape(PrimitiveType.Cube, where, new Vector3(.02f, .09f, .02f), i % 2 == 0 ? a : b);
                t.rotation = Quaternion.LookRotation(dir) * Quaternion.Euler(90, 0, 0);
                float r = reach * (.7f + .3f * (i % 3));
                var tt = t;
                Animate(.55f, p =>
                {
                    tt.position = where + dir * r * Mathf.Sqrt(p) + Vector3.down * .35f * p * p;
                    tt.localScale = new Vector3(.02f, .09f, .02f) * (1 - p);
                }, t.gameObject);
            }
        }

        // Fades a renderer's colour (Sigil material or line colours) to transparent.
        public void FadeOut(Renderer r, float seconds, bool destroy = true)
        {
            if (!r) return;
            var lr = r as LineRenderer;
            var start = lr ? lr.startColor : r.sharedMaterial.color;
            Animate(seconds, p =>
            {
                if (!r) return;
                var c = start; c.a *= 1 - p;
                if (lr) lr.startColor = lr.endColor = c; else r.sharedMaterial.color = c;
            }, destroy ? r.gameObject : null);
        }

        void Update()
        {
            float now = Time.unscaledTime;
            for (int i = anims.Count - 1; i >= 0; i--)
            {
                var a = anims[i];
                float p = Mathf.Clamp01((now - a.born) / a.life);
                a.step?.Invoke(p);
                if (p >= 1)
                {
                    if (a.kill) Destroy(a.kill);
                    anims.RemoveAt(i);
                }
            }
        }

        void OnDestroy() { foreach (var m in owned) if (m) Destroy(m); }
    }
}
