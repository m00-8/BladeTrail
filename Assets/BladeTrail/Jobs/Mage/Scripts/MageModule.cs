namespace BladeTrail
{
    // The mage's job module. Combat (staff, bolts, meteor, blink, barrier) lives in Assets/Lobby/Mage; this
    // reports the barrier (Lobby.Mage.MageShield) to the team's guard check (TrailWalker reads IJobDefense)
    // and lets the spells land through the team's combat resolver (Strike).
    public sealed class MageModule : InputPreviewModule, IJobDefense, IJobWard
    {
        public override JobId Id => JobId.Mage;
        // Holding the staff from the camp rack makes the mage ready, so leaving camp opens the hunt.
        public override bool CombatReady => Equipped;
        public override string Hint => CombatReady ? Id.Label() : Id.Label() + " · 거치대에서 지팡이를 집으세요";

        static Lobby.Mage.MageShield Barrier => Lobby.Mage.MageShield.Current;
        public bool Guarding => Barrier && Barrier.Up;
        public bool Perfect => Barrier && Barrier.Perfect;
        public float GuardStarted => Barrier ? Barrier.GuardClock : -9f;
        // The barrier also stops the hunt foes' blows and charms from in front (TrailWalker asks before the hit lands).
        public bool Wards(FieldSlime attacker) => Barrier && Barrier.TryBlock(attacker);

        static MageModule live;
        public override void Initialize(JobContext context) { base.Initialize(context); live = this; }
        public override void Shutdown() { if (live == this) live = null; base.Shutdown(); }

        // A spell's hit, sent the way the sword's and the dagger's are: the resolver scales it with the
        // player's level, checks the target is fair game, and the walker shows the number and the health bar.
        // Each call is its own action, so one bolt or one meteor hurts a target once.
        // Returns what the target lost, 0 when the hunt refused the hit, or -1 when no hunt is running for
        // the mage (labs, the lobby, staff not held); the caller then applies its own damage as before.
        public static int Strike(ICombatTarget target, int damage)
        {
            var sink = live ? live.Context?.Combat : null;
            if (sink == null || target == null) return -1;
            using (var action = sink.Begin(live))
            {
                if (action == null) return -1;
                var result = sink.Hit(new HitRequest(action, target, damage));
                return result.Applied ? result.Damage : 0;
            }
        }
    }
}
