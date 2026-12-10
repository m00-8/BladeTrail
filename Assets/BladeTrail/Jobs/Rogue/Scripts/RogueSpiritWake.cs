using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    // Capture a continuous low-resolution hull around the posed skeleton. No camera
    // texture, full skin bake or per-limb renderers are needed for the wake.
    internal sealed class RogueSpiritWake
    {
        const int Rings=20, Sectors=12;
        const float Lifetime=.32f;
        readonly Transform root;
        readonly Transform[] joints;
        readonly Vector3[] points;
        readonly Vector4[] sections=new Vector4[Rings];
        readonly Vector3[] vertices=new Vector3[Rings*Sectors];
        readonly Vector2[] circle=new Vector2[Sectors];
        readonly GameObject[] nodes=new GameObject[2];
        readonly MeshRenderer[] renderers=new MeshRenderer[2];
        readonly Mesh[] meshes=new Mesh[2];
        readonly float[] ends=new float[2];
        readonly Material material;
        readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        static readonly int Birth=Shader.PropertyToID("_Birth"),Drift=Shader.PropertyToID("_Drift");
        enum Joint { Head,Chest,Pelvis,ArmL,ElbowL,WristL,ArmR,ElbowR,WristR,HipL,KneeL,AnkleL,HipR,KneeR,AnkleR,Hem }
        float bottom,height,nextSample;
        int slot;
        Vector3 previous;
        bool disposed;

        internal RogueSpiritWake(Transform root,Transform[] bones,Texture vapor)
        {
            this.root=root;
            var names=System.Enum.GetNames(typeof(Joint));
            joints=new Transform[names.Length];points=new Vector3[names.Length];
            for(int i=0;i<names.Length;i++)joints[i]=System.Array.Find(bones,t=>t.name==names[i]);
            var indices=new int[(Rings-1)*Sectors*6];int k=0;
            for(int j=0;j<Sectors;j++){
                float a=j*(2*Mathf.PI/Sectors);circle[j]=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                for(int i=0;i<Rings-1;i++){
                    int lo=i*Sectors+j,hi=lo+Sectors,n=i*Sectors+(j+1)%Sectors;
                    indices[k++]=lo;indices[k++]=hi;indices[k++]=n;
                    indices[k++]=n;indices[k++]=hi;indices[k++]=n+Sectors;
                }
            }
            material=new Material(Resources.Load<Shader>("ShadowAssassin/Afterimage"));material.SetTexture("_Vapor",vapor);
            for(int i=0;i<meshes.Length;i++){
                var mesh=new Mesh{name="Shadow double • posed vapor"};mesh.MarkDynamic();
                mesh.vertices=vertices;mesh.triangles=indices;meshes[i]=mesh;
                var obj=nodes[i]=new GameObject("Nightthorn • spirit wake");
                obj.AddComponent<MeshFilter>().sharedMesh=mesh;
                var r=obj.AddComponent<MeshRenderer>();r.sharedMaterial=material;r.shadowCastingMode=ShadowCastingMode.Off;
                r.receiveShadows=false;r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                renderers[i]=r;r.enabled=false;
            }
        }
        Vector3 At(Joint joint)=>points[(int)joint];
        void Span(Vector3 a,Vector3 b,float r0,float r1,float depth=1)
        {
            // Accumulate the cross-section of a tapered capsule in each height band.
            for(int i=0;i<Rings;i++){
                float y=bottom+height*i/(Rings-1);
                float t=Mathf.Abs(b.y-a.y)>.001f?Mathf.Clamp01((y-a.y)/(b.y-a.y)):.5f;
                var centre=Vector3.Lerp(a,b,t);float radius=Mathf.Lerp(r0,r1,t);
                float dy=(y-centre.y)/radius;
                if(Mathf.Abs(dy)>=1)continue;
                float width=radius*Mathf.Sqrt(1-dy*dy);
                var s=sections[i];
                sections[i]=new Vector4(Mathf.Min(s.x,centre.x-width),Mathf.Max(s.y,centre.x+width),
                    Mathf.Min(s.z,centre.z-width*depth),Mathf.Max(s.w,centre.z+width*depth));
            }
        }
        void Capture(Mesh mesh)
        {
            var inverse=root.worldToLocalMatrix;
            for(int i=0;i<joints.Length;i++)points[i]=inverse.MultiplyPoint3x4(joints[i].position);
            var head=At(Joint.Head);bottom=Mathf.Min(At(Joint.AnkleL).y,At(Joint.AnkleR).y)-.073f;
            height=head.y+.25f-bottom;
            for(int i=0;i<Rings;i++)sections[i]=new Vector4(10,-10,10,-10);
            Span(At(Joint.Pelvis),At(Joint.Chest)+Vector3.up*.13f,.16f,.22f,.72f);
            Span(head+Vector3.up*.045f,head+new Vector3(.025f,.16f,-.05f),.115f,.12f,1.15f);
            Span(head+Vector3.up*.15f,head+new Vector3(.09f,.235f,-.10f),.102f,.027f);
            for(int i=0;i<2;i++){
                int arm=(int)(i==0?Joint.ArmL:Joint.ArmR),leg=(int)(i==0?Joint.HipL:Joint.HipR);
                Span(points[arm],points[arm+1],.105f,.075f);Span(points[arm+1],points[arm+2],.077f,.061f);
                Span(points[leg],points[leg+1],.10f,.080f);Span(points[leg+1],points[leg+2],.078f,.063f);
                Span(points[leg+2],points[leg+2]+new Vector3(0,-.037f,.059f),.060f,.046f);
            }
            Span(At(Joint.Chest),At(Joint.Hem)+new Vector3(.05f,-.13f,-.06f),.19f,.14f,.72f);
            Span(At(Joint.Hem),At(Joint.Hem)+new Vector3(.16f,-.41f,-.15f),.15f,.04f);
            for(int i=0;i<Rings;i++){
                var s=sections[i];float y=bottom+height*i/(Rings-1);
                if(s.x>s.y)s=i==0?new Vector4(-.02f,.02f,0,.04f):sections[i-1];
                sections[i]=s;
                for(int j=0;j<Sectors;j++){
                    var c=circle[j];
                    vertices[i*Sectors+j]=new Vector3((s.x+s.y+c.x*(s.y-s.x))*.5f,y,(s.z+s.w+c.y*(s.w-s.z))*.5f);
                }
            }
            mesh.vertices=vertices;mesh.RecalculateNormals();mesh.RecalculateBounds();
        }
        internal void Reset(Vector3 position)
        {
            previous=position;
            nextSample=0;
            Clear();
        }
        internal void Clear()
        {
            // During scene unload the pose root and pooled renderers can disappear
            // before the equipment receives OnDisable. Hiding needs neither transform.
            if(disposed)return;
            foreach(var r in renderers)if(r && r.enabled)r.enabled=false;
        }
        internal void Draw(float now,bool emitting,Vector3 velocity)
        {
            if(disposed || !root)return;
            for(int i=0;i<renderers.Length;i++){
                var renderer=renderers[i];
                if(renderer && renderer.enabled && now>=ends[i])renderer.enabled=false;
            }
            if(!emitting || velocity.sqrMagnitude<1.44f || now<nextSample || (root.position-previous).sqrMagnitude<.16f)return;
            previous=root.position;nextSample=now+.14f;
            int sample=slot;slot=1-slot;
            var r=renderers[sample];var mesh=meshes[sample];
            if(!r || !mesh)return;
            Capture(mesh);
            r.transform.SetPositionAndRotation(root.position,root.rotation);
            block.SetFloat(Birth,now);block.SetVector(Drift,velocity*.024f);
            r.SetPropertyBlock(block);r.enabled=true;ends[sample]=now+Lifetime;
        }
        internal void Dispose()
        {
            if(disposed)return;
            disposed=true;
            for(int i=0;i<meshes.Length;i++){
                if(nodes[i])Object.Destroy(nodes[i]);
                if(meshes[i])Object.Destroy(meshes[i]);
            }
            if(material)Object.Destroy(material);
        }
    }
}
