using UnityEngine;
using UnityEngine.SceneManagement;

public static class BirdJourneySession
{
    public const string Home = "Assets/vision/UI_Home.unity";
    public const string Selection = "Assets/vision/UI_BirdSelection.unity";
    public const string Preview = "Assets/vision/UI_PortalTest.unity";
    public const string Spoonbill = "Assets/vision/B01.unity";
    public const string FairyPitta = "Assets/vision/B02.unity";
    public const string GreyHeron = "Assets/vision/B03.unity";
    public const string FreeCreationAR = "Assets/vision/B04.unity";
    public const string AR = "Assets/vision/UI_PortalAR.unity";
    public const string ProgressKey = "TEAM2.PortalBirds.Completed.v1";
    public static JourneyBird SelectedBird { get; private set; }
    public static bool FreeCreation { get; private set; }
    public static bool Loading { get; private set; }
    public static JourneyProgress Progress => new JourneyProgress(PlayerPrefs.GetInt(ProgressKey, 0));

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession()
    { SelectedBird = JourneyBird.None; FreeCreation = Loading = false; }

    public static void SceneReady() { Loading = false; }
    public static void Choose(JourneyBird bird)
    {
        if (Loading || bird < JourneyBird.FairyPitta || bird > JourneyBird.Spoonbill) return;
        SelectedBird = bird; FreeCreation = false; LoadInteraction();
    }
    public static void ChooseFreeCreation()
    {
        if (Loading || !Progress.FreeCreationUnlocked) return;
        SelectedBird = JourneyBird.None; FreeCreation = true; LoadInteraction();
    }
    private static void LoadInteraction()
    {
#if UNITY_EDITOR
        const bool useAR = false;
#else
        bool useAR = Application.platform == RuntimePlatform.Android;
#endif
        Load(ResolveInteractionScene(SelectedBird, FreeCreation, useAR));
    }
    // Dedicated bird scenes take precedence on both Editor and device.
    public static string ResolveInteractionScene(JourneyBird bird, bool freeCreation, bool useAR)
    {
        if (freeCreation)
            return useAR ? FreeCreationAR : Preview;

        switch (bird)
        {
            case JourneyBird.Spoonbill: return Spoonbill;
            case JourneyBird.FairyPitta: return FairyPitta;
            case JourneyBird.GreyHeron: return GreyHeron;
            default: return useAR ? AR : Preview;
        }
    }
    public static void Load(string path)
    {
        if (Loading) return;
        int index = SceneUtility.GetBuildIndexByScenePath(path);
#if UNITY_EDITOR
        // Keep the mouse preview available in Play Mode without adding it to the APK.
        if (index < 0 && path == Preview)
        {
            Loading = true;
            if (UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                    path, new LoadSceneParameters(LoadSceneMode.Single)) == null)
            {
                Loading = false;
                Debug.LogError("找不到滑鼠測試場景：" + path);
            }
            return;
        }
#endif
        if (index < 0)
        {
            Debug.LogError("找不到流程場景，請執行 Tools/TEAM2/UI任務整合/設定流程場景。缺少：" + path);
            return;
        }
        Loading = true;
        SceneManager.LoadScene(index, LoadSceneMode.Single);
    }
    public static void SaveCompletion(JourneyBird bird)
    {
        var progress = Progress; progress.Complete(bird);
        PlayerPrefs.SetInt(ProgressKey, progress.Mask); PlayerPrefs.Save();
    }
    public static string BirdName(JourneyBird bird)
    { return bird == JourneyBird.FairyPitta ? "八色鳥" : bird == JourneyBird.GreyHeron ? "蒼鷺" : bird == JourneyBird.Spoonbill ? "黑面琵鷺" : "自由創作"; }
    public static string CardName(JourneyBird bird)
    { return bird == JourneyBird.FairyPitta ? "紅卡" : bird == JourneyBird.GreyHeron ? "黃卡" : "藍卡"; }
    public static JourneyBird BirdForCard(string cardName)
    {
        if (string.IsNullOrEmpty(cardName)) return JourneyBird.None;
        if (cardName.IndexOf("Red", System.StringComparison.OrdinalIgnoreCase) >= 0) return JourneyBird.FairyPitta;
        if (cardName.IndexOf("Yellow", System.StringComparison.OrdinalIgnoreCase) >= 0) return JourneyBird.GreyHeron;
        if (cardName.IndexOf("Blue", System.StringComparison.OrdinalIgnoreCase) >= 0) return JourneyBird.Spoonbill;
        return JourneyBird.None;
    }
}
