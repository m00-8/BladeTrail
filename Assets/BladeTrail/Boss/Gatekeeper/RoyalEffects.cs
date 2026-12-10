using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    // Royal spells use the exact origin, direction and clock of their corresponding damage volume.
    public sealed class RoyalEffects : MonoBehaviour
    {
        sealed class Wisp
        {
            public Transform node;
            public MeshFilter filter;
            public MeshRenderer draw;
            public readonly MaterialPropertyBlock props=new MaterialPropertyBlock();
            public Vector3 at, velocity, small, large;
            public Quaternion facing;
            public Color ink;
            public float age, life, spin, smoke, seed, gain;
            public bool busy;
        }
        static readonly Color Fire=new Color(1,.20f,.048f), Gold=new Color(1,.65f,.19f), Blood=new Color(.76f,.03f,.085f),
            Pearl=new Color(.91f,.75f,.55f), Night=new Color(.28f,.15f,.44f), Ice=new Color(.14f,.85f,.96f);
        static readonly int Ink=Shader.PropertyToID("_Ink"), Flow=Shader.PropertyToID("_Motion");
        readonly Wisp[] pool=new Wisp[48];
        readonly Mesh[] meshes=new Mesh[9];
        public Material Material {get;private set;}
        public int Peak {get;private set;}
        public int Dropped {get;private set;}
        static Vector3 S(float radius,float height)=>new Vector3(radius,height,radius);
        static Vector3 Lift(Vector3 p,float y)=>p+Vector3.up*y;
        public void Build()
        {
            Material=new Material(Resources.Load<Shader>("IgrisCourt/Veil")){mainTexture=Resources.Load<Texture2D>("IgrisCourt/EmberFlow"),enableInstancing=true};
            for(int i=0;i<meshes.Length;i++)meshes[i]=RoyalVeilMeshes.Build((VeilForm)i);
            for(int i=0;i<pool.Length;i++){
                var node=new GameObject("Royal spell layer");node.transform.SetParent(transform,false);
                var w=pool[i]=new Wisp{node=node.transform,filter=node.AddComponent<MeshFilter>(),draw=node.AddComponent<MeshRenderer>()};
                w.draw.sharedMaterial=Material;w.draw.shadowCastingMode=ShadowCastingMode.Off;w.draw.receiveShadows=false;
                w.draw.lightProbeUsage=LightProbeUsage.Off;w.draw.reflectionProbeUsage=ReflectionProbeUsage.Off;w.draw.enabled=false;
            }
        }
        public void Brazier(Transform socket,int index){
            var filter=socket.GetComponent<MeshFilter>();filter.GetComponent<MeshRenderer>().enabled=false;
            var fire=new GameObject("Brazier flame");fire.transform.SetParent(socket,false);fire.transform.localScale=new Vector3(.61f,1.06f,.61f);
            fire.AddComponent<MeshFilter>().sharedMesh=meshes[(int)VeilForm.Fountain];var r=fire.AddComponent<MeshRenderer>();r.sharedMaterial=Material;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
            var props=new MaterialPropertyBlock();props.SetColor(Ink,new Color(.97f,.16f,.03f,.91f));props.SetVector(Flow,new Vector4(-1,.19f,1,index*.721f));r.SetPropertyBlock(props);
        }
        void Layer(VeilForm form,Vector3 at,Quaternion rot,Vector3 begin,Vector3 end,Color ink,float delay,float life,float spin=0,float smoke=0,Vector3 velocity=default,float gain=1,Vector4 refuge=default)
        {
            for(int i=0;i<pool.Length;i++){
                var w=pool[i];if(w.busy)continue;
                w.props.SetVector("_Refuge",refuge);w.busy=true;w.filter.sharedMesh=meshes[(int)form];w.at=at;w.facing=rot;w.velocity=velocity;w.small=begin;w.large=end;w.ink=ink;
                w.life=life;w.age=-delay;w.spin=spin;w.smoke=smoke;w.gain=gain;w.seed=i*.376f;w.draw.enabled=false;return;
            }
            Dropped++;
        }
        public void Tick(float dt){
            int n=0;
            foreach(var w in pool){if(!w.busy)continue;w.age+=dt;
                if(w.age>=w.life){w.busy=false;w.draw.enabled=false;continue;}n++;if(w.age<0)continue;
                float t=w.age/w.life;float opacity=Mathf.SmoothStep(0,1,Mathf.Min(w.age/.12f,(1-t)*6));
                w.node.SetPositionAndRotation(w.at+w.velocity*w.age,w.facing*Quaternion.Euler(0,w.spin*w.age,0));
                w.node.localScale=Vector3.Lerp(w.small,w.large,t);var c=w.ink;c.a=opacity;
                w.props.SetColor(Ink,c);w.props.SetVector(Flow,new Vector4(w.age,w.smoke,w.gain,w.seed));w.draw.SetPropertyBlock(w.props);w.draw.enabled=true;
            }
            Peak=Mathf.Max(Peak,n);
        }
        public void Clear(){foreach(var w in pool)if(w!=null){w.busy=false;w.draw.enabled=false;}}
        public void Passage(Vector3 at,bool death=false){
            var q=Quaternion.identity;
            Layer(VeilForm.Vortex,at,q,S(.42f,.24f),S(death?2.7f:1.6f,3.7f),Night,0,death?2.5f:1.6f,88,.82f);
            Layer(VeilForm.Splinters,at,q,S(.13f,.3f),S(2.7f,4.8f),death?Pearl:Fire,.18f,1.55f,18);
            Layer(VeilForm.Halo,Lift(at,.12f),q,S(.7f,1),S(2.65f,1),death?Ice:Gold,0,1.6f,-38);
        }
        public void Ascend(Vector3 at,int phase){
            Passage(at);
            Layer(VeilForm.Corona,at,Quaternion.identity,S(.5f,.35f),S(phase==3?5.4f:3.8f,1.15f),phase==3?Fire:Gold,0,1.05f,12);
        }
        public void Spell(CourtShape shape,Vector3 at,Vector3 dir,float radius,float reach,float delay,float tell,float life,int cue,float speed,Vector3 safe){
            if(cue<4)return;
            at.y=.18f;dir=Vector3.ProjectOnPlane(dir,Vector3.up).normalized;
            var q=dir.sqrMagnitude>.1f?Quaternion.LookRotation(dir):Quaternion.identity;
            float impact=delay+tell;
            switch(shape){
            case CourtShape.Crescent:
                Layer(VeilForm.Vortex,at,q,S(.46f,.5f),S(.91f,2.3f),Night,delay,tell,95,.72f);
                Layer(VeilForm.Crescent,Lift(at,.23f),q,S(radius,2.75f),S(radius,2.9f),Fire,impact,life,0,0,dir*speed,1.3f);
                Layer(VeilForm.Crescent,Lift(at,.19f),q*Quaternion.Euler(0,0,-13),S(radius*.95f,2),S(radius,2.2f),Gold,impact+.10f,life-.10f,0,0,dir*speed);
                Layer(VeilForm.Splinters,Lift(at,.12f),q,S(.34f,.55f),S(2.9f,2.8f),Pearl,impact,.66f,12);
                break;
            case CourtShape.RiftLane:
                Layer(VeilForm.Scar,at,q,new Vector3(radius,.3f,reach),new Vector3(radius,.65f,reach),cue==7?Night:Blood,delay,tell+life);
                Layer(VeilForm.Vortex,at,q,S(.45f,.4f),S(1.03f,2.85f),Night,delay,tell+.35f,-98,.72f);
                for(int i=0;i<5;i++){
                    var pt=at+dir*reach*(i+.25f)/5;
                    Layer(VeilForm.Lance,pt,q*Quaternion.Euler(-14,0,8*(i%2==0?-1:1)),S(.07f,.13f),S(.24f,1.6f+.8f*(i%2)),i%2==0?Gold:Blood,impact+.042f*i,.50f);
                }
                Layer(VeilForm.Crescent,Lift(at,.47f),q*Quaternion.Euler(0,0,40),S(radius*1.6f,1.6f),S(radius*1.8f,1.2f),cue==7?Night:Fire,impact,.38f,0,0,dir*reach/.38f);
                break;
            case CourtShape.Ring:
                Layer(VeilForm.Rune,Lift(at,.01f),q,S(1.2f,1),S(2.8f,1),Gold,delay,tell,32);
                Layer(VeilForm.Corona,at,q,S(radius,.28f),S(reach,1.2f),Fire,impact,life);
                Layer(VeilForm.Halo,Lift(at,.20f),q,S(radius,1),S(reach,1),Gold,impact,life,-17);
                Layer(VeilForm.Splinters,at,q,S(.42f,.13f),S(3.2f,3.5f),Pearl,impact,.9f);
                break;
            case CourtShape.Disc:
                Layer(VeilForm.Rune,Lift(at,.01f),q,S(radius*.74f,1),S(radius,1),cue==9?Night:Gold,delay,tell+life,48);
                Layer(VeilForm.Vortex,at,q,S(radius*.65f,.24f),S(radius*.9f,2.8f),Night,impact-.20f,.97f,-115,.82f);
                Layer(VeilForm.Fountain,at,q,S(.3f,.4f),S(radius,3.6f),cue==9?Blood:Fire,impact,.8f,87);
                Layer(VeilForm.Lance,at,q,S(.12f,.8f),S(.26f,3.7f),Gold,impact,.46f);
                Layer(VeilForm.Splinters,at,q,S(.2f,.3f),S(radius*1.22f,3.85f),Pearl,impact,.93f,16);
                break;
            case CourtShape.Sector:
                Layer(VeilForm.Crescent,Lift(at,.5f),q*Quaternion.Euler(0,0,-18),S(.7f,1.1f),S(radius,1.9f),Gold,impact,.60f);
                break;
            case CourtShape.RoyalSeal:
                Layer(VeilForm.Rune,Lift(at,.03f),q,S(radius*.85f,1),S(radius,1),Gold,delay,tell+life,8,refuge:new Vector4(safe.x,safe.z,2.35f,0));
                Layer(VeilForm.Halo,Lift(at,6.2f),Quaternion.Euler(17,0,11),S(4.3f,1),S(5.9f,1),Blood,delay,tell+.36f,-21);
                Layer(VeilForm.Halo,Lift(at,6.2f),Quaternion.Euler(-22,0,-17),S(3.8f,1),S(5.5f,1),Gold,delay+.16f,tell,34);
                for(int j=0;j<12;j++){float a=j*Mathf.PI/6;var pt=at+new Vector3(7.6f*Mathf.Sin(a),0,7.6f*Mathf.Cos(a));
                    if(Vector3.Distance(pt,safe)<3.05f)continue;
                    Layer(VeilForm.Lance,pt,Quaternion.Euler(9*Mathf.Sin(a),0,9*Mathf.Cos(a)),S(.09f,7.9f),S(.62f,8.5f),j%2==0?Gold:Fire,impact+(j%3)*.055f,.66f);
                    Layer(VeilForm.Fountain,pt,q,S(.2f,.1f),S(.85f,2.9f),Blood,impact+(j%3)*.055f,.81f,52);
                }
                break;
            case CourtShape.Sanctuary:
                Layer(VeilForm.Rune,Lift(at,.06f),q,S(radius,1),S(radius,1),Ice,delay,tell+life,-26);
                Layer(VeilForm.Corona,Lift(at,.025f),q,S(radius,.36f),S(radius,.78f),Ice,delay,tell+life,14);
                break;
            }
        }
        void OnDestroy(){if(Material)Destroy(Material);foreach(var m in meshes)if(m)Destroy(m);}
    }
}

