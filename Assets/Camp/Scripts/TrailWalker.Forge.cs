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

        void Trade()
        {
            offerGoal=offerTitle=null;
            Elixirs();
            bool camp=Feet.z<=17 && Feet.z>=-12;
            var ware=forge && camp?(vr?forge.Touch(left.position,right.position):forge.Aim(eye)):null;
            if(forge)forge.Focus(ware);
            var flask=ware==null && apothecary && camp?
                (vr?apothecary.Touch(left.position,right.position):apothecary.Aim(eye)):null;
            if(apothecary)apothecary.Focus(flask);
            if(ware!=null)TradeWeapon(ware);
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
        bool Taking(string title,int price,string refusal,string detail)
        {
            offerGoal=title+"  ·  "+price+" G  ·  "+(refusal??(!vr?"B 키로 구매":handAway?"손을 대고 있으면 구매":"구매 완료"));
            offerHelp=detail+"   ·   보유 "+game.Gold+" G";
            offerTitle=title;offerCost=price+" G";
            offerBody=detail.Replace("   ·   ","\n")+"\n보유 "+game.Gold+" G";
            offerHow=refusal??(!vr?"B 키로 구매":handAway?"손을 대고 있으면 구매":"구매 완료");
            offerCan=refusal==null;
            bool press;
            if(vr)
            {
                dwell=refusal==null && handAway?dwell+Time.unscaledDeltaTime:0;
                press=dwell>=DwellToBuy;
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

        void Bought(string text)
        {
            fx.Sound("Select");hud.Flash(false);
            rig.Buzz(true,.5f,.1f);rig.Buzz(false,.5f,.1f);
            Note(text,1.9f);
        }

        void TradeWeapon(CampForge.Ware ware)
        {
            string refusal=!game.Chosen?"직업을 먼저 선택하세요":
                ware.role!=game.Class?(ware.role==Role.Archer?"궁수 전용 무기입니다":"검사 전용 무기입니다"):
                ware.tier<=game.Tier?"이미 더 좋은 무기를 쓰고 있습니다":
                game.Gold<ware.price?"골드가 "+(ware.price-game.Gold)+" G 부족합니다":null;
            string bonus="공격력 +"+(ware.edge-100)+"%";
            if(!Taking(ware.title,ware.price,refusal,bonus))return;
            if(!game.Buy(ware.role,ware.tier,ware.price,ware.edge))return;
            forge.Sell(ware,Archer&&bow?bow.gameObject:relic);
            Bought(ware.title+" 구매  ·  "+bonus);
        }

        void TradePotion(CampApothecary.Ware flask)
        {
            var kind=flask.kind;
            bool mana=kind==CampApothecary.Kind.Mana || kind==CampApothecary.Kind.ManaPack;
            bool elixir=kind==CampApothecary.Kind.Might || kind==CampApothecary.Kind.Swift;
            bool might=kind==CampApothecary.Kind.Might;
            bool full=!elixir && (mana?game.ManaFlasks>=WarriorRun.ManaFlaskCap:game.Flasks>=WarriorRun.FlaskCap);
            string refusal=!game.Chosen?"직업을 먼저 선택하세요":
                full?"포션을 더 들 수 없습니다":
                game.Gold<flask.price?"골드가 "+(flask.price-game.Gold)+" G 부족합니다":null;
            int minutes=Mathf.RoundToInt(WarriorRun.ElixirSeconds/60);
            float until=might?mightUntil:swiftUntil;
            string detail=elixir?(might?"공격력 +"+WarriorRun.ElixirBoost+"%":"이동 속도 +"+WarriorRun.ElixirHaste+"%")+"   ·   "+minutes+"분 지속"+(Now<until?"   ·   "+Left(until,Now):""):
                (mana?"마력 "+WarriorRun.ManaPerFlask+" 회복":"체력 40 회복")+(flask.amount>1?"   ·   "+flask.amount+"병":"")+
                "   ·   포션 "+(mana?game.ManaFlasks+"/"+WarriorRun.ManaFlaskCap:game.Flasks+"/"+WarriorRun.FlaskCap);
            if(!Taking(flask.title,flask.price,refusal,detail))return;
            if(elixir)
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
                case SlimeKind.Succubus: gold=110;xp=95;break;
                default: gold=15;xp=12;break;
            }
            game.Earn(gold);
            if(game.GainXp(xp)<=0)return;
            Vector3 feet=Feet;feet.y=transform.position.y;
            skills.LevelUp(feet);fx.Sound("Win",.6f);hud.Flash(false);
            Note("레벨 업!  Lv."+game.Level+"   ·   공격력 +"+WarriorRun.PowerPerLevel+"%   체력 +"+WarriorRun.HealthPerLevel,2.2f);
        }
    }
}
