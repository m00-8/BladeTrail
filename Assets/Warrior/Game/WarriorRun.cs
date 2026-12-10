using System;
namespace BladeTrail
{
    // Pure C# rules, shared by the desktop and tracked-controller paths.
    public sealed partial class WarriorRun
    {
        public enum Zone { Camp, Small, Large, Twins, Road, Gate, Guardian, Won, Lost }
        public enum Pattern { None, Leap, Overhead, Sweep, Rush, Double }
        public enum Outcome { None, Hurt, Parry, Perfect, Evade, Death }
        // Keep the serialized shop roles compatible, using the equipped job as the single source of truth.
        public enum Role
        {
            None=(int)JobId.None, Swordsman=(int)JobId.Swordsman, Archer=(int)JobId.Archer,
            Mage=(int)JobId.Mage, Rogue=(int)JobId.Rogue, Healer=(int)JobId.Healer
        }
        public Role Class => (Role)SelectedJob;
        public Zone Area { get; private set; }
        public Pattern Attack { get; private set; }
        public int Hp { get; private set; } = 100;
        public int Flasks { get; private set; } = 2;
        public int Life { get; private set; }
        public int Hits { get; private set; }
        public int Guards { get; private set; }
        public int Step { get; private set; }
        public int Strikes { get; private set; }
        public float Wait { get; private set; }
        public float Clock { get; private set; }
        public JobId SelectedJob { get; private set; }
        public bool Chosen => SelectedJob!=JobId.None;
        public bool Finished => Area==Zone.Won || Area==Zone.Lost;
        public sealed class TrialResult
        {
            public readonly bool IsTrial, Passed;
            public readonly JobId Job;
            public readonly Zone LastZone;
            public readonly double Seconds;
            public readonly int Kills, DamageTaken, PotionsUsed, Health, MaxHealth;

            internal TrialResult(WarriorRun run,bool passed)
            {
                IsTrial=run.trialStart.HasValue;
                Passed=passed;
                Job=run.SelectedJob;
                LastZone=run.Area;
                Seconds=run.TrialSeconds;
                Kills=run.Kills;
                DamageTaken=run.DamageTaken;
                PotionsUsed=run.PotionsUsed;
                Health=run.Hp;
                MaxHealth=run.MaxHp;
            }
        }
        // A monotonic wall clock excludes combat slow motion and is independent of the rig.
        static double Now => (double)System.Diagnostics.Stopwatch.GetTimestamp()/System.Diagnostics.Stopwatch.Frequency;
        double? trialStart;
        internal bool TrialStarted => trialStart.HasValue;
        public TrialResult Result { get; private set; }
        public int Kills { get; private set; }
        public int DamageTaken { get; private set; }
        public int PotionsUsed { get; private set; }
        public double TrialSeconds => Result!=null ? Result.Seconds : trialStart.HasValue ? Now-trialStart.Value : 0;

        internal void CountSlimeDeath() => CountHuntDeath();
        internal void CountHuntDeath() { if(trialStart.HasValue && InField)Kills++; }

        internal void EnterPractice()
        {
            if(!trialStart.HasValue || Finished)return;
            trialStart=null;
            Kills=DamageTaken=PotionsUsed=0;
        }

        void Finish(bool passed)
        {
            Result=new TrialResult(this,passed);
            Spawn(passed?Zone.Won:Zone.Lost,0);
        }
        // Out hunting. Clearing the slime meadow breaks the seal on the gate (Road), and the other
        // grounds stay open until the gate is reached.
        public bool InField => Area==Zone.Small || Area==Zone.Large || Area==Zone.Twins || Area==Zone.Road;
        public bool Fighting => InField || Area==Zone.Guardian;
        public const int IgrisHealth=3600;
        public bool IgrisAwake { get; private set; }
        public bool Exposed => InField || (Area==Zone.Guardian && IgrisAwake && Life>0);
        public int Maximum => Area==Zone.Guardian?IgrisHealth:0;
        internal void AwakenIgris(){if(Area==Zone.Guardian && Life>0)IgrisAwake=true;}
        internal void CountCourtGuard(){if(Area==Zone.Guardian && trialStart.HasValue)Kills++;}
        internal Outcome CourtImpact(int damage,bool parry,bool perfect){
            if(Area!=Zone.Guardian || Concealed || damage<=0)return Outcome.None;
            if(Class!=Role.Swordsman || !parry)return TakePlayerDamage(damage);
            Guards++;return perfect?Outcome.Perfect:Outcome.Parry;
        }
        internal void EndCourt(){if(Area==Zone.Guardian && IgrisAwake && Life==0){if(trialStart.HasValue)Kills++;Finish(true);}}
        public float DoorProgress { get; private set; }
        public bool DoorReady => DoorProgress >= 1f;
        public int Next => Area==Zone.Camp && Chosen?0:Area==Zone.Road?1:Area==Zone.Gate && DoorReady?2:-1;
        double doorSeconds;
        public void OpenDoor(float seconds)
        {
            if (Area!=Zone.Gate || DoorReady || !(seconds>0)) return;
            // Keep accumulated time in double precision so 144 ticks at 60 Hz open the door.
            doorSeconds = Math.Min(2.4, doorSeconds + seconds);
            DoorProgress = (float)(doorSeconds / 2.4);
        }
        public float Duration => Attack==Pattern.Double?3.65f:Attack==Pattern.Leap?1.4f:Attack==Pattern.Rush?2.3f:2.6f;
        public bool HasImpact => Attack!=Pattern.None && Strikes<(Attack==Pattern.Double?2:1);
        public bool Opening => opening;
        bool opening;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool Immortal { get; set; }
        internal void RefillHealth(){if(!Finished)Hp=MaxHp;}
        internal void RefillFlasks(){if(!Finished)Flasks=Math.Max(Flasks,2);}
#endif
        public void Select(Role role) => Select((JobId)role);
        public void Select(JobId job=JobId.Swordsman)
        {
            if(Finished || !JobNames.Valid(job))return;
            if(!Chosen)Mana=Math.Max(Mana,StartingMana);
            if(SelectedJob!=job)SetConcealed(false);
            SelectedJob=job;
        }
        public bool Travel(int to) => Travel(to,false);
        internal bool Travel(int to,bool repeatTest)
        {
            if(to<0 || to!=Next) return false;
            if(to==0)
            {
                if(!repeatTest)trialStart=Now;
                Spawn(Zone.Small,2.2f);
            }
            else if(to==1) Spawn(Zone.Gate,0f);
            else Spawn(Zone.Guardian,1.35f);
            return true;
        }
        void Spawn(Zone z,float wait)
        {
            Area=z; Life=Maximum; Step=0; Stop(wait,false);
        }
        void Stop(float wait,bool allow)
        {
            Attack=Pattern.None; Wait=wait; Clock=0; Strikes=0; opening=allow;
        }
        public bool Concealed { get; private set; }

