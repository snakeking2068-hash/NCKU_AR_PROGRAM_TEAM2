using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Team2.Birding
{
    // Project after the flight controllers and PortalStage.LateUpdate have finished.
    [DefaultExecutionOrder(500)]
    [RequireComponent(typeof(WatchingHabitat))]
    public sealed class BirdWatchingV1 : MonoBehaviour
    {
        [Header("數位變焦")]
        [Tooltip("賞鳥模式的最小倍率。數位裁切至少為 1 倍；結束賞鳥會回到完整的 1 倍畫面。")]
        [SerializeField, Min(1f)] private float minZoom = 1f;
        [Tooltip("賞鳥模式的最大倍率，必須大於或等於最小倍率。")]
        [SerializeField, Min(1f)] private float maxZoom = 4f;
        [Tooltip("首次鎖定單隻鳥時使用的倍率，會限制在最小與最大倍率之間。")]
        [SerializeField, Min(1f)] private float initialZoom = 2;
        [Tooltip("鎖定或解除鎖定時的縮放過渡秒數；越小反應越快。")]
        [SerializeField, Min(.01f)] private float zoomSeconds = .6f;
        [Tooltip("拖動倍率滑桿時的縮放過渡秒數；越小反應越快。")]
        [SerializeField, Min(.01f)] private float sliderZoomSeconds = .1f;

        [Header("單鳥選取與追蹤")]
        [Tooltip("追蹤框與裁切中心追隨鳥隻的反應秒數；越小追得越緊。")]
        [SerializeField, Min(.01f)] private float followSeconds = .2f;
        [Tooltip("短邊 720 像素螢幕上的點選半徑，會按實際螢幕尺寸等比調整。")]
        [SerializeField, Min(1f)] private float tapRadiusAt720 = 40f;

        [Header("可編輯賞鳥介面")]
        [Tooltip("未指定場景介面時，實例化此 Prefab；位置、大小、顏色在 Prefab 內調整。")]
        [SerializeField] private WatchHud hudPrefab;
        [Tooltip("可選：使用場景內已配置的介面，優先於 HUD Prefab。")]
        [SerializeField] private WatchHud hudView;

        private sealed class Bird
        {
            internal Transform body;
            internal Renderer[] pieces;
            internal PortalFlockAdapter flock;
            internal JourneyBird species;
            internal Vector2 display;
            internal float depth;
            internal bool selectable;
        }

        private readonly Dictionary<Transform,Bird> birds = new Dictionary<Transform,Bird>();
        private WatchingHabitat habitat;
        private WatchHud hud;
        private VirtualCardDragger dragger;
        private Camera lens;
        private UniversalAdditionalCameraData cameraData;
        private WatchZoomPass pass;
        private Bird selected;
        private WatchView view = WatchView.Wide;
        private bool watching, restoreDrag, zoomUnavailable, zoomWarning, ownsHud;
        private int queuedFrame = -1;
        private float factor = 1f, from = 1f, goal = 1f, elapsed, duration;
        private string message, identity;
        private float messageUntil;
        private static readonly Vector2 Middle = new Vector2(.5f,.5f);

        private bool CanObserve => habitat != null && habitat.HasAccess &&
            (PortalBirdsMissionController.Active == null || PortalBirdsMissionController.Active.InputEnabled);

        private void Awake()
        {
            habitat = GetComponent<WatchingHabitat>();
            ValidateSettings();
            if (hudView != null && hudView.Root != null) hudView.Root.SetActive(false);
        }

        private void Start()
        {
            lens = Camera.main;
            if (lens == null) { Debug.LogError("賞鳥場景缺少 MainCamera。",this); enabled = false; return; }
            dragger = lens.GetComponent<VirtualCardDragger>();
            cameraData = lens.GetUniversalAdditionalCameraData();
            pass = new WatchZoomPass();
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += RenderView;
            if (hud != null && hud.Root != null) hud.Root.SetActive(CanObserve);
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= RenderView;
            Exit();
            if (hud != null && hud.Root != null) hud.Root.SetActive(false);
        }

        private void OnDestroy()
        {
            if (hud == null) return;
            hud.Unbind();
            if (ownsHud && hud.Root != null) Destroy(hud.Root);
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && hud != null && watching) Exit();
        }

        private void RenderView(ScriptableRenderContext context, Camera camera)
        {
            if (!CanObserve || !watching || lens != camera || pass == null || zoomUnavailable || view.Span >= .99999f) return;
            var renderer = cameraData.scriptableRenderer;
            if (renderer == null) { zoomUnavailable = true; return; }
            pass.View = view;
            queuedFrame = Time.frameCount;
            renderer.EnqueuePass(pass);
        }

        private void ToggleWatching()
        {
            if (!CanObserve || hud == null) return;
            if (watching) { Exit(); return; }
            watching = true;
            restoreDrag = dragger != null && dragger.enabled;
            if (restoreDrag) dragger.enabled = false;
            hud.Mode(true,false);
            // A configured minimum above 1 also applies before selecting a bird.
            RequestZoom(minZoom, zoomSeconds);
        }

        private void Exit()
        {
            if (restoreDrag && dragger != null) dragger.enabled = true;
            restoreDrag = watching = false;
            selected = null;
            messageUntil = 0;
            queuedFrame = -1;
            factor = goal = from = 1f;
            view = WatchView.Wide;
            if (hud != null)
            {
                hud.SetZoom(minZoom);
                hud.Mode(false,false);
            }
            birds.Clear();
        }

        private void Unpin()
        {
            selected = null;
            messageUntil = 0;
            hud.Mode(true,false);
            RequestZoom(minZoom,zoomSeconds);
        }

        private void RequestZoom(float value, float seconds)
        {
            from = factor;
            goal = zoomUnavailable ? 1f : Mathf.Clamp(value,minZoom,maxZoom);
            elapsed = 0;
            duration = Mathf.Max(0f,seconds);
            hud.SetZoom(goal);
        }

        private void OnSlider(float value)
        {
            if (CanObserve && watching) RequestZoom(value,sliderZoomSeconds);
        }

        private void Tell(string text)
        {
            message = text;
            messageUntil = Time.unscaledTime + 1.7f;
        }

        // Input is compared to the last image the player actually saw. Do not reproject
        // during Update: some flock transforms have already been restored by then.
        private void Pick(Vector2 position)
        {
            if (!CanObserve || !watching) return;
            Bird best = null;
            float radius = tapRadiusAt720 * Mathf.Min(Screen.width,Screen.height) / 720f;
            float nearest = radius * radius;
            foreach (var bird in birds.Values)
            {
                if (!bird.selectable || bird.body == null || !bird.body.gameObject.activeInHierarchy) continue;
                float distance = (bird.display - position).sqrMagnitude;
                if (distance > nearest || (best != null && Mathf.Approximately(distance,nearest) && bird.depth >= best.depth)) continue;
                best = bird;
                nearest = distance;
            }
            if (best == null) { Tell("沒點到鳥，請靠近鳥身再試一次。"); return; }
            bool first = selected == null;
            selected = best;
            identity = "已鎖定  /  " + BirdJourneySession.BirdName(best.species);
            messageUntil = 0;
            if (first) RequestZoom(Mathf.Max(initialZoom,hud.Requested),zoomSeconds);
            hud.Mode(true,true);
        }

        private bool Project(Bird bird, out Vector2 point, out float diameter, out float z)
        {
            point = Middle; diameter = z = 0f;
            if (bird.body == null || !bird.body.gameObject.activeInHierarchy ||
                bird.flock == null || !bird.flock.isActiveAndEnabled) return false;
            bool visible = false;
            Bounds bounds = default;
            foreach (var piece in bird.pieces)
            {
                if (piece == null || !piece.enabled || piece.forceRenderingOff || !piece.gameObject.activeInHierarchy) continue;
                if (!visible) bounds = piece.bounds;
                else bounds.Encapsulate(piece.bounds);
                visible = true;
            }
            if (!visible) return false;
            Vector3 p = lens.WorldToViewportPoint(bounds.center);
            z = p.z;
            point = p;
            if (z < lens.nearClipPlane || z > lens.farClipPlane) return false;
            if (bird == selected)
            {
                var edge = lens.WorldToScreenPoint(bounds.center + lens.transform.right * bounds.extents.magnitude);
                diameter = 2f * Mathf.Abs(edge.x - p.x * Screen.width);
            }
            return true;
        }

        private void CachePositions()
        {
            foreach (var b in birds.Values) b.selectable = false;
            foreach (var entry in habitat.Flocks)
            {
                var flock = entry.Value;
                if (flock == null || !flock.isActiveAndEnabled || habitat.InWindow(flock)) continue;
                var list = flock.Birds;
                for (int i=0; i<list.Count; i++)
                {
                    var body = list[i];
                    if (body == null) continue;
                    if (!birds.TryGetValue(body,out var bird))
                    {
                        bird = new Bird {body=body, species=entry.Key, flock=flock, pieces=body.GetComponentsInChildren<Renderer>(true)};
                        birds.Add(body,bird);
                    }
                    if (!Project(bird,out var raw,out _,out float z) || !WatchView.Inside(raw)) continue;
                    Vector2 screen = view.Display(raw);
                    if (!WatchView.Inside(screen)) continue;
                    bird.display = new Vector2(screen.x * Screen.width, screen.y * Screen.height);
                    bird.depth = z;
                    bird.selectable = true;
                }
            }
        }

        private void LateUpdate()
        {
            if (lens == null) return;
            if (!CanObserve)
            {
                if (watching) Exit();
                if (hud != null && hud.Root != null) hud.Root.SetActive(false);
                return;
            }
            if (!EnsureHud()) return;
            if (!hud.Root.activeSelf) hud.Root.SetActive(true);
            if (watching && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (selected != null) Unpin(); else Exit();
            }
            if (!watching)
            {
                hud.Refresh("自由創作  /  B04", habitat.MobileScene ?
                    "掃描鳥卡後按「賞鳥」，再點選一隻鳥。" : "拖曳卡片組合地景，按「賞鳥」選取個體。",1f);
                return;
            }
            if (queuedFrame >= 0 && pass.RecordedFrame < queuedFrame && Time.frameCount > queuedFrame)
                zoomUnavailable = true;
            if (zoomUnavailable && !zoomWarning)
            {
                zoomWarning = true;
                Debug.LogWarning("賞鳥縮放需要 URP Render Graph。已保留單鳥選取並回到 1 倍。",this);
                factor = 1f;
                RequestZoom(1f,0f);
                view = WatchView.Wide;
            }
            float dt = Mathf.Min(.1f,Time.unscaledDeltaTime);
            Vector2 focus = Middle;
            float extent = 0;
            bool haveTarget = selected != null;
            if (haveTarget)
            {
                if (selected.body == null || selected.flock == null)
                {
                    Unpin();
                    Tell("鳥群已離開，請重新選取。");
                }
                else if (habitat.InWindow(selected.flock) ||
                    !Project(selected,out focus,out extent,out _) || !WatchView.Inside(focus))
                {
                    bool throughPortal = habitat.InWindow(selected.flock);
                    bool inFront = Vector3.Dot(selected.body.position - lens.transform.position,lens.transform.forward) > 0f;
                    string tip = throughPortal ? "鳥群進入傳送窗，飛出後可再點選。" :
                        inFront && !WatchView.Inside(focus) ? "目標離開畫面，請往" + WatchView.Direction(focus) + "尋找。" :
                        "目標已離開視野，請轉動手機尋找。";
                    Unpin(); Tell(tip);
                }
            }
            elapsed += dt;
            factor = Mathf.SmoothStep(from,goal,duration <= 0 ? 1f : Mathf.Clamp01(elapsed/duration));
            if (selected == null) focus = Middle;
            view = view.Follow(focus,factor,dt,followSeconds);
            if (selected != null) hud.Track(view.Display(focus),extent * view.Zoom);
            CachePositions();
            string detail = zoomUnavailable ? "縮放未啟用，請確認 URP Render Graph 設定。" :
                Time.unscaledTime < messageUntil ? message :
                selected != null ? "拖動右側滑桿放大，點另一隻鳥切換。" :
                habitat.Flocks.Count == 0 ? "請先掃描紅、黃或藍色鳥卡。" : "點選鳥身鎖定，或拖動右側滑桿放大。";
            hud.Refresh(selected != null ? identity : "賞鳥  /  選取個體",detail,view.Zoom);
        }

        private bool EnsureHud()
        {
            if (hud != null) return true;
            if (hudView != null) hud = hudView;
            else if (hudPrefab != null)
            {
                hud = Instantiate(hudPrefab);
                ownsHud = true;
            }
            if (hud == null)
            {
                Debug.LogError("賞鳥介面未配置。請指定 BirdWatchingHud Prefab 或場景內的 WatchHud。",this);
                enabled = false;
                return false;
            }
            if (!hud.Bind(Pick, ToggleWatching, Unpin, OnSlider, minZoom, maxZoom))
            {
                Debug.LogError("賞鳥介面缺少必要元件參照，請檢查 WatchHud Inspector。",this);
                hud.Unbind();
                if (hud.Root != null)
                {
                    hud.Root.SetActive(false);
                    if (ownsHud) Destroy(hud.Root);
                }
                hud = null;
                ownsHud = false;
                enabled = false;
                return false;
            }
            hud.Mode(false,false);
            hud.SetZoom(minZoom);
            return true;
        }

        private void OnValidate() => ValidateSettings();

        private void ValidateSettings()
        {
            minZoom = Mathf.Max(1f,minZoom);
            maxZoom = Mathf.Max(minZoom,maxZoom);
            initialZoom = Mathf.Clamp(initialZoom,minZoom,maxZoom);
            zoomSeconds = Mathf.Max(.01f,zoomSeconds);
            sliderZoomSeconds = Mathf.Max(.01f,sliderZoomSeconds);
            followSeconds = Mathf.Max(.01f,followSeconds);
            tapRadiusAt720 = Mathf.Max(1f,tapRadiusAt720);
        }
    }
}
