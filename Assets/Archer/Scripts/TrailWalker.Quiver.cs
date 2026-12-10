using System.Collections.Generic;
using UnityEngine;
using Role=BladeTrail.WarriorRun.Role;

namespace BladeTrail
{
    // The archer's quiver: the arrows left in it, the one in the hand on its way to the string, the
    // basket of arrows on the smith's counter, and what is said when there are none.
    public sealed partial class TrailWalker
    {
        readonly Transform[] heldArrow=new Transform[2];
        int arrowsShown=-1;
        // The arrow lies along the hand that holds it, its nock just behind the fingers.
        static readonly Vector3 HeldNock=new Vector3(0,-.004f,-.03f);

        // Once the bow, the forge and the body are there, and before the wares are offered.
        void PrepareQuiver()
        {
            if(!bow || !bow.arrow)return;
            var arrow=bow.arrow.gameObject;
            for(int i=0;i<2;i++)
            {
                var copy=Instantiate(arrow,i==0?left:right,false);
                copy.name=i==0?"Arrow • left hand":"Arrow • right hand";
                copy.transform.localPosition=HeldNock;
                copy.transform.localRotation=Quaternion.identity;
                copy.transform.localScale=Vector3.one;
                copy.SetActive(false);
                heldArrow[i]=copy.transform;
            }
            if(ranger)ranger.Stock(arrow);
            StockForge(arrow);
        }

        // A tall oak basket of arrows at the customer's edge of the smith's counter, on the side of the
        // bows. Touched, or looked at with B, it sells a bundle; it is never sold out.
        void StockForge(GameObject arrow)
        {
            if(!forge)return;
            Material[] wood=null;
            foreach(var part in bow.GetComponentsInChildren<MeshRenderer>(true))
                if(part.name=="Riser" && part.sharedMaterials.Length>=3){wood=part.sharedMaterials;break;}
            if(wood==null)return;
            const string Title="화살 묶음";
            const float Tall=.3f;
            var node=new GameObject(Title).transform;
            node.SetParent(forge.transform,false);
            // The middle of the ware: the basket stands on the counter top, the arrows rise out of it.
            node.localPosition=new Vector3(.12f,1.08f+.42f,2.4f);
            var basket=new GameObject("Basket");
            basket.transform.SetParent(node,false);
            basket.transform.localPosition=new Vector3(0,-.42f,0);
            // oak, leather, brass, as the bow's riser wears them, and the dark inside of the basket
            var hollow=new Material(wood[1]){name="Arrow basket inside"};
            if(hollow.HasProperty("_Color"))hollow.color=hollow.color*.18f;
            var kit=new TrailKit(4);
            kit.Tube(Vector3.zero,Vector3.up*Tall,.064f,.074f,20,0);
            kit.Tube(Vector3.up*(Tall-.003f),Vector3.up*(Tall+.0008f),.0705f,.0705f,20,3);
            kit.Ring(Vector3.up*Tall,Vector3.up,.075f,.007f,28,1);
            foreach(float y in new[]{.05f,.19f})kit.Ring(Vector3.up*y,Vector3.up,.066f+.01f*y/Tall,.0045f,28,2);
            for(int i=0;i<12;i++)
            {
                float a=i*Mathf.PI*2/12;
                Vector3 n=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                kit.Slab(n*(.066f+.0045f)+Vector3.up*(Tall*.5f),Quaternion.LookRotation(n,Vector3.up)*Quaternion.Euler(-2,0,0),new Vector3(.006f,Tall*.96f,.004f),0);
            }
            var mesh=kit.Bake("Arrow basket",new[]{wood[0],wood[1],wood[2],hollow},out var worn);
            basket.AddComponent<MeshFilter>().sharedMesh=mesh;
            basket.AddComponent<MeshRenderer>().sharedMaterials=worn;
            for(int i=0;i<14;i++)
            {
                float a=i*2.4f,r=Mathf.Sqrt((i+.5f)/14)*.052f;
                Vector3 off=new Vector3(Mathf.Cos(a)*r,0,Mathf.Sin(a)*r);
                Vector3 down=-(Vector3.up+off*2.2f).normalized;
                var copy=Instantiate(arrow,basket.transform,false);
                copy.name="Arrow "+(i+1);
                float stick=.44f+.05f*((i*5)%7)/6f;
                copy.transform.localPosition=Vector3.up*Tall+off-down*stick;
                copy.transform.localRotation=Quaternion.LookRotation(down,off.sqrMagnitude>1e-6f?off:Vector3.forward)*Quaternion.Euler(0,0,i*53);
                copy.transform.localScale=Vector3.one;
                copy.SetActive(true);
            }
            var ware=new CampForge.Ware{title=Title,role=Role.Archer,tier=0,price=WarriorRun.ArrowPrice,edge=100,arrows=WarriorRun.ArrowBundle,node=node,length=.84f};
            var all=new List<CampForge.Ware>(forge.wares){ware};
            forge.wares=all.ToArray();
        }

