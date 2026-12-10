using UnityEngine;
using Zone = BladeTrail.WarriorRun.Zone;

namespace BladeTrail
{
    // The two magic stones, the smith, the queen and the gate.
    //
    // Nothing comes back for ever. Ten slimes down (or the meadow cleared) and a stone is left shining
    // in the middle of the meadow; the quarry holds five golems, and when the last falls the other
    // stone lies by its monolith. A stone is taken by reaching out and touching it, and is carried at
    // the belt. With both, the weapon is held out to the smith in camp: the stones go into it and it
    // becomes the best the smith can make. Only that weapon wakes the seal in the hollow, where the
    // succubus queen is the boss, and only with her fallen does the gate road open.
    public sealed partial class TrailWalker
    {
        public const int GolemQuota=5, SlimeQuota=10;
        const float StoneReach=.3f, ForgeTime=1.6f;

        sealed class Stone { public Transform t; public Light glow; public bool dropped, taken; public Vector3 home, from; public float at; public string place; }
        Stone[] stones; int golemsDown, slimesDown; float forgeAt=-1, stoneHintAt=-9; bool queenDown, stonesHooked; Light weaponGlow;

        // Only the developer's run goes straight through. The scene's repeating meadow is part of it:
        // its slimes stop coming once the quota is down, and the gate road opens from here.
        bool KeysNeeded=>!game.Unlimited;
        int StonesHeld{get{int n=0;if(stones!=null)foreach(var s in stones)if(s.taken)n++;return n;}}
        bool KeysReady=>!KeysNeeded || game.Empowered && queenDown;
        Vector3 SmithAt{get{var s=Smith;return s?s.transform.position:Vector3.zero;}}
        string KeyGoal
        {
            get
            {
                if(game.Empowered)return queenDown?"":"강화된 무기  ·  북동쪽 골짜기의 봉인을 깨워 서큐버스 여왕을 쓰러뜨리세요  ·  "+Bearing(HuntMap.Hollow);
                if(StonesHeld>=2)return "마석 2/2  ·  캠프의 대장장이에게 무기를 내밀어 강화하세요  ·  "+Bearing(SmithAt);
                bool a=stones!=null && stones[0].taken, b=stones!=null && stones[1].taken;
                string meadow=a?"초원 마석 ✓":stones!=null && stones[0].dropped?"초원 중앙의 마석을 잡으세요":"슬라임 "+Mathf.Min(slimesDown,SlimeQuota)+"/"+SlimeQuota;
                string stone=b?"채석장 마석 ✓":stones!=null && stones[1].dropped?"채석장 중앙의 마석을 잡으세요":"골렘 "+Mathf.Min(golemsDown,GolemQuota)+"/"+GolemQuota;
                return "마석 "+StonesHeld+"/2   ·   "+meadow+"   ·   "+stone;
            }
        }

        void OnSlimeDown(FieldSlime victim){slimesDown++;}

        void BuildStones()
        {
            stones=new Stone[2];
            for(int i=0;i<2;i++)
            {
                var root=new GameObject(i==0?"Magic stone • meadow":"Magic stone • quarry").transform;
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
                stones[i]=new Stone{t=root,glow=lamp,place=i==0?"초원":"채석장"};
            }
        }

        void DropStone(int i,Vector3 where)
        {
            var s=stones[i];
            s.dropped=true;s.home=new Vector3(where.x,Feet.y+1.15f,where.z);
            s.t.position=s.home;s.t.localScale=Vector3.one;s.t.gameObject.SetActive(true);
            fx.At("Open",s.home);
            Note(s.place+"이 고요해졌습니다  ·  중앙에 빛나는 마석이 떨어졌습니다 — 손을 뻗어 잡으세요",3.2f);
        }

