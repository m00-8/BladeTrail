using UnityEngine;

namespace BladeTrail
{
    // The bursts of the succubus queen's court (HollowBoss), made from the same pieces of light the skills
    // are: thin rings, needles, stars and splinters in her red, never a soft ball. What stays on the floor
    // (signs, fire, thorns) is HollowBoss.Draw.cs; these are the moments things catch, break and land.
    public sealed partial class TrailSkills
    {
        static readonly Color Gore = new Color(1f, .14f, .15f, 1), Rosy = new Color(1f, .3f, .42f, 1), Blushed = new Color(1f, .8f, .78f, 1), Wardlight = new Color(1f, .95f, .8f, 1);
        float hexNext;

        // Needles of light thrown out of a point, each drawn out along its way. `up` is how far they are
        // tipped towards the sky, `lean` a way they are thrown on.
        void HexRays(Vector3 at, int count, float length, Color colour, float life, float up = .3f, Vector3 lean = default, float delay = 0)
        {
            float w = .045f * Mathf.Sqrt(length);
            for (int i = 0; i < count; i++)
            {
                float turn = i * 2.39996f + Random.Range(-.25f, .25f);
                Vector3 way = (new Vector3(Mathf.Cos(turn), Random.Range(-.25f, .5f) + up, Mathf.Sin(turn)) + lean).normalized;
                float len = length * Random.Range(.55f, 1f);
                var p = Emit(needle, at, Quaternion.LookRotation(way), new Vector3(w, w, len * .12f), new Vector3(w * .3f, w * .3f, len), colour, life * Random.Range(.75f, 1f), delay);
                p.fade = 1.2f; p.velocity = way * len * 1.1f;
            }
        }

