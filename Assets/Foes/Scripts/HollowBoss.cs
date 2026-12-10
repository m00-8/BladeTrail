using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    // The succubus queen and her court. She is not in the hollow when the player walks in: a star is cut
    // into its floor, and its five points have to be walked in the order the star is drawn (each line of
    // it lights as it is walked) before the seal over her breaks and she comes down out of the heart of
    // the shrine. She fights as the succubi did, with a charm from afar and the back of her hand up
    // close; on top of that she has three ways of turning the floor against the player and three blows
    // of her own (HollowBoss.Patterns.cs), the last of them a spell that kills whoever is not standing in
    // the one warded point of the star when it goes off. What all of it looks like is in
    // HollowBoss.Draw.cs and TrailSkills.Hollow.cs.
    public sealed partial class HollowBoss : MonoBehaviour
    {
        // How many times the size of the succubus she is built from (2.5 m), and what it takes to bring her down.
        public const float Size = 1.75f;
        public const int Health = 2250;
        // The spell that ends everything is cast when her health first falls to each of these shares.
        static readonly float[] DoomAt = { .66f, .33f };
        const float TipReach = 1.3f, QuietFor = 45f;
        // The order the star is drawn in: every second point, and back to the first.
        static readonly int[] Path = { 0, 2, 4, 1, 3, 0 };

        public enum Stage { Asleep, Ritual, Summoning, Fight, Dying, Quiet }
        public Stage State { get; private set; }
        // The queen while she can be fought.
        public FieldSlime Queen => queen && queen.Alive ? queen : null;
        public bool Fighting => State == Stage.Summoning || State == Stage.Fight || State == Stage.Dying;
        public bool Dooming { get; private set; }
        public bool Raged { get; private set; }
        public int Lit { get; private set; }
        // What the player should be doing, for the HUD. Empty when the hollow has nothing to say.
        public string Goal
        {
            get
            {
                switch (State)
                {
                    case Stage.Ritual: return lacking != null ? "잠든 봉인  ·  " + (Earning != null ? Earning() : lacking) : Lit == 0 ? "바닥의 오망성  ·  빛나는 꼭짓점을 밟아 봉인을 깨우세요" : "봉인 " + Lit + "/5  ·  빛이 달리는 선을 따라 다음 꼭짓점으로";
                    case Stage.Summoning: return "봉인이 풀립니다";
                    case Stage.Fight: return Dooming ? "매혹의 종언  ·  하얗게 빛나는 문양 안으로!" : "서큐버스 여왕  ·  바닥의 붉은 표식을 피하세요";
                    case Stage.Quiet: return "여왕이 쓰러졌습니다  ·  봉인은 한동안 잠들어 있습니다";
                    default: return "";
                }
            }
        }

        // Back to the walker. A blow: how much, where from, how hard it throws the player back (0 for
        // not at all) and whether a dash carries them through it.
        public System.Action<int, Vector3, float, bool> Strike;
        public System.Action<string, float> Say;
        public System.Action<string, Vector3, float, float, float> Sound;
        public System.Action<Vector3, float> Shake;
        public System.Func<Vector3> Feet;
        // Her charms. `Sight` is the way the player is looking. `Lure` draws their feet towards a place at
        // so great a share of their own walking pace, and has to be said again every frame it lasts. `Enthral` lays a charm
        // on them: where it walks them to, for how long, and what it costs.
        public System.Func<Vector3> Sight;
        public System.Action<Vector3, float> Lure;
        // Set for a player in a headset: whatever carries them is kept even, never in jerks.
        public bool Even;
        public System.Action<Vector3, float, int> Enthral;
        // The star sleeps until whoever walks it carries what wakes it. `Lacking` says what they are still
        // without, or nothing, and `Earning` how far along they are to having it; `Bearing` names what
        // they brought, if they had to bring anything.
        public System.Func<string> Lacking, Earning, Bearing;

        HuntGround ground; TrailSkills fx; HollowMood mood;
        FieldSlime queen; Vector3 centre;
        float litAt, quietUntil, nextMove, awaySince = -1; bool hinted;
        // What the star is still waiting for this frame, whether that has been said yet, and the point
        // last stepped on in vain.
        string lacking; bool turnedAway, treading; float deniedAt = -9; int deniedTip = -1;
        Coroutine move, scene; int lastMove = -1, dooms;
        readonly List<int> bag = new List<int>(6);

        public void Build(HuntGround hollow, TrailSkills effects, HollowMood weather)
        {
            ground = hollow; fx = effects; mood = weather; centre = HuntMap.Hollow;
            ground.Fell += OnFell;
            PrepareDraw();
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
        Vector3 Player => Feet != null ? Flat(Feet()) : centre;
        // The way from a place to the player, level; `fallback` when they are standing on it.
        Vector3 Towards(Vector3 from, Vector3 fallback)
        {
            Vector3 d = Flat(Player - from);
            return d.sqrMagnitude > .01f ? d.normalized : fallback;
        }
        void Hear(string key, Vector3 at, float volume = 1, float reach = 46, float pitch = 1) { if (Sound != null) Sound(key, at, volume, reach, pitch); }
        void Tell(string text, float seconds) { if (Say != null) Say(text, seconds); }
        void Jolt(Vector3 at, float amount) { if (Shake != null) Shake(at, amount); }
        void Hit(int damage, Vector3 from, float push, bool dodge) { if (Strike != null) Strike(damage, from, push, dodge); }

        void Update()
        {
            float now = Time.time, dt = Time.deltaTime;
            if (!ground || !ground.Running || Feet == null) { if (State != Stage.Asleep) Sleep(); return; }
            Vector3 feet = Player; float fromCentre = Flat(feet - centre).magnitude;
            lacking = State <= Stage.Ritual && Lacking != null ? Lacking() : null;
            switch (State)
            {
                case Stage.Asleep: State = Stage.Ritual; Reform(); break;
                case Stage.Ritual: Ritual(now, feet, fromCentre); break;
                case Stage.Fight: Fight(now, fromCentre); break;
                case Stage.Quiet: if (now >= quietUntil) { Reform(); State = Stage.Ritual; } break;
            }
            Hazards(now, dt, feet);
            Court(now, dt, feet);
        }

        // ---------------------------------------------------------------- the ritual

        bool IsLit(int tip)
        {
            for (int i = 0; i < Lit; i++) if (Path[i] == tip) return true;
            return false;
        }

        void Ritual(float now, Vector3 feet, float fromCentre)
        {
            if (lacking != null) { Refuse(now, feet, fromCentre); return; }
            if (!hinted && fromCentre < 17.5f)
            {
                hinted = true;
                string key = Bearing != null ? Bearing() : null;
                Tell((key != null ? key + "에 봉인이 깨어납니다" : "바닥에 오망성이 새겨져 있습니다") + "  ·  빛나는 꼭짓점부터 선을 따라 차례로 밟으세요", 4.5f);
                // What was brought is felt in the hands that carry it.
                if (key != null) { Hear("SealWake", centre + Vector3.up * 1.2f, .8f, 50); Jolt(feet, .08f); }
            }
            int next = Path[Lit];
            for (int k = 0; k < HuntMap.StarPoints; k++)
            {
                if (Flat(feet - HuntMap.StarTip(k)).sqrMagnitude > TipReach * TipReach) continue;
                if (k == next) { Kindle(now); return; }
                // A point out of turn puts the whole star out.
                if (Lit > 0 && !IsLit(k) && now - litAt > .5f) { Fizzle("순서가 어긋났습니다  ·  빛이 달리는 선을 따라가세요"); return; }
            }
            if (Lit > 0 && now - litAt > 40f) Fizzle("봉인의 불이 사그라졌습니다");
        }

        // The star lies dark under one who has not brought what wakes it: said once on the way in, and
        // again at any point stepped on, which sputters and goes out.
        void Refuse(float now, Vector3 feet, float fromCentre)
        {
            if (Lit > 0) Fizzle("봉인의 불이 사그라졌습니다");
            if (!turnedAway && fromCentre < 17.5f)
            {
                turnedAway = true;
                Tell("오망성의 봉인이 잠들어 있습니다  ·  " + lacking, 5f);
            }
            int on = -1;
            for (int k = 0; k < HuntMap.StarPoints && on < 0; k++)
                if (Flat(feet - HuntMap.StarTip(k)).sqrMagnitude <= TipReach * TipReach) on = k;
            // Once for each time a point is stepped onto, not for as long as it is stood on.
            if (on >= 0 && !treading)
            {
                Vector3 tip = HuntMap.StarTip(on);
                deniedAt = now; deniedTip = on;
                Tell("봉인이 반응하지 않습니다  ·  " + lacking, 3.5f);
                Hear("SealBreak", tip + Vector3.up, .4f, 30, .8f);
                Jolt(tip, .06f);
            }
            treading = on >= 0;
        }

        void Kindle(float now)
        {
            int tip = Path[Lit];
            Lit++; litAt = now;
            tipLitAt[tip] = now;
            // The line just walked catches, from the point left to the point reached.
            if (Lit >= 2) strokeLitAt[Lit - 2] = now;
            Vector3 at = HuntMap.StarTip(tip);
            if (fx) fx.SealCatch(at, Brazier(tip, -1), Brazier(tip, 1), Lit);
            // Each point has its own sound: the fire bigger and the gong lower as the star closes.
            Hear("SealLit" + Lit, at + Vector3.up, 1f, 50);
            Jolt(at, .12f);
            if (Lit < HuntMap.StarPoints) { Tell("봉인 " + Lit + "/5", 1.2f); return; }
            scene = StartCoroutine(Summon());
        }

        void Fizzle(string why)
        {
            for (int k = 0; k < HuntMap.StarPoints; k++)
                if (IsLit(k) && fx) fx.SealFizzle(HuntMap.StarTip(k), Brazier(k, -1), Brazier(k, 1));
            Hear("SealBreak", Player + Vector3.up, .9f, 40);
            Lit = 0; litAt = Time.time;
            for (int i = 0; i < 5; i++) { strokeLitAt[i] = -1; tipLitAt[i] = -1; }
            Tell(why, 2.4f);
        }

        // ---------------------------------------------------------------- she is called up

        IEnumerator Summon()
        {
            State = Stage.Summoning;
            float t0 = Time.time; float T() => Time.time - t0;
            // The last line closes the star by itself, and the whole seal blazes.
            strokeLitAt[4] = t0;
            Vector3 heart = centre + Vector3.up * 2.2f;
            Hear("SummonBuild", centre + Vector3.up * 3, 1f, 70);
            Tell("봉인이 풀립니다…", 2.4f);
            sealWant = 2.6f;
            int snapped = 0;
            while (T() < 1.95f)
            {
                float t = T();
                // The chains that held the heart down break one after another, and it rises out of the claws.
                while (snapped < 5 && t >= .5f + snapped * .24f) { Snap(snapped); snapped++; }
                float rise = Mathf.Clamp01(t / 1.95f);
                if (mood) { mood.HeartRise = 4.6f * rise * rise; mood.HeartSpin = 1 + 22 * rise * rise; }
                if (fx) fx.HeartDraw(heart + Vector3.up * 4.6f * rise * rise, rise);
                Jolt(centre, .05f + .1f * rise);
                yield return null;
            }
            // It bursts, and she is hanging in the air where it was, folded in her own wings.
            Vector3 burst = centre + Vector3.up * 6.8f;
            if (mood) mood.HeartShown = false;
            if (fx) fx.HeartShatter(burst);
            Hear("HeartBurst", burst, 1f, 80);
            Jolt(centre, .7f);
            Vector3 look = Towards(centre, HuntMap.StarWay(0));
            queen = ground.Summon(centre);
            if (!queen) { State = Stage.Ritual; Fizzle("봉인이 다시 닫혔습니다"); yield break; }
            queen.Warded = true; queen.Direct(true); queen.Place(centre, look);
            var body = queen.Body;
            const float high = 5.4f;
            if (body) body.Lift = high;
            float w0 = Time.time; bool opened = false;
            Vector3 landing = centre + look * 7f;
            while (Time.time - w0 < 4.3f)
            {
                float w = Time.time - w0;
                if (body) body.Perform(FoeAct.Wake, w);
                if (!opened && w >= 1.25f)
                {
                    // Her wings go wide, and the air of the whole court is thrown outward.
                    opened = true;
                    Vector3 chest = centre + Vector3.up * (high + 2.6f);
                    if (fx) fx.WingsOpen(chest, centre.y);
                    Hear("WingBurst", chest, 1f, 80);
                    Jolt(centre, .9f);
                    Tell("서큐버스 여왕", 2.6f);
                }
                // Then she comes down on a long glide and sets her feet on the floor of her court.
                float glide = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(2.1f, 4.1f, w));
                if (w > 2.1f)
                {
                    queen.Place(Vector3.Lerp(centre, landing, glide), Towards(queen.transform.position, look));
                    if (body) body.Lift = high * (1 - glide) * (1 - glide * .35f);
                }
                yield return null;
            }
            if (body) body.Lift = 0;
            if (fx) fx.QueenLand(landing, 1f);
            Hear("QueenLand", landing, .9f, 50);
            Jolt(landing, .35f);
            float l0 = Time.time;
            while (Time.time - l0 < .9f) { if (body) body.Perform(FoeAct.Land, .35f + (Time.time - l0)); yield return null; }
            queen.Warded = false; queen.Direct(false); queen.Rest(1.6f);
            State = Stage.Fight; Raged = false; dooms = 0; Dooming = false; bag.Clear(); lastMove = -1;
            nextMove = Time.time + 5f; awaySince = -1; sealWant = 1.7f;
            scene = null;
        }

        // ---------------------------------------------------------------- the fight

        void Fight(float now, float fromCentre)
        {
            if (!queen || !queen.Alive) return;
            // Whoever walks out on her finds the court empty when they come back.
            if (fromCentre > HuntMap.Radius + 5f) { if (awaySince < 0) awaySince = now; else if (now - awaySince > 9f) { Withdraw(); return; } }
            else awaySince = -1;
            float left = queen.Health / (float)queen.Maximum;
            if (!Raged && left <= .5f)
            {
                Raged = true; ground.Volley = 3; sealWant = 2.3f;
                if (fx) fx.QueenRage(queen.transform.position + Vector3.up * queen.AimHeight, centre.y);
                Hear("QueenRage", queen.transform.position + Vector3.up * 3, 1f, 90);
                Tell("여왕이 분노합니다  ·  패턴이 거세집니다", 2.4f);
            }
            if (move != null) return;
            if (dooms < DoomAt.Length && left <= DoomAt[dooms]) { if (!queen.Striking) Begin(Doom()); return; }
            if (now < nextMove || queen.Striking) return;
            Begin(Pattern(Pick()));
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // The developer's run: her health put where a turn of the fight begins, so that it can be seen
        // without fighting down to it. 0 is the next spell that ends everything, 1 her rage, and 2 the
        // fight from its start.
        public void Rehearse(int what)
        {
            if (State != Stage.Fight || !queen || !queen.Alive) { Tell("여왕과 싸우는 중에만 쓸 수 있습니다", 2.2f); return; }
            if (Dooming) { Tell("매혹의 종언이 끝난 뒤에 누르세요", 2.2f); return; }
            int full = queen.Maximum;
            if (what == 0)
            {
                // Both have been cast already: they come round again from the first.
                if (dooms >= DoomAt.Length) { dooms = 0; Calm(); }
                queen.Rehearse(Mathf.FloorToInt(full * DoomAt[dooms]) - 1);
                Tell("여왕 체력 " + Mathf.RoundToInt(DoomAt[dooms] * 100) + "%  ·  " + (dooms + 1) + "번째 매혹의 종언이 곧 시작됩니다", 2.6f);
            }
            else if (what == 1)
            {
                // Her first spell would come before her anger: it is passed over, to show the anger itself.
                Calm(); if (dooms == 0) dooms = 1;
                queen.Rehearse(full / 2);
                nextMove = Mathf.Min(nextMove, Time.time + 2f);
            }
            else
            {
                dooms = 0; Calm(); queen.Rehearse(full);
                Tell("여왕 체력 100%  ·  싸움을 처음으로 되돌렸습니다", 2.6f);
            }
        }

        void Calm() { Raged = false; ground.Volley = 1; sealWant = 1.7f; bag.Clear(); }
#endif

        // Each of her moves comes round once before any comes again, and never the same one twice running.
        // Burning the star is kept for when she is angry.
        int Pick()
        {
            if (bag.Count == 0)
            {
                bag.Add(0); bag.Add(3); bag.Add(2); bag.Add(4); bag.Add(5); bag.Add(6);
                if (Raged) { bag.Add(1); bag.Add(1); }
                for (int i = bag.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); int swap = bag[i]; bag[i] = bag[j]; bag[j] = swap; }
                if (bag.Count > 1 && bag[bag.Count - 1] == lastMove) { int swap = bag[0]; bag[0] = bag[bag.Count - 1]; bag[bag.Count - 1] = swap; }
            }
            int pick = bag[bag.Count - 1]; bag.RemoveAt(bag.Count - 1);
            lastMove = pick;
            return pick;
        }

        IEnumerator Pattern(int which)
        {
            switch (which)
            {
                case 0: return Thorns();
                case 1: return StarFire();
                case 2: return Fangs();
                case 3: return Scythes();
                case 5: return Allure();
                case 6: return Gaze();
                default: return Dive();
            }
        }

        void Begin(IEnumerator pattern) { move = StartCoroutine(Run(pattern)); }

        IEnumerator Run(IEnumerator pattern)
        {
            queen.Direct(true);
            yield return pattern;
            if (queen && queen.Alive) { queen.Direct(false); queen.Rest(Raged ? .9f : 1.3f); }
            nextMove = Time.time + (Raged ? Random.Range(4.2f, 5.6f) : Random.Range(6f, 7.6f));
            move = null;
        }

        void StopScenes()
        {
            if (move != null) StopCoroutine(move);
            if (scene != null) StopCoroutine(scene);
            move = scene = null; Dooming = false;
        }

        // She has been walked out on: gone, and the star has to be drawn again.
        void Withdraw()
        {
            StopScenes(); ClearHazards();
            ground.Dismiss(); queen = null;
            Reform(); State = Stage.Ritual;
            Tell("여왕이 봉인 속으로 돌아갔습니다", 3f);
        }

        // ---------------------------------------------------------------- she falls

        void OnFell(SlimeKind kind, Vector3 where)
        {
            if (!queen || State == Stage.Asleep) return;
            StopScenes(); ClearHazards();
            ground.DropCharms();
            State = Stage.Dying;
            scene = StartCoroutine(Fall());
        }

        IEnumerator Fall()
        {
            var body = queen.Body; Transform at = queen.transform;
            float t0 = Time.time, lift = body ? body.Lift : 0, next = 0;
            Hear("QueenFall", at.position + Vector3.up * 3, 1f, 80);
            Jolt(at.position, .6f);
            Tell("서큐버스 여왕이 무너집니다", 2.2f);
            sealWant = 3f;
            while (Time.time - t0 < 1.95f)
            {
                float t = Time.time - t0;
                if (body)
                {
                    // Nothing else moves her now: she is dead, and only this plays her body.
                    body.Lift = Mathf.Max(0, lift * (1 - t / .8f));
                    body.Perform(FoeAct.Fall, t);
                    body.Pose(SlimeKind.Succubus, -1, 0, 0, Time.deltaTime);
                }
                // Light breaks out of her, faster and faster.
                if (t >= next)
                {
                    next = t + Mathf.Lerp(.26f, .07f, t / 1.95f);
                    Vector3 crack = at.position + Vector3.up * (Random.Range(1.2f, 3.6f) + (body ? body.Lift : 0)) + Random.insideUnitSphere * .9f;
                    if (fx) fx.QueenCrack(crack, t / 1.95f);
                }
                yield return null;
            }
            Vector3 end = at.position + Vector3.up * 2.4f;
            if (fx) fx.QueenEnd(end, centre.y);
            Hear("QueenEnd", end, 1f, 100);
            Jolt(end, 1f);
            queen.gameObject.SetActive(false);
            queen = null;
            ground.Volley = 1;
            Tell("서큐버스 여왕을 쓰러뜨렸습니다", 4f);
            State = Stage.Quiet; quietUntil = Time.time + QuietFor; sealWant = .3f;
            Lit = 0; for (int i = 0; i < 5; i++) { strokeLitAt[i] = -1; tipLitAt[i] = -1; }
            scene = null;
        }

        // ---------------------------------------------------------------- resets

        // The hunt has ended or the player is dead: everything goes back to how it was found.
        void Sleep()
        {
            StopScenes(); ClearHazards();
            queen = null; State = Stage.Asleep; Raged = false; hinted = false;
            lacking = null; turnedAway = treading = false; deniedAt = -9; deniedTip = -1;
            if (ground) ground.Volley = 1;
            Reform();
            HideCourt();
        }

        // The seal is whole again: the heart back in its claws, the chains on it, the star dark.
        void Reform()
        {
            Lit = 0; litAt = Time.time; sealWant = 1;
            for (int i = 0; i < 5; i++) { strokeLitAt[i] = -1; tipLitAt[i] = -1; }
            if (mood) { mood.HeartShown = true; mood.HeartRise = 0; mood.HeartSpin = 1; }
            foreach (var chain in chains) if (chain) chain.SetActive(true);
        }

        void OnDisable() { if (State != Stage.Asleep) Sleep(); }
    }
}
