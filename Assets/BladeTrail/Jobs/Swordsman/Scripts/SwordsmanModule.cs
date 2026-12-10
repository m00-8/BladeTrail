using UnityEngine;

namespace BladeTrail
{
    public sealed class SwordsmanModule : JobModule,IJobDefense,IJobHudHints
    {
        public override JobId Id => JobId.Swordsman;
        public override bool CombatReady => true;
        public override string Hint => "청록색 점을 순서대로 이으세요";
        public string Controls(bool xr)=>ControlHelp(xr);
        public string AttackPrompt(bool xr)=>TraceHelp(xr);
        public string DefensePrompt(bool xr)=>xr?"붉은 선에 손 맞춰 패링   ·   A와 왼쪽 스틱 대시":"우클릭 패링   ·   C 숙이기   ·   A/D + Space 대시   ·   H 포션";
        public static string TraceHelp(bool xr)=>xr?"적을 보고 검을 휘두르세요  ·  크게 휘두르면 강공격  ·  그립을 쥐고 찌르기/가로/내려치기는 스킬":"왼쪽 클릭으로 궤적을 따라가세요";
        public static string ControlHelp(bool xr)=>xr?"그립 잡기   ·   트리거 충전   ·   어깨 뒤 그립: 방패 (들어 막기 / 내밀어 밀치기 / 트리거+휘둘러 던지기)   ·   왼쪽 허리 체력 / 오른쪽 허리 마력 포션":"클릭 궤적   ·   Shift 충전   ·   H 체력 / U 마력 포션   ·   R 재시작";
        [Min(.3f)] public float reach=3.1f;
        readonly TraceJudge trace=new TraceJudge();
        public int TraceIndex => trace.Index;
        public float Charge {get;private set;}
        public bool Guarding {get;private set;}
        public bool Perfect {get;private set;}
        public float GuardStarted {get;private set;}=-9;
        public float LastStrike {get;private set;}=-9;
        bool auxiliary;
        // Set by the walker each frame in the headset. The stroke is drawn with the point of the sword
        // (already laid onto the seal plane), and a raised shield guards as the sword does.
        [System.NonSerialized] public Vector3? Stroke;
        // In the headset a cut is a swing of the blade: 1 for a swing, 2 for a hard one, taken as it is read.
        [System.NonSerialized] public int Swing;
        [System.NonSerialized] public bool ShieldGuard;
        [System.NonSerialized] public float ShieldSquare;
        // Until then the next cut is a counter, twice as hard. A block with the shield opens it.
        [System.NonSerialized] public float CounterUntil=-9;
        public override void Input(JobButton button,bool pressed){if(button==JobButton.Auxiliary)auxiliary=pressed;}
        public override void Cancel(){trace.Clear();Charge=0;auxiliary=Guarding=Perfect=false;GuardStarted=-9;}
        public void ResetTrace(){trace.Clear();}
        public override void ResetState(){Cancel();LastStrike=-9;}
        public override void Tick(JobFrame frame)
        {
            if(!frame.PalmTracked || !frame.HeadTracked){Cancel();return;}
            var local=Quaternion.Inverse(frame.Facing)*(frame.Palm.position-frame.Head.position);
            bool pose=frame.Desktop ? auxiliary : local.z>.08f && local.z<.92f && Mathf.Abs(local.x)<.27f && Mathf.Abs(local.y+.07f)<.16f;
            if(ShieldGuard)pose=true;
            if(pose && !Guarding)GuardStarted=frame.Time;
            Guarding=pose;
            Perfect=pose && frame.Time-GuardStarted<.28f && (frame.Desktop ||
                Mathf.Abs(Vector3.Dot(frame.Palm.rotation*Vector3.right,frame.Facing*Vector3.right))>=.7f || ShieldGuard && ShieldSquare>=.7f);
            if(frame.ChargeHeld && Charge<1)
            {
                Charge=Mathf.Min(1,Charge+frame.Delta/1.1f);
                if(Charge>=1){Context.Sound?.Invoke("Charge");Context.Haptic?.Invoke(.32f,.08f);}
            }
            var target=Context.Aim?.Invoke(reach);
            if(target==null || !target.Vulnerable || frame.Time-LastStrike<.48f ||
                (frame.Desktop && pose) || ShieldGuard || !Stroke.HasValue && (local.z<.04f || local.z>.97f)){trace.Clear();Swing=0;return;}
            int grade=Stroke.HasValue?Swing:trace.Sample(local.x,local.y+.24f,frame.Time);Swing=0;
            if(frame.Quick)grade=1;
            if(grade==0)return;
            bool charged=Charge>=1 && grade==2;
            var paired=charged?Context.NearbyFragment?.Invoke(target):null;
            var position=target.Location.position+Vector3.up*(target is GuardianTarget?1.35f:.55f);
            int damage=WarriorRun.StrikePower(grade==2,charged);
            bool counter=frame.Time<CounterUntil;
            if(counter){damage*=2;CounterUntil=-9;}
            using(var action=Context.Combat.Begin(this))
            {
                if(!Context.Combat.Hit(new HitRequest(action,target,damage)).Applied)return;
                if(paired!=null)Context.Combat.Hit(new HitRequest(action,paired,damage));
            }
            LastStrike=frame.Time;Charge=0;trace.Clear();
            Context.Effect?.Invoke("Trace",position);
            Context.Haptic?.Invoke(charged?.98f:grade==2?.7f:.32f,charged?.16f:.085f);
            Context.Notify?.Invoke(counter?"반격!  ·  피해 2배":charged?"충전 성공  ·  별빛 파동":grade==2?(Stroke.HasValue?"크게 베기  ·  강공격":"궤적 성공  ·  강공격"):"일반 적중",.72f);
        }
    }
}
