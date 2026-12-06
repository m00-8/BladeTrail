using UnityEngine;

namespace BladeTrail
{
    // Where the camp's loose furniture stands, as (x, z). The editor builder sets it out from these
    // numbers and the game reads the same numbers so that nobody walks through it.
    public static class CampMap
    {
        // Four poles carry two lines of pennants across the road, north and south of the shops.
        public const float PoleX = 3.1f, NorthLine = 9.2f, SouthLine = -1.2f;
        // The practice yard north of the smithy.
        public static readonly Vector2 Dummy = new Vector2(4.5f, 12.9f), Butt = new Vector2(6.7f, 13.1f), Bales = new Vector2(8.6f, 12.6f);
        // What stands outside the smithy.
        public static readonly Vector2 Armour = new Vector2(5.55f, 10.7f), Crates = new Vector2(7.3f, 10.8f), Spears = new Vector2(5.5f, 2.45f);
        // The two display steps under the awning of the potion stall.
        public static readonly Vector2 StepsA = new Vector2(-6.55f, 2.75f), StepsB = new Vector2(-6.55f, 6.25f);
        // The fire and the logs to sit on round it.
        public static readonly Vector2 Fire = new Vector2(-4.36f, 1.08f), LogA = new Vector2(-5.75f, .15f), LogB = new Vector2(-4.25f, -.65f);
        public const float LogTurnA = 52f, LogTurnB = 98f;

        public static void Register()
        {
            for (int side = -1; side <= 1; side += 2)
            {
                ValleyWalk.AddCircle(side * PoleX, NorthLine, .16f);
                ValleyWalk.AddCircle(side * PoleX, SouthLine, .16f);
            }
            ValleyWalk.AddCircle(Dummy.x, Dummy.y, .45f);
            ValleyWalk.AddCircle(Butt.x, Butt.y, .7f);
            ValleyWalk.AddCircle(Bales.x, Bales.y, .85f);
            ValleyWalk.AddCircle(Armour.x, Armour.y, .4f);
            ValleyWalk.AddCircle(Crates.x, Crates.y, .7f);
            ValleyWalk.AddCircle(Spears.x, Spears.y, .42f);
            ValleyWalk.AddCircle(StepsA.x, StepsA.y, .4f);
            ValleyWalk.AddCircle(StepsB.x, StepsB.y, .4f);
            ValleyWalk.AddCircle(LogA.x, LogA.y, .55f);
            ValleyWalk.AddCircle(LogB.x, LogB.y, .55f);
        }
    }
}
