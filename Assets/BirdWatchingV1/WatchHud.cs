using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Team2.Birding
{
    /// <summary>Bindings and state for the authored BirdWatchingHud prefab.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Canvas))]
    public sealed class WatchHud : MonoBehaviour
    {
        [Header("預先配置的 UI 引用")]
        [SerializeField, Tooltip("Prefab 根 Canvas；位置、縮放模式及排序可直接在 Editor 調整。")]
        private Canvas canvas;
        [SerializeField] private RectTransform safe;
        [SerializeField] private RectTransform reticle;
        [SerializeField] private WatchPointerCapture capture;
        [SerializeField] private Image rail;
        [SerializeField] private Button toggle;
        [SerializeField] private Button release;
        [SerializeField] private Text action;
        [SerializeField] private Text title;
        [SerializeField] private Text detail;
        [SerializeField] private Text fps;
        [SerializeField] private Text magnification;
        [SerializeField] private Slider slider;
        [SerializeField, Tooltip("獨立測試場景使用的預置 EventSystem；有其他啟用中的 EventSystem 時停用此備援。")]
        private EventSystem fallbackEventSystem;

        [Header("安全區與按鈕")]
        [SerializeField, Tooltip("依手機瀏海與系統導覽列調整安全區容器，子物件排版仍由 RectTransform 控制。")]
        private bool respectSafeArea = true;
        [SerializeField, Tooltip("鎖定時，賞鳥按鈕相對原本 Editor 位置的位移。解除鎖定按鈕可直接在 Prefab 調整。")]
        private Vector2 lockedToggleOffset = new Vector2(148f, 0f);
        [SerializeField] private string enterLabel = "賞鳥";
        [SerializeField] private string exitLabel = "結束賞鳥";

        [Header("追蹤框與效能顯示")]
        [SerializeField, Min(0f), Tooltip("鳥隻螢幕投影外緣增加的 UI 邊距。")]
        private float reticlePadding = 24f;
        [SerializeField, Min(1f)] private float minReticleSize = 76f;
        [SerializeField, Min(1f)] private float maxReticleSize = 230f;
        [SerializeField, Min(0.1f), Tooltip("FPS 顯示更新間隔，單位為秒。")]
        private float fpsInterval = 0.5f;

        private UnityAction boundToggle;
        private UnityAction boundRelease;
        private UnityAction<float> boundZoom;
        private Vector2 authoredTogglePosition;
        private bool hasAuthoredPosition;
        private bool watching;
        private bool interactionEnabled = true;
        private float sampleTime;
        private int frames;
        private int lastTenths = -1;
        private Rect previousSafe;
        private int lastWidth, lastHeight;

        public GameObject Root => gameObject;
        public float Requested => slider != null ? slider.value : 1f;
        public bool IsConfigured => canvas != null && safe != null && reticle != null &&
            capture != null && rail != null && toggle != null && release != null &&
            action != null && title != null && detail != null && fps != null &&
            magnification != null && slider != null;

        private void Awake()
        {
            RememberLayout();
            ConfigureEventSystem();
        }

        private void OnEnable()
        {
            lastWidth = lastHeight = 0;
            Layout();
        }

        public bool Bind(Action<Vector2> tap, UnityAction toggleMode, UnityAction unpin,
            UnityAction<float> zoom, float min, float max)
        {
            Unbind();
            if (!IsConfigured)
            {
                Debug.LogError("賞鳥 HUD 缺少 Prefab 序列化引用，請檢查 WatchHud 的 UI 引用。", this);
                return false;
            }
            RememberLayout();
            ConfigureEventSystem();
            capture.SetHandler(tap);
            boundToggle = toggleMode;
            boundRelease = unpin;
            boundZoom = zoom;
            if (boundToggle != null) toggle.onClick.AddListener(boundToggle);
            if (boundRelease != null) release.onClick.AddListener(boundRelease);
            slider.minValue = min;
            slider.maxValue = Mathf.Max(min, max);
            slider.wholeNumbers = false;
            slider.SetValueWithoutNotify(min);
            if (boundZoom != null) slider.onValueChanged.AddListener(boundZoom);
            sampleTime = 0f;
            frames = 0;
            lastTenths = -1;
            interactionEnabled = true;
            Layout();
            Mode(false, false);
            return true;
        }

        /// <summary>Remove only this controller's callbacks; preserve authored persistent events.</summary>
        public void Unbind()
        {
            if (capture != null) capture.SetHandler(null);
            if (toggle != null && boundToggle != null) toggle.onClick.RemoveListener(boundToggle);
            if (release != null && boundRelease != null) release.onClick.RemoveListener(boundRelease);
            if (slider != null && boundZoom != null) slider.onValueChanged.RemoveListener(boundZoom);
            boundToggle = null;
            boundRelease = null;
            boundZoom = null;
        }

        private void RememberLayout()
        {
            if (hasAuthoredPosition || toggle == null) return;
            authoredTogglePosition = ((RectTransform)toggle.transform).anchoredPosition;
            hasAuthoredPosition = true;
        }

        private void ConfigureEventSystem()
        {
            if (fallbackEventSystem == null) return;
            bool hasSceneEventSystem = false;
            foreach (var system in FindObjectsByType<EventSystem>(FindObjectsSortMode.None))
            {
                if (system == fallbackEventSystem || !system.isActiveAndEnabled) continue;
                hasSceneEventSystem = true;
                break;
            }
            // The prefab child starts inactive, so it cannot register with EventSystem
            // before this check when a mission scene already provides input.
            bool useFallback = !hasSceneEventSystem;
            if (fallbackEventSystem.gameObject.activeSelf != useFallback)
                fallbackEventSystem.gameObject.SetActive(useFallback);
        }

        public void SetZoom(float value)
        {
            if (slider != null) slider.SetValueWithoutNotify(value);
        }

        public void SetInteractionEnabled(bool value)
        {
            interactionEnabled = value;
            if (capture != null) capture.gameObject.SetActive(watching && value);
        }

        public void Mode(bool isWatching, bool locked)
        {
            if (!IsConfigured) return;
            watching = isWatching;
            capture.gameObject.SetActive(isWatching && interactionEnabled);
            rail.gameObject.SetActive(isWatching);
            release.gameObject.SetActive(locked);
            action.text = isWatching ? exitLabel : enterLabel;
            RememberLayout();
            ((RectTransform)toggle.transform).anchoredPosition = authoredTogglePosition +
                (locked ? lockedToggleOffset : Vector2.zero);
            if (!locked) HideReticle();
        }

        public void Track(Vector2 point, float pixels)
        {
            if (reticle == null || canvas == null) return;
            if (!WatchView.Inside(point)) { HideReticle(); return; }
            reticle.anchorMin = reticle.anchorMax = point;
            reticle.anchoredPosition = Vector2.zero;
            reticle.sizeDelta = Vector2.one * Mathf.Clamp(
                pixels / Mathf.Max(0.01f, canvas.scaleFactor) + reticlePadding,
                minReticleSize, Mathf.Max(minReticleSize, maxReticleSize));
            reticle.gameObject.SetActive(true);
        }

        public void HideReticle()
        {
            if (reticle != null) reticle.gameObject.SetActive(false);
        }

        private void Layout()
        {
            if (!respectSafeArea || safe == null) return;
            Rect screen = Screen.safeArea;
            if (Screen.width <= 0 || Screen.height <= 0 || screen.width <= 0 || screen.height <= 0) return;
            if (previousSafe == screen && lastWidth == Screen.width && lastHeight == Screen.height) return;
            previousSafe = screen;
            lastWidth = Screen.width;
            lastHeight = Screen.height;
            var size = new Vector2(lastWidth, lastHeight);
            safe.anchorMin = screen.min / size;
            safe.anchorMax = screen.max / size;
            safe.offsetMin = safe.offsetMax = Vector2.zero;
        }

        public void Refresh(string headline, string message, float factor)
        {
            if (!IsConfigured) return;
            Layout();
            if (title.text != headline) title.text = headline;
            if (detail.text != message) detail.text = message;
            sampleTime += Time.unscaledDeltaTime;
            frames++;
            if (sampleTime >= fpsInterval)
            {
                fps.text = Mathf.RoundToInt(frames / sampleTime) + " FPS";
                frames = 0;
                sampleTime = 0f;
            }
            int tenths = Mathf.RoundToInt(factor * 10);
            if (tenths == lastTenths) return;
            lastTenths = tenths;
            magnification.text = (tenths / 10) + "." + (tenths % 10) + "×";
        }

        private void OnDestroy() => Unbind();
    }
}
