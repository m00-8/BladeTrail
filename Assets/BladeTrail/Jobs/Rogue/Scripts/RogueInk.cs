using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    // One world-space draw for the weapon's translucent strokes, motes and seals.
    // The slash ribbons have real depth and keep the same orientation in both eyes.
    internal sealed class RogueInk
    {
        internal enum Mark { Smoke, Crystal, Glint, Seal, Venom, Fangs, Knife, Edge, Vapor }
        struct Wisp
        {
            public Mark mark;
            public Vector3 start, velocity;
            public float birth, life, size, angle, spin;
            public Color color;
        }
        readonly Wisp[] pool=new Wisp[128];
        int next;
        readonly List<Vector3> vertices=new List<Vector3>(1280);
        readonly List<Color32> colors=new List<Color32>(1280);
        readonly List<Vector2> uvs=new List<Vector2>(1280);
        readonly List<int> triangles=new List<int>(2600);
        readonly Mesh mesh;
        readonly Material paper;
        readonly GameObject root;
        readonly MeshRenderer renderer;
        Vector3 right=Vector3.right, up=Vector3.up;
        static readonly Color Mist=new Color(.55f,.44f,.82f,.58f);
        static readonly Color Mint=new Color(.66f,1,.8f,1);
        static readonly Color Pearl=new Color(1,.91f,1,1);
        internal RogueInk()
        {
            root=new GameObject("Nightthorn • ink");
            mesh=new Mesh {name="Nightthorn strokes"};mesh.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh=mesh;
            paper=new Material(Resources.Load<Shader>("ShadowAssassin/Apparition"));
            paper.mainTexture=Resources.Load<Texture2D>("ShadowAssassin/Apparitions");
            paper.SetTexture("_Vapor",Resources.Load<Texture2D>("ShadowAssassin/SpiritFlow"));
            renderer=root.AddComponent<MeshRenderer>();renderer.sharedMaterial=paper;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.enabled=false;
        }
        public void Begin(Transform view)
        {
            vertices.Clear();colors.Clear();uvs.Clear();triangles.Clear();
            if(view){right=view.right;up=view.up;}
            DrawWisps(Time.time,true);
        }
        static Vector2 UV(Mark tile,float u,float v)
        {
            if(tile==Mark.Vapor)return new Vector2(2+u,v);
            int cell=(int)tile;
            return new Vector2(((cell%4)+.009f+.982f*u)*.25f,(1-cell/4+.009f+.982f*v)*.5f);
        }
        void Vertex(Vector3 p,Mark mark,float u,float v,Color color)
        {
            vertices.Add(p);uvs.Add(UV(mark,u,v));colors.Add(color);
        }
        void Quad(int n)
        {
            triangles.Add(n);triangles.Add(n+1);triangles.Add(n+2);
            triangles.Add(n+2);triangles.Add(n+1);triangles.Add(n+3);
        }
        public void Card(Mark mark,Vector3 pos,Vector3 x,Vector3 y,Color tint)
        {
            int n=vertices.Count;
            Vertex(pos-x-y,mark,0,0,tint);Vertex(pos+x-y,mark,1,0,tint);
            Vertex(pos-x+y,mark,0,1,tint);Vertex(pos+x+y,mark,1,1,tint);Quad(n);
        }
        public void Stamp(Mark mark,Vector3 p,float width,float height,float angle,Color color)
        {
            float a=angle*Mathf.Deg2Rad,c=Mathf.Cos(a),s=Mathf.Sin(a);
            Card(mark,p,(right*c+up*s)*width,(up*c-right*s)*height,color);
        }
        internal void GroundShadow(Vector3 foot,Quaternion facing,float opacity)
        {
            var centre=foot+Vector3.up*.006f;
            int first=vertices.Count;
            Vertex(centre,Mark.Glint,.5f,.5f,new Color(.045f,.025f,.075f,.37f*opacity));
            const int segments=12;
            for(int i=0;i<segments;i++)
            {
                float angle=i*(Mathf.PI*2/segments);
                var edge=facing*new Vector3(.35f*Mathf.Cos(angle),0,.24f*Mathf.Sin(angle));
                Vertex(centre+edge,Mark.Glint,.5f,.5f,Color.clear);
                triangles.Add(first);triangles.Add(first+1+i);triangles.Add(first+1+(i+1)%segments);
            }
        }
        internal static Vector3 Stroke(float t,float side)
        {
            float u=t*2-1,bow=1-u*u;
            return new Vector3(side*(u*.69f+.10f*bow),-u*.55f+.12f*bow,.22f*bow+.095f*side*u);
        }
        public void Crescent(Vector3 centre,Quaternion rotation,float side,float reach,float tail,float size,float alpha)
        {
            if(reach<=tail || alpha<=0)return;
            const int steps=20;
            int first=vertices.Count;
            for(int i=0;i<=steps;i++)
            {
                float f=i/(float)steps,t=Mathf.Lerp(tail,reach,f);
                Vector3 p=Stroke(t,side);
                float width=.135f*Mathf.Pow(Mathf.Max(0,Mathf.Sin(f*Mathf.PI)),.72f);
                Vector3 inner=p+new Vector3(-side*.56f,-.78f,-.48f)*width;
                Color col=new Color(1,1,1,alpha*Mathf.Clamp01(f*5+.1f));
                Vertex(centre+rotation*(p*size),Mark.Edge,t,1,col);
                Vertex(centre+rotation*(inner*size),Mark.Edge,t,0,col);
                if(i<steps)Quad(first+i*2);
            }
        }
        internal void Rift(Vector3 centre,Quaternion rotation,float width,float distance)
        {
            // Bow the wake behind a planar leading edge. Both diagonal edges are also the swept hit volumes.
            var forward=rotation*Vector3.forward;
            for(int edge=-1;edge<=1;edge+=2)
            {
                var along=rotation*new Vector3(edge,1,0);
                var normal=rotation*new Vector3(-edge,1,0).normalized;
                for(int layer=0;layer<3;layer++)
                {
                    int first=vertices.Count;
                    Color tint=layer==0?new Color(.20f,.055f,.34f,.85f):layer==1?new Color(.79f,.38f,1,.96f):new Color(1,.94f,1,.98f);
                    for(int i=0;i<=16;i++)
                    {
                        float u=i/16f,t=2*u-1;
                        float envelope=1-t*t;
                        float breadth=(layer==0?.20f:layer==1?.105f:.033f)*envelope;
                        var p=centre+along*(width*t)-forward*(layer==0?.13f:0);
                        var wake=forward*(layer==0?.52f:layer==1?.20f:.035f)*envelope;
                        Vertex(p+normal*breadth,Mark.Edge,u,.86f,tint);
                        Vertex(p-normal*breadth-wake,Mark.Edge,u,.22f,tint);
                        if(i<16)Quad(first+i*2);
                    }
                }
                for(int i=0;i<3;i++)
                {
                    float t=Mathf.Repeat(distance*.31f+i*.37f,1);
                    var p=centre+along*((t*2-1)*width)-forward*(.18f+i*.14f);
                    Stamp(Mark.Crystal,p,.037f+.016f*i,.09f,edge*(27+i*19),new Color(.84f,.49f,1,.82f));
                }
            }
            Stamp(Mark.Glint,centre,.24f,.19f,36,Color.white);
        }

        internal void EdgeSegment(RogueSwing.Blade a,RogueSwing.Blade b,float t0,float t1,float alpha)
        {
            int first=vertices.Count;
            var color=new Color(1,1,1,alpha*.88f);
            Vertex(a.tip,Mark.Edge,t0,1,color);
            Vertex(Vector3.Lerp(a.tip,a.grip,.1f+.20f*Mathf.Sin(t0*Mathf.PI)),Mark.Edge,t0,0,color);
            Vertex(b.tip,Mark.Edge,t1,1,color);
            Vertex(Vector3.Lerp(b.tip,b.grip,.1f+.20f*Mathf.Sin(t1*Mathf.PI)),Mark.Edge,t1,0,color);
            Quad(first);
        }
        void Spawn(Mark mark,Vector3 at,Vector3 velocity,float life,float size,float angle,float spin,Color color)
        {
            pool[next]=new Wisp {mark=mark,start=at,velocity=velocity,birth=Time.time,life=life,size=size,angle=angle,spin=spin,color=color};
            next=(next+1)%pool.Length;
        }
        internal void SpiritBreath(Vector3 foot,Quaternion facing,bool dispersing)
        {
            for(int i=0;i<7;i++){
                float a=i*2.39996f;
                var outward=facing*new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var tangent=Vector3.Cross(Vector3.up,outward);
                float height=.18f+(i%4)*.31f;
                var focus=foot+Vector3.up*height;
                float radius=dispersing?.13f:.56f;
                var drift=outward*(dispersing?.92f:-.88f)+tangent*.25f+Vector3.up*(dispersing?.43f:.19f);
                Spawn(Mark.Vapor,focus+outward*radius,drift,.63f+.025f*(i%3),.33f+.040f*(i%3),
                      i*53,dispersing?38:-33,new Color(.24f,.115f,.34f,.61f));
            }
        }
        internal void HemSmoke(Vector3 at,Vector3 drift)
        {
            Spawn(Mark.Vapor,at,drift+Vector3.up*.17f,.69f,.28f,next*57,22,new Color(.19f,.082f,.29f,.51f));
        }
        internal void SpiritStreams(Vector3 foot,Quaternion facing,Vector3 velocity,float phase,bool leaving,float age)
        {
            // Feathered strips share the existing ink draw. The converging arcs
            // reverse into widening, rising streams during release.
            float loose=1-phase;
            float opacity=leaving?Mathf.Clamp01(phase*3):Mathf.Clamp01(age*8);
            int count=loose>.015f?5:2;
            for(int i=0;i<count;i++){
                int first=vertices.Count;
                float seed=i*2.40f;
                float sweep=seed+age*(leaving?2.4f:-1.8f);
                var baseTint=i%2==0?new Color(.20f,.096f,.30f):new Color(.33f,.16f,.44f);
                const int steps=13;
                for(int j=0;j<=steps;j++){
                    float u=j/(float)steps, taper=Mathf.Sin(Mathf.PI*u);
                    float theta=sweep+u*(2.1f+1.8f*loose);
                    float radius=(.10f+.16f*u)+loose*(.15f+.49f*u);
                    float y=.65f-.59f*u+.09f*Mathf.Sin(theta)+loose*(.24f+.20f*i+.32f*u);
                    var radial=facing*new Vector3(Mathf.Cos(theta),0,Mathf.Sin(theta));
                    var p=foot+radial*radius+Vector3.up*y-facing*Vector3.forward*(.15f*phase+u*.18f)-velocity*(.045f*u);
                    var span=(radial*.61f+Vector3.up*.67f)*((.049f+.058f*loose)*taper);
                    var tint=baseTint;tint.a=taper*opacity*(.21f+.24f*loose);
                    Vertex(p-span,Mark.Glint,.5f,.5f,Color.clear);
                    Vertex(p,Mark.Glint,.5f,.5f,tint);
                    Vertex(p+span,Mark.Glint,.5f,.5f,Color.clear);
                    if(j==0)continue;
                    int k=first+(j-1)*3;
                    for(int s=0;s<2;s++){
                        triangles.Add(k+s);triangles.Add(k+s+1);triangles.Add(k+s+3);
                        triangles.Add(k+s+3);triangles.Add(k+s+1);triangles.Add(k+s+4);
                    }
                }
            }
        }
        public void Fog(Vector3 at,float radius,int count)
        {
            for(int i=0;i<count;i++)
            {
                float a=i*2.4f+next*.7f;
                var v=new Vector3(Mathf.Cos(a),.35f+(i%4)*.21f,Mathf.Sin(a));
                Spawn(Mark.Smoke,at+v*radius*.32f,v*radius*.88f,.42f+.05f*(i%4),radius*(.64f+.1f*(i%3)),i*63,38-i*9,Mist);
            }
        }
        public void Ghost(Vector3 p,Quaternion turn)
        {
            Vector3 axis=turn*Vector3.up;
            float angle=Mathf.Atan2(-Vector3.Dot(axis,right),Vector3.Dot(axis,up))*Mathf.Rad2Deg;
            Spawn(Mark.Knife,p,Vector3.up*.06f,.28f,.23f,angle,8,new Color(.65f,.38f,.95f,.66f));
        }
        public void Burst(Vector3 p,bool venom,bool strong)
        {
            if(venom)Spawn(Mark.Venom,p,Vector3.up*.12f,.22f,strong?.24f:.16f,18,-16,Mint);
            else Spawn(Mark.Glint,p,Vector3.zero,.20f,strong?.42f:.28f,37,25,Pearl);
            int count=strong?9:5;
            for(int i=0;i<count;i++)
            {
                float a=2.4f*i+next*.61f;
                Vector3 dir=(right*Mathf.Cos(a)+up*Mathf.Sin(a)+Vector3.Cross(right,up)*(.25f*Mathf.Cos(a*2))).normalized;
                Spawn(venom?Mark.Venom:Mark.Crystal,p+dir*.035f,dir*(.7f+.25f*(i%3)),.31f+.05f*(i%4),
                    (venom?.105f:.081f)*(1+.18f*(i%3)),a*Mathf.Rad2Deg,75-i*20,venom?Mint:Pearl);
            }
            if(venom && strong)Spawn(Mark.Fangs,p+up*.16f,up*.24f,.65f,.32f,0,0,Color.white);
        }
        void DrawWisps(float now,bool fog)
        {
            for(int i=0;i<pool.Length;i++)
            {
                var w=pool[i];float age=now-w.birth;
                if(w.life<=0 || age<0 || age>=w.life)continue;
                float t=age/w.life;
                bool smoke=w.mark==Mark.Smoke || w.mark==Mark.Vapor;
                if(smoke!=fog)continue;
                Vector3 pos=w.start+w.velocity*(age*(1-.28f*t));
                if(w.mark==Mark.Crystal)pos.y-=age*age*.82f;
                float size=w.size*(smoke?.62f+t:1-.44f*t);
                Color col=w.color;col.a*=1-t*t;
                Stamp(w.mark,pos,size,size,w.angle+age*w.spin,col);
            }
        }
        public bool End(float now)
        {
            DrawWisps(now,false);
            bool visible=vertices.Count>0;
            if(renderer.enabled!=visible)renderer.enabled=visible;
            if(!visible)return false;
            mesh.Clear(false);mesh.SetVertices(vertices);mesh.SetUVs(0,uvs);mesh.SetColors(colors);mesh.SetTriangles(triangles,0,true);
            return true;
        }
        public void Clear()
        {
            System.Array.Clear(pool,0,pool.Length);if(renderer)renderer.enabled=false;
        }
        public void Dispose()
        {
            Object.Destroy(root);Object.Destroy(mesh);Object.Destroy(paper);
        }
    }
}
