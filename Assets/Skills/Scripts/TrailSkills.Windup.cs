using UnityEngine;

namespace BladeTrail
{
    // A skill drawn on the string is drawn on the bow's own arrow, a real one, and the arrow is filled with
    // its power as it is drawn: the power comes in from the archer's hand at the nock and climbs to the
    // point, veins of light running up the wood ahead of it, the real arrow coming apart into light behind
    // them, and the arrow's shape in light standing in its place (the Imbue shader). The point is filled
    // last, as the draw comes to its end, and is then the whitest of it. Nothing catches fire and nothing
    // stands up off the head: the whole arrow is what shines. By the loose it is filled all through, so
    // nothing of the plain arrow leaves the string: the shot flies as the light it was changed into, and
    // leaves nothing of the real arrow behind where it lands.
    // All three draw sparks in to the arrow from all round ahead of it while it fills (DrawIn), more and
    // from farther out the stronger the skill, and draw sparks, streaks and dust in from all round to the
    // archer (Gather for 2 and 3, the ultimate's own Brace for 4), with a sound that swells for as long
    // as the draw lasts. The storm (2) is snatched back and held while it fills orange, quick and close;
    // the rain (3) is held on the aim and fills gold, fuller; the ultimate (4) is drawn longest, fills
    // white-gold with the most drawn in from farthest, and once away swells into the great arrow
    // (TrailSkills.Ultimate.cs). Only the one arrow is on the string, the light on the end held under the
    // eyes is kept low, and the rest of it is out past the bow hand.
    public sealed partial class TrailSkills
    {
        // The skill on the string (-1 for none) and when it was last reported, and how much of the arrow
        // has been filled (0 to 1, the whole of it from nock to point).
        int windSkill = -1; float windSeen = -1, windChange, windMote;
        // Where the head of the arrow on the string is, for what is drawn in to it (Gather), and the
        // fastest anything drawn in may go to catch up with it when the archer turns.
        Vector3 gatherTo; const float HomeFastest = 22f;
        // The bow's arrow wears the changed skins while it is drawn, and is put back once the bow has let
        // it go (the bow hides it then) or a moment after a draw broken off.
        bool windDressed; float windUndress = -1;
        Light windLight;
        // The bodies of the sparks drawn in: blended, not added, so they still show orange or gold against
        // a pale cliff or the sky, where added light only goes white.
        static readonly Color FlameBody = new Color(1f, .52f, .16f, 1), GoldBody = new Color(1f, .7f, .22f, 1);

        // ---------------------------------------------------------------- the change

        // Along the arrow's own length, nock to point.
        const float ArrowPoint = .752f, ArrowNock = -.004f;
        // A shaft loosed before it was filled finishes filling in the air, over this long. The light on the
        // string is dimmed this far towards the nock, held under the eyes, and in the air a little.
        const float ChangeTime = .16f, NockedRear = .35f, FlyingRear = .8f;
        static readonly int FrontId = Shader.PropertyToID("_Front"), HeatId = Shader.PropertyToID("_Heat"),
            FlowId = Shader.PropertyToID("_Flow"), BurnId = Shader.PropertyToID("_Burn"), CoreId = Shader.PropertyToID("_Core"),
            RearId = Shader.PropertyToID("_Rear");
        // What each skill's light is (1 the storm, 2 the rain, 3 the ultimate): the colour of its body, the
        // white of its core and head, and how fast its pulses run up the arrow to the head.
        static readonly Color[] ImbueBurn = { Color.clear, new Color(1f, .4f, .1f, 1), new Color(1f, .62f, .2f, 1), new Color(1f, .78f, .48f, 1) };
        static readonly Color[] ImbueCore = { Color.clear, new Color(1f, .8f, .5f, 1), new Color(1f, .9f, .66f, 1), new Color(1f, .96f, .88f, 1) };
        static readonly float[] ImbueFlow = { 0, 2.2f, 1.1f, 1.5f };
        // The bow's arrow and its own skins, and the same skins made to change (one for each part of it).
        MeshRenderer nockedR; Material[] plainSkins, imbuedSkins; MaterialPropertyBlock imbueBlock;