        void TradeArrows(CampForge.Ware ware)
        {
            string refusal=!game.Chosen?"직업을 먼저 선택하세요":!Archer?"궁수만 쓰는 화살입니다":
                game.Arrows>=WarriorRun.QuiverCap?"화살통이 가득 찼습니다":
                game.Gold<ware.price?"골드가 "+(ware.price-game.Gold)+" G 부족합니다":null;
            string detail="화살 "+ware.arrows+"발   ·   화살통 "+game.Arrows+" / "+WarriorRun.QuiverCap;
            if(!Taking(ware.title,ware.price,refusal,detail))return;
            if(!game.BuyArrows(ware.price,ware.arrows))return;
            Bought(ware.title+" 구매  ·  화살 "+game.Arrows+" / "+WarriorRun.QuiverCap);
        }

        // Every frame, after the bow: what the quiver holds, the arrow in the hand, and what to say.
        void QuiverStep()
        {
            bool archer=Archer && !game.Finished;
            // No arrow is taken while the bow is with the smith, and what is said is why.
            bool away=BowAway;
            rig.ArrowsLeft=archer && !away && (game.Arrows>0 || game.Unlimited);
            rig.QuiverSeen=archer && ranger && ranger.isActiveAndEnabled;
            if(rig.QuiverSeen){rig.QuiverMouth=ranger.QuiverMouthWorld;rig.QuiverOut=ranger.QuiverOut;}
            if(rig.QuiverEmpty){rig.QuiverEmpty=false;Note(away?BowIsAway:"화살이 없습니다  ·  대장간에서 살 수 있습니다",1.6f);}
            if(rig.NoArrow){rig.NoArrow=false;if(archer)Note(away?BowIsAway:game.Arrows>0?"어깨 뒤 화살통에서 화살을 꺼내 시위에 거세요":"화살이 없습니다  ·  대장간에서 살 수 있습니다",1.6f);}
            // The fingers have just closed on an arrow in the quiver.
            if(rig.ArrowHand!=takenBy)
            {
                takenBy=rig.ArrowHand;
                if(takenBy>=0 && heldArrow[takenBy] && !rig.Pulling)Take(takenBy);
            }
            bool drawing=false;
            for(int i=0;i<2;i++)
            {
                if(!heldArrow[i])continue;
                bool show=archer && rig.ArrowHand==i && !rig.Pulling && rig.Held && rig.Bow;
                if(heldArrow[i].gameObject.activeSelf!=show){heldArrow[i].gameObject.SetActive(show);carried[i]=false;}
                if(!show){sliding[i]=false;continue;}
                Carry(i,heldArrow[i]);
                drawing|=sliding[i];
            }
            // The arrow in the hand or on the string has left the quiver.
            int inQuiver=game.Arrows-(rig.ArrowHand>=0 || rig.Pulling?1:0), seen=inQuiver*2+(drawing?1:0);
            if(ranger && seen!=arrowsShown){arrowsShown=seen;ranger.ShowArrows(Mathf.Max(0,inQuiver),drawing);}
        }

