using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    // The two hunting grounds beside the meadow, and everything that can be fought, gathered in one list.
    public sealed partial class TrailWalker
    {
        readonly List<FieldSlime> foes=new List<FieldSlime>(16);
        HuntGround quarry,hollow;
        // The hollow's own weather, and the queen who is called up out of its floor.
        HollowMood dusk;HollowBoss court;
        float charmUntil=-9,charmNear=1.5f;Vector3 charmSource;
        // The queen's call: the feet are carried towards her for as long as she keeps saying so.
        float lureUntil=-9,lureSpeed;Vector3 lureTo;
        public const float CharmTime=.5f,CharmPull=5.5f;
        // A swat sends the player sliding back: this fast at first, slowing, about a fifth of it in metres.
        Vector3 shove;
        public const float SwatPush=27f,SwatDrag=5f;
        // What the player walks at, on the desktop (TrailDesktop) and in the headset (TrailXR). Her call
        // pulls at a share of it, so it is as hard to walk against in the one as in the other.
        const float DeskWalk=4f,HeadsetWalk=2.65f;
        float WalkPace=>(vr?HeadsetWalk:DeskWalk)*rig.Pace;
        // How near the queen's own charms bring the player: far enough that she does not fill the view.
        public const float QueenNear=4f;

        void PrepareHunt()
        {
            HuntMap.Register();
            // The slimes live in a square in the middle of their own ground.
            field.fieldBounds=new Rect(HuntMap.Meadow.x-HuntMap.MeadowHalf,HuntMap.Meadow.z-HuntMap.MeadowHalf,HuntMap.MeadowHalf*2,HuntMap.MeadowHalf*2);
            // Golems: slow, a great deal of health, one heavy blow.
            quarry=stage.gameObject.AddComponent<HuntGround>();
            quarry.Build(SlimeKind.Golem,HuntMap.Quarry,HuntMap.Radius,6,6f,HuntMap.MonolithRadius+1.4f,
                new SlimeStats{health=420,detection=13,abandon=30,leash=60,speed=1.25f,attackRange=3.1f,attackCooldown=2.4f});
            // The hollow has one thing in it: the succubus queen, who is not there until the star in its floor is walked (HollowBoss).
            hollow=stage.gameObject.AddComponent<HuntGround>();
            hollow.Build(SlimeKind.Succubus,HuntMap.Hollow,HuntMap.Radius,1,7f,HuntMap.AltarRadius+1.2f,
                new SlimeStats{health=HollowBoss.Health,detection=40,abandon=80,leash=80,speed=2.5f,attackRange=14f,attackCooldown=2.6f},HollowBoss.Size);
            quarry.Quota=GolemQuota;
            quarry.PlayerHit+=OnSlimeHit;hollow.PlayerHit+=OnSwat;
            hollow.Charmed+=OnCharm;
            hollow.Swung+=OnSwing;
            // The hollow darkens the day for whoever walks into it.
            dusk=stage.gameObject.AddComponent<HollowMood>();dusk.Begin(head);
            court=stage.gameObject.AddComponent<HollowBoss>();
            court.Feet=()=>Feet;court.Say=(text,seconds)=>Note(text,seconds);
            court.Sound=(key,at,volume,reach,pitch)=>fx.At(key,at,volume,reach,pitch);
            court.Shake=OnCourtShake;court.Strike=OnCourtStrike;
            court.Sight=()=>head.forward;court.Lure=(to,share)=>{lureTo=to;lureSpeed=share*WalkPace;lureUntil=Now+.12f;};court.Enthral=OnEnthral;court.Even=vr;
            // The star answers an archer only once they carry the bow of cleansing.
            court.Lacking=SealLack;court.Earning=SealProgress;court.Bearing=()=>game.HasPurifier?"정화의 활":null;
            court.Build(hollow,skills,dusk);
            field.FoeKilled+=Bounty;
            quarry.FoeKilled+=OnHuntKill;hollow.FoeKilled+=OnHuntKill;
        }

        // Whose health the bar shows: the queen for the whole of her fight, whichever way the player is looking.
        FieldSlime BarFoe=>court && court.Queen?court.Queen:targetSlime;
        string CourtGoal=>court && game.InField && !game.Finished && (court.Fighting || HuntMap.InHollow(Feet))?court.Goal+RehearsalKeys:"";
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // The developer's run jumps the queen's fight to its turning points: 8 her next spell that ends
        // everything, 9 her rage, 0 the fight from its start.
        string RehearsalKeys=>game.Unlimited && court.State==HollowBoss.Stage.Fight && !court.Dooming?"\n개발자 모드  ·  8 매혹의 종언   9 분노   0 처음부터":"";
        void Rehearsal()
        {
            var k=UnityEngine.InputSystem.Keyboard.current;
            if(k==null || !Application.isFocused || !court || !game.InField || game.Finished)return;
            int what=k.digit8Key.wasPressedThisFrame || k.numpad8Key.wasPressedThisFrame?0:k.digit9Key.wasPressedThisFrame || k.numpad9Key.wasPressedThisFrame?1:k.digit0Key.wasPressedThisFrame || k.numpad0Key.wasPressedThisFrame?2:-1;
            if(what>=0)court.Rehearse(what);
        }
#else
        const string RehearsalKeys="";
#endif
        bool CourtMusic=>court && court.Fighting && game.InField && !game.Finished;

        // The ground shaking under something of hers: less the further off it was.
        void OnCourtShake(Vector3 at,float amount)
        {
            float far=(at-head.position).magnitude,near=Mathf.Clamp01(1.15f-far/46f);
            rig.Shake(amount*near);
            // A headset is never shaken: there the hands feel it.
            float gain=Mathf.Clamp01(.2f+amount)*near;
            if(gain>.02f){rig.Buzz(true,gain,.14f);rig.Buzz(false,gain,.14f);}
        }

        // A blow from the queen's court: how much, where from, how hard it throws the player back, and
        // whether a dash carries them through it.
        void OnCourtStrike(int damage,Vector3 from,float push,bool dodge)
        {
            if(!game.InField || game.Finished || game.Concealed)return;
            if(dodge && Now-recentDash<.54f){Note("회피!",.5f);return;}
            var result=game.ReceiveSlimeHit(damage);
            (jobs.Active as IJobImpactListener)?.OnPlayerImpact(result,game.Hp);
            float hard=Mathf.Clamp01(damage/24f);
            fx.Sound(result==WarriorRun.Outcome.Death?"Lose":"Hurt");hud.Flash(true);
            rig.Buzz(true,.4f+.4f*hard,.2f);rig.Buzz(false,.4f+.4f*hard,.2f);rig.Shake(.25f+.4f*hard);
            if(result==WarriorRun.Outcome.Death){field.End();EndHunt();return;}
            if(push<=0)return;
            Vector3 away=Feet-from;away.y=0;
            if(away.sqrMagnitude<.01f)away=-(Facing*Vector3.forward);
            shove=away.normalized*push;charmUntil=-9;
            rig.CancelInput();
        }

        void ShutdownHunt()
        {
            if(field)field.FoeKilled-=Bounty;
            if(quarry){quarry.PlayerHit-=OnSlimeHit;quarry.FoeKilled-=OnHuntKill;}
            if(hollow){hollow.PlayerHit-=OnSwat;hollow.Swung-=OnSwing;hollow.FoeKilled-=OnHuntKill;hollow.Charmed-=OnCharm;}
            EndHunt();
        }

        void OnSwing(FieldSlime foe) => fx.At("Swat",foe.transform.position+Vector3.up*1.7f,.95f,18);

        // Only a lethal hit notifies the owning ground. Resetting a pool pays no rewards.
        void OnHuntKill(FieldSlime victim)
        {
            game.CountHuntDeath();
            if(victim.Kind==SlimeKind.Golem)golemsDown++;
            if(victim.Kind==SlimeKind.Succubus && victim.Boss)queenDown=true;
            Bounty(victim);
        }

        bool OwnsFoe(FieldSlime actor) => (field && field.Owns(actor)) ||
            (quarry && quarry.Owns(actor)) || (hollow && hollow.Owns(actor));

        void SetHuntConcealed(bool hidden)
        {
            if(quarry)quarry.SetPlayerHidden(hidden);
            if(hollow)hollow.SetPlayerHidden(hidden);
            if(hidden)charmUntil=-9;
        }

        // The golems and the succubi are out for as long as the hunt goes on, whatever the meadow is doing.
        void Hunt()
        {
            bool live=game.InField;
            if(live!=quarry.Running){if(live)quarry.Begin(head);else quarry.End();}
            if(live!=hollow.Running){if(live)hollow.Begin(head);else hollow.End();}
            foes.Clear();
            if(live)
            {
                foes.AddRange(field.Pool);foes.AddRange(quarry.Pool);foes.AddRange(hollow.Pool);
                ValleyWalk.FieldActors=foes;
            }
            else if(ValleyWalk.FieldActors==foes)ValleyWalk.FieldActors=null;
            if(live && Now<charmUntil && !game.Concealed && !game.Finished)
            {
                // Charmed: the feet walk towards her on their own.
                Vector3 here=head.position,to=charmSource-here;to.y=0;
                if(to.sqrMagnitude>charmNear*charmNear)
                {
                    var next=ValleyWalk.Move(here,to.normalized*CharmPull*Mathf.Min(Time.deltaTime,.05f));
                    transform.position+=next-here;
                }
            }
            if(Now<lureUntil && !game.Finished)
            {
                // Called: the feet are carried towards her, slower than a walk, and can be walked against.
                Vector3 here=head.position,to=lureTo-here;to.y=0;
                if(to.sqrMagnitude>QueenNear*QueenNear)
                {
                    var next=ValleyWalk.Move(here,to.normalized*lureSpeed*Mathf.Min(Time.deltaTime,.05f));
                    transform.position+=next-here;
                }
            }
            if(shove.sqrMagnitude>.09f && !game.Finished)
            {
                // Struck away: the slide covers the same ground at any frame rate, and stops at whatever the feet cannot cross.
                float dt=Mathf.Min(Time.deltaTime,.05f),keep=Mathf.Exp(-SwatDrag*dt);
                Vector3 here=head.position,next=ValleyWalk.Move(here,shove*((1-keep)/SwatDrag));
                transform.position+=next-here;
                shove*=keep;
            }
            else shove=Vector3.zero;
        }

        void EndHunt()
        {
            if(quarry && quarry.Running)quarry.End();
            if(hollow && hollow.Running)hollow.End();
            if(ValleyWalk.FieldActors==foes)ValleyWalk.FieldActors=null;
            foes.Clear();
            charmUntil=lureUntil=-9;shove=Vector3.zero;
        }

        // A charm that lands hurts a little and pulls for half a second. One already at work is not renewed.
        void OnCharm(FieldSlime caster)
        {
            if(!game.InField || game.Finished || game.Concealed)return;
            if(Now-recentDash<.54f){Note("매혹 회피",.6f);return;}
            if((jobs.Active as IJobWard)?.Wards(caster)==true)return;
            var result=game.ReceiveSlimeHit(caster.Boss?10:8);
            (jobs.Active as IJobImpactListener)?.OnPlayerImpact(result,game.Hp);
            if(result==WarriorRun.Outcome.None)return;
            fx.Sound(result==WarriorRun.Outcome.Death?"Lose":"Hurt");hud.Flash(true);
            rig.Buzz(true,.5f,.2f);rig.Buzz(false,.5f,.2f);
            if(result==WarriorRun.Outcome.Death){field.End();EndHunt();return;}
            if(Now<charmUntil)return;
            charmUntil=Now+CharmTime;charmSource=caster.transform.position;charmNear=1.5f;
            rig.CancelInput();
            Note(caster.Boss?"매혹!  ·  여왕 쪽으로 끌려갑니다":"매혹!  ·  서큐버스 쪽으로 끌려갑니다",.8f);
        }

        // A charm laid by the queen herself, by her look or in her arms: it costs what she says and walks
        // the feet to her for as long as she says. A dash made as it lands slips it.
        void OnEnthral(Vector3 source,float seconds,int damage)
        {
            if(!game.InField || game.Finished)return;
            if(Now-recentDash<.54f){Note("매혹 회피",.6f);return;}
            if(damage>0)
            {
                var result=game.ReceiveSlimeHit(damage);
                fx.Sound(result==WarriorRun.Outcome.Death?"Lose":"Hurt");hud.Flash(true);
                if(result==WarriorRun.Outcome.Death){field.End();EndHunt();return;}
            }
            rig.Buzz(true,.5f,.25f);rig.Buzz(false,.5f,.25f);
            charmUntil=Mathf.Max(charmUntil,Now+seconds);charmSource=source;charmNear=QueenNear;
            rig.CancelInput();
            Note("매혹당했습니다  ·  여왕 쪽으로 끌려갑니다",Mathf.Min(seconds,1.8f));
        }

        // The back of her hand: it hurts a little, breaks whatever the hands were doing and throws the player back from her.
        void OnSwat(FieldSlime foe)
        {
            if(!game.InField || game.Finished || game.Concealed || !foe.Alive)return;
            if(Now-recentDash<.54f){Note("쳐내기 회피",.6f);return;}
            var result=game.ReceiveSlimeHit(foe.Boss?14:8);
            (jobs.Active as IJobImpactListener)?.OnPlayerImpact(result,game.Hp);
            fx.Sound(result==WarriorRun.Outcome.Death?"Lose":"Hurt");fx.Sound("Shove",.85f);hud.Flash(true);
            rig.Buzz(true,.7f,.24f);rig.Buzz(false,.7f,.24f);rig.Shake(.5f);
            if(result==WarriorRun.Outcome.Death){field.End();EndHunt();return;}
            Vector3 away=Feet-foe.transform.position;away.y=0;
            if(away.sqrMagnitude<.01f)away=foe.transform.forward;
            shove=away.normalized*SwatPush;
            // Knocked out of her reach, and out of her charm with it.
            charmUntil=-9;
            rig.CancelInput();
            Note(foe.Boss?"여왕이 쳐냈습니다  ·  가까이 가면 밀려납니다":"서큐버스가 쳐냈습니다  ·  가까이 가면 밀려납니다",.9f);
        }

        // Flat distance from the feet to a foe's skin.
        float Gap(FieldSlime foe)
        {
            Vector3 d=foe.transform.position-Feet;d.y=0;
            return Mathf.Max(0,d.magnitude-Mathf.Max(0,foe.HitRadius-.5f));
        }

        FieldSlime Aim(Vector3 feet,Vector3 forward,float reach,bool forStatus=false)
        {
            FieldSlime best=null;float score=float.NegativeInfinity,bestDistance=float.PositiveInfinity;
            forward.y=0;forward.Normalize();
            foreach(var a in foes)
            {
                if(!a || !a.Alive || forStatus && !a.gameObject.activeInHierarchy)continue;
                var dir=a.transform.position-feet;dir.y=0;
                float d=Mathf.Max(0,dir.magnitude-Mathf.Max(0,a.HitRadius-.5f));
                float dot=Vector3.Dot(forward,dir.normalized);
                if(d>reach || (d>.35f && dot<=.24f))continue;
                // A ranged readout follows the reticle; close combat keeps its distance weighting.
                if(forStatus)
                {
                    if(dot>score+.0001f || Mathf.Abs(dot-score)<=.0001f && d<bestDistance)
                    {best=a;score=dot;bestDistance=d;}
                    continue;
                }
                float rank=dot*3-d*.2f;
                if(rank>score){score=rank;best=a;}
            }
            return best;
        }
    }
}
