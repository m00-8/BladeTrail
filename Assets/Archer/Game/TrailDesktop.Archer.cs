using UnityEngine;
using UnityEngine.InputSystem;
namespace BladeTrail
{
    // Keyboard and mouse for the bow.
    public sealed partial class TrailDesktop
    {
        CampBow bow;
        float pull;

        // Hold to draw, let go to loose. Right click lets the string down. Every shot starts with an
        // arrow from the quiver: the right hand goes back over the shoulder for it and brings it to the
        // string, and only then does the draw begin. With the quiver empty nothing is drawn.
        // The hand reaches the quiver at Grasp, and the arrow's point is out of it at Clear.
        const float FetchTime=.4f, Grasp=.36f, Clear=.6f;
        float fetchAt=-1; bool asked;
        // 0 to 1 while the hand fetches an arrow, 1 once it is on the string, -1 with none.
        float Fetch=>fetchAt<0?-1:Mathf.Clamp01((Time.time-fetchAt)/FetchTime);
        void DrawBow(Keyboard k,Mouse m,bool armed,float dt)
        {
            swordPose.Clear();Charging=false;
            bool hold=armed && drink<0 && sip<0 && ((m!=null && m.leftButton.isPressed)||k.kKey.isPressed);
            if(Pulling && m!=null && m.rightButton.wasPressedThisFrame){CancelInput();hold=false;}
            if(!hold){fetchAt=-1;asked=false;}
            else if(fetchAt<0 && !asked)
            {
                asked=true;
                if(ArrowsLeft)fetchAt=Time.time;else QuiverEmpty=true;
            }
            bool nocked=Fetch>=1;
            pull=hold&&nocked?Mathf.Min(1,pull+Mathf.Min(dt,.07f)/.62f):0;
            Pulling=hold&&nocked;
            // The arrow is in the hand from the moment the hand reaches the quiver.
            ArrowHand=Fetch>=Grasp?(LeftHeld?1:0):-1;
        }

