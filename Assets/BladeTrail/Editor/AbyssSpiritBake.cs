using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Bake the spirit on the original skeleton. Keep the original void, eyes, jewel and mantle.
public static class AbyssSpiritBake
{
    const string Folder="Assets/BladeTrail/Jobs/Rogue/";
    const string Prefab=Folder+"Resources/ShadowAssassin/AbyssRevenant.prefab";
    const string Output=Folder+"Models/AbyssSpirit.asset";

    public static string Build()
    {
        var root=PrefabUtility.LoadPrefabContents(Prefab);
        try {
            var skin=root.GetComponent<SkinnedMeshRenderer>();
            var source=AssetDatabase.LoadAssetAtPath<Mesh>(Folder+"Models/AbyssRegalia.asset");
            var geometry=new Geometry(source,skin.bones);
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(Output);
            if(!mesh){mesh=new Mesh{name="Abyss • living shadow"};AssetDatabase.CreateAsset(mesh,Output);}
            geometry.Write(mesh);skin.sharedMesh=mesh;EditorUtility.SetDirty(mesh);
            PrefabUtility.SaveAsPrefabAsset(root,Prefab);
            AssetDatabase.SaveAssetIfDirty(mesh);
            return mesh.vertexCount+" vertices, "+mesh.triangles.Length/3+" triangles";
        }finally{PrefabUtility.UnloadPrefabContents(root);}
    }
    sealed class Geometry
    {
        readonly List<Vector3> pos=new List<Vector3>();
        readonly List<Color32> colors=new List<Color32>();
        readonly List<Vector2> uv=new List<Vector2>(),finish=new List<Vector2>(),train=new List<Vector2>(),mist=new List<Vector2>();
        readonly List<BoneWeight> weights=new List<BoneWeight>();
        readonly List<int> triangles=new List<int>();
        readonly Dictionary<string,int> bone=new Dictionary<string,int>();
        readonly Matrix4x4[] bind;
        static readonly Color32 Ink=new Color32(47,27,69,255);

