using UnityEngine;
using UnityEngine.UI;

/// <summary>Only present in the new UI integration scenes. Original portal scenes keep their own behavior.</summary>
[DefaultExecutionOrder(-1000)]
public sealed class PortalBirdsMissionController : MonoBehaviour
{
    [Header("獨立任務場景")]
    [Tooltip("None 沿用選單選擇；指定鳥種時，此場景固定使用該任務。")]
    [SerializeField] private JourneyBird sceneBird = JourneyBird.None;
    [Tooltip("進場直接開始互動；仍可使用『查看任務』閱讀說明。")]
    [SerializeField] private bool startOnEntry = false;
    [SerializeField] private bool arMode = false;
    [SerializeField] private PortalStage portalStage;
    [SerializeField] private Transform redCard, yellowCard, blueCard, stageCard;
    [SerializeField] private GameObject redFlockPrefab = null, yellowFlockPrefab = null, blueFlockPrefab = null;
    [SerializeField] private BlueCardRepulsor blueRepulsor = null;
    public static PortalBirdsMissionController Active { get; private set; }
    public bool IsPlaying { get; private set; }
    public bool InputEnabled => IsPlaying && !modalOpen && !completed;
    private bool completed, modalOpen;
    private JourneyBird bird;
    private bool free;
    private JourneyMissionTracker tracker = new JourneyMissionTracker();
    private Canvas canvas;
    [SerializeField] private bool showPerformanceStats = false;
    private Text performanceText;
    private int performanceFrames;
    private float performanceSeconds;
    private Text hint;
    private GameObject modal;
    private string toast;
    private float toastUntil;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearActive() { Active = null; }
    private void Awake()
    {
        Active = this;
        bird = sceneBird != JourneyBird.None ? sceneBird : BirdJourneySession.SelectedBird;
        free = sceneBird == JourneyBird.None && BirdJourneySession.FreeCreation && BirdJourneySession.Progress.FreeCreationUnlocked;
        // Disable original Start spawners before any flock can be generated.
        if (!arMode)
            foreach (VirtualCard card in FindObjectsByType<VirtualCard>(FindObjectsSortMode.None)) card.enabled = false;
        if (blueRepulsor != null) blueRepulsor.enabled = false;
    }
    private void OnDestroy() { if (Active == this) Active = null; }
    private void Start()
    {
        BirdJourneySession.SceneReady();
        if (Application.isMobilePlatform) Screen.orientation = ScreenOrientation.Portrait;
        canvas = JourneyUI.Canvas("Bird Journey HUD");
        var header = JourneyUI.Panel(canvas.transform, "任務狀態", new Vector2(0.5f, 1f), new Vector2(0, -100), new Vector2(680, 170), JourneyUI.Paper);
        hint = JourneyUI.Label(header.transform, "", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640, 155), 25);
        if (showPerformanceStats)
        {
            hint.rectTransform.anchoredPosition = new Vector2(0, 12);
            hint.rectTransform.sizeDelta = new Vector2(640, 125);
            performanceText = JourneyUI.Label(header.transform, "效能測試中…", new Vector2(0.5f, 0.5f), new Vector2(0, -68), new Vector2(640, 28), 19);
        }
        var footer = JourneyUI.Panel(canvas.transform, "操作列", new Vector2(0.5f, 0f), new Vector2(0, 62), new Vector2(680, 100), JourneyUI.Paper);
        JourneyUI.Button(footer.transform, "返回選鳥", new Vector2(0.5f, 0.5f), new Vector2(-165, 0), new Vector2(280, 65), ReturnToSelection);
        JourneyUI.Button(footer.transform, "查看任務", new Vector2(0.5f, 0.5f), new Vector2(165, 0), new Vector2(280, 65), ShowInstructions);
        if (startOnEntry && (free || bird != JourneyBird.None)) BeginOrResume();
        else ShowInstructions();
    }
    private string Instructions()
    {
        if (free) return "三種鳥的任務都完成了！\n\n使用紅、黃、藍卡靠近橘色舞台卡，\n組合不同鳥群、地景與潮水。\n\n卡片移遠，鳥群會回到原本的卡上。";
        string color = BirdJourneySession.CardName(bird);
        string landscape = bird == JourneyBird.Spoonbill ? "保持藍卡靠近，讓漲潮效果達標。" : "保持卡片靠近，讓地景擴散完成。";
        return "這次認領「" + BirdJourneySession.BirdName(bird) + "」。\n\n① 將" + color + "移到橘色舞台卡旁。\n② 觀察鳥群進入傳送窗，再飛出。\n③ " + landscape + "\n\n本次只開放" + color + "與橘卡的互動。\n其他卡牌暫時不觸發效果。";
    }
    private void ShowInstructions()
    {
        if (completed) return;
        bool valid = free || bird != JourneyBird.None;
        ShowModal(valid ? BirdJourneySession.BirdName(bird) + (free ? "模式" : "任務") : "請先認領一種鳥",
            valid ? Instructions() : "從選鳥頁認領八色鳥、蒼鷺或黑面琵鷺，\n就能開始指定卡牌的地景任務。",
            valid ? (IsPlaying ? "繼續互動" : "開始互動") : "返回選鳥",
            valid ? (UnityEngine.Events.UnityAction)BeginOrResume : ReturnToSelection,
            valid);
    }
    private void ShowModal(string title, string body, string actionLabel, UnityEngine.Events.UnityAction action, bool withBack)
    {
        if (modal != null) Destroy(modal);
        modalOpen = true;
        modal = JourneyUI.FullScreen(canvas.transform).gameObject;
        var paper = JourneyUI.Panel(modal.transform, title, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(650, 790), JourneyUI.Paper);
        JourneyUI.Label(paper.transform, title, new Vector2(0.5f, 0.5f), new Vector2(0, 285), new Vector2(610, 95), 36);
        JourneyUI.Label(paper.transform, body, new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(600, 410), 27);
        JourneyUI.Button(paper.transform, actionLabel, new Vector2(0.5f, 0.5f), new Vector2(0, -240), new Vector2(550, 80), action);
        if (withBack) JourneyUI.Button(paper.transform, "返回選鳥", new Vector2(0.5f, 0.5f), new Vector2(0, -335), new Vector2(550, 65), ReturnToSelection);
    }
    private void BeginOrResume()
    {
        if (modal != null) { modal.SetActive(false); Destroy(modal); }
        modalOpen = false;
        if (IsPlaying) return;
        IsPlaying = true;
        if (blueRepulsor != null) blueRepulsor.enabled = free || bird == JourneyBird.Spoonbill;
        if (!arMode)
        {
            if (free || bird == JourneyBird.FairyPitta) SpawnPreview(redFlockPrefab, redCard);
            if (free || bird == JourneyBird.GreyHeron) SpawnPreview(yellowFlockPrefab, yellowCard);
            if (free || bird == JourneyBird.Spoonbill) SpawnPreview(blueFlockPrefab, blueCard);
        }
    }
    private void SpawnPreview(GameObject prefab, Transform home)
    {
        if (prefab == null || home == null)
        {
            Debug.LogError("UI 任務缺少鳥群 Prefab 或卡牌參照。", this);
            return;
        }
        var group = Instantiate(prefab, home, false); group.name = "FlockVisual";
        group.transform.localPosition = Vector3.up * 0.02f; group.transform.localRotation = Quaternion.identity;
        PrepareFlock(group);
    }
    public static void PrepareFlock(GameObject group)
    {
        if (group.GetComponent<PortalFlockAdapter>() == null) group.AddComponent<PortalFlockAdapter>();
        if (group.GetComponent<FlockController>() != null && group.GetComponent<FlockSoftBoundary>() == null)
            group.AddComponent<FlockSoftBoundary>();
    }
    public void RegisterARCard(string name, Transform card)
    {
        if (name.IndexOf("Orange", System.StringComparison.OrdinalIgnoreCase) >= 0) stageCard = card;
        switch (BirdJourneySession.BirdForCard(name))
        {
            case JourneyBird.FairyPitta: redCard = card; break;
            case JourneyBird.GreyHeron: yellowCard = card; break;
            case JourneyBird.Spoonbill: blueCard = card; break;
        }
    }
    public void RegisterStage(PortalStage stage)
    {
        if (portalStage != stage) tracker = new JourneyMissionTracker();
        portalStage = stage;
    }
    public bool AllowsBird(JourneyBird candidate) => IsPlaying && (free || bird == candidate) && candidate != JourneyBird.None;
    public bool CanDrag(VirtualCard card)
    {
        if (!InputEnabled) return false;
        if (card.transform == stageCard) return true;
        var candidate = BirdJourneySession.BirdForCard(card.name);
        if (AllowsBird(candidate)) return true;
        WrongCard(); return false;
    }
    public void WrongCard()
    {
        if (!IsPlaying || free || completed) return;
        toast = "目前需要「" + BirdJourneySession.CardName(bird) + "」與橘卡，\n其他卡牌暫時不觸發效果。";
        toastUntil = Time.unscaledTime + 2.5f;
    }
    private Transform SelectedCard => bird == JourneyBird.FairyPitta ? redCard : bird == JourneyBird.GreyHeron ? yellowCard : blueCard;
    private void LateUpdate()
    {
        if (performanceText != null)
        {
            performanceFrames++;
            performanceSeconds += Time.unscaledDeltaTime;
            if (performanceSeconds >= 0.5f)
            {
                performanceText.text = "效能：" + Mathf.RoundToInt(performanceFrames / performanceSeconds) + " FPS";
                performanceFrames = 0; performanceSeconds = 0f;
            }
        }
        if (hint == null) return;
        if (free)
        {
            hint.text = "自由創作｜紅、黃、藍卡皆已開放\n靠近橘卡組合地景，移遠讓鳥群返回。";
            return;
        }
        string phase = null; float landscape = 0f;
        if (portalStage != null && SelectedCard != null)
            portalStage.TryGetJourneyObservation(SelectedCard, out phase, out landscape);
        string step = phase == "Diving" ? "鳥群正在進入傳送窗…" : phase == "Inside" ? "鳥群已進窗，請保持卡片靠近。"
            : phase == "Emerging" ? "鳥群正在飛出，地景變化中…" : phase == "OnStage" ? "地景完成度 " + Mathf.RoundToInt(landscape * 100f) + "％，請稍候…"
            : phase == "Returning" ? "鳥群正在返回，請再次靠近舞台卡。" : "將" + BirdJourneySession.CardName(bird) + "靠近橘色舞台卡。";
        if (!IsPlaying) step = "閱讀任務說明後，按「開始互動」。";
        if (Time.unscaledTime < toastUntil) step = toast;
        hint.text = BirdJourneySession.BirdName(bird) + "｜" + BirdJourneySession.CardName(bird) + "＋橘卡\n" + step;
        if (!IsPlaying || completed) return;
        if (tracker.Observe(phase, landscape, modalOpen ? 0f : Time.deltaTime))
        {
            completed = true;
            BirdJourneySession.SaveCompletion(bird);
            var progress = BirdJourneySession.Progress;
            ShowModal("任務完成", "你已完成「" + BirdJourneySession.BirdName(bird) + "」的地景互動！\n\n已完成 " + progress.Count + "／3\n" +
                (progress.FreeCreationUnlocked ? "三種鳥都完成了，自由創作已解鎖。" : "返回選鳥頁，繼續認領其他鳥種。"),
                "完成並返回選鳥", ReturnToSelection, false);
        }
    }
    private static void ReturnToSelection() { BirdJourneySession.Load(BirdJourneySession.Selection); }
}
