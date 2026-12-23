using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Team2.Birding
{
    /// <summary>Owns B04/test content independently of transient ARTrackedImage objects.</summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class WatchingHabitat : MonoBehaviour
    {
        [Header("正式 B04 自由模式")]
        [Tooltip("正式 B04 開啟：必須由既有任務流程解鎖並開始自由模式。獨立測試場景關閉。")]
        [SerializeField] private bool requireFreeMode = true;
        [Tooltip("沿用正式遊戲的解鎖與開始狀態，不會寫入任務進度。")]
        [SerializeField] private PortalBirdsMissionController mission;

        [Header("手機：沿用 B04 圖卡與既有 Prefab")]
        [SerializeField] private ARTrackedImageManager imageManager;
        [Tooltip("請在 XR Origin 預先配置 ARAnchorManager；缺少時仍以最後有效場景座標顯示。")]
        [SerializeField] private ARAnchorManager anchorManager;
        [SerializeField] private GameObject portalStagePrefab;
        [SerializeField] private BlueCardRepulsor blueRepulsor;
        [SerializeField] private GameObject redFlockPrefab, yellowFlockPrefab, blueFlockPrefab;

        [Header("失去辨識時的位置保持")]
        [Tooltip("Limited、None 或圖卡被移除後，保留該卡內容的最後有效位置；重新辨識恢復跟隨。")]
        [SerializeField] private bool holdLastPose = true;
        [Tooltip("失追後保持顯示的秒數；0 表示持續保持，直到離開場景。")]
        [SerializeField, Min(0f)] private float holdSeconds;
        [Tooltip("圖卡位置跟隨速度；0 直接跟隨。較小數值較平滑，但延遲較明顯。")]
        [SerializeField, Min(0f)] private float positionSmoothing = 12f;
        [Tooltip("圖卡旋轉跟隨速度；0 直接跟隨。")]
        [SerializeField, Min(0f)] private float rotationSmoothing = 12f;
        [Tooltip("鳥群離卡面的高度（公尺），初次生成及傳送門返卡均使用此高度。")]
        [SerializeField, Min(0f)] private float surfaceOffset = 0.02f;
        [Tooltip("配合既有 PortalStage Prefab 的 Home Surface Offset；目前原始值 0.02 公尺。若更換舞台 Prefab，兩者需一致。")]
        [SerializeField, Min(0f)] private float portalReturnOffset = 0.02f;
        [Tooltip("卡片停止顯示後，傳送門等待鳥群返卡的寬限秒數。")]
        [SerializeField, Min(0f)] private float portalLostGraceSeconds = 0.8f;

        [Header("空間錨點")]
        [Tooltip("為持續存在的桌面座標建立空間錨點；不把鳥群掛在會消失的 ARTrackedImage 上。")]
        [SerializeField] private bool useSpatialAnchor = true;
        [Tooltip("錨點建立失敗或被移除後的重試間隔（秒）。重試期間仍保留現有座標。")]
        [SerializeField, Min(0.1f)] private float anchorRetrySeconds = 2f;

        [Header("手機效能")]
        [SerializeField] private bool mobilePerformanceMode = true;
        [SerializeField, Range(1, 6)] private int mobileSpoonbillTeams = 2;
        [SerializeField, Min(0f)] private float mobileSpoonbillPatrolRadius = 0.05f;
        [SerializeField, Range(6, 22)] private int mobileTerrainLayers = 8;
        [SerializeField, Range(64, 256)] private int mobileTerrainResolution = 96;
        [SerializeField] private bool mobileBirdShadows;

        [Header("電腦：可拖曳的虛擬卡")]
        [SerializeField] private Transform redCard, yellowCard, blueCard;
        [SerializeField] private PortalStage portalStage;

        private sealed class CardState
        {
            internal string name;
            internal Transform root;
            internal Transform home;
            internal bool tracking;
            internal float lastTrackedTime;
        }

        internal readonly Dictionary<JourneyBird, PortalFlockAdapter> Flocks =
            new Dictionary<JourneyBird, PortalFlockAdapter>();
        private readonly Dictionary<string, CardState> cards = new Dictionary<string, CardState>();
        private readonly List<GameObject> previewHomes = new List<GameObject>();
        private readonly HashSet<string> warnings = new HashSet<string>();
        private WatchingTable table;
        private PortalStage previewStage;
        private bool started, contentActive;

        internal bool MobileScene => imageManager != null;
        internal bool HasAccess => isActiveAndEnabled && (!requireFreeMode ||
            mission != null && mission.IsPlaying &&
            mission.AllowsBird(JourneyBird.FairyPitta) &&
            mission.AllowsBird(JourneyBird.GreyHeron) &&
            mission.AllowsBird(JourneyBird.Spoonbill));

        private void Awake()
        {
            previewStage = portalStage;
            ResolveReferences();
            if (!MobileScene && !requireFreeMode)
                foreach (var card in FindObjectsByType<VirtualCard>(FindObjectsSortMode.None))
                    card.enabled = false;
        }

        private void OnEnable() => ResolveReferences();

        private void ResolveReferences()
        {
            if (requireFreeMode && mission == null)
                mission = FindFirstObjectByType<PortalBirdsMissionController>();
            if (anchorManager == null && imageManager != null)
                anchorManager = imageManager.GetComponent<ARAnchorManager>();
        }

        private void Start()
        {
            ResolveReferences();
            started = true;
            if (Application.isMobilePlatform) Screen.orientation = ScreenOrientation.Portrait;
            // Formal B04 keeps the existing mission-owned enable/disable behavior.
            if (!requireFreeMode && blueRepulsor != null) blueRepulsor.enabled = true;
        }

        private void Update()
        {
            if (!started) return;
            if (!HasAccess)
            {
                if (contentActive) ClearContent();
                return;
            }
            if (!contentActive)
            {
                contentActive = true;
                if (!MobileScene)
                {
                    SpawnPreview(JourneyBird.FairyPitta, redCard);
                    SpawnPreview(JourneyBird.GreyHeron, yellowCard);
                    SpawnPreview(JourneyBird.Spoonbill, blueCard);
                }
            }
            if (!MobileScene) return;

            bool canTrack = ARSession.state == ARSessionState.SessionTracking && imageManager.isActiveAndEnabled;
            if (canTrack) table?.UpdateAnchor();
            foreach (var state in cards.Values) state.tracking = false;
            if (canTrack)
                foreach (var image in imageManager.trackables)
                {
                    if (image == null || !image.isActiveAndEnabled || image.trackingState != TrackingState.Tracking) continue;
                    Observe(image);
                }

            // A removed trackable never owns or destroys this dictionary's content.
            foreach (var state in cards.Values)
            {
                if (state.root == null) continue;
                bool visible = state.tracking || holdLastPose &&
                    (holdSeconds <= 0f || Time.unscaledTime - state.lastTrackedTime <= holdSeconds);
                if (state.root.gameObject.activeSelf != visible) state.root.gameObject.SetActive(visible);
            }
        }

        private void Observe(ARTrackedImage image)
        {
            string name = image.referenceImage.name;
            if (string.IsNullOrEmpty(name)) return;
            bool stage = name.IndexOf("Orange", System.StringComparison.OrdinalIgnoreCase) >= 0;
            var species = BirdJourneySession.BirdForCard(name);
            if (!stage && species == JourneyBird.None) return;
            var guid = image.referenceImage.guid;
            string key = guid != System.Guid.Empty ? guid.ToString("N") : name;
            if (!cards.TryGetValue(key, out var state))
            {
                table ??= new WatchingTable(anchorManager, image.transform, useSpatialAnchor, anchorRetrySeconds);
                var root = new GameObject(name).transform;
                root.SetParent(table.Root, false);
                root.SetPositionAndRotation(image.transform.position, image.transform.rotation);
                state = new CardState { name = name, root = root, home = root };
                cards.Add(key, state);
                if (stage) SpawnStage(state);
                else state.home = Spawn(species, root, name);
                if (mission != null) mission.RegisterARCard(name, state.home);
            }
            else
            {
                float positionBlend = Blend(positionSmoothing);
                float rotationBlend = Blend(rotationSmoothing);
                state.root.SetPositionAndRotation(
                    Vector3.Lerp(state.root.position, image.transform.position, positionBlend),
                    Quaternion.Slerp(state.root.rotation, image.transform.rotation, rotationBlend));
            }
            state.tracking = true;
            state.lastTrackedTime = Time.unscaledTime;
        }

        private static float Blend(float speed) => speed <= 0f ? 1f : 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime);

        private void SpawnStage(CardState state)
        {
            if (portalStagePrefab == null)
            {
                Warn("stage", "WatchingHabitat 缺少 Portal Stage Prefab，無法生成橘卡舞台。");
                return;
            }
            var obj = Instantiate(portalStagePrefab, state.root, false);
            obj.name = "PortalStage";
            obj.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            portalStage = obj.GetComponent<PortalStage>();
            if (portalStage == null)
            {
                Warn("stage-component", "Portal Stage Prefab 缺少 PortalStage Component。");
                Destroy(obj);
                return;
            }
            if (mobilePerformanceMode)
                portalStage.ConfigureMobilePerformance(mobileTerrainLayers, mobileTerrainResolution, mobileBirdShadows);
            // Stable homes already smooth the card pose; avoid smoothing the same measurement twice.
            portalStage.ConfigureCardTracking(portalLostGraceSeconds, 0f);
            if (mission != null) mission.RegisterStage(portalStage);
        }

        private void SpawnPreview(JourneyBird species, Transform card)
        {
            if (card == null) return;
            var home = Spawn(species, card, card.name);
            if (home != card) previewHomes.Add(home.gameObject);
        }

        private Transform Spawn(JourneyBird species, Transform cardRoot, string cardName)
        {
            var prefab = species == JourneyBird.FairyPitta ? redFlockPrefab :
                         species == JourneyBird.GreyHeron ? yellowFlockPrefab : blueFlockPrefab;
            if (cardRoot == null || Flocks.ContainsKey(species)) return cardRoot;
            if (prefab == null)
            {
                Warn(species.ToString(), "WatchingHabitat 缺少鳥群 Prefab：" + species);
                return cardRoot;
            }
            // PortalStage returns to its existing 0.02m local offset. This separate home
            // makes initial placement and returning placement honor surfaceOffset together.
            var home = new GameObject(cardName + " Flock Home").transform;
            home.SetParent(cardRoot, false);
            home.localPosition = Vector3.up * (surfaceOffset - portalReturnOffset);
            var obj = Instantiate(prefab, home, false);
            obj.name = "FlockVisual";
            obj.transform.SetLocalPositionAndRotation(Vector3.up * portalReturnOffset, Quaternion.identity);
            PortalBirdsMissionController.PrepareFlock(obj);
            var adapter = obj.GetComponent<PortalFlockAdapter>();
            if (mobilePerformanceMode)
                foreach (var path in obj.GetComponentsInChildren<黑面琵鷺_路線>(true))
                    path.ConfigureMobileFlock(mobileSpoonbillTeams, mobileSpoonbillPatrolRadius);
            if (MobileScene && mobilePerformanceMode) adapter.EnableMobileAnimationCulling();
            Flocks.Add(species, adapter);
            return home;
        }

        private void Warn(string key, string text)
        {
            if (warnings.Add(key)) Debug.LogWarning(text, this);
        }

        internal bool InWindow(PortalFlockAdapter flock) =>
            flock != null && flock.IsInTransit && portalStage != null &&
            portalStage.TryGetPhase(flock, out string phase) && phase == "Inside";

        private void OnDisable() => ClearContent();
        private void OnDestroy() => ClearContent();

        private void ClearContent()
        {
            // Portal flights can reparent flocks outside their card home.
            foreach (var flock in Flocks.Values)
                if (flock != null)
                {
                    flock.gameObject.SetActive(false);
                    Destroy(flock.gameObject);
                }
            Flocks.Clear();
            foreach (var home in previewHomes) if (home != null) Destroy(home);
            previewHomes.Clear();
            if (mission != null && MobileScene)
            {
                foreach (var state in cards.Values) mission.RegisterARCard(state.name, null);
                mission.RegisterStage(null);
            }
            cards.Clear();
            table?.Dispose();
            table = null;
            portalStage = previewStage;
            contentActive = false;
        }

        private void OnValidate()
        {
            holdSeconds = Mathf.Max(0f, holdSeconds);
            positionSmoothing = Mathf.Max(0f, positionSmoothing);
            rotationSmoothing = Mathf.Max(0f, rotationSmoothing);
            surfaceOffset = Mathf.Max(0f, surfaceOffset);
            portalReturnOffset = Mathf.Max(0f, portalReturnOffset);
            portalLostGraceSeconds = Mathf.Max(0f, portalLostGraceSeconds);
            anchorRetrySeconds = Mathf.Max(0.1f, anchorRetrySeconds);
            mobileSpoonbillTeams = Mathf.Clamp(mobileSpoonbillTeams, 1, 6);
            mobileSpoonbillPatrolRadius = Mathf.Max(0f, mobileSpoonbillPatrolRadius);
            mobileTerrainLayers = Mathf.Clamp(mobileTerrainLayers, 6, 22);
            mobileTerrainResolution = Mathf.Clamp(mobileTerrainResolution, 64, 256);
        }
    }
}
