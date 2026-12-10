using UnityEngine;

namespace BladeTrail
{
    [PreferBinarySerialization]
    public sealed class CourtCompany : ScriptableObject
    {
        public GameObject crimson, iron, oathblade;
        public Mesh crimsonMesh, ironMesh, bladeMesh, halberd, shield, effigy, royalGlove, watchGlove;
        public Material livery;
        public AnimationClip[] crimsonClips, ironClips;
        public static readonly string[] Actions = { "Idle", "March", "Overhead", "Sweep", "Rush", "Double", "Hit", "Death" };

        public CourtKnight Spawn(bool royal, Transform parent)
        {
            var actor = new GameObject(royal ? "Igris" : "Throne guard");
            actor.transform.SetParent(parent, false);
            var knight = actor.AddComponent<CourtKnight>();
            knight.Build(this, royal);
            return knight;
        }
    }
}

