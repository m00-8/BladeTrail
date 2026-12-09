using System;
namespace BladeTrail
{
    // The archer's arrows. The quiver starts full; every arrow loosed is spent, and the smith sells
    // them in bundles that fill the quiver as far as it goes. Skills take none, and in the developer's
    // run nothing is spent.
    public sealed partial class WarriorRun
    {
        public const int QuiverCap=50, ArrowBundle=25, ArrowPrice=20;
        public int Arrows { get; private set; } = QuiverCap;

        public bool SpendArrow()
        {
            if(Finished || Class!=Role.Archer) return false;
            if(Unlimited) return true;
            if(Arrows<=0) return false;
            Arrows--;
            return true;
        }
        public bool BuyArrows(int price,int count)
        {
            if(!Chosen || Finished || Class!=Role.Archer || price<0 || count<1 || Arrows>=QuiverCap || Gold<price) return false;
            Gold-=price; Arrows=Math.Min(QuiverCap,Arrows+count);
            return true;
        }
    }
}
