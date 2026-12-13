using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

/// <summary>Mission-aware spawning for B01 and the UI AR scenes, with tracking-loss tolerance.</summary>
public sealed class JourneyARSpawner : MonoBehaviour
{
    [SerializeField] private ARTrackedImageManager imageManager = null;
    [SerializeField] private GameObject redFlockPrefab = null, yellowFlockPrefab = null, blueFlockPrefab = null, portalStagePrefab = null;
    [SerializeField] private float surfaceOffset = 0.02f;
    [Header("圖卡追蹤穩定")]
    [Tooltip("圖卡短暫失去追蹤時，維持顯示幾秒，避免地形閃爍。")]
    [SerializeField, Min(0f)] private float trackingLostGraceSeconds = 0.8f;
    [Tooltip("地形追隨橘卡的平滑速度；0 表示直接跟隨。")]
    [SerializeField, Min(0f)] private float stagePoseSmoothing = 12f;

    [Tooltip("平滑鳥卡位置以穩定 Portal 距離和地景分界；0 表示直接使用追蹤位置。")]
    [SerializeField, Min(0f)] private float birdCardPositionSmoothing;

    [Header("手機效能設定")]
    [SerializeField] private bool mobilePerformanceMode = false;
    [SerializeField, Range(1, 6)] private int mobileSpoonbillTeams = 2;
    [Tooltip("黑面琵鷺在藍卡上方的巡飛半徑（公尺），0 使用原本的巡飛半徑。")]
    [SerializeField, Min(0f)] private float mobileSpoonbillCardPatrolRadius;
    [SerializeField, Range(6, 22)] private int mobileTerrainLayers = 12;
    [SerializeField, Range(64, 256)] private int mobileTerrainResolution = 128;
    private bool MobileProfile => mobilePerformanceMode && Application.platform == RuntimePlatform.Android;

    private sealed class Content
    {
        internal GameObject instance;
        internal bool stage;
        internal Vector3 position;
        internal Quaternion rotation;
        internal readonly JourneyTrackingHold visibility = new JourneyTrackingHold();
    }
    private readonly Dictionary<ARTrackedImage, Content> spawned = new Dictionary<ARTrackedImage, Content>();
    private readonly List<ARTrackedImage> removed = new List<ARTrackedImage>();
    private readonly HashSet<ARTrackedImage> warned = new HashSet<ARTrackedImage>();
    private PortalBirdsMissionController mission;
    private void Start() { mission = FindFirstObjectByType<PortalBirdsMissionController>(); }
    private void Update()
    {
        if (imageManager == null || mission == null) return;
        // Retrying known trackables handles cards scanned before starting a task.
        foreach (ARTrackedImage image in imageManager.trackables)
        {
            if (image == null) continue;
            string name = image.referenceImage.name;
            mission.RegisterARCard(name, image.transform);
            if (image.trackingState != TrackingState.Tracking) warned.Remove(image);
            if (!spawned.ContainsKey(image) && image.trackingState == TrackingState.Tracking && mission.IsPlaying)
            {
                bool stage = name.IndexOf("Orange", System.StringComparison.OrdinalIgnoreCase) >= 0;
                var bird = BirdJourneySession.BirdForCard(name);
                if (!stage && !mission.AllowsBird(bird))
                { if (bird != JourneyBird.None && warned.Add(image)) mission.WrongCard(); continue; }
                GameObject prefab = stage ? portalStagePrefab : bird == JourneyBird.FairyPitta ? redFlockPrefab
                    : bird == JourneyBird.GreyHeron ? yellowFlockPrefab : blueFlockPrefab;
                if (prefab == null) continue;
                var instance = Instantiate(prefab, image.transform, false);
                instance.name = stage ? "PortalStage" : "FlockVisual";
                instance.transform.localPosition = stage ? Vector3.zero : Vector3.up * surfaceOffset;
                instance.transform.localRotation = Quaternion.identity;
                if (stage)
                {
                    var portal = instance.GetComponent<PortalStage>();
                    if (portal != null)
                    {
                        if (MobileProfile) portal.ConfigureMobilePerformance(mobileTerrainLayers, mobileTerrainResolution, false);
                        if (birdCardPositionSmoothing > 0f)
                            portal.ConfigureCardTracking(trackingLostGraceSeconds, birdCardPositionSmoothing);
                    }
                    mission.RegisterStage(portal);
                }
                else
                {
                    PortalBirdsMissionController.PrepareFlock(instance);
                    if (MobileProfile)
                    {
                        foreach (var controller in instance.GetComponentsInChildren<黑面琵鷺_路線>(true))
                            controller.ConfigureMobileFlock(mobileSpoonbillTeams, mobileSpoonbillCardPatrolRadius);
                        instance.GetComponent<PortalFlockAdapter>().EnableMobileAnimationCulling();
                    }
                }
                var content = new Content { instance = instance, stage = stage,
                    position = instance.transform.position, rotation = instance.transform.rotation };
                content.visibility.Observe(true, 0f, trackingLostGraceSeconds);
                spawned.Add(image, content);
            }
        }
        removed.Clear();
        foreach (var pair in spawned)
        {
            Content content = pair.Value;
            GameObject instance = content.instance;
            if (pair.Key == null || instance == null)
            {
                if (instance != null) Destroy(instance);
                removed.Add(pair.Key); continue;
            }
            bool tracking = pair.Key.gameObject.activeInHierarchy && pair.Key.trackingState == TrackingState.Tracking;
            content.visibility.Observe(tracking, Time.unscaledDeltaTime, trackingLostGraceSeconds);
            if (content.stage)
            {
                if (tracking)
                {
                    float blend = !instance.activeSelf || stagePoseSmoothing <= 0f ? 1f
                        : 1f - Mathf.Exp(-stagePoseSmoothing * Time.unscaledDeltaTime);
                    content.position = Vector3.Lerp(content.position, pair.Key.transform.position, blend);
                    content.rotation = Quaternion.Slerp(content.rotation, pair.Key.transform.rotation, blend);
                }
                // Limited/None poses can be unreliable. Hold the last valid world pose
                // during the grace interval, even if the tracked parent changes pose.
                instance.transform.SetPositionAndRotation(content.position, content.rotation);
            }
            var adapter = instance.GetComponent<PortalFlockAdapter>();
            bool visible = instance.transform.parent != pair.Key.transform || content.visibility.Visible
                || (adapter != null && adapter.IsPortalControlled);
            if (instance.activeSelf != visible) instance.SetActive(visible);
        }
        foreach (var image in removed) { spawned.Remove(image); warned.Remove(image); }
    }
}
