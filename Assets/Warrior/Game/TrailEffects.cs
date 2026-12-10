using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace BladeTrail
{
    public sealed class TrailEffects : MonoBehaviour
    {
        public Material Mint,Gold,Ice,Red,Crystal,Bronze,Glass,Azure;
        public Transform Guide, Warning, Floor, Point, Burst;
        Transform[] nodes=new Transform[3], flakes=new Transform[14];
        Material stripe;
        readonly List<Material> owned=new List<Material>();
        Dictionary<string,AudioClip> audioBank=new Dictionary<string,AudioClip>();
        AudioSource ear;float burstTime=-1;
        // Several voices, so overlapping sounds each keep their own place instead of jumping to the newest one.
        readonly AudioSource[] voices=new AudioSource[12];int nextVoice;
        // A looping piece of music (the guardian's hall) that fades in and out, with the ambience let down under it.
        AudioSource music,ambient;float musicGoal,musicFade=1;
        const float AmbientVolume=.62f;
        Mesh gem;
        public void Build(Camera view)
        {
            Mint=Mat(new Color(.11f,1,.88f,1));Ice=Mat(new Color(.9f,1,.93f,1));Red=Mat(new Color(1,.12f,.08f,.94f));
            stripe=Mat(new Color(1,.18f,.09f,.45f));Gold=Mat(new Color(1,.76f,.32f));
            Bronze=Mat(new Color(.63f,.36f,.13f),true);Azure=Mat(new Color(.045f,.12f,.18f),true);
            Crystal=Mat(new Color(.14f,.89f,.92f,.69f));Glass=Mat(new Color(.06f,.7f,.54f,.40f));
            gem=new Mesh {name="Echo | crystal"};
            gem.vertices=new[]{Vector3.up*.5f,Vector3.down*.5f,Vector3.left*.5f,Vector3.forward*.5f,Vector3.right*.5f,Vector3.back*.5f};
            gem.triangles=new[]{0,2,3,0,3,4,0,4,5,0,5,2,1,3,2,1,4,3,1,5,4,1,2,5};gem.RecalculateNormals();gem.RecalculateBounds();
            Guide=Root("Trace • three seals",transform);
            var ink = Mat(new Color(.025f,.075f,.10f,1));
            // Draw the dark silhouettes before the luminous faces on both eyes.
            ink.renderQueue = Mint.renderQueue - 1;
            var thread = Guide.gameObject.AddComponent<LineRenderer>();
            thread.useWorldSpace=false;
            thread.sharedMaterial=ink;
            thread.startWidth=thread.endWidth=.012f;
            thread.shadowCastingMode=ShadowCastingMode.Off;
            thread.receiveShadows=false;
            thread.positionCount=3;
            // The path to cut along, as a broad see-through band under the seals: what is behind it
            // still shows, and anywhere on the band is near enough.
            var haze=Mat(new Color(.11f,1,.88f,.2f));
            haze.renderQueue=ink.renderQueue-1;
            var band=Root("Trace • path",Guide).gameObject.AddComponent<LineRenderer>();
            band.useWorldSpace=false;
            band.sharedMaterial=haze;
            band.startWidth=band.endWidth=.14f;
            band.numCapVertices=10;band.numCornerVertices=6;
            band.shadowCastingMode=ShadowCastingMode.Off;
            band.receiveShadows=false;
            band.positionCount=3;
            for(int i=0;i<3;i++)band.SetPosition(i,new Vector3(TraceJudge.X(i),TraceJudge.Y(i),.004f));
            for(int i=0;i<3;i++){
                nodes[i]=Jewel(Guide,new Vector3(TraceJudge.X(i),TraceJudge.Y(i),0),new Vector3(.037f,.055f,.026f),Mint);
                thread.SetPosition(i,nodes[i].localPosition);
                Jewel(nodes[i],new Vector3(0,0,.18f),new Vector3(1.32f,1.25f,.5f),ink);
            }
            Point=Shape(transform,PrimitiveType.Sphere,Vector3.zero,Vector3.one*.022f,Gold);
            Warning=Root("Guard • timing line",transform);
            Shape(Warning,PrimitiveType.Cube,Vector3.zero,new Vector3(1,.008f,.008f),Red);
            Shape(Warning,PrimitiveType.Cube,Vector3.zero,new Vector3(1,.025f,.007f),stripe);
            Floor=Root("Warning • lane",transform);
            Shape(Floor,PrimitiveType.Cube,Vector3.zero,new Vector3(1,.009f,1),stripe);
            for(int i=-1;i<=1;i++)Shape(Floor,PrimitiveType.Cube,new Vector3(.49f*i,.008f,0),new Vector3(.022f,.012f,1),Red);
            Burst=Root("Impact • embers",transform);
            for(int i=0;i<flakes.Length;i++) flakes[i]=Jewel(Burst,Vector3.zero,new Vector3(.027f,.105f,.04f),i%2==0?Mint:Gold);
            HideAll();
            foreach(var c in Resources.LoadAll<AudioClip>("TrailSounds")) audioBank[c.name]=c;
            ear=view.gameObject.AddComponent<AudioSource>();ear.playOnAwake=false;
            var voiceRoot=Root("Spatial audio",transform);
            for(int i=0;i<voices.Length;i++){
                var v=Root("Voice "+i,voiceRoot).gameObject.AddComponent<AudioSource>();
                v.playOnAwake=false;v.spatialBlend=.82f;v.dopplerLevel=0;
                v.rolloffMode=AudioRolloffMode.Linear;v.minDistance=1.4f;v.maxDistance=13;
                voices[i]=v;
            }
            if(audioBank.TryGetValue("Ambient",out var ambience)){
                var a=view.gameObject.AddComponent<AudioSource>();a.clip=ambience;a.loop=true;a.volume=AmbientVolume;a.Play();ambient=a;
            }
        }
        Material Mat(Color c,bool solid=false)
        {
            Shader s=solid?Shader.Find("Standard"):Resources.Load<Shader>("TrailFX/Sigil");
            var m=new Material(s){color=c};if(solid){m.SetFloat("_Metallic",.62f);m.SetFloat("_Glossiness",.56f);}
            owned.Add(m);return m;
        }
        public void Sound(string key, float volume=.72f)
        { if(audioBank.TryGetValue(key,out var clip))ear.PlayOneShot(clip,volume); }
        public void At(string key, Vector3 location){At(key,location,.92f,13,1);}
        // A placed sound with its own loudness, carrying distance and pitch. Big blasts reach far; small ones stay close.
        public void At(string key, Vector3 location, float volume, float reach, float pitch=1)
        {
            if(!audioBank.TryGetValue(key,out var clip))return;
            var v=Voice();
            v.transform.position=location;
            v.clip=clip;v.volume=Mathf.Clamp01(volume);v.pitch=pitch;
            v.maxDistance=Mathf.Max(reach,2);v.minDistance=Mathf.Clamp(reach*.11f,1.4f,v.maxDistance*.5f);
            // Far reaching blasts are a little less directional, so they still fill the ears from across the field.
            v.spatialBlend=reach>20?.7f:.82f;
            v.Play();
        }
        // Brings a looping piece up to `volume` over `fade` seconds, or with 0 lets it die away.
        public void Music(string key, float volume, float fade)
        {
            musicGoal=Mathf.Clamp01(volume);musicFade=Mathf.Max(.01f,fade);
            if(musicGoal<=0 || !audioBank.TryGetValue(key,out var clip))return;
            if(!music){music=ear.gameObject.AddComponent<AudioSource>();music.playOnAwake=false;music.loop=true;music.spatialBlend=0;music.volume=0;}
            if(music.clip!=clip){music.clip=clip;music.volume=0;}
            if(!music.isPlaying)music.Play();
        }
        void Fade()
        {
            if(!music)return;
            music.volume=Mathf.MoveTowards(music.volume,musicGoal,Time.unscaledDeltaTime/musicFade);
            if(musicGoal<=0 && music.volume<=0 && music.isPlaying)music.Stop();
            if(ambient)ambient.volume=AmbientVolume*(1-.5f*Mathf.Clamp01(music.volume*2));
        }
        // A free voice, or else the one that has been sounding longest.
        AudioSource Voice()
        {
            for(int i=0;i<voices.Length;i++){var v=voices[(nextVoice+i)%voices.Length];if(!v.isPlaying){nextVoice=(nextVoice+i+1)%voices.Length;return v;}}
            var oldest=voices[nextVoice];nextVoice=(nextVoice+1)%voices.Length;return oldest;
        }
        public static Transform Root(string name,Transform parent)
        {var t=new GameObject(name).transform;t.SetParent(parent,false);return t;}
        public Transform Shape(Transform parent,PrimitiveType kind,Vector3 pos,Vector3 size,Material mat)
        {
            GameObject g=GameObject.CreatePrimitive(kind);var collider=g.GetComponent<Collider>();
            if(collider){collider.enabled=false;Destroy(collider);}
            g.transform.SetParent(parent,false);g.transform.localPosition=pos;g.transform.localScale=size;
            var r=g.GetComponent<Renderer>();r.sharedMaterial=mat;r.shadowCastingMode=ShadowCastingMode.Off;
            return g.transform;
        }
        Transform Jewel(Transform p,Vector3 pos,Vector3 size,Material mat)
        {
            var t=Root("Prism",p);t.localPosition=pos;t.localScale=size;t.gameObject.AddComponent<MeshFilter>().sharedMesh=gem;
            var r=t.gameObject.AddComponent<MeshRenderer>();r.sharedMaterial=mat;r.shadowCastingMode=ShadowCastingMode.Off;return t;
        }
        Mesh redVial;
        // The belt vial as it is (blue), or a copy with its glass and liquid turned red.
        public GameObject CreatePotion(string name="Moonwater • potion",bool red=false)
        {
            var t=Root(name,null);
            var body=t.gameObject.AddComponent<Rigidbody>();body.isKinematic=true;body.useGravity=false;
            var c=t.gameObject.AddComponent<SphereCollider>();c.radius=.065f;
            var art=GameObject.Find("Valley vial");
            if(art && red)
            {
                art=Instantiate(art);art.name="Valley vial red";
                var filter=art.GetComponentInChildren<MeshFilter>();
                // The valley's vial mesh cannot be read at runtime, so the red one is built in the editor and loaded here.
                if(!redVial)redVial=Resources.Load<Mesh>("TrailCamp/VialRed");
                if(filter && redVial)filter.sharedMesh=redVial;
                else Debug.LogWarning("Blade Trail: red vial mesh missing (Resources/TrailCamp/VialRed).");
            }
            if(art)
            {
                art.transform.SetParent(t,false);
                art.transform.localPosition=Vector3.zero;
                art.transform.localRotation=Quaternion.identity;
            }
            return t.gameObject;
        }
        public void HideAll(){Guide.gameObject.SetActive(false);Point.gameObject.SetActive(false);Warning.gameObject.SetActive(false);Floor.gameObject.SetActive(false);Burst.gameObject.SetActive(false);}
        public void Seal(int current)
        {
            for(int i=0;i<3;i++){
                nodes[i].GetComponent<Renderer>().sharedMaterial=i<current?Gold:i==current?Ice:Mint;
                nodes[i].localScale=new Vector3(.037f,.055f,.027f)*(i==current?1.32f+.13f*Mathf.Sin(Time.unscaledTime*9):1);
            }
        }
        public void Spark(Vector3 where)
        {Burst.position=where;Burst.gameObject.SetActive(true);burstTime=Time.unscaledTime;}
        void Update()
        {
            Fade();
            if(!Burst||!Burst.gameObject.activeSelf)return;
            float p=(Time.unscaledTime-burstTime)/.42f;if(p>1){Burst.gameObject.SetActive(false);return;}
            for(int i=0;i<flakes.Length;i++){
                float a=i*2.39996f;
                Vector3 v=new Vector3(Mathf.Cos(a),Mathf.Sin(a),.33f*Mathf.Sin(i*13));
                flakes[i].localPosition=v*(.1f+p*(.4f+.15f*(i%4)))+Vector3.down*(.3f*p*p);
                flakes[i].localRotation=Quaternion.Euler(0,0,Mathf.Rad2Deg*a-90);
                flakes[i].localScale=new Vector3(.029f,.14f,.032f)*(1-p);
            }
        }
        // The red vial is an asset loaded from Resources, not something made here, so it is left alone.
        void OnDestroy(){foreach(var m in owned)if(m)Destroy(m);if(gem)Destroy(gem);}
    }
}
