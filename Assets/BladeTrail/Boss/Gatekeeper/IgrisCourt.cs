using UnityEngine;
namespace BladeTrail
{
    public sealed partial class IgrisCourt : MonoBehaviour
    {
        Transform hall;
        readonly Transform[] flags=new Transform[6],flames=new Transform[6],crowns=new Transform[2],spires=new Transform[2];
        Material courtStone;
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
            for(int side=-1;side<=1;side+=2){
                foreach(float z in new[]{88f,95f,102f,109f,114.4f})ValleyWalk.AddCircle(side*11.1f,HuntMap.HallTurn-z,.80f);
                foreach(float z in new[]{91f,100f,108f})ValleyWalk.AddCircle(side*9.1f,HuntMap.HallTurn-z,.53f);
                ValleyWalk.AddCircle(side*9.4f,HuntMap.HallTurn-110.6f,1.15f);
            }
        }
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
            courtStone.SetFloat("_Awakening",night);courtStone.SetFloat("_Eclipse",eclipse);
        }
        public void Restore(){
            Atmosphere(0,0);LightFires(1);impulse=0;fracture=0;
            for(int i=0;i<2;i++){crowns[i].localRotation=Quaternion.identity;spires[i].localRotation=Quaternion.identity;}
        }
        void OnDestroy(){if(courtStone)Destroy(courtStone);}
    }
}
