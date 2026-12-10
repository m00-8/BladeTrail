using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    // The two hunting grounds beside the meadow, and everything that can be fought, gathered in one list.
    public sealed partial class TrailWalker
    {
        readonly List<FieldSlime> foes=new List<FieldSlime>(16);
        HuntGround quarry,hollow;
        float charmUntil=-9;Vector3 charmSource;
        public const float CharmTime=.5f,CharmPull=5.5f;
        // A swat sends the player sliding back: this fast at first, slowing, about a fifth of it in metres.
        Vector3 shove;
        public const float SwatPush=27f,SwatDrag=5f;

        void PrepareHunt()
        {
            HuntMap.Register();
            // The slimes live in a square in the middle of their own ground.
            field.fieldBounds=new Rect(HuntMap.Meadow.x-HuntMap.MeadowHalf,HuntMap.Meadow.z-HuntMap.MeadowHalf,HuntMap.MeadowHalf*2,HuntMap.MeadowHalf*2);
            // Golems: slow, a great deal of health, one heavy blow.
            quarry=stage.gameObject.AddComponent<HuntGround>();
            quarry.Build(SlimeKind.Golem,HuntMap.Quarry,HuntMap.Radius,6,6f,HuntMap.MonolithRadius+1.4f,
                new SlimeStats{health=420,detection=13,abandon=30,leash=60,speed=1.25f,attackRange=3.1f,attackCooldown=2.4f});
            // Succubi: frail beside a golem, quick, and they fight from a distance.
            hollow=stage.gameObject.AddComponent<HuntGround>();
            hollow.Build(SlimeKind.Succubus,HuntMap.Hollow,HuntMap.Radius,5,7f,HuntMap.AltarRadius+1.2f,
                new SlimeStats{health=260,detection=17,abandon=34,leash=60,speed=3.1f,attackRange=14f,attackCooldown=2.7f});
            quarry.PlayerHit+=OnSlimeHit;hollow.PlayerHit+=OnSwat;
            hollow.Charmed+=OnCharm;
            hollow.Swung+=OnSwing;
            // The hollow darkens the day for whoever walks into it.
            stage.gameObject.AddComponent<HollowMood>().Begin(head);
            field.FoeKilled+=Bounty;
            quarry.FoeKilled+=OnHuntKill;hollow.FoeKilled+=OnHuntKill;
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
                if(to.sqrMagnitude>2.25f)
                {
                    var next=ValleyWalk.Move(here,to.normalized*CharmPull*Mathf.Min(Time.deltaTime,.05f));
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
            charmUntil=-9;shove=Vector3.zero;
        }

        // A charm that lands hurts a little and pulls for half a second. One already at work is not renewed.
        void OnCharm(FieldSlime caster)
        {
            if(!game.InField || game.Finished || game.Concealed)return;
            if(Now-recentDash<.54f){Note("매혹 회피",.6f);return;}
            var result=game.ReceiveSlimeHit(8);
            (jobs.Active as IJobImpactListener)?.OnPlayerImpact(result,game.Hp);
            if(result==WarriorRun.Outcome.None)return;
            fx.Sound(result==WarriorRun.Outcome.Death?"Lose":"Hurt");hud.Flash(true);
            rig.Buzz(true,.5f,.2f);rig.Buzz(false,.5f,.2f);
            if(result==WarriorRun.Outcome.Death){field.End();EndHunt();return;}
            if(Now<charmUntil)return;
            charmUntil=Now+CharmTime;charmSource=caster.transform.position;
            rig.CancelInput();
            Note("매혹!  ·  서큐버스 쪽으로 끌려갑니다",.8f);
        }

        // The back of her hand: it hurts a little, breaks whatever the hands were doing and throws the player back from her.
        void OnSwat(FieldSlime foe)
        {
            if(!game.InField || game.Finished || game.Concealed || !foe.Alive)return;
            if(Now-recentDash<.54f){Note("쳐내기 회피",.6f);return;}
            var result=game.ReceiveSlimeHit(8);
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
            Note("서큐버스가 쳐냈습니다  ·  가까이 가면 밀려납니다",.9f);
        }

        // Flat distance from the feet to a foe's skin.
        float Gap(FieldSlime foe)
        {
            Vector3 d=foe.transform.position-Feet;d.y=0;
            return Mathf.Max(0,d.magnitude-Mathf.Max(0,foe.HitRadius-.5f));
        }

        FieldSlime Aim(Vector3 feet,Vector3 forward,float reach)
        {
            FieldSlime best=null;float score=float.NegativeInfinity;
            forward.y=0;forward.Normalize();
            foreach(var a in foes)
            {
                if(!a || !a.Alive)continue;
                var dir=a.transform.position-feet;dir.y=0;
                float d=Mathf.Max(0,dir.magnitude-Mathf.Max(0,a.HitRadius-.5f));
                float dot=Vector3.Dot(forward,dir.normalized);
                if(d>reach || (d>.35f && dot<=.24f))continue;
                float rank=dot*3-d*.2f;
                if(rank>score){score=rank;best=a;}
            }
            return best;
        }
    }
}
