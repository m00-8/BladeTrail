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
            skills=stage.gameObject.AddComponent<TrailSkills>();skills.Build(foes);
            skills.HitSlime=SkillHitSlime;skills.HitGuardian=SkillHitGuardian;
            skills.Guardian=()=>boss?boss.transform:null;
            skills.Sound=(key,where)=>fx.At(key,where);
        }

        int owed=-1; float owedAt;
        void Skills()
        {
            game.Recover(Time.deltaTime);
            // A skill the rig is acting out is let go at its moment of release.
            if(owed>=0 && Time.time>=owedAt){int due=owed;owed=-1;if(game.SkillsAvailable && rig.Held && !restarting)Launch(due);}
            int ask=rig.SkillRequest;rig.SkillRequest=-1;
            if(ask<0 || ask>=WarriorRun.SkillCount || !game.SkillsAvailable || !rig.CanUseWeapon || restarting)return;
            if(game.SelectedJob==JobId.Rogue && !(jobs.Active is RogueModule))return;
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
            if(wait>0){owed=ask;owedAt=Time.time+wait;return;}
            Launch(ask);
        }
        const float SkillReach=26f;
        void Launch(int ask)
        {
            Vector3 feet=Feet;feet.y=transform.position.y;
            // A skill goes where the player aims, never to a foe picked for them: along the bow in a
            // headset archer's hand, otherwise along the view.
            bool bowAim=vr && Archer && bow && rig.Held && rig.Bow;
            Vector3 from=bowAim?bow.transform.TransformPoint(0,bow.shelf,0):head.position;
            Vector3 line=bowAim?bow.transform.forward:head.forward;
            Vector3 ahead=Vector3.ProjectOnPlane(line,Vector3.up);
            ahead=ahead.sqrMagnitude>.0001f?ahead.normalized:Facing*Vector3.forward;
            int power=WarriorRun.SkillPower(ask);
            if(ask==0)
            {
                skills.Wave(feet,ahead,power,Archer);
                fx.Sound("Dash");
            }
            else if(ask==1){skills.Nova(feet,power,Archer);fx.Sound("Charge");}
            else
            {
                Vector3 aim=feet+ahead*Fall(from,line,ahead,feet);
                if(Archer)skills.Rain(aim,feet,power);else skills.Meteor(aim,feet,power);
                fx.Sound("Charge");
            }
            rig.Buzz(true,.7f,.12f);rig.Buzz(false,.7f,.12f);hud.Flash(false);
            Note(WarriorRun.SkillName(game.Class,ask),.9f);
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

        bool SkillHitSlime(FieldSlime victim,int power)
        {
            if(!game.InField || game.Finished || !victim || !victim.Alive)return false;
            Vector3 where=victim.transform.position;float lift=victim.Crown;
            int amount=game.Forged(power);
            int before=victim.Health,most=victim.Maximum;
            if(!victim.TakeDamage(amount))return false;
            Struck(victim.Alive?victim.transform:null,where,lift,Mathf.Min(before,amount),Mathf.Max(0,before-amount),most,true);
            return true;
        }

        int SkillHitGuardian(int power)
        {
            if(game.Area!=Zone.Guardian || !boss.activeSelf)return 0;
            int amount=game.Blast(game.Forged(power));
            if(amount<=0)return 0;
            StruckGuardian(amount,true);
            return amount;
        }

        void ShowJobDamage(ICombatTarget target,CombatResult hit)
        {
            if(target is FieldSlime victim && victim)
                Struck(victim.Alive?victim.transform:null,victim.transform.position,victim.Crown,
                    hit.Damage,hit.Remaining,victim.Maximum,hit.Damage>=20,hit.Origin);
            else if(ReferenceEquals(target,guardian))StruckGuardian(hit.Damage,hit.Damage>=20,hit.Origin);
        }

        void Struck(Transform enemy,Vector3 where,float lift,int amount,int health,int maximum,bool heavy,DamageOrigin origin=DamageOrigin.Default)
        {
            if(!pops)return;
            pops.Pop(where+Vector3.up*(lift+.2f),amount,heavy,origin,enemy);
            if(enemy)pops.Bar(enemy,lift,health,maximum);
        }
        void StruckSlime(FieldSlime victim,Vector3 where,int before,int most,int amount,bool heavy)
        {
            float lift=victim?victim.Crown:1.3f;
            Struck(victim && victim.Alive?victim.transform:null,where,lift,Mathf.Min(before,amount),Mathf.Max(0,before-amount),most,heavy);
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
            hud.ShowSkills(show,skillNames,vr?SkillControls.StickLabels:SkillControls.DesktopLabels,skillWaits,game.Mana);
        }
    }
}
