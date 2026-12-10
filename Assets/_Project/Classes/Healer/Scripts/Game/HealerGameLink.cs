using UnityEngine;

namespace BladeTrail.Healer
{
    // 본게임에서 힐러 프리팹(PF_Healer)을 불러오기 위한 연결 고리. Resources/HealerGame/HealerGameLink 에셋 하나만 둔다.
    public class HealerGameLink : ScriptableObject
    {
        public GameObject healerPrefab;
    }
}
