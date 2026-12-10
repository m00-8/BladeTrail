using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    // A short history of the actual blade edge, sampled after skeletal posing and foot planting.
    [DefaultExecutionOrder(240)]
    public sealed class CourtBladeWake : MonoBehaviour
    {
        const int Rows=16,Columns=4;
        readonly Vector3[] heels=new Vector3[Rows],tips=new Vector3[Rows],vertices=new Vector3[Rows*Columns];
        readonly float[] stamps=new float[Rows];
        readonly Color32[] color=new Color32[Rows*Columns];
        CourtKnight knight;
        Mesh mesh;MeshRenderer draw;MaterialPropertyBlock props;int head,count;
        Vector3 last;
        public void Build(CourtKnight owner,Material material){
            knight=owner;
            var node=new GameObject("Oathblade edge afterimage");node.transform.SetParent(transform,false);
            mesh=new Mesh{name="Oathblade wake"};mesh.MarkDynamic();var uvs=new Vector2[vertices.Length];var ix=new int[(Rows-1)*(Columns-1)*6];
            for(int i=0;i<Rows;i++)for(int j=0;j<Columns;j++){uvs[i*Columns+j]=new Vector2(i*.24f,j/3f);
                if(i==Rows-1 || j==Columns-1)continue;
                int a=i*Columns+j,k=(i*(Columns-1)+j)*6;ix[k]=a;ix[k+1]=a+1;ix[k+2]=a+Columns;ix[k+3]=a+1;ix[k+4]=a+Columns+1;ix[k+5]=a+Columns;}
            mesh.vertices=vertices;mesh.uv=uvs;mesh.triangles=ix;
            node.AddComponent<MeshFilter>().sharedMesh=mesh;draw=node.AddComponent<MeshRenderer>();draw.sharedMaterial=material;
            draw.shadowCastingMode=ShadowCastingMode.Off;draw.receiveShadows=false;draw.enabled=false;props=new MaterialPropertyBlock();
        }
        void OnDisable(){count=0;if(draw)draw.enabled=false;}
        void LateUpdate(){
            if(!draw)return;
            if(knight.Motion<2 || knight.Motion>5 || knight.Fade>.85f){count=0;draw.enabled=false;return;}
            var tip=knight.BladeTip.position;float travel=(tip-last).magnitude;
            if(count>0 && travel>2.8f)count=0;
            last=tip;head=(head+1)%Rows;stamps[head]=Time.time;heels[head]=knight.BladeHeel.position;tips[head]=tip;count=Mathf.Min(Rows,count+1);
            if(count<2){draw.enabled=false;return;}
            var inv=transform.worldToLocalMatrix;float extent=0;
            for(int i=0;i<Rows;i++){
                int k=(head-Mathf.Min(i,count-1)+Rows)%Rows;float age=stamps[head]-stamps[k];
                float fade=Mathf.Clamp01(1-age/.21f)*(i>=count?0:1);
                var a=inv.MultiplyPoint3x4(heels[k]);var b=inv.MultiplyPoint3x4(tips[k]);
                if(age<.18f)extent=Mathf.Max(extent,(tips[head]-tips[k]).magnitude);
                for(int j=0;j<Columns;j++){
                    float u=j==0?0:j==1?.48f:j==2?.91f:1;vertices[i*Columns+j]=Vector3.Lerp(a,b,u);
                    color[i*Columns+j]=new Color(j==2?.96f:.03f,0,0,fade*(j==0||j==3?0:j==1?.32f:.94f));
                }
            }
            draw.enabled=extent>.18f;if(!draw.enabled)return;
            mesh.vertices=vertices;mesh.colors32=color;mesh.RecalculateBounds();
            props.SetColor("_Ink",new Color(1,.21f,.066f,Mathf.Min(.94f,extent*.77f)));
            props.SetVector("_Motion",new Vector4(Time.time,.04f,1,0));draw.SetPropertyBlock(props);
        }
        void OnDestroy(){if(mesh)Destroy(mesh);}
    }
}

