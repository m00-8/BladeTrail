#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

namespace BladeTrail.Editor
{
    // Opt-in only. A desktop preview does not require installing Android support or starting an XR runtime.
    public static class QuestSetup
    {
        const string Menu = "Tools/Blade Trail/XR/";
        const string Loader = "UnityEngine.XR.OpenXR.OpenXRLoader";

        [MenuItem(Menu + "Set Up Quest (Android)")]
        public static void ConfigureQuest() => Configure(BuildTargetGroup.Android);

        [MenuItem(Menu + "Set Up PC VR (OpenXR)")]
        public static void ConfigureDesktop() => Configure(BuildTargetGroup.Standalone);

        [MenuItem(Menu + "Use Desktop Preview")]
        public static void Preview()
        {
            if (!CanEdit()) return;
            var general = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
            if (general != null)
            {
                general.InitManagerOnStart = false;
                EditorUtility.SetDirty(general);
                AssetDatabase.SaveAssets();
            }
            Debug.Log("[Blade Trail] PC 미리보기 모드입니다. 다음 Play부터 PC용 XR 자동 시작을 끕니다. Android 설정은 유지됩니다.");
        }

        static bool CanEdit()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling &&
                !EditorApplication.isUpdating && !BuildPipeline.isBuildingPlayer) return true;
            Debug.LogWarning("[Blade Trail] Play를 중지하고 컴파일, 임포트, 빌드가 끝난 뒤 다시 실행하세요.");
            return false;
        }

        static void Configure(BuildTargetGroup group)
        {
            if (!CanEdit()) return;
            bool quest = group == BuildTargetGroup.Android;
            if (quest && !BuildPipeline.IsBuildTargetSupported(group, BuildTarget.Android))
            {
                EditorUtility.DisplayDialog("Blade Trail", "Unity Hub에서 이 에디터에 Android Build Support와 SDK, NDK, OpenJDK를 추가한 뒤 다시 실행하세요.", "확인");
                return;
            }

            try
            {
                var perTarget = GetOrCreateRegistry();
                if (!perTarget.HasManagerSettingsForBuildTarget(group))
                    perTarget.CreateDefaultManagerSettingsForBuildTarget(group);
                var general = perTarget.SettingsForBuildTarget(group);
                var manager = perTarget.ManagerSettingsForBuildTarget(group);
                if (general == null || manager == null)
                    throw new InvalidOperationException("XR 설정을 생성하지 못했습니다.");

                foreach (var other in manager.activeLoaders)
                    if (other != null && other.GetType().FullName != Loader)
                        throw new InvalidOperationException("다른 XR 공급자가 등록되어 있습니다. " +
                            "XR Plug-in Management에서 이 플랫폼에 사용할 공급자를 직접 선택하세요.");

                EditorUtility.SetDirty(perTarget);
                EditorUtility.SetDirty(general);
                AssetDatabase.SaveAssets();
                if (!XRPackageMetadataStore.IsLoaderAssigned(Loader, group))
                    XRPackageMetadataStore.AssignLoader(manager, Loader, group);
                if (!XRPackageMetadataStore.IsLoaderAssigned(Loader, group))
                    throw new InvalidOperationException("OpenXR Loader가 등록되지 않았습니다. 패키지 임포트가 끝난 뒤 다시 시도하세요.");

                // RefreshFeatures creates the package settings and the target-specific feature subassets.
                FeatureHelpers.RefreshFeatures(group);
                var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
                if (settings == null)
                    throw new InvalidOperationException("해당 플랫폼의 OpenXR 설정을 찾을 수 없습니다.");

                Enable(group, "com.unity.openxr.feature.input.oculustouch");
                Enable(group, "com.unity.openxr.feature.input.metaquestplus");
                Enable(group, "com.unity.openxr.feature.input.metaquestpro");
                if (quest) Enable(group, "com.unity.openxr.feature.metaquest");

                general.InitManagerOnStart = true;
                EditorUtility.SetDirty(general);
                EditorUtility.SetDirty(manager);
                EditorUtility.SetDirty(settings);
                EditorUtility.SetDirty(perTarget);
                AssetDatabase.SaveAssets();
                string message = quest
                    ? "Android에 OpenXR, Meta Quest Support와 Touch 프로필을 적용했습니다.\n\nAndroid 빌드 프로필과 IL2CPP, ARM64 설정을 확인하고 XR Plug-in Management > Project Validation에서 Android 오류를 해결하세요."
                    : "PC에 OpenXR과 Touch 프로필을 적용했습니다.\n\nPC의 OpenXR 런타임과 헤드셋 연결을 확인하고 Play를 누르세요. PC 조작으로 돌아가려면 Use Desktop Preview를 실행하세요.";
                Debug.Log("[Blade Trail] " + message);
                EditorUtility.DisplayDialog("Blade Trail", message, "확인");
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorUtility.DisplayDialog("Blade Trail", group + " 설정을 끝내지 못했습니다.\n" +
                    error.Message + "\n\nEdit > Project Settings > XR Plug-in Management에서 현재 설정을 확인하세요.", "확인");
            }
        }

        static XRGeneralSettingsPerBuildTarget GetOrCreateRegistry()
        {
            // Public lookup also re-registers a previously created asset if its config entry was lost.
            XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
            if (EditorBuildSettings.TryGetConfigObject<XRGeneralSettingsPerBuildTarget>(
                XRGeneralSettings.k_SettingsKey, out var registry) && registry != null) return registry;

            if (!AssetDatabase.IsValidFolder("Assets/XR")) AssetDatabase.CreateFolder("Assets", "XR");
            string path = AssetDatabase.GenerateUniqueAssetPath("Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
            registry = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(registry, path);
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, registry, true);
            AssetDatabase.SaveAssets();
            return registry;
        }

        static void Enable(BuildTargetGroup group, string id)
        {
            var feature = FeatureHelpers.GetFeatureWithIdForBuildTarget(group, id);
            if (feature == null) throw new InvalidOperationException("OpenXR 기능을 찾지 못했습니다. " + id);
            feature.enabled = true;
            if (!feature.enabled) throw new InvalidOperationException("OpenXR 기능을 켤 수 없습니다. " + id);
            EditorUtility.SetDirty(feature);
        }
    }
}
#endif
