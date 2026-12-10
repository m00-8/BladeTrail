using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    internal enum VeilForm { Crescent, Corona, Vortex, Fountain, Lance, Scar, Rune, Halo, Splinters }
    internal static class RoyalVeilMeshes
    {
        public static Mesh Build(VeilForm form)
        {
            var verts=new List<Vector3>();var uv=new List<Vector2>();var colors=new List<Color>();var tris=new List<int>();
            Vector3 Rad(float a,float r,float y)=>new Vector3(Mathf.Sin(a)*r,y,Mathf.Cos(a)*r);
            // Four transverse samples give a smoky outer fringe, a hot filament and a soft inner edge.
            void Ribbon(int steps,Func<float,float,Vector3> point,float repeats,float endTaper,bool filament=true){
                int k=verts.Count;float[] cuts={0,.29f,.61f,1};
                for(int i=0;i<=steps;i++){
                    float t=(float)i/steps;float fade=endTaper<=0?1:Mathf.Clamp01(Mathf.Min(t,1-t)/endTaper);
                    for(int j=0;j<4;j++){
                        float u=cuts[j];verts.Add(point(t,u));uv.Add(new Vector2(t*repeats,u));
                        var core=filament&&j==2?1f:.03f;colors.Add(new Color(core,0,0,fade*(j==0||j==3?0:j==1?.57f:1)));
                    }
                    if(i==steps)continue;
                    for(int j=0;j<3;j++){int a=k+i*4+j;tris.Add(a);tris.Add(a+1);tris.Add(a+4);tris.Add(a+1);tris.Add(a+5);tris.Add(a+4);}
                }
            }
            switch(form){
            case VeilForm.Crescent:
                // Curved blade of light with parallel slivers peeling off its wake.
                for(int j=0;j<4;j++){int band=j;
                    Ribbon(64,(t,u)=>{
                        float a=(t-.5f)*2.67f;float s=Mathf.Sin(t*Mathf.PI);
                        float radius=1.03f+(u-.5f)*(band==0?.48f:.09f)*s-band*.12f+.025f*Mathf.Sin(t*16+band);
                        return new Vector3(Mathf.Sin(a)*radius,(.28f+t*.35f+(u-.5f)*.57f*s+band*.045f)*s,(Mathf.Cos(a)*radius-.45f)*.78f-band*.095f);
                    },2.8f,.16f);}
                break;
            case VeilForm.Corona:
                Ribbon(96,(t,u)=>Rad(t*Mathf.PI*2,.85f+.15f*u,.075f+Mathf.Sin(t*37)*.014f),6,0);
                Ribbon(96,(t,u)=>Rad(t*Mathf.PI*2,1+.038f*Mathf.Sin(44*t),u*(.45f+.47f*Mathf.Pow(Mathf.Sin(t*11*Mathf.PI),2))),6,0);
                for(int j=0;j<16;j++){int s=j;Ribbon(8,(t,u)=>Rad((s+t*.65f)*Mathf.PI/8,.95f+t*.21f,.11f+Mathf.Sin(t*Mathf.PI)*(.36f+u*.41f)),1,.15f);}
                break;
            case VeilForm.Vortex:
            case VeilForm.Fountain:
                for(int j=0;j<(form==VeilForm.Vortex?7:9);j++){int s=j;
                    Ribbon(26,(t,u)=>{float taper=Mathf.Sin(t*Mathf.PI);float a=s*2.39996f+t*(form==VeilForm.Vortex?5.8f:1.8f)+.15f*Mathf.Sin(t*8+s);
                        float r=form==VeilForm.Vortex?.35f+.64f*taper:.16f+.56f*t+.20f*Mathf.Sin(t*4+s);
                        return Rad(a+(u-.5f)*(.62f+.35f*taper),r+(u-.5f)*.19f,t*(.65f+.35f*Mathf.Abs(Mathf.Cos(s*1.4f))));
                    },2.2f,.15f,form==VeilForm.Fountain);}
                break;
            case VeilForm.Lance:
                for(int j=0;j<4;j++){int s=j;Ribbon(14,(t,u)=>Rad(s*.5f*Mathf.PI+(u-.5f)*1.3f+t*.7f,.01f+Mathf.Sin(Mathf.PI*t)*(.48f+.44f*u),t),1.2f,.14f);}
                break;
            case VeilForm.Scar:
                for(int j=0;j<5;j++){int s=j;Ribbon(36,(t,u)=>new Vector3((u-.5f)*(.3f+.45f*Mathf.Sin(Mathf.PI*t))+.21f*Mathf.Sin(t*38+s)+(s-2)*.17f,
                    .02f+Mathf.Sin(t*19+s)*.014f+(s==0?u*.27f:0),t),5,.09f);}
                break;
            case VeilForm.Rune:
            case VeilForm.Halo:
                foreach(float r in new[]{.59f,.87f,1f})Ribbon(96,(t,u)=>Rad(t*2*Mathf.PI,r+(u-.5f)*(r==1?.062f:.032f),0),6,0);
                for(int i=0;i<16;i++){int s=i;
                    Ribbon(12,(t,u)=>Rad((s+t*.78f)*Mathf.PI/8,.68f+.116f*Mathf.Sin(t*Mathf.PI*2)+(u-.5f)*.055f,.007f),1,.08f);
                    if(form==VeilForm.Rune && i%2==0)Ribbon(20,(t,u)=>Rad((s+t*3)*Mathf.PI/8,.58f-.23f*Mathf.Sin(t*Mathf.PI)+(u-.5f)*.037f,.012f),1,.05f);
                }
                break;
            case VeilForm.Splinters:
                for(int j=0;j<22;j++){int s=j;float a=s*2.39996f;float h=.18f+.78f*Mathf.Abs(Mathf.Sin(s*3.41f));
                    Ribbon(4,(t,u)=>Rad(a+(u-.5f)*.055f,(.38f+.61f*Mathf.Abs(Mathf.Cos(s*2.22f)))*(.7f+.3f*t),h*(.66f+.34f*t)),1,.19f);}
                break;
            }
            var mesh=new Mesh{name="Igris "+form};mesh.SetVertices(verts);mesh.SetUVs(0,uv);mesh.SetColors(colors);mesh.SetTriangles(tris,0);mesh.RecalculateBounds();return mesh;
        }
    }
}

