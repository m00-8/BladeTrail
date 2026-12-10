using UnityEngine;
using UnityEngine.InputSystem;
using Role=BladeTrail.WarriorRun.Role;

namespace BladeTrail
{
    // Trading at the camp: the smith's rack, the potion stand, and the gold that slimes leave behind.
    public sealed partial class TrailWalker
    {
        CampForge forge;
        CampApothecary apothecary;
        CampKeeper[] keepers;
        string offerGoal, offerHelp;
        // The panel beside a ware: its name, its price, what it does, and how to buy it or why not.
        string offerTitle, offerCost, offerBody, offerHow;
        bool offerCan;
        float dwell;
        // A hand has to leave the wares before it can buy again.
        bool handAway=true;
        const float DwellToBuy=.9f;

        void PrepareForge()
        {
            forge=FindFirstObjectByType<CampForge>();
            apothecary=FindFirstObjectByType<CampApothecary>();
            keepers=FindObjectsByType<CampKeeper>(FindObjectsSortMode.None);
        }
        // With hands, each ware is something to hover over and take. Called once the rig is set up.
        void OfferWares()
        {
            if(!rig)return;
            if(forge)foreach(var w in forge.wares)if(w.node)rig.Offer(w,w.node,w.length,0);
            if(apothecary)foreach(var f in apothecary.wares)if(f.node)rig.Offer(f,f.node,f.height,f.height*.5f);
        }
        // What the grip closed on this frame, and the ware being offered just now.
        object taken,offered;

        // When each elixir wears off.
        float mightUntil, swiftUntil;
        bool swift;

        void Elixirs()
        {
            bool strong=Now<mightUntil, quick=Now<swiftUntil;
            if(game.Boost>100 && !strong)Note("힘의 영약 효과가 끝났습니다",1.4f);
            game.Empower(strong);
            if(swift && !quick)Note("신속의 영약 효과가 끝났습니다",1.4f);
            swift=quick;
            if(game.Chosen)rig.Pace=(Archer?1.25f:1f)*(quick?1+WarriorRun.ElixirHaste/100f:1f);
        }
        static string Left(float until,float now){ int s=Mathf.CeilToInt(until-now); return s/60+"분 "+s%60+"초 남음"; }

        bool mapShown=true;
        // Seconds of each elixir left, for the HUD.
        float MightLeft=>Mathf.Max(0,mightUntil-Now);
        float SwiftLeft=>Mathf.Max(0,swiftUntil-Now);

        // V reads a scroll of return: from anywhere outside the hall, back to the middle of the camp.
        void Recall()
        {
            // V on the keyboard; a click of the left stick in VR.
            var k=Keyboard.current;
            bool asked=desk?k!=null && k.vKey.wasPressedThisFrame:rig.RecallRequest;
            rig.RecallRequest=false;
            if(!asked || game.Finished || !game.Chosen)return;
            if(game.Scrolls==0){Note("귀환 주문서가 없습니다  ·  포션 상점에서 살 수 있습니다",1.5f);return;}
            if(game.Area==WarriorRun.Zone.Guardian){Note("전당 안에서는 주문서를 읽을 수 없습니다",1.5f);return;}
            if(RigDriver.InCamp(Feet)){Note("이미 캠프에 있습니다",1.2f);return;}
            if(!game.UseScroll())return;
            rig.CancelInput();
            hud.Fade();fx.Sound("Teleport");
            rig.Place(new Vector3(0,transform.position.y,1.5f),0);
            previousHead=head.position;
            Note("캠프로 돌아왔습니다  ·  남은 주문서 "+game.Scrolls+"장",1.8f);
        }

