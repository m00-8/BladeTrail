using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    [DisallowMultipleComponent]
    public sealed class RogueEffects : MonoBehaviour
    {
        public Transform model,tip;
        public Material shadowLight,venomLight;
        public AudioClip slash,hit,conceal,reveal;
        public Renderer blade;
        AudioSource speaker;
        TrailRenderer trail;
        Quaternion rest;
        Vector3 origin;
        float swung=-10, hitUntil;
        LineRenderer glint;
        readonly Stack<Transform> free=new Stack<Transform>(8);
        readonly List<Transform> rings=new List<Transform>(8);
        readonly List<float> flashes=new List<float>(8);
        readonly Dictionary<Renderer,MaterialPropertyBlock> original=new Dictionary<Renderer,MaterialPropertyBlock>();
        MaterialPropertyBlock tint;
        static readonly int ColorId=Shader.PropertyToID("_Color"), GlowId=Shader.PropertyToID("_EmissionColor");

        void Awake()
        {
            tint=new MaterialPropertyBlock();
            rest=model.localRotation; origin=model.localPosition;
            speaker=gameObject.AddComponent<AudioSource>(); speaker.playOnAwake=false;
            trail=tip.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial=shadowLight; trail.time=.095f; trail.minVertexDistance=.009f;
            trail.startWidth=.042f; trail.endWidth=0; trail.emitting=false;
            trail.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        public void Slash(){swung=Time.time;trail.Clear();trail.emitting=true;Play(slash);}
        public void Impact(Vector3 point)
        {
            if(!glint)
            {
                glint=new GameObject("단검 적중").AddComponent<LineRenderer>();
                glint.transform.SetParent(transform,false);
                glint.sharedMaterial=shadowLight;
                glint.startWidth=glint.endWidth=.012f;
                glint.positionCount=5;
                glint.useWorldSpace=true;
            }
            var side=transform.right*.08f;
            var up=Vector3.up*.11f;
            glint.SetPosition(0,point-up-side);
            glint.SetPosition(1,point+up+side);
            glint.SetPosition(2,point);
            glint.SetPosition(3,point-up+side);
            glint.SetPosition(4,point+up-side);
            glint.enabled=true;hitUntil=Time.time+.11f;
            Play(hit);
        }
        void Play(AudioClip clip){if(clip)speaker.PlayOneShot(clip,.55f);}
        public void StopSlash()
        {
            if(!trail)return;
            swung=-10;trail.emitting=false;trail.Clear();
            model.SetLocalPositionAndRotation(origin,rest);
        }
        public void Shadow(bool active,Renderer[] hands)
        {
            if(active)
            {
                if(hands!=null)foreach(var hand in hands)Shade(hand);
                Shade(blade);
            }
            else
            {
                foreach(var pair in original)if(pair.Key)pair.Key.SetPropertyBlock(pair.Value);
                original.Clear();
            }
            Play(active?conceal:reveal);
        }
        void Shade(Renderer r)
        {
            if(!r || original.ContainsKey(r))return;
            var previous=new MaterialPropertyBlock();
            r.GetPropertyBlock(previous);
            original.Add(r,previous);
            r.GetPropertyBlock(tint);
            tint.SetColor(ColorId,new Color(.32f,.15f,.53f));
            tint.SetColor(GlowId,new Color(.14f,.02f,.24f));
            r.SetPropertyBlock(tint);
        }
        public Transform Aura(Transform target)
        {
            Transform ring;
            if(free.Count>0)ring=free.Pop();
            else
            {
                ring=new GameObject("맹독").transform;
                var line=ring.gameObject.AddComponent<LineRenderer>();
                line.sharedMaterial=venomLight;
                line.useWorldSpace=false; line.loop=true; line.positionCount=32;
                line.startWidth=line.endWidth=.025f;
                line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;

                rings.Add(ring);flashes.Add(-10);
            }
            // Bind outside this generation's body, including the larger splitter.
            var skin=target.GetComponentInChildren<MeshRenderer>();
            float radius=.85f;
            Vector3 centre=target.position+Vector3.up;
            if(skin && !target.GetComponent<GuardianTarget>())
            {
                var bounds=skin.bounds;
                radius=Mathf.Max(.32f,Mathf.Max(bounds.extents.x,bounds.extents.z)*1.09f);
                centre=bounds.center;
            }
            ring.SetParent(target,false);
            ring.position=centre;
            var outline=ring.GetComponent<LineRenderer>();
            for(int i=0;i<outline.positionCount;i++)
            {
                float angle=i*Mathf.PI/16;
                var offset=new Vector3(radius*Mathf.Cos(angle),.07f*Mathf.Sin(3*angle),radius*Mathf.Sin(angle));
                outline.SetPosition(i,target.InverseTransformVector(offset));
            }
            ring.gameObject.SetActive(true);
            return ring;
        }
        public void Pulse(Transform ring){flashes[rings.IndexOf(ring)]=Time.time;}
        public void Release(Transform ring)
        {
            ring.gameObject.SetActive(false);
            ring.SetParent(transform,false);
            free.Push(ring);
        }
        void LateUpdate()
        {
            if(glint && glint.enabled && Time.time>=hitUntil)glint.enabled=false;
            float t=(Time.time-swung)/.19f;
            if(t<1)
            {
                float arc=Mathf.Sin(Mathf.PI*t);
                model.localRotation=rest*Quaternion.Euler(-38f*arc,0,-34f*arc);
                model.localPosition=origin+new Vector3(-.04f,.02f,.14f)*arc;
            }
            else if(trail.emitting)
            {
                trail.emitting=false;model.SetLocalPositionAndRotation(origin,rest);
            }
            for(int i=0;i<rings.Count;i++)
            {
                var ring=rings[i];
                if(!ring || !ring.gameObject.activeSelf)continue;
                ring.localRotation=Quaternion.Euler(0,Time.time*85f,0);
                ring.localScale=Vector3.one*(1f+.35f*Mathf.Clamp01(1-(Time.time-flashes[i])*4f));
            }
        }
        void OnDestroy()
        {
            foreach(var pair in original)if(pair.Key)pair.Key.SetPropertyBlock(pair.Value);
            foreach(var ring in rings)if(ring && ring.parent!=transform)Destroy(ring.gameObject);
        }
    }
}
