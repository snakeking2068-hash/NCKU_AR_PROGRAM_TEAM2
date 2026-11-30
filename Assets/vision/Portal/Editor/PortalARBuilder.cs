using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.ARSubsystems;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Object = UnityEngine.Object;

/// <summary>
/// 選單：Tools → 傳送門測試 → 打包 AR 傳送門版 APK。
///
/// 做的事（原本的 A01 場景、ImageTargets、ImageCubeSpawner 都不修改）：
/// 1. 建立傳送門 Prefab（洞口、洞壁、天空、PortalStage）。
/// 2. 複製 ImageTargets → ImageTargets_Portal，加入橘卡 Orange_Stage_Target（10cm）。
/// 3. 複製 A01 → A01_Portal，把 ImageCubeSpawner 換成 PortalARSpawner，改用新的圖卡庫。
/// 4. 只用 A01_Portal 打包 Android APK，輸出到專案資料夾的 Builds/。
/// </summary>
public static class PortalARBuilder
{
    private const string Root = "Assets/vision/Portal";
    private const string SourceScene = "Assets/vision/A01.unity";
    private const string ScenePath = Root + "/A01_Portal.unity";
    private const string LibraryPath = Root + "/ImageTargets_Portal.asset";
    private const string StagePrefabPath = Root + "/PortalStage_AR.prefab";
    private const string ImageFolder = "Assets/vision/Reference_image/";
    private const string RedImage = ImageFolder + "ChatGPT 圖像 2026年10月28日 下午03_14_02.png";
    private const string YellowImage = ImageFolder + "ChatGPT 圖像 2026年10月28日 下午03_14_17.png";
    private const string BlueImage = ImageFolder + "ChatGPT 圖像 2026年10月29日 上午11_58_01.png";
    private const string OrangeImage = ImageFolder + "ChatGPT 圖像 2026年10月29日 上午11_58_41.png";
    private const string StageImageName = "Orange_Stage_Target";
    private const float CardSize = 0.1f;

    private const string ApkPath = "Builds/NCKU_AR_Portal.apk";

    [MenuItem("Tools/傳送門測試/打包 AR 傳送門版 APK")]
    public static void BuildApk()
    {
        if (!EditorUtility.DisplayDialog("打包 APK",
                "會建立 AR 傳送門場景（A01_Portal），再打包成 Android APK。\n\n" +
                "第一次打包可能要 10～30 分鐘，期間 Unity 會卡住，請耐心等候。",
                "開始", "取消"))
            return;

        if (!PrepareScene())
            return;

        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            Debug.Log("[PortalAR] 切換建置平台到 Android…");

            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            {
                Fail("無法切換到 Android 平台。請確認 Unity Hub 裡這個版本有安裝 Android Build Support。");
                return;
            }
        }

        EditorUserBuildSettings.buildAppBundle = false; // 要 .apk，不是上架用的 .aab
        Directory.CreateDirectory(Path.GetDirectoryName(ApkPath));

