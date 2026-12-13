using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class JourneyIntegrationTools
{
    private static readonly string[] AndroidScenes =
    {
        BirdJourneySession.Home,
        BirdJourneySession.Selection,
        BirdJourneySession.Spoonbill,
        BirdJourneySession.FairyPitta,
        BirdJourneySession.GreyHeron,
        BirdJourneySession.FreeCreationAR
    };

    [MenuItem("Tools/TEAM2/UI任務整合/設定流程場景")]
    public static void ConfigureScenes()
    {
        foreach (string path in AndroidScenes)
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null) throw new System.Exception("缺少場景：" + path);
        var retained = EditorBuildSettings.scenes.Where(x => !AndroidScenes.Contains(x.path));
        EditorBuildSettings.scenes = AndroidScenes.Select(x => new EditorBuildSettingsScene(x, true))
            .Concat(retained).ToArray();
        AssetDatabase.SaveAssets();
        Debug.Log("[UI任務整合] 首頁、選鳥、B01～B04 已加入流程。");
    }
    [MenuItem("Tools/TEAM2/UI任務整合/開啟首頁")]
    public static void OpenHome()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        ConfigureScenes();
        EditorSceneManager.OpenScene(BirdJourneySession.Home, OpenSceneMode.Single);
    }
    [MenuItem("Tools/TEAM2/UI任務整合/清除測試進度")]
    public static void ResetProgress()
    {
        if (!EditorUtility.DisplayDialog("清除測試進度", "將這台裝置的三種鳥完成紀錄清為 0／3，自由創作會重新上鎖。", "清除", "取消")) return;
        PlayerPrefs.DeleteKey(BirdJourneySession.ProgressKey); PlayerPrefs.Save();
        Debug.Log("[UI任務整合] 本機測試進度已清除。");
    }
    [MenuItem("Tools/TEAM2/UI任務整合/打包含UI的AndroidAPK")]
    public static void BuildAndroid()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        ConfigureScenes();
        if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            throw new System.Exception("請安裝 Unity 6000.3.18f1 的 Android Build Support。");
        System.IO.Directory.CreateDirectory("Builds");
        EditorUserBuildSettings.buildAppBundle = false;
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = AndroidScenes,
            locationPathName = "Builds/NCKU_PortalBirds_UI.apk", target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android
        });
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            throw new System.Exception("UI 整合 APK 打包失敗，請查看 Console。");
        EditorUtility.RevealInFinder("Builds/NCKU_PortalBirds_UI.apk");
    }
}