        void Trade()
        {
            offerGoal=offerTitle=null;
            Elixirs();
            // M folds the map away and brings it back.
            var keys=Keyboard.current;
            if(desk && keys!=null && keys.mKey.wasPressedThisFrame)mapShown=!mapShown;
            Recall();
            bool camp=RigDriver.InCamp(Feet);
            taken=rig.Taken;rig.Taken=null;
            var ware=forge && camp?(vr?forge.Touch(left.position,right.position):forge.Aim(eye)):null;
            // In VR the hand's own Hover event names the ware first; nearness is only the fallback.
            if(vr && camp && rig.Hovered is CampForge.Ware hoveredWare && !hoveredWare.sold)ware=hoveredWare;
            if(forge)forge.Focus(ware);
            var flask=ware==null && apothecary && camp?
                (vr?apothecary.Touch(left.position,right.position):apothecary.Aim(eye)):null;
            if(vr && camp && ware==null && rig.Hovered is CampApothecary.Ware hoveredFlask)flask=hoveredFlask;
            offered=ware!=null?(object)ware:flask;
            if(apothecary)apothecary.Focus(flask);
            if(ware!=null){if(ware.arrows>0)TradeArrows(ware);else TradeWeapon(ware);}
            else if(flask!=null)TradePotion(flask);
            else {dwell=0;handAway=true;if(camp)Greet();}
        }

        // A keeper speaks up when a customer stands at the counter with nothing in hand yet.
        void Greet()
        {
            if(keepers==null)return;
            foreach(var keeper in keepers)
            {
                if(!keeper || (Feet-keeper.Front).sqrMagnitude>2.6f*2.6f)continue;
                offerGoal=keeper.title+"  ·  "+(game.Chosen?keeper.line:"직업을 먼저 선택하세요");
                offerHelp="보유 "+game.Gold+" G";
                return;
            }
        }

        // True on the frame the offer is taken: the B key, or a hand kept on the ware.
        bool Taking(string title,int price,string refusal,string detail,string cost=null)
        {
            offerGoal=title+"  ·  "+price+" G  ·  "+(refusal??(!vr?"B 키로 구매":handAway?"그립을 쥐면 구매":"구매 완료"));
            offerHelp=detail+"   ·   보유 "+game.Gold+" G";
            offerTitle=title;offerCost=cost??price+" G";
            offerBody=detail.Replace("   ·   ","\n")+"\n보유 "+game.Gold+" G";
            offerHow=refusal??(!vr?"B 키로 구매":handAway?"그립을 쥐면 구매  ·  또는 손을 대고 기다리기":"구매 완료");
            offerCan=refusal==null;
            bool press;
            if(vr)
            {
                // The grip closing on the ware is a Select event; a hand left resting on it also buys.
                bool gripped=taken!=null && ReferenceEquals(taken,offered);
                dwell=refusal==null && handAway?dwell+Time.unscaledDeltaTime:0;
                press=gripped || dwell>=DwellToBuy;
                if(gripped)handAway=true;
            }
            else
            {
                var k=Keyboard.current;
                press=k!=null && Application.isFocused && k.bKey.wasPressedThisFrame;
            }
            if(!press)return false;
            dwell=0;
            if(refusal!=null){Note(refusal,1.3f);return false;}
            handAway=false;
            return true;
        }

        void Bought(string text,float seconds=1.9f)
        {
            fx.Sound("Select");hud.Flash(false);
            rig.Buzz(true,.5f,.1f);rig.Buzz(false,.5f,.1f);
            Note(text,seconds);
        }

        // The archer's last bow on the smith's rack: the bow of cleansing.
        CampForge.Ware purifier;
        CampForge.Ware Purifier
        {
            get
            {
                if(purifier==null && forge)
                    foreach(var w in forge.wares)if(w.role==Role.Archer && w.arrows==0 && w.tier>=WarriorRun.PurifierTier)purifier=w;
                return purifier;
            }
        }
        // Everything for that bow but the gold is in the bag.
        bool Mustered
        {
            get{var w=Purifier;return Archer && !game.HasPurifier && w!=null && game.Jelly>=w.jelly && game.Cores>=w.cores;}
        }
        // What an archer still lacks before the star in the hollow answers, in words; null when nothing.
        // A swordsman walks it as before, and so does the developer's run.
        string SealLack(){return !Archer || game.HasPurifier || game.Unlimited?null:"정화의 활이 있어야 깨어납니다";}
        // How far along that bow is, for the goal shown while standing in the hollow without it.
        string sealProgress;int sealProgressKey=-1;
        string SealProgress()
        {
            var w=Purifier;
            if(w==null)return "대장간의 정화의 활이 필요합니다";
            int key=game.Jelly*1000003+game.Cores*1009+game.Gold;
            if(key!=sealProgressKey)
            {
                sealProgressKey=key;
                sealProgress="대장간의 정화의 활이 필요합니다\n슬라임 젤리 "+Mathf.Min(game.Jelly,w.jelly)+"/"+w.jelly+
                    "   골렘 핵 "+Mathf.Min(game.Cores,w.cores)+"/"+w.cores+"   골드 "+Mathf.Min(game.Gold,w.price)+"/"+w.price;
            }
            return sealProgress;
        }