        void KeysStep()
        {
            if(!KeysNeeded || game.Finished || !game.Chosen)return;
            if(stones==null)BuildStones();
            if(!stonesHooked && field){stonesHooked=true;field.FoeKilled+=OnSlimeDown;}
            if(!stones[0].dropped && game.InField && (slimesDown>=SlimeQuota || game.Area==Zone.Road && !field.repeatTest))
            {
                // No more slimes after these.
                field.spawnEnabled=false;
                DropStone(0,HuntMap.Meadow);
            }
            // The queen down with the worked weapon in hand: the seal on the gate road gives.
            if(game.Empowered && queenDown && game.InField && game.Area!=Zone.Road)
            {
                game.SetFieldStage(Zone.Road);fx.Sound("Pop");
                Note("여왕이 쓰러졌습니다  ·  성문의 봉인이 풀렸습니다 — 남쪽 성문으로 가세요",3.8f);
            }
            // Beside the monolith, on the side the road comes in from.
            if(quarry && !stones[1].dropped && game.InField && quarry.Cleared)DropStone(1,HuntMap.Quarry+Vector3.back*(HuntMap.MonolithRadius+1.6f));
            Quaternion facing=Facing;
            Transform weapon=rig.Held && rig.HeldItem?rig.HeldItem.transform:right;
            for(int i=0;i<2;i++)
            {
                var s=stones[i];
                if(!s.dropped || !s.t.gameObject.activeSelf)continue;
                s.t.Rotate(Vector3.up,Time.unscaledDeltaTime*90f,Space.World);
                if(!s.taken)
                {
                    s.t.position=s.home+Vector3.up*(Mathf.Sin(Now*2.2f+i)*.07f);
                    bool touch=vr?Mathf.Min(Vector3.Distance(left.position,s.t.position),Vector3.Distance(right.position,s.t.position))<StoneReach
                        :Vector3.ProjectOnPlane(Feet-s.home,Vector3.up).magnitude<1.7f;
                    if(!touch)continue;
                    s.taken=true;s.at=Now;s.from=s.t.position;
                    rig.Buzz(true,.9f,.12f);rig.Buzz(false,.9f,.12f);fx.Sound("Pop");
                    Note(StonesHeld>=2?"마석 2/2  ·  캠프의 대장장이에게 가서 무기를 강화하세요":"마석 "+StonesHeld+"/2  ·  나머지 하나를 찾으세요",2.6f);
                    continue;
                }
                if(forgeAt>=0)
                {
                    // Into the weapon, one after the other.
                    float k=Mathf.SmoothStep(0,1,Mathf.Clamp01((Now-forgeAt-i*.3f)/(ForgeTime-.5f)));
                    s.t.position=Vector3.Lerp(s.from,weapon.position,k)+Vector3.up*(Mathf.Sin(k*Mathf.PI)*.35f);
                    s.t.localScale=Vector3.one*Mathf.Lerp(.4f,.15f,k);
                    continue;
                }
                // Carried at the belt, small.
                float t=Mathf.SmoothStep(0,1,Mathf.Clamp01((Now-s.at)/.45f));
                Vector3 belt=head.position+facing*new Vector3(i==0?.1f:.2f,-.52f,.2f);
                s.from=s.t.position=Vector3.Lerp(s.from,belt,t);
                s.t.localScale=Vector3.one*Mathf.Lerp(1,.4f,t);
                if(s.glow)s.glow.intensity=Mathf.Lerp(2.4f,.5f,t);
            }
            Smithing(weapon);
            // The worked weapon burns with both stones' light.
            if(game.Empowered)
            {
                if(!weaponGlow)
                {
                    weaponGlow=new GameObject("Empowered weapon • glow").AddComponent<Light>();
                    weaponGlow.type=LightType.Point;weaponGlow.range=2.2f;weaponGlow.shadows=LightShadows.None;
                }
                weaponGlow.transform.position=weapon.position+weapon.up*.3f;
                weaponGlow.color=Color.Lerp(new Color(.35f,1f,.75f),new Color(1f,.72f,.3f),.5f+.5f*Mathf.Sin(Now*2f));
                weaponGlow.intensity=1.6f+.5f*Mathf.Sin(Now*5f);
            }
        }

        // In camp by the smith, with both stones: the weapon held out to him is worked with them.
        void Smithing(Transform weapon)
        {
            if(game.Empowered || StonesHeld<2)return;
            if(forgeAt>=0)
            {
                if(Now-forgeAt<ForgeTime)return;
                forgeAt=-1;game.Empower();
                foreach(var s in stones)s.t.gameObject.SetActive(false);
                rig.Buzz(true,1f,.35f);rig.Buzz(false,1f,.35f);fx.Sound("Perfect");fx.Spark(weapon.position);
                Note("마석 강화 완료  ·  최고급 무기  ·  이제 서큐버스 여왕의 봉인이 반응합니다",4f);
                return;
            }
            var smith=Smith;
            bool near=smith?Vector3.ProjectOnPlane(Feet-smith.transform.position,Vector3.up).magnitude<3.2f:RigDriver.InCamp(Feet);
            if(!near)return;
            bool offered=!vr;
            if(vr)
            {
                Vector3 local=Quaternion.Inverse(Facing)*(weapon.position-head.position);
                offered=local.z>.4f && local.y>-.3f;
            }
            if(!offered)
            {
                if(Now-stoneHintAt>4f){stoneHintAt=Now;Note("대장장이  ·  무기를 앞으로 내밀면 마석으로 강화합니다",3.5f);}
                return;
            }
            forgeAt=Now;foreach(var s in stones)s.from=s.t.position;
            rig.Buzz(true,.5f,.4f);rig.Buzz(false,.5f,.4f);fx.Sound("Charge");
        }

        // At the gate: the worked weapon is what the seal answers to.
        bool KeysOffer()
        {
            if(!KeysNeeded)return true;
            if(!KeysReady)return false;
            rig.Buzz(true,.8f,.25f);rig.Buzz(false,.8f,.25f);
            return true;
        }
    }
}
