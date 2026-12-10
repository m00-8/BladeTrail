using UnityEngine;

namespace BladeTrail
{
    // Headshots with the archer's skills. A skill's arrow that goes through a foe's head does that foe
    // twice the harm, as a plain arrow does (TrailWalker.HeadBonus):
    //  1 the piercing shot: every foe whose head its shaft goes through;
    //  2 the storm: the foe whose head the lead arrow was loosed at, from whichever shaft or blast of
    //    the fan finds it;
    //  3 the rain: the foe whose head its arch comes down through, on the first of the three blows the
    //    rain brings it (the whole rain's worth over again, so the three still add up to double);
    //  4 the great arrow: the foe, or the guardian, it runs into, if it went in through the head.
    // Slimes have no head. The warrior's skills are not arrows and have none of this.
    // The harm goes to the walker already doubled; the walker writes it up as a headshot (Headed).
    public sealed partial class TrailSkills
    {
        public delegate bool Skull(out Vector3 at, out float size);
        // The guardian's head, where there is one to find (TrailArchery).
        public Skull GuardianHead;

        // True while a blow is being given that went through its foe's head; where that head was, how
        // big it is, and which skill did it (0 to 3).
        public bool Headed { get; private set; }
        public Vector3 HeadAt { get; private set; }
        public float HeadSize { get; private set; }
        public int HeadSkill { get; private set; }

        // How much thicker than a line each shaft is taken to be at a head.
        const float HeadPierce = .08f, HeadRain = .1f, HeadGiant = .2f;

        // The foe whose head the aim was on as a skill is let go (set by the walker just before the
        // cast, from what the aim meets first); each skill takes it for its own as it starts.
        FieldSlime aimedHead; bool aimedBossHead;
        FieldSlime pierceSkull, stormSkull, rainSkull, giantSkull;
        bool pierceSkullBoss, stormSkullBoss, rainSkullBoss, giantSkullBoss;
        Vector3 pierceNock;

        public void AimedAt(FieldSlime foe, bool guardian) { aimedHead = foe; aimedBossHead = guardian; }
        void TakeAim(out FieldSlime foe, out bool boss) { foe = aimedHead; boss = aimedBossHead; aimedHead = null; aimedBossHead = false; }

        // What going through the head adds to a blow of `power`.
        static int Bonus(int power) { return Mathf.RoundToInt(power * (TrailWalker.HeadBonus - 1)); }

        // Gives a foe its blow; with `head` over nothing it went through the head, and that much is added.
        bool Smite(FieldSlime s, int power, int head, int skill)
        {
            if (HitSlime == null || !s) return false;
            Vector3 at = default; float size = 0;
            if (head <= 0 || !s.HeadAim(out at, out size)) return HitSlime(s, power);
            Headed = true; HeadAt = at; HeadSize = size; HeadSkill = skill;
            try { return HitSlime(s, power + head); }
            finally { Headed = false; }
        }

        // The same on the guardian: through its armour whole when it is the blow that sunders it.
        int SmiteGuardian(int power, int head, bool sunder, int skill)
        {
            System.Func<int, int> blow = sunder && Sunder != null ? Sunder : HitGuardian;
            if (blow == null) return 0;
            Vector3 at = default; float size = 0;
            if (head <= 0 || GuardianHead == null || !GuardianHead(out at, out size)) return blow(power);
            Headed = true; HeadAt = at; HeadSize = size; HeadSkill = skill;
            try { return blow(power + head); }
            finally { Headed = false; }
        }

        // Whether a shaft at `from` flying along `way` goes through a ball: no further than `reach`
        // ahead of it, nor more than `behind` back along the way it came.
        static bool Through(Vector3 from, Vector3 way, Vector3 centre, float radius, float behind, float reach)
        {
            float along = Vector3.Dot(centre - from, way);
            if (along < -behind - radius || along > reach + radius) return false;
            return (from + way * along - centre).sqrMagnitude <= radius * radius;
        }

        bool HeadOn(FieldSlime s, Vector3 from, Vector3 way, float thick, float behind, float reach)
        {
            return s && s.HeadAim(out Vector3 at, out float size) && Through(from, way, at, size + thick, behind, reach);
        }

        bool GuardianHeadOn(Vector3 from, Vector3 way, float thick, float behind, float reach)
        {
            return GuardianHead != null && GuardianHead(out Vector3 at, out float size) && Through(from, way, at, size + thick, behind, reach);
        }

        // 1: the piercing shot has gone through a head if its line does, between the string it left and
        // where its point is now (or a little way on, unless it has just stopped).
        int PierceHead(FieldSlime s, bool stopped)
        {
            if (s == pierceSkull) return Bonus(wavePower);
            float length = pierce != null ? pierce.length : Shaft;
            Vector3 point = wavePos + waveDir * length;
            return HeadOn(s, point, waveDir, HeadPierce, Vector3.Dot(point - pierceNock, waveDir), stopped ? 0 : 4f) ? Bonus(wavePower) : 0;
        }

        int PierceBossHead(bool stopped)
        {
            if (pierceSkullBoss) return Bonus(wavePower);
            float length = pierce != null ? pierce.length : Shaft;
            Vector3 point = wavePos + waveDir * length;
            return GuardianHeadOn(point, waveDir, HeadPierce, Vector3.Dot(point - pierceNock, waveDir), stopped ? 0 : 4f) ? Bonus(wavePower) : 0;
        }

        // 3: how the rain's shaft leaves the string, aimed along `aim`: never straight up or straight down.
        static Vector3 RainLoose(Vector3 aim, Vector3 feet, Vector3 nock, out Vector3 ahead)
        {
            ahead = aim; ahead.y = 0;
            if (ahead.sqrMagnitude < 1e-4f) { ahead = nock - feet; ahead.y = 0; }
            ahead = ahead.sqrMagnitude < 1e-4f ? Vector3.forward : ahead.normalized;
            float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(aim.normalized.y, -1f, 1f)) * Mathf.Rad2Deg, -75f, 75f) * Mathf.Deg2Rad;
            return (ahead * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch)) * RainShot;
        }

        // What the rain's shaft would come down on, loosed now along `aim`: the foe, or the guardian, its
        // arch meets first, and whether it goes on through that one's head. False when it meets none.
        public bool RainSight(Vector3 aim, Vector3 feet, Vector3 nock, out FieldSlime foe, out bool guardian, out bool head)
        {
            foe = null; guardian = false; head = false;
            Vector3 v = RainLoose(aim, feet, nock, out _), at = nock + v.normalized * Shaft;
            const float step = 1f / 60f;
            for (float t = 0; t < 4f; t += step)
            {
                v.y -= RainGravity * step;
                Vector3 next = at + v * step;
                if (Meet(at, next, feet.y, t > .05f, out foe, out guardian, out Vector3 point, out _))
                {
                    if (!foe && !guardian) return false;
                    Vector3 way = v.normalized;
                    head = foe ? HeadOn(foe, point, way, HeadRain, .5f, foe.AimSize * 2 + 1.5f) : GuardianHeadOn(point, way, HeadRain, .5f, 3f);
                    return true;
                }
                at = next;
            }
            return false;
        }
    }
}