        void TradeWeapon(CampForge.Ware ware)
        {
            string refusal=!game.Chosen?"직업을 먼저 선택하세요":
                ware.role!=game.Class?(ware.role==Role.Archer?"궁수 전용 무기입니다":"검사 전용 무기입니다"):
                ware.tier<=game.Tier?"이미 더 좋은 무기를 쓰고 있습니다":
                game.Gold<ware.price?"골드가 "+(ware.price-game.Gold)+" G 부족합니다":
                game.Jelly<ware.jelly?"슬라임 젤리가 "+(ware.jelly-game.Jelly)+"개 부족합니다":
                game.Cores<ware.cores?"골렘 핵이 "+(ware.cores-game.Cores)+"개 부족합니다":
                game.Gems<ware.gems?"매혹의 수정이 "+(ware.gems-game.Gems)+"개 부족합니다":null;
            string bonus="공격력 +"+(ware.edge-100)+"%";
            // The bow of cleansing says what it is for.
            bool cleansing=ware==Purifier;
            string needs=(ware.jelly>0?"  +  슬라임 젤리 "+ware.jelly:"")+(ware.cores>0?"  +  골렘 핵 "+ware.cores:"")+(ware.gems>0?"  +  매혹의 수정 "+ware.gems:"");
            string detail=bonus+(cleansing?"  ·  골짜기의 봉인을 깨웁니다":"")+
                (ware.jelly>0?"   ·   슬라임 젤리 "+game.Jelly+"/"+ware.jelly+"  (초원의 슬라임)":"")+(ware.cores>0?"   ·   골렘 핵 "+game.Cores+"/"+ware.cores+"  (북쪽 채석장의 골렘)":"")+
                (ware.gems>0?"   ·   매혹의 수정 "+game.Gems+"/"+ware.gems+"  (북동 골짜기의 서큐버스)":"");
            if(!Taking(ware.title,ware.price,refusal,detail,needs.Length>0?ware.price+" G"+needs:null))return;
            if(!game.Buy(ware.role,ware.tier,ware.price,ware.edge,ware.cores,ware.gems,ware.jelly))return;
            forge.Sell(ware,Archer&&bow?bow.gameObject:relic);
            if(cleansing)Bought(ware.title+"을 얻었습니다  ·  "+bonus+"  ·  북동 골짜기의 오망성 봉인이 이 활에 깨어납니다",4.5f);
            else Bought(ware.title+" 구매  ·  "+bonus);
        }

