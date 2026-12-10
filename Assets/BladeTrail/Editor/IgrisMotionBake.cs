using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace BladeTrail.Editors
{
    internal static class IgrisMotionBake
    {
        const string Folder="Assets/BladeTrail/Boss/Gatekeeper/";
        const string Source="Assets/Warrior/Art/Generated/Gatekeeper_";
        static AnimationClip SourceClip(string key)=>AssetDatabase.LoadAssetAtPath<AnimationClip>(Source+key+".anim");

        internal static void Bind(GameObject boss,Transform[] bones)
        {
            // Resample the neutral posture on a disposable rig. Never save a sampled pose into the prefab.
            var copy=Object.Instantiate(boss);
            AnimationClip walk;
            try{
                var player=copy.GetComponentInChildren<Animation>(true);
                SourceClip("Idle").SampleAnimation(player.gameObject,0);
                var posed=copy.GetComponentsInChildren<Transform>(true);
                walk=March(player.transform,bones.Take(19).Select(b=>Array.Find(posed,p=>p.name==b.name)).ToArray());
            }finally{Object.DestroyImmediate(copy);}
            string[] actions={"Idle","Overhead","Sweep","Rush","Double"};
            var clips=actions.Select(SourceClip).ToArray();
            clips[1]=Align(clips[1],"Overhead",2.6f,new[]{.569f});
            clips[2]=Align(clips[2],"Sweep",2.6f,new[]{.544f});
            clips[4]=Align(clips[4],"Double",3.65f,new[]{.341f,.575f});
            boss.GetComponentInChildren<TrailMotion>(true).Bind(actions,clips);
            var gait=boss.GetComponent<IgrisMarch>();
            if(!gait)gait=boss.AddComponent<IgrisMarch>();
            gait.Bind(boss.GetComponentInChildren<Animation>(true),walk,bones);
        }

        static AnimationClip Save(string key,AnimationClip clip)
        {
            string path=Folder+key+".anim";
            var asset=AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            clip.name=key;
            if(!asset){AssetDatabase.CreateAsset(clip,path);return clip;}
            EditorUtility.CopySerialized(clip,asset);Object.DestroyImmediate(clip);
            EditorUtility.SetDirty(asset);AssetDatabase.SaveAssetIfDirty(asset);
            return asset;
        }

        // Align the visible contact pose with the existing animation-event or fallback clock.
        // Preserve event times, clip endpoints, interpolated tangents and gameplay timing.
        static AnimationClip Align(AnimationClip source,string key,float duration,float[] contact)
        {
            var copy=Object.Instantiate(source);
            var from=new List<float>{0};var to=new List<float>{0};
            var messages=source.events.Where(e=>e.functionName=="TrailImpact" && e.stringParameter==key)
                                      .OrderBy(e=>e.time).ToArray();
            for(int i=0;i<contact.Length;i++){
                from.Add(contact[i]);
                to.Add(i<messages.Length?messages[i].time/source.length:TrailArt.ImpactAt(key,i)+.065f/duration);
            }
            from.Add(1);to.Add(1);
            var bindings=AnimationUtility.GetCurveBindings(source);
            var curves=new AnimationCurve[bindings.Length];
            for(int j=0;j<bindings.Length;j++){
                var curve=AnimationUtility.GetEditorCurve(source,bindings[j]);
                var keys=curve.keys;
                for(int i=0;i<keys.Length;i++){
                    var k=keys[i];float u=k.time/source.length;
                    int n=0;while(n<from.Count-2 && u>from[n+1])n++;
                    float width=from[n+1]-from[n],f=Mathf.Clamp01((u-from[n])/width);
                    float offset=to[n]-from[n],change=(to[n+1]-from[n+1])-offset;
                    float derivative=1+change*6*f*(1-f)/width;
                    k.time=(u+offset+change*f*f*(3-2*f))*source.length;
                    k.inTangent/=derivative;k.outTangent/=derivative;keys[i]=k;
                }
                curve.keys=keys;curves[j]=curve;
            }
            AnimationUtility.SetEditorCurves(copy,bindings,curves);
            return Save(key,copy);
        }

        static AnimationClip March(Transform root,Transform[] bones)
        {
            var clip=new AnimationClip{legacy=true,frameRate=30,wrapMode=WrapMode.Loop};
            var bindings=new List<EditorCurveBinding>();var curves=new List<AnimationCurve>();
            foreach(var bone in bones){
                string path=AnimationUtility.CalculateTransformPath(bone,root);
                var position=bone.localPosition;var rotation=bone.localRotation;
                var channels=Enumerable.Range(0,7).Select(_=>new AnimationCurve()).ToArray();
                for(int i=0;i<=28;i++){
                    float time=i/28f;float a=time*Mathf.PI*2;
                    float swing=Mathf.Sin(a),weight=Mathf.Cos(a),load=Mathf.Cos(a*2);
                    float side=bone.name.EndsWith(".L")?-1f:1f;
                    var p=position;var delta=Vector3.zero;
                    switch(bone.name){
                        case "Pelvis":p+=bone.parent.InverseTransformVector(new Vector3(.038f*weight,-.147f+.022f*load,0));
                            delta=new Vector3(2.5f,7.2f*swing,-3.1f*weight);break;
                        case "Spine":delta=new Vector3(2,-5*swing,1.3f*weight);break;
                        case "Chest":delta=new Vector3(1.8f,-8*swing,1.8f*weight);break;
                        case "Head":delta=new Vector3(-2.8f,4.2f*swing,-1.1f*weight);break;
                        case "UpperArm.L":case "UpperArm.R":delta=new Vector3(side*15*swing-3,side*2.4f*weight,side*1.4f*load);break;
                        case "Forearm.L":case "Forearm.R":delta=new Vector3(-4.5f+side*4*swing,0,0);break;
                        case "Thigh.L":case "Thigh.R":delta=new Vector3(-side*25*swing,0,0);break;
                        case "Shin.L":case "Shin.R":delta.x=16+12*side*weight;break;
                    }
                    var parent=bone.parent.rotation;
                    var q=Quaternion.Inverse(parent)*Quaternion.Euler(delta)*parent*rotation;
                    for(int c=0;c<3;c++)channels[c].AddKey(time,p[c]);
                    for(int c=0;c<4;c++)channels[c+3].AddKey(time,q[c]);
                }
                for(int c=0;c<7;c++){
                    string property=c<3?"m_LocalPosition.":"m_LocalRotation.";
                    bindings.Add(EditorCurveBinding.FloatCurve(path,typeof(Transform),property+"xyzw"[c<3?c:c-3]));
                    var curve=channels[c];
                    if(curve.keys.All(key=>Mathf.Abs(key.value-curve[0].value)<.0000001f)){
                        curves.Add(new AnimationCurve(new Keyframe(0,curve[0].value)));continue;
                    }
                    for(int i=0;i<curve.length;i++)curve.SmoothTangents(i,0);
                    curves.Add(curve);
                }
            }
            AnimationUtility.SetEditorCurves(clip,bindings.ToArray(),curves.ToArray());
            clip.EnsureQuaternionContinuity();
            return Save("March",clip);
        }
    }
}
