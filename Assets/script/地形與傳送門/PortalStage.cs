using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

/// <summary>
/// 掛在橘卡（舞台卡）上。橘卡上是一座撕紙疊成的沙漠地形，中央有一個傳送窗。
///
/// 故事線（每一群鳥各自走一遍）：
/// 1. 紅卡或黃卡靠近橘卡 → 鳥群一隻一隻俯衝進中央的窗口（Diving）
/// 2. 鳥群在窗內停一下，窗口周圍一圈紙先翻成家鄉的顏色，提示「要出來了」（Inside）
/// 3. 鳥群從窗口噴出，螺旋往外飛；地形的擴散前緣跟著鳥群往外推，
///    鳥飛過的地方就變成家鄉的地形 —— 鳥群像畫筆一樣把高山／峽谷畫到沙漠上（Emerging）
/// 4. 擴散完後，鳥群在新地形的上方群飛（OnStage）
/// 5. 卡片拿走 → 鳥群先螺旋往窗口收攏，地形跟著縮回窗口，再飛回自己的卡片（Returning → OnCard）
/// 窗內的撕紙隧道和洞底地形圖保留給靠近看的人當彩蛋。
///
/// 兩群鳥都來時，兩種地形各占一邊（往各自卡片所在的方向）。藍卡靠近時，地形低處漲潮。
///
/// 原生路徑腳本持續模擬，PortalFlockAdapter 隔離模擬與顯示姿態；
/// 本元件在 LateUpdate 套用進出窗口的飛行曲線，不更動原生行為狀態。
/// </summary>
[DefaultExecutionOrder(0)]
public sealed class PortalStage : MonoBehaviour
{
    [Header("傳送窗")]
    [Tooltip("鳥群在窗內飛的位置（卡面下方）。")]
    [SerializeField] private Transform insideSlot = null;

    [Tooltip("鳥群在地形上方飛的位置。要比地形最高處還高。")]
    [SerializeField] private Transform aboveSlot = null;

    [Tooltip("鳥在窗內時使用的材質（Portal/SpriteInside），只在窗口範圍內顯示。")]
    [SerializeField] private Material insideBirdMaterial = null;
    [SerializeField] private Shader insideMeshShader = null;
    private readonly List<Material> meshMaterials = new List<Material>();

    [Tooltip("窗口半徑（公尺），要跟地形的 Window Radius 一樣。")]
    [SerializeField, Min(0.005f)] private float holeRadius = 0.016f;

    [Tooltip("傳送窗的 Stencil 遮罩（Portal/MaskTorn），撕痕形狀要跟地形一起隨機。")]
    [SerializeField] private Renderer windowMask = null;

    [Header("觸發距離")]
    [SerializeField, Min(0.01f)] private float enterRadius = 0.17f;
    [SerializeField, Min(0.01f)] private float exitRadius = 0.21f;

    [Tooltip("紅/黃卡看不到超過這個秒數，鳥群才飛回去（手機追蹤偶爾會閃斷）。")]
    [SerializeField, Min(0f)] private float lostGraceTime = 1f;

    [Header("鳥群範圍")]
    [Tooltip("鳥群回到原本卡片時，離卡面的高度（公尺），跟 ImageCubeSpawner 的 surfaceOffset 一樣。")]
    [SerializeField] private float homeSurfaceOffset = 0.02f;

    [Tooltip("窗內鳥群範圍的縮放（鳥群原本範圍 1m × 0.5m）。鳥本身大小會自動補償。")]
    [SerializeField, Range(0.02f, 1f)] private float insideAreaScale = 0.08f;

    [Tooltip("地形上方鳥群範圍的縮放。0.1 = 10cm × 5cm，大約是一張卡片。")]
    [SerializeField, Range(0.02f, 1f)] private float aboveAreaScale = 0.24f;

    [Header("飛行")]
    [SerializeField] private Vector2 flightDuration = new Vector2(1.2f, 2.0f);
    [SerializeField, Min(0f)] private float maxStartDelay = 1.2f;

    [Tooltip("俯衝進窗口前，先飛到窗口上方多高（公尺）。要比地形高。")]
    [SerializeField, Min(0f)] private float approachHeight = 0.09f;

    [SerializeField, Range(0f, 1f)] private float entranceSpread = 0.6f;
    [SerializeField, Min(0f)] private float waitingDriftSpeed = 0.03f;

    [Header("故事節奏")]
    [Tooltip("鳥群在窗內停多久才噴出來（秒）。")]
    [SerializeField, Min(0f)] private float insideDwell = 1f;

    [Tooltip("鳥群在窗內時，窗口周圍那一圈紙翻成新顏色要幾秒。")]
    [SerializeField, Min(0.05f)] private float rimSeconds = 0.6f;

    [Tooltip("窗口周圍先變色的那一圈有多寬（公尺）。")]
    [SerializeField, Min(0f)] private float rimWidth = 0.012f;

    [Header("噴發與螺旋")]
    [Tooltip("噴出 + 螺旋往外飛，每隻鳥要飛幾秒（最小～最大）。")]
    [SerializeField] private Vector2 burstDuration = new Vector2(2.4f, 3.2f);

    [Tooltip("噴出時每隻鳥出發的時間差（秒），小一點才像噴泉。")]
    [SerializeField, Min(0f)] private float burstMaxDelay = 0.7f;

    [Tooltip("噴出後先衝到窗口上方多高（公尺）。")]
    [SerializeField, Min(0f)] private float burstApexHeight = 0.11f;

    [Tooltip("往外飛時繞幾圈。")]
    [SerializeField, Min(0f)] private float spiralTurns = 0.75f;

    [Tooltip("收攏回窗口再飛回卡片，每隻鳥要飛幾秒（最小～最大）。")]
    [SerializeField] private Vector2 gatherDuration = new Vector2(2.2f, 3.0f);
    [SerializeField, Min(0f)] private float gatherMaxDelay = 0.6f;

    [Header("撕紙地形")]
    [Tooltip("一層一層的撕紙（Portal/PaperTerrain）。每層的高度就是它的 localPosition.y。")]
    [SerializeField] private Renderer[] terrainLayers = new Renderer[0];

    [Tooltip("海（藍卡），也是 Portal/PaperTerrain，會跟著水位上下移動。")]
    [SerializeField] private Renderer seaLayer = null;

    [Tooltip("窗內洞底的地形圖（Portal/TopoFloor），鳥群一進窗就先在這裡長出家鄉的地形。")]
    [SerializeField] private Renderer insideFloor = null;

    [Tooltip("把地形高度「烤」進圖片用的材質（Hidden/Portal/TerrainBake）。")]
    [SerializeField] private Material bakeMaterial = null;

    [Tooltip("地形圖片的解析度。越大越細，但越吃效能。")]
    [SerializeField] private int bakeResolution = 256;

