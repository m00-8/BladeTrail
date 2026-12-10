using UnityEngine;
using Zone=BladeTrail.WarriorRun.Zone;

namespace BladeTrail
{
    // Skills and the feedback of a hit: casting, what the light strikes, and the numbers over the enemy.
    public sealed partial class TrailWalker
    {
        TrailSkills skills; TrailDamage pops;
        readonly string[] skillNames=new string[WarriorRun.SkillCount];
        readonly float[] skillWaits=new float[WarriorRun.SkillCount];

        void PrepareSkills()
        {
            pops=stage.gameObject.AddComponent<TrailDamage>();pops.Build(eye);
            skills=stage.gameObject.AddComponent<TrailSkills>();skills.Build(foes,bow && bow.arrow?bow.arrow.gameObject:null);
            skills.HitSlime=SkillHitSlime;skills.HitGuardian=SkillHitGuardian;skills.Sunder=SkillSunderGuardian;
            skills.Guardian=()=>CourtSkillTarget()?.transform;
            skills.Sound=(key,where)=>fx.At(key,where);
            skills.Loud=(key,where,volume,reach,pitch)=>fx.At(key,where,volume,reach,pitch);
            // The archer's blows are felt through the view, less the further off they go.
            skills.Shake=(where,amount)=>{if(Archer)rig.Shake(amount*Mathf.Lerp(1f,.3f,Mathf.InverseLerp(8f,45f,Vector3.Distance(where,head.position))));};
            if(archery){archery.Skills=skills;skills.GuardianHead=CourtSkillSkull;}
        }