        // An arrow is drawn out of the quiver the way it went in. The fingers close on the nock of the one
        // nearest them and bring it into the hand; until its point is out of the leather the shaft runs
        // through the mouth of the quiver wherever the hand takes the nock, and it rasps as it slides.
        // Free of the quiver it swings on the fingers to lie along the hand, with the weight of a shaft
        // that a quick hand leaves behind for a moment. Near the string it finds its place on the bow,
        // so that the arrow on the string takes over exactly where this one is.
        const float ArrowLength=.752f;
        int takenBy=-1; float takenAt;
        Vector3 takenFrom;
        readonly bool[] sliding=new bool[2], carried=new bool[2];
        readonly float[] rasp=new float[2];
        readonly Quaternion[] arrowTurn=new Quaternion[2];
        readonly Vector3[] arrowSpin=new Vector3[2], handPace=new Vector3[2], lastNock=new Vector3[2];

        void Take(int i)
        {
            Vector3 nock=heldArrow[i].parent.TransformPoint(HeldNock);
            bool quiver=ranger && ranger.isActiveAndEnabled;
            takenFrom=quiver?ranger.Take(nock):nock;
            takenAt=Time.time;
            sliding[i]=quiver;carried[i]=false;rasp[i]=0;
        }

        void Carry(int i,Transform arrow)
        {
            var palm=arrow.parent;
            float dt=Mathf.Clamp(Time.deltaTime,1e-4f,.05f), length=ArrowLength*arrow.lossyScale.z;
            Vector3 nock=palm.TransformPoint(HeldNock);
            // The first moments: from where it stood in the quiver into the fingers.
            nock=Vector3.Lerp(takenFrom,nock,Mathf.SmoothStep(0,1,(Time.time-takenAt)/.09f));
            if(!carried[i]){lastNock[i]=nock;handPace[i]=Vector3.zero;}
            // The hand's pace, smoothed so that the tremble of tracking does not shake the arrow.
            Vector3 pace=Vector3.Lerp(handPace[i],(nock-lastNock[i])/dt,.35f), push=(pace-handPace[i])/dt;
            handPace[i]=pace;lastNock[i]=nock;
            if(sliding[i] && !(ranger && ranger.isActiveAndEnabled))sliding[i]=false;
            if(sliding[i])
            {
                Vector3 mouth=ranger.QuiverMouthWorld,outward=ranger.QuiverOut,through=mouth-nock;
                float gone=through.magnitude, scale=ranger.transform.lossyScale.y;
                // Out of the leather, or brought round in front of the shoulder: it is free.
                bool clear=gone>=length*.9f || Vector3.Dot(nock-mouth,ranger.transform.forward)>.3f*scale;
                if(!clear)
                {
                    // Below the mouth it can only point straight down into the quiver.
                    float above=Vector3.Dot(-through,outward)/scale;
                    Vector3 point=Vector3.Slerp(-outward,through/Mathf.Max(gone,1e-4f),Mathf.SmoothStep(0,1,(above-.02f)/.08f));
                    Vector3 up=Vector3.ProjectOnPlane(palm.up,point);
                    var turn=Quaternion.LookRotation(point,up.sqrMagnitude>1e-4f?up:palm.right);
                    // How fast it turns as it slides, so that it swings on when it comes free.
                    if(carried[i])arrowSpin[i]=Vector3.Lerp(arrowSpin[i],Spin(arrowTurn[i],turn)/dt,.5f);
                    else arrowSpin[i]=Vector3.zero;
                    arrowTurn[i]=turn;carried[i]=true;
                    arrow.SetPositionAndRotation(nock,turn);
                    // The fletchings and the shaft rasp on the leather as it comes.
                    rasp[i]+=pace.magnitude*dt;
                    if(rasp[i]>.04f*scale){rasp[i]=0;rig.Buzz(i==0,.06f,.012f);}
                    return;
                }
                sliding[i]=false;
                rig.Buzz(i==0,.18f,.025f);
            }
            // Along the hand, or on the string when the hand is there. Still behind the shoulder, the
            // hand has not turned it yet and it hangs point down from the fingers; it comes to lie
            // along the hand as the hand comes round in front, the point swinging forward under it.
            Quaternion want=palm.rotation;
            if(ranger && ranger.isActiveAndEnabled)
            {
                Vector3 front=ranger.transform.forward;
                float ahead=Vector3.Dot(nock-ranger.QuiverMouthWorld,front)/ranger.transform.lossyScale.y;
                float lie=Mathf.SmoothStep(0,1,(ahead-.25f)/.4f);
                if(lie<1)
                {
                    Vector3 hang=(Vector3.down+front*.4f).normalized, up=Vector3.ProjectOnPlane(palm.up,hang);
                    want=Quaternion.Slerp(Quaternion.LookRotation(hang,up.sqrMagnitude>1e-4f?up:front),want,lie);
                }
            }
            Vector3 at=nock;
            float onString=0;
            if(bow && bow.arrow && rig.Held && rig.Bow)
            {
                Vector3 rest=bow.transform.TransformPoint(bow.NockRest);
                onString=Mathf.SmoothStep(0,1,1-((nock-rest).magnitude-.07f)/.2f);
                if(onString>0){want=Quaternion.Slerp(want,bow.arrow.rotation,onString);at=Vector3.Lerp(nock,bow.arrow.position,onString*.8f);}
            }
            if(!carried[i]){arrowTurn[i]=want;arrowSpin[i]=Vector3.zero;carried[i]=true;}
            // A damped spring on the turn, a little under critical, so that it settles with one small
            // overswing; the hand's own pull leaves the point behind as a shaft held by one end does.
            const float W=21f,Z=.55f;
            Vector3 shaft=arrowTurn[i]*Vector3.forward;
            push=Vector3.ClampMagnitude(push,60f);
            Vector3 spin=arrowSpin[i]+(Spin(arrowTurn[i],want)*(W*W)-arrowSpin[i]*(2*Z*W)+Vector3.Cross(shaft,-push)*(1.2f/length))*dt;
            spin=Vector3.ClampMagnitude(spin,30f);
            Quaternion turned=spin.sqrMagnitude>1e-8f?Quaternion.AngleAxis(spin.magnitude*dt*Mathf.Rad2Deg,spin)*arrowTurn[i]:arrowTurn[i];
            // At the string it settles exactly.
            turned=Quaternion.Slerp(turned,want,onString*onString);
            arrowSpin[i]=spin;arrowTurn[i]=turned;
            arrow.SetPositionAndRotation(at,turned);
        }

        // The turn from one way to another as a vector along its axis, in radians, the short way round.
        static Vector3 Spin(Quaternion from,Quaternion to)
        {
            Quaternion d=to*Quaternion.Inverse(from);
            if(d.w<0){d.x=-d.x;d.y=-d.y;d.z=-d.z;d.w=-d.w;}
            d.ToAngleAxis(out float angle,out Vector3 axis);
            if(float.IsNaN(axis.x) || angle<1e-3f)return Vector3.zero;
            return axis*(angle*Mathf.Deg2Rad);
        }

        // An arrow has been loosed: a word when the quiver runs low.
        void Spent()
        {
            if(game.Arrows==10)Note("화살이 10발 남았습니다",1.3f);
            else if(game.Arrows==0)Note("화살을 다 썼습니다  ·  대장간에서 살 수 있습니다",1.8f);
        }
    }
}
