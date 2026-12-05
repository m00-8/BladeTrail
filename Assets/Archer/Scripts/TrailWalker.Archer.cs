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
            archery.Build(bow,field,fx);archery.Targets=foes;archery.Landed+=OnArrow;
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
            archery.Guardian=game.Area==Zone.Guardian && boss.activeSelf?boss.transform:null;
            bool pull=rig.Held && rig.Bow && rig.Pulling;
            if(!pull)
            {
                if(!wasPulling)return;
                // Mana steadies a full draw at once.
                if(!focused && draw>=.98f && game.SpendMana())focused=true;
                int power=WarriorRun.ShotPower(draw,focused);
                if(power>0)
                {
                    archery.Loose(draw,power,focused);
                    fx.Sound("Loose",.5f+.3f*draw);
                    rig.Buzz(rig.LeftHeld,.25f+.55f*draw,.07f);rig.Buzz(!rig.LeftHeld,.3f,.03f);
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
        void OnArrow(ArrowHit hit)
        {
            if(game.Finished || restarting)return;
            Vector3 where=hit.Point;
            string text;
            if(hit.Slime)
            {
                var victim=hit.Slime;
                if(!game.InField || !victim.Alive)return;
                where=victim.transform.position+Vector3.up*.55f;
                var paired=hit.Focused && victim.Kind==SlimeKind.Fragment ? FindSecondFragment(victim) : null;
                int power=game.Forged(hit.Power);
                Vector3 foot=victim.transform.position;int before=victim.Health,most=victim.Maximum;
                if(!victim.TakeDamage(power))return;
                StruckSlime(victim,foot,before,most,power,hit.Focused || hit.Power>=14);
                Bounty(victim);
                if(paired && paired.Alive)
                {
                    foot=paired.transform.position;before=paired.Health;most=paired.Maximum;
                    if(paired.TakeDamage(power))StruckSlime(paired,foot,before,most,power,true);
                    Bounty(paired);
                }
                text=hit.Focused?"집중 사격  ·  별빛 화살":hit.Power>=14?"만작 명중  ·  강한 화살":"명중";
            }
            else if(hit.Guardian)
            {
                bool open=game.Exposed;
                int dealt=game.Shoot(game.Forged(hit.Power));
                if(dealt<=0)return;
                StruckGuardian(dealt,open && (hit.Focused || hit.Power>=14));
                animationSignal=false;
                text=!open?"갑옷에 막혔습니다  ·  빈틈을 노리세요":hit.Focused?"집중 사격  ·  별빛 화살":hit.Power>=14?"빈틈 명중  ·  강한 화살":"빈틈 명중";
                if(game.Area==Zone.Won){boss.SetActive(false);fx.Sound("Win");endTime=Now;}
            }
            else {fx.At("Arrow",hit.Point);return;}
            fx.Spark(where);fx.At("Trace",where);hud.Flash(false);
            Note(text,.72f);
        }
    }
}
