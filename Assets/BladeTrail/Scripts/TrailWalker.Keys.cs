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
        const float SmithNear=9f, StoneReach=.42f, ForgeTime=1.6f, Carried=.2f;

        sealed class Stone { public Transform t, aura; public Light glow; public bool dropped, taken; public Vector3 home, from; public float at; public string place; }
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
                if(game.Empowered)return queenDown?"":"강화된 무기  ·  북동쪽 골짜기의 봉인을 깨워 보스 서큐버스 여왕을 쓰러뜨리세요  ·  "+Bearing(HuntMap.Hollow);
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
                // A cluster of cut crystal: one tall point and four leaning out of its foot, lit from within.
                var look=new Material(Shader.Find("Standard")){color=Color.Lerp(hue,Color.black,.35f)};
                look.SetFloat("_Metallic",.3f);look.SetFloat("_Glossiness",.92f);
                look.EnableKeyword("_EMISSION");look.SetColor("_EmissionColor",hue*3.2f);
                Shard(root,Vector3.zero,Quaternion.identity,new Vector3(.17f,.42f,.17f),look);
                for(int k=0;k<4;k++)
                {
                    Quaternion lean=Quaternion.Euler(0,k*90+25,0)*Quaternion.Euler(0,0,-38-(k%2)*14);
                    float size=k%2==0?.62f:.45f;
                    Shard(root,new Vector3(0,-.2f,0)+lean*Vector3.up*(.22f*size),lean,new Vector3(.1f,.3f,.1f)*size,look);
                }
                var glare=new Material(Shader.Find("Sprites/Default"));
                var heart=GameObject.CreatePrimitive(PrimitiveType.Sphere);Destroy(heart.GetComponent<Collider>());
                heart.transform.SetParent(root,false);heart.transform.localScale=new Vector3(.09f,.3f,.09f);
                heart.GetComponent<MeshRenderer>().sharedMaterial=new Material(glare){color=new Color(1,1,1,.85f)};
                var lamp=new GameObject("Glow").AddComponent<Light>();
                lamp.transform.SetParent(root,false);lamp.type=LightType.Point;lamp.color=hue;lamp.range=14;lamp.intensity=4.5f;lamp.shadows=LightShadows.None;
                // Around it while it waits: a pillar of light to be seen from across the ground, two rune
                // rings turning on the earth under it, and motes rising.
                var aura=new GameObject("Aura").transform;aura.SetParent(root,false);
                var beam=GameObject.CreatePrimitive(PrimitiveType.Cylinder);Destroy(beam.GetComponent<Collider>());
                beam.transform.SetParent(aura,false);beam.transform.localPosition=new Vector3(0,9,0);beam.transform.localScale=new Vector3(.22f,10,.22f);
                beam.GetComponent<MeshRenderer>().sharedMaterial=new Material(glare){color=new Color(hue.r,hue.g,hue.b,.16f)};
                var core=GameObject.CreatePrimitive(PrimitiveType.Cylinder);Destroy(core.GetComponent<Collider>());
                core.transform.SetParent(aura,false);core.transform.localPosition=new Vector3(0,9,0);core.transform.localScale=new Vector3(.05f,10,.05f);
                core.GetComponent<MeshRenderer>().sharedMaterial=new Material(glare){color=new Color(1,1,1,.35f)};
                for(int k=0;k<2;k++)
                {
                    var ring=new GameObject("Rune ring").AddComponent<LineRenderer>();
                    ring.transform.SetParent(aura,false);ring.transform.localPosition=new Vector3(0,-1.08f,0);
                    ring.useWorldSpace=false;ring.loop=true;ring.widthMultiplier=k==0?.05f:.025f;ring.alignment=LineAlignment.TransformZ;
                    ring.transform.localRotation=Quaternion.Euler(90,0,0);
                    int n=k==0?6:48;float r=k==0?1.05f:.8f;ring.positionCount=n;
                    for(int p=0;p<n;p++){float a=p*Mathf.PI*2/n;ring.SetPosition(p,new Vector3(Mathf.Cos(a)*r,Mathf.Sin(a)*r,0));}
                    ring.sharedMaterial=glare;ring.startColor=ring.endColor=new Color(hue.r,hue.g,hue.b,.8f);
                    ring.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                var motes=new GameObject("Motes").AddComponent<ParticleSystem>();
                motes.transform.SetParent(aura,false);motes.transform.localPosition=new Vector3(0,-1.05f,0);motes.transform.localRotation=Quaternion.Euler(-90,0,0);
                var main=motes.main;main.startLifetime=2.2f;main.startSpeed=1.1f;main.startSize=new ParticleSystem.MinMaxCurve(.03f,.08f);
                main.startColor=new Color(hue.r,hue.g,hue.b,.9f);main.simulationSpace=ParticleSystemSimulationSpace.World;main.maxParticles=120;
                var emit=motes.emission;emit.rateOverTime=34;
                var shape=motes.shape;shape.shapeType=ParticleSystemShapeType.Circle;shape.radius=.85f;
                var fade=motes.colorOverLifetime;fade.enabled=true;
                var g=new Gradient();g.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(hue,1)},new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.2f),new GradientAlphaKey(0,1)});
                fade.color=g;
                motes.GetComponent<ParticleSystemRenderer>().sharedMaterial=glare;
                root.gameObject.SetActive(false);
                stones[i]=new Stone{t=root,aura=aura,glow=lamp,place=i==0?"초원":"채석장"};
            }
        }

        // A six-sided crystal, pointed at both ends, one unit across and two tall, with flat faces.
        static Mesh crystal;
        static void Shard(Transform parent,Vector3 at,Quaternion turn,Vector3 size,Material look)
        {
            if(!crystal)
            {
                var v=new System.Collections.Generic.List<Vector3>();var tri=new System.Collections.Generic.List<int>();
                for(int s=0;s<6;s++)
                {
                    float a=s*Mathf.PI/3,b=(s+1)*Mathf.PI/3;
                    Vector3 a0=new Vector3(Mathf.Cos(a)*.5f,-.45f,Mathf.Sin(a)*.5f),b0=new Vector3(Mathf.Cos(b)*.5f,-.45f,Mathf.Sin(b)*.5f);
                    Vector3 a1=new Vector3(a0.x,.4f,a0.z),b1=new Vector3(b0.x,.4f,b0.z);
                    int o=v.Count;
                    v.AddRange(new[]{a0,b0,b1,a1, a1,b1,Vector3.up, b0,a0,Vector3.down});
                    tri.AddRange(new[]{o,o+2,o+1, o,o+3,o+2, o+4,o+6,o+5, o+7,o+9,o+8});
                }
                crystal=new Mesh{name="Magic stone | crystal"};crystal.SetVertices(v);crystal.SetTriangles(tri,0);crystal.RecalculateNormals();crystal.RecalculateBounds();
            }
            var part=new GameObject("Crystal");part.transform.SetParent(parent,false);
            part.transform.localPosition=at;part.transform.localRotation=turn;part.transform.localScale=size;
            part.AddComponent<MeshFilter>().sharedMesh=crystal;part.AddComponent<MeshRenderer>().sharedMaterial=look;
        }

        void DropStone(int i,Vector3 where)
        {
            var s=stones[i];
            s.dropped=true;s.home=new Vector3(where.x,Feet.y+1.25f,where.z);
            s.t.position=s.home;s.t.localScale=Vector3.one;s.t.gameObject.SetActive(true);
            fx.At("SealBreak",s.home,1f,40);fx.Spark(s.home);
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
                Note("보스 처치  ·  서큐버스 여왕이 쓰러졌습니다!   성문의 봉인이 풀렸습니다 — 그 너머에 히든 보스가 기다립니다",5f);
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
                    if(s.glow)s.glow.intensity=4.5f+1.5f*Mathf.Sin(Now*3.1f);
                    foreach(Transform ring in s.aura)if(ring.name=="Rune ring")ring.Rotate(0,0,Time.unscaledDeltaTime*(ring.GetComponent<LineRenderer>().positionCount==6?40:-25),Space.Self);
                    bool touch=vr?Mathf.Min(Vector3.Distance(left.position,s.t.position),Vector3.Distance(right.position,s.t.position))<StoneReach
                        :Vector3.ProjectOnPlane(Feet-s.home,Vector3.up).magnitude<1.7f;
                    if(!touch)continue;
                    s.taken=true;s.at=Now;s.from=s.t.position;s.aura.gameObject.SetActive(false);
                    rig.Buzz(true,.9f,.12f);rig.Buzz(false,.9f,.12f);fx.Sound("Pop");
                    Note(StonesHeld>=2?"마석 2/2  ·  캠프의 대장장이에게 가서 무기를 강화하세요":"마석 "+StonesHeld+"/2  ·  나머지 하나를 찾으세요",2.6f);
                    continue;
                }
                if(forgeAt>=0)
                {
                    // Into the weapon, one after the other.
                    float k=Mathf.SmoothStep(0,1,Mathf.Clamp01((Now-forgeAt-i*.3f)/(ForgeTime-.5f)));
                    s.t.position=Vector3.Lerp(s.from,weapon.position,k)+Vector3.up*(Mathf.Sin(k*Mathf.PI)*.35f);
                    s.t.localScale=Vector3.one*Mathf.Lerp(Carried,.08f,k);
                    continue;
                }
                // Carried at the belt, small.
                float t=Mathf.SmoothStep(0,1,Mathf.Clamp01((Now-s.at)/.45f));
                Vector3 belt=head.position+facing*new Vector3(i==0?.08f:.2f,-.5f,.22f);
                s.from=s.t.position=Vector3.Lerp(s.from,belt,t);
                s.t.localScale=Vector3.one*Mathf.Lerp(1,Carried,t);
                if(s.glow){s.glow.intensity=Mathf.Lerp(4.5f,.6f,t);s.glow.range=Mathf.Lerp(14,2,t);}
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
            // He stands behind his counter, off the walkable ground: near is as near as the camp lets anyone come.
            bool near=RigDriver.InCamp(Feet) && (!smith || Vector3.ProjectOnPlane(Feet-smith.transform.position,Vector3.up).magnitude<SmithNear);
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