        void TradePotion(CampApothecary.Ware flask)
        {
            var kind=flask.kind;
            bool mana=kind==CampApothecary.Kind.Mana || kind==CampApothecary.Kind.ManaPack;
            bool elixir=kind==CampApothecary.Kind.Might || kind==CampApothecary.Kind.Swift;
            bool might=kind==CampApothecary.Kind.Might;
            bool scroll=kind==CampApothecary.Kind.Recall;
            bool full=scroll?game.Scrolls>=WarriorRun.ScrollCap:!elixir && (mana?game.ManaFlasks>=WarriorRun.ManaFlaskCap:game.Flasks>=WarriorRun.FlaskCap);
            string refusal=!game.Chosen?"직업을 먼저 선택하세요":
                full?(scroll?"주문서를 더 들 수 없습니다":"포션을 더 들 수 없습니다"):
                game.Gold<flask.price?"골드가 "+(flask.price-game.Gold)+" G 부족합니다":null;
            int minutes=Mathf.RoundToInt(WarriorRun.ElixirSeconds/60);
            float until=might?mightUntil:swiftUntil;
            string detail=scroll?"사냥터에서 V 키를 누르면 캠프로 돌아옵니다   ·   주문서 "+game.Scrolls+"/"+WarriorRun.ScrollCap:elixir?(might?"공격력 +"+WarriorRun.ElixirBoost+"%":"이동 속도 +"+WarriorRun.ElixirHaste+"%")+"   ·   "+minutes+"분 지속"+(Now<until?"   ·   "+Left(until,Now):""):
                (mana?"마력 "+WarriorRun.ManaPerFlask+" 회복":"체력 40 회복")+(flask.amount>1?"   ·   "+flask.amount+"병":"")+
                "   ·   포션 "+(mana?game.ManaFlasks+"/"+WarriorRun.ManaFlaskCap:game.Flasks+"/"+WarriorRun.FlaskCap);
            if(!Taking(flask.title,flask.price,refusal,detail))return;
            if(scroll)
            {
                if(!game.BuyScroll(flask.price))return;
                Bought(flask.title+" 구매  ·  주문서 "+game.Scrolls+"장  ·  "+(vr?"왼쪽 스틱을 눌러 사용":"V 키로 사용"));
            }
            else if(elixir)
            {
                if(!game.BuyElixir(flask.price))return;
                if(might)mightUntil=Now+WarriorRun.ElixirSeconds;else swiftUntil=Now+WarriorRun.ElixirSeconds;
                fx.Sound("Potion");
                Bought(flask.title+"을 마셨습니다  ·  "+(might?"공격력 +"+WarriorRun.ElixirBoost+"%":"이동 속도 +"+WarriorRun.ElixirHaste+"%")+"  ·  "+minutes+"분");
            }
            else if(mana)
            {
                if(!game.BuyMana(flask.price,flask.amount))return;
                Bought(flask.title+" 구매  ·  포션 "+game.ManaFlasks+"개");
            }
            else
            {
                if(!game.BuyFlask(flask.price,flask.amount))return;
                Bought(flask.title+" 구매  ·  포션 "+game.Flasks+"개");
            }
        }

        // Gold and experience for a kill, by what was killed.
        void Bounty(FieldSlime victim)
        {
            if(!victim || victim.Alive)return;
            int gold,xp;
            switch(victim.Kind)
            {
                case SlimeKind.Splitter: gold=30;xp=22;break;
                case SlimeKind.Fragment: gold=10;xp=7;break;
                case SlimeKind.Golem: gold=70;xp=60;break;
                case SlimeKind.Succubus: gold=victim.Boss?1500:110;xp=victim.Boss?900:95;break;
                default: gold=15;xp=12;break;
            }
            game.Earn(gold);
            // What the smith needs for the better weapons. Only the bow of cleansing takes jelly, so only an
            // archer still without it picks it up, and only as much as the bow takes.
            bool mustered=Mustered;var last=Purifier;
            if((victim.Kind==SlimeKind.Basic || victim.Kind==SlimeKind.Splitter) && Archer && !game.HasPurifier && last!=null && game.Jelly<last.jelly)
            {
                game.Gather();Note("슬라임 젤리 +1   ·   "+game.Jelly+"/"+last.jelly,1.1f);
            }
            if(victim.Kind==SlimeKind.Golem){game.Loot(true);Note("골렘 핵 +1   ·   보유 "+game.Cores+"개",1.1f);}
            else if(victim.Kind==SlimeKind.Succubus)
            {
                // The queen pays for all the succubi who used to be here.
                int gems=victim.Boss?3:1;
                for(int i=0;i<gems;i++)game.Loot(false);
                Note((victim.Boss?"여왕의 보물  ·  골드 +"+gold+"   ·   ":"")+"매혹의 수정 +"+gems+"   ·   보유 "+game.Gems+"개",victim.Boss?3f:1.1f);
            }
            bool ready=!mustered && Mustered;
            if(game.GainXp(xp)>0)
            {
                Vector3 feet=Feet;feet.y=transform.position.y;
                skills.LevelUp(feet);fx.Sound("Win",.6f);hud.Flash(false);
                Note("레벨 업!  Lv."+game.Level+"   ·   공격력 +"+WarriorRun.PowerPerLevel+"%   체력 +"+WarriorRun.HealthPerLevel,2.2f);
            }
            // The last thing the bow was waiting for is said over everything else, a level gained included.
            if(ready)Note("정화의 활 재료가 모두 모였습니다  ·  캠프 대장간으로  ("+last.price+" G)",3.2f);
        }
    }
}