    [Tooltip("地形紙的邊長（公尺），要跟每層紙的大小一樣。")]
    [SerializeField, Min(0.05f)] private float terrainSize = 0.32f;

    [Tooltip("地形最高的高度（公尺），要跟最上面那層紙差不多。")]
    [SerializeField, Min(0.005f)] private float maxHeight = 0.055f;

    [Tooltip("撕紙小島的半徑（公尺）。")]
    [SerializeField, Min(0.02f)] private float islandRadius = 0.13f;

    [Tooltip("傳送窗周圍往下凹的坡有多寬（公尺）。")]
    [SerializeField, Min(0f)] private float craterWidth = 0.016f;

    [Tooltip("每次出現都隨機生成不同的沙丘。")]
    [SerializeField] private bool randomSeed = true;
    [SerializeField] private float fixedSeed = 1f;

    [Header("鳥的影子")]
    [Tooltip("鳥群在地形上投下的影子有多濃。0 = 不要影子。")]
    [SerializeField, Range(0f, 1f)] private float birdShadowStrength = 0.5f;

    [Tooltip("影子往光的反方向偏多少（每公尺高度偏幾公尺）。")]
    [SerializeField, Min(0f)] private float birdShadowSlant = 0.35f;

    [Tooltip("地形擴散到最外面的半徑（公尺），要蓋到小島的邊緣。")]
    [SerializeField, Min(0.01f)] private float frontMaxRadius = 0.18f;

    [Tooltip("鳥群停下來群飛後，地形擴散到整張卡要幾秒。")]
    [SerializeField, Min(0.1f)] private float terrainGrowSeconds = 2f;

    [Tooltip("地形擴散前緣追上鳥群的速度：從中心追到最外圈要幾秒。")]
    [SerializeField, Min(0.05f)] private float followSeconds = 0.6f;

    [SerializeField, Min(0.1f)] private float terrainShrinkSeconds = 3f;
    [SerializeField, Min(0.1f)] private float previewGrowSeconds = 2f;
    [SerializeField, Min(0.1f)] private float splitSeconds = 1.5f;

    [Tooltip("藍卡距離橘卡小於這個值（公尺）時漲潮。")]
    [SerializeField, Min(0.01f)] private float seaRadius = 0.25f;

    [Tooltip("漲潮時海平面最高到多高（公尺）。")]
    [SerializeField, Min(0f)] private float maxSeaLevel = 0.009f;

    [Tooltip("小島外圍的海，從海岸往外擴大多寬（公尺）。")]
    [SerializeField, Min(0f)] private float oceanWidth = 0.08f;

    [Header("除錯")]
    [SerializeField] private bool logTransitions = true;

    // ---------------------------------------------------------------- 資料

    private enum Phase { OnCard, Diving, Inside, Emerging, OnStage, Returning }
    private enum Destination { Home, Inside, Above }
    private enum PathType { Dive, Emerge, Arc, Direct, Burst, Gather }
    private enum Theme { None, Red, Yellow }

    private sealed class Bird
    {
        public Transform transform;
        public Renderer[] renderers;
        public Material[][] originalMaterials;
        public Material[][] insideMaterials;
        public Vector3 originalScale;
        public bool usingInsideMaterial;

        public PathType path;
        public Vector3 startWorld;
        public Vector3 driftVelocity;
        public Vector2 entrance;
        public float delay;
        public float duration;
        public Vector3 lastWorld;
        public float spiralDegrees;     // 螺旋總共要轉幾度（出發時算好，飛行中不變，才不會跳圈）
    }

    private sealed class FlockState
    {
        public Transform home;
        public Vector3 homePosition;
        public Theme theme;
        public Phase phase = Phase.OnCard;
        public float phaseTime;
        public float phaseLength;
        public float insideTime;
        public float hiddenTime;
        public float areaScale = 1f;
        public FlockSoftBoundary softBoundary;
        public readonly List<Bird> birds = new List<Bird>();
    }

    private static readonly int LevelId = Shader.PropertyToID("_Level");
    private static readonly int SeedId = Shader.PropertyToID("_Seed");
    private static readonly int HoleRadiusId = Shader.PropertyToID("_HoleRadius");
    private static readonly int RadiusId = Shader.PropertyToID("_Radius");
    private static readonly int RedFrontId = Shader.PropertyToID("_RedFront");
    private static readonly int YellowFrontId = Shader.PropertyToID("_YellowFront");
    private static readonly int SplitId = Shader.PropertyToID("_Split");
    private static readonly int SplitDirId = Shader.PropertyToID("_SplitDir");
    private static readonly int SeaLevelId = Shader.PropertyToID("_SeaLevel");
    private static readonly int SizeId = Shader.PropertyToID("_Size");
    private static readonly int MaxHeightId = Shader.PropertyToID("_MaxHeight");
    private static readonly int CraterWidthId = Shader.PropertyToID("_CraterWidth");
    private static readonly int IslandRadiusId = Shader.PropertyToID("_IslandRadius");
    private static readonly int FrontMaxId = Shader.PropertyToID("_FrontMax");
    private static readonly int TerrainTexId = Shader.PropertyToID("_TerrainTex");
    private static readonly int BirdShadowTexId = Shader.PropertyToID("_BirdShadowTex");
    private static readonly int OceanRadiusId = Shader.PropertyToID("_OceanRadius");
    private static readonly int TerrainSizeId = Shader.PropertyToID("_TerrainSize");

    private const int ShadowResolution = 64;
    private static readonly int RedAmountId = Shader.PropertyToID("_RedAmount");
    private static readonly int YellowAmountId = Shader.PropertyToID("_YellowAmount");
    private static readonly int BlueAmountId = Shader.PropertyToID("_BlueAmount");

    private readonly Dictionary<PortalFlockAdapter, FlockState> flocks = new Dictionary<PortalFlockAdapter, FlockState>();
    private readonly List<PortalFlockAdapter> removeBuffer = new List<PortalFlockAdapter>();
    private float nextScanTime;

    private MaterialPropertyBlock props;
    private float seed;
    private float redPreview, yellowPreview;
    private float redFront, yellowFront;
    private float redFrontVelocity, yellowFrontVelocity;
    private float split;
    private Vector2 splitDir = Vector2.right;
    private float birdCardPositionSmoothing;
    private float blueAmount;

    private Material bakeInstance;
    private RenderTexture terrainTexture;
    private bool terrainDirty = true;
    private Vector4 lastBakeKey;
    private Texture2D birdShadowTexture;
    private float[] shadowBuffer;
    private Color32[] shadowPixels;
    private bool shadowWasEmpty;

    /// <summary>Retain and smooth the last tracked positions of bird cards on the stage.</summary>
    public void ConfigureCardTracking(float graceSeconds, float positionSmoothing)
    {
        lostGraceTime = Mathf.Max(0f, graceSeconds);
        birdCardPositionSmoothing = Mathf.Max(0f, positionSmoothing);
    }

