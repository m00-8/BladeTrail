using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    // With the bow of cleansing in hand the archer's light is sapphire where it was gold. Nothing else about
    // a skill changes: the shafts, their flight, what they do and what they throw up are the same, and only
    // the colours are turned on their way to the screen (Dye), at the few places every colour goes through:
    // a piece as it is toned, a thing painted, a light given its colour, the light in the arrow on the
    // string, and the lines that keep the colours they were made with (Burn).
    public sealed partial class TrailSkills
    {
        bool purified;
        // Set by the walker for as long as the bow of cleansing is the archer's bow.
        public bool Purified
        {
            get { return purified; }
            set { if (purified == value) return; purified = value; Redye(); }
        }

        // The colour of fire turned to the colour of sapphire: what was red in it is blue and what was blue
        // red, and a little of the red goes to the green, so the white-hot middle of a flame is an icy white,
        // its gold a clear blue-green and its deepest orange a deep blue. Only a colour of fire is turned,
        // one in which red leads, then green, then blue: the red that marks a wound stays red, and white and
        // grey have nothing to turn. With `vivid`, earth and dust are left as they are as well, by how
        // little colour they have.
        public static Color Sapphire(Color c, bool vivid = false)
        {
            float span = c.r - c.b;
            if (span <= .02f || c.g > c.r || c.g < c.b) return c;
            float weight = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(6f, 14f, 60f * (c.g - c.b) / span));
            if (vivid) weight *= Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.28f, .42f, span / Mathf.Max(.001f, c.r)));
            if (weight <= 0) return c;
            return Color.Lerp(c, new Color(c.b, c.g + (c.r - c.g) * .15f, c.r, c.a), weight);
        }

        Color Dye(Color c, bool vivid = false) { return purified ? Sapphire(c, vivid) : c; }

        // A line that keeps the colours it is made with, and those colours as they were given.
        sealed class Dyed { public TrailRenderer trail; public LineRenderer line; public GradientColorKey[] keys; public GradientAlphaKey[] alphas; }
        readonly List<Dyed> dyed = new List<Dyed>();

        // Gives a streak or a drawn line the colours it burns through, and remembers them so they can be
        // turned when the bow changes.
        void Burn(TrailRenderer trail, LineRenderer line, GradientColorKey[] keys, GradientAlphaKey[] alphas)
        {
            var d = new Dyed { trail = trail, line = line, keys = keys, alphas = alphas };
            dyed.Add(d);
            Colour(d);
        }

        void Colour(Dyed d)
        {
            var keys = (GradientColorKey[])d.keys.Clone();
            for (int i = 0; i < keys.Length; i++) keys[i].color = Dye(keys[i].color);
            var burn = new Gradient();
            burn.SetKeys(keys, d.alphas);
            if (d.trail) d.trail.colorGradient = burn;
            if (d.line) d.line.colorGradient = burn;
        }

        // ---------------------------------------------------------------- the bow's own light

        static readonly Color Azure = new Color(.3f, .78f, 1f, 1), Ice = new Color(.86f, .97f, 1f, 1), Depth = new Color(.1f, .42f, 1f, 1);

        // The bow of cleansing called on (TrailWalker.Rite): its light leaves the halo as a small star of
        // fine rays, two rings cut in the air that open round the bow, and thin lines thrown on the way the
        // bow points. None of it is a glare: it is in the archer's own hand. Shown to the seal (`wake`),
        // lines of it go to the star on the ground at `seal`, where rings run out over the paving, a crown
        // of blades stands up and a thin pillar climbs.
        public void Cleanse(Vector3 halo, Vector3 way, bool wake, Vector3 seal)
        {
            way = way.sqrMagnitude < 1e-4f ? Vector3.forward : way.normalized;
            Star(halo, .22f, Alpha(Ice, .7f), .35f);
            Halo(halo, .2f, Alpha(Azure, .22f), .45f);
            HairBoom(halo, way, 1.3f, Alpha(Azure, .9f), .5f);
            HairBoom(halo, way, 2.1f, Alpha(Depth, .7f), .7f, .08f);
            Lance(halo + way * .25f, way, 7, 2f, 14f, Azure, .4f);
            Glow(halo + way * .4f, Azure, 1.6f, 6f, .6f);
            if (!wake) return;
            // Clear of the court's paving, which lies over anything drawn right on the ground.
            Vector3 ground = seal + Vector3.up * .15f, to = ground + Vector3.up * .6f - halo;
            float far = to.magnitude;
            if (far > .5f) Lance(halo + to / far * .4f, to / far, 12, Mathf.Min(far, 14f) * .7f, 4f, Ice, .55f);
            Hairline(ground, 9f, Alpha(Azure, .95f), 1.1f, .1f);
            Hairline(ground, 15f, Alpha(Depth, .8f), 1.6f, .25f);
            Score(ground, 7f, Alpha(Azure, .85f), 1.1f, .1f);
            Crown(ground, 2.6f, 3.2f, Alpha(Ice, .85f), .9f, .12f);
            Pillar(ground, 10f, .45f, Alpha(Azure, .8f), .9f);
        }

        void Redye()
        {
            for (int i = dyed.Count - 1; i >= 0; i--)
            {
                if (!dyed[i].trail && !dyed[i].line) { dyed.RemoveAt(i); continue; }
                Colour(dyed[i]);
            }
            if (giantLight) giantLight.color = Dye(GiantGlow);
        }
    }
}
