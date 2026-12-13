#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>One-scene AR test APK. Changes to build settings are scoped to this build.</summary>
public static class B01QuickBuild
{
    private const string B01Menu = "Tools/TEAM2/Android 打包/只打包B01（快速測試）";
    private const string B03Menu = "Tools/TEAM2/Android 打包/只打包B03（快速測試）";

    [MenuItem(B01Menu, priority = 190)]
    public static void Build() => BuildScene("Assets/vision/B01.unity", "Builds/B01_QuickTest.apk");

    [MenuItem(B03Menu, priority = 191)]
    public static void BuildB03() => BuildScene("Assets/vision/B03.unity", "Builds/B03_QuickTest.apk");

    private static void BuildScene(string scenePath, string outputPath)
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null)
            throw new Exception($"找不到場景：{scenePath}");
        string sceneName = System.IO.Path.GetFileNameWithoutExtension(scenePath);
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android &&
            !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            throw new Exception("請先安裝 Android Build Support 並切換到 Android。");

        var target = NamedBuildTarget.Android;
        var backend = PlayerSettings.GetScriptingBackend(target);
        var compiler = PlayerSettings.GetIl2CppCompilerConfiguration(target);
        var generation = PlayerSettings.GetIl2CppCodeGeneration(target);
        var architectures = PlayerSettings.Android.targetArchitectures;
        bool bundle = EditorUserBuildSettings.buildAppBundle;
        bool export = EditorUserBuildSettings.exportAsGoogleAndroidProject;
        BuildReport report;
        using (LowMemoryAndroidBuild.UseWorkerCount(2))
        {
            try
            {
                PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.IL2CPP);
                PlayerSettings.SetIl2CppCompilerConfiguration(target, Il2CppCompilerConfiguration.Release);
                PlayerSettings.SetIl2CppCodeGeneration(target, Il2CppCodeGeneration.OptimizeSize);
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                EditorUserBuildSettings.buildAppBundle = false;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
                System.IO.Directory.CreateDirectory("Builds");
                Debug.Log($"[QuickBuild] {sceneName}, ARM64, Release C++, OptimizeSize, 2 Bee workers. Existing caches are retained.");
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { scenePath }, locationPathName = outputPath,
                    target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android, options = BuildOptions.None
                });
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(target, backend);
                PlayerSettings.SetIl2CppCompilerConfiguration(target, compiler);
                PlayerSettings.SetIl2CppCodeGeneration(target, generation);
                PlayerSettings.Android.targetArchitectures = architectures;
                EditorUserBuildSettings.buildAppBundle = bundle;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = export;
                AssetDatabase.SaveAssets();
            }
        }
        if (report.summary.result == BuildResult.Cancelled) return;
        if (report.summary.result != BuildResult.Succeeded) throw new Exception($"{sceneName} 測試 APK 建置失敗，請查看 Console。");
        EditorUtility.RevealInFinder(outputPath);
    }

    [MenuItem(B01Menu, true)]
    [MenuItem(B03Menu, true)]
    private static bool CanBuild() => !BuildPipeline.isBuildingPlayer && !EditorApplication.isCompiling
        && !EditorApplication.isPlayingOrWillChangePlaymode;
}
#endif
