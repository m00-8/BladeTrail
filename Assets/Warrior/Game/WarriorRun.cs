using System;
namespace BladeTrail
{
    // Pure C# rules, shared by the desktop and tracked-controller paths.
    public sealed partial class WarriorRun
    {
        public enum Zone { Camp, Small, Large, Twins, Road, Gate, Guardian, Won, Lost }
        public enum Pattern { None, Leap, Overhead, Sweep, Rush, Double }
        public enum Outcome { None, Hurt, Parry, Perfect, Evade, Death }
        public enum Role { None, Swordsman, Archer }
        public Role Class { get; private set; }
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
        public bool Chosen => Class!=Role.None;
        public bool Finished => Area==Zone.Won || Area==Zone.Lost;
        // Out hunting. Clearing the slime meadow breaks the seal on the gate (Road), and the other
        // grounds stay open until the gate is reached.
        public bool InField => Area==Zone.Small || Area==Zone.Large || Area==Zone.Twins || Area==Zone.Road;
        public bool Fighting => InField || Area==Zone.Guardian;
        public bool Exposed => InField || (Area==Zone.Guardian && Attack==Pattern.None && opening);
        public int Maximum => Area==Zone.Guardian?144:0;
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
        internal void RefillFlasks(){if(!Finished)Flasks=2;}
#endif
        // The weapon in hand decides the class. It may change whenever another one is picked up.
        public void Select(Role role=Role.Swordsman)
        {
            if(Finished || role==Role.None)return;
            if(!Chosen)Mana=Math.Max(Mana,StartingMana);
            Class=role;
        }
        public bool Travel(int to)
        {
            if(to<0 || to!=Next) return false;
            if(to==0) Spawn(Zone.Small,2.2f);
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
        public void Tick(float delta)
        {
            if(Area!=Zone.Guardian || delta<=0) return;
            if(Attack==Pattern.None)
            {
                Wait=Math.Max(0,Wait-delta); if(Wait>0) return;
                opening=false;Clock=0;Strikes=0;
                if(Step<3) Attack=(Pattern)((int)Pattern.Overhead+Step);
                else if(Life<=72 && (Step-3)%3==0) Attack=Pattern.Double;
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
            if(Area!=Zone.Guardian || !HasImpact) return Outcome.None;
            Strikes++;
            if(!inReach) return Outcome.Evade;
            // An archer carries no blade to parry with. A leap clears every pattern instead.
            if(Class==Role.Archer)
            {
                if(dash || (Attack==Pattern.Sweep && crouch)) return Outcome.Evade;
            }
            else if(Attack==Pattern.Overhead || Attack==Pattern.Double)
            {
                if(parry)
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
            if(!Chosen || Area!=Zone.Guardian || !Exposed)return 0;
            int amount=Forged(StrikePower(strong,charged));
            Hits++; Life=Math.Max(0,Life-amount); opening=false;
            if(Life==0)Spawn(Zone.Won,0);else Wait=Math.Min(Wait,.72f);
            return amount;
        }
        public static int StrikePower(bool strong,bool charged) => charged && strong?24:strong?14:5;

        public void SetFieldStage(Zone next)
        {
            if(InField && Area!=Zone.Road && (next==Zone.Small || next==Zone.Large || next==Zone.Twins || next==Zone.Road)) Spawn(next,0);
        }

        public Outcome ReceiveSlimeHit(int damage=6)
        {
            return InField ? TakePlayerDamage(damage) : Outcome.None;
        }

        Outcome TakePlayerDamage(int damage)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(Immortal)return Outcome.None;
#endif
            Hp=Math.Max(0,Hp-damage);
            if(Hp>0)return Outcome.Hurt;
            Spawn(Zone.Lost,0);return Outcome.Death;
        }
        public bool Heal()
        {
            if(Finished || !Chosen || Flasks==0 || Hp>=MaxHp) return false;
            Hp=Math.Min(MaxHp,Hp+Math.Max(40,MaxHp*2/5)); Flasks--;return true;
        }
    }

    // Input is the motion of a virtual cursor on the guide plane, in metres.
    public sealed class TraceJudge
    {
        public int Index { get; private set; }
        float lastTime,started,px,py,lockUntil; bool have;
        // How near a stroke has to pass a seal. Wide enough for the tip of a swung sword in the headset.
        public const float Radius=.15f;
        public static float X(int i) => -.20f+.2f*i;
        public static float Y(int i) => .14f-.14f*i;
        public void Clear(){have=false;Index=0;lockUntil=0;}
        public int Sample(float x,float y,float t)
        {
            if(!have || t-lastTime>.22f || t<lastTime)
            {have=true;Index=0;lastTime=t;px=x;py=y;return 0;}
            float dx=x-px,dy=y-py,dt=t-lastTime,ds=dx*dx+dy*dy;
            if(Index>0 && t-started>.85f) Index=0;
            int score=0;
            if(t>=lockUntil && dt>.00001f)
            {
                float prev=-1;
                while(Index<3)
                {
                    float ax=X(Index)-px,ay=Y(Index)-py;
                    float k=ds>1e-8f?Math.Max(0,Math.Min(1,(ax*dx+ay*dy)/ds)):0;
                    float ex=ax-dx*k,ey=ay-dy*k;
                    if(k<prev || ex*ex+ey*ey>Radius*Radius) break;
                    if(Index==0) started=lastTime+k*dt;
                    prev=k; Index++;
                }
                if(Index==3)
                {
                    float elapsed=t-started;
                    score=elapsed<=.58f && elapsed>0 ? 2 : 1;
                    Index=0;lockUntil=t+.47f;
                }
            }
            px=x;py=y;lastTime=t;
            return score;
        }
    }
}