    /// <summary>Apply a lighter paper/animation-shadow budget on a spawned mobile stage.</summary>
    public void ConfigureMobilePerformance(int layerBudget, int heightMapResolution, bool birdShadows)
    {
        if (terrainTexture == null) bakeResolution = Mathf.Clamp(heightMapResolution, 64, 256);
        if (!birdShadows) birdShadowStrength = 0f;
        var ordered = new List<Renderer>();
        foreach (Renderer layer in terrainLayers) if (layer != null) ordered.Add(layer);
        ordered.Sort((a, b) => a.transform.localPosition.y.CompareTo(b.transform.localPosition.y));
        int[] indices = PortalTerrainLod.SampleIndices(ordered.Count, layerBudget);
        var kept = new Renderer[indices.Length];
        foreach (Renderer layer in ordered) layer.enabled = false;
        var block = new MaterialPropertyBlock();
        for (int i = 0; i < indices.Length; i++)
        {
            Renderer layer = kept[i] = ordered[indices[i]];
            layer.enabled = true;
            float step = i > 0 ? layer.transform.localPosition.y - kept[i - 1].transform.localPosition.y
                : indices.Length > 1 ? ordered[indices[1]].transform.localPosition.y - layer.transform.localPosition.y : maxHeight;
            layer.GetPropertyBlock(block);
            block.SetFloat("_LayerStep", Mathf.Max(0.0001f, step));
            layer.SetPropertyBlock(block);
        }
        terrainLayers = kept;
        terrainDirty = true;
    }

    private void Awake()
    {
        Regenerate();
    }

    private void OnDestroy()
    {
        foreach (var state in flocks.Values)
            foreach (var bird in state.birds) SetInsideMaterial(bird, false);
        foreach (Material material in meshMaterials) Destroy(material);
        if (terrainTexture != null)
            terrainTexture.Release();

        Destroy(terrainTexture);
        Destroy(bakeInstance);
        Destroy(birdShadowTexture);
    }

    /// <summary>重新隨機生成沙丘（測試場景按 G）。</summary>
    public void Regenerate()
    {
        seed = randomSeed ? Random.Range(1f, 100f) : fixedSeed;
        terrainDirty = true;
    }

    private void LateUpdate()
    {
        if (insideSlot == null || aboveSlot == null)
            return;

        insideSlot.localScale = Vector3.one * insideAreaScale;
        aboveSlot.localScale = Vector3.one * aboveAreaScale;

        if (Time.time >= nextScanTime)
        {
            nextScanTime = Time.time + 0.5f;
            ScanFlocks();
        }

        removeBuffer.Clear();

        foreach (KeyValuePair<PortalFlockAdapter, FlockState> pair in flocks)
        {
            PortalFlockAdapter flock = pair.Key;
            FlockState state = pair.Value;

            if (flock == null || state.home == null)
            {
                removeBuffer.Add(flock);
                continue;
            }

            UpdateState(flock, state);
        }

        foreach (PortalFlockAdapter flock in removeBuffer)
            flocks.Remove(flock);

        UpdateTerrain();
    }

    private void UpdateState(PortalFlockAdapter flock, FlockState state)
    {
        bool homeVisible = IsCardVisible(state.home);
        state.hiddenTime = homeVisible ? 0f : state.hiddenTime + Time.deltaTime;

        Vector3 measuredPosition = state.home.position;
        if (birdCardPositionSmoothing <= 0f)
            state.homePosition = measuredPosition;
        else if (homeVisible)
        {
            float blend = 1f - Mathf.Exp(-birdCardPositionSmoothing * Time.deltaTime);
            state.homePosition = Vector3.Lerp(state.homePosition, measuredPosition, blend);
        }

        float distance = Vector3.ProjectOnPlane(state.homePosition - transform.position, transform.up).magnitude;
        float measuredDistance = Vector3.ProjectOnPlane(measuredPosition - transform.position, transform.up).magnitude;
        bool wantStage = homeVisible && distance < enterRadius && measuredDistance < enterRadius;
        bool wantHome = state.hiddenTime > lostGraceTime ||
            (homeVisible && distance > exitRadius && measuredDistance > exitRadius);

        switch (state.phase)
        {
            case Phase.OnCard:
            case Phase.Returning:
                if (wantStage)
                    BeginFlight(flock, state, Phase.Diving, Destination.Inside);
                break;

            case Phase.Inside:
                state.insideTime += Time.deltaTime;

                if (wantHome)
                    BeginFlight(flock, state, Phase.Returning, Destination.Home);
                else if (state.insideTime >= insideDwell)
                    BeginFlight(flock, state, Phase.Emerging, Destination.Above);
                break;

            case Phase.Diving:
            case Phase.Emerging:
            case Phase.OnStage:
                if (wantHome)
                    BeginFlight(flock, state, Phase.Returning, Destination.Home);
                break;
        }

        if (IsFlying(state.phase))
            UpdateFlight(state);
        flock.IsPortalControlled = state.phase != Phase.OnCard;
        flock.IsInTransit = IsFlying(state.phase) || state.phase == Phase.Inside;
    }

    private static bool IsFlying(Phase phase)
    {
        return phase == Phase.Diving || phase == Phase.Emerging || phase == Phase.Returning;
    }

    /// <summary>
    /// 卡片是否看得到。虛擬圖卡看物件是否啟用；手機 AR 的圖卡還要正在被追蹤
    /// （AR 圖卡離開畫面時物件不會被關掉，只是追蹤狀態變成 Limited）。
    /// </summary>
    private static bool IsCardVisible(Transform card)
    {
        if (!card.gameObject.activeInHierarchy)
            return false;

        ARTrackedImage image = card.GetComponent<ARTrackedImage>();
        return image == null || image.trackingState == TrackingState.Tracking;
    }

    /// <summary>Read-only task observation; completion requires visible cards and a finished landscape.</summary>
    public bool TryGetJourneyObservation(Transform home, out string phase, out float landscapeProgress)
    {
        phase = null; landscapeProgress = 0f;
        if (home == null || !isActiveAndEnabled || !IsCardVisible(home)) return false;
        ARTrackedImage stageImage = GetComponentInParent<ARTrackedImage>();
        if (stageImage != null && stageImage.trackingState != TrackingState.Tracking) return false;
        foreach (var state in flocks.Values)
        {
            if (state.home != home) continue;
            phase = state.phase.ToString();
            if (state.theme == Theme.Red)
                landscapeProgress = Mathf.Min(redPreview, redFront / Mathf.Max(0.001f, frontMaxRadius));
            else if (state.theme == Theme.Yellow)
                landscapeProgress = Mathf.Min(yellowPreview, yellowFront / Mathf.Max(0.001f, frontMaxRadius));
            else
            {
                ARTrackedImage image = home.GetComponent<ARTrackedImage>();
                string name = image != null ? image.referenceImage.name : home.name;
                if (name.IndexOf("Blue", System.StringComparison.OrdinalIgnoreCase) >= 0) landscapeProgress = blueAmount;
            }
            landscapeProgress = Mathf.Clamp01(landscapeProgress);
            return true;
        }
        return false;
    }

