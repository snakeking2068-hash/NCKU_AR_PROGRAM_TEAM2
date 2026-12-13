using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

/// <summary>Retains the imported menu artwork and its original persistent button events.</summary>
public class MainMenu : MonoBehaviour
{
    private void Start()
    {
        BirdJourneySession.SceneReady();
        if (Application.isMobilePlatform) Screen.orientation = ScreenOrientation.Portrait;
        var canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null) return;
        JourneyUI.Configure(canvas);
        foreach (Image image in canvas.GetComponentsInChildren<Image>(true))
            if (image.name == "底圖") { image.raycastTarget = false; image.transform.SetAsFirstSibling(); }
        if (SceneManager.GetActiveScene().path != BirdJourneySession.Selection) return;
        Bind(canvas, "八色鳥", JourneyBird.FairyPitta);
        Bind(canvas, "蒼鷺", JourneyBird.GreyHeron);
        Bind(canvas, "黑面琵鷺", JourneyBird.Spoonbill);
        var progress = BirdJourneySession.Progress;
        var footer = JourneyUI.Panel(canvas.transform, "完成進度", new Vector2(0.5f, 0f), new Vector2(0, 130), new Vector2(660, 175), JourneyUI.Paper);
        JourneyUI.Label(footer.transform, "已完成 " + progress.Count + "／3　・　三種鳥可自由選擇順序", new Vector2(0.5f, 0.5f), new Vector2(0, 45), new Vector2(630, 50), 24);
        var free = JourneyUI.Button(footer.transform, progress.FreeCreationUnlocked ? "進入自由創作" : "自由創作尚未解鎖（完成三種鳥）",
            new Vector2(0.5f, 0.5f), new Vector2(0, -30), new Vector2(610, 72), BirdJourneySession.ChooseFreeCreation);
        free.interactable = progress.FreeCreationUnlocked;
    }
    private static void Bind(Canvas canvas, string name, JourneyBird bird)
    {
        foreach (Button button in canvas.GetComponentsInChildren<Button>(true))
        {
            if (button.name != name) continue;
            button.onClick.AddListener(() => BirdJourneySession.Choose(bird));
            var status = JourneyUI.Label(button.transform, BirdJourneySession.Progress.IsComplete(bird) ? "已完成・可重玩" : "未完成",
                new Vector2(0.5f, 0f), new Vector2(0, -15), new Vector2(300, 38), 22);
            status.color = JourneyUI.Ink;
            break;
        }
    }
    public void GoToBirdScene() { BirdJourneySession.Load(BirdJourneySession.Selection); }
    public void GoToMainMenu() { BirdJourneySession.Load(BirdJourneySession.Home); }
}
