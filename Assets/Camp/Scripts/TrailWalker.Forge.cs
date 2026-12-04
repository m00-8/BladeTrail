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

        void Trade()
        {
            offerGoal=null;
            bool camp=Feet.z<=17;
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
            bool full=flask.mana?game.Mana>=WarriorRun.ManaCap:game.Flasks>=WarriorRun.FlaskCap;
            string refusal=!game.Chosen?"직업을 먼저 선택하세요":
                full?(flask.mana?"마력이 가득 찼습니다":"포션을 더 들 수 없습니다"):
                game.Gold<flask.price?"골드가 "+(flask.price-game.Gold)+" G 부족합니다":null;
            string detail=flask.mana?"강공격 "+flask.amount+"회를 즉시 충전   ·   마력 "+game.Mana+"/"+WarriorRun.ManaCap:
                "체력 40 회복   ·   포션 "+game.Flasks+"/"+WarriorRun.FlaskCap;
            if(!Taking(flask.title,flask.price,refusal,detail))return;
            if(flask.mana)
            {
                if(!game.BuyMana(flask.price,flask.amount))return;
                Bought(flask.title+" 구매  ·  마력 "+game.Mana);
            }
            else
            {
                if(!game.BuyFlask(flask.price))return;
                // The belt flask is put away when the last one is drunk.
                if(!potion.activeSelf){potion.SetActive(true);rig.ReturnPotion();}
                Bought(flask.title+" 구매  ·  포션 "+game.Flasks+"개");
            }
        }

        void Bounty(FieldSlime victim)
        {
            if(victim && !victim.Alive)
                game.Earn(WarriorRun.Bounty(victim.Kind==SlimeKind.Splitter,victim.Kind==SlimeKind.Fragment));
        }
    }
}
