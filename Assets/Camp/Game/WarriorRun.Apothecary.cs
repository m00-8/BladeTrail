using System;
namespace BladeTrail
{
    // What the apothecary in the blue tent sells: healing flasks for the belt and mana for charged blows.
    public sealed partial class WarriorRun
    {
        public const int FlaskCap=5, ManaCap=9;
        // Each point of mana turns one strong hit or one full draw into a charged one at once.
        public int Mana { get; private set; }

        public bool BuyFlask(int price)
        {
            if(!Chosen || Finished || price<0 || Flasks>=FlaskCap || Gold<price) return false;
            Gold-=price; Flasks++;
            return true;
        }
        public bool BuyMana(int price,int amount)
        {
            if(!Chosen || Finished || price<0 || amount<=0 || Mana>=ManaCap || Gold<price) return false;
            Gold-=price; Mana=Math.Min(ManaCap,Mana+amount);
            return true;
        }
        public bool SpendMana()
        {
            if(Finished || Mana<=0) return false;
            Mana--;
            return true;
        }
    }
}