    public bool TryGetPhase(PortalFlockAdapter flock, out string phase)
    {
        if (flocks.TryGetValue(flock, out var state)) { phase = state.phase.ToString(); return true; }
        phase = null; return false;
    }

    private void ScanFlocks()
    {
        // Existing sprite prefabs also participate without asset changes.
        foreach (FlockController legacy in FindObjectsByType<FlockController>(FindObjectsSortMode.None))
            if (legacy.GetComponent<PortalFlockAdapter>() == null)
                legacy.gameObject.AddComponent<PortalFlockAdapter>();
        foreach (PortalFlockAdapter flock in FindObjectsByType<PortalFlockAdapter>(FindObjectsSortMode.None))
        {
            if (flocks.ContainsKey(flock) || flock.transform.parent == null || flock.Birds.Count == 0)
                continue;

            // 第一次看到的鳥群，它當下的父物件就是它「原本的卡片」。
            Transform home = flock.transform.parent;
            FlockSoftBoundary soft = flock.GetComponent<FlockSoftBoundary>();

            if (soft == null && flock.GetComponent<FlockController>() != null)
                soft = flock.gameObject.AddComponent<FlockSoftBoundary>();

            flocks.Add(flock, new FlockState
            {
                home = home,
                homePosition = home.position,
                theme = GetTheme(home),
                softBoundary = soft
            });
        }
    }

