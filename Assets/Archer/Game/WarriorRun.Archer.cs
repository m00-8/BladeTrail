using System;
namespace BladeTrail
{
    // The archer's rules: what an arrow is worth and what it does to the guardian.
    public sealed partial class WarriorRun
    {
        // Arrows always reach the guardian. Only an opening takes the full draw; armour turns the rest.
        public int Shoot(int power)
        {
            if(Class!=Role.Archer || !IgrisAwake || Life<=0 || Area!=Zone.Guardian || power<=0)return 0;
            bool open=Exposed;
            int amount=open?power:Math.Max(1,power/3);
            Hits++;
            if(open){opening=false;Wait=Math.Min(Wait,.72f);}
            ApplyGuardianDamage(amount);
            return amount;
        }
        // Draw is the pull between brace height and full draw, 0 to 1.
        public const float MinimumDraw=.25f;
        public static int ShotPower(float draw,bool focused)
        {
            if(draw<MinimumDraw)return 0;
            if(focused && draw>=.98f)return 24;
            return 5+(int)Math.Round(9*Math.Min(1,(draw-MinimumDraw)/(1-MinimumDraw)));
        }
    }
}
