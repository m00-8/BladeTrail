namespace BladeTrail
{
    // What is carried besides gold: the jelly that slimes leave, the cores that golems leave and the
    // crystals that succubi leave, which the smith needs for the better weapons, and scrolls that take
    // the bearer back to the camp.
    public sealed partial class WarriorRun
    {
        public const int ScrollCap=3;
        public int Cores { get; private set; }
        public int Gems { get; private set; }
        public int Jelly { get; private set; }
        public int Scrolls { get; private set; }

        public void Loot(bool golem)
        {
            if(Finished)return;
            if(golem)Cores++;else Gems++;
        }
        // What a slime leaves.
        public void Gather() { if(!Finished)Jelly++; }
        public bool BuyScroll(int price)
        {
            if(!Chosen || Finished || price<0 || Scrolls>=ScrollCap || Gold<price) return false;
            Gold-=price; Scrolls++;
            return true;
        }
        public bool UseScroll()
        {
            if(Finished || !Chosen || Scrolls==0) return false;
            Scrolls--;
            return true;
        }
    }
}
