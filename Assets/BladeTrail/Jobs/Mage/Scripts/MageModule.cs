namespace BladeTrail
{
    // The mage's job module. Combat (staff, bolts, meteor, blink, barrier) lives in Assets/Lobby/Mage; this
    // reports the barrier (Lobby.Mage.MageShield) to the team's guard check (TrailWalker reads IJobDefense).
    public sealed class MageModule : InputPreviewModule, IJobDefense
    {
        public override JobId Id => JobId.Mage;
        // Holding the staff from the camp rack makes the mage ready, so leaving camp opens the hunt.
        public override bool CombatReady => Equipped;
        public override string Hint => CombatReady ? Id.Label() : Id.Label() + " · 거치대에서 지팡이를 집으세요";

        static Lobby.Mage.MageShield Barrier => Lobby.Mage.MageShield.Current;
        public bool Guarding => Barrier && Barrier.Up;
        public bool Perfect => Barrier && Barrier.Perfect;
        public float GuardStarted => Barrier ? Barrier.GuardClock : -9f;
    }
}
