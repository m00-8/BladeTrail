using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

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
        Quaternion rest,slashFacing;
        Vector3 origin,slashCentre,lastGhost,viewStart;
        Transform view;
        RigDriver rig;
        float swung=-10,crossed=-10,veilAt=-10,ghostAt=-10,side=1;
        bool hidden,drawInk;
        readonly List<Collider> contactVolumes=new List<Collider>(12);
        // Short history of the physical edge, in world space. Reused for every stroke.
        readonly RogueSwing.Blade[] trail = new RogueSwing.Blade[24];
        readonly float[] trailTime = new float[24];
        int trailCount,trailNext;
        bool physicalSlash;
        float lastSurge;
        RogueInk ink;
        RogueDouble echo;
        Material veil,bladeMaterial;
        MaterialPropertyBlock paint,bladeBase;
        static readonly int Surge=Shader.PropertyToID("_Surge"),Phase=Shader.PropertyToID("_Phase");
        sealed class Skin
        {
            internal Renderer renderer;
            internal Material[] normal;
        }
        readonly List<Skin> skins=new List<Skin>();
        internal sealed class VenomAura
        {
            internal Transform target;
            internal Vector3 anchor,world,extents;
            internal readonly List<Renderer> renderers=new List<Renderer>(8);
            internal float strength,pulse,seed,measureAt;
            internal int stacks;
            internal bool active;
        }
        readonly List<VenomAura> auras=new List<VenomAura>(8);
        RogueInk Ink
        {
            get {drawInk=true;return ink??(ink=new RogueInk());}
        }

        void Awake()
        {
            paint=new MaterialPropertyBlock();bladeBase=new MaterialPropertyBlock();
            bladeMaterial=blade.sharedMaterial;
            rest=model.localRotation;origin=model.localPosition;blade.GetPropertyBlock(bladeBase);
            speaker=gameObject.AddComponent<AudioSource>();speaker.playOnAwake=false;
            speaker.spatialBlend=.78f;speaker.minDistance=.8f;speaker.maxDistance=14f;speaker.dopplerLevel=0;
        }
        internal void Equipped(JobHand hand)
        {
            side=hand==JobHand.Left?-1:1;
            var camera=Camera.main;
            if(!camera)camera=FindAnyObjectByType<Camera>();
            view=camera?camera.transform:null;rig=view?view.GetComponentInParent<RigDriver>():null;
        }
        Quaternion Facing=>view?view.rotation:transform.rotation;
        void Sound(AudioClip clip,float volume){if(clip)speaker.PlayOneShot(clip,volume);}
        public void Slash()
        {
            physicalSlash=false;swung=Time.time;slashFacing=Facing;
            slashCentre=view?view.position+slashFacing*new Vector3(.16f*side,-.15f,.84f):tip.position;
            Ink.Ghost(model.TransformPoint(Vector3.up*.20f),model.rotation);
            Sound(slash,.68f);
        }
        internal void BeginSwing(RogueSwing.Blade from,RogueSwing.Blade to)
        {
            physicalSlash=true;swung=Time.time;trailNext=trailCount=0;
            ContinueSwing(from);ContinueSwing(to);
            Ink.Ghost((to.tip+to.grip)*.5f,model.rotation);
            Sound(slash,.68f);
        }
        internal void RestEdge()
        {
            physicalSlash=false;trailCount=0;swung=-10;
            model.SetLocalPositionAndRotation(origin,rest);
        }
        internal void ContinueSwing(RogueSwing.Blade bladePose)
        {
            if(!physicalSlash)return;
            trail[trailNext]=bladePose;trailTime[trailNext]=Time.time;
            trailNext=(trailNext+1)%trail.Length;
            trailCount=Mathf.Min(trailCount+1,trail.Length);
            drawInk=true;
        }
        bool DrawSwing(float now)
        {
            const float life=.105f;
            int first=(trailNext-trailCount+trail.Length)%trail.Length;
            while(trailCount>0 && now-trailTime[first]>life)
            {first=(first+1)%trail.Length;trailCount--;}
            for(int i=1;i<trailCount;i++)
            {
                int a=(first+i-1)%trail.Length,b=(a+1)%trail.Length;
                ink.EdgeSegment(trail[a],trail[b],(i-1f)/(trailCount-1),i/(trailCount-1f),
                    Mathf.Clamp01(1-(now-trailTime[a])/life));
            }
            return trailCount>0;
        }

        internal Vector3 Contact(Transform target,Vector3 point)
        {
            Vector3 from=view?view.position:transform.position;
            target.GetComponentsInChildren(false,contactVolumes);
            var ray=new Ray(from,point-from);
            var contact=point;
            float nearest=float.PositiveInfinity;
            if(ray.direction.sqrMagnitude>.99f)
            {
                foreach(var c in contactVolumes)
                {
                    if(!c.enabled || !c.Raycast(ray,out var hit,10) || hit.distance>=nearest)continue;
                    nearest=hit.distance;contact=hit.point-ray.direction*.008f;
                }
            }
            if(nearest<float.PositiveInfinity)return contact;
            // A close VR eye can be inside a hitbox, or the aim ray can pass
            // between the guardian's bones. Approach each volume from outside.
            foreach(var c in contactVolumes)
            {
                if(!c.enabled)continue;
                var bounds=c.bounds;
                var direction=(bounds.center-from).normalized;
                if(direction.sqrMagnitude<.001f)direction=Facing*Vector3.forward;
                float reach=bounds.extents.magnitude+.1f;
                var inward=new Ray(bounds.center-direction*reach,direction);
                if(!c.Raycast(inward,out var hit,reach*2))continue;
                float offset=(hit.point-point).sqrMagnitude;
                if(offset>=nearest)continue;
                nearest=offset;contact=hit.point-direction*.008f;
            }
            return contact;
        }
        internal void Impact(Vector3 point,bool cross)
        {
            Ink.Burst(point,false,cross);
            Sound(hit,cross?.91f:.83f);
        }
        internal Material CreateSpiritSteel()
        {
            var steel=new Material(Resources.Load<Shader>("ShadowAssassin/SpiritBlade"));
            steel.SetTexture("_EmissionMap",bladeMaterial.GetTexture("_EmissionMap"));
            return steel;
        }
        internal MeshRenderer CopyBlade(Transform parent,Material steel)
        {
            var copy=new GameObject("Nightthorn • echo blade");
            copy.transform.SetParent(parent,false);
            copy.AddComponent<MeshFilter>().sharedMesh=blade.GetComponent<MeshFilter>().sharedMesh;
            var r=copy.AddComponent<MeshRenderer>();r.sharedMaterial=steel;
            r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
            return r;
        }
        RogueEffects partner;
        internal RogueEffects Partner()
        {
            if(!partner)
            {
                var node=new GameObject("Nightthorn • left dagger");
                node.SetActive(false);
                node.transform.localScale=transform.lossyScale;
                var visual=Instantiate(model,node.transform,false);
                var point=new GameObject("Edge tip").transform;
                point.SetParent(node.transform,false);point.localPosition=transform.InverseTransformPoint(tip.position);
                partner=node.AddComponent<RogueEffects>();partner.model=visual;partner.tip=point;
                partner.blade=visual.GetComponentInChildren<MeshRenderer>(true);
                partner.slash=slash;partner.hit=hit;partner.conceal=conceal;partner.reveal=reveal;
            }
            partner.gameObject.SetActive(true);partner.Equipped(JobHand.Left);
            return partner;
        }
        internal RogueWave[] Waves;
        internal RogueDouble Echo=>echo;
        internal void Launch(bool fromClone,Vector3 at,Quaternion rotation)
        {
            crossed=Time.time;Ink.Fog(at,.19f,3);Sound(slash,fromClone?.48f:.8f);
            if(fromClone)echo?.BeginStrike(true,at+rotation*Vector3.forward,rotation);
        }
        public void SetClone(bool active,Vector3 eye,Vector3 forward)
        {
            if(!active){echo?.Leave();return;}
            drawInk=true;
            if(echo==null)echo=new RogueDouble(this,Ink);
            echo.Follow(eye,forward,rig?rig.transform.position.y:eye.y-1.60f);
        }
        public void Shadow(bool active,Renderer[] hands)
        {
            if(active==hidden)return;
            Vector3 at=model.TransformPoint(Vector3.up*.19f);
            Ink.Fog(at,active?.22f:.29f,active?7:8);
            if(!active)Ink.Ghost(at,model.rotation);
            hidden=active;veilAt=Time.time;lastGhost=at;
            if(view)viewStart=view.position;
            if(active)
            {
                if(!veil)veil=new Material(Resources.Load<Shader>("ShadowAssassin/Veil"));
                veil.SetFloat(Phase,0);
                if(hands!=null)foreach(var hand in hands)Shade(hand);
                Shade(blade);
            }
            else RestoreSkins();
            Sound(active?conceal:reveal,.69f);
        }
        void Shade(Renderer r)
        {
            if(!r)return;
            foreach(var entry in skins)if(entry.renderer==r)return;
            var normal=r.sharedMaterials;
            var hiddenSkin=new Material[normal.Length];
            for(int i=0;i<normal.Length;i++)hiddenSkin[i]=veil;
            skins.Add(new Skin{renderer=r,normal=normal});r.sharedMaterials=hiddenSkin;
        }
        void RestoreSkins()
        {
            foreach(var s in skins)if(s.renderer)s.renderer.sharedMaterials=s.normal;
            skins.Clear();hidden=false;
        }
        internal VenomAura Aura(Transform target)
        {
            VenomAura aura=null;
            foreach(var candidate in auras)if(!candidate.active){aura=candidate;break;}
            if(aura==null){aura=new VenomAura();auras.Add(aura);}
            aura.target=target;
            var visual=target.Find("Visual");
            (visual?visual:target).GetComponentsInChildren(false,aura.renderers);
            aura.renderers.RemoveAll(r=>!(r is MeshRenderer || r is SkinnedMeshRenderer));
            aura.seed=target.GetInstanceID()%47;
            Measure(aura,Time.time);
            aura.strength=0;aura.stacks=0;aura.active=true;return aura;
        }
        static void Measure(VenomAura aura,float now)
        {
            // Combine the animated pieces, including shoulders and fists on large foes.
            var bounds=new Bounds(aura.target.position+Vector3.up*.5f,Vector3.one);
            bool first=true;
            foreach(var r in aura.renderers)
            {
                if(!r || !r.enabled || !r.gameObject.activeInHierarchy)continue;
                if(first){bounds=r.bounds;first=false;}else bounds.Encapsulate(r.bounds);
            }
            aura.world=bounds.center;
            aura.anchor=aura.target.InverseTransformPoint(bounds.center);
            aura.extents=Vector3.Max(bounds.extents,new Vector3(.18f,.22f,.18f));
            aura.measureAt=now+.12f;
        }
        internal void ApplyPoison(VenomAura aura,int count,Vector3 contact)
        {
            if(count>aura.stacks)Ink.Burst(contact,true,count==3);
            aura.stacks=count;
        }
        internal void Pulse(VenomAura aura){aura.pulse=Time.time;}
        internal void Release(VenomAura aura)
        {
            aura.target=null;aura.renderers.Clear();aura.stacks=0;
        }
        // Intersect a horizontal ray with the outside of the measured body bounds.
        static Vector3 SkinPoint(VenomAura aura,float angle,float lift)
        {
            float x=Mathf.Cos(angle),z=Mathf.Sin(angle);
            float distance=Mathf.Min(aura.extents.x/Mathf.Max(.001f,Mathf.Abs(x)),
                                     aura.extents.z/Mathf.Max(.001f,Mathf.Abs(z)))+.065f;
            return aura.world+new Vector3(x*distance,lift*aura.extents.y,z*distance);
        }
        void DrawPoison(VenomAura aura,float now)
        {
            if(!aura.active)return;
            if(aura.target)
            {
                if(now>=aura.measureAt)Measure(aura,now);
                else aura.world=aura.target.TransformPoint(aura.anchor);
            }
            else aura.stacks=0;
            aura.strength=Mathf.MoveTowards(aura.strength,aura.stacks,Time.deltaTime*7);
            if(aura.strength<=0){aura.active=false;return;}
            float beat=Mathf.Clamp01(1-(now-aura.pulse)*3.8f);
            float time=now*.70f+aura.seed;
            float full=Mathf.Clamp01(aura.strength-2);
            Vector3 toward=view?view.position-aura.world:Vector3.back;
            float face=Mathf.Atan2(toward.z,toward.x);
            float size=Mathf.Clamp(Mathf.Min(aura.extents.x,aura.extents.z),.28f,1.45f);
            int count=Mathf.CeilToInt(aura.strength*2)+2;
            for(int i=0;i<count;i++)
            {
                float tier=Mathf.Clamp01(aura.strength-(i-2)*.5f);
                float t=Mathf.Repeat(time*.57f+i*.38197f,1);
                float angle=face+Mathf.Sin(time*.83f+i*2.39996f+t*.68f)*1.49f;
                var p=SkinPoint(aura,angle,(t-.5f)*1.56f);
                float alpha=Mathf.Sin(t*Mathf.PI)*Mathf.Min(1,aura.strength)*tier;
                ink.Stamp(RogueInk.Mark.Venom,p,size*(.38f+.12f*beat+.16f*full),
                    Mathf.Min(aura.extents.y*.47f,.76f)+.09f,Mathf.Sin(angle)*32,
                    new Color(.71f,1,.86f,alpha*(.68f+.1f*aura.strength)));
                if(i%2==0)ink.Stamp(RogueInk.Mark.Glint,p+Vector3.up*aura.extents.y*.17f,
                    .032f+.032f*full,.052f+.05f*full,angle*30,new Color(.34f,1,.60f,alpha));
            }
            if(full>0)
            {
                // The seal sits on the near shoulder, visible even when the crown is above eye level.
                var crest=SkinPoint(aura,face,.39f);
                float width=Mathf.Clamp(size*.43f,.18f,.48f)*(1+beat*.13f);
                ink.Stamp(RogueInk.Mark.Fangs,crest,width,width,0,new Color(.92f,1,.94f,full*(.83f+.17f*beat)));
            }
        }
        void LateUpdate()
        {
            if(!drawInk || ink==null)return;
            float now=Time.time;
            ink.Begin(view);
            float age=now-swung, crossAge=now-crossed;
            float surge=Mathf.Max(1-Mathf.Clamp01(age/.32f),1-Mathf.Clamp01(crossAge/.48f));
            if(!Mathf.Approximately(lastSurge,surge))
            {
                if(surge==0)blade.SetPropertyBlock(bladeBase.isEmpty?null:bladeBase);
                else {blade.GetPropertyBlock(paint);paint.SetFloat(Surge,surge);blade.SetPropertyBlock(paint);}
                lastSurge=surge;
            }
            bool movingTrail=physicalSlash && DrawSwing(now);
            if(!physicalSlash && age<.28f)
            {
                float arc=Mathf.Sin(Mathf.PI*Mathf.Clamp01(age/.22f));
                model.SetLocalPositionAndRotation(origin+new Vector3(-side*.075f,.022f,.15f)*arc,rest*Quaternion.Euler(-38*arc,0,-side*47*arc));
                ink.Crescent(slashCentre,slashFacing,side,Mathf.SmoothStep(0,1,age/.13f),Mathf.InverseLerp(.12f,.29f,age),.71f,1-Mathf.InverseLerp(.14f,.28f,age));
            }
            else if(swung>-5 && age>=.28f){if(!physicalSlash)model.SetLocalPositionAndRotation(origin,rest);swung=-10;}
            bool waveVisible=false;
            if(Waves!=null)foreach(var wave in Waves)
            {
                if(!wave.Active)continue;
                waveVisible=true;ink.Rift(wave.Position,wave.Rotation,wave.Width,wave.Distance);
            }
            if(crossAge>=.48f)crossed=-10;
            if(hidden)
            {
                veil.SetFloat(Phase,Mathf.SmoothStep(0,1,(now-veilAt)/.24f));
                var at=model.TransformPoint(Vector3.up*.18f);
                if(now>=ghostAt && ((at-lastGhost).sqrMagnitude>.014f || (view && (view.position-viewStart).sqrMagnitude>.016f)))
                {
                    ink.Ghost(lastGhost,model.rotation);ink.Fog(lastGhost,.10f,2);
                    lastGhost=at;if(view)viewStart=view.position;ghostAt=now+.115f;
                }
            }
            foreach(var aura in auras)DrawPoison(aura,now);
            echo?.Draw(now);
            bool visible=ink.End(now);
            drawInk=waveVisible || movingTrail || visible || hidden || crossed>-5 || swung>-5 || (echo!=null && echo.Visible);
        }
        internal void StopMotion()
        {
            RestoreSkins();
            echo?.Hide();ink?.Clear();
            if(blade && lastSurge>0)blade.SetPropertyBlock(bladeBase.isEmpty?null:bladeBase);
            if(model)model.SetLocalPositionAndRotation(origin,rest);
            if(speaker)speaker.Stop();
            physicalSlash=false;trailCount=0;
            lastSurge=0;swung=crossed=-10;drawInk=ink!=null;
        }
        public void StopSlash()
        {
            StopMotion();
            foreach(var aura in auras){aura.active=false;aura.target=null;aura.renderers.Clear();}
            drawInk=false;
        }
        void OnDisable(){StopSlash();}
        void OnDestroy()
        {
            if(partner)Destroy(partner.gameObject);
            echo?.Dispose();ink?.Dispose();if(veil)Destroy(veil);
        }
    }
}