        int owed=-1; float owedAt,owedFrom;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // The developer's run, from key 7 while no equipment is in the hand. It carries over a restart until 7 turns it off.
        static bool developer;
        void Developer()
        {
            if(game.Unlimited!=developer)game.Unlimited=developer;
            if(developer)Rehearsal();
            if(!rig.DeveloperRequest)return;
            rig.DeveloperRequest=false;
            if(rig.Held || game.Finished)return;
            developer=!developer;game.Unlimited=developer;
            Note(developer?"개발자 모드 ON  ·  마력·화살 무한, 쿨타임 없음":"개발자 모드 OFF",1.6f);
        }
#endif
        void Skills()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Developer();
#endif
            game.Recover(Time.deltaTime);
            // The bow of cleansing turns the archer's light to sapphire (TrailSkills.Sapphire.cs).
            skills.Purified=game.HasPurifier;
            // A skill the rig is acting out is let go at its moment of release.
            if(owed>=0 && Time.time>=owedAt){int due=owed;owed=-1;if(game.SkillsAvailable && rig.Held && !restarting)Launch(due);}
            // The archer's 2, 3 and 4 show on the arrow while they are drawn (TrailSkills.Windup.cs), unless
            // the player's own draw has taken the string.
            if(owed>0 && Archer && bow && rig.Held && rig.Bow && !rig.Pulling)
                skills.Windup(owed,(Time.time-owedFrom)/Mathf.Max(.01f,owedAt-owedFrom));
            SkillSight();
            int ask=rig.SkillRequest;rig.SkillRequest=-1;
            if(ask<0 || ask>=WarriorRun.SkillCount || !game.SkillsAvailable || !rig.CanUseWeapon || restarting)return;
            if(game.SelectedJob==JobId.Rogue && !(jobs.Active is RogueModule))return;
            // An archer's skills are shot from the bow, and the bow may be with the smith.
            if(Archer && BowAway){Note(BowIsAway,1.1f);return;}
            string refusal=game.SkillRefusal(ask);
            if(refusal!=null){if(refusal.Length>0)Note(refusal,.9f);return;}
            if(owed>=0 || !game.Cast(ask))return;
            if(jobs.Active is RogueModule rogue)
            {
                rogue.CastSkill(ask,new Pose(head.position,head.rotation));
                hud.Flash(false);
                if(Time.frameCount!=fieldNoticeFrame)Note(WarriorRun.SkillName(game.Class,ask),.9f);
                return;
            }
            float wait=rig.SkillCast(ask);
            // The archer's ultimate is drawn long, and the ground under the archer gives while it is.
            if(ask==WarriorRun.Ultimate && Archer){Vector3 at=Feet;at.y=transform.position.y;skills.Brace(at,head.forward,Mathf.Max(wait,.35f));}
            // Its storm (1) and rain (2) draw their fire in from all round while they are drawn.
            if((ask==1||ask==2) && Archer && wait>0)
            {
                Vector3 at=Feet;at.y=transform.position.y;
                // To the bow in a headset archer's hand, or where the desktop draw puts the arrow's head.
                Vector3 tip=vr && bow?bow.transform.TransformPoint(0,bow.shelf,0):head.position+head.forward*.74f-head.up*.24f;
                skills.Gather(ask,at,head.forward,wait,tip);
            }
            // Every one of the archer's draws is heard for as long as it lasts (TrailSkills.Windup.cs).
            if(Archer && wait>0)skills.Charge(ask,vr && bow?bow.transform.TransformPoint(0,bow.shelf,0):head.position+head.forward*.6f-Vector3.up*.12f,wait);
            if(wait>0){owed=ask;owedFrom=Time.time;owedAt=owedFrom+wait;return;}
            Launch(ask);
        }
        // Skill 3 lands at most this far ahead (two thirds of the 26 m it once reached).
        const float SkillReach=26f*2/3;
        // Where the arrows of 1 and 2 are sent when the aim meets nothing: far out along it.
        const float SightReach=60f;
        void Launch(int ask)
        {
            Vector3 feet=Feet;feet.y=transform.position.y;
            Aim(out Vector3 from,out Vector3 line);
            Vector3 ahead=Ahead(line);
            int power=WarriorRun.SkillPower(game.Class,ask);
            Vector3 nock=SkillNock(feet,ahead);
            // The arrows of 1 and 2 go from the string to what the aim is on, so they follow it up and
            // down as well as from side to side.
            Vector3 sight=Sight(from,line,feet,out ArrowHit met);
            // Loosed with the aim on a foe's head, an archer's skill goes through it (TrailSkills.Head.cs).
            if(Archer)skills.AimedAt(met.Head?met.Slime:null,met.Head && met.Guardian);
            if(ask==0)
            {
                if(Archer)skills.Pierce(feet,Toward(nock,sight,line),nock,power);
                else{skills.Wave(feet,ahead,power,false);fx.Sound("Dash");}
            }
            else if(ask==1)
            {
                if(Archer)skills.Storm(feet,Toward(nock,sight,line),Vector3.Distance(nock,sight),nock,power);
                else{skills.Nova(feet,power,false);fx.Sound("Charge");}
            }
            else if(ask==2)
            {
                // The archer's rain is an arrow shot along the aim, coming down where its arch takes it.
                if(Archer)skills.Rain(line,feet,nock,power);
                else{skills.Meteor(feet+ahead*Fall(from,line,ahead,feet),feet,power);fx.Sound("Charge");}
            }
            else
            {
                if(Archer)skills.Ultimate(feet,Toward(nock,sight,line),nock,power,WarriorRun.SkillPower(ask));
                else{skills.Judgement(feet,ahead,power);fx.Sound("Charge");}
            }
            bool great=ask==WarriorRun.Ultimate;
            // An ultimate has a kick to it: the one who let it go is pushed back a little.
            if(great)Recoil(-(Archer?line:ahead),vr?RecoilVR:RecoilDesk);
            rig.Buzz(true,great?1f:.7f,great?.35f:.12f);rig.Buzz(false,great?1f:.7f,great?.35f:.12f);
            // A spell washes the view with its colour; an arrow only kicks in the hands.
            if(!Archer)hud.Flash(false);
            Note(WarriorRun.SkillName(game.Class,ask),.9f);
        }

