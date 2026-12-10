namespace BladeTrail
{
    // The weapon worked with the two magic stones: the best the smith can make of it, whatever the job.
    public sealed partial class WarriorRun
    {
        public const int EmpoweredEdge=160;
        public bool Empowered { get; private set; }
        public void Empower()
        {
            if(Finished || !Chosen)return;
            Empowered=true;
            upgrades[Class]=(System.Math.Max(Tier,PurifierTier),System.Math.Max(Edge,EmpoweredEdge));
        }
    }
}
