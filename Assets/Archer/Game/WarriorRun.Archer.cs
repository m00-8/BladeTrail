using System;
namespace BladeTrail
{
    // The archer's rules: what an arrow is worth and what it does to the guardian.
    public sealed partial class WarriorRun
    {
        // Arrows always reach the guardian. Only an opening takes the full draw; armour turns the rest.
        public int Shoot(int power)
        {
            if(Class!=Role.Archer || Area!=Zone.Guardian || power<=0)return 0;
            bool open=Exposed;
            int amount=open?power:Math.Max(1,power/3);
            Hits++; Life=Math.Max(0,Life-amount);
            if(Life==0)Spawn(Zone.Won,0);
            else if(open){opening=false;Wait=Math.Min(Wait,.72f);}
            return amount;
        }
        // draw is the pull between brace height and full draw, 0 to 1. Matches the sword's 8 / 24 / 38.
        public const float MinimumDraw=.25f;
        public static int ShotPower(float draw,bool focused)
        {
            if(draw<MinimumDraw)return 0;
            if(focused && draw>=.98f)return 38;
            return 8+(int)Math.Round(16*Math.Min(1,(draw-MinimumDraw)/(1-MinimumDraw)));
        }
    }
}