        // Sparks: small needles that fly, fall and point the way they are going.
        void HexSparks(Vector3 at, int count, float speed, Color a, Color b, float life, Vector3 lean = default, float delay = 0, float size = 1)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 way = (Random.onUnitSphere + Vector3.up * .7f + lean).normalized;
                var p = Emit(needle, at + way * .1f, Quaternion.LookRotation(way), new Vector3(.04f, .04f, .55f) * size, new Vector3(.012f, .012f, .2f) * size, i % 3 == 0 ? b : a, life * Random.Range(.6f, 1f), delay);
                p.velocity = way * speed * Random.Range(.5f, 1f); p.gravity = 9f; p.align = true; p.fade = .8f;
            }
        }

        // A four-pointed star of light, face on to the eye, with a small hard glare at its middle.
        void HexStar(Vector3 at, float size, Color colour, float life = .16f, float delay = 0)
        {
            Halo(at, size * .7f, Alpha(colour, .55f), life * 1.5f, delay);
            Halo(at, size * .2f, Alpha(Blushed, 1f), life, delay);
            Vector3 to = view ? view.position - at : Vector3.back;
            to = to.sqrMagnitude < 1e-6f ? Vector3.back : to.normalized;
            Vector3 right = Vector3.Cross(Vector3.up, to);
            right = right.sqrMagnitude < 1e-4f ? Vector3.right : right.normalized;
            Vector3 up = Vector3.Cross(to, right);
            for (int s = -1; s <= 1; s += 2)
            {
                Emit(needle, at, Quaternion.LookRotation(right * s, to), new Vector3(.06f, .06f, .35f) * size, new Vector3(.02f, .02f, 1.5f) * size, colour, life, delay).fade = 1.3f;
                Emit(needle, at, Quaternion.LookRotation(up * s, to), new Vector3(.06f, .06f, .3f) * size, new Vector3(.02f, .02f, 1.1f) * size, colour, life * .85f, delay).fade = 1.3f;
            }
        }

        // Cracks of red light run out over the floor from a blow, each with a branch, and glow on.
        void HexCracks(Vector3 ground, int count, float reach, float life)
        {
            Vector3 low = ground + Vector3.up * .1f;
            for (int i = 0; i < count; i++)
            {
                float a = (i + Random.Range(-.35f, .35f)) * Mathf.PI * 2 / count, len = reach * Random.Range(.55f, 1f), d = i * .01f;
                Vector3 way = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var c = Emit(needle, low + way * .3f, Quaternion.LookRotation(way), new Vector3(.1f, .01f, len * .2f), new Vector3(.15f, .01f, len), Alpha(i % 3 == 0 ? Blushed : Gore, .95f), life, d);
                c.fade = .9f; c.soft = .8f;
                Vector3 fork = Quaternion.AngleAxis(Random.Range(24f, 40f) * (i % 2 == 0 ? 1 : -1), Vector3.up) * way;
                var b = Emit(needle, low + way * (.3f + len * Random.Range(.35f, .6f)), Quaternion.LookRotation(fork), new Vector3(.06f, .01f, len * .1f), new Vector3(.09f, .01f, len * .4f), Alpha(Gore, .85f), life * .85f, d + .03f);
                b.fade = .9f; b.soft = .8f;
            }
        }

        // Thin shafts of light standing in a ring, leaning out a little: a crown round where a blow landed.
        void HexCrown(Vector3 ground, float radius, int count, float height, Color colour, float life, float delay = 0)
        {
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2 / count;
                Vector3 way = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var p = Emit(beam, ground + way * radius, Quaternion.FromToRotation(Vector3.up, (Vector3.up + way * .22f).normalized), new Vector3(.3f, height * .15f, .3f), new Vector3(.06f, height * (i % 2 == 0 ? 1 : .62f), .06f), colour, life * (i % 2 == 0 ? 1 : .8f), delay + i * .006f);
                p.fade = 1.2f;
            }
        }

        // ---------------------------------------------------------------- the seal

        // A point of the star catches: fire jumps in the two braziers beside it and a ring runs out over
        // the floor. Nothing of it stands on the point itself, where the player is.
        public void SealCatch(Vector3 tip, Vector3 left, Vector3 right, int step)
        {
            Vector3 low = tip + Vector3.up * .1f;
            Shockwave(low, 3.2f + .35f * step, Alpha(Gore, .9f), .45f);
            Shockwave(low, 5.2f + .6f * step, Alpha(Blushed, .55f), .6f, .07f);
            for (int s = 0; s < 2; s++)
            {
                Vector3 bowl = (s == 0 ? left : right) + Vector3.up * (HollowBoss.BrazierTall + .1f);
                HexStar(bowl + Vector3.up * .3f, 1.1f, Rosy, .14f);
                HexSparks(bowl, 9, 4.5f, Gore, Blushed, .7f, Vector3.up * .8f);
                Emit(needle, bowl, Quaternion.LookRotation(Vector3.up), new Vector3(.3f, .3f, .5f), new Vector3(.07f, .07f, 3.4f), Alpha(Rosy, .9f), .32f).fade = 1.2f;
            }
            Glow(tip + Vector3.up * .5f, Gore, 2.2f, 8f, .5f);
        }

        public void SealFizzle(Vector3 tip, Vector3 left, Vector3 right)
        {
            Emit(thinRing, tip + Vector3.up * .1f, Quaternion.identity, Vector3.one * 2.6f, Vector3.one * .4f, Alpha(Rosy, .6f), .5f).fade = .7f;
            for (int s = 0; s < 2; s++) HexSparks((s == 0 ? left : right) + Vector3.up * HollowBoss.BrazierTall, 5, 2.2f, Gore, Rosy, .6f);
        }

        // A chain parts at the stone: a star of light there, its links thrown off, and sparks dropping
        // all along where it hung.
        public void ChainSnap(Vector3 stone, Vector3 heart)
        {
            Vector3 way = (heart - stone).normalized;
            HexStar(stone, 1.8f, Blushed, .14f);
            HexSparks(stone, 14, 7f, Gore, Blushed, .7f, way * .8f);
            Shards(stone, Gore, Blushed, 7, 5f, .07f, .8f);
            for (int i = 1; i <= 6; i++)
            {
                float k = i / 7f;
                Vector3 at = Vector3.Lerp(stone, heart, k) + Vector3.down * (Mathf.Sin(k * Mathf.PI) * 1.2f);
                HexSparks(at, 3, 2.4f, Gore, Blushed, .6f, default, i * .035f, .8f);
            }
            Boom(stone, way, 1.6f, Alpha(Rosy, .8f), .3f);
        }

        // While the heart rises out of its claws, light is drawn in to it from all round, faster as it goes.
        public void HeartDraw(Vector3 heart, float rise)
        {
            float now = Time.time;
            if (now < hexNext) return;
            hexNext = now + Mathf.Lerp(.09f, .025f, rise);
            Vector3 from = heart + Random.onUnitSphere * Random.Range(3.5f, 6.5f);
            Vector3 way = heart - from; float far = way.magnitude; way /= far;
            var p = Emit(needle, from, Quaternion.LookRotation(way), new Vector3(.05f, .05f, .6f), new Vector3(.02f, .02f, 1.6f), Alpha(Random.value < .3f ? Blushed : Gore, .9f), .3f);
            p.velocity = way * (far - .6f) / .3f; p.fade = .5f;
            if (Random.value < .2f) Emit(thinRing, heart, Random.rotation, Vector3.one * (2.4f + rise * 2), Vector3.one * .3f, Alpha(Rosy, .5f), .35f).fade = .6f;
        }

        // The heart bursts in the air over the shrine.
        public void HeartShatter(Vector3 at)
        {
            HexStar(at, 8f, Rosy, .2f);
            Shell(at, 5.5f, 1, Alpha(Gore, .65f), .55f);
            Shell(at, 9f, 1, Alpha(Rosy, .32f), .85f, .08f);
            for (int i = 0; i < 3; i++)
                Emit(thinRing, at, Quaternion.Euler(i * 58f, i * 71f, 0), Vector3.one * .6f, Vector3.one * (9f + i * 3), Alpha(i == 1 ? Blushed : Gore, .8f), .5f + i * .1f, i * .04f).soft = .7f;
            Emit(thinRing, at, Quaternion.identity, Vector3.one, Vector3.one * 20f, Alpha(Blushed, .7f), .75f).soft = .7f;
            HexRays(at, 28, 9f, Blushed, .5f, .05f);
            HexRays(at, 16, 14f, Gore, .7f, .05f, default, .05f);
            Shards(at, Gore, Blushed, 40, 14f, .15f, 1.4f);
            HexSparks(at, 30, 13f, Gore, Blushed, 1.1f);
            Glow(at, Gore, 7f, 34f, .9f);
        }

        // ---------------------------------------------------------------- the queen

        // Her wings go wide for the first time: rings of air race out from her at the height of her chest
        // and over the floor under her.
        public void WingsOpen(Vector3 chest, float ground)
        {
            Vector3 floor = new Vector3(chest.x, ground, chest.z);
            HexStar(chest, 6f, Rosy, .18f);
            Emit(thinRing, chest, Quaternion.identity, Vector3.one * 1.5f, Vector3.one * 20f, Alpha(Blushed, .8f), .55f).soft = .7f;
            Emit(thinRing, chest + Vector3.up * .6f, Quaternion.identity, Vector3.one * 1.5f, Vector3.one * 28f, Alpha(Gore, .6f), .8f, .07f).soft = .7f;
            Shockwave(floor, 20f, Alpha(Gore, .9f), .6f);
            Shockwave(floor, 27f, Alpha(Blushed, .55f), .85f, .09f);
            HexRays(chest, 22, 8f, Gore, .5f, -.05f);
            Shards(chest, Gore, Rosy, 28, 11f, .1f, 1.5f);
            HexCracks(floor, 15, 9f, 2.2f);
            Glow(chest, Gore, 6f, 30f, .8f);
        }

        // She sets down: the floor rings under her feet.
        public void QueenLand(Vector3 ground, float size)
        {
            Shockwave(ground, 6f * size, Alpha(Gore, .9f), .4f);
            Shockwave(ground, 9.5f * size, Alpha(Blushed, .5f), .6f, .06f);
            HexSparks(ground + Vector3.up * .2f, 16, 7f, Gore, Blushed, .6f);
            HexCracks(ground, 9, 5f * size, 1.6f);
        }

        // She takes to the air: a ring kicked out under her and light thrown up after her.
        public void QueenLeap(Vector3 ground)
        {
            Shockwave(ground, 5.5f, Alpha(Gore, .85f), .4f);
            HexRays(ground + Vector3.up * .4f, 9, 6f, Rosy, .4f, 1.4f);
            HexSparks(ground + Vector3.up * .2f, 12, 6f, Gore, Blushed, .6f);
        }

        // Below half her health she flares.
        public void QueenRage(Vector3 chest, float ground)
        {
            Vector3 floor = new Vector3(chest.x, ground, chest.z);
            HexStar(chest, 6.5f, Rosy, .2f);
            Shell(chest, 6.5f, 1, Alpha(Gore, .55f), .6f);
            for (int i = 0; i < 3; i++) Shockwave(floor, 10f + i * 6.5f, Alpha(i == 1 ? Blushed : Gore, .85f - i * .15f), .5f + i * .14f, i * .07f);
            HexRays(chest, 22, 8f, Gore, .5f, .15f);
            HexCrown(floor, 4.2f, 14, 6f, Alpha(Rosy, .8f), .55f, .05f);
            Glow(chest, Gore, 6f, 26f, .7f);
        }

        // Light breaking out of her as she falls: `progress` runs 0 to 1 over her fall.
        public void QueenCrack(Vector3 at, float progress)
        {
            HexStar(at, 1.4f + 2.4f * progress, Blushed, .13f);
            HexRays(at, 4 + Mathf.RoundToInt(4 * progress), 3f + 4.5f * progress, Random.value < .5f ? Gore : Blushed, .3f, .1f);
            HexSparks(at, 6, 6f, Gore, Blushed, .6f);
        }

        // The end of her: she goes up in light, and what is left of it climbs away as embers.
        public void QueenEnd(Vector3 at, float ground)
        {
            Vector3 floor = new Vector3(at.x, ground, at.z);
            HexStar(at, 10f, Blushed, .22f);
            Shell(at, 6f, 1.2f, Alpha(Gore, .7f), .6f);
            Shell(at, 10f, 1.2f, Alpha(Rosy, .35f), .95f, .08f);
            Emit(beam, floor, Quaternion.identity, new Vector3(3.2f, 10f, 3.2f), new Vector3(.2f, 44f, .2f), Alpha(Blushed, .85f), .8f).fade = 1.3f;
            Emit(beam, floor, Quaternion.identity, new Vector3(1.4f, 12f, 1.4f), new Vector3(.08f, 52f, .08f), Alpha(Color.white, .9f), .6f).fade = 1.3f;
            for (int i = 0; i < 4; i++) Shockwave(floor, 9f + i * 6.5f, Alpha(i % 2 == 0 ? Gore : Blushed, .9f - i * .15f), .5f + i * .15f, i * .07f);
            HexRays(at, 36, 11f, Blushed, .6f, .1f);
            HexRays(at, 20, 17f, Gore, .85f, .1f, default, .06f);
            Shards(at, Gore, Blushed, 44, 14f, .15f, 1.5f);
            HexCracks(floor, 20, 11f, 3f);
            HexCrown(floor, 3.4f, 16, 9f, Alpha(Rosy, .85f), .7f, .05f);
            // Embers that climb instead of falling, turning as they go.
            for (int i = 0; i < 46; i++)
            {
                Vector3 off = Random.insideUnitSphere * 2.2f; off.y = Mathf.Abs(off.y) * 1.6f - 1.4f;
                float size = Random.Range(.05f, .12f);
                var e = Emit(shard, at + off, Random.rotation, new Vector3(size, size * 2.4f, size), Vector3.one * size * .3f, i % 3 == 0 ? Blushed : i % 3 == 1 ? Gore : Rosy, Random.Range(1.6f, 3.2f), Random.Range(0, .5f));
                e.velocity = new Vector3(Random.Range(-.7f, .7f), Random.Range(1.2f, 3.8f), Random.Range(-.7f, .7f)); e.gravity = -.8f; e.fade = .7f;
                e.spin = new Vector3(Random.Range(-220f, 220f), Random.Range(-220f, 220f), Random.Range(-220f, 220f));
            }
            Glow(at, Gore, 8f, 36f, 1.1f);
        }

        // ---------------------------------------------------------------- the floor

        // The road of thorns breaks the floor: a flash down its length and sparks along it, running out
        // with the thorns.
        public void ThornBreak(Vector3 from, Vector3 way, float length, float half)
        {
            Vector3 side = new Vector3(way.z, 0, -way.x);
            var flash = Emit(needle, from + Vector3.up * .12f, Quaternion.LookRotation(way), new Vector3(half * 1.3f, .01f, length * .25f), new Vector3(half * .25f, .01f, length), Alpha(Blushed, .85f), .4f);
            flash.soft = .8f; flash.fade = 1.2f;
            for (float z = 1; z < length; z += 2.1f)
            {
                Vector3 at = from + way * z + side * Random.Range(-half, half) * .8f + Vector3.up * .2f;
                HexSparks(at, 4, 5.5f, Gore, Blushed, .55f, Vector3.up * .6f, z / 40f);
            }
            Shockwave(from, half * 1.6f, Alpha(Gore, .8f), .35f);
        }

        // A line of the star catches fire from end to end.
        public void FireCatch(Vector3 a, Vector3 b)
        {
            Vector3 way = b - a; float length = way.magnitude; way /= length;
            var flash = Emit(needle, a + Vector3.up * .12f, Quaternion.LookRotation(way), new Vector3(1.4f, .01f, length * .3f), new Vector3(.3f, .01f, length), Alpha(Blushed, .9f), .4f);
            flash.soft = .8f; flash.fade = 1.2f;
            for (float z = 1.2f; z < length; z += 2.4f)
            {
                Vector3 at = a + way * z + Vector3.up * .15f;
                Emit(needle, at, Quaternion.LookRotation(Vector3.up + way * Random.Range(-.2f, .2f)), new Vector3(.34f, .34f, .5f), new Vector3(.08f, .08f, Random.Range(3.2f, 4.6f)), Alpha(Rosy, .85f), .34f, z / 60f).fade = 1.2f;
                HexSparks(at, 3, 5f, Gore, Blushed, .6f, Vector3.up, z / 60f);
            }
        }

        // The streak a fang of crystal draws down the sky behind it.
        public void FangStreak(Vector3 from, Vector3 to, float time)
        {
            var s = Emit(needle, from, Quaternion.LookRotation(Vector3.up), new Vector3(.5f, .5f, 9f), new Vector3(.16f, .16f, 20f), Alpha(Rosy, .8f), time);
            s.velocity = (to - from) / time; s.fade = .4f;
            var core = Emit(needle, from, Quaternion.LookRotation(Vector3.up), new Vector3(.18f, .18f, 6f), new Vector3(.06f, .06f, 12f), Alpha(Blushed, .95f), time);
            core.velocity = s.velocity; core.fade = .4f;
        }

        public void FangLand(Vector3 ground, float radius)
        {
            HexStar(ground + Vector3.up * .7f, 3f, Rosy, .15f);
            Shockwave(ground, radius * .85f, Alpha(Blushed, .9f), .28f);
            Shockwave(ground, radius * 1.35f, Alpha(Gore, .85f), .45f, .04f);
            Emit(beam, ground, Quaternion.identity, new Vector3(.9f, 5f, .9f), new Vector3(.07f, 17f, .07f), Alpha(Rosy, .8f), .4f).fade = 1.3f;
            HexSparks(ground + Vector3.up * .3f, 16, 9f, Gore, Blushed, .7f);
            Shards(ground + Vector3.up * .4f, Gore, Rosy, 12, 8f, .09f, .8f);
            HexCracks(ground, 7, radius * 1.1f, 1.8f);
            HexCrown(ground, radius * .55f, 8, 2.6f, Alpha(Rosy, .7f), .4f);
            Glow(ground + Vector3.up, Gore, 4.5f, 12f, .45f);
        }

        public void FangShatter(Vector3 at)
        {
            Shards(at, Gore, Rosy, 18, 6.5f, .12f, .9f);
            HexSparks(at, 8, 5f, Gore, Blushed, .6f);
            Boom(at, Vector3.up, 2.4f, Alpha(Rosy, .7f), .32f);
        }

        // ---------------------------------------------------------------- her own blows

        // The stroke that sends an edge of wind off her wings. Everything in it lies inside the fan the
        // edge is about to cut (`half` degrees a side of `way` from `ground`, `reach` long, going out at
        // `speed`), so that what is seen is what will hit: the fan's two sides scored into the floor to
        // its far end for as long as the edge is on its way, and the wind it leaves drawn out along the
        // floor behind it. Nothing stands across the fan and nothing runs on ahead of the edge: the
        // edge itself (HollowBoss.Edge) is the only thing in it that cuts.
        public void WingEdge(Vector3 chest, Vector3 way, Vector3 ground, float half, float reach, float speed)
        {
            Vector3 low = ground + Vector3.up * .1f;
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 side = Quaternion.AngleAxis(s * half, Vector3.up) * way;
                var line = Emit(needle, low + side * 1.6f, Quaternion.LookRotation(side), new Vector3(.16f, .01f, reach * .2f), new Vector3(.05f, .01f, reach - 1.6f), Alpha(Rosy, .95f), 1.5f);
                line.fade = .8f; line.soft = .8f;
            }
            for (int i = 0; i < 9; i++)
            {
                Vector3 out_ = Quaternion.AngleAxis(Mathf.Lerp(-half, half, (i + .5f) / 9f) * .9f + Random.Range(-1f, 1f), Vector3.up) * way;
                float len = Random.Range(2.4f, 4.4f);
                // Each starts behind the edge and goes no faster than it, so it is always in its wake.
                var w = Emit(needle, low + out_ * Random.Range(.2f, 1f), Quaternion.LookRotation(out_), new Vector3(.1f, .01f, len * .3f), new Vector3(.04f, .01f, len), Alpha(i % 2 == 0 ? Gore : Blushed, .9f), Random.Range(.7f, 1.1f), i * .008f);
                w.velocity = out_ * speed * Random.Range(.7f, .9f); w.fade = .9f; w.soft = .8f;
            }
            HexSparks(chest, 8, 8f, Gore, Blushed, .6f, way * 1.2f);
            Glow(ground + way * 2.5f + Vector3.up * .6f, Gore, 3f, 10f, .35f);
            for (int i = 0; i < 5; i++)
            {
                Vector3 out_ = Quaternion.AngleAxis(Mathf.Lerp(-half, half, i / 4f) + Random.Range(-2.5f, 2.5f), Vector3.up) * way;
                float len = Random.Range(4.5f, 7f);
                var c = Emit(needle, low, Quaternion.LookRotation(out_), new Vector3(.12f, .01f, len * .15f), new Vector3(.2f, .01f, len), Alpha(i % 2 == 0 ? Gore : Blushed, .95f), 1.5f, i * .012f);
                c.fade = .9f; c.soft = .8f;
            }
            Shards(low + way * .6f, Gore, Blushed, 8, 6.5f, .1f, .9f);
        }

        // What the edge does to the floor as it runs: a score left burning along its way, a chip of the
        // paving thrown up to fall again, and now and then a spark off the cut.
        public void EdgeTear(Vector3 at, Vector3 way)
        {
            float len = Random.Range(1.5f, 2.6f);
            var score = Emit(needle, at - way * len, Quaternion.LookRotation(way), new Vector3(.13f, .01f, len), new Vector3(.05f, .01f, len), Alpha(Random.value < .3f ? Blushed : Gore, .95f), Random.Range(.8f, 1.2f));
            score.fade = .9f; score.soft = .8f;
            float size = Random.Range(.07f, .12f);
            var chip = Emit(shard, at + Vector3.up * .1f, Random.rotation, new Vector3(size, size * 2.6f, size), new Vector3(size, size * 2.6f, size) * .5f, Random.value < .4f ? Blushed : Gore, Random.Range(.7f, 1f));
            chip.velocity = Vector3.up * Random.Range(4.5f, 7.5f) + way * Random.Range(1.5f, 4f) + Random.insideUnitSphere * 1.2f;
            chip.gravity = 15f; chip.spin = new Vector3(420, 280, 190); chip.fade = .6f;
            if (Random.value < .5f)
            {
                Vector3 up = (Vector3.up * 1.1f - way * .5f + Random.insideUnitSphere * .3f).normalized;
                var p = Emit(needle, at, Quaternion.LookRotation(up), new Vector3(.05f, .05f, .5f), new Vector3(.015f, .015f, 1.5f), Random.value < .35f ? Blushed : Gore, .4f);
                p.velocity = up * 4f + way * 3.5f; p.fade = 1.1f;
            }
        }

        // She comes down out of the air.
        public void DiveSlam(Vector3 ground, float radius)
        {
            HexStar(ground + Vector3.up * 1.2f, 6f, Rosy, .18f);
            Shell(ground, radius * .9f, .5f, Alpha(Gore, .6f), .5f);
            Shockwave(ground, radius * 1.05f, Alpha(Blushed, .95f), .32f);
            Shockwave(ground, radius * 1.6f, Alpha(Gore, .85f), .5f, .05f);
            Shockwave(ground, radius * 2.3f, Alpha(Rosy, .5f), .75f, .1f);
            HexCrown(ground, radius, 18, 5f, Alpha(Rosy, .85f), .5f);
            HexCracks(ground, 15, radius * 1.35f, 2.4f);
            HexRays(ground + Vector3.up * .5f, 14, 7f, Gore, .4f, .9f);
            Shards(ground + Vector3.up * .3f, Gore, Blushed, 30, 12f, .13f, 1.1f);
            HexSparks(ground + Vector3.up * .3f, 24, 12f, Gore, Blushed, .8f);
            Glow(ground + Vector3.up * 1.2f, Gore, 7f, 22f, .7f);
        }

        // ---------------------------------------------------------------- the end of all charm

        // A toll of the bell: light runs one line of the star and rings where it arrives.
        public void DoomToll(Vector3 a, Vector3 b)
        {
            Vector3 way = b - a; float length = way.magnitude; way /= length;
            var run = Emit(needle, a + Vector3.up * .15f, Quaternion.LookRotation(way), new Vector3(1.5f, .01f, length * .2f), new Vector3(.3f, .01f, length), Alpha(Blushed, .95f), .5f);
            run.soft = .8f; run.fade = 1.2f;
            Shockwave(b, 3.4f, Alpha(Blushed, .85f), .4f, .1f);
            Emit(beam, b, Quaternion.identity, new Vector3(.7f, 4f, .7f), new Vector3(.06f, 13f, .06f), Alpha(Rosy, .8f), .45f, .1f).fade = 1.3f;
            HexSparks(b + Vector3.up * .2f, 8, 6f, Gore, Blushed, .6f, default, .1f);
        }

        // It goes off: the whole court, out to its rim. Only the warded point is left standing.
        public void DoomBurst(Vector3 centre, float radius, Vector3 safe, float wardRadius)
        {
            Shell(centre + Vector3.up * .5f, radius, .45f, Alpha(Gore, .7f), .9f);
            Shell(centre + Vector3.up * .5f, radius * .72f, .6f, Alpha(Blushed, .4f), .7f, .06f);
            for (int i = 0; i < 5; i++) Shockwave(centre, radius * (.5f + i * .14f), Alpha(i % 2 == 0 ? Blushed : Gore, .95f - i * .1f), .5f + i * .12f, i * .05f);
            for (int k = 0; k < HuntMap.StarPoints; k++)
            {
                Vector3 tip = HuntMap.StarTip(k);
                if ((tip - safe).sqrMagnitude < 1) continue;
                Emit(beam, tip, Quaternion.identity, new Vector3(1.4f, 12f, 1.4f), new Vector3(.1f, 34f, .1f), Alpha(Rosy, .85f), .6f, k * .02f).fade = 1.3f;
                HexSparks(tip + Vector3.up * .3f, 10, 9f, Gore, Blushed, .8f);
            }
            HexRays(centre + Vector3.up * 3.5f, 40, 16f, Gore, .7f, .25f);
            HexCracks(centre, 26, radius * .92f, 2.8f);
            HexCrown(centre, HuntMap.StarRadius, 30, 7f, Alpha(Rosy, .8f), .6f, .04f);
            Glow(centre + Vector3.up * 5f, Gore, 5f, 60f, 1f);
            // The ward holds against it.
            Shell(safe, wardRadius * 1.2f, 1, Alpha(Wardlight, .9f), .6f);
            Shockwave(safe, wardRadius * 2.4f, Alpha(Wardlight, .85f), .5f);
        }

        // The warded point shows itself: pale light drawn in to it across the floor.
        public void WardRise(Vector3 at, float radius)
        {
            Vector3 low = at + Vector3.up * .12f;
            Emit(thinRing, low, Quaternion.identity, Vector3.one * radius * 3.4f, Vector3.one * radius, Alpha(Wardlight, .9f), .5f).fade = .5f;
            Emit(thinRing, low, Quaternion.identity, Vector3.one * radius * 5f, Vector3.one * radius, Alpha(Wardlight, .5f), .7f, .08f).fade = .5f;
            HexCrown(at, radius, 12, 4.5f, Alpha(Wardlight, .8f), .6f, .3f);
        }

        // ---------------------------------------------------------------- charm

        Mesh heartLine;
        // The outline of a heart in one thin line, a unit across, lying as a halo's disc does so that
        // ToEye stands it upright before whoever is looking.
        Mesh HeartLine
        {
            get
            {
                if (heartLine) return heartLine;
                const int cuts = 72; const float thick = .05f;
                var v = new Vector3[(cuts + 1) * 2]; var uv = new Vector2[v.Length]; var tris = new int[cuts * 6];
                System.Func<float, Vector2> at = a => new Vector2(16 * Mathf.Pow(Mathf.Sin(a), 3), 13 * Mathf.Cos(a) - 5 * Mathf.Cos(2 * a) - 2 * Mathf.Cos(3 * a) - Mathf.Cos(4 * a) + 2.5f) / 32f;
                for (int i = 0; i <= cuts; i++)
                {
                    float a = i * Mathf.PI * 2 / cuts;
                    Vector2 p = at(a), ahead = at(a + .01f) - at(a - .01f);
                    Vector2 n = ahead.sqrMagnitude > 1e-10f ? new Vector2(ahead.y, -ahead.x).normalized : p.normalized;
                    Vector2 one = p - n * thick, other = p + n * thick;
                    // The top of the heart is towards -Z: a disc turned to the eye has +Z hanging down.
                    v[i * 2] = new Vector3(one.x, 0, -one.y); v[i * 2 + 1] = new Vector3(other.x, 0, -other.y);
                    uv[i * 2] = new Vector2(i / (float)cuts, 0); uv[i * 2 + 1] = new Vector2(i / (float)cuts, 1);
                    if (i == cuts) break;
                    int k = i * 6, b = i * 2;
                    tris[k] = b; tris[k + 1] = b + 1; tris[k + 2] = b + 3; tris[k + 3] = b; tris[k + 4] = b + 3; tris[k + 5] = b + 2;
                }
                heartLine = new Mesh { name = "Skill | heart", vertices = v, uv = uv, triangles = tris, hideFlags = HideFlags.DontSave };
                heartLine.RecalculateBounds();
                return heartLine;
            }
        }

        // A heart drawn in one thin line of light, face on to the eye, growing as it goes.
        Piece HexHeart(Vector3 at, float from, float to, Color colour, float life, float delay = 0)
        {
            var p = Emit(HeartLine, at, ToEye(at), Vector3.one * from, Vector3.one * to, colour, life, delay);
            p.soft = 1.1f; p.fade = 1.2f;
            return p;
        }

        // Her call: threads of light run in over the floor to her, from all round the court and from
        // about the player's own feet, quicker as the call goes on.
        public void AllureStream(Vector3 ground, Vector3 feet, float radius, float progress)
        {
            for (int n = 0; n < 2; n++)
            {
                Vector3 from;
                if (n == 0) { float a = Random.value * Mathf.PI * 2; from = ground + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * Random.Range(radius + 2f, radius + 13f); }
                else { Vector2 r = Random.insideUnitCircle * 5f; from = new Vector3(feet.x + r.x, ground.y, feet.z + r.y); }
                Vector3 way = ground - from; way.y = 0; float far = way.magnitude;
                if (far < radius * .6f) continue;
                way /= far;
                float len = Random.Range(1.2f, 2.4f), speed = Random.Range(7f, 11f) * (.7f + .6f * progress);
                var p = Emit(needle, from + Vector3.up * .1f, Quaternion.LookRotation(way), new Vector3(.07f, .01f, len * .4f), new Vector3(.03f, .01f, len), Alpha(Random.value < .3f ? Blushed : Rosy, .85f), Mathf.Min(.7f, (far - radius * .4f) / speed));
                p.velocity = way * speed; p.fade = .8f; p.soft = .8f;
            }
        }

        // A heart let go from her open hand.
        public void AllureHeart(Vector3 hand)
        {
            var h = HexHeart(hand + Random.insideUnitSphere * .25f, .2f, Random.Range(.55f, .85f), Alpha(Random.value < .5f ? Rosy : Blushed, .9f), Random.Range(1f, 1.4f));
            h.velocity = Vector3.up * Random.Range(.7f, 1.2f) + Random.insideUnitSphere * .3f;
        }

        // One tug of her pull, drawn on the floor: chevrons running from ahead of the player's feet to her,
        // one after another. They lie flat, and none starts nearer the player than a metre and a half.
        public void AllureTug(Vector3 ground, Vector3 feet)
        {
            Vector3 way = ground - feet; way.y = 0; float far = way.magnitude;
            if (far < 3.6f) return;
            way /= far;
            Vector3 side = Vector3.Cross(Vector3.up, way);
            int count = Mathf.Min(4, Mathf.FloorToInt((far - 2.6f) / 1f));
            for (int i = 0; i < count; i++)
            {
                Vector3 tip = new Vector3(feet.x, ground.y + .1f, feet.z) + way * (2.1f + i * 1f);
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 tail = tip - way * .55f + side * (s * .5f), arm = tip - tail; float len = arm.magnitude;
                    var p = Emit(needle, tail, Quaternion.LookRotation(arm / len), new Vector3(.1f, .01f, len), new Vector3(.04f, .01f, len), Alpha(i % 2 == 0 ? Rosy : Blushed, .9f), .34f, i * .05f);
                    // It runs on towards her and is gone before it reaches her feet.
                    p.velocity = way * Mathf.Min(5f, (far - 2.3f - i) / .34f); p.fade = .9f; p.soft = .8f;
                }
            }
        }

        // Her wings close: rings of light run in to her feet from the edge of what she marked, and if
        // anyone was inside it, hearts go up round her.
        public void AllureClose(Vector3 ground, float radius, Vector3 chest, bool caught)
        {
            Vector3 low = ground + Vector3.up * .12f;
            var a = Emit(FineRing, low, Quaternion.identity, Vector3.one * radius, Vector3.one * .6f, Alpha(Blushed, .9f), .3f); a.fade = .5f; a.soft = 1.4f;
            var b = Emit(FineRing, low, Quaternion.identity, Vector3.one * radius * 1.25f, Vector3.one * .8f, Alpha(Gore, .8f), .42f, .04f); b.fade = .6f; b.soft = 1.2f;
            // Kept close in to her: whoever she caught stands 4 m from her and must not have this in their face.
            HexCrown(ground, radius * .25f, 10, 5.5f, Alpha(Rosy, .7f), .5f, .16f);
            HexSparks(chest, 14, 7f, Gore, Blushed, .7f);
            Glow(chest, Gore, 4f, 14f, .5f);
            if (!caught) return;
            for (int i = 0; i < 7; i++)
                HexHeart(chest + Random.insideUnitSphere * 1.6f, .3f, Random.Range(.9f, 1.5f), Alpha(i % 2 == 0 ? Rosy : Blushed, .9f), Random.Range(.8f, 1.2f), .1f + i * .06f).velocity = Vector3.up * Random.Range(.8f, 1.8f);
        }

        // Her eyes while the look gathers: a hard star of light at them, and an iris of it closing.
        public void GazeGlint(Vector3 eye, float progress)
        {
            HexStar(eye, .7f + 1.5f * progress, Rosy, .22f);
            Emit(thinRing, eye, ToEye(eye), Vector3.one * (1.4f + 1.1f * progress), Vector3.one * .3f, Alpha(Blushed, .5f + .4f * progress), .36f).fade = .5f;
        }

        // The look lands: a thread of light from her eyes to just short of whoever met them (`near`),
        // hearts strung along it and drawn back to her.
        public void GazeTake(Vector3 eye, Vector3 near)
        {
            Vector3 way = near - eye; float far = way.magnitude;
            if (far < .1f) return;
            way /= far;
            Emit(needle, eye, Quaternion.LookRotation(way), new Vector3(.09f, .09f, far * .2f), new Vector3(.03f, .03f, far), Alpha(Blushed, .9f), .5f).fade = 1.1f;
            HexStar(eye, 2.6f, Rosy, .3f);
            int count = Mathf.Clamp(Mathf.RoundToInt(far / 2.2f), 3, 9);
            for (int i = 0; i < count; i++)
            {
                float k = (i + .5f) / count;
                var h = HexHeart(Vector3.Lerp(eye, near, k) + Random.insideUnitSphere * .25f, .3f, Mathf.Lerp(1.7f, .8f, k), Alpha(i % 2 == 0 ? Rosy : Blushed, .9f), Random.Range(.9f, 1.3f), k * .22f);
                h.velocity = Vector3.up * Random.Range(.4f, .9f) - way * 1.2f;
            }
            Glow(eye, Gore, 3.5f, 12f, .5f);
        }

        // Nobody met it: the look breaks off pale at her own eyes.
        public void GazeBreak(Vector3 eye)
        {
            HexStar(eye, 1.6f, Wardlight, .2f);
            Emit(thinRing, eye, ToEye(eye), Vector3.one * .4f, Vector3.one * 3.2f, Alpha(Wardlight, .7f), .4f).fade = 1.2f;
            Shards(eye, Blushed, Rosy, 9, 5f, .06f, .7f);
        }
    }
}
