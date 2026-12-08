using System;
namespace BladeTrail
{
    // Levels: experience from kills, and what each level adds.
    public sealed partial class WarriorRun
    {
        public const int MaxLevel=30, PowerPerLevel=8, HealthPerLevel=12;
        public int Level { get; private set; } = 1;
        public int Xp { get; private set; }
        public int XpNeed => Level>=MaxLevel?0:40+Level*30;
        public int MaxHp => 100+(Level-1)*HealthPerLevel;
        // Damage in percent of a level 1 character.
        public int Might => 100+(Level-1)*PowerPerLevel;

        // Returns how many levels were gained. A new level fills health and mana.
        public int GainXp(int amount)
        {
            if(Finished || !Chosen || amount<=0 || Level>=MaxLevel)return 0;
            Xp+=amount; int gained=0;
            while(Level<MaxLevel && Xp>=XpNeed){Xp-=XpNeed;Level++;gained++;}
            if(Level>=MaxLevel)Xp=0;
            if(gained>0){Hp=MaxHp;Mana=ManaCap;}
            return gained;
        }
    }
}