        internal void SetConcealed(bool value)
        {
            Concealed=value;
            if(value && Area==Zone.Guardian && Attack!=Pattern.None)
                Stop(1.9f,true);
        }

        public void Tick(float delta)
        {
            if(Concealed || Area!=Zone.Guardian || delta<=0) return;
            if(Attack==Pattern.None)
            {
                Wait=Math.Max(0,Wait-delta); if(Wait>0) return;
                opening=false;Clock=0;Strikes=0;
                if(Step<3) Attack=(Pattern)((int)Pattern.Overhead+Step);
                else if(Life<=IgrisHealth*.35f && (Step-3)%3==0) Attack=Pattern.Double;
                else Attack=(Pattern)((int)Pattern.Overhead+Step%3);
                Step++;
            }
            else
            {
                Clock+=delta;
                if(Clock>=Duration && !HasImpact) Stop(1.9f,true);
            }
        }
        public Outcome Impact(bool parry,bool perfect,bool crouch,bool dash,bool inReach=true)
        {
            if(Concealed || Area!=Zone.Guardian || !HasImpact) return Outcome.None;
            Strikes++;
            if(!inReach) return Outcome.Evade;
            // An archer carries no blade to parry with. A leap clears every pattern instead.
            if(Class==Role.Archer)
            {
                if(dash || (Attack==Pattern.Sweep && crouch)) return Outcome.Evade;
            }
            else if(Attack==Pattern.Overhead || Attack==Pattern.Double)
            {
                if(Class==Role.Swordsman && parry)
                {
                    Guards++;
                    if(!HasImpact) Stop(perfect?2.75f:2.1f,true);
                    return perfect?Outcome.Perfect:Outcome.Parry;
                }
            }
            else if(dash || (Attack==Pattern.Sweep && crouch)) return Outcome.Evade;
            return TakePlayerDamage(Attack==Pattern.Double?10:16);
        }
        public int Strike(bool strong, bool charged)
        {
            if(Class!=Role.Swordsman || Area!=Zone.Guardian || !Exposed)return 0;
            int amount=Forged(StrikePower(strong,charged));
            return DamageGuardian(amount) ? amount : 0;
        }
        internal bool DamageGuardian(int amount)
        {
            if(!Chosen || Area!=Zone.Guardian || !Exposed || amount<=0)return false;
            Hits++;
            opening=false;
            Wait=Math.Min(Wait,.72f);
            return ApplyGuardianDamage(amount);
        }

        internal bool ApplyGuardianDamage(int amount)
        {
            if(!IgrisAwake || Area!=Zone.Guardian || amount<=0 || Life<=0)return false;
            Life=Math.Max(0,Life-amount);
            return true;
        }
        public static int StrikePower(bool strong,bool charged) => charged && strong?38:strong?24:8;

        public void SetFieldStage(Zone next)
        {
            if(InField && Area!=Zone.Road && (next==Zone.Small || next==Zone.Large || next==Zone.Twins || next==Zone.Road)) Spawn(next,0);
        }

        public Outcome ReceiveSlimeHit(int damage=6)
        {
            return InField && !Concealed && damage>0 ? TakePlayerDamage(damage) : Outcome.None;
        }

        Outcome TakePlayerDamage(int damage)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(Immortal)return Outcome.None;
#endif
            int applied=Math.Min(Hp,damage);
            Hp-=applied;
            if(trialStart.HasValue)DamageTaken+=applied;
            if(Hp>0)return Outcome.Hurt;
            Finish(false);return Outcome.Death;
        }
        public bool Heal()
        {
            if(Finished || !Chosen || Flasks==0 || Hp>=MaxHp) return false;
            Hp=Math.Min(MaxHp,Hp+Math.Max(40,MaxHp*2/5)); Flasks--;
            if(trialStart.HasValue)PotionsUsed++;
            return true;
        }
    }

}
