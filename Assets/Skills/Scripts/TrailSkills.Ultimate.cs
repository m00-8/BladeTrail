using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    // The archer's ultimate, 파천일시: one great shaft, nearly four times the length of the bow's own arrow
    // and thick enough to read from far off, without being blunt. It is drawn long on the bow's own arrow
    // while the ground cracks and gives under the archer and the arrow goes over into white-hot fire
    // (TrailSkills.Windup.cs); let go, that arrow of fire swells into the great one over its first strides, and
    // it is loosed with a star of light a few strides out, rings of light struck
    // across its way where it breaks the air, and a shock that blows the dust flat. Its head runs white-hot
    // to a point through the air, with a cone of torn air trailing off the point, a streak of light over a
    // body of flame burning down to smoke behind, and the air wound up round its wake in two lines of
    // light; nothing pale or yellow-green is left trailing over the grass behind it. It lights the
    // ground it passes over and sheds sparks and tears a trench in the ground while it flies low. The
    // first thing it meets, a foe, the guardian, the scenery or the ground, stops it, and there it goes off
    // at once like a falling star: a dome of light, rings racing out over the ground, a pillar and tongues
    // of fire, rocks and earth. Every foe within GiantBlast of the blow takes it whole there and then and is
    // flung out from it (Engulf). On the guardian it goes through armour whole, breaks its stance (Sunder),
    // throws it back and stays in it, still burning, while it reels.
    public sealed partial class TrailSkills
    {
        const float GiantSize = 3.8f, GiantThick = 3.4f, GiantSpeed = 58f, GiantReach = 48f, GiantDrop = 30f, GiantStands = 3.5f;
        // It leaves the string the size of the arrow drawn there and swells to its own over this many metres,
        // its head kindling on from the blaze it had there (GreatStart, the share of its full head).
        const float GiantGrow = 9f, GreatStart = .14f;
        Vector3 giantFull, giantSmall; MeshRenderer giantR; float giantStart, giantChanged;
        // How far round its blow every foe is struck, and how hard each is flung out from it: three and
        // a half metres or so.
        const float GiantBlast = 5f, GiantShove = 17f;
        bool giantHitGuardian;
        static readonly Color Daylight = new Color(1f, .95f, .86f, 1), WhiteHot = new Color(1f, .86f, .6f, 1);
        // The light the great arrow casts on what it passes.
        static readonly Color GiantGlow = new Color(1f, .8f, .55f, 1);
        Transform giant, giantHead, giantSpear, giantHalo; TrailRenderer giantCore, giantFire; Light giantLight; Material fireLine;
        // The air wound up round its wake: two lines of light twisting round the way it went, widening
        // and turning as they fall behind, kept clear of the archer.
        const int SpiralPoints = 96;
        const float SpiralTwist = 2.2f, SpiralReach = 18f, SpiralClear = 4f, SpiralSpin = 9f;
        LineRenderer[] spirals; readonly Vector3[] spiralAt = new Vector3[SpiralPoints];
        Vector3 spiralTip, spiralWay; float spiralGone;
        float giantLength, giantHeat, giantCool;
        int giantState = Free;
        Vector3 giantVelocity, giantSunk;
        float giantAge, giantUntil, giantGround, giantGone, giantTrench, giantSpark, giantShock, giantRing; int giantPower, giantGuardianPower, giantVee;
        Transform giantHost; Vector3 giantHostPoint; Quaternion giantHostTurn;
        // Where it was loosed from: a blow that lands close to the archer keeps its glare and its dust
        // out of their eyes.
        Vector3 giantFrom;
        readonly HashSet<FieldSlime> giantHit = new HashSet<FieldSlime>();

        void MakeGiant()
        {
            if (giant) return;
            giant = Copy(GiantThick, GiantThick, GiantSize);
            giant.name = "Skill • great arrow";
            giantFull = giant.localScale;
            giantSmall = new Vector3(giantFull.x / GiantThick, giantFull.y / GiantThick, giantFull.z / GiantSize);
            giantLength = Shaft * giant.lossyScale.z;
            // Changed all through, as the arrow drawn for it was.
            giantR = giant.GetComponent<MeshRenderer>();
            if (giantR && imbuedSkins != null) giantR.sharedMaterials = imbuedSkins; else giantR = null;
            // The streak of light off its head, white-hot at the point and burning down to nothing.
            giantCore = Streak(giant, Shaft * .95f);
            Shine(giantCore, WhiteHot, 1f);
            // A body of flame dragged off behind the head, under the streak, burning down to a thin smoke.
            // It is painted, not added: added gold over grass washes it yellow-green, and a pale trail
            // over grass reads mint, and the great arrow leaves neither behind it.
            fireLine = new Material(wakeLine) { name = "Skill • fire trail", renderQueue = wakeLine.renderQueue };
            giantFire = Wake(giant, "Fire");
            giantFire.sharedMaterial = fireLine;
            giantFire.transform.localPosition = new Vector3(0, 0, Shaft * .85f);
            giantFire.minVertexDistance = .1f;
            giantFire.widthCurve = new AnimationCurve(new Keyframe(0, .45f), new Keyframe(.15f, 1f), new Keyframe(1f, .55f));
            Burn(giantFire, null, new[] { new GradientColorKey(new Color(1f, .86f, .55f), 0), new GradientColorKey(new Color(1f, .55f, .18f), .2f), new GradientColorKey(new Color(.6f, .22f, .08f), .5f), new GradientColorKey(new Color(.2f, .15f, .12f), 1) },
                                  new[] { new GradientAlphaKey(.9f, 0), new GradientAlphaKey(.75f, .2f), new GradientAlphaKey(.45f, .5f), new GradientAlphaKey(0, 1) });
            Shine(giantFire, Color.white, 1.1f);
            spirals = new LineRenderer[2];
            for (int j = 0; j < spirals.Length; j++)
            {
                var line = new GameObject("Skill • great spiral " + (j + 1)).AddComponent<LineRenderer>();
                line.transform.SetParent(transform, false);
                line.sharedMaterial = streakLine; line.useWorldSpace = true; line.positionCount = SpiralPoints;
                line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
                line.textureMode = LineTextureMode.Stretch; line.numCapVertices = 0; line.numCornerVertices = 0;
                line.widthMultiplier = .1f;
                line.widthCurve = new AnimationCurve(new Keyframe(0, .35f), new Keyframe(.12f, 1f), new Keyframe(1f, .25f));
                Burn(null, line, new[] { new GradientColorKey(new Color(1f, .97f, .88f), 0), new GradientColorKey(new Color(1f, .8f, .45f), .35f), new GradientColorKey(new Color(1f, .5f, .2f), 1) },
                                 new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .07f), new GradientAlphaKey(.55f, .5f), new GradientAlphaKey(0, 1) });
                line.enabled = false;
                spirals[j] = line;
            }
            giantHead = Hold("Skill • great flame", comet);
            giantSpear = Hold("Skill • great point", needle);
            giantHalo = Hold("Skill • great halo", disc);
            giantLight = new GameObject("Skill • great light").AddComponent<Light>();
            giantLight.transform.SetParent(transform, false);
            giantLight.type = LightType.Point; giantLight.shadows = LightShadows.None; giantLight.color = Dye(GiantGlow);
            giantLight.range = 14f; giantLight.enabled = false;
        }

        // While the ultimate is drawn the ground gives under the archer: cracks of fire run out from the
        // feet, glowing stones lift off the ground all round and hang, dust is drawn in along the ground and
        // the air rushes in to the bow. All of it reaches out far enough in front to be seen.
        public void Brace(Vector3 feet, Vector3 ahead, float time)
        {
            ahead.y = 0; ahead = ahead.sqrMagnitude < 1e-4f ? Vector3.forward : ahead.normalized;
            // Cracks running out, the most of them ahead where the archer looks, the heat showing in them
            // from the first.
            for (int i = 0; i < 11; i++)
            {
                float a = i < 6 ? Random.Range(-55f, 55f) : Random.Range(0f, 360f), d = i * time / 16f, reach = Random.Range(2.6f, 4.8f);
                Vector3 way = Quaternion.AngleAxis(a, Vector3.up) * ahead;
                var c = Emit(needle, feet + way * .4f + Vector3.up * Skim, Quaternion.LookRotation(way), new Vector3(.03f, .01f, reach * .25f), new Vector3(.07f, .01f, reach), Alpha(Ember, .45f), time - d + 1.4f, d);
                c.soft = .8f; c.fade = .5f;
                // The ones ahead glow from inside as the draw comes to its end.
                if (i < 6) { var g = Emit(needle, feet + way * .6f + Vector3.up * (Skim + .005f), Quaternion.LookRotation(way), new Vector3(.03f, .01f, reach * .3f), new Vector3(.08f, .01f, reach * .85f), Alpha(Ember, .8f), time * .5f + .9f, time * .5f); g.fade = .8f; g.soft = .8f; }
            }
            for (int i = 0; i < 26; i++)
            {
                float a = i % 2 == 0 ? Random.Range(-60f, 60f) : Random.Range(0f, 360f), r = Random.Range(1.5f, 4.5f), d = Random.Range(0f, time * .8f);
                Vector3 at = feet + Quaternion.AngleAxis(a, Vector3.up) * ahead * r + Vector3.up * .03f;
                float big = Random.Range(.05f, .12f);
                Vector3 shape = new Vector3(1f, .7f, .85f) * big;
                var stone = Emit(shard, at, Random.rotation, shape, shape * .8f, Color.Lerp(Ember, Hot, Random.value * .6f), time - d + .35f, d);
                stone.velocity = Vector3.up * Random.Range(.5f, 1.6f); stone.fade = .35f; stone.spin = new Vector3(Random.Range(-120f, 120f), Random.Range(-90f, 90f), 0);
            }
            for (int i = 0; i < 12; i++)
            {
                float a = i * 30f + Random.Range(-10f, 10f), r = Random.Range(3f, 5f), d = i * time / 14f, left = Mathf.Max(.2f, time - d);
                Vector3 at = feet + Quaternion.AngleAxis(a, Vector3.up) * ahead * r + Vector3.up * .15f, inward = feet - at; inward.y = 0;
                var p = Haze(orb, at, Quaternion.identity, new Vector3(1f, .35f, 1f), new Vector3(.3f, .15f, .3f), Alpha(Earth, .6f), left, d);
                p.velocity = inward / left * .85f; p.fade = .6f;
            }
            // The air rushing in to the bow, streaks that are gone before they reach the archer.
            for (int i = 0; i < 14; i++)
            {
                float a = Random.Range(-70f, 70f), r = Random.Range(4f, 6.5f), d = Random.Range(0f, time * .85f), speed = Random.Range(5f, 7f);
                Vector3 way = Quaternion.AngleAxis(a, Vector3.up) * ahead, at = feet + way * r + Vector3.up * Random.Range(.4f, 2.4f);
                var s = Haze(orb, at, Quaternion.LookRotation(-way), new Vector3(.08f, .08f, .5f), new Vector3(.12f, .12f, 1.8f), Alpha(Air, .5f), (r - 1.8f) / speed, d);
                s.velocity = -way * speed; s.fade = 1.2f;
            }
            // The power drawn in is cut on the ground in fine rings closing on the feet, one after another,
            // each brighter than the last.
            for (int i = 0; i < 4; i++)
            {
                var closing = Emit(Hair, feet + Vector3.up * (Skim + .01f), Quaternion.identity, Vector3.one * (6.6f - i * .5f), Vector3.one * 1.1f, Alpha(Color.Lerp(Ember, Gold, i / 3f), .4f + .12f * i), .55f, time * (.12f + .2f * i));
                closing.soft = .8f; closing.fade = 1.4f;
            }
            // Its sound, the earth grinding under a power rising for as long as the draw, is its Charge.
        }

        // `power` is its blow on foes; the guardian takes `guardianPower`.
        public void Ultimate(Vector3 feet, Vector3 dir, Vector3 nock, int power, int guardianPower)
        {
            dir = dir.sqrMagnitude < .001f ? Vector3.forward : dir.normalized;
            MakeGiant();
            // It is the arrow drawn on the string, filled as far as it got there; its head kindles once away.
            giantChanged = TakeWind(3);
            giantStart = GreatStart * .6f;
            giantFrom = nock;
            TakeAim(out giantSkull, out giantSkullBoss);
            giantHit.Clear(); giantHitGuardian = false; giantPower = power; giantGuardianPower = guardianPower; giantGround = feet.y; giantGone = 0; giantAge = 0;
            giantTrench = .4f; giantSpark = 1.5f; giantShock = 1.2f; giantRing = 7f; giantVee = 0;
            giantVelocity = dir * GiantSpeed; giantHost = null;
            giant.SetPositionAndRotation(nock, Quaternion.LookRotation(dir));
            Grow(0);
            giant.gameObject.SetActive(true);
            giantCore.time = .5f; giantCore.Clear(); giantCore.emitting = true;
            giantFire.time = .32f; giantFire.Clear(); giantFire.emitting = true;
            spiralTip = nock; spiralWay = dir; spiralGone = 0;
            giantHeat = 1; giantCool = -1;
            giantState = Flying;
            Burn(Time.time);
            // The loose: a star of light off the string and rays thrown on ahead, all a few strides out so
            // none of it is in the archer's eyes; the air torn after the shaft, and dust blown flat round them.
            Glow(nock + dir * 2.5f, Daylight, 4.5f, 14f, .3f);
            Flare(nock + dir * 3.8f, 1.1f, Gold, .12f);
            Rays(nock + dir * 3.4f, 7, 3.2f, Gold, .2f, dir);
            // The air it breaks: rings of light struck across its way, one after another as it goes.
            Boom(nock + dir * 5f, dir, 2.2f, Alpha(Daylight, .8f), .22f);
            Boom(nock + dir * 9f, dir, 3f, Alpha(Gold, .65f), .28f, .05f);
            Boom(nock + dir * 14f, dir, 3.6f, Alpha(Gold, .45f), .3f, .12f);
            // Each ring doubled by a hairline outside it, a star of fine rays across the flare, and thin
            // lines of light thrown on ahead of the shaft in a narrow cone.
            HairBoom(nock + dir * 5.4f, dir, 3.4f, Alpha(Daylight, .6f), .26f, .02f);
            HairBoom(nock + dir * 9.5f, dir, 4.5f, Alpha(Gold, .5f), .32f, .08f);
            HairBoom(nock + dir * 14.6f, dir, 5.3f, Alpha(Gold, .38f), .36f, .15f);
            Star(nock + dir * 3.8f, 2f, Alpha(Daylight, .85f), .12f);
            Lance(nock + dir * 3.6f, dir, 12, 6.5f, 13f, Gold, .26f);
            var torn = Haze(orb, nock + dir * 5f, Quaternion.LookRotation(dir), new Vector3(.2f, .2f, 1f), new Vector3(.9f, .9f, 6f), Alpha(Air, .5f), .3f);
            torn.velocity = dir * 16f; torn.fade = 1.4f;
            Sparks(nock + dir * 2.6f, 16, 10f, dir);
            Blow(feet, dir, 3f);
            Haze(orb, feet + Vector3.up * .08f, Quaternion.identity, new Vector3(.6f, .12f, .6f), new Vector3(7.5f, .55f, 7.5f), Alpha(Earth, .75f), .65f).fade = 1.4f;
            Hear("Sonic", nock, 1f, 40f);
            Jolt(nock, .4f);
        }

        // From the size of the string's arrow (0) to its own (1), and the streaks it draws with it.
        void Grow(float grown)
        {
            giant.localScale = Vector3.Lerp(giantSmall, giantFull, grown);
            giantLength = Shaft * giant.lossyScale.z;
            float wide = Mathf.Lerp(.2f, 1f, grown);
            giantCore.widthMultiplier = .55f * wide; giantFire.widthMultiplier = .9f * wide;
        }

        void Giant(float now, float dt)
        {
            if (!giant) return;
            switch (giantState)
            {
                case Flying: GiantFly(dt); break;
                case Standing: if (now >= giantUntil) { giantState = Sinking; giantUntil = now + 1f; } break;
                case Sinking:
                    float sunk = 1 - (giantUntil - now);
                    if (sunk >= 1) RestGiant();
                    else giant.position = giantSunk + giant.forward * (giantLength * .7f * sunk * sunk);
                    break;
                case Lodged:
                    if (!giantHost || !giantHost.gameObject.activeInHierarchy || now >= giantUntil) { RestGiant(); break; }
                    giant.SetPositionAndRotation(giantHost.TransformPoint(giantHostPoint), giantHost.rotation * giantHostTurn);
                    // It burns on in the wound, spitting sparks, for as long as the guardian reels.
                    giantSpark -= dt;
                    if (giantSpark <= 0) { giantSpark += .08f; Sparks(giant.position + giant.forward * giantLength * .35f, 2, 4.5f, -giant.forward); }
                    break;
            }
            if (giantState != Free) Burn(now);
            Spiral(now);
        }

        // The two lines of air wound round its wake. The twist is fixed in the air where the shaft passed,
        // so it is left behind like a trail, turning and widening as it ages; it starts a few strides off
        // the string and fades out when the shaft stops.
        void Spiral(float now)
        {
            if (spirals == null) return;
            float fade = giantState == Flying ? 1 : giantCool >= 0 ? 1 - (now - giantCool) / .3f : 0;
            float run = Mathf.Min(SpiralReach, spiralGone - SpiralClear);
            bool on = fade > 0 && run > .6f && giantState != Free;
            for (int j = 0; j < spirals.Length; j++) spirals[j].enabled = on;
            if (!on) return;
            Vector3 side = Vector3.Cross(Vector3.up, spiralWay);
            side = side.sqrMagnitude < 1e-4f ? Vector3.right : side.normalized;
            Vector3 lift = Vector3.Cross(spiralWay, side);
            float stopped = giantState == Flying ? 0 : now - giantCool;
            for (int j = 0; j < spirals.Length; j++)
            {
                for (int i = 0; i < SpiralPoints; i++)
                {
                    float back = run * i / (SpiralPoints - 1), age = back / GiantSpeed + stopped;
                    float turn = (spiralGone - back) * SpiralTwist + j * Mathf.PI + age * SpiralSpin;
                    float r = .22f + 2.2f * age + .02f * back;
                    spiralAt[i] = spiralTip - spiralWay * (back + .3f) + (side * Mathf.Cos(turn) + lift * Mathf.Sin(turn)) * r;
                }
                spirals[j].SetPositions(spiralAt);
                Shine(spirals[j], Alpha(WhiteHot, .75f * fade), 1.1f);
            }
        }

        // The white-hot head: a flame drawn to a point, a whiter point inside it, a glare round the tip
        // and a light, flickering. Off the string it kindles over the first strides; once stopped it cools
        // (the guardian keeps it hot).
        void Burn(float now)
        {
            if (giantState == Lodged) giantHeat = .75f;
            else if (giantCool >= 0) giantHeat = Mathf.Max(0, 1 - (now - giantCool) / .9f);
            Vector3 fwd = giant.forward, tip = giant.position + fwd * giantLength * .97f;
            float flicker = 1 + .12f * Mathf.Sin(now * 53f) + .08f * Mathf.Sin(now * 31f), off = Vector3.Distance(tip, giantFrom);
            float kindle = giantState == Flying ? GreatKindle(off, giantStart) : 1;
            bool hot = giantHeat > .01f && giant.gameObject.activeSelf;
            // Any change left runs on in the air, and the fire of the shaft burns as its head does.
            if (giantR) Imbue(giantR, giantChanged + (1 - giantChanged) * Mathf.SmoothStep(0, 1, giantAge / ChangeTime), hot ? 1.1f * giantHeat * flicker : 0, 3);
            giantHead.gameObject.SetActive(hot); giantSpear.gameObject.SetActive(hot); giantHalo.gameObject.SetActive(hot);
            giantLight.enabled = hot;
            if (!hot) return;
            float size = flicker * Mathf.Lerp(.5f, 1f, giantHeat) * kindle, len = 2.6f * size, point = 1.5f * size;
            giantHead.SetPositionAndRotation(tip - fwd * len * .8f, giant.rotation);
            giantHead.localScale = new Vector3(.42f * size, .42f * size, len);
            Paint(giantHead, Alpha(Color.Lerp(WhiteHot, Gold, .35f), .9f * giantHeat), .9f);
            giantSpear.SetPositionAndRotation(tip - fwd * point * .72f, giant.rotation);
            giantSpear.localScale = new Vector3(.15f * size, .15f * size, point);
            Paint(giantSpear, Alpha(Daylight, giantHeat), .7f);
            // Stuck in the guardian its glare is kept small, so the guardian it threw stays in sight.
            float wound = giantState == Lodged ? .45f : 1f;
            // Off the string the glare starts small, the bow hand still to be seen past it.
            if (giantState == Flying) wound *= Mathf.Lerp(.4f, 1f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1f, 6f, off)));
            giantHalo.SetPositionAndRotation(tip, ToEye(tip));
            giantHalo.localScale = Vector3.one * 1.4f * size * wound;
            Paint(giantHalo, Alpha(Gold, .5f * giantHeat * wound), 1.4f);
            giantLight.transform.position = tip; giantLight.intensity = 4.5f * giantHeat * flicker * kindle;
        }

        // How far the head has kindled with its point this far off the string, from the share it left with.
        static float GreatKindle(float off, float start) { return Mathf.Lerp(start, 1f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.8f, 7f, off))); }

        void RestGiant()
        {
            giantState = Free;
            if (!giant) return;
            giantCore.emitting = false; giantFire.emitting = false;
            giant.gameObject.SetActive(false);
            foreach (var line in spirals) line.enabled = false;
            giantHead.gameObject.SetActive(false); giantSpear.gameObject.SetActive(false); giantHalo.gameObject.SetActive(false);
            giantLight.enabled = false;
        }

        void ClearGiant() { RestGiant(); giantHost = null; EndWindup(); }

        // It stops: the streaks stop, and the head begins to cool.
        void Halted() { giantCore.emitting = false; giantFire.emitting = false; giantCool = Time.time; }

        void GiantFly(float dt)
        {
            giantAge += dt;
            // Past its reach it begins to drop.
            if (giantGone > GiantReach) giantVelocity.y -= GiantDrop * dt;
            Vector3 way = giantVelocity.normalized, step = giantVelocity * dt;
            Vector3 tip = giant.position + way * giantLength;
            // The first thing in its way this step stops it and it goes off there at once: a foe, the
            // guardian, the ground or the scenery, whichever it meets soonest.
            float foeAt = float.PositiveInfinity; FieldSlime foe = null;
            if (actors != null && HitSlime != null)
                for (int i = 0; i < actors.Count; i++)
                {
                    var s = actors[i];
                    if (!s || !s.Alive) continue;
                    Vector3 c = s.transform.position;
                    float t = Into(tip, step, c, s.AimSize + .7f, c.y + s.Crown + .5f);
                    if (t < foeAt) { foeAt = t; foe = s; }
                }
            var g = Guardian != null ? Guardian() : null;
            float bossAt = g && g.gameObject.activeInHierarchy ? Into(tip, step, g.position, 1.25f, g.position.y + 3.1f) : float.PositiveInfinity;
            Vector3 end = tip + step; float ground = giantGround + .02f;
            float floorAt = end.y <= ground && tip.y > end.y ? Mathf.Clamp01((tip.y - ground) / (tip.y - end.y)) : float.PositiveInfinity;
            float wallAt = float.PositiveInfinity; RaycastHit wall = default;
            if (giantGone > 1.5f && Physics.Linecast(tip, end, out wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !wall.rigidbody)
                wallAt = wall.distance / Mathf.Max(1e-4f, step.magnitude);
            float soonest = Mathf.Min(Mathf.Min(foeAt, bossAt), Mathf.Min(floorAt, wallAt));
            if (soonest <= 1)
            {
                if (soonest == foeAt) GiantBurst(foe, tip + step * foeAt, way);
                else if (soonest == bossAt) GiantHome(g, tip + step * bossAt, way);
                else if (soonest == floorAt) GiantLand(tip + step * floorAt, Vector3.up, way);
                else GiantLand(wall.point, wall.normal, way);
                return;
            }
            if (giantAge > 4f) { RestGiant(); return; }
            giant.SetPositionAndRotation(giant.position + step, Quaternion.LookRotation(way));
            float moved = step.magnitude; giantGone += moved;
            if (giantGone < GiantGrow + moved) Grow(Mathf.SmoothStep(0, 1, giantGone / GiantGrow));
            spiralTip = giant.position + way * giantLength; spiralWay = way; spiralGone = Vector3.Distance(spiralTip, giantFrom);
            // It tears up the ground under it while it flies low.
            giantTrench -= moved;
            for (int k = 0; giantTrench <= 0 && k < 12; k++)
            {
                Trench(giant.position + way * (giantLength * .5f + giantTrench), way);
                giantTrench += .7f;
            }
            if (giantTrench <= 0) giantTrench = .7f;
            // The air ahead of the point is struck aside in a cone of light lines trailing off it.
            giantShock -= moved;
            for (int k = 0; giantShock <= 0 && k < 6; k++) { giantShock += .5f; Shock(giant.position + way * giantLength, way); }
            // Every few strides it breaks the air again: a ring of light with a hairline outside it, left
            // hanging where it was struck, so its whole way is strung with them.
            giantRing -= moved;
            if (giantRing <= 0)
            {
                giantRing += 4.5f;
                Vector3 broke = giant.position + way * giantLength * .8f;
                Boom(broke, way, 2.3f, Alpha(Gold, .55f), .3f);
                HairBoom(broke, way, 3.6f, Alpha(Daylight, .5f), .4f, .03f);
            }
            // The head runs so hot through the air it sheds sparks behind it.
            giantSpark -= moved;
            if (giantSpark <= 0)
            {
                giantSpark += .5f;
                Sparks(giant.position + way * giantLength * .9f, 3, 5f, -way);
            }
        }

        // Lines of light struck off the point and trailing back from it, opening out like the air parted
        // before a bow: a cone round the head, not a ring.
        void Shock(Vector3 tip, Vector3 way)
        {
            Vector3 side = Vector3.Cross(Vector3.up, way);
            side = side.sqrMagnitude < 1e-4f ? Vector3.right : side.normalized;
            Vector3 lift = Vector3.Cross(way, side);
            if (Vector3.Distance(tip, giantFrom) < 4f) return;
            for (int i = 0; i < 3; i++)
            {
                float a = Random.value * 6.2832f;
                Vector3 out_ = side * Mathf.Cos(a) + lift * Mathf.Sin(a), back = (-way + out_ * .4f).normalized;
                var p = Emit(needle, tip + out_ * .08f, Quaternion.LookRotation(back), new Vector3(.05f, .05f, 1.2f), new Vector3(.012f, .012f, 3.4f), Alpha(Daylight, .5f), .14f);
                p.fade = 1.2f;
            }
        }

        // The ground under the great shaft is torn open as it passes low over it: a line burnt along it,
        // walls of earth thrown out to both sides, glowing rocks, and dust dragged along behind it.
        void Trench(Vector3 at, Vector3 way)
        {
            float strength = Mathf.Clamp01((4.5f - (at.y - giantGround)) / 3f);
            if (strength < .05f) return;
            Vector3 flat = new Vector3(way.x, 0, way.z);
            flat = flat.sqrMagnitude < 1e-4f ? Vector3.forward : flat.normalized;
            Vector3 side = Vector3.Cross(Vector3.up, flat), low = new Vector3(at.x, giantGround + .1f, at.z);
            // The heat of the head scorches a line along the bottom of it.
            if (strength > .4f) { var burn = Emit(needle, low - Vector3.up * .005f - flat * .4f, Quaternion.LookRotation(flat), new Vector3(.12f, .01f, 1f), new Vector3(.18f, .01f, 1.1f), Alpha(Ember, .7f * strength), 1.1f); burn.fade = .9f; burn.soft = .8f; }
            // Its wake cut in the ground in fine lines of fire, opening out behind it.
            if (strength > .3f && (giantVee++ & 1) == 0) Vee(low + Vector3.up * .01f, flat, 3.4f, 4.4f, Alpha(Ember, .75f * strength), .7f, true);
            for (int s = -1; s <= 1; s += 2)
            {
                var q = Haze(orb, low + side * s * .5f, Quaternion.identity, new Vector3(.5f, .3f, .5f), new Vector3(1.8f, 1.3f, 1.8f) * Mathf.Lerp(.6f, 1f, strength), Alpha(Earth, .5f * strength), 1.1f);
                q.velocity = side * s * 4.5f + Vector3.up * 1.5f; q.fade = 1f;
            }
            var p = Haze(orb, low + Vector3.up * .3f, Quaternion.identity, new Vector3(.6f, .3f, .6f), new Vector3(2f, 1.1f, 2f), Alpha(Earth, .5f * strength), 1.2f);
            p.velocity = flat * 6f + Vector3.up * .6f; p.fade = 1.1f;
            if (strength > .5f) Rocks(low, 2, 3f, 5.5f, .13f, 1.2f);
        }

        // It goes a third of its length into the guardian and stays in it, burning, while the guardian
        // reels. If the blow felled the guardian it stands in the ground where the guardian was.
        void GiantHome(Transform g, Vector3 point, Vector3 way)
        {
            giantHitGuardian = true;
            // In through the helmet it is a headshot (TrailSkills.Head.cs).
            int dealt = SmiteGuardian(giantGuardianPower, giantSkullBoss || GuardianHeadOn(point, way, HeadGiant, 1f, 3f) ? Bonus(giantGuardianPower) : 0, true, 3);
            Halted(); Grow(1);
            Vector3 ground = new Vector3(point.x, giantGround, point.z);
            Engulf(ground, way, null);
            if (g && g.gameObject.activeInHierarchy)
            {
                giant.SetPositionAndRotation(point + way * giantLength * .35f - way * giantLength, Quaternion.LookRotation(way));
                giantHost = g; giantHostPoint = g.InverseTransformPoint(giant.position); giantHostTurn = Quaternion.Inverse(g.rotation) * giant.rotation;
                giantState = Lodged; giantUntil = Time.time + WarriorRun.BrokenFor; giantSpark = 0;
            }
            else Stand(ground, Vector3.up, way);
            Cataclysm(point, ground, way, true, dealt > 0);
        }

        void GiantLand(Vector3 point, Vector3 normal, Vector3 way)
        {
            Halted(); Grow(1);
            Vector3 ground = normal.y > .7f ? point : new Vector3(point.x, giantGround, point.z);
            bool dealt = Engulf(ground, way, null);
            Stand(point, normal, way);
            Cataclysm(point, ground, way, false, dealt);
        }

        // It went into a foe: it goes off there and then, and is left standing in the ground under the blow.
        void GiantBurst(FieldSlime foe, Vector3 point, Vector3 way)
        {
            Halted(); Grow(1);
            Vector3 ground = new Vector3(point.x, foe ? foe.transform.position.y : giantGround, point.z);
            // In through the head, the one it struck takes the blow twice over (TrailSkills.Head.cs).
            int head = foe && (foe == giantSkull || HeadOn(foe, point, way, HeadGiant, 1f, foe.AimSize * 2 + 2f)) ? Bonus(giantPower) : 0;
            bool dealt = Engulf(ground, way, foe, head);
            Stand(ground, Vector3.up, way);
            Cataclysm(point, ground, way, true, dealt);
        }

        // The blow takes every foe within GiantBlast of it whole, at once, and flings each out from it; the
        // guardian too if it stands that close (it breaks, as if struck). `struck`, the foe the shaft went
        // into, is taken even if it stands a little outside.
        bool Engulf(Vector3 centre, Vector3 way, FieldSlime struck, int head = 0)
        {
            bool dealt = false;
            Vector3 flat = new Vector3(way.x, 0, way.z);
            flat = flat.sqrMagnitude < 1e-4f ? Vector3.forward : flat.normalized;
            if (actors != null && HitSlime != null)
                for (int i = 0; i < actors.Count; i++)
                {
                    var s = actors[i];
                    if (!s || !s.Alive || giantHit.Contains(s)) continue;
                    Vector3 off = s.transform.position - centre; off.y = 0;
                    float reach = GiantBlast + s.HitRadius;
                    if (s != struck && off.sqrMagnitude > reach * reach) continue;
                    giantHit.Add(s);
                    if (Smite(s, giantPower, s == struck ? head : 0, 3)) dealt = true;
                    if (s && s.Alive) s.Shove((off.sqrMagnitude > .04f ? off.normalized : flat) * GiantShove);
                }
            var g = Guardian != null ? Guardian() : null;
            if (!giantHitGuardian && g && g.gameObject.activeInHierarchy)
            {
                Vector3 off = g.position - centre; off.y = 0;
                if (off.magnitude <= GiantBlast + 1.25f)
                {
                    giantHitGuardian = true;
                    int got = Sunder != null ? Sunder(giantGuardianPower) : HitGuardian != null ? HitGuardian(giantGuardianPower) : 0;
                    if (got > 0) dealt = true;
                }
            }
            return dealt;
        }

        // Left standing where it went in, its head dug down, until it is worked into the earth.
        void Stand(Vector3 point, Vector3 normal, Vector3 way)
        {
            Vector3 flat = new Vector3(way.x, 0, way.z);
            if (normal.y > .7f && way.y > -.6f && flat.sqrMagnitude > 1e-4f) way = (flat.normalized + Vector3.down * 1.1f).normalized;
            giant.SetPositionAndRotation(point - way * giantLength * .6f, Quaternion.LookRotation(way));
            giantSunk = giant.position; giantState = Standing; giantUntil = Time.time + GiantStands;
        }

        // The great shaft's blow, a falling star's: a glare with a hard star of light across it, a dome of
        // light swelling out over the ground with a whiter one inside it and rings of light racing out
        // under them, a pillar of light standing up in a broad glow, rays and tongues of fire thrown out,
        // cracks of fire racing out from a molten crater and glowing on, earth bursting up in a dome and a
        // column and flung out in streaks, rocks and sparks in arcs, waves of dust along the ground, and
        // dust left hanging over it all.
        void Cataclysm(Vector3 hit, Vector3 ground, Vector3 way, bool body, bool dealt)
        {
            // Close to the archer the glare and the clouds are smaller, so the guardian it broke stays in
            // sight, and the domes of light stop short of the archer instead of closing over their eyes.
            Vector3 off = ground - giantFrom; off.y = 0;
            float room = off.magnitude, near = Mathf.Clamp01((room - 2.5f) / 9f), glare = Mathf.Lerp(.3f, 1f, near), big = Mathf.Lerp(.55f, 1f, near), soft = Mathf.Lerp(.45f, 1f, near);
            Glow(hit + Vector3.up * .5f, new Color(1f, .8f, .55f), 9f, 28f, .9f);
            Flare(hit, 4.6f * glare, Gold, .18f);
            Halo(hit, 6f * glare * soft, Alpha(Fire, .6f), .4f);
            // A white instant, soft at its edge so it reads as glare, not as a white ball.
            var white = Haze(orb, hit, Quaternion.identity, Vector3.one * .3f, Vector3.one * 5f * glare * soft, Alpha(Flash, .9f), .12f);
            white.fade = 2.2f; white.soft = 1.8f;
            // The edge of the blast: a dome of light, a whiter one inside it, and rings racing out under them.
            float dome = Mathf.Min(9f * big, room - 1.6f), core = Mathf.Min(5.5f * big, room - 2.2f);
            if (dome > 1f) Shell(ground, dome, .6f, Alpha(Gold, .95f), .45f);
            if (core > .8f) Shell(ground, core, .7f, Alpha(Daylight, .8f), .3f);
            Shockwave(ground, 20f * big, Alpha(Daylight, .95f), .42f);
            Shockwave(ground, 13f * big, Alpha(Fire, .85f), .6f, .07f);
            // Cut fine over all of it: hairlines racing out past the rings one after another, the ground
            // scored in a great star of thin rays with a finer one turning inside it, a star of fine rays
            // across the flare, and round the pillar blades of light standing up in three tiers, the inner
            // the tallest, each a breath after the one inside it. None of the tiers reaches the archer.
            Hairline(ground, 26f * big, Alpha(Daylight, .7f), .5f, .03f);
            Hairline(ground, 17f * big, Alpha(Gold, .6f), .66f, .11f);
            Hairline(ground, 9.5f * big, Alpha(Gold, .5f), .85f, .22f);
            Score(ground, Mathf.Min(13f * big, Mathf.Max(3f, room - 3.5f)), Alpha(Gold, .9f), .75f).spin = new Vector3(0, 14f, 0);
            Score(ground, Mathf.Min(7f * big, Mathf.Max(2f, room - 3.5f)), Alpha(Daylight, .85f), .5f, .03f).spin = new Vector3(0, -22f, 0);
            Star(hit, 7.5f * glare, Alpha(Daylight, .9f), .16f);
            float tier = Mathf.Min(2.4f * big, room - 2.6f);
            if (tier > .6f) Crown(ground, tier, 10f * glare, Alpha(Daylight, .95f), .5f, .03f, true);
            tier = Mathf.Min(5f * big, room - 2.2f);
            if (tier > 1.2f) Crown(ground, tier, 5.5f * big, Alpha(Gold, .85f), .62f, .1f, true);
            tier = Mathf.Min(8f * big, room - 1.8f);
            if (tier > 2f) Crown(ground, tier, 2.8f * big, Alpha(Fire, .75f), .74f, .17f, true);
            // A pillar of light standing up in a broad glow of gold; close in, only a slim one.
            Pillar(ground, 20f, 3.4f * glare * soft, Gold, .7f);
            if (near > .3f) Emit(beam, ground, Quaternion.identity, new Vector3(8f, 9f, 8f) * glare, new Vector3(2.5f * glare, 22f, 2.5f * glare), Alpha(Gold, .3f * near), .6f).fade = 1.4f;
            Rays(hit, Mathf.RoundToInt(12 + 10 * near), 7.5f * big, Gold, .36f, body ? way : Vector3.zero);
            Tongues(ground, 12, 6f * big, .5f);
            // A wave of light runs out across the ground.
            var wave = Emit(disc, ground + Vector3.up * Skim, Quaternion.identity, Vector3.one * 1f, Vector3.one * 15f * big, Alpha(Fire, .35f), .42f);
            wave.soft = 1.2f; wave.fade = 1.5f;
            if (body)
            {
                Thud(hit, true, way); Thud(hit + way * .8f, true, way);
            }
            Crater(ground, 2.6f, true);
            // The crater is left molten, with cracks of fire racing out of it that glow on after.
            var molten = Emit(disc, ground + Vector3.up * (Skim - .005f), Quaternion.identity, Vector3.one * .6f, Vector3.one * 3.6f, Alpha(Ember, .9f), 2.8f);
            molten.soft = .9f; molten.fade = .9f;
            Cracks(ground, 16, 7.5f * big, 2.8f, giantFrom);
            // The earth bursts up in a dome just after the light, climbs in a column, each lump faster than
            // the one under it and drawn out tall so they run together, and mushrooms out at the top;
            // streaks of it are flung out all round.
            var earth = Haze(orb, ground + Vector3.up * .3f, Quaternion.identity, new Vector3(1.6f, 1f, 1.6f) * big, new Vector3(7.5f, 3.8f, 7.5f) * big, Alpha(Dirt, .6f), 1.2f, .05f);
            earth.velocity = Vector3.up * .8f; earth.fade = .8f;
            for (int k = 0; k < 4; k++)
            {
                Vector3 jitter = new Vector3(Random.Range(-.4f, .4f), 0, Random.Range(-.4f, .4f)) * big;
                float rise = Random.Range(5f, 11f) * big, wide = Random.Range(1.6f, 2.4f) * big;
                var lump = Haze(orb, ground + Vector3.up * .5f * big + jitter, Quaternion.identity, new Vector3(.5f, .9f, .5f) * wide, new Vector3(1.2f, 2.4f, 1.2f) * wide, Alpha(k % 3 == 0 ? Soil : Dirt, .6f), Random.Range(1.3f, 1.8f), .05f + k * .025f);
                lump.velocity = Vector3.up * rise + jitter * 1.5f; lump.gravity = rise * .55f; lump.fade = .8f;
            }
            for (int k = 0; k < 5; k++)
            {
                float a = k * Mathf.PI * 2 / 5 + Random.Range(-.3f, .3f);
                Vector3 out_ = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var head = Haze(orb, ground + Vector3.up * 3.5f * big, Quaternion.identity, Vector3.one * 1.2f * big, new Vector3(3.6f, 2.4f, 3.6f) * big, Alpha(Dirt, .55f), 2f, .2f);
                head.velocity = (Vector3.up * 3.2f + out_ * 2.6f) * big; head.fade = .9f;
            }
            Jets(ground, 18, 13f * big, 1.6f * big);
            DustRing(ground, 16, 13f, 1.6f, .95f, giantFrom);
            Haze(orb, ground + Vector3.up * .1f, Quaternion.identity, new Vector3(1f, .2f, 1f), new Vector3(16f, .6f, 16f) * big, Alpha(Earth, .55f), .9f).fade = 1.6f;
            Haze(orb, ground + Vector3.up * .06f, Quaternion.identity, new Vector3(.8f, .15f, .8f), new Vector3(11f, .4f, 11f) * big, Alpha(Soil, .5f), .75f, .07f).fade = 1.5f;
            // Rocks broken out of the crater and thrown out in arcs.
            Rocks(ground + Vector3.up * .2f, 18, 6f, 11f, .3f * big, 1.1f);
            Embers(ground, 30, 9f, 1.1f);
            Sparks(hit, 60, 17f, body ? way : Vector3.zero);
            Sparks(ground + Vector3.up * .2f, 30, 11f);
            var hang = Haze(orb, ground + Vector3.up * 1.2f, Quaternion.identity, new Vector3(4f, 1.2f, 4f) * big, new Vector3(11f, 3.5f, 11f) * big, Alpha(Earth, .34f * big), 3.2f, .3f);
            hang.velocity = Vector3.up * .3f; hang.fade = 1.3f;
            Hear("Cataclysm", ground, 1f, 60f);
            Jolt(ground, 1f);
            if (dealt) Hear("Smite", hit, 1f, 24f);
        }
    }
}