        var options = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = ApkPath,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None
        };

        Debug.Log("[PortalAR] 開始打包 " + ApkPath);
        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        if (summary.result == BuildResult.Succeeded)
        {
            string fullPath = Path.GetFullPath(ApkPath);
            Debug.Log($"[PortalAR] 打包成功：{fullPath}（{summary.totalSize / (1024f * 1024f):0.0} MB，" +
                      $"花了 {summary.totalTime.TotalMinutes:0.0} 分鐘）");
            EditorUtility.RevealInFinder(fullPath);
            EditorUtility.DisplayDialog("打包 APK", "打包成功！\n\n" + fullPath, "好");
        }
        else
        {
            Fail($"打包失敗（{summary.result}，{summary.totalErrors} 個錯誤）。請看 Console 裡紅色的錯誤訊息。");
        }
    }

    [MenuItem("Tools/傳送門測試/只建立 AR 傳送門場景（不打包）")]
    public static void PrepareSceneMenu()
    {
        if (PrepareScene())
            EditorUtility.DisplayDialog("AR 傳送門", "已建立 " + ScenePath, "好");
    }

    private static bool PrepareScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return false;

        PortalSceneBuilder.PortalMaterials materials = PortalSceneBuilder.EnsurePortalMaterials();

        if (materials == null)
            return false;

        if (!BuildLibrary())
            return false;

        GameObject stagePrefab = BuildStagePrefab(materials);

        // ---------- 複製 A01 場景，換上傳送門版的生成器 ----------
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            AssetDatabase.DeleteAsset(ScenePath);

        if (!AssetDatabase.CopyAsset(SourceScene, ScenePath))
            return Fail("無法複製 " + SourceScene);

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        ImageCubeSpawner oldSpawner = Object.FindFirstObjectByType<ImageCubeSpawner>();

        if (oldSpawner == null)
            return Fail("A01 場景裡找不到 ImageCubeSpawner。");

        var oldSo = new SerializedObject(oldSpawner);
        var manager = oldSo.FindProperty("imageManager").objectReferenceValue as ARTrackedImageManager;

        var spawner = oldSpawner.gameObject.AddComponent<PortalARSpawner>();
        var so = new SerializedObject(spawner);
        so.FindProperty("imageManager").objectReferenceValue = manager;
        so.FindProperty("redFlockPrefab").objectReferenceValue = oldSo.FindProperty("redFlockPrefab").objectReferenceValue;
        so.FindProperty("yellowFlockPrefab").objectReferenceValue = oldSo.FindProperty("yellowFlockPrefab").objectReferenceValue;
        so.FindProperty("surfaceOffset").floatValue = oldSo.FindProperty("surfaceOffset").floatValue;
        so.FindProperty("portalStagePrefab").objectReferenceValue = stagePrefab;
        so.FindProperty("stageImageName").stringValue = StageImageName;
        so.ApplyModifiedPropertiesWithoutUndo();

        Object.DestroyImmediate(oldSpawner);

        if (manager == null)
            return Fail("A01 場景裡找不到 ARTrackedImageManager。");

        // 在所有資產都處理完之後才重新載入圖卡庫，確保拿到的是有效的參照。
        var library = AssetDatabase.LoadAssetAtPath<XRReferenceImageLibrary>(LibraryPath);

        if (library == null || library.count != 4)
            return Fail("圖卡庫建立失敗：" + LibraryPath);

        var mso = new SerializedObject(manager);
        mso.FindProperty("m_SerializedLibrary").objectReferenceValue = library;
        // 紅/黃卡和橘卡要同時追蹤，所以允許同時追蹤多張會移動的圖卡。
        mso.FindProperty("m_MaxNumberOfMovingImages").intValue = 4;
        mso.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        // 存檔後再檢查一次：圖卡庫或生成器沒接好就不要打包（上一版 APK 就是圖卡庫變成空的）。
        var check = new SerializedObject(manager);

        if (check.FindProperty("m_SerializedLibrary").objectReferenceValue == null)
            return Fail("場景裡的圖卡庫是空的，手機會辨識不到任何卡片。請再試一次。");

        if (new SerializedObject(spawner).FindProperty("portalStagePrefab").objectReferenceValue == null)
            return Fail("場景裡的傳送門 Prefab 是空的。請再試一次。");

        Debug.Log($"[PortalAR] 檢查通過：圖卡庫 {library.name}（{library.count} 張）、傳送門 Prefab 已接上");
        Debug.Log("[PortalAR] 已建立 " + ScenePath);
        return true;
    }

    /// <summary>
    /// 建立傳送門版的圖卡庫：紅、黃、藍（跟原本 ImageTargets 一樣）＋橘卡。
    /// 不複製原本的 ImageTargets：複製出來的圖卡庫內部 ID 會重複，AR 套件會重新匯入、改掉 ID，
    /// 導致場景拿到失效的參照（上一版 APK 因此完全辨識不到卡片）。
    /// </summary>
    private static bool BuildLibrary()
    {
        string[] names = { "Red_L_Target", "Yellow_I_Target", "Blue_T_Target", StageImageName };
        string[] paths = { RedImage, YellowImage, BlueImage, OrangeImage };
        var textures = new Texture2D[paths.Length];

        for (int i = 0; i < paths.Length; i++)
        {
            textures[i] = AssetDatabase.LoadAssetAtPath<Texture2D>(paths[i]);

            if (textures[i] == null)
                return Fail("找不到圖卡圖片：" + paths[i]);
        }

        // 已經有就沿用同一個檔案（ID 不變），清空後重新加入；沒有才新建。
        var library = AssetDatabase.LoadAssetAtPath<XRReferenceImageLibrary>(LibraryPath);

        if (library == null)
        {
            library = ScriptableObject.CreateInstance<XRReferenceImageLibrary>();
            AssetDatabase.CreateAsset(library, LibraryPath);
        }

        while (library.count > 0)
            library.RemoveAt(library.count - 1);

        library.ClearDataStore();

        for (int i = 0; i < names.Length; i++)
        {
            library.Add();
            library.SetName(i, names[i]);
            library.SetTexture(i, textures[i], false);
            library.SetSpecifySize(i, true);
            library.SetSize(i, new Vector2(CardSize, CardSize));
        }

        EditorUtility.SetDirty(library);
        AssetDatabase.SaveAssets();
        return true;
    }

    /// <summary>傳送門 Prefab：放在橘卡圖卡底下，up 就是卡面朝上的方向。</summary>
    private static GameObject BuildStagePrefab(PortalSceneBuilder.PortalMaterials materials)
    {
        var root = new GameObject("PortalStage_AR");

        try
        {
            PortalSceneBuilder.BuildPortal(root.transform, materials);
            return PrefabUtility.SaveAsPrefabAsset(root, StagePrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static bool Fail(string message)
    {
        Debug.LogError("[PortalAR] " + message);
        EditorUtility.DisplayDialog("AR 傳送門", message, "好");
        return false;
    }
}
