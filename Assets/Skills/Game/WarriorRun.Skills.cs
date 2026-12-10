using System;
namespace BladeTrail
{
    // The four skills: what they cost in mana, how long they rest, and what they do to the guardian.
    // The fourth is the ultimate: dear and slow to come back, and made for the guardian.
    public sealed partial class WarriorRun
    {
        public const int SkillCount=4, Ultimate=3;
        public const int StartingMana=100;
        // Mana comes back on its own; the blue flask fills it faster.
        public const float ManaRate=2f;
        static readonly int[] costs={15,30,45,70};
        static readonly float[] rests={3f,7f,12f,30f};
        static readonly int[] powers={48,42,96,72};
        readonly float[] waits=new float[SkillCount];
        float manaClock;
        // The developer's run, from key 7 on the class choice: skills cost nothing and never rest, and
        // neither the mana nor the quiver runs down.
        internal bool Unlimited { get; set; }

        public static int SkillCost(int skill) => costs[skill];
        public static float SkillRest(int skill) => rests[skill];
        public static int SkillPower(int skill) => powers[skill];
        // The archer's ultimate hits the field far harder than the table's 72, which felt weak for what it
        // costs and how long it rests. The guardian still takes the table's blow from it, so a
        // single shot never ends that fight.
        public const int ArcherUltimatePower=200;
        public static int SkillPower(Role role,int skill) => role==Role.Archer && skill==Ultimate?ArcherUltimatePower:powers[skill];
        public float SkillWait(int skill) => waits[skill];
        public bool SkillsAvailable => Class==Role.Swordsman || Class==Role.Archer || Class==Role.Rogue;
        public static string SkillName(Role role,int skill)
        {
            if(skill<0 || skill>=SkillCount)return "";
            if(role==Role.Rogue)return skill==0?"X자 검기":skill==1?"은신":"그림자 분신";
            if(role!=Role.Swordsman && role!=Role.Archer)return "";
            if(skill==0)return role==Role.Archer?"관통 사격":"별빛 검기";
            if(skill==1)return role==Role.Archer?"화살 폭풍":"회오리 베기";
            if(skill==2)return role==Role.Archer?"화살비":"유성 낙하";
            return role==Role.Archer?"파천일시":"천검 일섬";
        }

        // Null when the skill can be used now, otherwise why not.
        public string SkillRefusal(int skill)
        {
            if(skill<0 || skill>=SkillCount || Finished)return "";
            if(!Chosen)return "직업을 먼저 선택하세요";
            if(!SkillsAvailable)return "";
            if(Unlimited)return null;
            if(waits[skill]>0)return SkillNoticePrefix(skill)+waits[skill].ToString("0.0")+"초 뒤 사용 가능";
            if(!SkillsFree && Mana<costs[skill])return SkillNoticePrefix(skill)+"마력이 "+(costs[skill]-Mana)+" 부족합니다";
            return null;
        }
        string SkillNoticePrefix(int skill) => Class==Role.Rogue ? "" : SkillName(Class,skill)+"  ·  ";
        // The swordsman's skills cost no mana: only their rest.
        public bool SkillsFree => Class==Role.Swordsman;
        public bool Cast(int skill)
        {
            if(SkillRefusal(skill)!=null)return false;
            if(!Unlimited){if(!SkillsFree)Mana-=costs[skill]; waits[skill]=rests[skill];}
            return true;
        }
        public void Recover(float delta)
        {
            if(Finished || !(delta>0))return;
            for(int i=0;i<SkillCount;i++)waits[i]=Math.Max(0,waits[i]-delta);
            if(Unlimited && Chosen){Mana=ManaCap;manaClock=0;return;}
            if(!Chosen || Mana>=ManaCap){manaClock=0;return;}
            manaClock+=delta*ManaRate;
            if(manaClock>=1){int whole=(int)manaClock;manaClock-=whole;Mana=Math.Min(ManaCap,Mana+whole);}
        }
        // The ultimate breaks the guardian: it goes through armour whole, cuts short whatever it was
        // doing and leaves it standing open for a while, so the blows that follow land whole too.
        public const float BrokenFor=3.2f;
        public int Sunder(int power)
        {
            if(!SkillsAvailable || !IgrisAwake || Life<=0 || Area!=Zone.Guardian || power<=0)return 0;
            Hits++; ApplyGuardianDamage(power);
            return power;
        }
        // A skill reaches the guardian whatever the class. An opening takes it whole; armour turns two thirds.
        // It does not close the opening, so a blade or an arrow can still follow it in.
        public int Blast(int power)
        {
            if(!SkillsAvailable || !IgrisAwake || Life<=0 || Area!=Zone.Guardian || power<=0)return 0;
            int amount=Exposed?power:Math.Max(1,power/3);
            Hits++;
            ApplyGuardianDamage(amount);
            return amount;
        }
    }
}
