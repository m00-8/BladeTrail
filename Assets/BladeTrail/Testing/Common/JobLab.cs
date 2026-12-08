#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace BladeTrail
{
    [DefaultExecutionOrder(90)]
    public sealed class JobLab : MonoBehaviour
    {
        public JobHost host;
        public Camera eye;
        public Transform left,right,belt;
        public GameObject flask;
        public LabTarget target;
        RigDriver rig;
        TrailDesktop pc;
        WarriorRun run;
        Text display;
        bool details=true;
        string feedback="";
        float nextDisplay;
        void Start()
        {
            bool xr=XRSettings.isDeviceActive || XRGeneralSettings.Instance?.Manager?.activeLoader!=null ||
                (Application.platform==RuntimePlatform.Android && XRSettings.enabled);
            rig=xr?(RigDriver)gameObject.AddComponent<TrailXR>():gameObject.AddComponent<TrailDesktop>();
            pc=rig as TrailDesktop;
            rig.Lab=true;
            rig.OnRestart=ResetLab;
            InitializeSession();
            JobEquipment first=null;
            foreach(var item in host.equipment)if(item){first=item;break;}
            rig.Setup(eye,left,right,first?first.gameObject:null,flask,belt,System.Array.Empty<Transform>());
            BuildDisplay();
        }
        void InitializeSession()
        {
            run=new WarriorRun();target.Restore();
            host.Initialize(run,rig,new JobContext {
                Mode=()=>JobMode.Lab,
                Aim=reach=>{
                    var delta=target.transform.position-eye.transform.position;
                    return delta.sqrMagnitude<=reach*reach && Vector3.Dot(eye.transform.forward,delta.normalized)>.35f?target:null;
                },
                Notify=(s,t)=>feedback=s,
                Haptic=(gain,time)=>rig.Buzz(rig.LeftHeld,gain,time)
            },()=>true,t=>ReferenceEquals(t,target));
            host.Equipped+=OnEquip;host.Released+=OnRelease;
        }
        void OnEquip(JobEquipment item,bool first){feedback=item.displayName+(first?" 선택":" 재장착");}
        void OnRelease(JobEquipment item){item.ReturnToSlot();feedback=item.displayName+" 해제";}
        void EndSession()
        {
            host.Equipped-=OnEquip;host.Released-=OnRelease;host.Shutdown();
        }
        void ResetLab()
        {
            rig.ReturnRelic();rig.CancelInput();rig.ReturnPotion();EndSession();
            foreach(var item in host.equipment)if(item)item.ReturnToSlot();
            InitializeSession();feedback="연습 초기화";nextDisplay=0;
        }
        void OnDestroy(){if(host && rig)EndSession();}
        void BuildDisplay()
        {
            var surface=new GameObject("연습 상태",typeof(RectTransform),typeof(Canvas));
            var rect=(RectTransform)surface.transform;rect.SetParent(eye.transform,false);
            rect.sizeDelta=new Vector2(720,140);rect.localPosition=new Vector3(0,.44f,1.48f);
            rect.localScale=Vector3.one*.00165f;
            var canvas=surface.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=eye;
            var label=new GameObject("입력과 표적",typeof(RectTransform),typeof(Text));
            label.transform.SetParent(rect,false);display=label.GetComponent<Text>();
            display.rectTransform.sizeDelta=rect.sizeDelta;display.alignment=TextAnchor.MiddleCenter;
            display.font=Resources.Load<Font>("TrailHud/TrailHangul")??Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            display.fontSize=24;display.color=Color.white;
        }
        void Update()
        {
            if(!rig)return;
            if(pc)pc.Read(true,false,false);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(pc && Keyboard.current!=null && Keyboard.current.f2Key.wasPressedThisFrame)details=!details;
#endif
            foreach(var item in host.equipment)if(item)item.Rest(eye,host.Selected==item.job,rig.HeldItem==item,rig.HoverItem==item);
            host.Tick(JobFrame.Sample(rig,eye.transform,left,right));
            if(Time.unscaledTime<nextDisplay)return;
            nextDisplay=Time.unscaledTime+.1f;
            var preview=host.Active as InputPreviewModule;
            string hint=rig.HoverItem?"선택 · "+rig.HoverItem.displayName:host.Active?host.Active.Hint:"장비를 바라보고 잡으세요";
            if(host.Active is RogueModule rogue)hint=rogue.Controls(!pc);
            display.text=host.Selected.Label()+"   |   표적 "+target.Health+" / "+target.maximum+"\n"+hint+
                (details?"\n"+feedback+"   |   장착 "+rig.GripGeneration+(preview?"   |   입력 "+preview.InputCount:""):"");
        }
    }
}
#endif
