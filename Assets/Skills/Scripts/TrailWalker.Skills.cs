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
        static readonly string[] DeskKeys={"1","2","3"}, PadKeys={"스틱 위","스틱 아래","스틱 클릭"};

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
            if(owed>=0 && Time.time>=owedAt){int due=owed;owed=-1;if(game.Chosen && !restarting)Launch(due);}
            int ask=rig.SkillRequest;rig.SkillRequest=-1;
            if(ask<0 || ask>=WarriorRun.SkillCount || !game.Chosen || restarting)return;
            string refusal=game.SkillRefusal(ask);
            if(refusal!=null){if(refusal.Length>0)Note(refusal,.9f);return;}
            if(owed>=0 || !game.Cast(ask))return;
            float wait=rig.SkillCast(ask);
            if(wait>0){owed=ask;owedAt=Time.time+wait;return;}
            Launch(ask);
        }
        void Launch(int ask)
        {
            Vector3 feet=Feet;feet.y=transform.position.y;
            Vector3 ahead=Facing*Vector3.forward;
            bool live=game.InField && targetSlime && targetSlime.Alive;
            bool atGuardian=game.Area==Zone.Guardian && boss.activeSelf;
            // The wave and the star go where the fight is; with nothing to aim at they follow the view.
            Vector3 aim=live?targetSlime.transform.position:atGuardian?boss.transform.position:feet+ahead*9f;
            int power=WarriorRun.SkillPower(ask);
            if(ask==0)
            {
                Vector3 way=aim-feet;way.y=0;
                skills.Wave(feet,(live || atGuardian) && way.sqrMagnitude>.25f && Vector3.Dot(way.normalized,ahead)>.5f?way:ahead,power,Archer);
                fx.Sound("Dash");
            }
            else if(ask==1){skills.Nova(feet,power,Archer);fx.Sound("Charge");}
            else
            {
                Vector3 to=aim-feet;to.y=0;
                if(to.magnitude>26)aim=feet+to.normalized*26;
                if(Archer)skills.Rain(aim,feet,power);else skills.Meteor(aim,feet,power);
                fx.Sound("Charge");
            }
            rig.Buzz(true,.7f,.12f);rig.Buzz(false,.7f,.12f);hud.Flash(false);
            Note(WarriorRun.SkillName(game.Class,ask),.9f);
        }

        bool SkillHitSlime(FieldSlime victim,int power)
        {
            if(!game.InField || game.Finished || !victim || !victim.Alive)return false;
            Vector3 where=victim.transform.position;float lift=victim.Crown;
            int amount=game.Forged(power);
            int before=victim.Health,most=victim.Maximum;
            if(!victim.TakeDamage(amount))return false;
            Struck(victim.Alive?victim.transform:null,where,lift,Mathf.Min(before,amount),Mathf.Max(0,before-amount),most,true);
            Bounty(victim);
            return true;
        }

        int SkillHitGuardian(int power)
        {
            if(game.Area!=Zone.Guardian || !boss.activeSelf)return 0;
            int amount=game.Blast(game.Forged(power));
            if(amount<=0)return 0;
            StruckGuardian(amount,true);
            if(game.Area==Zone.Won){boss.SetActive(false);fx.Sound("Win");endTime=Now;}
            return amount;
        }

        // Every hit on an enemy comes through here, whatever dealt it.
        void Struck(Transform enemy,Vector3 where,float lift,int amount,int health,int maximum,bool heavy)
        {
            if(!pops)return;
            pops.Pop(where+Vector3.up*(lift+.2f),amount,heavy);
            if(enemy)pops.Bar(enemy,lift,health,maximum);
        }
        void StruckSlime(FieldSlime victim,Vector3 where,int before,int most,int amount,bool heavy)
        {
            float lift=victim?victim.Crown:1.3f;
            Struck(victim && victim.Alive?victim.transform:null,where,lift,Mathf.Min(before,amount),Mathf.Max(0,before-amount),most,heavy);
        }
        void StruckGuardian(int amount,bool heavy)
        {
            Struck(boss.activeSelf?boss.transform:null,boss.transform.position,2.75f,amount,game.Life,game.Maximum,heavy);
        }

        void ShowSkills()
        {
            bool show=game.Chosen && !game.Finished;
            if(show)
                for(int i=0;i<WarriorRun.SkillCount;i++)
                {
                    skillNames[i]=WarriorRun.SkillName(game.Class,i);
                    skillWaits[i]=game.SkillWait(i);
                }
            hud.ShowSkills(show,skillNames,vr?PadKeys:DeskKeys,skillWaits,game.Mana);
        }
    }
}
