namespace BladeTrail
{
    // The purse and the forged weapon: what the smith's wares cost and what they add.
    public sealed partial class WarriorRun
    {
        public const int StartingGold=100;
        public int Gold { get; private set; } = StartingGold;
        // Damage of the weapon in hand, in percent of the camp weapon.
        // Swapping jobs at camp must not transfer an upgrade to a different item.
        readonly System.Collections.Generic.Dictionary<Role,(int tier,int edge)> upgrades =
            new System.Collections.Generic.Dictionary<Role,(int tier,int edge)>();
        public int Edge => upgrades.TryGetValue(Class,out var item) ? item.edge : 100;
        public int Tier => upgrades.TryGetValue(Class,out var item) ? item.tier : 0;

        public void Earn(int gold) { if(!Finished && gold>0) Gold+=gold; }
        public static int Bounty(bool splitter,bool fragment) => splitter?30:fragment?10:15;

        public bool CanBuy(Role role,int tier,int price) => Chosen && !Finished && role==Class && tier>Tier && Gold>=price;
        // The better weapons also take what the harder grounds yield.
        public bool Buy(Role role,int tier,int price,int edge,int cores=0,int gems=0,int jelly=0)
        {
            if(!CanBuy(role,tier,price) || price<0 || edge<100 || cores<0 || gems<0 || jelly<0 || Cores<cores || Gems<gems || Jelly<jelly) return false;
            Gold-=price; Cores-=cores; Gems-=gems; Jelly-=jelly; upgrades[role]=(tier,edge);
            return true;
        }
        // The archer's last bow, forged from what the slimes and the golems leave: the bow of cleansing,
        // the one thing the seal in the hollow answers to.
        public const int PurifierTier=2;
        public bool HasPurifier => Class==Role.Archer && Tier>=PurifierTier;
        // The weapon's edge, the wielder's level and an elixir of might all scale a blow.
        public int Forged(int amount) => amount<=0?0:(int)(((long)amount*Edge*Might*Boost+500000)/1000000);
    }
}
