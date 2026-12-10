using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    public sealed class RogueModule : JobModule, IJobMovement, IJobHudHints
    {
        [Header("그림자 단검")]
        [Min(1)] public int damage = 12;
        [Min(.01f)] public float attackInterval = .30f;
        [Min(.1f)] public float reach = 3.4f;
        [Header("VR 단검 휘두르기")]
        [Min(.03f)] public float swingDistance = .11f;
        [Min(.15f)] public float swingSpeed = .85f;
        [Range(.015f,.12f)] public float bladeRadius = .055f;
        sealed class Dagger
        {
            internal readonly RogueSwing swing=new RogueSwing();
            internal RogueEffects art;
            internal bool accepted,hit;
            internal double next;
            internal readonly RogueShoulder shoulder=new RogueShoulder();
            internal bool awaitingContact;
            internal void Reset(){swing.Reset();shoulder.Reset();accepted=hit=awaitingContact=false;}
        }
        readonly Dagger left=new Dagger(),right=new Dagger();
        readonly RogueWave[] waves={new RogueWave(),new RogueWave(),new RogueWave(),new RogueWave()};
        Vector3 tipInGrip,rootOffset;
        Quaternion rootRotation;
        bool nextLeft;
        ICombatTarget quarry,pending;
        readonly List<Collider> quarryVolumes=new List<Collider>(8);
        int quarryGeneration,pendingGeneration;
        double seekAt,attackAt,impactAt;
        readonly List<ICombatTarget> candidates=new List<ICombatTarget>(16);
        [Header("맹독")]
        [Min(1)] public int hitsRequired = 5;
        [Min(.01f)] public float poisonDuration = 5f, poisonInterval = 1f;
        [Min(1)] public int poisonDamage = 4;
        const int MaxStacks = 3;
        [Header("은신")]
        [Min(.01f)] public float stealthDuration = 6f;
        [Min(0)] public float speedBonus = .4f;
        [Header("그림자 분신")]
        [Min(.01f)] public float cloneDuration = 6f;
        [Range(0,1)] public float clonePower = .5f;

        sealed class Exposure
        {
            public ICombatTarget target;
            public int generation, hits;
            public PeriodicDamage poison;
            public RogueEffects.VenomAura aura;
        }

        readonly List<Exposure> exposures = new List<Exposure>(8);
        RogueEffects effects;
        Renderer[] hands;
        double revealedAt, cloneUntil;
        bool hidden, clone;
        public bool Concealed => hidden;
        public float MovementMultiplier => hidden ? 1f + speedBonus : 1f;
        public override JobId Id => JobId.Rogue;
        public override bool CombatReady => true;
        static double Now => Time.timeAsDouble;
        int shownStealth=-1, shownClone, shownHits, shownStacks, shownDecay;
        string status, pcControls, xrControls;
        int shownBlades=-1;
        public override string Hint { get { RefreshStatus();return status; } }

        void RefreshStatus()
        {
            double now=Now;
            var aim=Context.AimForStatus??Context.Aim;
            var target=aim?.Invoke(RogueWave.Range);
            var state=target==null?null:Find(target,target.Generation);
            int count=state?.hits??0, stacks=state?.poison?.Stacks??0;
            int decay=stacks>0?SecondsLeft(state.poison.End,now):0;
            int stealth=hidden?SecondsLeft(revealedAt,now):0, echo=clone?SecondsLeft(cloneUntil,now):0;
            int blades=Context.Rig.WeaponInHand(true)?1:0;
            if(Context.Rig.WeaponInHand(false))blades+=2;
            if(status!=null && shownBlades==blades && stealth==shownStealth && echo==shownClone && count==shownHits &&
                stacks==shownStacks && decay==shownDecay)return;
            shownBlades=blades;shownStealth=stealth;shownClone=echo;shownHits=count;shownStacks=stacks;shownDecay=decay;
            status="적중 "+count+"/"+hitsRequired+" · 맹독 "+stacks+"/"+MaxStacks;
            if(stacks>0)status+=" ("+decay+"초)";
            if(stealth>0)status+=" · 은신 "+stealth+"초";
            if(echo>0)status+=" · 분신 "+echo+"초";
            status+=" · "+BladeLabel;
            pcControls=AttackPrompt(false)+"  |  "+status;
            xrControls=AttackPrompt(true)+"  |  "+status;
        }
        internal string BladeLabel=>shownBlades==3?"쌍검":shownBlades==2?"오른손 단검":shownBlades==1?"왼손 단검":"양손 수납";
        internal (int hits,int stacks,int decay,int stealth,int echo) ReadHud()
        {
            RefreshStatus();return (shownHits,shownStacks,shownDecay,shownStealth,shownClone);
        }
        static int SecondsLeft(double end,double now)=>Mathf.Max(0,Mathf.CeilToInt((float)(end-now)));
        public string Controls(bool xr){RefreshStatus();return xr?xrControls:pcControls;}
        public string AttackPrompt(bool xr)
        {
            if(Context?.Rig && !Context.Rig.CanUseWeapon)return xr?"같은 쪽 어깨 뒤에서 그립으로 단검 인출":"G 왼손 · F 오른손 단검 인출";
            return xr?"어느 손으로든 베기 · 찌르기":"좌클릭으로 교대 베기";
        }
        public string DefensePrompt(bool xr) => Context?.Rig && !Context.Rig.CanUseWeapon?AttackPrompt(xr):xr?"오른쪽 스틱 아래로 은신":"2번 키로 은신";

        public override void Equip(JobEquipment item,JobHand hand,uint generation)
        {
            effects=item.GetComponent<RogueEffects>();
            effects?.Equipped(JobHand.Right);
            right.art=effects;left.art=effects?effects.Partner():null;
            if(effects)effects.Waves=waves;
            nextLeft=hand==JobHand.Left;
            var anchor=item.mainGrip?item.mainGrip:item.transform;
            tipInGrip=effects && effects.tip
                ? Quaternion.Inverse(anchor.rotation)*(effects.tip.position-anchor.position)
                : Vector3.up*.5f;
            rootRotation=Quaternion.Inverse(anchor.rotation)*item.transform.rotation;
            rootOffset=Quaternion.Inverse(anchor.rotation)*(item.transform.position-anchor.position);
            right.Reset();left.Reset();
            hands=hands??Context.HandRenderers?.Invoke();
        }
        public override void Input(JobButton button,bool pressed)
        {
            if(button!=JobButton.Activate || !pressed)return;
            double now=Now;
            bool useLeft=nextLeft;
            if(!Context.Rig.WeaponInHand(useLeft))useLeft=!useLeft;
            if(!Context.Rig.WeaponInHand(useLeft))return;
            var dagger=useLeft?left:right;
            if(now<dagger.next)return;
            nextLeft=!useLeft;dagger.next=now+attackInterval;
            Reveal();dagger.art?.Slash();AdvancePoison(now);
            var target=Context.Aim?.Invoke(reach);
            if(target==null)return;
            using(var action=Context.Combat.Begin(this))Strike(action,target,false,false,useLeft,now);
        }
        internal void ResetHand(bool onLeft)
        {
            var dagger=onLeft?left:right;
            dagger.Reset();dagger.art?.RestEdge();
            if(Context.Rig.WeaponInHand(onLeft))dagger.shoulder.BeginDraw();
        }
        void Fire(Vector3 start,Vector3 direction,bool echo)
        {
            foreach(var wave in waves)
            {
                if(wave.Active)continue;
                var rotation=Quaternion.LookRotation(direction);
                wave.Launch(Context.Combat.Begin(this),echo,start,rotation);
                effects?.Launch(echo,start,rotation);return;
            }
        }
        internal void WaveContact(RogueWave wave,ICombatTarget target,Vector3 point)
        {
            Strike(wave.Action,target,true,wave.Echo,false,Now,point);
        }

        // Called only after the shared mana / cooldown check has accepted the cast.
        internal void CastSkill(int skill,Pose head)
        {
            double now=Now;
            Vector3 forward=head.rotation*Vector3.forward;
            if(skill==0)
            {
                Reveal();
                AdvancePoison(now);
                var start=head.position-head.rotation*Vector3.up*.23f+forward*.46f;
                Fire(start,forward,false);
                if(clone && now<cloneUntil && effects && effects.Echo!=null)
                {
                    var echo=effects.Echo;
                    pending=null;attackAt=System.Math.Max(attackAt,now+.38);
                    Fire(echo.Origin,echo.Forward,true);
                }
            }
            else if(skill==1)
            {
                hidden=true;
                revealedAt=now+stealthDuration;
                Context.ConcealmentChanged?.Invoke(true);
                effects?.Shadow(true,hands);left.art?.Shadow(true,null);
            }
            else if(skill==2)
            {
                clone=true;
                cloneUntil=now+cloneDuration;seekAt=now;attackAt=now+.40;quarry=pending=null;
                effects?.SetClone(true,head.position,forward);
                Context.Sound?.Invoke("Charge");
            }
            Context.Haptic?.Invoke(.7f,.12f);
        }

        void Hand(Dagger dagger,bool onLeft,JobFrame frame,double now)
        {
            var rig=Context.Rig;
            frame.Hand=onLeft?JobHand.Left:JobHand.Right;
            frame.EquipmentRotation=rig.GripCorrection(onLeft);
            bool drawn=rig.WeaponInHand(onLeft), tracked=frame.HeadTracked && frame.PalmTracked;
            var palm=frame.Palm;float side=onLeft?-1:1;
            var orientation=palm.rotation*frame.EquipmentRotation;
            var grip=palm.position;
            if(!drawn)
            {
                var torso=Context.WornTorso;
                var mount=torso?torso.Frame():null;
                var facing=mount?mount.rotation:frame.Facing;
                // Clear the entire guard and blade. Separate the two planes at the crossing.
                float back=torso?torso.BackDepth:-.21f;
                var local=new Vector3(side*.21f,-.23f,back-(onLeft?.108f:.062f));
                grip=mount?mount.TransformPoint(local):frame.Head.position+facing*local;
                // The rack grip is pitched for the wrist. Lay the model itself flat against the back.
                orientation=facing*Quaternion.FromToRotation(Vector3.up,new Vector3(-side*.68f,-.79f,0))*Quaternion.Inverse(rootRotation);
            }
            if(dagger.art)
            {
                dagger.art.blade.enabled=!drawn || tracked;
                dagger.art.transform.SetPositionAndRotation(grip+orientation*rootOffset,orientation*rootRotation);
            }
            if(!drawn || !tracked || frame.Desktop){dagger.Reset();return;}
            var motion=dagger.shoulder.Sample(frame,onLeft);
            var swing=dagger.swing;
            bool storing=motion==RogueShoulder.Motion.Storage;
            // Keep only the most recent holster pose so the first outgoing sweep has a start.
            if(storing)swing.Reset();
            var phase=swing.Sample(frame,tipInGrip,Mathf.Max(.03f,swingDistance),Mathf.Max(.15f,swingSpeed));
            if(storing)
            {
                dagger.accepted=dagger.awaitingContact=false;return;
            }
            if(phase==RogueSwing.Phase.Idle)return;
            if(phase==RogueSwing.Phase.Start)
            {
                dagger.accepted=false;dagger.hit=false;
                dagger.awaitingContact=now>=dagger.next && motion==RogueShoulder.Motion.ContactOnly;
                if(!dagger.awaitingContact && now>=dagger.next)BeginCut(dagger,now);
            }
            else if(dagger.accepted)dagger.art?.ContinueSwing(swing.To);
            if(dagger.hit || !dagger.accepted && !dagger.awaitingContact)return;
            var target=swing.Contact(Mathf.Clamp(bladeRadius,.015f,.12f),out var point);
            if(target==null)return;
            // Shoulder travel starts an attack only when the moving edge contacts a target.
            if(dagger.awaitingContact)BeginCut(dagger,now);
            using(var action=Context.Combat.Begin(this))
                dagger.hit=Strike(action,target,false,false,onLeft,now,point);
        }
        void BeginCut(Dagger dagger,double now)
        {
            dagger.awaitingContact=false;dagger.accepted=true;dagger.next=now+attackInterval;
            Reveal();dagger.art?.BeginSwing(dagger.swing.From,dagger.swing.To);
        }
        static Vector3 AimPoint(ICombatTarget t)=>t.Location.position+Vector3.up*
            (t is FieldSlime f?f.AimHeight:t is GuardianTarget?1.35f:.68f);
        static bool Alive(ICombatTarget t,int generation)=>t is Component c && c && c.gameObject.activeInHierarchy &&
            t.Generation==generation && t.Health>0 && t.Vulnerable;
        bool Strike(CombatAction action,ICombatTarget target,bool cross,bool echo,bool onLeft,double now,Vector3? contact=null)
        {
            int power=cross?WarriorRun.SkillPower(0):damage;
            if(echo)power=Mathf.RoundToInt(power*clonePower);
            var hit=new HitRequest(action,target,power,cross,echo?DamageOrigin.Shadow:DamageOrigin.Rogue);
            float height=target is FieldSlime foe?foe.AimHeight:target is GuardianTarget?1.35f:.65f;
            var point=target.Location.position+Vector3.up*height;
            if(contact.HasValue)point=contact.Value;
            else if(effects)point=effects.Contact(target.Location,point);
            var result=Context.Combat.Hit(hit);
            if(!result.Applied)return false;
            var art=onLeft?left.art:effects;
            if(!cross && !echo)Context.Rig.Buzz(onLeft,.54f,.065f);
            art?.Impact(point,cross);
            if(echo || result.Killed || hit.Generation!=target.Generation)return true;
            var state=Find(target,hit.Generation);
            if(state==null)
            {
                state=new Exposure{target=target,generation=hit.Generation};
                exposures.Add(state);
            }
            if(!cross)
            {
                if(++state.hits<hitsRequired)return true;
                state.hits=0;
            }
            if(state.poison==null)
                state.poison=(Context.Combat as IPeriodicCombatSink)?.Bind(hit,poisonDamage,now,poisonDuration,poisonInterval);
            else state.poison.AddStack(now,poisonDuration,MaxStacks);
            if(state.poison==null || !effects)return true;
            if(state.aura==null)state.aura=effects.Aura(target.Location);
            effects.ApplyPoison(state.aura,state.poison.Stacks,point);
            effects.Pulse(state.aura);
            return true;
        }
        Exposure Find(ICombatTarget target,int generation)
        {
            foreach(var state in exposures)
                if(ReferenceEquals(state.target,target) && state.generation==generation)return state;
            return null;
        }
        void Reveal()
        {
            if(!hidden)return;
            hidden=false;
            Context?.ConcealmentChanged?.Invoke(false);
            effects?.Shadow(false,hands);left.art?.Shadow(false,null);
        }
        public override void Tick(JobFrame frame)
        {
            double now=Now;
            // Resolve the old stack's final tick and decay before any contact can renew it.
            AdvancePoison(now);
            if(!Context.Rig.WearsDaggers || !Application.isFocused && !UnityEngine.XR.XRSettings.isDeviceActive)return;
            Hand(left,true,frame,now);Hand(right,false,frame,now);
            if(hidden && (!frame.HeadTracked || now>=revealedAt))Reveal();
            if(clone)
            {
                clone=frame.HeadTracked && now<cloneUntil;
                effects?.SetClone(clone,frame.Head.position,frame.Head.rotation*Vector3.forward);
                if(clone && effects && effects.Echo!=null)Hunt(frame,now,effects.Echo);
            }
            foreach(var wave in waves)if(wave.Active)wave.Step(this,Time.deltaTime);
        }
        void Hunt(JobFrame frame,double now,RogueDouble echo)
        {
            Vector3 home=frame.Head.position+frame.Facing*new Vector3(-.85f,0,1.25f);
            home.y=Context.Rig.transform.position.y+.025f;
            if(now>=seekAt)
            {
                seekAt=now+.15;candidates.Clear();Context.CollectEnemies?.Invoke(candidates);
                var previous=quarry;int former=quarryGeneration;
                quarry=null;float best=float.PositiveInfinity;
                foreach(var enemy in candidates)
                {
                    if(!Alive(enemy,enemy.Generation) || (enemy.Location.position-home).sqrMagnitude>100)continue;
                    float distance=(echo.Origin-AimPoint(enemy)).sqrMagnitude;
                    if(distance>=best)continue;
                    best=distance;quarry=enemy;quarryGeneration=enemy.Generation;
                }
                if(!ReferenceEquals(previous,quarry) || former!=quarryGeneration)
                {
                    quarryVolumes.Clear();
                    if(quarry!=null)quarry.Location.GetComponentsInChildren(false,quarryVolumes);
                }
            }
            bool hunting=Alive(quarry,quarryGeneration);
            var aim=hunting?AimPoint(quarry):home+frame.Facing*Vector3.forward;
            var goal=home;
            if(hunting)
            {
                var outward=Vector3.ProjectOnPlane(echo.Foot-quarry.Location.position,Vector3.up).normalized;
                if(outward.sqrMagnitude<.1f)outward=-(frame.Facing*Vector3.forward);
                var surface=QuarrySurface(aim+outward*4.5f);
                goal=surface+outward*.51f;
                goal.y=Context.Rig.Lab?home.y:quarry.Location.position.y+.025f;
                aim=QuarrySurface(echo.Origin);
            }
            echo.Pursue(goal,aim,Time.deltaTime);
            if(pending!=null && now>=impactAt)
            {
                var enemy=pending;pending=null;
                if(ReferenceEquals(enemy,quarry) && Alive(enemy,pendingGeneration) && (aim-echo.Origin).sqrMagnitude<=1.18f*1.18f)
                    using(var action=Context.Combat.Begin(this))Strike(action,enemy,false,true,false,now,aim);
            }
            if(hunting && pending==null && now>=attackAt && (aim-echo.Origin).sqrMagnitude<=1.18f*1.18f)
            {
                pending=quarry;pendingGeneration=quarryGeneration;impactAt=now+.10;attackAt=now+.52;
                echo.BeginStrike(false,aim,frame.Facing);
            }
        }
        Vector3 QuarrySurface(Vector3 from)
        {
            Vector3 point=AimPoint(quarry);float nearest=float.PositiveInfinity;
            foreach(var collider in quarryVolumes)
            {
                if(!collider || !collider.enabled || collider is MeshCollider mesh && !mesh.convex)continue;
                Vector3 surface=collider.ClosestPoint(from);
                float distance=(surface-from).sqrMagnitude;
                if(distance<nearest){nearest=distance;point=surface;}
            }
            return point;
        }
        void AdvancePoison(double now)
        {
            var sink=Context.Combat as IPeriodicCombatSink;
            for(int i=exposures.Count-1;i>=0;i--)
            {
                var state=exposures[i];
                var target=state.target;
                bool alive=target is Component receiver && receiver && receiver.gameObject.activeInHierarchy &&
                    target.Generation==state.generation && target.Health>0;
                var poison=state.poison;
                while(alive && poison!=null)
                {
                    while(poison.Due(now))
                    {
                        var result=sink.Tick(poison,now);
                        // A lethal tick can synchronously cancel all actions and release every aura.
                        if(i>=exposures.Count || exposures[i]!=state)return;
                        if(!result.Applied || result.Killed){alive=false;break;}
                        if(effects && state.aura!=null)effects.Pulse(state.aura);
                    }
                    if(!alive || !poison.Decay(now,poisonDuration))break;
                    if(poison.Stacks==0)
                    {
                        state.poison=null;
                        ReleaseAura(state);
                        break;
                    }
                    if(state.aura!=null)state.aura.stacks=poison.Stacks;
                }
                if(!alive || state.poison==null && state.hits==0)
                {
                    ReleaseAura(state);
                    exposures.RemoveAt(i);
                }
            }
        }
        void ReleaseAura(Exposure state)
        {
            if(state.aura!=null && effects)effects.Release(state.aura);
            state.aura=null;
        }
        void CancelActions()
        {
            Reveal();
            clone=false;left.Reset();right.Reset();quarry=pending=null;candidates.Clear();
            foreach(var wave in waves)wave.Stop();
            left.art?.StopSlash();
        }
        internal void InterruptForFocusLoss()
        {
            CancelActions();
            effects?.StopMotion();
        }
        public override void Cancel()
        {
            CancelActions();
            foreach(var state in exposures)ReleaseAura(state);
            exposures.Clear();
            if(effects)effects.StopSlash();
        }
        public override void Unequip()
        {
            Cancel();if(left.art)left.art.gameObject.SetActive(false);
            if(effects){effects.blade.enabled=true;effects.Waves=null;}
            left.art=right.art=effects=null;
        }
        public override void ResetState(){Unequip();left.next=right.next=0;hands=null;}
    }
}
