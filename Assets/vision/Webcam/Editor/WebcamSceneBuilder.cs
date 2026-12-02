using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 選單：Tools → TEAM2 → 傳送門 → Webcam 測試。
/// 自動建立一個用電腦鏡頭操作的測試場景，不會修改原本的 A01 手機 AR 場景。
///
/// 傳送門本體、鳥群 Prefab、藍卡驅離都用 PortalSceneBuilder（虛擬卡測試）的共用程式，
/// 那邊更新後，重新執行這個選單就會跟著更新。這裡只負責鏡頭畫面背景和顏色追蹤的錨點。
/// </summary>
public static class WebcamSceneBuilder
{
    private const string ScenePath = "Assets/vision/Webcam/WebcamTest.unity";

    [MenuItem("Tools/TEAM2/傳送門/Webcam 測試", priority = 3)]
    public static void Build()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
            !EditorUtility.DisplayDialog("Webcam 測試模式",
                "已經有 WebcamTest 場景了，要重新建立並覆蓋嗎？", "覆蓋", "取消"))
            return;

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        PortalSceneBuilder.PortalMaterials portal = PortalSceneBuilder.EnsurePortalMaterials();

        if (portal == null)
            return;

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 鏡頭：在原點往 +Z 看，鳥群平面在前方 0.35 公尺。
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.fieldOfView = 60f;
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = 20f;

        var lightGo = new GameObject("Directional Light");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        lightGo.transform.rotation = Quaternion.Euler(15f, -15f, 0f);

        // 鏡頭畫面背景：放在鳥群後面的 Canvas。
        var canvasGo = new GameObject("WebcamBackground");
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = cam;
        canvas.planeDistance = 5f;
        canvas.sortingOrder = -100; // 鳥是 Sprite（半透明排序），確保背景永遠先畫
        canvasGo.AddComponent<CanvasScaler>();

        var imageGo = new GameObject("WebcamImage");
        imageGo.transform.SetParent(canvasGo.transform, false);
        var image = imageGo.AddComponent<RawImage>();
        image.raycastTarget = false;
        var rect = image.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        var redAnchor = new GameObject("RedAnchor").transform;
        var yellowAnchor = new GameObject("YellowAnchor").transform;
        var blueAnchor = new GameObject("BlueAnchor").transform;
        var orangeAnchor = new GameObject("OrangeAnchor").transform;

        // 橘卡上的傳送門：跟虛擬卡測試、手機 APK 用同一段程式建立。
        PortalSceneBuilder.BuildPortal(orangeAnchor, portal);

        var trackerGo = new GameObject("WebcamCardTracker");
        var tracker = trackerGo.AddComponent<WebcamCardTracker>();
        var so = new SerializedObject(tracker);
        so.FindProperty("viewCamera").objectReferenceValue = cam;
        so.FindProperty("background").objectReferenceValue = image;
        so.FindProperty("redAnchor").objectReferenceValue = redAnchor;
        so.FindProperty("yellowAnchor").objectReferenceValue = yellowAnchor;
        so.FindProperty("blueAnchor").objectReferenceValue = blueAnchor;
        so.FindProperty("orangeAnchor").objectReferenceValue = orangeAnchor;
        so.FindProperty("redFlockPrefab").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<GameObject>(PortalSceneBuilder.RedFlockPrefab);
        so.FindProperty("yellowFlockPrefab").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<GameObject>(PortalSceneBuilder.YellowFlockPrefab);
        so.ApplyModifiedPropertiesWithoutUndo();

        PortalSceneBuilder.AddBlueRepulsor(trackerGo, blueAnchor);

        EditorSceneManager.SaveScene(scene, ScenePath);
        Selection.activeGameObject = trackerGo;
        EditorUtility.DisplayDialog("Webcam 測試模式",
            "已建立 " + ScenePath + "\n\n按上方的 ▶ Play，把紅、黃、藍、橘圖卡對著電腦鏡頭：\n" +
            "・橘卡出現的位置會長出傳送門（之後看不到也會留在原地）\n" +
            "・紅卡／黃卡靠近橘卡 → 鳥群鑽進傳送門，長出高山／峽谷\n" +
            "・藍卡靠近橘卡 → 漲潮\n" +
            "橘卡認不到或跟紅、黃搶時，到 WebcamCardTracker 調 Orange 的色相範圍。",
            "好");
    }
}
