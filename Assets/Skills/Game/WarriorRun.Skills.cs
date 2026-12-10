using System;
namespace BladeTrail
{
    // The three skills: what they cost in mana, how long they rest, and what they do to the guardian.
    public sealed partial class WarriorRun
    {
        public const int SkillCount=3;
        public const int StartingMana=100;
        // Mana comes back on its own; the blue flask fills it faster.
        public const float ManaRate=2f;
        static readonly int[] costs={15,30,45};
        static readonly float[] rests={3f,7f,12f};
        static readonly int[] powers={48,42,96};
        readonly float[] waits=new float[SkillCount];
        float manaClock;

        public static int SkillCost(int skill) => costs[skill];
        public static float SkillRest(int skill) => rests[skill];
        public static int SkillPower(int skill) => powers[skill];
        public float SkillWait(int skill) => waits[skill];
        public bool SkillsAvailable => Class==Role.Swordsman || Class==Role.Archer || Class==Role.Rogue;
        public static string SkillName(Role role,int skill)
        {
            if(skill<0 || skill>=SkillCount)return "";
            if(role==Role.Rogue)return skill==0?"X자 검기":skill==1?"은신":"그림자 분신";
            if(role!=Role.Swordsman && role!=Role.Archer)return "";
            if(skill==0)return role==Role.Archer?"관통 사격":"별빛 검기";
            if(skill==1)return role==Role.Archer?"화살 폭풍":"회오리 베기";
            return role==Role.Archer?"화살비":"유성 낙하";
        }

        // Null when the skill can be used now, otherwise why not.
        public string SkillRefusal(int skill)
        {
            if(skill<0 || skill>=SkillCount || Finished)return "";
            if(!Chosen)return "직업을 먼저 선택하세요";
            if(!SkillsAvailable)return "";
            if(waits[skill]>0)return SkillName(Class,skill)+"  ·  "+waits[skill].ToString("0.0")+"초 뒤 사용 가능";
            if(Mana<costs[skill])return SkillName(Class,skill)+"  ·  마력이 "+(costs[skill]-Mana)+" 부족합니다";
            return null;
        }
        public bool Cast(int skill)
        {
            if(SkillRefusal(skill)!=null)return false;
            Mana-=costs[skill]; waits[skill]=rests[skill];
            return true;
        }
        public void Recover(float delta)
        {
            if(Finished || !(delta>0))return;
            for(int i=0;i<SkillCount;i++)waits[i]=Math.Max(0,waits[i]-delta);
            if(!Chosen || Mana>=ManaCap){manaClock=0;return;}
            manaClock+=delta*ManaRate;
            if(manaClock>=1){int whole=(int)manaClock;manaClock-=whole;Mana=Math.Min(ManaCap,Mana+whole);}
        }
        // A skill reaches the guardian whatever the class. An opening takes it whole; armour turns two thirds.
        // It does not close the opening, so a blade or an arrow can still follow it in.
        public int Blast(int power)
        {
            if(!SkillsAvailable || Area!=Zone.Guardian || power<=0)return 0;
            int amount=Exposed?power:Math.Max(1,power/3);
            Hits++;
            ApplyGuardianDamage(amount);
            return amount;
        }
    }
}
