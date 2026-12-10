using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    // What the succubus queen does besides throwing charms and striking with the back of her hand.
    // Three turn the floor of her court against the player: a road of thorns where she points, the star
    // itself set alight, and fangs of crystal called down out of the sky. Three are her own: edges of wind
    // thrown off her wings, a dive from the air, and the spell that ends everything, which takes six
    // seconds to wind and spares only whoever stands in the warded point of the star. And two are what
    // she is: a call that draws everyone in the court towards her arms, and a look that takes whoever
    // meets it. Below half her
    // health there is more of each. Every one of them marks the ground before it lands.
    public sealed partial class HollowBoss
    {
        // How far each of them reaches. The court is 24 m from its heart to its rim, and she is as tall as
        // a house: what she throws covers a good part of it.
        // Her wing's edge reaches far, but it is narrow and slow enough to be walked out of: whoever
        // keeps moving round her at a walk is clear of each stroke before it arrives.
        public const float EdgeRange = 32f, EdgeHalf = 16f, EdgeSpeed = 15f;
        public const float DiveRadius = 6.6f, FangRadius = 3.4f, WardRadius = 2.7f;
        public const float ThornLength = 31f, ThornHalf = 3.3f, ThornSpread = 36f;
        // The star's lines burn on past its points by this much, and this far to either side.
        public const float FireBeyond = 5f, FireHalf = 1.15f;
        public const float DoomCast = 6.4f, SpentFor = 5.5f;
        readonly List<Vector3> spots = new List<Vector3>(8);

        Vector3 QueenAt => queen.transform.position;

        // Somewhere she can come down and walk away from: off the shrine, inside the rim, clear of the stones.
        Vector3 OnCourt(Vector3 p)
        {
            Vector3 d = Flat(p - centre); float far = d.magnitude;
            d = far > .01f ? d / far : HuntMap.StarWay(0);
            p = centre + d * Mathf.Clamp(far, 4.6f, HuntMap.Radius - 4.2f);
            for (int k = 0; k < HuntMap.StarPoints; k++)
            {
                Vector3 stone = HuntMap.SealStone(k), off = Flat(p - stone);
                if (off.sqrMagnitude < 3.2f * 3.2f) p = stone + (off.sqrMagnitude > .01f ? off.normalized : -d) * 3.2f;
            }
            return p;
        }

        // ---------------------------------------------------------------- the floor: thorns

        // A hand raised and brought down at the player: a road is marked from her feet the way she
        // points, and a moment later it is a road of thorns for as long as they stand.
        IEnumerator Thorns()
        {
            float t0 = Time.time; var body = queen.Body;
            int lanes = Raged ? 3 : 1; bool laid = false;
            Tell("가시밭  ·  붉은 길에서 벗어나세요", 1.9f);
            Hear("QueenCast", QueenAt + Vector3.up * 4, .9f, 60);
            while (Time.time - t0 < 1.5f)
            {
                float t = Time.time - t0;
                if (t < .36f) queen.TurnTo(Player, 320);
                if (body) body.Perform(FoeAct.Point, t);
                if (!laid && t >= .36f)
                {
                    laid = true;
                    Vector3 aim = Flat(queen.transform.forward).normalized;
                    for (int i = 0; i < lanes; i++)
                    {
                        Vector3 way = Quaternion.Euler(0, (i - (lanes - 1) * .5f) * ThornSpread, 0) * aim;
                        Lane(QueenAt + way * (1.3f * Size), way, ThornLength, ThornHalf, .95f, Raged ? 5f : 4.4f);
                    }
                    Hear("LaneMark", QueenAt + aim * 6, .85f, 50);
                }
                yield return null;
            }
        }

        // ---------------------------------------------------------------- the floor: the star burns

        // Both arms to the sky: the five lines of the star are marked one after another and then stand
        // as walls of fire. Whoever is inside the star has to get out between its arms.
        IEnumerator StarFire()
        {
            float t0 = Time.time; var body = queen.Body; bool lit = false;
            Tell("별의 불길  ·  오망성의 선에서 물러나세요", 2.1f);
            Hear("QueenCast", QueenAt + Vector3.up * 4, .9f, 60, .88f);
            while (Time.time - t0 < 2f)
            {
                float t = Time.time - t0;
                queen.TurnTo(Player, 60);
                if (body) body.Perform(FoeAct.Call, t, Mathf.Clamp01(t - .5f));
                if (!lit && t >= .45f)
                {
                    lit = true;
                    for (int j = 0; j < 5; j++)
                    {
                        Vector3 a = HuntMap.StarTip(Path[j]), b = HuntMap.StarTip(Path[j + 1]), along = (b - a).normalized * FireBeyond;
                        Wall(a - along, b + along, 1.3f + j * .13f, 5.6f - j * .13f, false);
                    }
                    Hear("LaneMark", centre, .85f, 60, .8f);
                }
                yield return null;
            }
        }

        // ---------------------------------------------------------------- the floor: fangs of crystal

        // Called down out of the sky: one where the player stands and the rest round them, each on a ring
        // that fills before it lands.
        IEnumerator Fangs()
        {
            float t0 = Time.time; var body = queen.Body;
            int waves = Raged ? 2 : 1, thrown = 0;
            Tell("수정 낙하  ·  붉은 원 밖으로 피하세요", 1.9f);
            Hear("QueenCast", QueenAt + Vector3.up * 4, .9f, 60, 1.12f);
            float length = 1f + waves * 1.05f;
            while (Time.time - t0 < length)
            {
                float t = Time.time - t0;
                queen.TurnTo(Player, 90);
                if (body) body.Perform(FoeAct.Call, t, .5f + .5f * Mathf.Sin(t * 9));
                if (thrown < waves && t >= .45f + thrown * 1.05f) { Shower(); thrown++; }
                yield return null;
            }
        }

        void Shower()
        {
            Vector3 feet = Player; int count = Raged ? 9 : 7;
            spots.Clear(); spots.Add(feet);
            for (int tries = 0; spots.Count < count && tries < 80; tries++)
            {
                Vector2 r = Random.insideUnitCircle * 11.5f; Vector3 p = feet + new Vector3(r.x, 0, r.y);
                float far = Flat(p - centre).magnitude;
                if (far > HuntMap.Radius - 2.5f || far < 2.8f) continue;
                bool close = false;
                foreach (var s in spots) if ((s - p).sqrMagnitude < 4.1f * 4.1f) { close = true; break; }
                if (!close) spots.Add(p);
            }
            for (int i = 0; i < spots.Count; i++) Fang(spots[i], FangRadius, 1.3f + i * .15f);
            Hear("FangMark", feet + Vector3.up * 2, .9f, 50);
        }

        // ---------------------------------------------------------------- her own: wing scythes

        // Her wings go wide and high. For each stroke a fan is marked towards the player, the wings are
        // drawn back and thrown forward, and an edge of red wind runs out along the fan.
        IEnumerator Scythes()
        {
            var body = queen.Body; float t0 = Time.time;
            int blades = Raged ? 4 : 3; float beat = Raged ? 1.1f : 1.35f;
            Tell("날개 칼날  ·  붉은 부채꼴 밖으로 피하세요", 2.1f);
            Hear("WingSpread", QueenAt + Vector3.up * 4, 1f, 60);
            while (Time.time - t0 < .8f)
            {
                queen.TurnTo(Player, 220);
                if (body) body.Perform(FoeAct.Spread, Time.time - t0, 0);
                yield return null;
            }
            for (int i = 0; i < blades; i++)
            {
                float b0 = Time.time; Vector3 from = QueenAt;
                Vector3 way = Towards(from, Flat(queen.transform.forward).normalized);
                var fan = FanSign(from, way, EdgeRange, EdgeHalf);
                bool sent = false;
                while (Time.time - b0 < beat)
                {
                    float t = (Time.time - b0) / beat;
                    queen.TurnTo(from + way, 420);
                    // Drawn back over most of the beat, thrown forward in a tenth of it, and held there.
                    float power = t < .62f ? -Mathf.SmoothStep(0, 1, t / .62f) : t < .86f ? Mathf.Lerp(-1, 1, Mathf.Clamp01((t - .62f) / .09f)) : Mathf.Lerp(1, 0, (t - .86f) / .14f);
                    if (body) body.Perform(FoeAct.Spread, Time.time - t0, power);
                    // The fan fills while she draws back. As the edge leaves her the whole of it flares
                    // pale and dies away, so that what was marked and what is cut are seen to be one shape.
                    if (fan != null)
                    {
                        if (!sent) SignLook(fan, Blood, Mathf.Clamp01(t / .64f), 1.1f);
                        else
                        {
                            float left = 1 - (t - .66f) / .22f;
                            if (left <= 0) { Release(fan); fan = null; }
                            else SignLook(fan, Faded(Color.Lerp(Blood, Blush, left), left), 1, 1.1f + 1.3f * left);
                        }
                    }
                    if (!sent && t >= .66f)
                    {
                        sent = true;
                        Edge(from, way);
                        Vector3 chest = from + Vector3.up * (2.2f * Size) + way * 1.5f;
                        if (fx) fx.WingEdge(chest, way, Flat(from) + Vector3.up * centre.y, EdgeHalf, EdgeRange, EdgeSpeed);
                        Hear("WingEdge", chest, 1f, 70, Random.Range(.9f, .98f));
                        Jolt(from, .32f);
                    }
                    yield return null;
                }
                if (fan != null) Release(fan);
            }
            float e0 = Time.time;
            while (Time.time - e0 < .45f) { if (body) body.Perform(FoeAct.Spread, Time.time - t0, 0); yield return null; }
        }

        // ---------------------------------------------------------------- her own: the dive

        // She crouches and takes to the air. A ring on the ground follows the player while she hangs
        // there, stops, fills, and she comes down into the middle of it.
        IEnumerator Dive()
        {
            var body = queen.Body; int dives = Raged ? 2 : 1;
            Tell("급강하  ·  붉은 원 밖으로 피하세요", 2.1f);
            for (int n = 0; n < dives; n++)
            {
                float c0 = Time.time;
                while (Time.time - c0 < .32f) { queen.TurnTo(Player, 200); if (body) body.Perform(FoeAct.Land, .1f); yield return null; }
                Vector3 start = QueenAt;
                if (fx) fx.QueenLeap(start);
                Hear("WingBeat", start + Vector3.up * 3, .95f, 70);
                const float high = 9.5f, climb = .75f, locking = .72f, plunge = .26f;
                float hover = n == 0 ? 1.15f : .75f, total = climb + hover + locking, r0 = Time.time;
                Vector3 mark = OnCourt(Player); var ring = RingSign(mark, DiveRadius);
                bool told = false;
                while (Time.time - r0 < total)
                {
                    float t = Time.time - r0, up = 1 - Mathf.Pow(1 - Mathf.Clamp01(t / climb), 3);
                    bool locked = t >= climb + hover;
                    if (body) body.Lift = high * up + Mathf.Sin(t * 5.2f) * .35f * up;
                    if (!locked)
                    {
                        mark = Vector3.Lerp(mark, OnCourt(Player), 1 - Mathf.Exp(-Time.deltaTime * 7));
                        if (body) body.Perform(FoeAct.Soar, t);
                    }
                    else
                    {
                        if (!told) { told = true; Hear("DiveLock", mark + Vector3.up, .8f, 50); }
                        if (body) body.Perform(FoeAct.Dive, t - climb - hover, 0);
                    }
                    // She hangs off to one side of the mark, so the dive comes in on a slant.
                    Vector3 side = Flat(start - mark); side = side.sqrMagnitude > .25f ? side.normalized : -Flat(queen.transform.forward).normalized;
                    queen.Glide(mark + side * 7f, 10f); queen.TurnTo(mark, 300);
                    ring.t.position = mark + Vector3.up * SignLift;
                    SignLook(ring, Blood, locked ? Mathf.Lerp(.5f, 1, (t - climb - hover) / locking) : .5f * t / (climb + hover), locked ? 1.5f : 1f);
                    yield return null;
                }
                float p0 = Time.time, lift0 = body ? body.Lift : high; Vector3 from = QueenAt, way = Flat(mark - from);
                while (Time.time - p0 < plunge)
                {
                    float k = (Time.time - p0) / plunge, e = k * k;
                    queen.Place(Vector3.Lerp(from, mark, e), way);
                    if (body) { body.Lift = lift0 * (1 - e); body.Perform(FoeAct.Dive, 1, k); }
                    yield return null;
                }
                queen.Place(mark, way);
                if (body) body.Lift = 0;
                Release(ring);
                if (fx) fx.DiveSlam(mark, DiveRadius);
                Hear("DiveSlam", mark, 1f, 90);
                Jolt(mark, 1f);
                if (Flat(Player - mark).magnitude <= DiveRadius) Hit(26, mark, 20f, true);
                float l0 = Time.time, down = n == dives - 1 ? 1.3f : .55f;
                while (Time.time - l0 < down) { if (body) body.Perform(FoeAct.Land, Time.time - l0); yield return null; }
            }
        }

        // ---------------------------------------------------------------- her own: the beckoning

        // She opens her arms and calls. For as long as the call lasts everyone in the court is drawn
        // towards her, slower than a walk, and a ring fills on the floor round her feet; when it ends her
        // wings close on whoever is inside. They are hurt and left charmed, walking in to her hand.
        public const float AllureCast = 4.2f;
        float AllureRadius => Raged ? 6.5f : 6f;
        // How hard she pulls, as a share of the player's own walking pace (the walker turns it into
        // metres): strong enough to be dragged by, and still under a walk on the desktop and in the
        // headset alike, so that someone standing right beside her walks out of the ring before it shuts.
        float AllurePull => Raged ? .62f : .6f;
        // Read from the head joint, so it stays on her face whatever the pose has done with her height.
        Vector3 Eyes
        {
            get
            {
                var body = queen.Body;
                if (body && body.Head) return body.Head.position + Vector3.up * (.16f * Size) + queen.transform.forward * (.08f * Size);
                return QueenAt + Vector3.up * (2.1f * Size + (body ? body.Lift : 0));
            }
        }

        IEnumerator Allure()
        {
            var body = queen.Body; float t0 = Time.time, radius = AllureRadius, pull = AllurePull;
            Vector3 at = QueenAt, ground = Flat(at) + Vector3.up * centre.y;
            Tell("유혹  ·  여왕에게 끌려갑니다! 붉은 원 밖에서 버티세요", AllureCast);
            Hear("AllureCall", at + Vector3.up * 4, 1f, 110);
            var ring = RingSign(ground, radius);
            float stream = 0, heart = .7f, tug = 9; bool cued = false;
            while (Time.time - t0 < AllureCast)
            {
                float t = Time.time - t0, p = t / AllureCast;
                queen.TurnTo(Player, 140);
                if (body) body.Perform(FoeAct.Beckon, t, 0);
                SignLook(ring, Blood, p, p > .8f ? 1.5f : 1f);
                // The pull comes on over the first half second, so that nobody is snatched off their feet,
                // and then in tugs with her heart: hardest on the beat, slack between, the same on average.
                tug += Time.deltaTime; heart -= Time.deltaTime;
                float come = Mathf.Clamp01(t / .5f);
                // The breath of each tug is drawn a moment before its beat lands.
                if (!cued && heart <= .17f) { cued = true; Hear("AllureTug", Player + Vector3.up * 1.2f, .75f * come, 30); }
                if (heart <= 0)
                {
                    heart = .42f; tug = 0; cued = false;
                    // Each tug is felt: in the hands in a headset, in the view on the desktop.
                    Jolt(Player, .1f * come);
                    if (fx)
                    {
                        fx.AllureHeart(at + Vector3.up * (1.55f * Size) + queen.transform.forward * (.7f * Size));
                        fx.AllureTug(ground, Player + Vector3.up * centre.y);
                    }
                }
                // In a headset the pull is even, and the same on average: a view that lurches makes people
                // ill, so there the tugs are left to the hands and the ears.
                if (Lure != null) Lure(at, pull * (Even ? .95f : .7f + .9f * Mathf.Exp(-tug / .12f)) * come);
                if (fx)
                {
                    stream -= Time.deltaTime;
                    if (stream <= 0) { stream = .035f; fx.AllureStream(ground, Player, radius, p); }
                }
                yield return null;
            }
            Release(ring);
            float c0 = Time.time; bool shut = false;
            while (Time.time - c0 < 1.2f)
            {
                float c = Time.time - c0;
                if (body) body.Perform(FoeAct.Beckon, AllureCast + c, Mathf.Clamp01(c / .14f) * Mathf.Clamp01((1.2f - c) / .35f));
                if (!shut && c >= .1f)
                {
                    shut = true;
                    bool caught = Flat(Player - at).magnitude <= radius;
                    Vector3 chest = at + Vector3.up * (1.5f * Size);
                    if (fx) fx.AllureClose(ground, radius, chest, caught);
                    Hear("AllureClose", chest, 1f, 80);
                    Jolt(at, .45f);
                    if (caught)
                    {
                        Hit(24, at, 0, true);
                        if (Enthral != null) Enthral(at, 1.1f, 0);
                    }
                }
                yield return null;
            }
        }

        // ---------------------------------------------------------------- her own: the look

        // She rises a little and looks straight at the player. Whoever is still looking back at her when
        // the look lands is charmed: hurt, and walked across the court to her hand. The way out of it is
        // not to move at all but to turn away, and whoever does leaves her staring at nothing, open.
        public const float GazeCast = 2.6f, GazeBlind = 80f;

        // Whether the player's eyes are on her: within GazeBlind degrees of the way to her, on the level.
        bool Meeting()
        {
            if (Sight == null || !queen) return false;
            Vector3 see = Flat(Sight()), to = Flat(QueenAt) - Player;
            return see.sqrMagnitude > 1e-4f && to.sqrMagnitude > .01f && Vector3.Angle(see, to) < GazeBlind;
        }

        IEnumerator Gaze()
        {
            var body = queen.Body; float t0 = Time.time, glint = .25f, hold = Raged ? 2.5f : 2f;
            Tell("매혹의 시선  ·  여왕에게서 고개를 돌리세요!", GazeCast);
            Hear("GazeOpen", Eyes, 1f, 110);
            var ring = Borrow(GlowRing, ringMesh, glowLook); loose.Add(ring);
            var line = Borrow(GlowStrip, strip, glowLook); loose.Add(line);
            ring.t.localScale = line.t.localScale = Vector3.zero;
            while (Time.time - t0 < GazeCast)
            {
                float t = Time.time - t0, p = t / GazeCast;
                queen.TurnTo(Player, 300);
                if (body) { body.Lift = 1.1f * Mathf.SmoothStep(0, 1, t / .6f); body.Perform(FoeAct.Gaze, t, p); }
                bool met = Meeting();
                Vector3 feet = Player + Vector3.up * centre.y, from = Flat(QueenAt) + Vector3.up * centre.y, way = feet - from; float far = way.magnitude;
                // A ring under the player's own feet says which it is: red and closing while their eyes
                // are on her, pale and still once they are off.
                float wide = met ? Mathf.Lerp(2.6f, 1.3f, p) : 1.7f;
                ring.t.position = feet + Vector3.up * SignLift; ring.t.localScale = new Vector3(wide, 1, wide);
                GlowLook(ring, met ? Faded(Blood, .5f + .5f * p) : Faded(Pale, .7f), met ? 1.2f : 1.6f);
                // The look itself lies along the floor between them, and stops short of the player.
                float reach = far - 3.8f;
                Show(line, reach > 1f);
                if (reach > 1f)
                {
                    way /= far;
                    line.t.SetPositionAndRotation(from + way * 1.2f + Vector3.up * SignLift, Quaternion.LookRotation(way));
                    line.t.localScale = new Vector3(.22f + .3f * p, 1, reach);
                    GlowLook(line, Faded(met ? Rose : Blush, (.25f + .6f * p) * (met ? 1 : .45f)), 1.6f);
                }
                glint -= Time.deltaTime;
                if (glint <= 0 && fx) { glint = Mathf.Lerp(.5f, .16f, p); fx.GazeGlint(Eyes, p); }
                yield return null;
            }
            Show(line, true); Release(ring); Release(line);
            Vector3 eye = Eyes;
            if (Meeting())
            {
                Vector3 head = Player + Vector3.up * (centre.y + 1.3f), back = eye - head;
                if (fx) fx.GazeTake(eye, head + back.normalized * Mathf.Min(3f, back.magnitude * .5f));
                Hear("GazeCaught", eye, 1f, 110);
                Jolt(Player, .3f);
                if (Enthral != null) Enthral(QueenAt, hold, Raged ? 16 : 12);
                // She holds out her hand while they come.
                float h0 = Time.time;
                while (Time.time - h0 < hold)
                {
                    queen.TurnTo(Player, 200);
                    if (body) { body.Lift = Mathf.MoveTowards(body.Lift, 0, 1.2f * Time.deltaTime); body.Perform(FoeAct.Beckon, 1.2f + Time.time - h0, 0); }
                    yield return null;
                }
            }
            else
            {
                if (fx) fx.GazeBreak(eye);
                Hear("GazeMissed", eye, 1f, 80);
                Tell("시선을 피했습니다  ·  여왕이 빈틈을 보입니다", 2.2f);
                queen.Frail = 1.3f;
                float s0 = Time.time;
                while (Time.time - s0 < 1.9f)
                {
                    if (body) { body.Lift = Mathf.MoveTowards(body.Lift, 0, 1.5f * Time.deltaTime); body.Perform(FoeAct.Spent, Time.time - s0); }
                    yield return null;
                }
                queen.Frail = 1;
            }
            if (body) body.Lift = 0;
        }

        // ---------------------------------------------------------------- her own: the end of all charm

        // The one that kills. She takes her place in the air over the shrine and the star is drawn again
        // line by line, a toll of the bell for each; one point of it is warded in pale light. When the
        // star closes, everyone outside that point dies. It empties her: she comes down and can do
        // nothing for a while, and is hurt more easily.
        IEnumerator Doom()
        {
            dooms++; Dooming = true;
            var body = queen.Body;
            ground.DropCharms();
            Tell("매혹의 종언  ·  하얗게 빛나는 문양 안으로 피하세요!", DoomCast);
            Hear("DoomCall", centre + Vector3.up * 5, 1f, 100);
            int ward = PickWard();
            WardOn(ward);
            float t0 = Time.time; const float high = 5.2f;
            while (Time.time - t0 < 1.2f)
            {
                float k = (Time.time - t0) / 1.2f;
                queen.Glide(centre, 15f); queen.TurnTo(Player, 200);
                if (body) { body.Lift = high * Mathf.SmoothStep(0, 1, k); body.Perform(FoeAct.Soar, k); }
                yield return null;
            }
            queen.Place(centre, Towards(centre, Flat(queen.transform.forward).normalized));
            float c0 = Time.time; int tolled = 0; bool closed = false;
            while (Time.time - c0 < DoomCast)
            {
                float c = Time.time - c0, p = c / DoomCast;
                queen.TurnTo(Player, 50);
                if (body) { body.Lift = high + Mathf.Sin(c * 1.7f) * .25f; body.Perform(FoeAct.Reign, c, p); }
                while (tolled < 5 && c >= .3f + tolled * 1.02f)
                {
                    DoomLine(tolled);
                    Hear("DoomToll", centre + Vector3.up * 2, 1f, 100, 1 + tolled * .07f);
                    Jolt(centre, .2f + .06f * tolled);
                    tolled++;
                }
                if (!closed && c >= DoomCast - .95f) { closed = true; doomRingAt = Time.time; Hear("DoomRise", centre + Vector3.up * 2, 1f, 100); }
                sealWant = 2 + 3 * p;
                yield return null;
            }
            Vector3 safe = HuntMap.StarTip(ward);
            bool spared = Flat(Player - safe).magnitude <= WardRadius;
            if (fx) fx.DoomBurst(centre, HuntMap.Radius + 3, safe, WardRadius);
            Hear("DoomBurst", centre + Vector3.up * 2, 1f, 140);
            Jolt(centre, 1f);
            ClearDoom(); WardOff(); sealWant = Raged ? 2.3f : 1.7f; Dooming = false;
            if (!spared) { Hit(99999, centre, 0, false); if (!ground.Running) yield break; }
            else Tell("종언을 버텨냈습니다  ·  여왕이 탈진했습니다  ·  지금이 기회!", 3.6f);
            Vector3 spot = centre + Towards(centre, HuntMap.StarWay(0)) * 6.5f; float d0 = Time.time;
            while (Time.time - d0 < 1.2f)
            {
                float k = (Time.time - d0) / 1.2f;
                queen.Glide(spot, 8f);
                if (body) { body.Lift = high * (1 - Mathf.SmoothStep(0, 1, k)); body.Perform(FoeAct.Spent, k); }
                yield return null;
            }
            if (body) body.Lift = 0;
            queen.Frail = 1.5f;
            float s0 = Time.time;
            while (Time.time - s0 < SpentFor) { if (body) body.Perform(FoeAct.Spent, Time.time - s0); yield return null; }
            queen.Frail = 1;
        }

        // The warded point is never the one the player is nearest to, nor the one furthest from them.
        int PickWard()
        {
            Vector3 feet = Player;
            var order = new List<int> { 0, 1, 2, 3, 4 };
            order.Sort((a, b) => Flat(feet - HuntMap.StarTip(a)).sqrMagnitude.CompareTo(Flat(feet - HuntMap.StarTip(b)).sqrMagnitude));
            return order[Random.Range(1, 4)];
        }
    }
}
