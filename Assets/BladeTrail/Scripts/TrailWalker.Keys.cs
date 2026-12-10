using UnityEngine;
using Zone = BladeTrail.WarriorRun.Zone;

namespace BladeTrail
{
    // The gate's two star shards.
    //
    // Nothing comes back for ever. When the slime meadow is cleared a shard is left shining in its
    // middle; the quarry holds a set number of golems, and where the last of them falls it leaves the
    // other. A shard is taken by reaching out and touching it, and is then carried at the belt.
    // The gate road only opens to someone carrying both, and at the gate they are offered with an
    // outstretched hand: they fly up into the arch, and only then do the doors move.
    public sealed partial class TrailWalker
    {
        public const int GolemQuota=4;
        const float ShardReach=.3f, OfferTime=1.5f;

        sealed class Shard { public Transform t; public Light glow; public bool dropped, taken; public Vector3 home, from; public float at; public string place; }
        Shard[] shards; int golemsDown; Vector3 lastGolem; float offerAt=-1, keyHintAt=-9; bool keysGiven;

        // The developer's run and the repeat test go straight through.
        bool KeysNeeded=>!game.Unlimited && !field.repeatTest;
        int KeysHeld{get{int n=0;if(shards!=null)foreach(var s in shards)if(s.taken)n++;return n;}}
        bool KeysReady=>!KeysNeeded || keysGiven || KeysHeld>=2;
        string KeyGoal
        {
            get
            {
                bool meadow=shards!=null && shards[0].taken, stone=shards!=null && shards[1].taken;
                string a=meadow?"초원 조각 ✓":shards!=null && shards[0].dropped?"초원 중앙의 별 조각을 잡으세요":"슬라임 들판 정리";
                string b=stone?"채석장 조각 ✓":shards!=null && shards[1].dropped?"채석장의 별 조각을 잡으세요":"북쪽 골렘 "+Mathf.Min(golemsDown,GolemQuota)+"/"+GolemQuota;
                return "성문의 봉인  ·  별 조각 "+KeysHeld+"/2   ·   "+a+"   ·   "+b;
            }
        }

        void BuildKeys()
        {
            shards=new Shard[2];
            for(int i=0;i<2;i++)
            {
                var root=new GameObject(i==0?"Star shard • meadow":"Star shard • quarry").transform;
                Color hue=i==0?new Color(.35f,1f,.75f):new Color(1f,.72f,.3f);
                var look=new Material(Shader.Find("Standard")){color=hue};
                look.EnableKeyword("_EMISSION");look.SetColor("_EmissionColor",hue*2.2f);
                for(int k=0;k<2;k++)
                {
                    var facet=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(facet.GetComponent<Collider>());
                    facet.transform.SetParent(root,false);
                    facet.transform.localScale=new Vector3(.11f,.11f,.11f)*(k==0?1:.72f);
                    facet.transform.localRotation=k==0?Quaternion.Euler(45,0,35.26f):Quaternion.Euler(35.26f,45,0);
                    facet.GetComponent<MeshRenderer>().sharedMaterial=look;
                }
                var lamp=new GameObject("Glow").AddComponent<Light>();
                lamp.transform.SetParent(root,false);lamp.type=LightType.Point;lamp.color=hue;lamp.range=7;lamp.intensity=2.4f;lamp.shadows=LightShadows.None;
                root.gameObject.SetActive(false);
                shards[i]=new Shard{t=root,glow=lamp,place=i==0?"초원":"채석장"};
            }
        }

        void DropKey(int i,Vector3 where)
        {
            var s=shards[i];
            s.dropped=true;s.home=new Vector3(where.x,Feet.y+1.15f,where.z);
            s.t.position=s.home;s.t.localScale=Vector3.one;s.t.gameObject.SetActive(true);
            fx.At("Open",s.home);
            Note(s.place+"이 고요해졌습니다  ·  빛나는 별 조각이 떨어졌습니다 — 손을 뻗어 잡으세요",3.2f);
        }

