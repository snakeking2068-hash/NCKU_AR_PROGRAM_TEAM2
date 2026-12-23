using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Team2.Birding.Editor
{
    public static class BirdWatchingTools
    {
        private const string Menu = "Tools/TEAM2/賞鳥 V1/";
        private const string Folder = "Assets/BirdWatchingV1/";
        private const string Preview = Folder + "B04_BirdWatching_Preview.unity";
        private const string Device = Folder + "B04_BirdWatching_V1.unity";

        [MenuItem(Menu + "電腦預覽（開啟並播放）", false, 1)]
        public static void PreviewWithMouse()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(Preview);
            EditorApplication.isPlaying = true;
        }

        [MenuItem(Menu + "開啟手機場景",false,2)]
        public static void InspectDevice()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(Device);
        }

        [MenuItem(Menu + "打包獨立 Android 測試 APK",false,20)]
        public static void BuildAndroid()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer)
            {
                Debug.LogWarning("請先停止播放或等候目前的建置完成。"); return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Device) == null)
                throw new BuildFailedException("找不到賞鳥 V1 手機場景。");
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android,BuildTarget.Android))
                    throw new BuildFailedException("請先安裝 Android Build Support 並切換至 Android。");
                Debug.Log("平台已切換，等 Unity 重新編譯後再按一次「打包獨立 Android 測試 APK」。");
                return;
            }

            const string id = "tw.edu.ncku.team2.birdwatchv1";
            var target = NamedBuildTarget.Android;
            string originalId = PlayerSettings.GetApplicationIdentifier(target);
            string originalTitle = PlayerSettings.productName;
            bool bundle = EditorUserBuildSettings.buildAppBundle;
            string output = "Builds/B04_BirdWatching_V1_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".apk";
            if (File.Exists(output)) throw new BuildFailedException("同名 APK 已存在，請稍後再試。");
            Directory.CreateDirectory("Builds");
            try
            {
                PlayerSettings.productName = "候鳥觀察 V1";
                PlayerSettings.SetApplicationIdentifier(target,id);
                EditorUserBuildSettings.buildAppBundle = false;
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    scenes = new[]{Device}, locationPathName = output, target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android, options = BuildOptions.None });
                if (report.summary.result != BuildResult.Succeeded)
                    throw new BuildFailedException("賞鳥 APK 建置失敗，請查看 Console。");
                Debug.Log("賞鳥測試 APK 已輸出至 " + Path.GetFullPath(output));
                if (!Application.isBatchMode) EditorUtility.RevealInFinder(output);
            }
            finally
            {
                EditorUserBuildSettings.buildAppBundle = bundle;
                PlayerSettings.productName = originalTitle;
                PlayerSettings.SetApplicationIdentifier(target,originalId);
            }
        }
    }
}
