using UnityEngine;

namespace BladeTrail
{
    // Where everything lies. The camp is at the origin and the player starts there facing north (+Z).
    // Three hunting grounds fan out far to the north: the slime meadow to the north-west, the golem
    // quarry due north and the charmed hollow to the north-east. The Star Gate and its hall, built at
    // the north end of the valley, stand turned round far to the south.
    // The editor builder carves and dresses the land from these numbers, and the game reads the same
    // numbers for walking bounds and spawning.
    public static class HuntMap
    {
        public const float Radius = 24f;
        public static readonly Vector3 Meadow = new Vector3(-92f, 0, 100f);
        public static readonly Vector3 Quarry = new Vector3(0f, 0, 142f);
        public static readonly Vector3 Hollow = new Vector3(92f, 0, 100f);
        // The slimes keep to a square in the middle of their ground.
        public const float MeadowHalf = 15f;

        // The hall keeps the numbers it was built with: a point of the hall, as built, lies in the world
        // at (-x, y, HallTurn - z), and the same sum turns a world point back. Its gate, built at z = 82,
        // now stands at z = -70 and opens to the north.
        public const float HallTurn = 12f;
        public static Vector3 Hall(Vector3 p) => new Vector3(-p.x, p.y, HallTurn - p.z);
        public static Vector3 Hall(float x, float y, float z) => new Vector3(-x, y, HallTurn - z);
        // How far along the pilgrim road a world point is, in the hall's own numbers: 82 at the gate,
        // 87 on entering the nave, 104 where the guardian waits.
        public static float Nave(Vector3 world) => HallTurn - world.z;

        // A road runs from the valley to each ground and to the gate: where it leaves, where it ends,
        // and half its width for walking.
        public struct Road
        {
            public Vector3 from, to; public float half;
            public Road(Vector3 a, Vector3 b, float width) { from = a; to = b; half = width; }
        }
        public const int ToMeadow = 0, ToQuarry = 1, ToHollow = 2, ToGate = 3;
        public static readonly Road[] Roads =
        {
            Into(new Vector3(-21f, 0, 57f), Meadow, 2.6f),
            Into(new Vector3(0f, 0, 73f), Quarry, 3.4f),
            Into(new Vector3(21f, 0, 57f), Hollow, 2.6f),
            new Road(new Vector3(0, 0, -8f), new Vector3(0, 0, -67.5f), 3.2f),
        };
        // A road to a ground stops a little way inside its rim.
        static Road Into(Vector3 from, Vector3 ground, float half)
        {
            Vector3 way = (ground - from).normalized;
            return new Road(from, ground - way * (Radius - 5f), half);
        }
        // Where a ground's road comes in through its rim.
        public static Vector3 Door(int road, Vector3 ground)
        {
            Vector3 way = (Roads[road].from - ground).normalized;
            return ground + way * (Radius - 3f);
        }

        // What stands in the middle of the quarry and the hollow.
        public const float MonolithRadius = 2.1f, AltarRadius = 1.7f, PillarRadius = 1.25f;
        // Four stones stand in the quarry besides the centrepiece, at these offsets from the middle.
        public static readonly Vector2[] Pillars = { new Vector2(10, 9), new Vector2(-11, 7), new Vector2(8, -11), new Vector2(-9, -10) };

        // The hollow is the succubus queen's court. A five-pointed star is cut into its floor with one
        // point towards the road in, and a seal stone stands beyond each gap between the points. Points
        // and stones are counted round from the road, anticlockwise.
        public const float StarRadius = 9.6f, StoneRing = 13.4f, StoneRadius = 1.05f;
        public const int StarPoints = 5;
        // Degrees round from east to the point that faces the road.
        public static readonly float StarTurn = Mathf.Atan2(Roads[ToHollow].from.z - Hollow.z, Roads[ToHollow].from.x - Hollow.x) * Mathf.Rad2Deg;
        public static Vector3 StarWay(float point)
        {
            float a = (StarTurn + point * 360f / StarPoints) * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
        }
        public static Vector3 StarTip(int point) => Hollow + StarWay(point) * StarRadius;
        public static Vector3 SealStone(int gap) => Hollow + StarWay(gap + .5f) * StoneRing;

        // Her likeness in stone stands on either side of the mouth of the hollow's road, and is solid.
        public const float WardenRadius = 1.5f;
        public static Vector3 Warden(int side)
        {
            var road = Roads[ToHollow];
            Vector3 along = (road.to - road.from).normalized, across = new Vector3(along.z, 0, -along.x);
            return road.from - along * .5f + across * (side * (road.half + 2.1f));
        }

        public static bool NearPillar(Vector3 centre, Vector3 p, float body)
        {
            if (centre == Hollow)
            {
                for (int k = 0; k < StarPoints; k++)
                {
                    Vector3 stone = SealStone(k);
                    float dx = p.x - stone.x, dz = p.z - stone.z, gap = StoneRadius + body;
                    if (dx * dx + dz * dz < gap * gap) return true;
                }
                return false;
            }
            foreach (var spot in Pillars)
            {
                float dx = p.x - centre.x - spot.x, dz = p.z - centre.z - spot.y, gap = PillarRadius + body;
                if (dx * dx + dz * dz < gap * gap) return true;
            }
            return false;
        }

        public static float FromRoad(Road road, float x, float z)
        {
            float ax = road.to.x - road.from.x, az = road.to.z - road.from.z;
            float k = Mathf.Clamp01(((x - road.from.x) * ax + (z - road.from.z) * az) / (ax * ax + az * az));
            float dx = x - road.from.x - ax * k, dz = z - road.from.z - az * k;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        public static void Register()
        {
            ValleyWalk.AddGround(Meadow.x, Meadow.z, Radius - 1.2f);
            ValleyWalk.AddGround(Quarry.x, Quarry.z, Radius - 1.2f);
            ValleyWalk.AddGround(Hollow.x, Hollow.z, Radius - 1.2f);
            foreach (var road in Roads) ValleyWalk.AddRoad(road.from.x, road.from.z, road.to.x, road.to.z, road.half);
            ValleyWalk.AddCircle(Quarry.x, Quarry.z, MonolithRadius);
            ValleyWalk.AddCircle(Hollow.x, Hollow.z, AltarRadius);
            for (int side = -1; side <= 1; side += 2) { Vector3 at = Warden(side); ValleyWalk.AddCircle(at.x, at.z, WardenRadius); }
            foreach (var spot in Pillars) ValleyWalk.AddCircle(Quarry.x + spot.x, Quarry.z + spot.y, PillarRadius);
            for (int k = 0; k < StarPoints; k++) { Vector3 stone = SealStone(k); ValleyWalk.AddCircle(stone.x, stone.z, StoneRadius * .85f); }
        }

        // Which ground a point belongs to, counting the road that leads to it.
        public static bool InMeadow(Vector3 p) => p.x < -33f && p.z > 50f;
        public static bool InQuarry(Vector3 p) => p.z > 80f && Mathf.Abs(p.x) <= 33f;
        public static bool InHollow(Vector3 p) => p.x > 33f && p.z > 50f;
        // South of the camp: the road to the gate, and the hall behind it.
        public static bool OnGateRoad(Vector3 p) => p.z < -12f;
    }
}
