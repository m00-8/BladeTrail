using UnityEngine;
using Zone=BladeTrail.WarriorRun.Zone;
using Role=BladeTrail.WarriorRun.Role;

namespace BladeTrail
{
    // The archer's half of the walker: the bow, the string, the arrows and the leap.
    // The shared journey, the sword and the guardian's patterns stay in TrailWalker.cs.
    public sealed partial class TrailWalker
    {
        [Tooltip("비워 두면 진열대의 활을 찾습니다.")] public CampBow bow;
        [Min(3f)] public float bowSight = 24f;
        CampSword bowRest; TrailArchery archery;
        bool wasPulling,focused;
        float draw,fullSince=-1,hopLeft,hopLift,hopBase;
        int notch; Vector3 hopDir;
        const float HopTime=.26f,HopReach=3f,HopLift=.2f;
        bool Archer=>game.Class==Role.Archer;

        void PrepareArchery()
        {
            if(!bow)bow=FindFirstObjectByType<CampBow>();
            if(!bow)return;
            bowRest=bow.GetComponent<CampSword>();
            archery=stage.gameObject.AddComponent<TrailArchery>();
            archery.Build(bow,field,fx);archery.Targets=foes;archery.Landed+=OnArrow;archery.Eye=head;
        }
        // The archer's dash is a short leap that covers ground instead of a blink:
        // towards the stick, or straight back when it is centred.
        void Hop(Vector2 stick)
        {
            if(game.Finished || restarting || hopLeft>0 || Now-recentDash<.5f)return;
            Vector3 way=stick.sqrMagnitude>.09f?new Vector3(stick.x,0,stick.y).normalized:Vector3.back;
            hopDir=Facing*way;hopLeft=HopTime;hopLift=0;hopBase=transform.position.y;
            recentDash=Now;fx.Sound("Dash");rig.Buzz(true,.2f,.04f);rig.Buzz(false,.2f,.04f);
        }
        void HopStep()
        {
            if(hopLeft<=0)return;
            float before=1-hopLeft/HopTime;
            hopLeft=Mathf.Max(0,hopLeft-Mathf.Min(Time.unscaledDeltaTime,.05f));
            float after=1-hopLeft/HopTime;
            // Most of the ground is covered early, so the landing is soft.
            float stride=((1-(1-after)*(1-after))-(1-(1-before)*(1-before)))*HopReach;
            Vector3 here=head.position;
            Vector3 next=ValleyWalk.Move(here,hopDir*stride);
            // A teleport or a restart may have moved the floor under the leap.
            if(Mathf.Abs(transform.position.y-hopBase-hopLift)>.005f){hopBase=transform.position.y;hopLift=0;}
            hopLift=hopLeft>0?Mathf.Sin(Mathf.PI*after)*HopLift:0;
            Vector3 origin=transform.position+next-here;origin.y=hopBase+hopLift;
            transform.position=origin;
        }
        // The archer's air: on a desktop the view glows once the bow is chosen, and the guardian's hall
        // has music of its own that comes up as the guardian takes the nave and dies away when the
        // fight is won, lost or left.
        void ArcherMood()
        {
            if(desk)desk.Bloom(Archer && game.Chosen);
            bool on=Archer && game.Chosen && !game.Finished && (game.Area==Zone.Guardian && boss && boss.activeSelf || CourtMusic);
            // The queen's court has music of its own: voices and bowed strings, nothing struck in a row.
            fx.Music(CourtMusic?"Court":"Hall",on?(CourtMusic?.5f:.42f):0,on?2.5f:1.6f);
        }
        // Lets the string down without a shot.
        void Slacken()
        {
            wasPulling=focused=false;draw=0;fullSince=-1;notch=0;
            if(bow)bow.Relax();
            if(archery)archery.Preview(false,0);
        }
        void Archery()
        {
            if(!bow)return;
            // The winged bow is held canted at a desk, so that its wings stand clear of the aim.
            if(desk)desk.Cant=game.HasPurifier?12f:0;
            // The bow is with the smith: there is nothing to draw.
            if(BowAway){if(wasPulling){Slacken();charge=0;}return;}
            // The bow of cleansing gives out its light when it is called on (TrailWalker.Rite.cs).
            Rite();
            archery.Guardian=game.Area==Zone.Guardian && boss.activeSelf?boss.transform:null;
            bool pull=rig.Held && rig.Bow && rig.Pulling;
            if(!pull)
            {
                if(!wasPulling)return;
                // A draw too short to shoot lets the arrow back down; a shot spends it.
                int power=WarriorRun.ShotPower(draw,focused);
                if(power>0 && game.SpendArrow())
                {
                    archery.Loose(draw,power,focused);
                    fx.Sound("Loose",.5f+.3f*draw);
                    if(focused)fx.Sound("Focus",.75f);
                    rig.Buzz(rig.LeftHeld,.25f+.55f*draw,.07f);rig.Buzz(!rig.LeftHeld,.3f,.03f);
                    Spent();
                }
                Slacken();charge=0;
                return;
            }
            draw=bow.Pull(rig.PullPoint);
            if(!wasPulling){wasPulling=true;fullSince=-1;focused=false;notch=0;fx.Sound("Draw",.55f);}
            // Holding a full draw for a moment steadies the aim into a focused shot.
            if(draw<.98f){fullSince=-1;focused=false;}
            else if(fullSince<0)fullSince=Now;
            else if(!focused && Now-fullSince>=.7f){focused=true;fx.Sound("Charge");rig.Buzz(!rig.LeftHeld,.32f,.08f);}
            int step=(int)(draw*14);
            if(step!=notch){notch=step;rig.Buzz(!rig.LeftHeld,.1f+.32f*draw,.018f);}
            charge=focused?1:Mathf.Min(.99f,draw);
            archery.Preview(draw>=WarriorRun.MinimumDraw,draw);
        }
        // An arrow through a foe's head does this many times the harm, a plain one or a skill's
        // (TrailSkills.Head.cs).
        public const float HeadBonus=2f;
        // Set while a headshot's number is being written, so it is written as one (Struck).
        bool headBlow;
        void OnArrow(ArrowHit hit)
        {
            if(game.Finished || restarting)return;
            Vector3 where=hit.Point;
            string text;bool headed=false;
            if(hit.Slime)
            {
                var victim=hit.Slime;
                if(!game.InField || !victim.Alive)return;
                where=victim.transform.position+Vector3.up*.55f;
                var paired=hit.Focused && victim.Kind==SlimeKind.Fragment ? FindSecondFragment(victim) : null;
                headed=hit.Head;
                int power=game.Forged(headed?Mathf.RoundToInt(hit.Power*HeadBonus):hit.Power);
                Vector3 foot=victim.transform.position;int before=victim.Health,most=victim.Maximum;
                if(!victim.TakeDamage(power))return;
                headBlow=headed;
                StruckSlime(victim,foot,before,most,power,headed || hit.Focused || hit.Power>=14);
                headBlow=false;
                Bounty(victim);
                if(paired && paired.Alive)
                {
                    foot=paired.transform.position;before=paired.Health;most=paired.Maximum;
                    if(paired.TakeDamage(power))StruckSlime(paired,foot,before,most,power,true);
                    Bounty(paired);
                }
                text=headed?(hit.Focused?"헤드샷!  ·  집중 사격  ·  피해 2배":"헤드샷!  ·  피해 2배"):hit.Focused?"집중 사격  ·  별빛 화살":hit.Power>=14?"만작 명중  ·  강한 화살":"명중";
            }
            else if(hit.Guardian)
            {
                bool open=game.Exposed;
                // Doubled before its armour has its say, so a helmet struck still tells from a breastplate.
                headed=hit.Head;
                int dealt=game.Shoot(game.Forged(headed?Mathf.RoundToInt(hit.Power*HeadBonus):hit.Power));
                if(dealt<=0)return;
                headBlow=headed;
                StruckGuardian(dealt,open && (headed || hit.Focused || hit.Power>=14));
                headBlow=false;
                animationSignal=false;
                text=!open?(headed?"헤드샷!  ·  투구에 막혔습니다 — 빈틈을 노리세요":"갑옷에 막혔습니다  ·  빈틈을 노리세요"):headed?"헤드샷!  ·  빈틈 명중  ·  피해 2배":hit.Focused?"집중 사격  ·  별빛 화살":hit.Power>=14?"빈틈 명중  ·  강한 화살":"빈틈 명중";
                if(game.Area==Zone.Won){boss.SetActive(false);fx.Sound("Win");endTime=Now;}
            }
            else
            {
                if(skills)skills.ArrowStruck(hit.Shaft,hit.Point,hit.Way,false,hit.Focused);
                else fx.At("Arrow",hit.Point);
                return;
            }
            // The arrow goes in with splinters and a puff off the hide; a focused one goes off hot, the
            // view trembles with it and time catches for a breath.
            if(skills)skills.ArrowStruck(hit.Shaft,hit.Point,hit.Way,true,hit.Focused);
            else {fx.Spark(where);fx.At("Trace",where);}
            if(hit.Focused){rig.Shake(.32f);if(slowEnd<=0){Time.timeScale=.3f;slowEnd=Now+.06f;}}
            // A headshot is known at once: its own blow in the ears, a red mark shut on the head, and
            // both hands feel it (the view only trembles on the desktop).
            if(headed)
            {
                if(skills)skills.HeadStruck(hit.Point,hit.Slime && hit.Slime.HeadAim(out _,out float skull)?skull:.3f);
                fx.At("Headshot",hit.Point,1f,45);
                rig.Buzz(true,.6f,.09f);rig.Buzz(false,.6f,.09f);
                if(!hit.Focused)rig.Shake(.2f);
            }
            hud.Flash(false);
            Note(text,.72f);
        }
    }
}
