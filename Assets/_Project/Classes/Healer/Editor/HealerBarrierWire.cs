using UnityEditor;
using UnityEngine;

namespace BladeTrail.Healer.EditorTools
{
    // 12/9 기획 "이 다음에 가드 임시원판에서 우리걸로 교체해": PF_Healer의 barrierPrefab 칸에 고른 빛 방패 PF_HealerBarrier_D_kite73을 넣는다
    //  (12/8 기획 "0.73으로 가고" → 광채·일렁임·막 덮개 60%까지 "이대로 OK"). 다른 칸은 안 건드린다.
    // 방패 에셋(메시·텍스처·머티리얼·프리팹)은 메뉴 8(HealerBarrierDev)이 만든다. 그 파일은 안 고치고 여기서 연결만 한다.
    // 되돌리기: PF_Healer의 Barrier Prefab 칸을 비우면 지름 0.8m 임시 원판 + 점광원으로 돌아간다 (HealerController.MakeBarrier).
    // 테스트 씬(메뉴 3·4)을 만들 때도 불린다. 명령줄: -executeMethod BladeTrail.Healer.EditorTools.HealerBarrierWire.WireBarrierToPrefab -healerBarrierWire
    public static class HealerBarrierWire
    {
        public const string Chosen = "D_kite73";

        [MenuItem("BladeTrail/Healer/12. 빛 방패(D_kite73)를 PF_Healer 가드에 연결")]
        static void WireFromMenu() => WireBarrierToPrefab();

        public static void WireBarrierToPrefab()
        {
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>(HealerBarrierDev.PrefabPath(Chosen));
            if (pf && !pf.GetComponent<HealerBarrierVisual>()) pf = null;
            bool ok = false, changed = false;
            var root = pf ? PrefabUtility.LoadPrefabContents(HealerOrbLookDev.HealerPrefabPath) : null;
            try
            {
                var hc = root ? root.GetComponentInChildren<HealerController>(true) : null;
                if (hc)
                {
                    if (hc.barrierPrefab != pf)
                    {
                        hc.barrierPrefab = pf;
                        PrefabUtility.SaveAsPrefabAsset(root, HealerOrbLookDev.HealerPrefabPath);
                        changed = true;
                    }
                    ok = true;
                }
            }
            finally
            {
                if (root) PrefabUtility.UnloadPrefabContents(root);
            }
            if (changed) AssetDatabase.SaveAssets();
            Debug.Log(ok ? $"[Healer] 빛 방패 {Chosen}를 PF_Healer 가드에 연결: {(changed ? "넣음" : "이미 들어 있음")}"
                         : $"[Healer] 빛 방패 연결 실패: PF_HealerBarrier_{Chosen}(HealerBarrierVisual, 메뉴 8로 만듦) 또는 PF_Healer(HealerController)가 없다");
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-healerBarrierWire") >= 0) EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
