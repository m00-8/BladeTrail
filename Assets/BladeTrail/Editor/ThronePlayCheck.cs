using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using Object=UnityEngine.Object;

namespace BladeTrail.Editors
{
    // Invoked explicitly through unityMCP in a running MountainPass. All setup is play-mode only.
    public static class ThronePlayCheck
    {
        const string LogDir="Verification/Igris", Frames="Temp/IgrisFrames";
        const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
        static TrailWalker walker;
        static RigDriver rig;
        static WarriorRun run;
        static JobHost host;
        static ThroneEncounter fight;
        static RogueModule rogue;
        static Camera cam;
        static RenderTexture rt;
        static Texture2D pixels;
        static FileStream pcm;
        static StreamWriter telemetry;
        static float minSpacing,gripError;
        static int doubleAttacks,maxMarks;
        static long closeMemory;
        static readonly FrameTiming[] timings=new FrameTiming[1];
        static readonly List<float> cpuTimes=new List<float>(),gpuTimes=new List<float>();
        static NativeArray<float> samples;
        static int frame,lastFrame,segmentFrame,phase,oldFps,mode,serial;
        static float began,lastAttack,lastCast,segmentClock,oldCapture;
        static readonly HashSet<string> seen=new HashSet<string>();
        static readonly List<string> log=new List<string>();
        static string segment,previous;
        static bool audio,active,poisonSeen,cloaked,echoSeen;
        static int mainHits,echoHits,guardShots,kingsHit;
        static float lastSkillTime,slowest;
        static int perfSamples;
        static double sumFrames;
        static long baselineMemory;
        static T Field<T>(object obj,string key)=>(T)obj.GetType().GetField(key,Hidden).GetValue(obj);
        static string F(float x)=>x.ToString("F2",CultureInfo.InvariantCulture);
        static void Record(string s){log.Add(F(Time.time-began)+" s  "+s);File.WriteAllLines(LogDir+"/play-check-"+mode+".txt",log);}
        static void Check(bool outcome,string message){Record((outcome?"PASS ":"FAIL ")+message);}
        public static string Status()=>active?mode+" "+segment+" "+F(Time.time-began)+"s "+fight.Stage+" HP "+run.Hp+" guards "+fight.Guards[0].Health+"/"+fight.Guards[1].Health+" king "+fight.King.Health:"idle";
        public static string Start(int scenario)
        {
            if(!Application.isPlaying || active)throw new InvalidOperationException("Start a fresh MountainPass Play session.");
            walker=Object.FindAnyObjectByType<TrailWalker>();if(!walker||walker.gameObject.scene.name!="MountainPass")throw new InvalidOperationException("MountainPass required");
            run=Field<WarriorRun>(walker,"game");if(run.Area!=WarriorRun.Zone.Camp)throw new InvalidOperationException("Start in camp");
            rig=Field<RigDriver>(walker,"rig");host=walker.GetComponent<JobHost>();fight=Object.FindAnyObjectByType<ThroneEncounter>();
            mode=scenario;active=true;Time.timeScale=1;frame=serial=segmentFrame=phase=mainHits=echoHits=guardShots=kingsHit=perfSamples=0;
            slowest=0;sumFrames=0;minSpacing=100;gripError=0;doubleAttacks=maxMarks=0;cpuTimes.Clear();gpuTimes.Clear();cloaked=echoSeen=poisonSeen=false;segment=previous="";lastFrame=-1;seen.Clear();log.Clear();
            began=Time.time;lastCast=lastAttack=lastSkillTime=-20;segmentClock=0;oldFps=Application.targetFrameRate;oldCapture=Time.captureDeltaTime;
            Directory.CreateDirectory(LogDir);Directory.CreateDirectory(Frames);
            walker.field.repeatTest=false;
            var item=host.equipment.First(i=>i&&i.job==JobId.Rogue);
            typeof(RigDriver).GetMethod("TryEquip",Hidden).Invoke(rig,new object[]{item,rig,false});rogue=(RogueModule)host.Active;
            Check(rogue&&rig.WeaponInHand(true)&&rig.WeaponInHand(false),"both rogue daggers equipped at camp");
            var callback=typeof(CombatResolver).GetField("DamageApplied",Hidden);
            var listener=(Action<ICombatTarget,CombatResult>)callback.GetValue(host.Combat);
            callback.SetValue(host.Combat,listener+(Action<ICombatTarget,CombatResult>)((t,h)=>{
                if(h.Origin==DamageOrigin.Shadow)echoHits++;else mainHits++;
                if(t==fight.King)kingsHit++;else if(t is GuardianTarget)guardShots++;
            }));
            run.Travel(0);run.SetFieldStage(WarriorRun.Zone.Road);run.Travel(1);run.OpenDoor(2.41f);
            rig.Place(ThroneEncounter.Hall(0,0,96),180);
            if(scenario==1){
                typeof(WarriorRun).GetProperty("Immortal",Hidden).SetValue(run,true);
                cam=new GameObject("Verification camera").AddComponent<Camera>();cam.enabled=false;
                cam.CopyFrom(walker.GetComponentInChildren<Camera>());cam.enabled=false;cam.stereoTargetEye=StereoTargetEyeMask.None;
                rt=new RenderTexture(854,480,24,RenderTextureFormat.ARGB32);rt.Create();cam.targetTexture=rt;cam.aspect=854f/480;cam.fieldOfView=58;cam.cullingMask&=~(1<<5);
                foreach(var canvas in walker.GetComponentsInChildren<Canvas>(true)){
                    foreach(var node in canvas.GetComponentsInChildren<RectTransform>(true))node.gameObject.layer=5;
                }
                pixels=new Texture2D(854,480,TextureFormat.RGB24,false);
                Time.captureDeltaTime=1f/24;audio=AudioRenderer.Start();
            }
            baselineMemory=Profiler.GetTotalAllocatedMemoryLong();Application.targetFrameRate=120;
            Record("Unity "+Application.unityVersion+"; GPU "+SystemInfo.graphicsDeviceName+"; device "+SystemInfo.deviceType+"; scene "+walker.gameObject.scene.name+"; audio rate "+AudioSettings.outputSampleRate);
            Record("Field objectives advanced for court fixture. Scenario 1 uses player immortality for complete choreography coverage.");
            EditorApplication.update+=Tick;return Status();
        }
        static void Tick()
        {
            if(!active)return;
            if(!Application.isPlaying || !walker){Stop();return;}
            if(Time.frameCount==lastFrame)return;lastFrame=Time.frameCount;
            try{UpdateCheck();}catch(Exception e){Record("FAIL "+e);Stop();}
        }
        static void UpdateCheck()
        {
            frame++;var act=fight.Stage;float age=Time.time-began;
            if(age>330){Record("FAIL scenario timeout");Stop();return;}
            if(act==ThroneEncounter.Act.Watch)return;
            if(!seen.Contains("ward")){
                seen.Add("ward");
                if(mode==1)typeof(WarriorRun).GetProperty("Immortal",Hidden).SetValue(run,true);
                if(act==ThroneEncounter.Act.Guards){
                    using(var action=host.Combat.Begin(rogue)){
                        var attempt=new HitRequest(action,fight.King,80,true,DamageOrigin.Rogue);
                        bool hit=host.Combat.Hit(attempt).Applied;var dot=host.Combat.Bind(attempt,4,Time.time,5,1);
                        Check(!hit&&dot==null&&!fight.King.TakeDamage(80)&&run.Blast(80)==0&&run.Sunder(80)==0,"seated king rejects direct, skill, sunder and poison binding");
                    }
                }
            }
            if(mode!=1){ShortScenario(act,age);return;}
            maxMarks=Math.Max(maxMarks,fight.GetComponent<CourtSigils>().ActiveCount);
            if(run.Finished && run.Area!=WarriorRun.Zone.Won){Record("FAIL unexpected loss in capture");Stop();return;}
            string clip=act==ThroneEncounter.Act.Guards?"Guards":act==ThroneEncounter.Act.Seal||act==ThroneEncounter.Act.Descent?"Awakening":act==ThroneEncounter.Act.Duel?"Phase"+fight.Phase:"Victory";
            if(segment!=clip){ChangeSegment(clip);Record("ACT "+clip+" HP "+fight.King.Health+" hazard slots "+fight.GetComponent<CourtSigils>().Capacity);}
            if(act==ThroneEncounter.Act.Guards){
                if(fight.Guards.All(g=>g.Health>0)){
                    minSpacing=Mathf.Min(minSpacing,Vector3.Distance(fight.Guards[0].transform.position,fight.Guards[1].transform.position));
                }
                for(int i=0;i<2;i++){int a=fight.Guards[i].GetComponent<CourtKnight>().Motion;if(a>=2&&a<=5&&seen.Add(i+"-"+a))Record("Guard "+i+" "+CourtCompany.Actions[a]);}
                if(age>2 && !cloaked){rig.SkillRequest=1;cloaked=true;}
                if(run.Concealed&&seen.Add("stealth")){lastSkillTime=Time.time;Check(true,"stealth entered");}
                if(run.Concealed&&Time.time-lastSkillTime>1.1f&&seen.Add("stealth attack"))
                {
                    Button();
                    Check(run.Concealed,"dagger attack kept stealth active");
                }
                if(!run.Concealed&&seen.Contains("stealth")&&seen.Add("reveal"))
                    Check(Time.time-lastSkillTime+Time.deltaTime>=rogue.stealthDuration,"stealth lasted its full duration");
                if(age>6 && !echoSeen){rig.SkillRequest=2;echoSeen=true;}
                bool fourEach=Enumerable.Range(0,2).All(i=>Enumerable.Range(2,4).All(a=>seen.Contains(i+"-"+a)));
                if(fourEach || age>48){
                    var g=fight.Guards.FirstOrDefault(x=>x.Health>0);if(g)FightTarget(g);
                }
                if(fight.Guards[0].Health==0 && seen.Add("first"))Check(fight.Guards[1].Health>0 && fight.GetComponentInChildren<CourtKnight>().Glow>.5f && !fight.King.Vulnerable,"west guard dead; east independent; seated visor awakened");
            }else if(act==ThroneEncounter.Act.Duel){
                var knight=fight.King.GetComponent<CourtKnight>();var hand=knight.Grip;var blade=knight.Weapon;
                gripError=Mathf.Max(gripError,Vector3.Distance(hand.position,blade.TransformPoint(new Vector3(0,0,.74f))));
                if(phase!=fight.Phase){phase=fight.Phase;Check(run.IgrisAwake && fight.King.Vulnerable,"phase "+phase+" active at "+fight.King.Health); }
                if(fight.Casting && seen.Add("rite"+fight.Pattern))Record("CAST "+fight.Pattern+" phase "+phase);
                bool covered=phase==1?seen.Contains("riteDominion"):phase==2?seen.Contains("riteTransfer"):seen.Contains("riteOath")&&Time.time-segmentClock>10;
                if(covered)FightTarget(fight.King);
                if(Time.time-lastCast>24){rig.SkillRequest=2;lastCast=Time.time;}
            }
            if((act==ThroneEncounter.Act.Guards || act==ThroneEncounter.Act.Duel) && !poisonSeen){
                var exposure=Field<System.Collections.IList>(rogue,"exposures");
                foreach(var e in exposure)if(Field<PeriodicDamage>(e,"poison")!=null){poisonSeen=true;Check(true,"rogue poison bound to a living court target");break;}
            }
            Capture(clip);
            if(act==ThroneEncounter.Act.Cleared && Time.time-segmentClock>4.1f){
                Check(run.Result!=null&&run.Result.Passed,"victory handed to trial result");
                Check(Enumerable.Range(0,2).All(i=>Enumerable.Range(2,4).All(a=>seen.Contains(i+"-"+a))),"both guards performed all four legacy attacks");
                Check(Enum.GetValues(typeof(ThroneEncounter.Rite)).Cast<ThroneEncounter.Rite>().All(x=>seen.Contains("rite"+x)),"all eight rites observed");
                Check(mainHits>0 && echoHits>0 && guardShots>0 && kingsHit>0,"rogue direct/periodic "+mainHits+", shadow "+echoHits+", guard events "+guardShots+", boss events "+kingsHit);
                Check(minSpacing>1.12f,"minimum guard separation "+F(minSpacing)+" m");
                Check(gripError<.012f,"maximum hand-to-hilt separation "+F(gripError*1000)+" mm");
                Check(maxMarks<fight.GetComponent<CourtSigils>().Capacity,"peak active attack marks "+maxMarks+" of "+fight.GetComponent<CourtSigils>().Capacity);
                var fx=fight.GetComponent<RoyalEffects>();Check(fx.Peak>0 && fx.Dropped==0,"royal spell mesh pool peak "+fx.Peak+"/48; skipped "+fx.Dropped);
                Record("Editor allocated baseline/end MiB "+baselineMemory/1048576+"/"+Profiler.GetTotalAllocatedMemoryLong()/1048576+" (includes capture)");
                Stop();
            }
        }
        static void ShortScenario(ThroneEncounter.Act act,float age)
        {
            if(mode==2 && act==ThroneEncounter.Act.Guards && serial==0){
                serial++;fight.Guards[1].TakeDamage(350);Check(fight.Guards[0].Health==350 && fight.Stage==ThroneEncounter.Act.Guards && !fight.King.Vulnerable,"east-first death independent");
                fight.Guards[0].TakeDamage(350);Check(!fight.Guards[0].TakeDamage(350) && !fight.Guards[1].TakeDamage(350) && fight.Stage==ThroneEncounter.Act.Seal,"same-frame deaths enter sealing exactly once; duplicate lethal hits rejected");
                Check(!ValleyWalk.Walkable(0,HuntMap.HallTurn-84) && !ValleyWalk.Walkable(0,HuntMap.HallTurn-112),"closed door and throne plinth block walking");
                Check(ValleyWalk.Walkable(0,HuntMap.HallTurn-96),"central aisle remains open");
            }
            if(mode==2 && act==ThroneEncounter.Act.Duel){
                if(serial==1){serial++;Check(fight.King.Health==3600&&fight.Phase==1,"single awakening after simultaneous deaths");var sample=ThroneEncounter.Floor(fight.KingPosition+Vector3.forward*2);rig.Place(sample,180);}
                if(run.Hp<100 && seen.Add("hurt"))Check(true,"telegraphed attacks damage player");
                if(run.Result!=null){Check(!run.Result.Passed,"death connected to results");Record("Death after "+F(age)+" s");Stop();}
            }
            if(mode==4){JudgementCheck(act);return;}
            if(mode==5){SampleBoss(act);return;}
            if(mode==3 && act==ThroneEncounter.Act.Guards){
                var dt=Time.unscaledDeltaTime*1000;
                FrameTimingManager.CaptureFrameTimings();
                if(age>1 && FrameTimingManager.GetLatestTimings(1,timings)>0){
                    if(timings[0].gpuFrameTime>0)gpuTimes.Add((float)timings[0].gpuFrameTime);
                    if(timings[0].cpuFrameTime>0)cpuTimes.Add((float)timings[0].cpuFrameTime);
                }
                if(age>1){slowest=Mathf.Max(slowest,dt);sumFrames+=dt;perfSamples++;}
                if(age>9){
                    cpuTimes.Sort();gpuTimes.Sort();
                    Record("FrameTiming CPU/GPU median ms "+(cpuTimes.Count==0?"unavailable":F(cpuTimes[cpuTimes.Count/2]))+"/"+(gpuTimes.Count==0?"unavailable":F(gpuTimes[gpuTimes.Count/2])));
                    Record("Interactive editor wall frame time mean/max ms "+F((float)(sumFrames/Math.Max(1,perfSamples)))+"/"+F(slowest)+" samples "+perfSamples);
                    Record("Editor allocated baseline/end MiB "+baselineMemory/1048576+"/"+Profiler.GetTotalAllocatedMemoryLong()/1048576+"; render batches "+UnityStats.batches+"; triangles "+UnityStats.triangles);
                    Check(fight.Guards.All(g=>g.Health==350)&&!fight.King.Vulnerable,"both guards and immunity restored after restart");Stop();
                }
            }
        }
        static void SampleBoss(ThroneEncounter.Act act){
            if(act==ThroneEncounter.Act.Guards && serial==0){serial++;typeof(WarriorRun).GetProperty("Immortal",Hidden).SetValue(run,true);fight.Guards[0].TakeDamage(350);fight.Guards[1].TakeDamage(350);return;}
            if(act!=ThroneEncounter.Act.Duel)return;
            if(phase!=fight.Phase){
                phase=fight.Phase;segmentClock=Time.time;cpuTimes.Clear();gpuTimes.Clear();sumFrames=0;perfSamples=0;slowest=0;
                closeMemory=Profiler.GetTotalAllocatedMemoryLong();
            }
            float age=Time.time-segmentClock;if(age<.5f)return;
            FrameTimingManager.CaptureFrameTimings();
            if(FrameTimingManager.GetLatestTimings(1,timings)>0){
                if(timings[0].cpuFrameTime>0)cpuTimes.Add((float)timings[0].cpuFrameTime);
                if(timings[0].gpuFrameTime>0)gpuTimes.Add((float)timings[0].gpuFrameTime);
            }
            float dt=Time.unscaledDeltaTime*1000;sumFrames+=dt;slowest=Mathf.Max(slowest,dt);perfSamples++;
            if(age<8 || serial!=phase)return;
            cpuTimes.Sort();gpuTimes.Sort();var fx=fight.GetComponent<RoyalEffects>();
            Record("Phase "+phase+" editor frames "+perfSamples+" mean/max ms "+F((float)sumFrames/perfSamples)+"/"+F(slowest)+
                "; CPU/GPU median ms "+(cpuTimes.Count==0?"unavailable":F(cpuTimes[cpuTimes.Count/2]))+"/"+(gpuTimes.Count==0?"unavailable":F(gpuTimes[gpuTimes.Count/2]))+
                "; allocated MiB "+closeMemory/1048576+"/"+Profiler.GetTotalAllocatedMemoryLong()/1048576+"; spell peak "+fx.Peak+"; dropped "+fx.Dropped);
            if(phase==3){Check(fx.Dropped==0,"no royal effect pool exhaustion");Stop();return;}
            serial++;fight.King.TakeDamage(phase==1?1080:1260);
        }
        static void JudgementCheck(ThroneEncounter.Act act){
            if(act==ThroneEncounter.Act.Guards && serial==0){fight.Guards[0].TakeDamage(350);fight.Guards[1].TakeDamage(350);serial++;return;}
            if(act!=ThroneEncounter.Act.Duel)return;
            if(serial==1){fight.King.TakeDamage(1080);serial++;return;}
            if(serial==2 && fight.Phase==2){Check(fight.King.Health==2520,"exact 70 percent enters phase 2");fight.King.TakeDamage(1260);serial++;return;}
            if(serial==3 && fight.Phase==3){Check(fight.King.Health==1260,"exact 35 percent enters phase 3");serial++;}
            if(serial==4 && fight.Casting && fight.Pattern==ThroneEncounter.Rite.Judgement){
                rig.Place(fight.Sanctuary,180);Check(ValleyWalk.Walkable(fight.Sanctuary.x,fight.Sanctuary.z),"judgement refuge reachable");serial++;return;
            }
            if(serial==5 && !fight.Casting){
                Check(run.Hp==100,"actual judgement resolved inside refuge with zero damage");
                var g=new GameObject("Court geometry probe");var h=g.AddComponent<CourtSigils>();h.Build();int hits=0;h.Hit=(n,owner,shape)=>hits+=n;
                var centre=ThroneEncounter.Hall(0,0,95);var outside=centre+Vector3.right*3;
                h.Cast(CourtShape.Sanctuary,centre,Vector3.forward,2.35f,0,0,1,.65f,48,10);
                h.Advance(.9f,outside,false);Check(hits==0,"no damage before warning expires");
                h.Advance(.15f,outside,false);h.Advance(.1f,outside,false);Check(hits==48,"outside refuge takes exactly one hit");
                h.Clear();h.Cast(CourtShape.Lane,centre,Vector3.forward,1,5,0,.8f,.3f,20,1);
                h.Advance(.84f,centre+Vector3.forward*2+Vector3.right*1.4f,false);Check(hits==48,"sidestep clears rush lane");
                h.Advance(.04f,centre+Vector3.forward*2,true);Check(hits==48,"dash immunity suppresses contact");
                h.Advance(.04f,centre+Vector3.forward*2,false);Check(hits==68,"active lane and contact agree");
                h.Clear();Check(h.ActiveCount==0,"pooled marks cleared");Object.Destroy(g);Stop();
            }
        }
        static void FightTarget(GuardianTarget g){
            var p=g.transform.position+Vector3.forward*1.72f;p.y=0;rig.Place(p,180);
            if(Time.time-lastAttack>.205f){Button();lastAttack=Time.time;}
        }
        static void Button(){host.Button(JobButton.Activate,true);host.Button(JobButton.Activate,false);}
        static void ChangeSegment(string s){
            if(!string.IsNullOrEmpty(segment))Record("Frames "+segment+" "+segmentFrame);
            telemetry?.Dispose();pcm?.Dispose();pcm=null;segment=s;segmentFrame=0;segmentClock=Time.time;
            Directory.CreateDirectory(Frames+"/"+s);
            if(audio)pcm=File.Create(Frames+"/"+s+"/audio.f32");
            telemetry=new StreamWriter(Frames+"/"+s+"/frames.tsv",false,System.Text.Encoding.UTF8);
        }
        static void Capture(string clip){
            if(audio && pcm!=null){
                int count=AudioRenderer.GetSampleCountForCaptureFrame()*2;
                if(count>0){
                    if(!samples.IsCreated||samples.Length!=count){if(samples.IsCreated)samples.Dispose();samples=new NativeArray<float>(count,Allocator.Persistent);}
                    if(AudioRenderer.Render(samples)){var data=samples.ToArray();var bytes=new byte[data.Length*4];Buffer.BlockCopy(data,0,bytes,0,bytes.Length);pcm.Write(bytes,0,bytes.Length);}
                }
            }
            if(frame%2!=0)return;
            var king=fight.KingPosition;var target=king+Vector3.up*1.52f;
            Vector3 pos;
            if(clip=="Awakening" || clip=="Victory"){pos=king+new Vector3(1.85f,1.85f,4.65f);target=king+Vector3.up*1.55f;}
            else if(clip=="Guards"){
                var live=fight.Guards.Where(g=>g.Health>0).ToArray();
                target=live.Length==0?king:live.Aggregate(Vector3.zero,(p,g)=>p+g.transform.position)/live.Length;
                target+=Vector3.up*1.1f;pos=target+new Vector3(-3.6f,1.8f,6.75f);
            }else{
                target=(king+rig.transform.position)*.5f+Vector3.up*1.25f;
                pos=target+new Vector3(3.05f,1.70f,5.25f);
                if(fight.Casting && fight.Pattern==ThroneEncounter.Rite.Judgement){target=ThroneEncounter.Hall(0,2.2f,99);pos=target+new Vector3(5.1f,4.2f,9.4f);}
            }
            cam.transform.SetPositionAndRotation(pos,Quaternion.LookRotation(target-pos));cam.Render();
            var old=RenderTexture.active;RenderTexture.active=rt;pixels.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0,false);pixels.Apply(false);RenderTexture.active=old;
            telemetry.WriteLine(segmentFrame+"\t"+fight.Stage+"\t"+fight.Phase+"\t"+fight.King.Health+"\t"+fight.Guards[0].Health+"\t"+fight.Guards[1].Health+"\t"+fight.Prompt);
            File.WriteAllBytes(Frames+"/"+clip+"/"+(segmentFrame++).ToString("D5")+".jpg",pixels.EncodeToJPG(86));
        }
        public static void Stop(){
            if(!active)return;if(!string.IsNullOrEmpty(segment))Record("Frames "+segment+" "+segmentFrame);active=false;telemetry?.Dispose();telemetry=null;EditorApplication.update-=Tick;pcm?.Dispose();pcm=null;
            if(samples.IsCreated)samples.Dispose();if(audio){AudioRenderer.Stop();audio=false;}
            Time.captureDeltaTime=oldCapture;Application.targetFrameRate=oldFps;
            if(cam)Object.DestroyImmediate(cam.gameObject);if(pixels)Object.DestroyImmediate(pixels);if(rt){rt.Release();Object.DestroyImmediate(rt);}
        }
    }
}

