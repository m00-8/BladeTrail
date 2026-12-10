using System;
using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BladeTrail.Healer
{
    // 본게임(MountainPass) 연결. 맵이 열리면 캠프 진열대 옆에 펜던트를 놓고, 손을 대고 그립을 쥐면 팀 VR 리그(TrailXR)에 PF_Healer를 얹는다.
    // 다른 직업 장비를 잡았다가도 펜던트를 다시 집으면 힐러로 돌아온다. 팀 씬은 안 바뀐다 (마법사 Lobby.MageInGame처럼 맵이 열린 뒤 오브젝트만 더한다).
    // 메뉴 Tools > Blade Trail > Healer > Play as Healer를 체크해 두면 집지 않아도 처음부터 힐러다.
    // 팀 게임 쪽 창구는 TrailWalker.Healer.cs (진행, 피해, 회복, 슬라임 공격 막기). 키보드 모드(TrailDesktop)에서는 안 붙는다.
    public class HealerInGame : MonoBehaviour
    {
        public const string GameScene = "MountainPass";
        const string LinkPath = "HealerGame/HealerGameLink";
        const float PickReach = 0.22f;
        // 임시 (12/10 시연): 힐러가 처음 붙을 때 궁 게이지를 가득 채운다. 시연이 끝나면 false로
        const bool StartWithFullGauge = true;

        TrailWalker walker;
        XROrigin origin;
        HealerGameLink link;
        HealerController healer;
        GameObject token;
        XRDirectInteractor[] hands = new XRDirectInteractor[0];
        bool rigReady, attaching, connected, chosen;
        Func<Collider, float, Vector3, bool> prevDeal;
        Func<Collider, bool> prevIsDamageable, prevIsAlive, prevIsBoss;
        Func<Collider, object> prevTargetOf;
        Action<float> prevHeal;
        Action<Transform, float> prevStagger;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
            OnLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);   // MountainPass를 바로 Play한 경우
        }

        static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != GameScene) return;
            // Test_Healer가 맵을 겹쳐 부른 경우에는 힐러가 이미 있다
            if (FindAnyObjectByType<HealerController>() || FindAnyObjectByType<HealerInGame>()) return;
            var go = new GameObject("Healer • in game");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<HealerInGame>();
        }

        IEnumerator Start()
        {
            chosen = Lobby.ChosenClass.Current == Lobby.PlayerClass.Healer;
            float warnAt = Time.unscaledTime + 10f;
            while (true)
            {
                if (!walker) walker = FindAnyObjectByType<TrailWalker>();
                if (walker && walker.isActiveAndEnabled && walker.HealerRigReady(out origin)) break;
                if (chosen && warnAt > 0f && Time.unscaledTime >= warnAt)
                {
                    warnAt = -1f;
                    Debug.LogWarning("[Healer] 본게임 VR 리그(TrailXR)를 아직 못 찾았다. 힐러는 헤드셋 모드에서만 붙는다 (Tools > Blade Trail > XR > Set Up PC VR)");
                }
                yield return null;
            }

            link = Resources.Load<HealerGameLink>(LinkPath);
            if (!link || !link.healerPrefab) { Debug.LogError("[Healer] Resources/" + LinkPath + " 에셋이나 그 안의 PF_Healer가 없다"); yield break; }
            hands = origin.GetComponentsInChildren<XRDirectInteractor>(true);
            BuildToken();
            rigReady = true;
            Debug.Log("[Healer] 본게임 준비: 캠프 진열대의 펜던트에 손을 대고 그립을 쥐면 힐러" + (chosen ? " (메뉴로 골라서 바로 붙임)" : ""));
            if (chosen) StartCoroutine(Attach());
        }

        // 진열대 옆에 띄워 두는 펜던트 (집는 표시일 뿐, 진짜 펜던트는 힐러가 붙으면 가슴에 걸린다)
        void BuildToken()
        {
            if (!walker.HealerRackSpot(out var at))
            {
                var head = walker.HealerHead;
                Vector3 f = head ? Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized : Vector3.forward;
                at = (head ? head.position : Vector3.up * 1.4f) + f * 1.2f + Vector3.down * 0.3f;
                Debug.LogWarning("[Healer] 캠프 진열대를 못 찾아서 펜던트를 시작 자리 앞에 놓는다");
            }
            else if (walker.HealerHead)
            {
                // 진열대 틀에 묻히지 않게 서 있는 쪽으로 조금 뺀다
                Vector3 toMe = Vector3.ProjectOnPlane(walker.HealerHead.position - at, Vector3.up);
                if (toMe.sqrMagnitude > 0.01f) at += toMe.normalized * 0.3f;
            }
            token = new GameObject("Healer • rack pendant");
            token.transform.SetParent(transform, false);
            token.transform.position = at;
            var prefab = link.healerPrefab.GetComponent<HealerController>().pendantPrefab;
            if (prefab)
            {
                var look = Instantiate(prefab, token.transform);
                look.name = "Pendant";
                look.transform.localPosition = Vector3.zero;
                look.transform.localRotation = Quaternion.identity;
                look.transform.localScale = Vector3.one * 2.2f;   // 진열대에서 눈에 띄게
                foreach (var c in look.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                foreach (var b in look.GetComponentsInChildren<Rigidbody>(true)) b.isKinematic = true;
            }
            else
            {
                var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                DestroyImmediate(ball.GetComponent<Collider>());
                ball.transform.SetParent(token.transform, false);
                ball.transform.localScale = Vector3.one * 0.12f;
            }
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font)
            {
                var label = new GameObject("Label").AddComponent<TextMesh>();
                label.transform.SetParent(token.transform, false);
                label.transform.localPosition = Vector3.up * 0.3f;
                label.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // 글자 앞면이 보는 사람 쪽
                label.font = font;
                label.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                label.text = "힐러 · 펜던트";
                label.anchor = TextAnchor.MiddleCenter;
                label.alignment = TextAlignment.Center;
                label.fontSize = 64;
                label.characterSize = 0.012f;
                label.color = new Color(1f, 0.9f, 0.55f);
            }
        }

        void Update()
        {
            if (!rigReady || !walker) return;
            if (connected && chosen) walker.HealerKeep();
            // 다른 장비를 잡아 직업이 바뀌면 힐러를 내려놓는다: 가슴 펜던트와 빛손이 사라지고 진열대 펜던트가 다시 놓인다
            if (healer && healer.gameObject.activeSelf && !attaching && !walker.HealerSelected) PutAway();
            // 진열대 펜던트는 힐러가 아닌 동안 늘 놓여 있다. 집는 것은 캠프에서 빈손일 때만
            bool onRack = !attaching && !walker.HealerPlaying;
            if (token && token.activeSelf != onRack) token.SetActive(onRack);
            if (!onRack || !token || !walker.HealerCanPick) return;

            var head = walker.HealerHead;
            if (head)
            {
                Vector3 to = Vector3.ProjectOnPlane(head.position - token.transform.position, Vector3.up);
                if (to.sqrMagnitude > 1e-4f) token.transform.rotation = Quaternion.LookRotation(to);
            }
            foreach (var hand in hands)
            {
                if (!hand || (hand.transform.position - token.transform.position).sqrMagnitude > PickReach * PickReach) continue;
                walker.HealerPrompt();
                if (hand.selectInput.ReadIsPerformed()) { StartCoroutine(Attach()); break; }
            }
        }

        void PutAway()
        {
            if (healer.Ult) healer.Ult.Cancel();
            foreach (var hand in new[] { healer.RightHand, healer.LeftHand })
                if (hand && hand.IsLit) hand.Consume();
            healer.gameObject.SetActive(false);
            Debug.Log("[Healer] 다른 직업으로 바뀌어 힐러를 내려놓았다 (진열대 펜던트를 다시 집으면 돌아온다)");
        }

        // 힐러를 얹는다. 내려놓았던 힐러면 다시 켠다
        IEnumerator Attach()
        {
            if (attaching) yield break;
            attaching = true;
            bool first = !healer;
            if (!healer)
            {
                healer = Instantiate(link.healerPrefab).GetComponent<HealerController>();
                if (!healer) { Debug.LogError("[Healer] PF_Healer에 HealerController가 없다"); attaching = false; yield break; }
                healer.name = "PF_Healer";
                healer.xrOrigin = origin;
            }
            else if (!healer.gameObject.activeSelf)
            {
                healer.gameObject.SetActive(true);
                yield return null;
            }
            float giveUp = Time.unscaledTime + 8f;
            while (healer && !healer.Ready)
            {
                if (Time.unscaledTime >= giveUp)
                {
                    Debug.LogError("[Healer] 본게임 리그에 힐러를 못 붙였다 (머리나 양손을 못 찾음)");
                    Destroy(healer.gameObject);
                    healer = null;
                    attaching = false;
                    yield break;
                }
                yield return null;
            }
            if (healer && walker)
            {
                if (!connected) Connect();
                walker.HealerJoin(healer);
                if (first && StartWithFullGauge) healer.SetGauge(healer.cfg.gaugeMax);
                Debug.Log("[Healer] 본게임에 힐러를 붙였다");
            }
            attaching = false;
        }

        // 힐러의 피해·회복 창구(HealerCombat)를 팀 게임으로 돌린다. 팀 적이 아니면 원래 처리(허수아비)로 넘긴다
        void Connect()
        {
            prevDeal = HealerCombat.DealDamage;
            prevIsDamageable = HealerCombat.IsDamageable;
            prevIsAlive = HealerCombat.IsAlive;
            prevIsBoss = HealerCombat.IsBoss;
            prevTargetOf = HealerCombat.TargetOf;
            prevHeal = HealerCombat.HealPlayer;
            prevStagger = HealerCombat.Stagger;
            connected = true;

            HealerCombat.TargetOf = c => { var foe = TrailWalker.HealerFoe(c); return foe ? foe : prevTargetOf(c); };
            HealerCombat.IsDamageable = c => TrailWalker.HealerFoe(c) ? walker && walker.HealerFoeAlive(c) : prevIsDamageable(c);
            HealerCombat.IsAlive = c => TrailWalker.HealerFoe(c) ? walker && walker.HealerFoeAlive(c) : prevIsAlive(c);
            HealerCombat.IsBoss = c => TrailWalker.HealerFoe(c) ? TrailWalker.HealerFoe(c) is GuardianTarget : prevIsBoss(c);
            HealerCombat.DealDamage = (c, amount, point) => TrailWalker.HealerFoe(c) ? walker && walker.HealerHit(c, amount) : prevDeal(c, amount, point);
            HealerCombat.HealPlayer = amount => { if (walker) walker.HealerMend(amount); };
            HealerCombat.Stagger = (enemy, seconds) => { };   // 팀 적에는 경직이 없다
            // 팀 장갑은 컨트롤러 조준 방향으로 돌아가 있다. 쥐는 자세(손 모델 좌표)를 보이는 장갑에 맞춘다
            HealerConfig.HandModelTurn = right =>
            {
                var hand = healer ? (right ? healer.RightHand : healer.LeftHand) : null;
                var glove = walker ? walker.HealerGlove(right) : null;
                if (!hand || !glove) return Quaternion.identity;
                return Quaternion.Inverse(hand.AttachPoint.rotation) * glove.rotation;
            };
        }

        void OnDestroy()
        {
            if (!connected) return;
            HealerCombat.DealDamage = prevDeal;
            HealerCombat.IsDamageable = prevIsDamageable;
            HealerCombat.IsAlive = prevIsAlive;
            HealerCombat.IsBoss = prevIsBoss;
            HealerCombat.TargetOf = prevTargetOf;
            HealerCombat.HealPlayer = prevHeal;
            HealerCombat.Stagger = prevStagger;
            HealerConfig.HandModelTurn = null;
        }
    }
}
