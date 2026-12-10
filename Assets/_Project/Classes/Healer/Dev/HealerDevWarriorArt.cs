using System;
using System.Reflection;
using UnityEngine;

namespace BladeTrail.Healer.Dev
{
    // 전사 쪽 캐릭터 에셋(손 Hand_L/Hand_R, 정찰병 Adventurer, 보스 Gatekeeper)을 테스트 씬에 불러온다.
    // 전사 코드(BladeTrail.TrailArt)는 이름으로만 부른다: 그쪽이 바뀌어도 우리 컴파일은 안 깨지고 경고만 뜬다.
    public static class HealerDevWarriorArt
    {
        static Type art;
        static bool warned;

        static Type Art
        {
            get
            {
                if (art != null) return art;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    art = asm.GetType("BladeTrail.TrailArt");
                    if (art != null) break;
                }
                if (art == null && !warned)
                {
                    warned = true;
                    Debug.LogWarning("[Healer] 전사 캐릭터 코드(BladeTrail.TrailArt)를 못 찾았다. 캐릭터 없이 진행");
                }
                return art;
            }
        }

        // key: Hand_L, Hand_R, Adventurer, Gatekeeper. 손은 "Open", 캐릭터는 "Idle" 자세로 나온다
        public static GameObject Create(string key, Transform parent)
        {
            var m = Art?.GetMethod("Create", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string), typeof(Transform) }, null);
            if (m == null) return null;
            try { return m.Invoke(null, new object[] { key, parent }) as GameObject; }
            catch (Exception e) { Debug.LogWarning($"[Healer] 전사 캐릭터 {key} 만들기 실패: {(e.InnerException ?? e).Message}"); return null; }
        }

        // action: 손은 Open/Grip, 캐릭터는 Idle 등
        public static void Play(GameObject instance, string action)
        {
            if (!instance) return;
            var m = Art?.GetMethod("Play", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(GameObject), typeof(string), typeof(float) }, null);
            if (m == null) return;
            try { m.Invoke(null, new object[] { instance, action, 0f }); }
            catch (Exception e) { Debug.LogWarning($"[Healer] 전사 캐릭터 동작 {action} 실패: {(e.InnerException ?? e).Message}"); }
        }

        // 12/9: 팀 궁수 몸통(BladeTrail.TrailRanger, Assets/Player/Scripts). 본 게임은 직업과 상관없이 이 몸을 TrailWalker가 붙인다.
        // 손처럼 이름으로만 부른다. left/right = 손 모델(Hand_L/Hand_R)을 자식으로 둔 손바닥 자리, headset = 목 축 고개 숙임·늦게 따라 도는 몸
        public static Component CreateBody(Transform stage, Transform frame, Transform eye, Transform left, Transform right, bool headset)
        {
            Type t = null;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                t = asm.GetType("BladeTrail.TrailRanger");
                if (t != null) break;
            }
            var m = t?.GetMethod("Create", BindingFlags.Public | BindingFlags.Static, null,
                                 new[] { typeof(Transform), typeof(Transform), typeof(Transform), typeof(Transform), typeof(Transform), typeof(bool) }, null);
            if (m == null) { Debug.LogWarning("[Healer] 팀 몸통 코드(BladeTrail.TrailRanger.Create)를 못 찾았다. 몸통 없이 진행"); return null; }
            try { return m.Invoke(null, new object[] { stage, frame, eye, left, right, headset }) as Component; }
            catch (Exception e) { Debug.LogWarning($"[Healer] 팀 몸통 만들기 실패: {(e.InnerException ?? e).Message}"); return null; }
        }
    }
}
