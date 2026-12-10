using UnityEditor;
using BladeTrail.Lobby;

namespace BladeTrail.Healer.EditorTools
{
    // 로비가 없어서 본게임(MountainPass)에서 힐러로 할지를 여기서 고른다. 이 PC의 PlayerPrefs에만 남는다 (기본 검사).
    public static class HealerChoice
    {
        const string Item = "Tools/Blade Trail/Healer/Play as Healer";

        [MenuItem(Item)]
        static void Toggle()
        {
            ChosenClass.Set(ChosenClass.Current == PlayerClass.Healer ? PlayerClass.Swordsman : PlayerClass.Healer);
            UnityEngine.Debug.Log("[Healer] 고른 직업: " + ChosenClass.Current);
        }

        [MenuItem(Item, true)]
        static bool Check()
        {
            Menu.SetChecked(Item, ChosenClass.Current == PlayerClass.Healer);
            return true;
        }

        // 명령줄 점검용: 본게임 연결 에셋이 PF_Healer를 가리키는지 본다
        public static void CheckLink()
        {
            var link = UnityEngine.Resources.Load<HealerGameLink>("HealerGame/HealerGameLink");
            bool ok = link && link.healerPrefab && link.healerPrefab.GetComponent<HealerController>();
            UnityEngine.Debug.Log("[Healer] 본게임 연결 에셋 " + (ok ? "OK" : "실패"));
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