        // A skill is shot with a draw of its own: the bow comes up, the string is snatched back and let
        // go, and the view moves with it. The piercing shot is drawn back, held a breath on the aim and
        // loosed level, and kicks; the storm is loosed with the bow canted flat; the rain is loosed along
        // the aim wherever the player holds it, the bow canted only a little, and the view stays on the
        // aim: the arrow arches up only if it was aimed up (TrailSkills.Archer.cs).
        // The ultimate is drawn slowly and held, the view sinking a little into the stance, and kicks
        // hardest of all. The storm and the rain are snatched back and held while the arrow on the string
        // is filled with the skill (TrailSkills.Windup.cs): the stance is taken as fast as the string comes
        // back, and the hold tightens a little up to the loose.
        // Every skill takes its time on the string: 1 is drawn in .55 s and held on the aim for .3 s more,
        // 2, 3 and 4 are held while the arrow fills, each longer than the last.
        const float CastDraw=.85f, CastPull=.55f, CastEnd=1.37f, StormDraw=1.6f, RainDraw=2f, Snatch=.22f, UltimateDraw=2.6f, UltimateEnd=3.25f;
        int cast=-1; float castAt, castDraw=CastDraw, castEnd=CastEnd, castPull=CastDraw, castRise=CastDraw; bool castLoosed;
        Quaternion viewTurn=Quaternion.identity;
        public override Quaternion ViewTurn=>viewTurn;
        public override float SkillCast(int skill)
        {
            if(!Held || !Bow || !bow)return 0;
            cast=skill;castAt=Time.time;castLoosed=false;
            castDraw=skill==3?UltimateDraw:skill==1?StormDraw:skill==2?RainDraw:CastDraw;
            castEnd=skill==3?UltimateEnd:castDraw+CastEnd-CastDraw;
            bool held=skill==1||skill==2;
            castPull=held?Mathf.Min(castDraw,Snatch):skill==0?CastPull:castDraw;castRise=held?Mathf.Min(castDraw,Snatch+.08f):skill==0?CastPull:castDraw;
            return castDraw;
        }
        // Seconds into the skill's shot, or -1.
        float Casting()
        {
            if(cast<0)return -1;
            float since=Time.time-castAt;
            if(since>castEnd || !Held || !Bow){cast=-1;return -1;}
            return since;
        }
        // Where the drawing hand sits from the nock, in its own space: back and down from the string so
        // that the hooked fingers of TrailGrasp.Draw close round it at the nock.
        static readonly Vector3 StringHand=new Vector3(.0168f,.0198f,-.0366f);
        // Whether the right hand is on the string: drawn by the player, or held back for a skill up to
        // its release.
        public bool OnString{get{if(Pulling)return true;float since=Casting();return since>=0 && since<castDraw;}}
        // 1 with the string back, easing away after the release.
        float CastHold(float since){ return Mathf.SmoothStep(0,1,since/castRise)*(1-Mathf.SmoothStep(0,1,(since-castDraw)/(castEnd-castDraw))); }
        // The desktop archer's view glows (TrailBloom); anyone else's is left as it is.
        TrailBloom bloom;
        public void Bloom(bool on)
        {
            if(!eye)return;
            if(!bloom)
            {
                if(!on)return;
                bloom=eye.gameObject.AddComponent<TrailBloom>();
                bloom.Hud=eye.transform.Find("Trail • journey");
            }
            if(bloom.enabled!=on)bloom.enabled=on;
        }
        // The view a cast leaves on the eyes, with any blow trembling through it. Both stay out of the aim.
        Quaternion CastView(){return CastPose()*Tremble();}
        // A blow felt through the view: a short, sharp tremble that dies away, strongest for a blow close
        // by. Blows that come together do not add up past the hardest of them.
        float shake,shakeSeed;
        const float ShakePitch=3f,ShakeYaw=2f,ShakeRoll=1.6f,ShakeSettle=1.8f;
        public override void Shake(float amount)
        {
            amount=Mathf.Clamp01(amount);
            if(amount<=shake)return;
            shake=amount;shakeSeed=Random.value*100f;
        }
        Quaternion Tremble()
        {
            if(shake<=0)return Quaternion.identity;
            shake=Mathf.Max(0,shake-Time.unscaledDeltaTime*ShakeSettle);
            // Felt as the square, so a small blow is a twitch and a great one rocks the view.
            float t=Time.unscaledTime*22f,felt=shake*shake;
            float x=Mathf.PerlinNoise(shakeSeed,t)*2-1,y=Mathf.PerlinNoise(shakeSeed+13.7f,t)*2-1,z=Mathf.PerlinNoise(shakeSeed+29.1f,t)*2-1;
            return Quaternion.Euler(x*ShakePitch*felt,y*ShakeYaw*felt,z*ShakeRoll*felt);
        }
        Quaternion CastPose()
        {
            float since=Casting();
            if(since<0)return Quaternion.identity;
            float held=CastHold(since), kick=since<castDraw?0:Mathf.Exp(-(since-castDraw)*(cast==3?8f:13f));
            // Held on the string, a small tremble that tightens up to the loose.
            float hold=since<castDraw?Mathf.InverseLerp(castPull,castDraw,since):0, tremor=.22f*hold*hold*Mathf.Sin(since*57f);
            if(cast==0)return Quaternion.Euler(1.8f*held-5.5f*kick+.6f*tremor,.8f*held,-2.6f*kick);
            if(cast==3)
            {
                // A tremble in the held draw that grows until the release.
                float strain=since<castDraw?Mathf.SmoothStep(0,1,since/castDraw):0;
                return Quaternion.Euler(2.4f*held-12f*kick+.35f*strain*Mathf.Sin(since*61f),.25f*strain*Mathf.Sin(since*47f),-4f*kick);
            }
            if(cast==1)return Quaternion.Euler(3.2f*held-6.5f*kick+tremor,-2.6f*kick,8f*held-2f*kick);
            return Quaternion.Euler(1.2f*held-4.5f*kick+tremor,0,1.5f*kick);
        }

        // 0 with the bow carried low at the side, 1 with it up in front of the eyes.
        float raise, follow, level; int raised=-1;
        // Brings the bow up in front of the eyes for so long with no hand on the string: it is held up to
        // be seen (TrailWalker.Rite.cs).
        public void Present(float seconds){follow=Mathf.Max(follow,Time.time+seconds);}
        // A bow with wings on its limbs is held canted when it is up, its upper limb leaning out to the
        // right by so many degrees (to the left in the mirrored grip), so that the wings stand clear of the aim. The arrow still leaves
        // along the aim: the bow is turned about it. Set by the walker for the bow in hand.
        [System.NonSerialized] public float Cant;