        // A skill goes where the player aims, never to a foe picked for them: along the bow in a
        // headset archer's hand, otherwise along the view as the player holds it, without the turn
        // the cast itself puts on it.
        void Aim(out Vector3 from,out Vector3 line)
        {
            bool bowAim=vr && Archer && bow && rig.Held && rig.Bow;
            from=bowAim?bow.transform.TransformPoint(0,bow.shelf,0):head.position;
            line=bowAim?bow.transform.forward:head.rotation*Quaternion.Inverse(rig.ViewTurn)*Vector3.forward;
        }
        Vector3 Ahead(Vector3 line)
        {
            Vector3 ahead=Vector3.ProjectOnPlane(line,Vector3.up);
            return ahead.sqrMagnitude>.0001f?ahead.normalized:Facing*Vector3.forward;
        }
        // The archer's skills are arrows off the string of the bow in hand, or from about where it would be.
        Vector3 SkillNock(Vector3 feet,Vector3 ahead)=>bow && rig.Held && rig.Bow?bow.Nock:feet+Vector3.up*1.45f+ahead*.45f;

        // While an archer's skill is drawn, the head of the foe it is aimed at is ringed as it is for a
        // plain arrow: pale when the skill would go into its body, red and tight when it would go through
        // the head and do double (TrailSkills.Head.cs). The rain is judged by its arch, the others by the
        // aim's own line. In a headset the aim is the bow's, so the ring is how the head is found.
        bool skillRinged;
        void SkillSight()
        {
            bool drawing=owed>=0 && Archer && archery && bow && game.Chosen && !restarting && !rig.Pulling;
            if(!drawing){if(skillRinged){skillRinged=false;archery.Ring(false,default);}return;}
            Vector3 feet=Feet;feet.y=transform.position.y;
            Aim(out Vector3 from,out Vector3 line);
            ArrowHit met=default;bool any;
            if(owed==2)any=skills.RainSight(line,feet,SkillNock(feet,Ahead(line)),out met.Slime,out met.Guardian,out met.Head);
            else any=archery.Strike(from,from+line*SightReach,true,out met);
            skillRinged=true;
            archery.Ring(any,met);
        }
        // A skill's headshot is known as a plain arrow's is: its own blow in the ears, the red mark shut
        // on the head, and both hands feel it (the view only trembles on the desktop).
        void SkillHead(Vector3 at,float size,int which)
        {
            skills.HeadStruck(at,size);
            fx.At("Headshot",at,1f,45);
            rig.Buzz(true,.6f,.09f);rig.Buzz(false,.6f,.09f);
            rig.Shake(.2f);
            Note("헤드샷!  ·  "+WarriorRun.SkillName(game.Class,which)+"  ·  피해 2배",.9f);
        }

        // How far ahead the star falls: on the first thing the aim meets, as an arrow would, a foe, the
        // guardian, a wall or the ground; aimed over everything, as far as it reaches.
        float Fall(Vector3 from,Vector3 line,Vector3 ahead,Vector3 feet)
        {
            Vector3 at=from+line*(SkillReach*1.5f);
            if(archery && archery.Strike(from,at,true,out var hit))at=hit.Point;
            else if(line.y<-.01f)at=from+line*((from.y-feet.y)/-line.y);
            return Mathf.Clamp(Vector3.Dot(at-feet,ahead),0,SkillReach);
        }

        // The first thing the aim meets, as an arrow would (a foe, the guardian, a wall or the ground),
        // or a long way out along it.
        Vector3 Sight(Vector3 from,Vector3 line,Vector3 feet,out ArrowHit met)
        {
            Vector3 at=from+line*SightReach;met=default;
            if(archery && archery.Strike(from,at,true,out met))return met.Point;
            met=default;
            if(line.y<-.01f)return from+line*Mathf.Min(SightReach,(from.y-feet.y)/-line.y);
            return at;
        }

