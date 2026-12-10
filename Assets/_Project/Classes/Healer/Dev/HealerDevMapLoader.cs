using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BladeTrail.Healer.Dev
{
    // Test_Healer 씬 전용: Play 하면 팀 맵(MountainPass)을 원본은 건드리지 않고 겹쳐 불러온다.
    // 전사 게임(Player 오브젝트의 TrailWalker: 자기 리그·HUD·보스 조우)은 끄고, 하늘·조명·풀(TrailWorld)과 바람 소리(ValleyAir)를 켠다.
    // 슬라임 들판(Slime Meadow)은 힐러 리그를 플레이어로 삼아 따로 켠다 (검기·창이 슬라임에 맞고, 슬라임 몸통 공격은 가드로 판정).
    // 전사 코드는 이름으로만 찾는다 (그쪽에서 이름을 바꿔도 컴파일은 안 깨지고 경고만 뜬다).
    [DefaultExecutionOrder(-400)]
    public class HealerDevMapLoader : MonoBehaviour
    {
        public string mapScenePath = "Assets/BladeTrail/Scenes/MountainPass.unity";
        [Tooltip("이 이름의 컴포넌트가 붙은 오브젝트를 통째로 끈다 (전사 게임 진행·카메라)")]
        public string[] disableObjectsWith = { "BladeTrail.TrailWalker" };
        [Tooltip("맵 분위기를 만드는 전사 코드: 타입 이름 → Build 호출")]
        public bool buildWorldVisuals = true;
        [Tooltip("전사 게임이 세우던 캐릭터를 같은 자리에 세운다: 정찰병(캠프), 보스 Gatekeeper(별의 문 앞)")]
        public bool spawnWarriorCharacters = true;
        [Tooltip("본게임에선 보스가 조우 전까지 숨어 있다. 테스트에선 보이게 세워 둔다")]
        public bool showBoss = true;
        [Tooltip("슬라임 들판(SlimeField)을 힐러 리그 기준으로 켠다. 들판은 캠프 북쪽 z 27~58 (키 0으로 이동)")]
        public bool startSlimes = true;
        public HealerDevRig rig;

        public Component Slimes { get; private set; }   // BladeTrail.SlimeField
        public int SlimeAttacks { get; private set; }   // 슬라임 점프가 플레이어에 닿은 횟수
        EventInfo slimeHitEvent;
        Delegate slimeHitHandler;

        public GameObject Scout { get; private set; }
        public GameObject Boss { get; private set; }

        public bool Ready { get; private set; }
        public Scene Map { get; private set; }
        public Vector3 StartPosition { get; private set; }

        void Awake()
        {
            if (!rig) rig = FindAnyObjectByType<HealerDevRig>();
            if (startSlimes) HealerDevSlimes.Install();   // 셀프 테스트가 피해 함수를 감싸기 전에 끼워 둔다
            var loaded = SceneManager.GetSceneByPath(mapScenePath);
            if (loaded.IsValid() && loaded.isLoaded) { Setup(loaded); return; }   // 이미 열려 있으면 다시 안 불러온다

            SceneManager.sceneLoaded += OnSceneLoaded;
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                mapScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
#else
            SceneManager.LoadSceneAsync(System.IO.Path.GetFileNameWithoutExtension(mapScenePath), LoadSceneMode.Additive);
#endif
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Slimes && slimeHitEvent != null && slimeHitHandler != null) slimeHitEvent.RemoveEventHandler(Slimes, slimeHitHandler);
            HealerDevSlimes.Uninstall();
        }

        // 불러온 씬의 Awake·OnEnable 다음, Start 전에 불린다 → 전사 게임 Start가 돌기 전에 끈다
        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != mapScenePath) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Setup(scene);
        }

        void Setup(Scene map)
        {
            Map = map;
            Transform start = null;
            foreach (var go in FindWith(map, disableObjectsWith))
            {
                if (!start) start = go.transform;
                go.SetActive(false);
            }
            if (!start) Debug.LogWarning("[Healer] 맵에서 Player(TrailWalker)를 못 찾았다. 시작 위치는 (0,0,0)");

            SceneManager.SetActiveScene(map);   // 하늘·안개·주변광은 맵 씬 설정을 쓴다

            if (buildWorldVisuals)
            {
                var host = new GameObject("Healer Dev • map visuals");
                SceneManager.MoveGameObjectToScene(host, map);   // TrailWorld는 자기 씬의 렌더러를 모은다
                var world = AddByName(host, "BladeTrail.TrailWorld");
                Call(world, "Build");
                var air = AddByName(host, "BladeTrail.ValleyAir");
                var head = rig ? rig.head.transform : (Camera.main ? Camera.main.transform : null);
                Call(air, "Build", head, Find(map, "Mill wheel"), Find(map, "Astrarium"));
            }

            if (spawnWarriorCharacters) SpawnCharacters(map);
            if (startSlimes) StartSlimes(map);

            // 힐러 리그를 Player 자리에, 허수아비는 땅 위에
            StartPosition = start ? start.position : Vector3.zero;
            if (rig)
            {
                var o = rig.origin.transform;
                o.SetPositionAndRotation(start ? start.position : o.position, start ? Quaternion.Euler(0f, start.eulerAngles.y, 0f) : o.rotation);
                if (HealerDevRig.GroundAt(o.position, out float y)) o.position = new Vector3(o.position.x, y, o.position.z);
            }
            foreach (var d in FindObjectsByType<HealerTestDummy>(FindObjectsSortMode.None))
            {
                var p = d.transform.position;
                if (HealerDevRig.GroundAt(p, out float y)) d.transform.position = new Vector3(p.x, y + 1f, p.z);
            }
            Ready = true;
            Debug.Log($"[Healer] 맵 불러옴: {map.name} (전사 게임 끔, 시작 위치 {StartPosition})");
        }

        // 위치·방향은 TrailWalker.Start 값 그대로 (전사 쪽이 바꾸면 여기도 맞춰야 한다)
        void SpawnCharacters(Scene map)
        {
            Scout = HealerDevWarriorArt.Create("Adventurer", null);
            if (Scout) Scout.transform.SetPositionAndRotation(new Vector3(-1.26f, 0f, 2.7f), Quaternion.Euler(0f, 149f, 0f));

            Boss = HealerDevWarriorArt.Create("Gatekeeper", null);
            if (Boss)
            {
                var placeholder = Find(map, "Guardian of the pass");   // 맵에 있던 옛 보스 모형 (전사 게임도 새 모델이 있으면 끈다)
                if (placeholder) placeholder.gameObject.SetActive(false);
                Boss.transform.SetPositionAndRotation(new Vector3(0f, 0.04f, 104f), Quaternion.Euler(0f, 180f, 0f));
                Boss.SetActive(showBoss);
            }
            foreach (var go in new[] { Scout, Boss })
                if (go && go.scene != map) SceneManager.MoveGameObjectToScene(go, map);
        }

        // TrailWalker가 하던 순서 그대로: 걸을 수 있는 땅 등록 → 들판 시작(플레이어 = 머리)
        void StartSlimes(Scene map)
        {
            Slimes = FirstWith(map, "BladeTrail.SlimeField");
            if (!Slimes) { Debug.LogWarning("[Healer] 맵에서 슬라임 들판(BladeTrail.SlimeField)을 못 찾았다. 슬라임 없이 진행"); return; }
            CallStatic("BladeTrail.ValleyWalk", "Clear");
            CallStatic("BladeTrail.ValleyLayout", "Register");   // internal이라 NonPublic으로 찾는다
            var head = rig ? rig.head.transform : (Camera.main ? Camera.main.transform : null);
            Call(Slimes, "Begin", head);

            slimeHitEvent = Slimes.GetType().GetEvent("PlayerHit");
            var onHit = GetType().GetMethod(nameof(OnSlimeHit), BindingFlags.NonPublic | BindingFlags.Instance);
            try
            {
                // 이벤트는 Action<FieldSlime>, 받는 쪽은 Component (매개변수 반공변으로 묶인다)
                slimeHitHandler = Delegate.CreateDelegate(slimeHitEvent.EventHandlerType, this, onHit);
                slimeHitEvent.AddEventHandler(Slimes, slimeHitHandler);
            }
            catch (Exception e)
            {
                slimeHitHandler = null;
                Debug.LogWarning($"[Healer] 슬라임 공격 연결 실패 (슬라임은 맞지만 공격은 안 들어옴): {(e.InnerException ?? e).Message}");
            }

            bool running = Slimes.GetType().GetProperty("Running")?.GetValue(Slimes) is true;
            Debug.Log($"[Healer] 슬라임 들판 {(running ? "켬" : "못 켬")} ({Slimes.name}, 활성 {Slimes.gameObject.activeInHierarchy})");
        }

        // 슬라임 점프가 닿는 순간 (한 번 점프에 한 번)
        void OnSlimeHit(Component slime)
        {
            SlimeAttacks++;
            if (rig) rig.AttackFrom(slime ? slime.transform : null, true, "슬라임");
        }

        static Component FirstWith(Scene scene, string typeName)
        {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                    if (mb && mb.GetType().FullName == typeName) return mb;
            return null;
        }

        static void CallStatic(string typeName, string method)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(typeName);
                if (t == null) continue;
                var m = t.GetMethod(method, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, Type.EmptyTypes, null);
                if (m == null) { Debug.LogWarning($"[Healer] {typeName}.{method} 없음"); return; }
                try { m.Invoke(null, null); }
                catch (Exception e) { Debug.LogWarning($"[Healer] {typeName}.{method} 실패: {(e.InnerException ?? e).Message}"); }
                return;
            }
            Debug.LogWarning($"[Healer] {typeName}을 못 찾았다 (전사 코드 이름이 바뀌었나?)");
        }

        static IEnumerable<GameObject> FindWith(Scene scene, string[] typeNames)
        {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                    if (mb && Array.IndexOf(typeNames, mb.GetType().FullName) >= 0)
                        yield return mb.gameObject;
        }

        static Transform Find(Scene scene, string name)
        {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == name) return t;
            return null;
        }

        static Component AddByName(GameObject host, string typeName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(typeName);
                if (t != null && typeof(Component).IsAssignableFrom(t)) return host.AddComponent(t);
            }
            Debug.LogWarning($"[Healer] 맵 분위기용 {typeName}을 못 찾았다 (전사 코드 이름이 바뀌었나?). 맵은 그대로 쓴다");
            return null;
        }

        static void Call(Component c, string method, params object[] args)
        {
            if (!c) return;
            try
            {
                var m = c.GetType().GetMethod(method);
                if (m == null) { Debug.LogWarning($"[Healer] {c.GetType().Name}.{method} 없음"); return; }
                m.Invoke(c, m.GetParameters().Length == 0 ? null : args);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Healer] {c.GetType().Name}.{method} 실패: {(e.InnerException ?? e).Message}");
            }
        }
    }
}