        // The left-hand pose described below is mirrored for a right-handed grip.
        // At rest the bow is carried upright, close in at the left side, turned a little outward, and the
        // right arm hangs by the hip. To shoot, the bow arm reaches out from the lower left and stands
        // the bow upright just right of the centre of the view. The right hand comes in from the lower
        // right to take the string at the bow, then draws it back under the right eye, so that the
        // arrow runs from the bow down to the lower right of the view and still leaves for its centre.
        // The bow stays up for a moment after the arrow has gone. Everything rides on the breath.
        void PoseBow(Transform v,Quaternion f)
        {
            // The player's own draw comes before a skill's.
            float since=Pulling?-1:Casting();
            bool casting=since>=0, taut=Pulling||(casting && since<castDraw);
            float held=casting?CastHold(since):0, drawn01=casting?(taut?Mathf.SmoothStep(0,1,since/castPull):0):pull;
            if(Pulling||casting)follow=Time.time+.35f;
            if(raised!=Time.frameCount)
            {
                raised=Time.frameCount;
                bool up=Pulling||casting||fetchAt>=0||Time.time<follow;
                raise=Mathf.MoveTowards(raise,up?1:0,Time.deltaTime/(casting?.11f:up?.16f:.3f));
                // The arrow goes where the bow points, so with a hand on the string the bow is brought
                // onto the centre of the view at once, ahead of the rest of the lift.
                level=Pulling||casting?Mathf.MoveTowards(level,1,Time.deltaTime/.05f):Mathf.Min(level,Mathf.SmoothStep(0,1,raise));
            }
            float lift=Mathf.SmoothStep(0,1,raise);
            Quaternion look=v.rotation;
            int side=LeftHeld?-1:1;
            // A breath every four seconds or so lifts the hands a little, with a slower drift sideways.
            float t=Time.time;
            Vector3 breath=new Vector3(.004f*Mathf.Sin(t*.83f)+.0015f*Mathf.Sin(t*2.9f),.007f*Mathf.Sin(t*1.55f)+.002f*Mathf.Sin(t*3.7f),0);
            Vector3 grip=v.position+look*(Vector3.Lerp(new Vector3(side*.27f,-.27f,.42f),new Vector3(-side*.09f,-.17f,.52f),lift)+breath+
                held*(cast==1?new Vector3(-.1f,-.04f,.05f):cast==2?new Vector3(-.04f,.02f,.02f):new Vector3(-.02f,.02f,0)));
            Vector3 aim=Vector3.Slerp(look*new Vector3(side*.3f,.12f,1).normalized,(v.position+v.forward*42f-grip).normalized,level);
            // Taken from the back, the bow swings in over the left shoulder.
            float o=Out();
            grip=Vector3.Lerp(v.position+f*new Vector3(side*.26f,.16f,-.32f),grip,o);
            Quaternion hold=Quaternion.LookRotation(aim,look*Vector3.up)*Quaternion.Euler(Mathf.Lerp(25,0,level),0,0)*Quaternion.Euler(0,0,-side*(Mathf.Lerp(8,0,lift)-Cant*lift-(casting?(cast==1?78f:cast==2?12f:0)*held:0)))*Quaternion.Euler(-95*(1-o),0,side*40*(1-o));
            bow.transform.SetPositionAndRotation(grip,hold);
            // The bow hand closes round the grip with its knuckles up the bow and the back of the hand
            // outward. The hand is set from the bow itself, so that the palm lies on the leather and the
            // fingers of TrailGrasp close exactly round it, with the index finger just under the arrow
            // pass. Round the grip it is turned until its forearm runs back towards the left shoulder,
            // as a bow arm is held; the fingers fit within these limits. The arm comes first, though:
            // with the bow canted flat for a skill the hand only leans that way, and the forearm still
            // comes in level from the shoulder instead of dropping in from above.
            var gripHand=LeftHeld?left:right;
            var drawHand=LeftHeld?right:left;
            {
                Vector3 back=grip-(v.position+look*new Vector3(side*.27f,-.17f,.08f)), arm=Quaternion.Inverse(hold)*back;
                Quaternion round=hold*TrailGrasp.BowTurn(Mathf.Clamp(Mathf.Atan2(-side*arm.x,arm.z)*Mathf.Rad2Deg,TrailGrasp.MinRound,TrailGrasp.MaxRound),side);
                Quaternion fist=Quaternion.RotateTowards(Quaternion.LookRotation(back.normalized,side*(hold*Vector3.right)),round,14f);
                gripHand.SetPositionAndRotation(grip+hold*TrailGrasp.BowPalm(Quaternion.Inverse(hold)*fist,side),fist);
            }
            Vector3 rest=bow.transform.TransformPoint(0,bow.shelf,0);
            PullPoint=rest-aim*(bow.braceHeight+bow.fullDraw*drawn01);
            if(casting)
            {
                if(taut)bow.Pull(PullPoint);
                else if(!castLoosed){castLoosed=true;bow.Relax();}
            }
            // The right forearm comes in from the right shoulder, the back of the hand to the eyes.
            // Reaching for the string it points up the view at the bow; drawn, the elbow is out to the right.
            Quaternion drawn=Quaternion.LookRotation(look*Vector3.Slerp(new Vector3(side*.3f,.38f,.8f).normalized,new Vector3(side*.36f,.17f,.24f).normalized,Mathf.SmoothStep(0,1,drawn01)),look*Vector3.up)*Quaternion.Euler(0,0,side*70);
            Vector3 low=v.position+f*new Vector3(-side*.36f,-.66f,0)+look*(breath*.6f);
            // Let go, the hand opens by the cheek and falls away to the hip.
            // On the string the palm sits behind it, so that the fingers hook round it at the nock.
            Vector3 to=taut?PullPoint+drawn*new Vector3(-side*StringHand.x,StringHand.y,StringHand.z):v.position+look*new Vector3(-side*.16f,-.22f,.05f);
            Vector3 hand=Vector3.Lerp(low,to,lift);
            Quaternion turn=Quaternion.Slerp(f*Quaternion.Euler(80,0,0)*Quaternion.Euler(0,0,side*90),drawn,lift);
            // Fetching an arrow, the hand swings up past the right ear, the elbow high, and comes down on
            // the nocks standing in the quiver's mouth. It draws the arrow straight up out of the quiver
            // until the point is clear, then brings it forward over the shoulder and down to the string,
            // slowing as it gets there; the arrow swings round on the fingers to lie along the bow.
            float fetch=Pulling?-1:Fetch;
            if(fetch>=0)
            {
                Vector3 mouth=QuiverSeen?QuiverMouth:v.position+f*new Vector3(.14f,-.17f,-.31f);
                Vector3 outward=QuiverSeen?QuiverOut:f*new Vector3(.17f,.98f,-.03f).normalized;
                Vector3 nocks=mouth+outward*.17f, clear=mouth+outward*.68f+f*new Vector3(.04f,0,.12f);
                Quaternion reach=f*Quaternion.LookRotation(new Vector3(-side*.1f,1f,-.5f),Vector3.back);
                Quaternion rise=f*Quaternion.LookRotation(new Vector3(-side*.15f,1f,.3f),Vector3.back);
                Vector3 nock=Vector3.Lerp(low,PullPoint+drawn*new Vector3(-side*StringHand.x,StringHand.y,StringHand.z),lift);
                if(fetch<Grasp)
                {
                    // Quick off the mark, slowing onto the arrows.
                    float k=1-Mathf.Pow(1-fetch/Grasp,2.2f);
                    hand=Arc(hand,v.position+f*new Vector3(-side*.34f,.12f,-.04f),nocks,k);
                    turn=Quaternion.Slerp(turn,reach,Mathf.SmoothStep(0,1,k));
                }
                else if(fetch<Clear)
                {
                    float k=Mathf.SmoothStep(0,1,(fetch-Grasp)/(Clear-Grasp));
                    hand=Vector3.Lerp(nocks,clear,k);
                    turn=Quaternion.Slerp(reach,rise,k);
                }
                else
                {
                    float s=(fetch-Clear)/(1-Clear), k=s*s*(3-2*s)*(1-.25f*s*(1-s));
                    hand=Arc(clear,clear+f*new Vector3(side*.06f,.02f,.42f),nock,k);
                    turn=Quaternion.Slerp(rise,drawn,Mathf.SmoothStep(0,1,Mathf.Min(1,s*1.25f)));
                }
            }
            drawHand.SetPositionAndRotation(hand,turn);
        }

        static Vector3 Arc(Vector3 from,Vector3 bend,Vector3 to,float t)
        {
            float u=1-t;
            return u*u*from+2*u*t*bend+t*t*to;
        }
    }
}
