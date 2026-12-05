using UnityEngine;

namespace BladeTrail
{
    // Where the two side valleys lie. The editor builder carves and dresses them from these numbers,
    // and the game reads the same numbers for walking bounds and spawning.
    public static class HuntMap
    {
        public const float Radius = 24f;
        // The golem quarry opens off the west side of the meadow, the charmed hollow off the east.
        public static readonly Vector3 Quarry = new Vector3(-68f, 0, 52f);
        public static readonly Vector3 Hollow = new Vector3(68f, 0, 36.4f);
        // Lanes from the meadow's edge to each ground: minX, maxX, minZ, maxZ.
        public static readonly Vector4 QuarryLane = new Vector4(-46f, -28.5f, 49.9f, 54.1f);
        public static readonly Vector4 HollowLane = new Vector4(28.5f, 46f, 34.4f, 38.4f);
        // What stands in the middle of each ground.
        public const float MonolithRadius = 2.1f, AltarRadius = 1.7f, PillarRadius = 1.25f;
        // Four things stand in each ground besides its centrepiece, at these offsets from the middle.
        public static readonly Vector2[] Pillars = { new Vector2(10, 9), new Vector2(-11, 7), new Vector2(8, -11), new Vector2(-9, -10) };

        public static bool NearPillar(Vector3 centre, Vector3 p, float body)
        {
            foreach (var spot in Pillars)
            {
                float dx = p.x - centre.x - spot.x, dz = p.z - centre.z - spot.y, gap = PillarRadius + body;
                if (dx * dx + dz * dz < gap * gap) return true;
            }
            return false;
        }

        public static void Register()
        {
            ValleyWalk.AddGround(Quarry.x, Quarry.z, Radius - 1.2f);
            ValleyWalk.AddGround(Hollow.x, Hollow.z, Radius - 1.2f);
            ValleyWalk.AddLane(QuarryLane.x, QuarryLane.y, QuarryLane.z, QuarryLane.w);
            ValleyWalk.AddLane(HollowLane.x, HollowLane.y, HollowLane.z, HollowLane.w);
            ValleyWalk.AddCircle(Quarry.x, Quarry.z, MonolithRadius);
            ValleyWalk.AddCircle(Hollow.x, Hollow.z, AltarRadius);
            foreach (var spot in Pillars)
            {
                ValleyWalk.AddCircle(Quarry.x + spot.x, Quarry.z + spot.y, PillarRadius);
                ValleyWalk.AddCircle(Hollow.x + spot.x, Hollow.z + spot.y, PillarRadius * .7f);
            }
        }

        public static bool InQuarry(Vector3 p) => p.x < -35.5f;
        public static bool InHollow(Vector3 p) => p.x > 35.5f;
    }
}
