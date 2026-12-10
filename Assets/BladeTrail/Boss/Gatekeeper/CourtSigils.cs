using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    public enum CourtShape { Disc, Lane, Ring, Crescent, Sanctuary, Sector, RoyalSeal, RiftLane }
    public sealed class CourtSigils : MonoBehaviour
    {
        sealed class Mark
        {
            public MeshFilter mesh;
            public MeshRenderer draw;
            public CourtShape shape;
            public Vector3 at, dir;
            public float size, reach, delay, windup, duration, time, speed;
            public int power, sound, owner;
            public bool struck, sounded;
            public MaterialPropertyBlock color=new MaterialPropertyBlock();
        }
        readonly Mark[] pool=new Mark[20];
        readonly Mesh[] forms=new Mesh[8];
        Material ink;
        static readonly int Tint=Shader.PropertyToID("_Color");
        static readonly Color Safe=new Color(.28f,.89f,.91f), Guard=new Color(.86f,.57f,.25f), Blood=new Color(.86f,.16f,.25f);
        public Vector3 Sanctuary {private get;set;}
        public Action<int,int,CourtShape> Hit;
        public Action<int,Vector3> Sound;
        public void Build()
        {
            // A single stereo-safe unlit pass. All pooled geometry is shared between attacks.
            ink=new Material(Resources.Load<Shader>("IgrisCourt/Sigil"));
            for(int i=0;i<forms.Length;i++)forms[i]=ShapeMesh((CourtShape)i);
            for(int i=0;i<pool.Length;i++){
                var node=new GameObject("Court warning");node.transform.SetParent(transform,false);
                var m=pool[i]=new Mark{mesh=node.AddComponent<MeshFilter>(),draw=node.AddComponent<MeshRenderer>()};
                m.draw.sharedMaterial=ink;m.draw.shadowCastingMode=ShadowCastingMode.Off;m.draw.receiveShadows=false;
                node.SetActive(false);
            }
        }
        static Mesh ShapeMesh(CourtShape shape)
        {
            var v=new System.Collections.Generic.List<Vector3>();var ix=new System.Collections.Generic.List<int>();
            void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d){
                int k=v.Count;v.Add(a);v.Add(b);v.Add(c);v.Add(d);
                ix.Add(k);ix.Add(k+1);ix.Add(k+2);ix.Add(k);ix.Add(k+2);ix.Add(k+3);
            }
            Vector3 At(float a,float r,float y=0)=>new Vector3(Mathf.Sin(a)*r,y,Mathf.Cos(a)*r);
            void Arc(float a,float b,float inner,float outer,int n){
                for(int j=0;j<n;j++){float x=Mathf.Lerp(a,b,(float)j/n),y=Mathf.Lerp(a,b,(float)(j+1)/n);Quad(At(x,inner),At(x,outer),At(y,outer),At(y,inner));}
            }
            if(shape==CourtShape.Lane || shape==CourtShape.RiftLane){
                foreach(float s in new[]{-1f,1f})Quad(new Vector3(s,0,0),new Vector3(s,0,1),new Vector3(s*.89f,0,1),new Vector3(s*.89f,0,0));
                for(int j=0;j<7;j++){float z=(j+.3f)/7;Quad(new Vector3(-.5f,0,z),new Vector3(0,0,z+.035f),new Vector3(.5f,0,z),new Vector3(0,0,z+.009f));}
                if(shape==CourtShape.RiftLane)for(int j=0;j<12;j++){
                    float a=.24f*Mathf.Sin(j*2.4f),b=.24f*Mathf.Sin((j+1)*2.4f);
                    Quad(new Vector3(a-.04f,0,j/12f),new Vector3(a+.04f,0,j/12f),new Vector3(b+.04f,0,(j+1)/12f),new Vector3(b-.04f,0,(j+1)/12f));
                }
            }else{
                float angle=shape==CourtShape.Sector?1.27f:Mathf.PI;
                Arc(-angle,angle,.945f,1,72);Arc(-angle,angle,.82f,.838f,72);
                for(int j=0;j<20;j++){float a=Mathf.Lerp(-angle,angle,(j+.5f)/20);
                    Quad(At(a-.028f,.9f),At(a,.99f),At(a+.028f,.9f),At(a,.75f));}
                if(shape==CourtShape.Crescent){
                    for(int j=0;j<40;j++){float x=j/40f,y=(j+1)/40f;
                        Vector3 P(float t,float d)=>new Vector3(t*2-1,.2f+Mathf.Sin(t*Mathf.PI)*d,.38f*Mathf.Sin(t*Mathf.PI));
                        Quad(P(x,.06f),P(x,.5f),P(y,.5f),P(y,.06f));}
                }
                if(shape==CourtShape.RoyalSeal){
                    Arc(-Mathf.PI,Mathf.PI,.61f,.625f,72);Arc(-Mathf.PI,Mathf.PI,.27f,.285f,72);
                    for(int j=0;j<12;j++){float a=j*Mathf.PI/6;Quad(At(a,.30f),At(a+.075f,.64f),At(a,.87f),At(a-.075f,.64f));}
                }
                if(shape==CourtShape.Sanctuary)for(int i=0;i<6;i++){float a=i*Mathf.PI/3;Quad(At(a,.12f),At(a+.10f,.52f),At(a,.76f),At(a-.1f,.52f));}
                if(shape==CourtShape.Sector)foreach(float a in new[]{-angle,angle})Quad(Vector3.zero,At(a-.012f,1),At(a+.012f,1),Vector3.zero);
            }
            var mesh=new Mesh{name=shape.ToString()};mesh.SetVertices(v);mesh.SetTriangles(ix,0);mesh.RecalculateBounds();return mesh;
        }
        public void Cast(CourtShape shape,Vector3 at,Vector3 dir,float size,float reach,float delay,float windup,float duration,int power,int sound,float speed=0,int owner=0)
        {
            foreach(var m in pool)if(!m.mesh.gameObject.activeSelf){
                m.shape=shape;m.at=at;m.at.y=.145f;m.dir=Vector3.ProjectOnPlane(dir,Vector3.up).normalized;
                if(m.dir.sqrMagnitude<.1f)m.dir=Vector3.forward;
                m.size=size;m.reach=reach;m.delay=delay;m.windup=windup;m.duration=duration;m.power=power;m.sound=sound;m.speed=speed;
                m.color.SetVector("_Refuge",shape==CourtShape.RoyalSeal?new Vector4(Sanctuary.x,Sanctuary.z,2.35f,0):Vector4.zero);
                m.owner=owner;m.time=0;m.struck=false;m.sounded=false;m.mesh.sharedMesh=forms[(int)shape];m.mesh.gameObject.SetActive(true);m.draw.enabled=false;return;
            }
        }
        public void Advance(float dt,Vector3 feet,bool immune)
        {
            foreach(var m in pool){
                if(!m.mesh.gameObject.activeSelf)continue;
                m.time+=dt;float age=m.time-m.delay;if(age<0)continue;
                float live=age-m.windup;
                if(live>m.duration){m.mesh.gameObject.SetActive(false);continue;}
                bool impact=live>=0;float p=Mathf.Clamp01(live/m.duration);
                Vector3 centre=m.at+m.dir*(Mathf.Max(live,0)*m.speed);
                float r=m.shape==CourtShape.Ring?Mathf.Lerp(m.size,m.reach,p):m.size;
                var tr=m.mesh.transform;
                tr.SetPositionAndRotation(centre,Quaternion.LookRotation(m.dir));
                tr.localScale=m.shape==CourtShape.Lane || m.shape==CourtShape.RiftLane?new Vector3(r,1,m.reach):new Vector3(r,m.shape==CourtShape.Crescent?r:1,r);
                m.draw.enabled=true;
                var color=m.shape==CourtShape.Sanctuary?Safe:m.sound<4?Guard:Blood;
                color*=impact?1.28f:Mathf.Lerp(.60f,1,Mathf.Clamp01(age/m.windup));if(m.sound>=4 && m.shape==CourtShape.RoyalSeal)color*=.48f;color.a=1;
                m.color.SetColor(Tint,color);m.draw.SetPropertyBlock(m.color);
                if(!impact)continue;
                if(m.power==0)continue;
                if(!m.sounded){m.sounded=true;Sound?.Invoke(m.sound,centre);}
                if(m.struck || immune)continue;
                var d=Vector3.ProjectOnPlane(feet-centre,Vector3.up);float z=Vector3.Dot(d,m.dir),x=Mathf.Abs(Vector3.Dot(d,Vector3.Cross(Vector3.up,m.dir)));
                bool hit;
                switch(m.shape){
                    case CourtShape.Sanctuary:hit=d.sqrMagnitude>r*r;break;
                    case CourtShape.RiftLane:
                    case CourtShape.Lane:hit=x<=r && z>=-.2f && z<=m.reach;break;
                    case CourtShape.Ring:hit=Mathf.Abs(d.magnitude-r)<=.47f;break;
                    case CourtShape.Crescent:hit=x<=r && Mathf.Abs(z-.38f*r*Mathf.Cos(Mathf.Clamp(x/r,0,1)*Mathf.PI*.5f))<.65f;break;
                    case CourtShape.Sector:hit=d.sqrMagnitude<=r*r && z>=d.magnitude*.29f;break;
                    default:hit=d.sqrMagnitude<=r*r;break;
                }
                if(hit){m.struck=true;Hit?.Invoke(m.power,m.owner,m.shape);}
            }
        }
        public int Capacity=>pool.Length;
        public int ActiveCount {get{int n=0;foreach(var m in pool)if(m!=null && m.mesh.gameObject.activeSelf)n++;return n;}}
        public void Clear(int owner=0){foreach(var m in pool)if(m!=null && (owner==0 || owner==m.owner))m.mesh.gameObject.SetActive(false);}
        void OnDestroy(){if(ink)Destroy(ink);foreach(var m in forms)if(m)Destroy(m);}
    }
}