        // From the string to the sighted spot, kept off the straight up and down. A spot right under the
        // bow gives no line of its own, so the aim's is used.
        static Vector3 Toward(Vector3 nock,Vector3 sight,Vector3 line)
        {
            Vector3 way=sight-nock;
            if(way.sqrMagnitude<1f)way=line;
            Vector3 flat=new Vector3(way.x,0,way.z);
            if(flat.sqrMagnitude<1e-6f)flat=Vector3.forward;
            float pitch=Mathf.Clamp(Mathf.Atan2(way.y,flat.magnitude)*Mathf.Rad2Deg,-70f,70f)*Mathf.Deg2Rad;
            return flat.normalized*Mathf.Cos(pitch)+Vector3.up*Mathf.Sin(pitch);
        }

        // The ultimate on the guardian: whole through armour, and it breaks the guardian's stance. The blow
        // lands with a catch in time and throws the guardian back down the nave.
        int SkillSunderGuardian(int power)
        {
            if(game.Area!=Zone.Guardian || !boss.activeSelf)return 0;
            var target=CourtSkillTarget();
            if(target && target.IsGuard)return HitWatchman(target,game.Forged(power));
            int amount=game.Sunder(game.Forged(power));
            if(amount<=0)return 0;
            bool headed=Archer && skills.Headed;Vector3 skull=skills.HeadAt;float skullSize=skills.HeadSize;int which=skills.HeadSkill;
            headBlow=headed;
            StruckGuardian(amount,true);
            headBlow=false;
            if(headed)SkillHead(skull,skullSize,which);
            // A win is wound up in Update with every other ending.
            if(game.Area!=Zone.Won)
            {
                Note("이그리트 자세 붕괴  ·  "+WarriorRun.BrokenFor.ToString("0.#")+"초 동안 빈틈",1.6f);
                Vector3 back=boss.transform.position-Feet;back.y=0;
                throne.BreakStance((back.sqrMagnitude>.01f?back.normalized:Facing*Vector3.forward)*GuardianThrown);
                Time.timeScale=.12f;slowEnd=Now+.1f;
            }
            rig.Buzz(true,1f,.3f);rig.Buzz(false,1f,.3f);
            return amount;
        }

        // ---------------------------------------------------------------- the kick of an ultimate

        // The one who looses it slides back a little, over a third of a second and easing off. The
        // guardian it breaks is thrown a long way back and slides to a stop before it comes on again.
        const float RecoilTime=.32f,RecoilDesk=.6f,RecoilVR=.35f,GuardianThrown=4.5f;
        float recoilLeft,recoilReach; Vector3 recoilDir;
        void Recoil(Vector3 back,float reach)
        {
            back.y=0;
            if(back.sqrMagnitude<1e-4f)return;
            recoilDir=back.normalized;recoilReach=reach;recoilLeft=RecoilTime;
        }
        void RecoilStep()
        {
            if(recoilLeft<=0)return;
            float before=1-recoilLeft/RecoilTime;
            recoilLeft=Mathf.Max(0,recoilLeft-Mathf.Min(Time.unscaledDeltaTime,.05f));
            float after=1-recoilLeft/RecoilTime;
            float stride=((1-Mathf.Pow(1-after,3))-(1-Mathf.Pow(1-before,3)))*recoilReach;
            Vector3 here=head.position,next=ValleyWalk.Move(here,recoilDir*stride);
            Vector3 moved=next-here;moved.y=0;
            transform.position+=moved;
        }
        bool SkillHitSlime(FieldSlime victim,int power)
        {
            if(!game.InField || game.Finished || !victim || !victim.Alive)return false;
            Vector3 where=victim.transform.position;float lift=victim.Crown;
            // A skill's arrow through the head comes with its harm already doubled (TrailSkills.Head.cs)
            // and is written up as a headshot.
            bool headed=Archer && skills.Headed;Vector3 skull=skills.HeadAt;float skullSize=skills.HeadSize;int which=skills.HeadSkill;
            int amount=game.Forged(power);
            int before=victim.Health,most=victim.Maximum;
            if(!victim.TakeDamage(amount))return false;
            headBlow=headed;
            Struck(victim.Alive?victim.transform:null,where,lift,Mathf.Min(before,amount),Mathf.Max(0,before-amount),most,true);
            headBlow=false;
            if(headed)SkillHead(skull,skullSize,which);
            if(Archer && !victim.Alive)skills.Felled(where+Vector3.up*.4f);
            return true;
        }

