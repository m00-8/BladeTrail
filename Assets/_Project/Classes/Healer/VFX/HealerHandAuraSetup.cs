using System.Collections;
using UnityEngine;

namespace BladeTrail.Healer
{
    // 12/9 손 빛(HealerHandAura)을 PF_Healer가 직접 양손 모델에 붙인다 (기획 "붙일 방법 알아봐" → "진행해").
    // 전엔 테스트 리그(HealerDevRig)만 붙여서, PF_Healer만 놓은 게임엔 손 빛(과 검기 쏠 때 빨려 듦)이 없었다.
    // 손 모델 찾는 순서: 칸(rightHandModel / leftHandModel) → 잡기 판정(Interactor) 밑 → 잡기 판정의 부모 밑에 나란히 놓인 것.
    //  - 테스트 리그: 손 모델이 잡기 판정 밑에 있다
    //  - 전사 리그(TrailWalker + TrailXR): 손 모델과 잡기 판정이 같은 손바닥 밑에 나란히 있다
    //  부모가 반대 손 잡기 판정까지 품고 있으면(카메라 오프셋 등) 그 밑은 안 찾는다 (반대 손 모델을 집지 않게).
    //  손 모델 = SkinnedMeshRenderer를 품은 것. 힐러 준비 뒤 findTimeout초 안에 못 찾으면 경고 한 줄 남기고 그 손은 빛 없이 간다.
    // 재료(머티리얼·매끈한 노멀 메시)는 VFX/HandAura 파일. 에디터 메뉴(HealerOrbLookDev.WireHandAuraToPrefab)가 이 칸에 넣는다
    [DisallowMultipleComponent]
    public class HealerHandAuraSetup : MonoBehaviour
    {
        public HealerController healer;
        [Header("손 모델 (비우면 잡기 판정 밑 → 그 옆에서 찾는다)")]
        public Transform rightHandModel;
        public Transform leftHandModel;
        [Header("손 빛 재료 (VFX/HandAura)")]
        public Material material;
        public Material maskMaterial, depthMaterial, veilMaterial, veilDepthMaterial, streakMaterial;
        [Tooltip("전사 손 모델(Hand_R / Hand_L)용 매끈한 노멀 메시. 정점 수가 다른 손 모델이면 안 쓰이고 원래 노멀로 부풀린다")]
        public Mesh smoothMeshR, smoothMeshL;
        [Tooltip("힐러 준비 뒤 손 모델이 생기길 기다리는 시간(초). 리그를 코드로 늦게 만드는 팀용")]
        public float findTimeout = 5f;

        public HealerHandAura Right { get; private set; }
        public HealerHandAura Left { get; private set; }

        IEnumerator Start()
        {
            if (!healer) healer = GetComponent<HealerController>();
            if (!healer || !material) yield break;
            while (!healer.Ready)
            {
                if (!healer) yield break;
                yield return null;
            }
            float giveUp = Time.time + findTimeout;
            while (true)
            {
                if (!Right) Right = TryAdd(healer.RightHand, rightHandModel, smoothMeshR, healer.rightInteractor, healer.leftInteractor);
                if (!Left) Left = TryAdd(healer.LeftHand, leftHandModel, smoothMeshL, healer.leftInteractor, healer.rightInteractor);
                if ((Right && Left) || Time.time >= giveUp) break;
                yield return new WaitForSeconds(0.2f);
            }
            if (!Right) Debug.LogWarning("[Healer] 오른손 모델(SkinnedMeshRenderer)을 못 찾아 손 빛을 안 붙였다. PF_Healer의 HealerHandAuraSetup.rightHandModel 칸에 손 모델을 넣어 줘", this);
            if (!Left) Debug.LogWarning("[Healer] 왼손 모델(SkinnedMeshRenderer)을 못 찾아 손 빛을 안 붙였다. PF_Healer의 HealerHandAuraSetup.leftHandModel 칸에 손 모델을 넣어 줘", this);
        }

        HealerHandAura TryAdd(HandLight light, Transform slot, Mesh smooth, Component interactor, Component other)
        {
            if (!light) return null;
            var model = slot ? slot.gameObject : FindHandModel(interactor ? interactor.transform : null, other ? other.transform : null);
            if (!model) return null;
            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (skins.Length == 0) return null;
            var aura = model.GetComponent<HealerHandAura>();
            if (aura) return aura;   // 이미 누가 붙였으면 그대로 쓴다 (한 손 모델에 하나만 붙는다)
            aura = model.AddComponent<HealerHandAura>();
            aura.hand = light;
            aura.material = material;
            aura.maskMaterial = maskMaterial;
            aura.depthMaterial = depthMaterial;
            aura.veilMaterial = veilMaterial;
            aura.veilDepthMaterial = veilDepthMaterial;
            aura.streakMaterial = streakMaterial;
            aura.leftHand = !light.isRight;
            aura.targets = skins;
            aura.smoothMeshes = new Mesh[skins.Length];
            for (int i = 0; i < skins.Length; i++) aura.smoothMeshes[i] = smooth;   // 정점 수가 다르면 HealerHandAura가 안 쓴다
            return aura;
        }

        // 손 모델 루트: 잡기 판정 밑에서 먼저, 없으면 잡기 판정의 부모 밑에 나란히 놓인 것에서 (부모가 반대 손 잡기 판정도 품으면 안 찾음)
        public static GameObject FindHandModel(Transform interactor, Transform otherInteractor)
        {
            if (!interactor) return null;
            var m = ModelUnder(interactor, null);
            if (m) return m;
            var p = interactor.parent;
            if (!p || (otherInteractor && otherInteractor.IsChildOf(p))) return null;
            return ModelUnder(p, interactor);
        }

        // root 바로 아래 자식 중 SkinnedMeshRenderer를 품은 첫 번째 (skip 가지는 건너뜀). root 자체에 붙어 있으면 root
        static GameObject ModelUnder(Transform root, Transform skip)
        {
            foreach (var s in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var t = s.transform;
                if (skip && t.IsChildOf(skip)) continue;
                if (t == root) return root.gameObject;
                while (t.parent != root) t = t.parent;
                return t.gameObject;
            }
            return null;
        }
    }
}
