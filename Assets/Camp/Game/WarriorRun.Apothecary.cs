using System;
namespace BladeTrail
{
    // What the apothecary sells: red flasks that heal and blue flasks that restore mana, which ride on
    // the belt, and elixirs that are drunk at the counter and last a while.
    public sealed partial class WarriorRun
    {
        public const int FlaskCap=5, ManaFlaskCap=5, ManaCap=100;
        public const int ManaPerFlask=80, ChargeCost=10;
        public int Mana { get; private set; }
        public int ManaFlasks { get; private set; } = 1;

        public const int ElixirBoost=30, ElixirHaste=25;
        public const float ElixirSeconds=180f;
        // Damage in percent while the elixir of might lasts. Whoever keeps the time sets it.
        public int Boost { get; private set; } = 100;

        // A bundle fills the belt as far as it goes.
        public bool BuyFlask(int price,int count=1)
        {
            if(!Chosen || Finished || price<0 || count<1 || Flasks>=FlaskCap || Gold<price) return false;
            Gold-=price; Flasks=Math.Min(FlaskCap,Flasks+count);
            return true;
        }
        public bool BuyMana(int price,int count=1)
        {
            if(!Chosen || Finished || price<0 || count<1 || ManaFlasks>=ManaFlaskCap || Gold<price) return false;
            Gold-=price; ManaFlasks=Math.Min(ManaFlaskCap,ManaFlasks+count);
            return true;
        }
        public bool BuyElixir(int price)
        {
            if(!Chosen || Finished || price<0 || Gold<price) return false;
            Gold-=price;
            return true;
        }
        public void Empower(bool on) { Boost=on?100+ElixirBoost:100; }
        public bool DrinkMana()
        {
            if(Finished || !Chosen || ManaFlasks==0 || Mana>=ManaCap) return false;
            Mana=Math.Min(ManaCap,Mana+ManaPerFlask); ManaFlasks--;
            if(trialStart.HasValue)PotionsUsed++;
            return true;
        }
        // A little mana turns one strong hit or one full draw into a charged one at once.
        public bool SpendMana()
        {
            if(Finished || !SkillsAvailable) return false;
            if(Unlimited) return true;
            if(Mana<ChargeCost) return false;
            Mana-=ChargeCost;
            return true;
        }
    }
}
