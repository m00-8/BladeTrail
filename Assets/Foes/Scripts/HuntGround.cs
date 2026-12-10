using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    // One side valley and what lives in it. Golems walk up and strike. The hollow holds one succubus, the
    // queen, who is not there until she is called up (HollowBoss): she throws charms and strikes away
    // whoever comes close.
    public sealed class HuntGround : MonoBehaviour, IFoeHost
    {
        public const string ResourcePath = "TrailFoes/";
        public const float CharmSpeed = 9f, CharmLife = 4f, CharmReach = .62f;

        public event Action<FieldSlime> PlayerHit;
        // A charm reached the player. The walker decides whether it was dodged.
        public event Action<FieldSlime> Charmed;
        internal event Action<FieldSlime> FoeKilled;
        // A succubus has begun to swat at the player.
        public event Action<FieldSlime> Swung;
        // One of them has been brought down, and where.
        public event Action<SlimeKind, Vector3> Fell;
        // Called up by hand, one at a time, instead of filling the ground.
        public bool Summoned { get; private set; }
        // How many charms the queen throws at once, fanned out.
        public int Volley = 1;
        public bool Running { get; private set; }
        public bool PlayerHidden { get; private set; }
        internal bool Owns(FieldSlime actor) => pool.Contains(actor);
        public Transform Player { get; private set; }
        public IReadOnlyList<FieldSlime> Pool => pool;
        public SlimeKind Kind { get; private set; }

        readonly List<FieldSlime> pool = new List<FieldSlime>(8);
        SlimeStats stats;
        Vector3 centre; float radius, interval, nextBirth, keepOut;
        int limit, cursor; bool filled;
        // With a quota the ground holds only so many, ever: once that many have been born no more come.
        public int Quota; int born;
        // Filming shortcut: all but one sent away, and no more to come.
        public void LastOne()
        {
            if (Quota <= 0) return;
            bool kept = false;
            foreach (var a in pool) { if (!a.Alive) continue; if (!kept) kept = true; else a.Despawn(); }
            born = Mathf.Max(born, Quota);
            if (!kept && Running && Player) { born = Quota - 1; nextBirth = 0; }
        }
        public bool Exhausted => Quota > 0 && born >= Quota;
        public bool Cleared { get { if (!Exhausted) return false; foreach (var a in pool) if (a.Alive) return false; return true; } }

        sealed class Charm
        {
            public Transform t; public Light glow; public FieldSlime owner;
            public Vector3 velocity; public float born, size = 1; public bool flying;
        }
        readonly List<Charm> charms = new List<Charm>(6);
        GameObject charmArt;

        // `grown` above 1 makes it the queen's ground: one of her, that many times the size, called up with Summon.
        public void Build(SlimeKind kind, Vector3 middle, float size, int population, float respawn, float clearing, SlimeStats settings, float grown = 1)
        {
            Kind = kind; centre = middle; radius = size; limit = population; interval = respawn; keepOut = clearing; stats = settings;
            Summoned = grown > 1.01f;
            stats.Validate();
            var art = Resources.Load<GameObject>(ResourcePath + (kind == SlimeKind.Golem ? "Golem" : "Succubus"));
            if (!art)
            {
                Debug.LogWarning("Blade Trail: missing foe model. Run Tools > Blade Trail > Rebuild Hunting Grounds.", this);
                limit = 0; return;
            }
            for (int i = 0; i < limit; i++)
            {
                var root = new GameObject(kind + " " + (i + 1));
                root.SetActive(false);
                root.transform.SetParent(transform, false);
                var actor = root.AddComponent<FieldSlime>();
                actor.ConfigureFoe(this, art);
                if (Summoned) actor.Enthrone(grown);
                pool.Add(actor);
            }
            if (kind == SlimeKind.Succubus) charmArt = Resources.Load<GameObject>(ResourcePath + "Charm");
        }

        public bool InField(Vector3 p)
        {
            float dx = p.x - centre.x, dz = p.z - centre.z;
            return dx * dx + dz * dz < (radius + 3f) * (radius + 3f);
        }
        bool Inside(Vector3 p, float margin)
        {
            float dx = p.x - centre.x, dz = p.z - centre.z;
            return dx * dx + dz * dz < (radius - margin) * (radius - margin) && dx * dx + dz * dz > keepOut * keepOut;
        }
        // Foes stay on their own ground and off the thing in its middle.
        public bool CanStand(Vector3 p, float body) => Inside(p, body + .6f) && !HuntMap.NearPillar(centre, p, body);

        // Stands the queen at a place. Nothing happens if she is already there.
        public FieldSlime Summon(Vector3 at)
        {
            if (!Running || !Summoned || pool.Count == 0 || pool[0].Alive) return null;
            pool[0].gameObject.SetActive(false);
            pool[0].SpawnFoe(Kind, at, stats, stats.health, Player);
            return pool[0];
        }

        // Sends her away without a death: she is simply gone.
        public void Dismiss()
        {
            foreach (var a in pool) if (a) { if (a.Alive) a.Despawn(); else a.gameObject.SetActive(false); }
            foreach (var c in charms) Drop(c);
        }

        public void DropCharms() { foreach (var c in charms) Drop(c); }

        public void Begin(Transform player)
        {
            End();
            if (limit == 0) return;
            Player = player; Running = true; nextBirth = Time.time; cursor = 0; filled = false;
        }

        public void End()
        {
            Running = false; Player = null;
            // A queen who has fallen may still be standing there: she goes too.
            foreach (var a in pool) if (a) { if (a.Alive) a.Despawn(); else a.gameObject.SetActive(false); }
            foreach (var c in charms) Drop(c);
        }

        void OnDisable() { End(); }

        public void SetPlayerHidden(bool hidden)
        {
            PlayerHidden = hidden;
            if (!hidden) return;
            foreach (var a in pool) a.LosePlayer();
            foreach (var c in charms) if (c.flying) Drop(c);
        }

        public void Contact(FieldSlime a)
        {
            if (Running && !PlayerHidden && a.Alive && a.State == SlimeState.Attack) PlayerHit?.Invoke(a);
        }
        public void Swing(FieldSlime a) { if (Running && !PlayerHidden && a.Alive) Swung?.Invoke(a); }
        void IFoeHost.OnDeath(FieldSlime actor, Vector3 where)
        {
            if (!Running) return;
            nextBirth = Mathf.Max(nextBirth, Time.time + interval);
            foreach (var c in charms) if (c.flying && c.owner == actor) Drop(c);
            Fell?.Invoke(actor.Kind, where);
            FoeKilled?.Invoke(actor);
        }

        public void Cast(FieldSlime a)
        {
            if (!Running || PlayerHidden || !a.Alive || a.State != SlimeState.Attack || !charmArt) return;
            // Out of the hand she throws with, where she has one.
            var body = a.Body;
            if (!body || !body.Palm(out Vector3 from)) from = a.transform.position + (a.transform.forward * .6f + Vector3.up * 2.05f) * a.Grown;
            int count = a.Boss ? Mathf.Clamp(Volley, 1, 5) : 1;
            for (int i = 0; i < count; i++)
            {
                Charm c = null;
                foreach (var old in charms) if (!old.flying) { c = old; break; }
                if (c == null)
                {
                    if (charms.Count >= 12) return;
                    var go = Instantiate(charmArt, transform);
                    go.name = "Charm";
                    foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
                    c = new Charm { t = go.transform, glow = go.GetComponentInChildren<Light>() };
                    charms.Add(c);
                }
                Vector3 to = Quaternion.Euler(0, (i - (count - 1) * .5f) * 17f, 0) * (Target() - from);
                c.owner = a; c.flying = true; c.born = Time.time; c.size = a.Boss ? 1.9f : 1;
                c.velocity = to.normalized * CharmSpeed;
                c.t.position = from; c.t.gameObject.SetActive(true);
                if (c.glow) c.glow.range = 4f * c.size;
            }
        }

        Vector3 Target() => Player.position + Vector3.down * .45f;

        static void Drop(Charm c) { c.flying = false; c.owner = null; if (c.t) c.t.gameObject.SetActive(false); }

        void Update()
        {
            if (!Running || !Player) return;
            float now = Time.time, dt = Time.deltaTime;
            int alive = 0;
            foreach (var a in pool) if (a.Alive) alive++;
            // The ground fills up one at a time, away from where the player stands.
            // It fills at once when the meadow wakes; after that the dead come back one at a time.
            if (alive >= limit) filled = true;
            if (!Summoned && !Exhausted && alive < limit && now >= nextBirth)
            {
                nextBirth = now + (filled ? interval : .25f);
                for (int i = 0; i < 24; i++)
                {
                    float angle = (cursor++) * 2.399963f, reach = radius * (.3f + .55f * Mathf.Repeat(cursor * .618034f, 1));
                    Vector3 p = centre + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * reach;
                    Vector3 away = p - Player.position; away.y = 0;
                    if (away.sqrMagnitude < (filled ? 100 : 36) || !CanStand(p, 1.6f) || Crowded(p)) continue;
                    foreach (var a in pool)
                    {
                        if (a.Alive) continue;
                        a.SpawnFoe(Kind, p, stats, stats.health, Player); born++;
                        break;
                    }
                    break;
                }
            }
            if (PlayerHidden) return;
            foreach (var c in charms)
            {
                if (!c.flying) continue;
                // It bends a little towards the player, so standing still is not an answer but a sidestep is.
                Vector3 want = (Target() - c.t.position).normalized * CharmSpeed;
                c.velocity = Vector3.RotateTowards(c.velocity, want, 1.1f * dt, 0);
                c.t.position += c.velocity * dt;
                c.t.rotation = Quaternion.LookRotation(c.velocity) * Quaternion.Euler(0, 0, now * 260);
                float beat = 1 + .16f * Mathf.Sin(now * 14);
                // It draws in as it closes on the eyes, so it lands as a touch and not as a wall of light.
                float touch = CharmReach * (.6f + .4f * c.size), gap = (c.t.position - Target()).magnitude;
                float close = Mathf.Lerp(.3f, 1f, Mathf.InverseLerp(touch, touch + 2.6f, gap));
                c.t.localScale = Vector3.one * (beat * c.size * close);
                if (c.glow) c.glow.intensity = 1.6f * beat * Mathf.Sqrt(c.size) * close;
                bool spent = now - c.born > CharmLife || c.t.position.y < .05f || !InField(c.t.position);
                if (!spent && gap < touch)
                {
                    var owner = c.owner;
                    Drop(c);
                    if (owner && owner.Alive) Charmed?.Invoke(owner);
                    continue;
                }
                if (spent) Drop(c);
            }
        }

        bool Crowded(Vector3 p)
        {
            foreach (var a in pool)
                if (a.Alive && (a.transform.position - p).sqrMagnitude < 16) return true;
            return false;
        }
    }
}
