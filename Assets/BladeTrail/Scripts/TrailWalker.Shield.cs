using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    // The swordsman's shield, in the headset.
    //
    // It rides on the back until the free hand reaches over a shoulder and closes on it (the rig feels
    // for that and says so in ShieldOut); the same reach puts it away. In the hand it is held by its
    // grip, with a strap towards the forearm.
    //   raised between the player and a blow   it stops it: a slime's hit is turned aside, the guardian's
    //                                          overhead and double strokes are parried as by the sword
    //   after any block                        the next cut of the sword within two seconds is a counter, twice as hard
    //   thrust forward at a slime in reach     a bash: it is knocked for a little damage
    //   swung with its trigger held            thrown: it cuts through the slimes in its path and flies back to the hand
    // Every one of these is felt in the shield hand.
    public sealed partial class TrailWalker
    {
        const float BashSpeed=1.5f, BashReach=1.9f, BashRest=1.1f; const int BashDamage=10;
        const float ThrowSpeed=2f, ThrowPace=13f, ThrowFar=9f, ThrowWide=.95f, ThrowRest=.6f, CounterTime=2f; const int ThrowDamage=14;

        Transform shield, shieldStrap; Material shieldGlow; bool shieldGuard, shieldRaised, shieldTold;
        float bashedAt=-9, caughtAt=-9; Vector3 shieldWas, shieldSpeed; bool shieldSeen;
        // 0 in the hand or on the back, 1 flying out, 2 coming home.
        int flight; Vector3 flyAt, flyWay; float flown, spin; readonly HashSet<FieldSlime> cut=new HashSet<FieldSlime>();

        bool Shielded=>vr && !desk && rig && game.Chosen && swordsman && !game.Finished && !TrailOpening.Running;
        // The shield hand is the one that took it, and never the one with the sword.
        bool ShieldLeft=>rig.Held && !rig.Bow ? !rig.LeftHeld : rig.ShieldLeft;
        Transform ShieldPalm=>ShieldLeft?left:right;
        bool ShieldHeld(bool leftHand)=>Shielded && rig.ShieldOut && flight==0 && ShieldLeft==leftHand;

        static Material Look(Color colour,float metal,float gloss)
        {
            var look=new Material(Shader.Find("Standard")){color=colour};
            look.SetFloat("_Metallic",metal);look.SetFloat("_Glossiness",gloss);
            return look;
        }

        Transform ShieldPart(PrimitiveType kind,string name,Vector3 at,Vector3 size,Material look,Quaternion turn=default)
        {
            var part=GameObject.CreatePrimitive(kind);
            part.name=name;Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(shield,false);
            part.transform.localPosition=at;part.transform.localScale=size;
            if(turn.w!=0 || turn.x!=0 || turn.y!=0 || turn.z!=0)part.transform.localRotation=turn;
            part.GetComponent<MeshRenderer>().sharedMaterial=look;
            return part.transform;
        }

        // Its face is +Y; the grip runs along Z behind it.
        void BuildShield()
        {
            shield=new GameObject("Shield").transform;
            var oak=Look(new Color(.36f,.22f,.12f),0,.25f);
            var seam=Look(new Color(.16f,.09f,.05f),0,.1f);
            var steel=Look(new Color(.66f,.69f,.73f),.9f,.7f);
            var leather=Look(new Color(.2f,.12f,.08f),0,.15f);
            shieldGlow=Look(new Color(.1f,.42f,.4f),.2f,.6f);
            shieldGlow.EnableKeyword("_EMISSION");
            ShieldPart(PrimitiveType.Cylinder,"Rim",new Vector3(0,-.002f,0),new Vector3(.54f,.006f,.54f),steel);
            ShieldPart(PrimitiveType.Cylinder,"Face",new Vector3(0,.002f,0),new Vector3(.5f,.007f,.5f),oak);
            ShieldPart(PrimitiveType.Cylinder,"Lining",new Vector3(0,-.009f,0),new Vector3(.5f,.002f,.5f),leather);
            for(int i=-1;i<=1;i+=2)ShieldPart(PrimitiveType.Cube,"Seam",new Vector3(i*.125f,.0095f,0),new Vector3(.004f,.002f,.43f),seam);
            ShieldPart(PrimitiveType.Cube,"Band",new Vector3(0,.0105f,0),new Vector3(.5f,.004f,.04f),steel);
            ShieldPart(PrimitiveType.Cube,"Band",new Vector3(0,.0105f,0),new Vector3(.04f,.004f,.5f),steel);
            ShieldPart(PrimitiveType.Cylinder,"Field",new Vector3(0,.012f,0),new Vector3(.2f,.003f,.2f),shieldGlow);
            ShieldPart(PrimitiveType.Sphere,"Boss",new Vector3(0,.014f,0),new Vector3(.12f,.07f,.12f),steel);
            for(int i=0;i<8;i++)
            {
                float a=(i+.5f)*Mathf.PI/4;
                ShieldPart(PrimitiveType.Sphere,"Rivet",new Vector3(Mathf.Cos(a)*.225f,.009f,Mathf.Sin(a)*.225f),Vector3.one*.022f,steel);
            }
            // Behind: the grip the fist closes on, on two posts, and the strap for the forearm.
            ShieldPart(PrimitiveType.Capsule,"Grip",new Vector3(0,-.05f,0),new Vector3(.03f,.075f,.03f),leather,Quaternion.Euler(90,0,0));
            for(int i=-1;i<=1;i+=2)ShieldPart(PrimitiveType.Cube,"Post",new Vector3(0,-.03f,i*.07f),new Vector3(.02f,.045f,.016f),steel);
            shieldStrap=new GameObject("Strap").transform;shieldStrap.SetParent(shield,false);
            var keep=shield;shield=shieldStrap;
            ShieldPart(PrimitiveType.Cube,"Band",new Vector3(0,-.075f,0),new Vector3(.045f,.006f,.11f),leather);
            for(int i=-1;i<=1;i+=2)ShieldPart(PrimitiveType.Cube,"Side",new Vector3(0,-.04f,i*.055f),new Vector3(.045f,.07f,.006f),leather);
            shield=keep;
        }

        // The way the shield faces: out of the back of its hand.
        Vector3 ShieldFace=>ShieldPalm.right*(ShieldLeft?-1:1);

        void ShieldTint(Color glow){if(shieldGlow)shieldGlow.SetColor("_EmissionColor",glow);}

        // ---------------------------------------------------------------- dazed

        // Stars turning over the head of whatever a parry has dazed.
        sealed class Daze { public Transform ring, over; public float until, lift, wide; }
        readonly List<Daze> dazes=new List<Daze>();
        Material starLook;

        void Dazed(Transform over,float seconds,float lift,float wide)
        {
            Daze d=null;
            foreach(var old in dazes)if(old.over==over || old.until<Now && d==null)d=old;
            if(d==null)
            {
                if(!starLook)starLook=new Material(Shader.Find("Sprites/Default")){color=new Color(1f,.9f,.25f)};
                d=new Daze{ring=new GameObject("Dazed • stars").transform};
                for(int i=0;i<4;i++)
                {
                    // Two crossed slivers make a four-pointed star.
                    var star=new GameObject("Star").transform;star.SetParent(d.ring,false);
                    for(int k=0;k<2;k++)
                    {
                        var ray=GameObject.CreatePrimitive(PrimitiveType.Cube);Destroy(ray.GetComponent<Collider>());
                        ray.transform.SetParent(star,false);ray.transform.localScale=new Vector3(.2f,.045f,.045f);ray.transform.localRotation=Quaternion.Euler(0,0,k*90);
                        ray.GetComponent<MeshRenderer>().sharedMaterial=starLook;
                    }
                }
                dazes.Add(d);
            }
            d.over=over;d.until=Now+seconds;d.lift=lift;d.wide=wide;d.ring.gameObject.SetActive(true);
        }

        void DazeStep()
        {
            foreach(var d in dazes)
            {
                if(!d.ring.gameObject.activeSelf)continue;
                if(Now>=d.until || !d.over || !d.over.gameObject.activeInHierarchy){d.ring.gameObject.SetActive(false);continue;}
                d.ring.position=d.over.position+Vector3.up*d.lift;
                for(int i=0;i<d.ring.childCount;i++)
                {
                    float a=Now*4.2f+i*Mathf.PI*.5f;
                    var star=d.ring.GetChild(i);
                    star.localPosition=new Vector3(Mathf.Cos(a)*d.wide,Mathf.Sin(a*2)*.05f,Mathf.Sin(a)*d.wide);
                    star.rotation=Quaternion.LookRotation(star.position-head.position)*Quaternion.Euler(0,0,Now*220f);
                    star.localScale=Vector3.one*d.wide*2.2f;
                }
            }
        }

        // Thrown back and dazed. How tall it stands is read off what it is drawn with.
        void Stagger(FieldSlime foe,float seconds,float push)
        {
            if(!foe || !foe.Alive || foe.Boss)return;
            Vector3 away=Vector3.ProjectOnPlane(foe.transform.position-head.position,Vector3.up);
            if(away.sqrMagnitude<.01f)away=Facing*Vector3.forward;
            foe.Stun(seconds,away.normalized*push);
            float top=1.2f;
            foreach(var part in foe.GetComponentsInChildren<Renderer>())top=Mathf.Max(top,part.bounds.max.y-foe.transform.position.y);
            Dazed(foe.transform,seconds,top+.3f,Mathf.Clamp(top*.22f,.25f,.6f));
        }

        // A block opens the counter: the sword's next cut lands twice as hard.
        void OpenCounter()
        {
            var module=swordsman;if(!module)return;
            module.CounterUntil=Time.unscaledTime+CounterTime;
            if(rig.Held)rig.Buzz(rig.LeftHeld,.5f,.1f);
        }

        void ShieldStep()
        {
            if(!Shielded){if(shield && shield.gameObject.activeSelf)shield.gameObject.SetActive(false);shieldSeen=false;flight=0;if(rig)rig.ShieldFlying=false;return;}
            if(!shield)BuildShield();
            if(!shield.gameObject.activeSelf)shield.gameObject.SetActive(true);
            DazeStep();
            Quaternion facing=Facing;
            float dt=Mathf.Max(Time.unscaledDeltaTime,1e-4f);
            if(!shieldTold){shieldTold=true;Note("방패는 등에 있습니다  ·  빈손을 어깨 뒤로 넘겨 그립",3.5f);}
            rig.ShieldFlying=flight!=0;
            if(flight!=0){ShieldFlight(dt);return;}

            if(!rig.ShieldOut)
            {
                // Slung across the back.
                shield.SetPositionAndRotation(head.position+facing*new Vector3(0,-.42f,-.2f),Quaternion.LookRotation(facing*Vector3.up,facing*Vector3.back));
                shieldStrap.localPosition=new Vector3(.15f,0,0);
                ShieldTint(Color.black);shieldSeen=false;shieldRaised=false;
                return;
            }
            Transform palm=ShieldPalm;
            if(!palm || !palm.gameObject.activeInHierarchy)return;
            // The grip lies in the fist, up the handle of the controller; the face looks out of the back of the hand.
            Vector3 face=ShieldFace, along=Vector3.ProjectOnPlane(palm.forward,face).normalized;
            shield.SetPositionAndRotation(palm.position+face*.05f,Quaternion.LookRotation(along,face));
            // The strap sits towards the forearm, which runs back from where the controller points.
            Vector3 arm=shield.InverseTransformDirection(palm.rotation*rig.BowInPalm(ShieldLeft)*Vector3.back);arm.y=0;
            if(arm.sqrMagnitude>.01f){arm.Normalize();shieldStrap.localPosition=arm*.15f;shieldStrap.localRotation=Quaternion.LookRotation(Vector3.Cross(Vector3.up,arm),Vector3.up);}

            Vector3 local=Quaternion.Inverse(facing)*(palm.position-head.position);
            if(shieldSeen)shieldSpeed=Vector3.Lerp(shieldSpeed,(local-shieldWas)/dt,.5f);
            shieldWas=local;shieldSeen=true;

            // Raised, it says so: a tick in the hand and its field lights. Gold while a counter is open.
            bool raised=ShieldUp(facing,out _), counter=swordsman && Time.unscaledTime<swordsman.CounterUntil;
            if(raised && !shieldRaised)rig.Buzz(ShieldLeft,.22f,.03f);
            shieldRaised=raised;
            ShieldTint(counter?new Color(1.6f,1.1f,.2f):raised?new Color(.1f,.9f,.8f):Color.black);

            // Thrown: swung forward with its trigger held.
            Vector3 swing=facing*shieldSpeed;
            if(rig.ShieldTrigger && Now-caughtAt>ThrowRest && shieldSpeed.magnitude>ThrowSpeed && shieldSpeed.z>1.2f)
            {
                flight=1;flown=0;cut.Clear();flyAt=shield.position;
                // Mostly where the arm sent it, a little where the eyes look, and never into the ground.
                flyWay=(swing.normalized*.6f+head.forward*.4f);flyWay.y=Mathf.Max(flyWay.y,-.12f);flyWay.Normalize();
                rig.Buzz(ShieldLeft,.8f,.08f);fx.Sound("Dash");Note("방패 던지기",.5f);
                return;
            }

            // The bash: the shield driven forward, face first, at a slime in front.
            if(!game.InField || Now-bashedAt<BashRest || shieldSpeed.z<BashSpeed || Vector3.Dot(face,facing*Vector3.forward)<.35f)return;
            var victim=targetSlime;
            if(!victim || !victim.Alive || Gap(victim)>BashReach)return;
            bashedAt=Now;
            int before=victim.Health,most=victim.Maximum;
            rig.Buzz(ShieldLeft,1f,.12f);fx.Sound("Guard");
            if(!victim.TakeDamage(BashDamage))return;
            StruckSlime(victim,victim.transform.position,before,most,BashDamage,false);
            Bounty(victim);
            Stagger(victim,1.6f,3.5f);
            OpenCounter();
            Note("방패 밀치기  ·  기절  ·  반격 기회",.7f);
        }

        void ShieldFlight(float dt)
        {
            spin+=dt*1100f;
            if(flight==1)
            {
                flyAt+=flyWay*ThrowPace*dt;flown+=ThrowPace*dt;
                if(game.InField)foreach(var foe in foes.ToArray())
                {
                    if(!foe || !foe.Alive || cut.Contains(foe))continue;
                    Vector3 to=foe.transform.position+Vector3.up*.5f-flyAt;
                    if(to.magnitude>ThrowWide)continue;
                    cut.Add(foe);
                    int before=foe.Health,most=foe.Maximum;
                    if(!foe.TakeDamage(game.Forged(ThrowDamage)))continue;
                    StruckSlime(foe,foe.transform.position,before,most,game.Forged(ThrowDamage),false);
                    Bounty(foe);fx.Spark(flyAt);fx.Sound("Guard");
                }
                if(flown>=ThrowFar)flight=2;
            }
            else
            {
                Vector3 home=ShieldPalm.position, to=home-flyAt;
                float step=(ThrowPace+4)*dt;
                if(to.magnitude<=step+.18f || !rig.ShieldOut)
                {
                    flight=0;caughtAt=Now;shieldSeen=false;rig.ShieldFlying=false;
                    rig.Buzz(ShieldLeft,1f,.1f);
                    if(cut.Count>0){OpenCounter();Note("방패 회수  ·  "+cut.Count+"명 적중  ·  반격 기회",.8f);}
                    return;
                }
                flyAt+=to.normalized*step;
            }
            Vector3 flat=Vector3.ProjectOnPlane(flyWay,Vector3.up);
            shield.SetPositionAndRotation(flyAt,Quaternion.LookRotation(flat.sqrMagnitude>.01f?flat.normalized:Vector3.forward,Vector3.up)*Quaternion.Euler(0,spin,0));
            ShieldTint(new Color(.1f,.9f,.8f));
        }

        // Held up in front, facing the way the player does. How squarely is given back for the parry.
        bool ShieldUp(Quaternion facing,out float square)
        {
            square=0;
            if(!Shielded || !rig.ShieldOut || flight!=0 || !shield || !shield.gameObject.activeSelf)return false;
            Vector3 local=Quaternion.Inverse(facing)*(ShieldPalm.position-head.position);
            if(local.z<.12f || local.z>.95f || Mathf.Abs(local.x)>.42f || local.y<-.5f || local.y>.28f)return false;
            square=Vector3.Dot(ShieldFace,facing*Vector3.forward);
            return square>.45f;
        }

        // A slime's blow on the raised shield: nothing gets through.
        bool ShieldStops(FieldSlime attacker)
        {
            if(!ShieldUp(Facing,out _))return false;
            Vector3 to=Vector3.ProjectOnPlane(attacker.transform.position-head.position,Vector3.up);
            if(to.sqrMagnitude>.01f && Vector3.Dot(to.normalized,Facing*Vector3.forward)<.3f)return false;
            rig.Buzz(ShieldLeft,.9f,.14f);fx.Sound("Guard");
            fx.Spark(shield.position);
            Stagger(attacker,2.6f,5f);
            OpenCounter();
            Note("방패 패링  ·  적이 기절했습니다 — 반격 기회",.9f);
            return true;
        }
    }
}
