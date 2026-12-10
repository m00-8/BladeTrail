using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    // The archer's own arrows, loosed by hand (TrailArchery), are not skills, but they are dressed and
    // struck here so they share the skills' earth and light at a smaller size: a faint wake behind every
    // shaft, a small blaze and a short streak on a focused shot (well under the storm's shafts), splinters
    // and a puff off the hide where one goes home, and earth kicked up where one goes in the ground.
    public sealed partial class TrailSkills
    {
        // A focused shot burns at half the storm's side shafts, its streak half as wide and short.
        const float FocusHeat = .45f, FocusStreak = .16f, FocusWidth = .07f;

        sealed class Escort
        {
            public Transform shaft, flame, halo;
            public MeshRenderer flameR, haloR;
            public TrailRenderer wake, streak;
            public Vector3 from;
            public float heat, cooled = -1, seed, length;
        }
        readonly List<Escort> escorts = new List<Escort>();

        Escort Dress(Transform shaft)
        {
            foreach (var e in escorts) if (e.shaft == shaft) return e;
            var made = new Escort { shaft = shaft, length = Shaft * shaft.lossyScale.z };
            made.wake = Wake(shaft, "Wake");
            escorts.Add(made);
            return made;
        }

        Escort Dressed(Transform shaft)
        {
            if (shaft) foreach (var e in escorts) if (e.shaft == shaft) return e;
            return null;
        }

        // A hand-loosed arrow leaves the string at `nock`. Every one draws its faint wake; a focused one
        // kindles a couple of metres off the string, never in front of the eyes, and burns small.
        public void ArrowAway(Transform shaft, Vector3 nock, bool focused)
        {
            if (!shaft) return;
            var e = Dress(shaft);
            e.from = nock; e.cooled = -1; e.seed = Random.value * 10;
            e.wake.time = .16f; e.wake.widthMultiplier = focused ? .016f : .012f; e.wake.Clear(); e.wake.emitting = true;
            if (!focused) { Snuff(e); if (e.streak) e.streak.Clear(); return; }
            if (!e.flame)
            {
                e.flame = Hold("Arrow • flame", comet); e.flameR = e.flame.GetComponent<MeshRenderer>();
                e.halo = Hold("Arrow • halo", disc); e.haloR = e.halo.GetComponent<MeshRenderer>();
                e.streak = Streak(shaft, Shaft * .9f);
            }
            e.heat = FocusHeat;
            e.streak.time = FocusStreak; e.streak.widthMultiplier = FocusWidth; e.streak.Clear(); e.streak.emitting = false;
            Shine(e.streak, Gold, 1.1f);
        }

        // An arrow through a foe's head: a red reticle shuts on the spot, a thin ring closing to the size
        // of the head (`size`) and four ticks driven in to it. A mark, not a burst, and left out when the
        // head is right before the eyes.
        public void HeadStruck(Vector3 at, float size)
        {
            if (view && (view.position - at).sqrMagnitude < 2.5f * 2.5f) return;
            Color red = new Color(1f, .16f, .12f, 1);
            Quaternion face = ToEye(at);
            Emit(thinRing, at, face, Vector3.one * size * 3f, Vector3.one * size, red, .2f).fade = .5f;
            Emit(thinRing, at, face, Vector3.one * size, Vector3.one * size * 1.12f, Alpha(red, .9f), .34f, .18f).fade = 1.4f;
            Vector3 to = view ? (view.position - at).normalized : Vector3.back;
            Vector3 right = Vector3.Cross(Vector3.up, to);
            right = right.sqrMagnitude < 1e-4f ? Vector3.right : right.normalized;
            Vector3 up = Vector3.Cross(to, right);
            for (int i = 0; i < 4; i++)
            {
                Vector3 out_ = i == 0 ? right : i == 1 ? -right : i == 2 ? up : -up;
                var tick = Emit(needle, at + out_ * size * 3.2f, Quaternion.LookRotation(-out_, to), new Vector3(.05f, .05f, size * 1.1f), new Vector3(.03f, .03f, size * .8f), red, .22f);
                // Driven in until its point is on the ring, and gone.
                tick.velocity = -out_ * (size * 1.4f / .22f); tick.fade = 1.5f;
            }
        }

        // It has struck: its wake and streak end there and its blaze cools. `body` when it went into a
        // foe (splinters and a puff off the hide), otherwise into the ground (earth); `way` the way it
        // was flying. A focused shot goes off hot where it lands, small beside the skills' blows.
        public void ArrowStruck(Transform shaft, Vector3 point, Vector3 way, bool body, bool focused)
        {
            var e = Dressed(shaft);
            if (e != null)
            {
                e.wake.emitting = false;
                if (e.streak) e.streak.emitting = false;
                if (e.heat > 0 && e.cooled < 0) e.cooled = Time.time;
            }
            way = way.sqrMagnitude > 1e-6f ? way.normalized : Vector3.forward;
            Vector3 flat = new Vector3(way.x, 0, way.z);
            if (body)
            {
                Thud(point, focused, way);
                Hear(focused ? "ThunkHeavy" : "Thunk", point, focused ? 1f : .85f, 18f);
            }
            else
            {
                float size = focused ? .62f : .42f, slant = flat.magnitude;
                Kick(point, size);
                if (slant > .3f) Spray(point, flat / slant, size * slant);
                Hear("Thud", point, .75f, 14f);
            }
            if (!focused) return;
            float near = Mathf.Clamp01((Vector3.Distance(point, e != null ? e.from : point) - 2f) / 8f), glare = Mathf.Lerp(.35f, 1f, near);
            Flare(point, .75f * glare, Gold, .1f);
            Sparks(point, 9, 7f, way);
            Glow(point + Vector3.up * .3f, Fire, 1.4f, 4f, .2f);
        }

        // Every frame of a focused arrow's blaze, the way a skill shaft's burns (Blaze), smaller.
        void Escorts(float now)
        {
            for (int i = 0; i < escorts.Count; i++)
            {
                var e = escorts[i];
                if (e.heat <= 0) continue;
                if (!e.shaft || !e.shaft.gameObject.activeInHierarchy) { Snuff(e); continue; }
                float hot = e.cooled < 0 ? 1 : 1 - (now - e.cooled) / BlazeCool;
                if (hot <= 0) { Snuff(e); continue; }
                Vector3 fwd = e.shaft.forward, tip = e.shaft.position + fwd * e.length;
                float kindle = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.8f, 2.6f, Vector3.Distance(tip, e.from)));
                if (e.cooled < 0 && kindle > .35f && !e.streak.emitting) e.streak.emitting = true;
                float flicker = 1 + .13f * Mathf.Sin(now * 57f + e.seed) + .08f * Mathf.Sin(now * 31f + e.seed * 3);
                float size = e.heat * kindle * Mathf.Lerp(.35f, 1f, hot) * flicker;
                bool show = size > .01f;
                e.flame.gameObject.SetActive(show); e.halo.gameObject.SetActive(show);
                if (!show) continue;
                float len = .95f * size;
                e.flame.SetPositionAndRotation(tip - fwd * len * .82f, e.shaft.rotation);
                e.flame.localScale = new Vector3(.17f * size, .17f * size, len);
                Shine(e.flameR, Alpha(Color.Lerp(WhiteHot, Gold, .3f), .95f * hot), .9f);
                e.halo.SetPositionAndRotation(tip, ToEye(tip));
                e.halo.localScale = Vector3.one * .5f * size;
                Shine(e.haloR, Alpha(Gold, .5f * hot), 1.4f);
            }
        }

        void Snuff(Escort e)
        {
            e.heat = 0;
            if (e.flame) { e.flame.gameObject.SetActive(false); e.halo.gameObject.SetActive(false); }
            if (e.streak) e.streak.emitting = false;
        }

        void ClearEscorts()
        {
            foreach (var e in escorts) { Snuff(e); if (e.wake) e.wake.emitting = false; }
        }
    }
}
