using UnityEngine;

namespace BladeTrail.Healer
{
    // 궁 문짝 그림 (12/9 기획 "문이나 사슬 에셋 있으면 그거 써라"): 팀 맵 성문 문짝 메시·재질을 가리키기만 한다 (Warrior/Valley 파일은 안 건드림).
    // Resources/HealerUlt/UltGateArt.asset. 없거나 비면 UltGate가 코드 판 문짝(HealerUltGate 셰이더)으로 그린다
    [CreateAssetMenu(menuName = "BladeTrail/Healer/Ult Gate Art")]
    public class UltGateArt : ScriptableObject
    {
        [Tooltip("왼쪽 문짝: 경첩이 원점, +X로 뻗음 (팀 성문 Warrior/Valley/Meshes/LDoor)")]
        public Mesh leftLeaf;
        [Tooltip("오른쪽 문짝: 경첩이 원점, -X로 뻗음 (팀 성문 RDoor)")]
        public Mesh rightLeaf;
        [Tooltip("부분 메시 순서대로 재질 (팀 성문 문짝과 같은 Gold·Iron·Oak)")]
        public Material[] leafMaterials;

        public bool Valid => leftLeaf && rightLeaf && leafMaterials != null && leafMaterials.Length > 0;

        // 12/10 천상의 문 A안 (기획 "a로 해"): Tripo로 만든 대리석·금 문틀 + 문짝 (VFX/Ult/Models/HeavenGate, 에디터 HealerUltGateArtBake가 채움).
        // 문틀 메시: 바닥 가운데가 원점, 문 구멍 양옆 기둥 앞면이 z 0, 몸통은 z < 0(플레이어 반대쪽). 문 구멍 반폭이 ultGateWidth/2가 되게 키운다
        [Tooltip("문틀 메시 (없으면 코드 판 금빛 문틀)")]
        public Mesh frame;
        public Material[] frameMaterials;
        [Tooltip("문틀 전체 반폭 ÷ 문 구멍 반폭 (메시 단위와 상관없이 배율을 구하는 데 씀)")]
        public float frameOuter;
        [Tooltip("트레이서리 아래 끝(양옆) 높이 ÷ 문 구멍 반폭: 문짝 높이(ultGateHeight)를 여기에 맞춘다")]
        public float frameSpring;

        // 12/10 기획 "한 문짝씩 십자가 정 중앙에 1개, 십자가 근처에 3개, 십자가 아래쪽 다른 문양에 2개, … 틈에 있는 경첩에서 먼 문양에 1개씩. 총 14개":
        //   사슬이 붙는 문양 자리 (문짝 메시 로컬, 앞면 위). HeavenGateAnchors.json에서 굽는다
        public Vector3[] leftLeafOrnaments;
        public Vector3[] rightLeafOrnaments;

        // 12/10 기획 "사라질때는 그냥 흐릿하게 페이드 아웃": 흐려질 때 바꿔 끼는 Standard Fade 재질 (에셋이라 빌드에 반투명 변형이 들어간다)
        public Material[] leafFadeMaterials;
        public Material[] frameFadeMaterials;

        public bool HasFrame => frame && frameMaterials != null && frameMaterials.Length > 0 && frameOuter > 0f;

        public static UltGateArt Load()
        {
            var a = Resources.Load<UltGateArt>("HealerUlt/UltGateArt");
            return a && a.Valid ? a : null;
        }
    }
}
