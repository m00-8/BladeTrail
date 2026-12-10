using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail.Editors
{
    internal static class CourtGauntletBake
    {
        // In the grip frame the wrapped haft runs on Z, and positive Y points from wrist to fingers.
        public static void Fill(Mesh mesh,bool crimson)
        {
            var v=new List<Vector3>();var ix=new List<int>();var colors=new List<Color>();var normals=new List<Vector3>();var uv=new List<Vector2>();
            var plate=crimson?new Color(.39f,.11f,.145f,0):new Color(.46f,.53f,.62f,0);
            var lip=crimson?new Color(.69f,.32f,.23f,0):new Color(.69f,.52f,.30f,0);
            var mail=new Color(.095f,.085f,.107f,0);
            void Link(Vector3 a,Vector3 b,float ra,float rb,float flat,Color color){
                Vector3 axis=(b-a).normalized;
                Vector3 side=Vector3.ProjectOnPlane(Vector3.forward,axis);
                if(side.sqrMagnitude<.01f)side=Vector3.ProjectOnPlane(Vector3.right,axis);
                side.Normalize();var other=Vector3.Cross(axis,side);const int sides=10;
                int start=v.Count;
                for(int k=0;k<4;k++){
                    float t=k==0?0:k==1?.17f:k==2?.83f:1;
                    float r=Mathf.Lerp(ra,rb,t)*(k==0||k==3?.85f:1);
                    for(int j=0;j<sides;j++){
                        float ang=j*Mathf.PI*2/sides;var n=side*Mathf.Cos(ang)*flat+other*Mathf.Sin(ang);
                        v.Add(Vector3.Lerp(a,b,t)+n*r);normals.Add((n.normalized+axis*(k==0?-.35f:k==3?.35f:0)).normalized);
                        colors.Add(color);uv.Add(new Vector2(.875f,.25f));
                        if(k==3)continue;
                        int n0=start+k*sides+j,n1=start+k*sides+(j+1)%sides;
                        ix.Add(n0);ix.Add(n1);ix.Add(n0+sides);ix.Add(n1);ix.Add(n1+sides);ix.Add(n0+sides);
                    }
                }
                for(int j=1;j<sides-1;j++){ix.Add(start);ix.Add(start+j+1);ix.Add(start+j);ix.Add(start+3*sides);ix.Add(start+3*sides+j);ix.Add(start+3*sides+j+1);}
            }
            // Articulated vambrace behind the knuckles with a chased brass lip.
            Link(new Vector3(.018f,-.109f,.019f),new Vector3(.025f,-.051f,.004f),.042f,.047f,1.25f,plate);
            Link(new Vector3(.024f,-.068f,.007f),new Vector3(.026f,-.060f,.006f),.046f,.049f,1.3f,lip);
            Link(new Vector3(.035f,-.063f,.005f),new Vector3(.049f,.016f,0),.040f,.038f,1.94f,mail);
            Link(new Vector3(.049f,-.058f,.004f),new Vector3(.057f,.004f,0),.033f,.032f,2.06f,plate);
            for(int j=0;j<4;j++){
                float z=(j-1.5f)*.035f;float scale=1-j*.048f;
                var chain=new[]{new Vector3(.046f,-.029f,z),new Vector3(.053f,.008f,z),new Vector3(.035f,.039f,z),
                    new Vector3(.004f,.046f,z),new Vector3(-.025f,.037f,z),new Vector3(-.038f,.014f,z),new Vector3(-.037f,-.008f,z)};
                for(int k=0;k<chain.Length-1;k++){
                    var a=chain[k];var b=chain[k+1];float radius=(.019f-.0013f*k)*scale;
                    Link(a,b,radius,radius*.95f,.88f,mail);
                    bool tip=k==chain.Length-2;
                    Link(Vector3.Lerp(a,b,.04f),Vector3.Lerp(a,b,tip?1:.86f),radius*1.13f,radius*(tip?1.12f:1.04f),.91f,plate);
                    if(k==1)Link(Vector3.Lerp(a,b,.08f),Vector3.Lerp(a,b,.19f),radius*1.16f,radius*1.16f,.91f,lip);
                }
            }
            for(int side=-1;side<=1;side+=2){
                float z=side*.041f;Link(new Vector3(.059f,-.056f,z),new Vector3(.07f,-.029f,z),.005f,.006f,1,lip);
            }
            var thumb=new[]{new Vector3(.013f,-.061f,-.052f),new Vector3(-.022f,-.048f,-.066f),new Vector3(-.047f,-.023f,-.047f),new Vector3(-.047f,-.007f,-.017f)};
            for(int k=0;k<3;k++){Link(thumb[k],thumb[k+1],.022f,.018f,.9f,mail);Link(thumb[k],Vector3.Lerp(thumb[k],thumb[k+1],.86f),.023f,.019f,.94f,plate);}
            mesh.Clear();mesh.SetVertices(v);mesh.SetColors(colors);mesh.SetNormals(normals);mesh.SetUVs(0,uv);mesh.SetTriangles(ix,0);mesh.RecalculateBounds();
        }
    }
}

