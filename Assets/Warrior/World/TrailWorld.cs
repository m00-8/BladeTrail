using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    // Only renderers are culled: collision, sound and the room triggers remain live.
    [DisallowMultipleComponent]
    public sealed class TrailWorld : MonoBehaviour
    {
        struct Batch
        {
            public MeshRenderer mesh;
            public Vector3 centre;
            public float rangeSq;
            public float endZ;
        }

        const string Folder = "TrailWorld/";
        readonly List<Batch> batches = new List<Batch>(384);
        readonly List<Object> resources = new List<Object>();
        readonly System.Random random = new System.Random(69134);
        Transform details, eye;
        Light sun, amber, blue;
        Material previousSky, valleySky;
        float cullIn, inside = -1;
        Vector3 previous;

        public void Build()
        {
            if (details) return;
            details = new GameObject("Vale • daylight, meadow and sanctuary").transform;
            details.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            details.SetParent(transform, true);
            var camera = Camera.main;
            if (camera) eye = camera.transform;
            Atmosphere();

            // An instance may be a grouped root with several material children.
            // Name matching only happens during scene initialization.
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                    Cache(r);
            Grassland();
            Cull(true);
        }

        static bool Named(string name, string prefix)
        {
            return name == prefix || (name.Length > prefix.Length &&
                name.StartsWith(prefix, System.StringComparison.Ordinal) &&
                (name[prefix.Length] == ' ' || name[prefix.Length] == '_'));
        }

        void Cache(MeshRenderer r)
        {
            if (!r.enabled) return;
            for (var n = r.transform; n; n = n.parent)
            {
                var key = n.name;
                if (Named(key,"FirA") || Named(key,"FirB") || Named(key,"FirC") ||
                    Named(key,"OakA") || Named(key,"OakB")) { Register(r,66,88); return; }
                if (Named(key,"RockA") || Named(key,"RockB")) { Register(r,48,88); return; }
                if (Named(key,"BloomA") || Named(key,"BloomB") || Named(key,"Fern")) { Register(r,22,88); return; }
                if (Named(key,"Highcamp") || Named(key,"Camp") || Named(key,"camp")) { Register(r,0,65); return; }
                if (Named(key,"Wayside") || Named(key,"Mill wheel") || Named(key,"Astrarium")) { Register(r,0,90); return; }
            }
        }

        void Register(MeshRenderer mesh, float range, float endZ)
        {
            batches.Add(new Batch { mesh=mesh, centre=mesh.bounds.center, rangeSq=range*range, endZ=endZ });
        }

        void LateUpdate()
        {
            if (details) Cull(false);
        }

        void Cull(bool force)
        {
            if (!eye)
            {
                var camera = Camera.main;
                if (!camera) return;
                eye = camera.transform;
                force = true;
            }
            var p=eye.position;
            cullIn-=Time.unscaledDeltaTime;
            // An anchor jump gets a fresh visibility set before the first rendered frame.
            if (!force && cullIn>0 && (p-previous).sqrMagnitude<9) return;
            cullIn=.29f;
            previous=p;
            for (int i=0;i<batches.Count;i++)
            {
                var b=batches[i];
                float dx=p.x-b.centre.x, dz=p.z-b.centre.z;
                // The valley is put away once the player is deep in the hall.
                bool visible=HuntMap.Nave(p)<=b.endZ && (b.rangeSq==0 || dx*dx+dz*dz<=b.rangeSq);
                if (b.mesh && b.mesh.enabled!=visible) b.mesh.enabled=visible;
            }
            float blend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(79.5f,90,HuntMap.Nave(p)));
            float entranceLight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(60f,71f,HuntMap.Nave(p)));
            if (amber) { amber.enabled=entranceLight>0; amber.intensity=3.25f*entranceLight; }
            if (blue) { blue.enabled=entranceLight>0; blue.intensity=2.85f*entranceLight; }
            if (Mathf.Abs(inside-blend)<.001f) return;
            inside=blend;
            if (sun) sun.intensity=Mathf.Lerp(1.15f,.44f,inside);
            RenderSettings.ambientSkyColor=Color.Lerp(new Color(.595f,.728f,.853f),new Color(.365f,.421f,.54f),inside);
            RenderSettings.ambientEquatorColor=Color.Lerp(new Color(.476f,.558f,.565f),new Color(.291f,.312f,.358f),inside);
            RenderSettings.ambientGroundColor=Color.Lerp(new Color(.32f,.309f,.244f),new Color(.22f,.188f,.17f),inside);
            RenderSettings.fogDensity=Mathf.Lerp(.00915f,.012f,inside);
            RenderSettings.fogColor=Color.Lerp(new Color(.792f,.827f,.809f),new Color(.248f,.302f,.37f),inside);
        }

        T Own<T>(T resource) where T:Object
        {
            resources.Add(resource);return resource;
        }

        void OnDestroy()
        {
            if (valleySky && RenderSettings.skybox==valleySky) RenderSettings.skybox=previousSky;
            if (details) Destroy(details.gameObject);
            foreach (var obj in resources) if (obj) Destroy(obj);
        }

        Light Lamp(string name, Vector3 position, Color tint, float intensity)
        {
            var go=new GameObject(name);
            go.transform.SetParent(details,false);
            go.transform.position=position;
            var light=go.AddComponent<Light>();
            light.type=LightType.Point;
            light.range=17;
            light.shadows=LightShadows.None;
            light.color=tint;
            light.intensity=intensity;
            light.renderMode=LightRenderMode.Auto;
            light.enabled=false;
            return light;
        }

        void Atmosphere()
        {
            previousSky=RenderSettings.skybox;
            var shader=Resources.Load<Shader>(Folder+"PassSky");
            var clouds=Resources.Load<Texture2D>(Folder+"CloudBank");
            if (clouds && shader && shader.isSupported)
            {
                valleySky=Own(new Material(shader) {name="Vale • high cirrus",mainTexture=clouds});
                RenderSettings.skybox=valleySky;
            }
            sun=RenderSettings.sun;
            if (!sun)
            {
                var node=GameObject.Find("Late afternoon sun");
                if (node) sun=node.GetComponent<Light>();
            }
            if (sun)
            {
                sun.transform.rotation=Quaternion.LookRotation(new Vector3(-.53f,-.61f,.49f),Vector3.up);
                sun.color=new Color(1,.885f,.725f);
                sun.intensity=1.15f;
                sun.shadowStrength=.67f;
                sun.shadows=Application.isMobilePlatform? LightShadows.Hard : LightShadows.Soft;
                sun.shadowBias=.04f;
                sun.shadowNormalBias=.29f;
            }
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.fog=true;
            RenderSettings.fogMode=FogMode.ExponentialSquared;
            amber=Lamp("Nave • amber entrance",HuntMap.Hall(-3.15f,3.85f,96.7f),new Color(1,.80f,.59f),3.25f);
            amber.range=13.5f;
            amber.type=LightType.Spot;
            amber.spotAngle=98f;
            amber.innerSpotAngle=62f;
            amber.transform.LookAt(HuntMap.Hall(0,1.65f,100.5f));
            blue=Lamp("Apse • moonlit stone",HuntMap.Hall(3.10f,4.35f,104.4f),new Color(.59f,.75f,1),2.85f);
            blue.range=12.5f;
            blue.type=LightType.Spot;
            blue.spotAngle=105f;
            blue.innerSpotAngle=66f;
            blue.transform.LookAt(HuntMap.Hall(0,1.95f,101.2f));
        }

        float R(float a,float b) => Mathf.Lerp(a,b,(float)random.NextDouble());

        static float Edge(float z)
        {
            if(z<23)return 21;
            if(z<31)return Mathf.Lerp(21,31,(z-23)/8);
            if(z<60)return 31;
            return Mathf.Lerp(31,21,(z-60)/15);
        }

        void Grassland()
        {
            var shader=Resources.Load<Shader>(Folder+"WildGrasses");
            var coverage=Resources.Load<Texture2D>("ValleyTiles/Splat");
            if (!shader || !shader.isSupported || !coverage) return;
            var field=Own(new Material(shader) { name="Vale • oat grass",mainTexture=coverage });
            var strip=new GrassStrip();
            // Tile boundaries span the full flat region. Wind is driven by world coordinates.
            for(int ix=0;ix<4;ix++) for(int iz=0;iz<6;iz++)
            {
                float startX=-32+16*ix;
                float startZ=-10+iz*88f/6;
                strip.Clear();
                int trials=Application.isMobilePlatform ? 420 : 690;
                for(int j=0;j<trials;j++)
                {
                    float x=startX+R(0,16),z=startZ+R(0,88f/6);
                    float d=Mathf.Abs(x);
                    if(d>Edge(z)+.25f || (z>-3.5f && z<15.5f && d>3.2f && d<13.6f)) continue;
                    if(x>14.3f && x<28.9f && z>35 && z<51) continue;
                    float swath=Mathf.PerlinNoise(x*.26f+13,z*.22f+107);
                    if(swath<R(.035f,.53f)) continue;
                    float height=R(.10f,.31f)*(.55f+.86f*swath);
                    float tint=Mathf.Clamp01(Mathf.PerlinNoise(x*.11f+12,z*.12f+38)*1.46f-.26f+R(-.15f,.15f));
                    var leaf=Color.Lerp(new Color(.245f,.436f,.188f),new Color(.735f,.72f,.352f),tint);
                    var origin=new Vector3(x,0,z);
                    // The road to the charmed hollow is paved; nothing grows on it. The draws below are still made, so the rest of the grass is where it always was.
                    bool paved=HuntMap.FromRoad(HuntMap.Roads[HuntMap.ToHollow],x,z)<3.3f;
                    for(int k=0;k<6;k++)
                    {
                        float a=k*2.39996f+R(-.39f,.39f);
                        float co=Mathf.Cos(a),si=Mathf.Sin(a);
                        float reach=R(.037f,.18f);
                        var stem=origin+new Vector3(R(-.12f,.12f),-.005f,R(-.12f,.12f));
                        var w=new Vector3(-si,0,co)*R(.009f,.024f);
                        var tip=stem+new Vector3(reach*co,R(.61f,1.2f)*height,reach*si);
                        Color blade=leaf*R(.8f,1.16f);
                        if(!paved)strip.Blade(stem,w,tip,blade);
                    }
                }
                if(strip.Count==0)continue;
                var mesh=Own(strip.Bake("Meadow • "+ix+"."+iz));
                var node=new GameObject(mesh.name);
                node.transform.SetParent(details,false);
                node.AddComponent<MeshFilter>().sharedMesh=mesh;
                var r=node.AddComponent<MeshRenderer>();
                r.sharedMaterial=field;
                r.shadowCastingMode=ShadowCastingMode.Off;
                r.receiveShadows=false;
                r.lightProbeUsage=LightProbeUsage.Off;
                r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                Register(r,35,88);
            }
        }

        sealed class GrassStrip
        {
            readonly List<Vector3> vertices=new List<Vector3>(21000);
            readonly List<Color32> colors=new List<Color32>(21000);
            readonly List<int> indices=new List<int>(38000);
            readonly List<Vector2> roots=new List<Vector2>(21000);
            public int Count => vertices.Count;
            public void Clear(){vertices.Clear();colors.Clear();indices.Clear();roots.Clear();}
            void Add(Vector3 p,Color tint,float w,Vector2 root)
            {
                tint.a=w;
                vertices.Add(p);colors.Add(tint);roots.Add(root);
            }
            void Tri(int a,int b,int c) {indices.Add(a);indices.Add(b);indices.Add(c);}
            public void Blade(Vector3 o,Vector3 w,Vector3 tip,Color c)
            {
                var bend=Vector3.Lerp(o,tip,.47f)+Vector3.up*((tip.y-o.y)*.15f);
                var root=new Vector2(o.x,o.z);
                int i=vertices.Count;
                Add(o-w,c*.53f,0,root);Add(o+w,c*.53f,0,root);
                Add(bend-w*.59f,c*.87f,.32f,root);Add(bend+w*.59f,c*.87f,.32f,root);
                Add(tip,c,1,root);
                Tri(i,i+2,i+1);Tri(i+1,i+2,i+3);Tri(i+2,i+4,i+3);
            }
            public Mesh Bake(string name)
            {
                var m=new Mesh {name=name};
                m.SetVertices(vertices);m.SetColors(colors);m.SetUVs(0,roots);
                m.SetTriangles(indices,0,true);
                var bounds=m.bounds;
                bounds.Expand(.25f);
                m.bounds=bounds;
                m.UploadMeshData(true);
                return m;
            }
        }
    }
}
