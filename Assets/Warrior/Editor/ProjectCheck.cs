#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
namespace BladeTrail.Editors
{
    public static class ProjectCheck
    {
        [MenuItem("Tools/Blade Trail/Validate Project")]
        public static void Validate()
        {
            if(EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("임포트와 컴파일을 마치고 Play 모드를 종료한 다음 검사하세요.");return;
            }
            TrailArtBuilder.EnsureReady();
            var missing=new List<string>();
            string map="Assets/BladeTrail/Scenes/MountainPass.unity";
            if(!AssetDatabase.LoadAssetAtPath<SceneAsset>(map)) missing.Add(map);
            bool enabled=false;
            foreach(var s in EditorBuildSettings.scenes) if(s.enabled && s.path==map) enabled=true;
            if(!enabled)missing.Add("빌드 씬 목록에 MountainPass 등록 필요");
            foreach(var key in new[]{"Adventurer","Gatekeeper","Hand_L","Hand_R"})
            {
                string path="Assets/Warrior/Art/Resources/TrailCharacters/"+key+".prefab";
                var obj=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if(!obj || !obj.GetComponentInChildren<TrailMotion>(true))missing.Add(key+" 캐릭터 또는 애니메이션");
            }
            var sword=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BladeTrail/Equipment/Sword.prefab");
            var rack=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BladeTrail/Equipment/CampEquipmentRack.prefab");
            if(!sword || !sword.GetComponent<CampSword>() || sword.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>(true).Length!=1)
                missing.Add("한손검 프리팹 또는 XR 잡기 구성");
            TrailBowBuilder.EnsureReady();
            var bow=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Archer/Equipment/Bow.prefab");
            var cord=bow?bow.GetComponent<CampBow>():null;
            if(!bow || !bow.GetComponent<CampSword>() || !cord || !cord.pivot || !cord.upperLimb || !cord.lowerLimb || !cord.arrow || !cord.bowString ||
                bow.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>(true).Length!=1)
                missing.Add("활 프리팹, 시위 구성 또는 XR 잡기 구성");
            if(rack && !rack.GetComponentInChildren<CampBow>(true))missing.Add("진열대의 활 (Tools > Blade Trail > Rebuild Bow)");
            var dagger=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BladeTrail/Jobs/Rogue/Prefabs/RogueEquipment.prefab");
            if(!dagger || !dagger.TryGetComponent<JobEquipment>(out var item) || item.job!=JobId.Rogue ||
                !dagger.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>())
                missing.Add("그림자 단검 프리팹 또는 도적 장비 설정");
            if(!rack || !rack.transform.Find("SwordsmanSlot") || !rack.transform.Find("ArcherSlot") || !rack.transform.Find("MageSlot"))
                missing.Add("캠프 장비 슬롯");
            if(!AssetDatabase.LoadAssetAtPath<UnityEngine.AI.NavMeshData>("Assets/BladeTrail/Navigation/SlimeMeadow.asset"))
                missing.Add("들판 NavMesh 베이크 데이터");
            string gen="Assets/Warrior/Art/Generated/";
            foreach(var action in new[]{"Idle","Overhead","Sweep","Rush","Double"})
            {
                AnimationClip c=AssetDatabase.LoadAssetAtPath<AnimationClip>(gen+"Gatekeeper_"+action+".anim");
                if(c==null || c.length<=0 || c.events.Length!=(action=="Idle"?0:action=="Double"?2:1))missing.Add(action+" 모션 또는 판정 이벤트");
            }
            if(!Resources.Load<Font>("TrailHud/TrailHangul"))missing.Add("한글 글꼴");
            foreach(var file in new[]{"TrailFX/Sigil","TrailHud/TrailOverlay","Valley/Patina","Valley/ValleyFloor","Air/Firelight","TrailWorld/PassSky","TrailWorld/WildGrasses","TrailTeleport"})
            {
                Shader shader=Resources.Load<Shader>(file);
                if(!shader || !shader.isSupported || ShaderUtil.ShaderHasError(shader))missing.Add(file+" 셰이더");
            }
            foreach(var file in new[]{"Select","Trace","Charge","Guard","Perfect","Hurt","Warning","Jump","Potion","Teleport","Open","Win","Lose","Dash","Pop","Ambient","Draw","Loose","Arrow"})
                if(!Resources.Load<AudioClip>("TrailSounds/"+file))missing.Add(file+" 음원");
            foreach(var file in new[]{"Astrarium","Hearth","Millstream","Nave"})
                if(!Resources.Load<AudioClip>("Air/"+file))missing.Add(file+" 환경음");
            foreach(var file in new[]{"camp","Wayside","Rim","Vale","citadel","LDoor","RDoor","Orrery","Wheel","Vial","FirA","FirB","FirC","OakA","OakB","RockA","RockB","BloomA","BloomB","Fern"})
            {
                var mesh=AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Warrior/Valley/Meshes/"+file+".asset");
                if(!mesh || mesh.vertexCount==0 || mesh.subMeshCount==0)missing.Add(file+" 환경 모델");
            }
            foreach(var file in new[]{"Flagstone","Meadow","Path","Stone","Iron","Moss","Cloth","Marble","Slate","Bark","Leather","Oak"})
                if(!Resources.Load<Texture2D>("ValleyTiles/"+file) || !Resources.Load<Texture2D>("ValleyTiles/"+file+"_N"))missing.Add(file+" 재질 맵");
            if(!Resources.Load<Texture2D>("ValleyTiles/Splat"))missing.Add("지형 마스크");
            string msg=missing.Count==0 ? "씬 등록, 한손검·활·그림자 단검, 장비 슬롯, 들판 NavMesh, 계곡 환경, 캐릭터 4개, 수문장 모션과 이벤트, 글꼴, 셰이더, 음원 검사를 통과했습니다.\nPlay 모드와 헤드셋 동작은 별도로 확인하세요."
                : "다음 항목을 확인하세요.\n"+string.Join("\n",missing);
            if(missing.Count>0)Debug.LogError(msg);else Debug.Log(msg);
            EditorUtility.DisplayDialog("Blade Trail | 프로젝트 점검",msg,"확인");
        }
    }
}
#endif
