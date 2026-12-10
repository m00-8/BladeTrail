using BladeTrail.Healer;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Zone=BladeTrail.WarriorRun.Zone;

namespace BladeTrail
{
    // 힐러가 본게임에서 쓰는 TrailWalker 쪽 창구 (다른 직업처럼 TrailWalker.<이름>.cs 조각으로 둔다).
    // 힐러는 맨손이라 진열대 장비 없이 직업이 정해진다: HealerInGame이 붙인 뒤 HealerJoin을 부른다.
    public sealed partial class TrailWalker
    {
        HealerController healer;

        // 손에 든 장비가 없어도 진행한다 (TrailWalker.Arrival, HUD)
        internal bool HealerPlaying => healer && healer.Ready && healer.gameObject.activeInHierarchy && game.SelectedJob==JobId.Healer && !game.Finished;
        // 지금 직업이 힐러인가 (판이 끝난 뒤에도 그대로)
        internal bool HealerSelected => game.SelectedJob==JobId.Healer;

        // 캠프에서 빈손일 때만 진열대 펜던트를 집을 수 있다
        // 이미 다른 직업을 골랐으면 펜던트를 집을 수 없다 (겸직 방지)
        internal bool HealerCanPick => vr && rig && !rig.Held && !game.Chosen && !game.Finished && RigDriver.InCamp(Feet);
        internal Transform HealerHead => head;
        // 팀 장갑(손 모델). 창·펜던트 쥐는 자세를 보이는 손에 맞추는 데 쓴다
        internal Transform HealerGlove(bool right)
        {
            var glove=right?handR:handL;
            return glove && glove.activeInHierarchy?glove.transform:null;
        }
        internal void HealerPrompt() { Note("그립을 쥐면 힐러가 됩니다",.4f); }

        // 진열대에서 장비 자리(슬롯)들 사이 제일 넓은 빈틈 한가운데. 다른 장비처럼 진열대에 걸린 높이·깊이로 놓는다 (12/10 "공중에 떠 있다").
        // 진열대를 못 찾으면 false
        internal bool HealerRackSpot(out Vector3 at)
        {
            at=default;
            if(!jobs || jobs.equipment==null)return false;
            Transform rack=null;
            var xs=new System.Collections.Generic.List<float>();
            float y=float.MinValue,z=float.MinValue;
            foreach(var item in jobs.equipment)
            {
                if(!item || !item.transform.parent || !item.transform.parent.parent)continue;
                var r=item.transform.parent.parent;
                if(!rack)rack=r;
                if(r!=rack)continue;
                Vector3 l=item.transform.parent.localPosition;
                xs.Add(l.x);y=Mathf.Max(y,l.y);z=Mathf.Max(z,l.z);
            }
            if(!rack || xs.Count==0)return false;
            xs.Sort();
            float x=xs[xs.Count-1]+.6f,gap=0;
            for(int i=1;i<xs.Count;i++)
                if(xs[i]-xs[i-1]>gap){gap=xs[i]-xs[i-1];x=(xs[i]+xs[i-1])*.5f;}
            at=rack.TransformPoint(new Vector3(x,y,z));
            return true;
        }

        // 팀 VR 리그가 섰고 양손 Interactor가 있는가
        internal bool HealerRigReady(out XROrigin origin)
        {
            origin=null;
            if(!vr || !(rig is TrailXR))return false;
            origin=FindAnyObjectByType<XROrigin>();
            if(!origin)return false;
            bool left=false,right=false;
            foreach(var hand in origin.GetComponentsInChildren<XRDirectInteractor>(true))
            {
                left|=hand.handedness==InteractorHandedness.Left;
                right|=hand.handedness==InteractorHandedness.Right;
            }
            return left && right;
        }

        internal void HealerJoin(HealerController controller)
        {
            healer=controller;
            // 팀 손(TrailXR)은 포션·장비가 있는 물리 레이어만 만진다. 펜던트·빛 구슬·창이 있는 레이어도 잡히게 넓힌다
            int layers=1<<healer.cfg.orbLayer;
            if(healer.Pendant)layers|=1<<healer.Pendant.gameObject.layer;
            if(healer.Origin)
                foreach(var hand in healer.Origin.GetComponentsInChildren<XRDirectInteractor>(true))hand.physicsLayerMask|=layers;
            game.Select(JobId.Healer);
            fx.Sound("Select");
            Note("힐러 선택 완료",1);
        }

        // (메뉴로 힐러를 골랐을 때) 재시작으로 직업이 비면 다시 힐러로 둔다. 진열대에서 다른 장비를 잡으면 그 직업이 된다
        internal void HealerKeep()
        {
            if(healer && healer.Ready && !game.Finished && !game.Chosen && !rig.Held)game.Select(JobId.Healer);
        }

        // 이 콜라이더의 팀 적 (슬라임·골렘·서큐버스 = FieldSlime, 수문장 = GuardianTarget)
        internal static Component HealerFoe(Collider c)
        {
            if(!c)return null;
            var slime=c.GetComponentInParent<FieldSlime>();
            if(slime)return slime;
            return c.GetComponentInParent<GuardianTarget>();
        }

        internal bool HealerFoeAlive(Collider c)
        {
            if(!c || !c.enabled || !c.gameObject.activeInHierarchy)return false;
            var foe=HealerFoe(c);
            if(foe is FieldSlime slime)return slime.Alive;
            return foe is GuardianTarget knight && knight.Vulnerable;
        }

        // 피해는 팀 스킬과 같은 길로 넣는다: 강화 배율, 피해 숫자, 수문장 갑옷(빈틈이 아니면 3분의 1)
        internal bool HealerHit(Collider c,float amount)
        {
            if(!HealerPlaying)return false;
            int power=Mathf.Max(1,Mathf.RoundToInt(amount));
            var foe=HealerFoe(c);
            if(foe is FieldSlime slime)return SkillHitSlime(slime,power);
            if(foe is GuardianTarget knight && knight.Vulnerable)return knight.IsGuard?HitWatchman(knight,game.Forged(power))>0:SkillHitGuardian(power)>0;
            return false;
        }

        internal void HealerMend(float amount)
        {
            if(HealerPlaying)game.Mend(Mathf.RoundToInt(amount));
        }

        // 슬라임·골렘 공격이 닿는 순간: 빛 방패가 막거나 궁이 무효로 하면 피해가 없다
        bool HealerBlocks(FieldSlime attacker)
        {
            if(!HealerPlaying || !attacker)return false;
            var result=healer.ResolveAttack(new HealerAttack
            {
                parryable=true,
                source=attacker.transform,
                sourcePosition=attacker.transform.position,
                hitTime=Time.time,
            });
            return result!=HealerDefenseResult.None;
        }
    }
}