    private static Theme GetTheme(Transform card)
    {
        // 手機 AR 用圖卡庫裡的名字（Red_L_Target），虛擬圖卡用物件名稱（Card_Red_L）。
        ARTrackedImage image = card.GetComponent<ARTrackedImage>();
        string cardName = image != null ? image.referenceImage.name : card.name;

        if (cardName.IndexOf("Red", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return Theme.Red;

        if (cardName.IndexOf("Yellow", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return Theme.Yellow;

        return Theme.None;
    }

    // ---------------------------------------------------------------- 飛行

    private void BeginFlight(PortalFlockAdapter flock, FlockState state, Phase phase, Destination destination)
    {
        if (state.birds.Count == 0)
            CollectBirds(flock, state);

        bool wasFlying = IsFlying(state.phase);
        bool wasOverStage = state.phase == Phase.OnStage || state.phase == Phase.Emerging;
        Vector3 up = transform.up;

        // 先記住每隻鳥「現在」看到的位置和前進方向，再把鳥群搬到目的地。
        // 飛到一半改變目的地時，Transform 已經被 PortalFlockAdapter 改回群飛位置，要用上一幀畫面上的位置。
        foreach (Bird bird in state.birds)
        {
            if (bird.transform == null)
                continue;

            bird.startWorld = wasFlying ? bird.lastWorld : bird.transform.position;
            Vector3 forward = Vector3.ProjectOnPlane(bird.transform.forward, up).normalized;
            bird.driftVelocity = forward * waitingDriftSpeed * state.areaScale;
        }

        flock.enabled = true;

        switch (destination)
        {
            case Destination.Inside:
                flock.transform.SetParent(insideSlot, false);
                flock.transform.localPosition = Vector3.zero;
                state.areaScale = insideAreaScale;
                break;

            case Destination.Above:
                flock.transform.SetParent(aboveSlot, false);
                flock.transform.localPosition = Vector3.zero;
                state.areaScale = aboveAreaScale;
                break;

            default:
                flock.transform.SetParent(state.home, false);
                flock.transform.localPosition = Vector3.up * homeSurfaceOffset;
                state.areaScale = 1f;
                break;
        }

        flock.transform.localRotation = Quaternion.identity;

        // 範圍縮小時把鳥放大回來，讓鳥在畫面上的大小不變（抵達後由 FlockSoftBoundary 套用，飛行中由這裡套用）。
        if (state.softBoundary != null)
            state.softBoundary.ScaleCompensation = 1f / state.areaScale;

        float half = holeRadius * 0.7f * entranceSpread;
        float longest = 0f;

        foreach (Bird bird in state.birds)
        {
            if (bird.transform == null)
                continue;

            bird.transform.localScale = bird.originalScale / state.areaScale;

            // 依照「現在在卡面上還是窗內」和「要去哪」決定路線。
            bool belowNow = Vector3.Dot(bird.startWorld - transform.position, up) < 0f;

            if (destination == Destination.Inside)
                bird.path = belowNow ? PathType.Direct : PathType.Dive;
            else if (destination == Destination.Above)
                bird.path = belowNow ? PathType.Burst : PathType.Arc;     // 從窗口噴出、螺旋往外
            else if (belowNow)
                bird.path = PathType.Emerge;
            else
                bird.path = wasOverStage ? PathType.Gather : PathType.Arc; // 先收攏回窗口再飛回卡片

            bird.entrance = new Vector2(Random.Range(-half, half), Random.Range(-half, half));
            Vector2 duration = flightDuration;
            float maxDelay = maxStartDelay;

            if (bird.path == PathType.Burst)
            {
                duration = burstDuration;
                maxDelay = burstMaxDelay;

                // 螺旋從窗口的角度轉到目的地的角度，再多繞 spiralTurns 圈（全部同一個方向轉）。
                // 這時 Transform 還是鳥在新鳥群裡的位置，就是目的地。
                Vector3 targetLocal = transform.InverseTransformPoint(bird.transform.position);
                float fromDeg = Mathf.Atan2(bird.entrance.y, bird.entrance.x) * Mathf.Rad2Deg;
                float toDeg = Mathf.Atan2(targetLocal.z, targetLocal.x) * Mathf.Rad2Deg;
                bird.spiralDegrees = Mathf.Repeat(toDeg - fromDeg, 360f) + spiralTurns * 360f;
            }
            else if (bird.path == PathType.Gather)
            {
                duration = gatherDuration;
                maxDelay = gatherMaxDelay;
            }

            bird.delay = Random.Range(0f, maxDelay);
            bird.duration = Random.Range(Mathf.Min(duration.x, duration.y), Mathf.Max(duration.x, duration.y));
            bird.lastWorld = bird.startWorld;
            bird.transform.position = bird.startWorld;
            longest = Mathf.Max(longest, bird.delay + bird.duration);
        }

        flock.AreaScale = state.areaScale;
        flock.IsPortalControlled = true;
        flock.IsInTransit = true;
        state.phase = phase;
        state.phaseTime = 0f;
        state.phaseLength = longest;
        state.insideTime = 0f;

        if (logTransitions)
            Debug.Log($"[PortalStage] {state.home.name} 的鳥群：{PhaseName(phase)}（{state.birds.Count} 隻，約 {longest:0.0} 秒）", this);
    }

    private void UpdateFlight(FlockState state)
    {
        state.phaseTime += Time.deltaTime;
        Vector3 up = transform.up;

        foreach (Bird bird in state.birds)
        {
            if (bird.transform == null)
                continue;

            // 這時 Transform 的位置是 PortalFlockAdapter 這一幀算出的群飛位置，就是這隻鳥要追上的目標。
            Vector3 target = bird.transform.position;
            float elapsed = state.phaseTime - bird.delay;

            if (elapsed >= bird.duration)
            {
                // 已經抵達：完全交給 PortalFlockAdapter，直接加入群飛。
                bird.lastWorld = target;
                SetInsideMaterial(bird, Vector3.Dot(target - transform.position, up) < 0f);
                continue;
            }

            // 還沒輪到出發：原地往前慢慢飛，不要停在空中。
            if (elapsed < 0f)
                bird.startWorld += bird.driftVelocity * Time.deltaTime;

            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, bird.duration));
            float eased = t * t * (3f - 2f * t);
            Vector3 position = PathPoint(bird, target, eased);

            bird.transform.position = position;

            // 讓鳥面向飛行方向（只看卡面平面上的方向，三角形才不會翻過來）。
            Vector3 heading = Vector3.ProjectOnPlane(position - bird.lastWorld, up);

            if (heading.sqrMagnitude > 1e-10f)
                bird.transform.rotation = Quaternion.LookRotation(heading, up);

            bird.lastWorld = position;
            bird.transform.localScale = bird.originalScale / state.areaScale; // 飛行中不要被邊界縮小
            SetInsideMaterial(bird, Vector3.Dot(position - transform.position, up) < 0f);
        }

        if (state.phaseTime < state.phaseLength)
            return;

        switch (state.phase)
        {
            case Phase.Diving: state.phase = Phase.Inside; break;
            case Phase.Emerging: state.phase = Phase.OnStage; break;
            default: state.phase = Phase.OnCard; break;
        }

        state.insideTime = 0f;
        if (state.phase == Phase.OnCard || state.phase == Phase.OnStage)
            foreach (Bird bird in state.birds) SetInsideMaterial(bird, false);

        if (logTransitions)
            Debug.Log($"[PortalStage] {state.home.name} 的鳥群：{PhaseName(state.phase)}", this);
    }

    private Vector3 PathPoint(Bird bird, Vector3 target, float t)
    {
        Vector3 up = transform.up;

        // 窗口的位置每幀重新計算，所以飛行中拖動卡片，鳥也會跟著改變路線。
        Vector3 entrance = transform.TransformPoint(new Vector3(bird.entrance.x, 0f, bird.entrance.y));
        Vector3 above = entrance + up * approachHeight;
        Vector3 below = entrance - up * approachHeight * 0.4f;

        switch (bird.path)
        {
            case PathType.Dive:
                // 出發點 →（窗口上方）→ 窗口 →（窗口下方）→ 窗內
                return TwoSegmentPath(bird.startWorld, above, entrance, below, target, t);

            case PathType.Emerge:
                // 窗內 →（窗口下方）→ 窗口 →（窗口上方）→ 目的地
                return TwoSegmentPath(bird.startWorld, below, entrance, above, target, t);

            case PathType.Arc:
            {
                // 從高處劃一道弧線過去，不會擦到地形
                Vector3 mid = (bird.startWorld + target) * 0.5f;
                float startHeight = Vector3.Dot(bird.startWorld - transform.position, up);
                float targetHeight = Vector3.Dot(target - transform.position, up);
                float lift = Mathf.Max(startHeight, targetHeight, approachHeight) + 0.02f -
                             Vector3.Dot(mid - transform.position, up);
                return QuadraticBezier(bird.startWorld, mid + up * lift, target, t);
            }

            case PathType.Burst:
                return BurstPoint(bird, target, entrance, t);

            case PathType.Gather:
                return GatherPoint(bird, target, t);

            default:
                return Vector3.Lerp(bird.startWorld, target, t);
        }
    }

    /// <summary>
    /// 噴發：前 30% 從窗內往上衝出窗口，到窗口上方的最高點；
    /// 後 70% 從最高點螺旋往外，邊轉邊降到牠在地形上方群飛的位置。
    /// </summary>
    private Vector3 BurstPoint(Bird bird, Vector3 target, Vector3 entrance, float t)
    {
        const float launch = 0.3f;
        Vector3 up = transform.up;
        Vector3 apex = entrance + up * burstApexHeight;

        if (t < launch)
        {
            Vector3 below = entrance - up * approachHeight * 0.4f;
            Vector3 rise = entrance + up * burstApexHeight * 0.5f;
            return TwoSegmentPath(bird.startWorld, below, entrance, rise, apex, t / launch);
        }

        float s = (t - launch) / (1f - launch);

        // 在橘卡的平面上用「角度 + 半徑」來走螺旋
        Vector3 apexLocal = transform.InverseTransformPoint(apex);
        Vector3 targetLocal = transform.InverseTransformPoint(target);
        float fromDeg = Mathf.Atan2(apexLocal.z, apexLocal.x) * Mathf.Rad2Deg;
        float angle = (fromDeg + bird.spiralDegrees * s) * Mathf.Deg2Rad;

        float fromRadius = new Vector2(apexLocal.x, apexLocal.z).magnitude;
        float toRadius = new Vector2(targetLocal.x, targetLocal.z).magnitude;
        float radius = Mathf.Lerp(fromRadius, toRadius, 1f - (1f - s) * (1f - s)); // 一開始往外衝得快
        float height = Mathf.Lerp(apexLocal.y, targetLocal.y, s);

        Vector3 spiral = transform.TransformPoint(new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius));

        // 最後一小段平順地接上牠在群飛中的真正位置
        return Vector3.Lerp(spiral, target, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.85f, 1f, s)));
    }

    /// <summary>
    /// 收攏：前 45% 從地形上方螺旋往窗口上方集中；後 55% 從窗口上方劃弧線飛回自己的卡片。
    /// </summary>
    private Vector3 GatherPoint(Bird bird, Vector3 target, float t)
    {
        const float gather = 0.45f;
        Vector3 up = transform.up;
        Vector3 hub = transform.position + up * approachHeight;

        if (t < gather)
        {
            float s = t / gather;
            Vector3 startLocal = transform.InverseTransformPoint(bird.startWorld);
            Vector3 hubLocal = transform.InverseTransformPoint(hub);
            float fromDeg = Mathf.Atan2(startLocal.z, startLocal.x) * Mathf.Rad2Deg;
            float angle = (fromDeg - 200f * s) * Mathf.Deg2Rad; // 反方向轉，像被吸回窗口
            float radius = Mathf.Lerp(new Vector2(startLocal.x, startLocal.z).magnitude, 0.008f, s * s);
            float height = Mathf.Lerp(startLocal.y, hubLocal.y, s);
            return transform.TransformPoint(new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius));
        }

        // 從窗口上方（收攏結束的位置）飛回卡片
        float u = (t - gather) / (1f - gather);
        Vector3 startLocal2 = transform.InverseTransformPoint(bird.startWorld);
        float endDeg = Mathf.Atan2(startLocal2.z, startLocal2.x) * Mathf.Rad2Deg - 200f;
        Vector3 from = transform.TransformPoint(new Vector3(
            Mathf.Cos(endDeg * Mathf.Deg2Rad) * 0.008f, transform.InverseTransformPoint(hub).y,
            Mathf.Sin(endDeg * Mathf.Deg2Rad) * 0.008f));
        Vector3 control = Vector3.Lerp(from, target, 0.5f) + up * 0.03f;
        return QuadraticBezier(from, control, target, u);
    }

    /// <summary>兩段平滑曲線：前半段 start → mid（經過 c1 附近），後半段 mid → end（經過 c2 附近）。</summary>
    private static Vector3 TwoSegmentPath(Vector3 start, Vector3 c1, Vector3 mid, Vector3 c2, Vector3 end, float t)
    {
        const float split = 0.55f;

        if (t < split)
            return QuadraticBezier(start, c1, mid, t / split);

        return QuadraticBezier(mid, c2, end, (t - split) / (1f - split));
    }

    private static Vector3 QuadraticBezier(Vector3 a, Vector3 b, Vector3 c, float t)
    {
        float u = 1f - t;
        return u * u * a + 2f * u * t * b + t * t * c;
    }

    private static string PhaseName(Phase phase)
    {
        switch (phase)
        {
            case Phase.Diving: return "俯衝進窗";
            case Phase.Inside: return "在窗內";
            case Phase.Emerging: return "從窗口飛出";
            case Phase.OnStage: return "在地形上方群飛";
            case Phase.Returning: return "飛回卡片";
            default: return "回到卡片上";
        }
    }

    // ---------------------------------------------------------------- 地形

    /// <summary>地形擴散前緣現在要怎麼動。</summary>
    private enum FrontMode { Shrink, Hold, Rim, Follow, Full }

    /// <summary>
    /// 地形擴散的前緣（每種地形一個半徑，單位公尺）：
    /// - 鳥群在窗內：窗口周圍一圈先變色（Rim）
    /// - 鳥群噴出、螺旋往外：前緣跟著鳥群的平均半徑往外推，只會變大（Follow）
    /// - 鳥群停下來群飛：擴散到整張卡（Full）
    /// - 鳥群離開：縮回窗口（Shrink）
    /// </summary>
    private void UpdateTerrain()
    {
        bool redPreviewOn = false, yellowPreviewOn = false;
        FrontMode redMode = FrontMode.Shrink, yellowMode = FrontMode.Shrink;
        float redFollow = 0f, yellowFollow = 0f;
        FlockState redFlock = null, yellowFlock = null;

        foreach (FlockState state in flocks.Values)
        {
            if (state.theme == Theme.None)
                continue;

            bool preview = state.phase != Phase.OnCard && state.phase != Phase.Returning;
            FrontMode mode;
            float follow = 0f;

            switch (state.phase)
            {
                case Phase.OnStage: mode = FrontMode.Full; break;
                case Phase.Emerging:
                {
                    // 前緣追著鳥群；但鳥剛噴出時都在窗口正上方，所以也照時間穩定往外推，不會卡住再暴衝
                    float rim = holeRadius + rimWidth;
                    float progress = Smooth(Mathf.Clamp01(state.phaseTime / Mathf.Max(0.01f, state.phaseLength)));
                    mode = FrontMode.Follow;
                    follow = Mathf.Max(AverageBirdRadius(state) * 1.3f + 0.004f,
                                       Mathf.Lerp(rim, frontMaxRadius * 0.75f, progress));
                    break;
                }
                case Phase.Inside: mode = FrontMode.Rim; break;
                case Phase.Diving: mode = FrontMode.Hold; break;
                default: mode = FrontMode.Shrink; break;
            }

            if (state.theme == Theme.Red)
            {
                redPreviewOn |= preview;
                redFlock = state;
                redFollow = Mathf.Max(redFollow, follow);
                redMode = (FrontMode)Mathf.Max((int)redMode, (int)mode);
            }
            else
            {
                yellowPreviewOn |= preview;
                yellowFlock = state;
                yellowFollow = Mathf.Max(yellowFollow, follow);
                yellowMode = (FrontMode)Mathf.Max((int)yellowMode, (int)mode);
            }
        }

        redPreview = Approach(redPreview, redPreviewOn, previewGrowSeconds, terrainShrinkSeconds);
        yellowPreview = Approach(yellowPreview, yellowPreviewOn, previewGrowSeconds, terrainShrinkSeconds);
        redFront = MoveFront(redFront, ref redFrontVelocity, redMode, redFollow);
        yellowFront = MoveFront(yellowFront, ref yellowFrontVelocity, yellowMode, yellowFollow);

        // 兩種地形都在時各占一邊：紅色往紅卡那一側，黃色往黃卡那一側。
        bool both = redFront > 0.001f && yellowFront > 0.001f;
        split = Approach(split, both, splitSeconds, splitSeconds);

        if (both && redFlock != null && yellowFlock != null)
        {
            Vector3 local = transform.InverseTransformDirection(redFlock.homePosition - yellowFlock.homePosition);
            Vector2 dir = new Vector2(local.x, local.z);

            if (dir.sqrMagnitude > 1e-6f)
                splitDir = dir.normalized;
        }

        Vector3 blueCenter;
        float blueRadius, blueStrength;
        bool blue = BlueCardRepulsor.TryGetActiveField(out blueCenter, out blueRadius, out blueStrength) &&
                    Vector3.ProjectOnPlane(blueCenter - transform.position, transform.up).magnitude < seaRadius;
        blueAmount = Approach(blueAmount, blue, terrainGrowSeconds * 1.5f, terrainShrinkSeconds);

        float seaLevel = Mathf.Lerp(-0.002f, maxSeaLevel, Smooth(blueAmount));

        if (props == null)
            props = new MaterialPropertyBlock();

        BakeTerrain();
        UpdateBirdShadows();

        foreach (Renderer layer in terrainLayers)
        {
            if (layer != null)
                ApplyTerrain(layer, layer.transform.localPosition.y, seaLevel);
        }

        if (seaLayer != null)
        {
            // 藍卡靠近：先在小島外圍出現一圈海、從海岸往外擴大，水位再慢慢漲上來淹過低處
            bool showSea = blueAmount > 0.001f;
            seaLayer.enabled = showSea;

            if (showSea)
            {
                float oceanRadius = Mathf.Lerp(islandRadius - 0.01f, islandRadius + oceanWidth, Smooth(Mathf.Clamp01(blueAmount * 1.6f)));
                float level = Mathf.Lerp(0.001f, maxSeaLevel, Smooth(Mathf.Clamp01(blueAmount * 1.3f - 0.3f)));

                Vector3 p = seaLayer.transform.localPosition;
                seaLayer.transform.localPosition = new Vector3(p.x, level, p.z);

                seaLayer.GetPropertyBlock(props);
                props.SetFloat(SeaLevelId, level);
                props.SetFloat(OceanRadiusId, oceanRadius);
                props.SetFloat(HoleRadiusId, holeRadius);
                props.SetFloat(SizeId, seaLayer.transform.localScale.x);
                props.SetFloat(TerrainSizeId, terrainSize);
                props.SetFloat(MaxHeightId, maxHeight);

                if (terrainTexture != null)
                    props.SetTexture(TerrainTexId, terrainTexture);

                if (birdShadowTexture != null)
                    props.SetTexture(BirdShadowTexId, birdShadowTexture);

                seaLayer.SetPropertyBlock(props);
            }
        }

        if (windowMask != null)
        {
            windowMask.GetPropertyBlock(props);
            props.SetFloat(SeedId, seed);
            props.SetFloat(RadiusId, holeRadius);
            windowMask.SetPropertyBlock(props);
        }

        if (insideFloor != null)
        {
            insideFloor.GetPropertyBlock(props);
            props.SetFloat(RedAmountId, Smooth(redPreview));
            props.SetFloat(YellowAmountId, Smooth(yellowPreview));
            props.SetFloat(BlueAmountId, Smooth(blueAmount));
            insideFloor.SetPropertyBlock(props);
        }
    }

    private void ApplyTerrain(Renderer layer, float level, float seaLevel)
    {
        layer.GetPropertyBlock(props);
        props.SetFloat(LevelId, level);
        props.SetFloat(SeaLevelId, seaLevel);

        if (terrainTexture != null)
            props.SetTexture(TerrainTexId, terrainTexture);

        if (birdShadowTexture != null)
            props.SetTexture(BirdShadowTexId, birdShadowTexture);

        layer.SetPropertyBlock(props);
    }

    // ---------------------------------------------------------------- 地形高度圖（效能）

    /// <summary>
    /// 地形有變化時（擴散中、換種子）才把整座地形的高度算一次，存進 terrainTexture。
    /// 每層紙只讀這張圖，不用每個像素重算整座地形。
    /// </summary>
    private void BakeTerrain()
    {
        if (bakeMaterial == null)
            return;

        if (terrainTexture == null)
        {
            RenderTextureFormat format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)
                ? RenderTextureFormat.ARGBHalf
                : RenderTextureFormat.ARGB32;

            terrainTexture = new RenderTexture(bakeResolution, bakeResolution, 0, format, RenderTextureReadWrite.Linear)
            {
                name = "PortalTerrainHeight",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false
            };
            terrainTexture.Create();
            bakeInstance = new Material(bakeMaterial);
            terrainDirty = true;
        }

        // 跟上次烤的時候比，有變化才重烤
        Vector4 key = new Vector4(redFront + split * 10f, yellowFront + splitDir.x * 100f, seed + splitDir.y * 1000f, 0f);

        if (!terrainDirty && (key - lastBakeKey).sqrMagnitude < 1e-12f)
            return;

        lastBakeKey = key;
        terrainDirty = false;

        bakeInstance.SetFloat(SizeId, terrainSize);
        bakeInstance.SetFloat(MaxHeightId, maxHeight);
        bakeInstance.SetFloat(SeedId, seed);
        bakeInstance.SetFloat(HoleRadiusId, holeRadius);
        bakeInstance.SetFloat(CraterWidthId, craterWidth);
        bakeInstance.SetFloat(IslandRadiusId, islandRadius);
        bakeInstance.SetFloat(RedFrontId, redFront);
        bakeInstance.SetFloat(YellowFrontId, yellowFront);
        bakeInstance.SetFloat(FrontMaxId, frontMaxRadius);
        bakeInstance.SetFloat(SplitId, Smooth(split));
        bakeInstance.SetVector(SplitDirId, new Vector4(splitDir.x, splitDir.y, 0f, 0f));

        // 用 GL 在整張圖上畫一個方形，Shader 會用 UV 算出每個點的地形高度
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = terrainTexture;
        GL.PushMatrix();
        GL.LoadOrtho();
        bakeInstance.SetPass(0);
        GL.Begin(GL.QUADS);
        GL.TexCoord2(0f, 0f); GL.Vertex3(0f, 0f, 0f);
        GL.TexCoord2(0f, 1f); GL.Vertex3(0f, 1f, 0f);
        GL.TexCoord2(1f, 1f); GL.Vertex3(1f, 1f, 0f);
        GL.TexCoord2(1f, 0f); GL.Vertex3(1f, 0f, 0f);
        GL.End();
        GL.PopMatrix();
        RenderTexture.active = previous;
    }

    /// <summary>
    /// 鳥群的影子：把在地形上方的鳥畫進一張小圖（64×64），地形每層紙讀這張圖變暗。
    /// 影子往光的反方向偏一點，鳥飛越高，影子偏越多。
    /// </summary>
    private void UpdateBirdShadows()
    {
        if (birdShadowStrength <= 0f && birdShadowTexture == null) return;
        if (birdShadowTexture == null)
        {
            birdShadowTexture = new Texture2D(ShadowResolution, ShadowResolution, TextureFormat.RGBA32, false, true)
            {
                name = "PortalBirdShadows",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            shadowBuffer = new float[ShadowResolution * ShadowResolution];
            shadowPixels = new Color32[ShadowResolution * ShadowResolution];
            shadowWasEmpty = false;
        }

        System.Array.Clear(shadowBuffer, 0, shadowBuffer.Length);
        bool any = false;
        Vector3 up = transform.up;
        Vector2 lightDir = new Vector2(0.6f, 0.8f); // 跟地形 Shader 的光一樣（從 +x +z 照過來）
        float perBird = birdShadowStrength * 0.6f;

        if (perBird > 0f)
        {
            foreach (FlockState state in flocks.Values)
            {
                if (state.phase == Phase.OnCard || state.phase == Phase.Inside || state.phase == Phase.Diving)
                    continue;

                foreach (Bird bird in state.birds)
                {
                    if (bird.transform == null || !bird.transform.gameObject.activeInHierarchy)
                        continue;

                    Vector3 local = transform.InverseTransformPoint(bird.transform.position);

                    if (local.y <= 0f)
                        continue;

                    // 影子往光的反方向偏
                    float x = local.x - lightDir.x * local.y * birdShadowSlant;
                    float z = local.z - lightDir.y * local.y * birdShadowSlant;
                    float px = (x / terrainSize + 0.5f) * ShadowResolution - 0.5f;
                    float pz = (z / terrainSize + 0.5f) * ShadowResolution - 0.5f;
                    int ix = Mathf.FloorToInt(px);
                    int iz = Mathf.FloorToInt(pz);

                    if (ix < 0 || iz < 0 || ix >= ShadowResolution - 1 || iz >= ShadowResolution - 1)
                        continue;

                    // 分到旁邊 4 格，影子才會平順移動
                    float fx = px - ix, fz = pz - iz;
                    int i = iz * ShadowResolution + ix;
                    shadowBuffer[i] += perBird * (1f - fx) * (1f - fz);
                    shadowBuffer[i + 1] += perBird * fx * (1f - fz);
                    shadowBuffer[i + ShadowResolution] += perBird * (1f - fx) * fz;
                    shadowBuffer[i + ShadowResolution + 1] += perBird * fx * fz;
                    any = true;
                }
            }
        }

        if (!any && shadowWasEmpty)
            return; // 沒有影子，而且上次也是空的，不用重傳

        for (int i = 0; i < shadowBuffer.Length; i++)
        {
            byte value = (byte)(Mathf.Clamp01(shadowBuffer[i]) * 255f);
            shadowPixels[i] = new Color32(value, value, value, 255);
        }

        birdShadowTexture.SetPixels32(shadowPixels);
        birdShadowTexture.Apply(false);
        shadowWasEmpty = !any;
    }

    /// <summary>
    /// 依模式移動地形前緣的半徑（公尺）。用 SmoothDamp（像彈簧一樣有加速、減速），
    /// 換模式時速度會自然銜接，不會忽快忽慢。
    /// </summary>
    private float MoveFront(float current, ref float velocity, FrontMode mode, float followRadius)
    {
        float rim = holeRadius + rimWidth;
        float target;
        float smoothTime;

        switch (mode)
        {
            case FrontMode.Full:
                target = frontMaxRadius;
                smoothTime = terrainGrowSeconds * 0.45f;
                break;

            case FrontMode.Follow:
                // 前緣在鳥群外面一點；只往外推，不會因為鳥轉回來而縮回去
                target = Mathf.Max(current, Mathf.Clamp(followRadius, rim, frontMaxRadius));
                smoothTime = followSeconds * 0.5f;
                break;

            case FrontMode.Rim:
                target = rim;
                smoothTime = rimSeconds * 0.5f;
                break;

            case FrontMode.Hold:
                velocity = 0f;
                return current;

            default:
                target = 0f;
                smoothTime = terrainShrinkSeconds * 0.4f;
                break;
        }

        float next = Mathf.SmoothDamp(current, target, ref velocity, smoothTime, Mathf.Infinity, Time.deltaTime);

        // 已經非常接近目標就直接停在目標上（地形不再變化，就不用每幀重烤高度圖）
        if (Mathf.Abs(next - target) < 0.0002f)
        {
            velocity = 0f;
            return target;
        }

        return next;
    }

    /// <summary>已經從窗口噴出來（在卡面上方）的鳥，離窗口中心的平均水平距離。</summary>
    private float AverageBirdRadius(FlockState state)
    {
        Vector3 up = transform.up;
        float sum = 0f;
        int count = 0;

        foreach (Bird bird in state.birds)
        {
            if (bird.transform == null || state.phaseTime < bird.delay)
                continue;

            Vector3 offset = bird.lastWorld - transform.position;

            if (Vector3.Dot(offset, up) <= 0f)
                continue;

            sum += Vector3.ProjectOnPlane(offset, up).magnitude;
            count++;
        }

        return count > 0 ? sum / count : 0f;
    }

    private static float Approach(float current, bool on, float growSeconds, float shrinkSeconds)
    {
        float seconds = on ? growSeconds : shrinkSeconds;
        return Mathf.MoveTowards(current, on ? 1f : 0f, Time.deltaTime / seconds);
    }

    private static float Smooth(float t)
    {
        return t * t * (3f - 2f * t);
    }

    // ---------------------------------------------------------------- 鳥與材質

    private void CollectBirds(PortalFlockAdapter flock, FlockState state)
    {
        state.birds.Clear();
        foreach (Transform child in flock.Birds)
        {
            Renderer[] renderers = child.GetComponentsInChildren<Renderer>(true);
            var originals = new Material[renderers.Length][];
            var masked = new Material[renderers.Length][];
            for (int i = 0; i < renderers.Length; i++)
            {
                originals[i] = renderers[i].sharedMaterials;
                masked[i] = new Material[originals[i].Length];
                for (int j = 0; j < originals[i].Length; j++)
                {
                    Material source = originals[i][j];
                    if (renderers[i] is SpriteRenderer) { masked[i][j] = insideBirdMaterial; continue; }
                    if (source == null || insideMeshShader == null) { masked[i][j] = source; continue; }
                    var material = new Material(insideMeshShader);
                    if (source.HasProperty("_BaseColor")) material.SetColor("_BaseColor", source.GetColor("_BaseColor"));
                    else if (source.HasProperty("_Color")) material.SetColor("_BaseColor", source.GetColor("_Color"));
                    string tex = source.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
                    if (source.HasProperty(tex))
                    {
                        material.SetTexture("_BaseMap", source.GetTexture(tex));
                        material.SetTextureScale("_BaseMap", source.GetTextureScale(tex));
                        material.SetTextureOffset("_BaseMap", source.GetTextureOffset(tex));
                    }
                    meshMaterials.Add(material);
                    masked[i][j] = material;
                }
            }
            state.birds.Add(new Bird { transform = child, renderers = renderers,
                originalMaterials = originals, insideMaterials = masked,
                originalScale = state.softBoundary != null ? state.softBoundary.GetBaseScale(child) : flock.GetBaseScale(child) });
        }
    }

    private void SetInsideMaterial(Bird bird, bool inside)
    {
        if (bird.usingInsideMaterial == inside) return;
        bird.usingInsideMaterial = inside;
        for (int i = 0; i < bird.renderers.Length; i++)
            if (bird.renderers[i] != null)
                bird.renderers[i].sharedMaterials = inside ? bird.insideMaterials[i] : bird.originalMaterials[i];
    }

    private void OnValidate()
    {
        exitRadius = Mathf.Max(exitRadius, enterRadius + 0.005f);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.8f);
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, new Vector3(1f, 0.001f, 1f));
        Gizmos.DrawWireSphere(Vector3.zero, enterRadius);
        Gizmos.DrawWireSphere(Vector3.zero, exitRadius);
    }
}
