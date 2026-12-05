using System;
namespace BladeTrail
{
    // What the apothecary sells: red flasks that heal and blue flasks that restore mana. Both ride on the belt.
    public sealed partial class WarriorRun
    {
        public const int FlaskCap=5, ManaFlaskCap=5, ManaCap=100;
        public const int ManaPerFlask=80, ChargeCost=10;
        public int Mana { get; private set; }
        public int ManaFlasks { get; private set; } = 1;

        public bool BuyFlask(int price)
        {
            if(!Chosen || Finished || price<0 || Flasks>=FlaskCap || Gold<price) return false;
            Gold-=price; Flasks++;
            return true;
        }
        public bool BuyMana(int price)
        {
            if(!Chosen || Finished || price<0 || ManaFlasks>=ManaFlaskCap || Gold<price) return false;
            Gold-=price; ManaFlasks++;
            return true;
        }
        public bool DrinkMana()
        {
            if(Finished || !Chosen || ManaFlasks==0 || Mana>=ManaCap) return false;
            Mana=Math.Min(ManaCap,Mana+ManaPerFlask); ManaFlasks--;
            return true;
        }
        // A little mana turns one strong hit or one full draw into a charged one at once.
        public bool SpendMana()
        {
            if(Finished || Mana<ChargeCost) return false;
            Mana-=ChargeCost;
            return true;
        }
    }
}
