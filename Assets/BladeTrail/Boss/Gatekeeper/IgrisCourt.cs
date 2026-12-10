using UnityEngine;
namespace BladeTrail
{
    public sealed partial class IgrisCourt : MonoBehaviour
    {
        Transform hall;
        readonly Transform[] flags=new Transform[6],flames=new Transform[6],crowns=new Transform[2],spires=new Transform[2];
        Material courtStone, mistMaterial;
        Mesh rubble,contact;
        Transform rose, cracks, rifts;
        readonly Transform[] shards=new Transform[8];
        Vector3 roseCentre;
        int ruin;float fallen;
        ParticleSystem motes, ash, fog, debris, aura;
        bool judgement;
        float fireCount,impulse,night,eclipse;
        int fracture;
        public void Build()
        {
            hall=Instantiate(Resources.Load<GameObject>("IgrisCourt/Nave"),HuntMap.Hall(0,0,100),Quaternion.Euler(0,180,0),transform).transform;
            var gate=GameObject.Find("The Star Gate").GetComponent<MeshFilter>();gate.sharedMesh=Resources.Load<Mesh>("IgrisCourt/OuterKeep");
            courtStone=new Material(hall.Find("Masonry").GetComponent<Renderer>().sharedMaterial);
            foreach(var r in hall.GetComponentsInChildren<MeshRenderer>())r.sharedMaterial=courtStone;
            for(int i=0;i<6;i++){flags[i]=hall.Find("Banner"+i);flames[i]=hall.Find("Flame"+i);flames[i].gameObject.SetActive(false);}
            for(int i=0;i<2;i++){crowns[i]=hall.Find("EffigyCrown"+i);spires[i]=hall.Find("Pinnacle"+i);}
            rose=shards[0]=hall.Find("RoseGlass");roseCentre=rose.localPosition;
            for(int k=1;k<8;k++)shards[k]=hall.Find("RoseShard"+k);
            cracks=hall.Find("Fractures");rifts=hall.Find("FloorRifts");
            cracks.gameObject.SetActive(false);rifts.gameObject.SetActive(false);
            mistMaterial=new Material(Resources.Load<Shader>("IgrisCourt/Mist"));
            motes=Particles("Cinders",new Color(.91f,.47f,.29f,.54f),.045f,4,54);
            fog=Particles("Ground mist",new Color(.29f,.31f,.41f,.10f),1.35f,2.5f,32);
            ash=Particles("Garnet ash",new Color(.50f,.065f,.10f,.82f),.075f,0,96);
            debris=Particles("Falling stone",new Color(.28f,.26f,.29f,.9f),.16f,0,54);
            rubble=new Mesh{name="Broken vault stone"};
            rubble.vertices=new[]{new Vector3(-.9f,-.4f,-.5f),new Vector3(.85f,-.3f,-.45f),new Vector3(.31f,.82f,.14f),new Vector3(-.32f,.12f,.82f)};
            rubble.triangles=new[]{0,2,1,0,3,2,0,1,3,1,2,3};rubble.uv=new[]{new Vector2(.01f,.57f),new Vector2(.14f,.59f),new Vector2(.12f,.8f),new Vector2(.06f,.91f)};
            rubble.colors=new[]{Color.gray,Color.gray,Color.white,Color.gray};rubble.RecalculateBounds();
            var stoneRenderer=debris.GetComponent<ParticleSystemRenderer>();stoneRenderer.renderMode=ParticleSystemRenderMode.Mesh;stoneRenderer.mesh=rubble;stoneRenderer.sharedMaterial=courtStone;
            var rubbleMain=debris.main;rubbleMain.startSize=new ParticleSystem.MinMaxCurve(.15f,.48f);
            var spin=debris.rotationOverLifetime;spin.enabled=true;spin.z=2.4f;
            aura=Particles("Royal embers",new Color(.85f,.12f,.15f,.8f),.11f,0,40);
            var auraShape=aura.shape;auraShape.scale=new Vector3(.95f,1.15f,.55f);
            for(int side=-1;side<=1;side+=2){
                foreach(float z in new[]{88f,95f,102f,109f,114.4f})ValleyWalk.AddCircle(side*11.1f,HuntMap.HallTurn-z,.80f);
                foreach(float z in new[]{91f,100f,108f})ValleyWalk.AddCircle(side*9.1f,HuntMap.HallTurn-z,.53f);
                ValleyWalk.AddCircle(side*9.4f,HuntMap.HallTurn-110.6f,1.15f);
            }
        }
        ParticleSystem Particles(string label,Color color,float size,float rate,int maximum)
        {
            var obj=new GameObject(label);obj.transform.SetParent(hall,false);
            var ps=obj.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.playOnAwake=false;main.loop=rate>0;main.startLifetime=rate>0?6:1.8f;
            main.maxParticles=maximum;main.startSize=new ParticleSystem.MinMaxCurve(size*.45f,size);
            main.startColor=color;main.startSpeed=0;main.simulationSpace=ParticleSystemSimulationSpace.World;
            var emission=ps.emission;emission.rateOverTime=rate;
            var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Box;shape.scale=rate>0?new Vector3(18,.35f,22):new Vector3(1.4f,2,.8f);
            var velocity=ps.velocityOverLifetime;velocity.enabled=true;velocity.x=.22f;velocity.y=label=="Falling stone"?-4.8f:label=="Ground mist"?.012f:.26f;velocity.z=.08f;
            var col=ps.colorOverLifetime;col.enabled=true;var gradient=new Gradient();gradient.SetKeys(
                new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.17f),new GradientAlphaKey(.7f,.74f),new GradientAlphaKey(0,1)});col.color=gradient;
            var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=mistMaterial;renderer.maxParticleSize=.16f;
            obj.transform.localPosition=new Vector3(0,label=="Ground mist"?.23f:.45f,0);
            if(rate>0)ps.Play();return ps;
        }
        public void SetRuin(int phase){
            ruin=phase;cracks.gameObject.SetActive(phase>=2);rifts.gameObject.SetActive(phase>=3);
            if(phase>=2){
                Tremor(true);debris.transform.position=HuntMap.Hall(3,9,102);debris.Emit(phase*12);
            }
        }
        public void Aura(Transform owner,bool on){
            if(!on){aura.Stop();return;}
            aura.transform.SetParent(owner,false);aura.transform.localPosition=Vector3.up;
            var main=aura.main;main.loop=true;var emission=aura.emission;emission.rateOverTime=12;aura.Play();
        }
        public void Smoke(Vector3 at){ash.transform.position=at+Vector3.up;ash.Emit(28);}
        public void Ash(Vector3 at){ash.transform.position=at+Vector3.up;ash.Emit(80);}
        public void Judgement(bool on){judgement=on;}
        public void Aftermath(){judgement=false;LightFires(0);Atmosphere(0,0);motes.Stop();courtStone.SetFloat("_After",1);}
        public void ContactShadow(Transform owner){
            if(!contact){contact=new Mesh{name="Sole contact"};contact.vertices=new[]{new Vector3(-.67f,.078f,-.36f),new Vector3(.67f,.078f,-.36f),new Vector3(.67f,.078f,.40f),new Vector3(-.67f,.078f,.40f)};
                var c=new Color(.018f,.012f,.027f,.75f);contact.colors=new[]{c,c,c,c};contact.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};contact.triangles=new[]{0,1,2,0,2,3};}
            var s=new GameObject("Sole contact");s.transform.SetParent(owner,false);s.AddComponent<MeshFilter>().sharedMesh=contact;
            var r=s.AddComponent<MeshRenderer>();r.sharedMaterial=mistMaterial;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
        }
        public void DressBraziers(RoyalEffects effects){for(int i=0;i<flames.Length;i++)effects.Brazier(flames[i],i);}
        public void LightFires(float fraction){fireCount=Mathf.Clamp01(fraction)*6;}
        public void Atmosphere(float awakened,float dark){night=awakened;eclipse=dark;}
        public void Tremor(bool damage){
            impulse=1;
            if(damage && fracture<4){
                int i=fracture/2;
                if(fracture%2==0)spires[i].localRotation=Quaternion.Euler(0,0,i==0?12:-12);
                else crowns[i].localRotation=Quaternion.Euler(28,0,i==0?23:-23);
                fracture++;
            }
        }
        void LateUpdate(){
            if(!hall || !hall.gameObject.activeInHierarchy)return;
            impulse=Mathf.MoveTowards(impulse,0,Time.deltaTime*.95f);
            for(int i=0;i<flags.Length;i++){
                float wind=Mathf.Sin(Time.time*2+i)*1.2f+Mathf.Sin(Time.time*14+i)*impulse*10;
                flags[i].localRotation=Quaternion.Euler(wind,0,wind*.24f);
                bool lit=fireCount>i;
                if(flames[i].gameObject.activeSelf!=lit)flames[i].gameObject.SetActive(lit);
                if(lit)flames[i].localScale=new Vector3(1,1+.13f*Mathf.Sin(Time.time*9+i)+impulse*.55f,1);
            }
            if(ruin>=2){
                fallen=Mathf.MoveTowards(fallen,ruin==3?2:1,Time.deltaTime*.80f);
                for(int k=1;k<8;k+=3){
                    float fall=k==4?Mathf.Max(0,fallen-1):fallen;
                    shards[k].localRotation=Quaternion.Euler(fall*(k+1)*1.5f,fall*k*1.2f,fall*(k%2==0?-3:2));
                    shards[k].localPosition=roseCentre+new Vector3(.1f*fall,-fall*fall*(k==4?1.5f:.5f),-.22f*fall);
                }
            }
            courtStone.SetFloat("_Awakening",night);courtStone.SetFloat("_Eclipse",eclipse);courtStone.SetFloat("_Judgement",Mathf.MoveTowards(courtStone.GetFloat("_Judgement"),judgement?1:0,Time.deltaTime));
        }
        public void Restore(){
            Atmosphere(0,0);LightFires(1);impulse=0;fracture=0;
            for(int i=0;i<2;i++){crowns[i].localRotation=Quaternion.identity;spires[i].localRotation=Quaternion.identity;}
        }
        void OnDestroy(){if(courtStone)Destroy(courtStone);if(mistMaterial)Destroy(mistMaterial);if(rubble)Destroy(rubble);if(contact)Destroy(contact);}
    }
}