        internal Geometry(Mesh source,Transform[] rig)
        {
            bind=source.bindposes;
            for(int i=0;i<rig.Length;i++)bone.Add(rig[i].name,i);
            KeepRegalia(source);
            // One continuous waist, sternum, throat. Ring widths follow the old
            // gambeson, but flow smoothly through the interlocking armor joints.
            Body();
            foreach(string side in new[]{"L","R"}){
                Limb("Arm"+side,"Elbow"+side,"Wrist"+side,false);
                Limb("Hip"+side,"Knee"+side,"Ankle"+side,true);
            }
            for(int i=0;i<9;i++)Veil(i);
        }
        void KeepRegalia(Mesh src)
        {
            var p=src.vertices;var w=src.boneWeights;var u=src.uv;var f=src.uv2;var t=src.uv3;var c=src.colors32;
            var index=src.triangles;var remap=new int[p.Length];Array.Fill(remap,-1);
            int head=bone["Head"],chest=bone["Chest"],cape=bone["Cape"],tail=bone["Train"],hem=bone["Hem"];
            float hoodLow=float.PositiveInfinity,hoodHigh=float.NegativeInfinity;
            for(int i=0;i<index.Length;i+=3){
                int first=index[i],a=w[first].boneIndex0,b=w[first].boneIndex1;
                if(a==head)for(int k=0;k<3;k++){
                    float y=p[index[i+k]].y;hoodLow=Mathf.Min(hoodLow,y);hoodHigh=Mathf.Max(hoodHigh,y);
                }
                bool face=a==head && (f[first].x<.009f || f[first].y>.5f);
                bool cloak=a==cape || a==tail || a==hem || (a==chest && b==cape);
                bool stone=a==chest;
                for(int k=0;stone && k<3;k++){
                    var v=p[index[i+k]];stone=Mathf.Abs(v.x)<.050f && v.y>1.35f && v.y<1.508f && v.z>.145f;
                }
                if(!face && !cloak && !stone)continue;
                for(int k=0;k<3;k++){
                    int j=index[i+k];
                    if(remap[j]<0){
                        float loose=cloak?Mathf.Clamp01((1.56f-p[j].y)*.82f):0;
                        remap[j]=Vertex(p[j],w[j],u[j],f[j],t[j],new Vector2(loose,cloak?.28f:0),c[j]);
                    }
                    triangles.Add(remap[j]);
                }
            }
            Hood(head,hoodLow,hoodHigh);
        }
        int Vertex(Vector3 p,BoneWeight w,Vector2 map,Vector2 response,Vector2 flutter,Vector2 vapor,Color32 tint)
        {
            int n=pos.Count;pos.Add(p);weights.Add(w);uv.Add(map);finish.Add(response);train.Add(flutter);mist.Add(vapor);colors.Add(tint);return n;
        }
        int Smoke(Vector3 p,BoneWeight w,float u,float v,float loose,float edge,float core=0)
        {
            var tint=Ink;tint.a=(byte)Mathf.RoundToInt(255*(1-Mathf.Clamp01(core)));
            return Vertex(p,w,new Vector2(u,v),new Vector2(.12f,0),Vector2.zero,new Vector2(loose,edge),tint);
        }
        Vector3 Rest(int id)=>bind[id].inverse.MultiplyPoint3x4(Vector3.zero);
        static BoneWeight Blend(int a,int b,float t)=>new BoneWeight{boneIndex0=a,boneIndex1=b,weight0=1-t,weight1=t};
        void Join(int start,int count,bool closed)
        {
            for(int j=0;j<(closed?count:count-1);j++){
                int k=(j+1)%count,lo=start+j,n=start+k;
                triangles.Add(lo);triangles.Add(n);triangles.Add(lo+count);
                triangles.Add(n);triangles.Add(n+count);triangles.Add(lo+count);
            }
        }
        static Vector3 CowlPoint(float angle,float t)
        {
            float x=Mathf.Sin(angle),y=Mathf.Cos(angle);
            float brow=Mathf.Max(0,y),jaw=Mathf.Max(0,-y);
            float arch=Mathf.Sin(Mathf.PI*t),dome=.006f+.994f*Mathf.Cos(t*Mathf.PI*.5f);
            float fold=arch*(.055f*Mathf.Cos(4*angle+4.6f*t)+.031f*Mathf.Cos(7*angle-3*t));
            float radius=dome*(1+.28f*arch+fold);
            float opening=.102f+.019f*Mathf.Pow(brow,4)-.055f*jaw-.024f*Mathf.Abs(x);
            return new Vector3(.107f*x*(1-.29f*brow+.17f*jaw)*radius+.064f*t*t,
                1.667f+(.104f*y+.010f*Mathf.Pow(brow,9))*dome*(1+.18f*arch+fold)
                    +.021f*arch-.041f*t*t,
                Mathf.Lerp(opening,.083f,t)-.248f*Mathf.Sin(t*Mathf.PI*.5f)-.024f*t*t+.012f*arch*fold);
        }
        void Hood(int head,float low,float high)
        {
            const int sides=32,rows=15;
            int first=pos.Count;var skin=Blend(head,head,0);
            // The first inset ring rolls the opening back into the black face.
            for(int i=-1;i<=rows;i++){
                float t=Mathf.Max(0,i)/(float)rows;
                float tip=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.62f,1,t));
                int start=pos.Count;
                for(int j=0;j<sides;j++){
                    float u=j/(float)sides,angle=u*Mathf.PI*2;
                    var p=CowlPoint(angle,t);
                    if(i<0){p.x*=.93f;p.y=Mathf.Lerp(1.667f,p.y,.94f);p.z-=.009f;}
                    float crease=Mathf.Sin(Mathf.PI*t)*(.70f*Mathf.Cos(4*angle+4.6f*t)
                        +.30f*Mathf.Cos(7*angle-3*t));
                    Vertex(p,skin,new Vector2(u,t),new Vector2(.12f,-tip),new Vector2(crease,-1),
                        new Vector2(.09f+.48f*tip,.08f+.35f*tip),Ink);
                }
                if(i>=0)Join(start-sides,sides,true);
            }
            // Split the trailing fold into three narrowing, feathered strips on the same draw.
            for(int strand=0;strand<3;strand++){
                float angle=(strand-1)*1.95f+.35f;
                var basePoint=CowlPoint(angle,.79f);
                for(int j=0;j<=8;j++){
                    float t=j/8f,width=(.015f+.003f*strand)*(1-t);
                    var p=basePoint+new Vector3((.045f+.017f*strand)*t,
                        -.041f*t+.017f*Mathf.Sin(t*4.6f+strand)*t,-(.087f+.019f*strand)*t);
                    int start=pos.Count;
                    for(int k=-1;k<=1;k++){
                        var edge=p+new Vector3(.48f*width*k,.86f*width*k,0);
                        Vertex(edge,skin,new Vector2((k+1)*.5f,t),new Vector2(.12f,-(.38f+.62f*t)),
                            Vector2.zero,new Vector2(.34f+.60f*t,1.02f+.68f*Mathf.Abs(k)+.22f*t),Ink);
                    }
                    if(j>0)Join(start-3,3,false);
                }
            }
            // Preserve the authored head height and face alignment while rounding the crown.
            const float eyeLine=1.68f;
            float top=eyeLine,bottom=eyeLine;
            for(int i=first;i<pos.Count;i++){top=Mathf.Max(top,pos[i].y);bottom=Mathf.Min(bottom,pos[i].y);}
            for(int i=first;i<pos.Count;i++){
                var p=pos[i];p.y=eyeLine+(p.y-eyeLine)*(p.y>eyeLine?(high-eyeLine)/(top-eyeLine):(low-eyeLine)/(bottom-eyeLine));
                pos[i]=p;
            }
        }
        void Body()
        {
            const int rows=18,sides=32;
            int pelvis=bone["Pelvis"],spine=bone["Spine"],chest=bone["Chest"];
            for(int i=0;i<=rows;i++){
                float v=i/(float)rows,y=Mathf.Lerp(.76f,1.58f,v);
                float hip=Mathf.Exp(-Mathf.Pow((y-.88f)/.135f,2));
                float shoulder=Mathf.Exp(-Mathf.Pow((y-1.41f)/.135f,2));
                float w=(.128f+.034f*hip+.087f*shoulder)*Mathf.Lerp(1,.62f,Mathf.InverseLerp(1.46f,1.58f,y));
                var skin=y<1.15f?Blend(pelvis,spine,Mathf.InverseLerp(.92f,1.13f,y)):Blend(spine,chest,Mathf.InverseLerp(1.15f,1.32f,y));
                int start=pos.Count;
                for(int j=0;j<sides;j++){
                    float u=j/(float)sides,a=u*Mathf.PI*2;
                    float fold=1+.055f*Mathf.Sin(3*a+v*5)+.023f*Mathf.Sin(5*a-v*8);
                    float core=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.91f,1.20f,y));
                    Smoke(new Vector3(w*Mathf.Sin(a)*fold,y,(.089f+.030f*shoulder)*Mathf.Cos(a)*fold),skin,u,v,.12f,.08f,core);
                }
                if(i>0)Join(start-sides,sides,true);
            }
        }
        void Limb(string top,string hinge,string tip,bool leg)
        {
            const int sides=16;
            int rows=leg?20:26;
            int a=bone[top],b=bone[hinge],c=bone[tip];var hi=Rest(a);var mid=Rest(b);var low=Rest(c);
            var end=low+new Vector3(0,-.073f,.065f);
            for(int i=0;i<=rows;i++){
                float v=leg?i/(float)rows:i<=18?.88f*i/18:.88f+.12f*(i-18)/8;
                float palm=Mathf.InverseLerp(.88f,1,v);
                Vector3 centre;BoneWeight skin;
                if(v<.48f){centre=Vector3.Lerp(hi,mid,v/.48f);skin=Blend(a,b,Mathf.InverseLerp(.34f,.56f,v));}
                else if(v<.88f){centre=Vector3.Lerp(mid,low,(v-.48f)/.40f);skin=v<.56f?Blend(a,b,Mathf.InverseLerp(.34f,.56f,v)):Blend(b,c,Mathf.InverseLerp(.79f,.94f,v));}
                else{centre=Vector3.Lerp(low,end,(v-.88f)/.12f);skin=Blend(b,c,Mathf.InverseLerp(.79f,.94f,v));}
                float radius=(leg?.098f:.080f)*Mathf.Lerp(1,.49f,v)*Mathf.Lerp(1,.08f,Mathf.InverseLerp(.83f,1,v));
                radius*=1+.095f*Mathf.Sin(3*v*Mathf.PI);
                float depth=radius*.92f,lockGrip=0;
                if(!leg){
                    lockGrip=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.53f,.87f,v));
                    if(v>=.56f)skin=Blend(b,c,Mathf.InverseLerp(.77f,.88f,v));
                    if(v>=.88f){
                        // RogueDoublePose places the hilt pivot at wrist + (0,-.063,.029).
                        // The closed fist surrounds that point in wrist space at every blade angle.
                        centre=low+new Vector3(0,-.116f*palm,.029f*Mathf.Min(1,palm/.54f)+.006f*palm*palm);
                        float knuckles=Mathf.Sin(Mathf.PI*palm),endT=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.67f,1,palm));
                        radius=.036f+.016f*knuckles-.032f*endT;depth=.034f+.010f*knuckles-.031f*endT;
                    }else{radius=Mathf.Lerp(radius,.036f,lockGrip);depth=Mathf.Lerp(depth,.034f,lockGrip);}
                }
                int start=pos.Count;
                for(int j=0;j<sides;j++){
                    float u=j/(float)sides,angle=-u*Mathf.PI*2;float fold=1+.065f*Mathf.Sin(3*angle+7*v);
                    float thumb=Mathf.Max(0,-Mathf.Sign(low.x)*Mathf.Sin(angle));
                    float pad=.014f*thumb*thumb*Mathf.Sin(palm*Mathf.PI);
                    Smoke(centre+new Vector3(Mathf.Sin(angle)*(radius+pad)*fold,0,Mathf.Cos(angle)*depth*fold),
                        skin,u,v,leg?.22f+.75f*v*v:Mathf.Lerp(.2f+.17f*v,-1,lockGrip),.12f,lockGrip);
                }
                if(i>0)Join(start-sides,sides,true);
                if(!leg && i==rows){
                    for(int j=1;j<sides-1;j++){triangles.Add(start);triangles.Add(start+j);triangles.Add(start+j+1);}
                }
            }
        }
        void Veil(int strand)
        {
            const int rows=20,width=7;
            float phase=strand*.91f,theta=(strand-4)*.63f;
            int pelvis=bone["Pelvis"],chest=bone["Chest"],spine=bone["Spine"];
            int hip=bone[Mathf.Sin(theta)<0?"HipL":"HipR"];
            for(int i=0;i<=rows;i++){
                float t=i/(float)rows,y=1.46f-t*(1.02f+.21f*Mathf.Sin(phase));
                var skin=y>1.10f?Blend(spine,chest,Mathf.InverseLerp(1.10f,1.34f,y)):
                    y>.92f?Blend(pelvis,spine,Mathf.InverseLerp(.92f,1.10f,y)):Blend(pelvis,hip,.67f*Mathf.Clamp01((.92f-y)*2));
                float twist=theta+.90f*t+.28f*Mathf.Sin(5*t+phase);
                int start=pos.Count;
                for(int j=0;j<width;j++){
                    float u=j/(float)(width-1),f=2*u-1,a=twist+f*(.24f+.05f*Mathf.Sin(t*4+phase))*(1-t*t);
                    float chestWidth=Mathf.Exp(-Mathf.Pow((y-1.40f)/.15f,2));
                    float spread=.15f+.054f*chestWidth+.082f*t*t;
                    var p=new Vector3(Mathf.Sin(a)*spread,y,Mathf.Cos(a)*(.115f+.02f*chestWidth+.04f*t));
                    p.x+=.071f*t*t*Mathf.Sin(phase+6*t);p.z-=.10f*t*t;
                    // Values above one mark a free-standing mist sheet. It can
                    // tint the core behind it without cutting a hole in its depth.
                    Smoke(p,skin,u,t,.35f+.61f*t,1.04f+Mathf.Abs(f)*.86f);
                }
                if(i>0)Join(start-width,width,false);
            }
        }
        internal void Write(Mesh mesh)
        {
            mesh.Clear(false);mesh.SetVertices(pos);mesh.SetUVs(0,uv);mesh.SetUVs(1,finish);mesh.SetUVs(2,train);mesh.SetUVs(3,mist);
            mesh.SetColors(colors);mesh.SetTriangles(triangles,0);mesh.bindposes=bind;mesh.boneWeights=weights.ToArray();
            mesh.RecalculateNormals();mesh.RecalculateBounds();
        }
    }
}