        void KeysStep()
        {
            if(!KeysNeeded || game.Finished || !game.Chosen)return;
            if(shards==null)BuildKeys();
            if(!shards[0].dropped && game.Area==Zone.Road)DropKey(0,HuntMap.Meadow);
            if(quarry && !shards[1].dropped && game.InField && quarry.Cleared)DropKey(1,golemsDown>0?lastGolem:HuntMap.Quarry);
            Quaternion facing=Facing;
            for(int i=0;i<2;i++)
            {
                var s=shards[i];
                if(!s.dropped)continue;
                s.t.Rotate(Vector3.up,Time.unscaledDeltaTime*90f,Space.World);
                if(!s.taken)
                {
                    s.t.position=s.home+Vector3.up*(Mathf.Sin(Now*2.2f+i)*.07f);
                    bool touch=vr?Mathf.Min(Vector3.Distance(left.position,s.t.position),Vector3.Distance(right.position,s.t.position))<ShardReach
                        :Vector3.ProjectOnPlane(Feet-s.home,Vector3.up).magnitude<1.7f;
                    if(!touch)continue;
                    s.taken=true;s.at=Now;s.from=s.t.position;
                    rig.Buzz(true,.9f,.12f);rig.Buzz(false,.9f,.12f);fx.Sound("Pop");
                    Note(KeysHeld>=2?"별 조각 2/2  ·  남쪽 성문으로 가서 조각을 바치세요":"별 조각 "+KeysHeld+"/2  ·  나머지 하나를 찾으세요",2.6f);
                    continue;
                }
                if(offerAt>=0)
                {
                    // Up into the arch, one to either side.
                    float k=Mathf.SmoothStep(0,1,Mathf.Clamp01((Now-offerAt-i*.25f)/(OfferTime-.45f)));
                    Vector3 socket=Threshold+Vector3.up*2.6f+Vector3.right*(i==0?-.8f:.8f);
                    s.t.position=Vector3.Lerp(s.from,socket,k)+Vector3.up*(Mathf.Sin(k*Mathf.PI)*.8f);
                    s.t.localScale=Vector3.one*Mathf.Lerp(.4f,1.5f,k);
                    continue;
                }
                // Carried at the belt, small.
                float t=Mathf.SmoothStep(0,1,Mathf.Clamp01((Now-s.at)/.45f));
                Vector3 belt=head.position+facing*new Vector3(i==0?.1f:.2f,-.52f,.2f);
                s.from=s.t.position=Vector3.Lerp(s.from,belt,t);
                s.t.localScale=Vector3.one*Mathf.Lerp(1,.4f,t);
                if(s.glow)s.glow.intensity=Mathf.Lerp(2.4f,.5f,t);
            }
        }

        // At the gate, with both shards: an open hand held out to it gives them up. True once they are in the arch.
        bool KeysOffer()
        {
            if(!KeysNeeded || keysGiven)return true;
            if(KeysHeld<2)return false;
            if(offerAt<0)
            {
                bool offered=!vr;
                if(vr)
                {
                    Quaternion back=Quaternion.Inverse(Facing);
                    foreach(var hand in new[]{left,right})
                    {
                        Vector3 local=back*(hand.position-head.position);
                        if(local.z>.42f && local.y>-.3f)offered=true;
                    }
                }
                if(!offered)
                {
                    if(Now-keyHintAt>4f){keyHintAt=Now;Note("성문의 봉인  ·  손을 앞으로 내밀어 별 조각을 바치세요",3.5f);}
                    return false;
                }
                offerAt=Now;foreach(var s in shards)s.from=s.t.position;
                rig.Buzz(true,.6f,.3f);rig.Buzz(false,.6f,.3f);fx.Sound("Charge");
                return false;
            }
            if(Now-offerAt<OfferTime)return false;
            keysGiven=true;
            foreach(var s in shards)if(s.glow)s.glow.intensity=3.5f;
            return true;
        }
    }
}