        bool CourtSkillSkull(out Vector3 at,out float size){
            var target=CourtSkillTarget();at=default;size=.29f;
            if(!target || !target.Skull)return false;
            at=target.Skull.position;return true;
        }
        GuardianTarget CourtSkillTarget()=>game.Area==Zone.Guardian?(guardian.Vulnerable?guardian:throne.Aim(Feet,Facing*Vector3.forward,48)):null;
        int SkillHitGuardian(int power)
        {
            if(game.Area!=Zone.Guardian || !boss.activeSelf)return 0;
            var target=CourtSkillTarget();
            if(target && target.IsGuard)return HitWatchman(target,game.Forged(power));
            int amount=game.Blast(game.Forged(power));
            if(amount<=0)return 0;
            bool headed=Archer && skills.Headed;Vector3 skull=skills.HeadAt;float skullSize=skills.HeadSize;int which=skills.HeadSkill;
            headBlow=headed;
            StruckGuardian(amount,true);
            headBlow=false;
            if(headed)SkillHead(skull,skullSize,which);
            return amount;
        }

        int HitWatchman(GuardianTarget guard,int damage)
        {
            int before=guard.Health;if(!guard.TakeDamage(damage))return 0;
            int dealt=before-guard.Health;Struck(guard.transform,guard.transform.position,2.15f,dealt,guard.Health,guard.Maximum,dealt>=20);return dealt;
        }
        void ShowJobDamage(ICombatTarget target,CombatResult hit)
        {
            if(target is FieldSlime victim && victim)
                Struck(victim.Alive?victim.transform:null,victim.transform.position,victim.Crown,
                    hit.Damage,hit.Remaining,victim.Maximum,hit.Damage>=20,hit.Origin);
            else if(target is GuardianTarget guard && guard.IsGuard)
                Struck(guard.transform,guard.transform.position,2.15f,hit.Damage,hit.Remaining,guard.Maximum,hit.Damage>=20,hit.Origin);
            else if(ReferenceEquals(target,guardian))StruckGuardian(hit.Damage,hit.Damage>=20,hit.Origin);
        }

        void Struck(Transform enemy,Vector3 where,float lift,int amount,int health,int maximum,bool heavy,DamageOrigin origin=DamageOrigin.Default)
        {
            if(!pops)return;
            pops.Pop(where+Vector3.up*(lift+.2f),amount,heavy,origin,enemy,headBlow);
            if(enemy)pops.Bar(enemy,lift,health,maximum);
        }
        void StruckSlime(FieldSlime victim,Vector3 where,int before,int most,int amount,bool heavy)
        {
            float lift=victim?victim.Crown:1.3f;
            Struck(victim && victim.Alive?victim.transform:null,where,lift,Mathf.Min(before,amount),Mathf.Max(0,before-amount),most,heavy);
            // The archer hears a foe go down.
            if(Archer && skills && victim && !victim.Alive)skills.Felled(where+Vector3.up*.4f);
        }
        void StruckGuardian(int amount,bool heavy,DamageOrigin origin=DamageOrigin.Default)
        {
            Struck(boss.activeSelf?boss.transform:null,boss.transform.position,2.75f,amount,game.Life,game.Maximum,heavy,origin);
        }

        void ShowSkills()
        {
            bool show=game.SkillsAvailable && rig.Held && !game.Finished;
            var rogue=jobs.Active as RogueModule;
            hud.ShowRogueSkills(rogue,game,show && rogue);
            if(rogue)show=false;
            if(show)
                for(int i=0;i<WarriorRun.SkillCount;i++)
                {
                    skillNames[i]=WarriorRun.SkillName(game.Class,i);
                    skillWaits[i]=game.SkillWait(i);
                }
            hud.ShowSkills(show,skillNames,vr?SkillControls.StickLabels:SkillControls.DesktopLabels,skillWaits,game.Mana,game.Unlimited);
        }
    }
}
