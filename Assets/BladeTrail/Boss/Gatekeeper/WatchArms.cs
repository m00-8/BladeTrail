using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    // Low-poly bladed polearm and fluted heraldic shield, both baked into the company asset.
    public static class WatchArms
    {
        public static void Build(Mesh mesh,bool shield)
        {
            var v=new List<Vector3>();var ix=new List<int>();var c=new List<Color>();var uv=new List<Vector2>();
            var steel=new Color(.44f,.54f,.63f,0);var brass=new Color(.64f,.47f,.28f,0);var shaft=new Color(.20f,.12f,.12f,0);
            void Tri(Vector3 a,Vector3 b,Vector3 d,Color col){
                int k=v.Count;v.Add(a);v.Add(b);v.Add(d);for(int j=0;j<3;j++){c.Add(col);uv.Add(new Vector2(.875f,.25f));ix.Add(k+j);}
            }
            if(shield){
                Vector3 centre=new Vector3(0,.05f,.106f);
                var rim=new[]{new Vector3(0,.5f,0),new Vector3(.29f,.32f,0),new Vector3(.28f,-.09f,0),new Vector3(.16f,-.36f,0),new Vector3(0,-.56f,0),new Vector3(-.16f,-.36f,0),new Vector3(-.28f,-.09f,0),new Vector3(-.29f,.32f,0)};
                for(int i=0;i<rim.Length;i++){
                    var a=rim[i];var b=rim[(i+1)%rim.Length];Tri(centre,b*.89f,a*.89f,steel);Tri(a*.89f,b*.89f,b,brass);Tri(b,a,a*.89f,brass);Tri(-centre,a,b,shaft);
                }
            }else{
                float[] h={-.74f,-.70f,.74f,.81f,.87f,1.01f,1.48f};float[] radius={.04f,.032f,.032f,.081f,.038f,.105f,.002f};
                for(int i=0;i<h.Length-1;i++)for(int j=0;j<8;j++){
                    Vector3 P(int n,int a){float t=a*Mathf.PI*.25f;return new Vector3(radius[n]*Mathf.Cos(t),h[n],radius[n]*Mathf.Sin(t)*(n>=5?.34f:1));}
                    var col=i==1?shaft:i>=4?steel:brass;Tri(P(i,j),P(i+1,j),P(i+1,j+1),col);Tri(P(i,j),P(i+1,j+1),P(i,j+1),col);
                }
            }
            mesh.Clear();mesh.SetVertices(v);mesh.SetColors(c);mesh.SetUVs(0,uv);mesh.SetTriangles(ix,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
        }
    }
}