        void PrepareImbue(GameObject model)
        {
            nockedR = model ? model.GetComponent<MeshRenderer>() : null;
            var shader = Resources.Load<Shader>("TrailFX/Imbue");
            if (!nockedR || !shader || !shader.isSupported) { nockedR = null; return; }
            plainSkins = nockedR.sharedMaterials;
            imbuedSkins = new Material[plainSkins.Length];
            for (int i = 0; i < plainSkins.Length; i++)
            {
                var plain = plainSkins[i];
                var m = new Material(shader) { name = "Skill • imbued " + (plain ? plain.name : i.ToString()) };
                if (plain)
                {
                    if (plain.HasProperty("_Color")) m.color = plain.color;
                    if (plain.HasProperty("_MainTex")) { m.mainTexture = plain.mainTexture; m.mainTextureScale = plain.mainTextureScale; m.mainTextureOffset = plain.mainTextureOffset; }
                    if (plain.HasProperty("_BumpMap") && plain.GetTexture("_BumpMap"))
                    {
                        m.SetTexture("_BumpMap", plain.GetTexture("_BumpMap"));
                        if (plain.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", plain.GetFloat("_BumpScale"));
                    }
                    if (plain.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", plain.GetFloat("_Glossiness"));
                    if (plain.HasProperty("_Metallic")) m.SetFloat("_Metallic", plain.GetFloat("_Metallic"));
                }
                imbuedSkins[i] = m;
            }
            imbueBlock = new MaterialPropertyBlock();
        }

        // Where the edge of the change stands along the arrow once `change` of it has been filled: just
        // behind the nock at none, just past the point at all of it.
        static float Front(float change) { return Mathf.Lerp(ArrowNock - .08f, ArrowPoint + .08f, change); }

        void Imbue(Renderer r, float change, float heat, int look, float rear = FlyingRear)
        {
            imbueBlock.Clear();
            imbueBlock.SetFloat(FrontId, Front(change)); imbueBlock.SetFloat(HeatId, heat); imbueBlock.SetFloat(RearId, rear);
            imbueBlock.SetFloat(FlowId, ImbueFlow[look]); imbueBlock.SetColor(BurnId, Dye(ImbueBurn[look])); imbueBlock.SetColor(CoreId, Dye(ImbueCore[look]));
            r.SetPropertyBlock(imbueBlock);
        }

        // A shaft dressed as one skill's (look 1 to 3), gone over `from` of the way as it leaves and burning
        // `glow` bright, or as a plain arrow (0). Any change left runs on in flight (Blaze). A shaft of fire
        // drags no pale wake of air behind it.
        void Wear(Flight f, int look, float from = 0, float glow = 1)
        {
            if (imbuedSkins == null || !f.bodyR) { f.look = 0; return; }
            bool was = f.look > 0;
            f.look = look; f.changed = from; f.glow = glow;
            if (look > 0)
            {
                if (!was) f.bodyR.sharedMaterials = imbuedSkins;
                Imbue(f.bodyR, from, glow, look);
                if (f.wake) f.wake.widthMultiplier = 0;
            }
            else if (was) { f.bodyR.sharedMaterials = plainSkins; f.bodyR.SetPropertyBlock(null); }
        }

        // The bow's arrow has gone over `run` of the way, nock to point, burning `heat` bright.
        void Change(float run, float heat)
        {
            windChange = run;
            if (!nockedR) return;
            if (!windDressed) { nockedR.sharedMaterials = imbuedSkins; windDressed = true; }
            windUndress = -1;
            Imbue(nockedR, windChange, heat, windSkill, NockedRear);
        }

        // The bow's arrow as it was.
        void Undress()
        {
            windDressed = false; windUndress = -1;
            if (!nockedR) return;
            nockedR.sharedMaterials = plainSkins; nockedR.SetPropertyBlock(null);
        }

        // ---------------------------------------------------------------- the draw

        void MakeWindup()
        {
            if (windLight) return;
            windLight = new GameObject("Skill • drawn light").AddComponent<Light>();
            windLight.transform.SetParent(transform, false);
            windLight.type = LightType.Point; windLight.shadows = LightShadows.None; windLight.color = new Color(1f, .78f, .5f);
            windLight.range = 4f; windLight.enabled = false;
        }

        // Every frame a skill is drawn, `drawn` going from 0 to 1 at the loose. A draw that stops being
        // reported was broken off, and its arrow goes back to wood (Winding).
        public void Windup(int skill, float drawn)
        {
            var arrow = arrowModel ? arrowModel.transform : null;
            if (!arrow || skill < 1 || skill > 3 || !arrow.gameObject.activeInHierarchy) { EndWindup(); return; }
            MakeWindup();
            float now = Time.time;
            if (skill != windSkill)
            {
                EndWindup();
                windSkill = skill; windMote = 0;
            }
            windSeen = now;
            gatherTo = arrow.position + arrow.forward * Shaft * arrow.lossyScale.z;
            // Its sound goes with the arrow.
            if (charge && chargeSkill == skill && chargeFade < 0) charge.transform.position = arrow.position + arrow.forward * .4f;
            drawn = Mathf.Clamp01(drawn);
            if (skill == 1) StormWindup(arrow, drawn, now);
            else if (skill == 2) RainWindup(arrow, drawn, now);
            else UltimateWindup(arrow, drawn, now);
        }

        void Winding(float now)
        {
            if (windSeen >= 0 && now - windSeen > .12f) EndWindup();
            if (chargeFade >= 0 && charge)
            {
                float left = 1 - (Time.unscaledTime - chargeFade) / ChargeFade;
                if (left <= 0) { charge.Stop(); chargeFade = -1; chargeSkill = -1; }
                else charge.volume = ChargeVolume[chargeSkill] * left;
            }
            if (windDressed && windSkill < 0 && (now >= windUndress || !nockedR || !nockedR.gameObject.activeInHierarchy)) Undress();
        }

        // The draw is over: let go, or broken off. Its sound has run its length at the loose; broken off,
        // it dies away.
        void EndWindup()
        {
            if (windSkill >= 0 && charge && chargeSkill == windSkill && charge.isPlaying && chargeFade < 0) chargeFade = Time.unscaledTime;
            windSkill = -1; windSeen = -1; windChange = 0;
            if (windDressed && windUndress < 0) windUndress = Time.time + .3f;
            if (windLight) windLight.enabled = false;
            // What was on its way in to a spot on the arrow goes on as it was going: the arrow may be put
            // back on the string or in the quiver now, and nothing should chase it there.
            for (int i = 0; i < pieces.Count; i++)
                if (pieces[i].onto != null) { pieces[i].home = false; pieces[i].onto = null; }
        }

        // How much of the arrow the skill let go had filled on the string. The shaft that leaves carries it
        // on; it leaves with no blaze at its head, which only kindles a few strides out (Blaze).
        float TakeWind(int skill)
        {
            float change = windSkill == skill ? windChange : 0;
            EndWindup();
            return change;
        }

        // ---------------------------------------------------------------- the sound of the draw

        // Each skill's sound of being drawn (0 the piercing shot to 3 the ultimate): no fire catching in
        // any of them. The piercing shot is a strong shot, not a charge: only the heavy bow hauled back and
        // held. The others are the string, air rushing in and a power rising, swelling to the loose. Each is
        // made as long as its skill's draw and is played at the speed that makes it last the draw exactly,
        // from a voice of its own, so it follows the arrow and dies away if the draw is broken off.
        static readonly string[] ChargeKeys = { "PierceDraw", "StormDraw", "RainDraw", "UltimateDraw" };
        static readonly float[] ChargeVolume = { .55f, .7f, .82f, 1f }, ChargeReach = { 12f, 16f, 20f, 28f };
        const float ChargeFade = .15f;
        AudioClip[] chargeClips; AudioSource charge; int chargeSkill = -1; float chargeFade = -1;

        public void Charge(int skill, Vector3 at, float time)
        {
            if (skill < 0 || skill >= ChargeKeys.Length || time <= 0) return;
            if (chargeClips == null)
            {
                chargeClips = new AudioClip[ChargeKeys.Length];
                for (int i = 0; i < ChargeKeys.Length; i++) chargeClips[i] = Resources.Load<AudioClip>("TrailSounds/" + ChargeKeys[i]);
            }
            var clip = chargeClips[skill];
            if (!clip) return;
            if (!charge)
            {
                charge = new GameObject("Skill • drawn sound").AddComponent<AudioSource>();
                charge.transform.SetParent(transform, false);
                charge.playOnAwake = false; charge.loop = false; charge.dopplerLevel = 0;
                charge.spatialBlend = .7f; charge.rolloffMode = AudioRolloffMode.Linear;
            }
            charge.transform.position = at;
            charge.maxDistance = ChargeReach[skill]; charge.minDistance = 1.6f;
            charge.clip = clip; charge.pitch = Mathf.Clamp(clip.length / time, .75f, 1.35f);
            charge.volume = ChargeVolume[skill];
            charge.Play();
            chargeSkill = skill; chargeFade = -1;
        }

        // The light of the filling arrow cast round it, from out along it past the bow hand.
        void Lit(Transform arrow, Color colour, float range, float strength)
        {
            windLight.enabled = strength > .01f;
            windLight.transform.position = arrow.TransformPoint(0, 0, ArrowPoint * .7f);
            windLight.color = Dye(colour); windLight.range = range; windLight.intensity = strength;
        }

        // A point on the bow's arrow, kept out past the bow hand: `least` of the way along it or more.
        static Vector3 OnArrow(Transform arrow, float least)
        {
            return arrow.TransformPoint(0, 0, Random.Range(least * ArrowPoint, ArrowPoint));
        }

        // Sparks drawn in to the bow's arrow from all round: each starts `near` to `far` out from the head
        // or from the shaft (past `least` of it), never from behind it towards the
        // eyes, and arrives over its life of `shortest` to `longest`, one every `every` seconds. Two in
        // five are white-hot, the rest `colour`.
        void DrawIn(Transform arrow, Vector3 tip, Vector3 way, float least, float every, float near, float far,
            float shortest, float longest, Vector3 from, Vector3 to, Color colour)
        {
            windMote -= Time.deltaTime;
            for (int k = 0; windMote <= 0 && k < 4; k++)
            {
                windMote += every;
                Vector3 at = Random.value < .5f ? tip : OnArrow(arrow, least);
                Vector3 off = Random.onUnitSphere * Random.Range(near, far);
                if (Vector3.Dot(off, way) < 0) off = Vector3.Reflect(off, way);
                float life = Random.Range(shortest, longest);
                var p = Emit(needle, at + off, Quaternion.LookRotation(-off), from, to, Random.value < .4f ? Hot : colour, life);
                p.velocity = -off / life; p.align = true; p.fade = .5f;
                // The archer may turn while drawing: it keeps after its own spot on the arrow.
                p.home = true; p.stop = 0; p.onto = arrow; p.spot = arrow.InverseTransformPoint(at);
            }
        }

        // ---------------------------------------------------------------- drawn in from all round

        // As the storm (1) or the rain (2) is drawn, what the ultimate's Brace does with its stones: embers
        // of its fire hang all round the archer, in the air ahead and to the sides, and are drawn in to the
        // bow one after another over `time`, shrinking as they go into it; streaks rush in with them, and
        // dust is drawn in along the ground to the feet. Nothing reaches the eyes: all of it ends short of
        // the bow. The rain's are a few more, gold, and from farther out and higher. They go to `bow`,
        // the head of the arrow on the string. Few enough that each is seen on its own: a busy swarm of
        // them only cluttered the view.
        public void Gather(int skill, Vector3 feet, Vector3 ahead, float time, Vector3 bow)
        {
            ahead.y = 0; ahead = ahead.sqrMagnitude < 1e-4f ? Vector3.forward : ahead.normalized;
            bool rain = skill == 2;
            Color fire = rain ? Gold : Ember;
            int embers = rain ? 22 : 16, streaks = rain ? 8 : 6, motes = rain ? 6 : 5;
            // Until the draw reports where the arrow's head is, it is where the draw will put it.
            gatherTo = bow;
            for (int i = 0; i < embers; i++)
            {
                // Three in four ahead and to the sides, where the archer sees them; the rest from anywhere.
                float a = i % 4 != 3 ? Random.Range(-85f, 85f) : Random.Range(-180f, 180f);
                float r = rain ? Random.Range(2.2f, 5f) : Random.Range(1.8f, 4.2f), high = rain ? Random.Range(.4f, 3.6f) : Random.Range(.2f, 2.4f);
                Vector3 at = feet + Quaternion.AngleAxis(a, Vector3.up) * ahead * r + Vector3.up * high;
                float d = Random.Range(0f, time * .9f), life = rain ? Random.Range(.55f, .9f) : Random.Range(.45f, .75f);
                // Never so long that it is still on its way in once the arrow has gone.
                life = Mathf.Min(life, Mathf.Max(.2f, time - d + .05f));
                // A spark pointing the way it is drawn: a body of flame that stays orange (or gold) against
                // pale ground or sky, white-hot inside, drawn out a little as it speeds in.
                float big = Random.Range(.035f, .055f) * (rain ? 1.1f : 1f);
                // It goes out short of the bow, so none of them flares up big right under the eyes.
                Vector3 v = (bow - at) * (Mathf.Max(0, 1 - .6f / Vector3.Distance(bow, at)) / life), shape = new Vector3(big, big, big * 4.5f), end = new Vector3(big * .4f, big * .4f, big * 6f);
                Quaternion turn = Quaternion.LookRotation(v);
                var e = Haze(needle, at, turn, shape, end, Alpha(rain ? GoldBody : FlameBody, .9f), life, d, 0);
                e.velocity = v; e.align = true; e.fade = .3f; e.lit = 0; e.soft = .8f; e.home = true; e.stop = .6f;
                var c = Emit(needle, at, turn, shape * .5f, end * .5f, i % 3 == 0 ? Hot : fire, life, d);
                c.velocity = v; c.align = true; c.fade = .3f; c.home = true; c.stop = .6f;
            }
            for (int i = 0; i < streaks; i++)
            {
                float a = i % 3 != 2 ? Random.Range(-75f, 75f) : Random.Range(-160f, 160f);
                float r = rain ? Random.Range(4f, 6f) : Random.Range(3.2f, 5f), high = rain ? Random.Range(.6f, 4.2f) : Random.Range(.3f, 2.6f);
                float d = Random.Range(0f, time * .85f), speed = rain ? Random.Range(6f, 8f) : Random.Range(7f, 9.5f);
                Vector3 at = feet + Quaternion.AngleAxis(a, Vector3.up) * ahead * r + Vector3.up * high;
                Vector3 to = bow - at; float far = to.magnitude; to /= far;
                float life = Mathf.Max(.15f, (far - 1.3f) / speed);
                var s = Emit(needle, at, Quaternion.LookRotation(to), new Vector3(.026f, .026f, .4f), new Vector3(.014f, .014f, 1.2f),
                    Alpha(i % 4 == 0 ? Hot : fire, .9f), life, d);
                s.velocity = to * speed; s.fade = 1.1f; s.home = true; s.stop = 1.3f; s.align = true;
            }
            for (int i = 0; i < motes; i++)
            {
                float a = i * 360f / motes + Random.Range(-12f, 12f), r = rain ? Random.Range(3f, 4.5f) : Random.Range(2.6f, 4f);
                float d = i * time / (motes + 3f), left = Mathf.Max(.2f, time - d);
                Vector3 at = feet + Quaternion.AngleAxis(a, Vector3.up) * ahead * r + Vector3.up * .12f, inward = feet - at; inward.y = 0;
                var p = Haze(orb, at, Quaternion.identity, new Vector3(.8f, .3f, .8f), new Vector3(.25f, .12f, .25f), Alpha(Earth, .5f), left, d);
                p.velocity = inward / left * .8f; p.fade = .6f;
            }
            // Fine rings cut on the ground closing on the feet as it is drawn: one for the storm, two for
            // the rain (the ultimate's Brace has four).
            for (int i = 0; i < (rain ? 2 : 1); i++)
            {
                var closing = Emit(Hair, feet + Vector3.up * (Skim + .01f), Quaternion.identity, Vector3.one * (rain ? 5.4f : 4.2f), Vector3.one * .9f, Alpha(fire, .45f), .5f, time * (.3f + .35f * i));
                closing.soft = .8f; closing.fade = 1.4f;
            }
        }

        // ---------------------------------------------------------------- 2: the storm

        // Snatched back with the bow canted flat: it fills orange from the hand up, quick, sparks drawn in
        // to it fast and close from all round.
        void StormWindup(Transform arrow, float drawn, float now)
        {
            Vector3 way = arrow.forward, tip = arrow.position + way * Shaft * arrow.lossyScale.z;
            float run = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.04f, .8f, drawn));
            float caught = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.02f, .7f, drawn));
            Change(run, Mathf.Lerp(.6f, 1.4f, caught));
            DrawIn(arrow, tip, way, .4f, Mathf.Lerp(.1f, .045f, caught), .45f, .9f, .14f, .22f,
                new Vector3(.018f, .018f, .11f), new Vector3(.006f, .006f, .035f), Ember);
            Lit(arrow, new Color(1f, .62f, .32f), 3.5f, 1.4f * run);
        }

        // ---------------------------------------------------------------- 3: the rain

        // Held on the aim: it fills gold from the hand up, slower, sparks drawn in to it from all round,
        // more of them and from farther out than the storm's.
        void RainWindup(Transform arrow, float drawn, float now)
        {
            Vector3 way = arrow.forward, tip = arrow.position + way * Shaft * arrow.lossyScale.z;
            float run = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.04f, .88f, drawn));
            float caught = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.03f, .75f, drawn));
            Change(run, Mathf.Lerp(.55f, 1.25f, caught));
            DrawIn(arrow, tip, way, .3f, Mathf.Lerp(.09f, .04f, caught), .55f, 1.05f, .18f, .27f,
                new Vector3(.021f, .021f, .13f), new Vector3(.007f, .007f, .04f), Gold);
            Lit(arrow, Gold, 4f, 1.7f * run);
        }

        // ---------------------------------------------------------------- 4: the ultimate

        // Drawn longest while the ground gives (Brace): it fills white-gold from the hand up, heavy, the most
        // sparks drawn in to it from farthest out, and the ground round it lit more and more.
        void UltimateWindup(Transform arrow, float drawn, float now)
        {
            Vector3 way = arrow.forward, tip = arrow.position + way * Shaft * arrow.lossyScale.z;
            float run = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.04f, .9f, drawn)), heat = Mathf.SmoothStep(0, 1, drawn);
            Change(run, Mathf.Lerp(.7f, 2f, heat));
            DrawIn(arrow, tip, way, .35f, Mathf.Lerp(.05f, .016f, heat), .6f, 1.15f, .2f, .3f,
                new Vector3(.025f, .025f, .16f), new Vector3(.008f, .008f, .05f), Ember);
            Lit(arrow, new Color(1f, .8f, .55f), 4f + 4f * heat, 3f * heat);
        }
    }
}
