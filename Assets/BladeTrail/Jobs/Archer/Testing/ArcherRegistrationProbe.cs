#if UNITY_EDITOR
namespace BladeTrail
{
    // A replaceable Lab fixture for testing registration and teardown without combat.
    public sealed class ArcherRegistrationProbe : InputPreviewModule
    {
        public JobId testId=JobId.Archer;
        public override JobId Id=>testId;
        public int ShutdownCount {get;private set;}
        public override void Shutdown(){ShutdownCount++;base.Shutdown();}
    }
}
#endif
