using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Team2.Birding.Editor
{
    /// <summary>Read-only asset inspection and a reversible standalone preview smoke check.</summary>
    [InitializeOnLoad]
    public static class B04IntegrationChecks
    {
        private const string Menu = "Tools/TEAM2/B04 整合檢查/";
        private const string Formal = "Assets/vision/B04.unity";
        private const string Device = "Assets/BirdWatchingV1/B04_BirdWatching_V1.unity";
        private const string Preview = "Assets/BirdWatchingV1/B04_BirdWatching_Preview.unity";
        private const string Hud = "Assets/BirdWatchingV1/BirdWatchingHud.prefab";
        private const string Session = "Team2.B04IntegrationChecks.";
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static double nextStep;
        private static double startTime;
        private static double nextRepaint;
        private static bool requestPending;
        private static bool requestFailureReported;
        private static int step;
        private static BirdWatchingV1 watcher;
        private static UnityEngine.Object pinnedBody;
        private static Report smoke;
        private static WatchingHabitat formalHabitat;
        private static PortalBirdsMissionController formalMission;
        private static readonly List<GameObject> syntheticImages = new List<GameObject>();
        private static readonly List<Transform> heldRoots = new List<Transform>();
        private static readonly List<Vector3> heldPositions = new List<Vector3>();
        private static readonly List<Quaternion> heldRotations = new List<Quaternion>();
        private static Transform reacquiredHome;
        private static Transform reacquiredRoot;
        private static Vector3 reacquiredFrom, reacquiredTarget;
        private static ARTrackedImage reacquiredImage;
        private static bool FormalSmoke => SessionState.GetString(Session + "mode", "preview") == "formal";
        private static string SmokeReportName => FormalSmoke ? "B04FormalSyntheticSmoke.json" : "B04PreviewSmoke.json";

        [Serializable] private sealed class Entry
        {
            public string check;
            public bool passed;
            public string detail;
        }

        [Serializable] private sealed class Report
        {
            public string kind;
            public string utc;
            public bool passed;
            public string screenshot;
            public List<Entry> checks = new List<Entry>();
        }

        [Serializable] private sealed class Setup
        {
            public SceneRecord[] scenes;
        }

        [Serializable] private sealed class SceneRecord
        {
            public string path;
            public bool loaded;
            public bool active;
        }

        static B04IntegrationChecks()
        {
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.update += Tick;
            Application.logMessageReceived += OnLog;
            if (SessionState.GetBool(Session + "running", false))
            {
                smoke = ReadReport();
                startTime = EditorApplication.timeSinceStartup;
                step = 0;
                nextStep = startTime + 2;
            }
        }

        [MenuItem(Menu + "唯讀驗證場景與 UI Prefab", false, 1)]
        public static void ValidateAssets()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("請停止 Play Mode 後再執行唯讀資源驗證。");
                return;
            }
            var report = NewReport("asset-validation");
            foreach (string path in new[] { Formal, Device, Preview })
            {
                Scene scene = default;
                try
                {
                    if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
                    {
                        Add(report, path, false, "找不到場景。");
                        continue;
                    }
                    scene = EditorSceneManager.OpenPreviewScene(path);
                    var habitats = Components<WatchingHabitat>(scene);
                    var watchers = Components<BirdWatchingV1>(scene);
                    Add(report, path + "/habitat", habitats.Count == 1, "WatchingHabitat=" + habitats.Count);
                    Add(report, path + "/observer", watchers.Count == 1, "BirdWatchingV1=" + watchers.Count);
                    Add(report, path + "/missing-scripts", MissingScripts(scene) == 0, "遺失腳本=" + MissingScripts(scene));
                    foreach (var habitat in habitats)
                    {
                        var state = new SerializedObject(habitat);
                        bool formal = path == Formal;
                        CheckBool(report, state, "requireFreeMode", formal, path);
                        CheckReference(report, state, path == Preview ? "portalStage" : "portalStagePrefab", path);
                        foreach (string field in new[] { "redFlockPrefab", "yellowFlockPrefab", "blueFlockPrefab" })
                            CheckReference(report, state, field, path);
                        if (path != Preview)
                        {
                            CheckReference(report, state, "imageManager", path);
                            CheckReference(report, state, "anchorManager", path);
                        }
                    }
                    foreach (var observer in watchers)
                    {
                        var state = new SerializedObject(observer);
                        CheckReference(report, state, "hudPrefab", path);
                        float min = Float(state, "minZoom"), max = Float(state, "maxZoom"), initial = Float(state, "initialZoom");
                        Add(report, path + "/zoom-range", min >= 1f && max >= min && initial >= min && initial <= max,
                            "min=" + min + ", initial=" + initial + ", max=" + max);
                    }
                    if (path == Formal)
                    {
                        var legacy = Components<JourneyARSpawner>(scene);
                        Add(report, path + "/preserved-spawner", legacy.Count == 1 && !legacy[0].enabled,
                            "原 JourneyARSpawner 保留且停用；數量=" + legacy.Count);
                        Add(report, path + "/preserved-mission", Components<PortalBirdsMissionController>(scene).Count == 1,
                            "保留正式任務與選單路由控制器。");
                    }
                }
                catch (Exception error) { Add(report, path, false, error.ToString()); }
                finally { if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene); }
            }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Hud);
            Add(report, Hud, prefab != null, "Prefab 存在。");
            if (prefab != null)
            {
                var hud = prefab.GetComponent<WatchHud>();
                Add(report, Hud + "/view", hud != null && hud.IsConfigured, "WatchHud 必要 UI 引用完整。");
                Add(report, Hud + "/missing-scripts", MissingScripts(prefab) == 0, "遺失腳本=" + MissingScripts(prefab));
                if (hud != null)
                {
                    var state = new SerializedObject(hud);
                    foreach (string field in new[] { "canvas", "safe", "reticle", "capture", "rail", "toggle", "release", "action", "title", "detail", "fps", "magnification", "slider", "fallbackEventSystem" })
                        CheckReference(report, state, field, Hud);
                }
            }
            WriteReport(report, "B04IntegrationChecks.json");
        }

        [MenuItem(Menu + "可回復的獨立預覽 Smoke Test", false, 2)]
        public static void RunPreviewSmoke() => StartSmoke("preview");

        [MenuItem(Menu + "可回復的正式 B04 Synthetic Smoke Test", false, 3)]
        public static void RunFormalSmoke() => StartSmoke("formal");

        private static void StartSmoke(string mode)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                SessionState.GetBool(Session + "running", false))
            {
                Debug.LogWarning("請等待編譯或目前測試完成後再執行。");
                return;
            }
            var current = EditorSceneManager.GetSceneManagerSetup();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isDirty || string.IsNullOrEmpty(scene.path))
                {
                    Debug.LogWarning("Smoke Test 不會儲存或覆寫場景。請先自行儲存目前未儲存／已修改的場景，再重試。");
                    return;
                }
            }
            string target = mode == "formal" ? Formal : Preview;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(target) == null)
            {
                Debug.LogError("找不到檢查場景：" + target);
                return;
            }
            var saved = new Setup { scenes = new SceneRecord[current.Length] };
            for (int i = 0; i < current.Length; i++)
                saved.scenes[i] = new SceneRecord { path = current[i].path, loaded = current[i].isLoaded, active = current[i].isActive };
            SessionState.SetString(Session + "setup", JsonUtility.ToJson(saved));
            SessionState.SetBool(Session + "running", true);
            SessionState.SetBool(Session + "finishing", false);
            SessionState.SetString(Session + "mode", mode);
            SessionState.SetBool(Session + "progress-existed", PlayerPrefs.HasKey(BirdJourneySession.ProgressKey));
            SessionState.SetInt(Session + "progress-value", PlayerPrefs.GetInt(BirdJourneySession.ProgressKey, 0));
            smoke = NewReport(mode == "formal" ? "formal-synthetic-smoke-no-device" : "preview-smoke");
            PersistSmoke();
            try
            {
                EditorSceneManager.OpenScene(target, OpenSceneMode.Single);
                step = 0;
                watcher = null;
                startTime = EditorApplication.timeSinceStartup;
                nextStep = startTime + 2;
                EditorApplication.isPlaying = true;
            }
            catch (Exception error)
            {
                Add(smoke, "start", false, error.ToString());
                FinishSmoke();
            }
        }

        private static void OnPlayMode(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Session + "running", false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                smoke = ReadReport();
                startTime = EditorApplication.timeSinceStartup;
                nextStep = startTime + 2;
                step = 0;
            }
            if (state != PlayModeStateChange.EnteredEditMode) return;
            smoke = ReadReport();
            try
            {
                if (!SessionState.GetBool(Session + "finishing", false))
                {
                    Add(smoke, "completed", false, "測試結束前已離開 Play Mode。");
                    CheckProgressUnchanged();
                    WriteReport(smoke, SmokeReportName);
                }
            }
            finally { RestoreSetup(); }
        }

        private static void Tick()
        {
            ConsumeFixedRequest();
            if (!SessionState.GetBool(Session + "running", false) || SessionState.GetBool(Session + "finishing", false)) return;
            double now = EditorApplication.timeSinceStartup;
            if (!EditorApplication.isPlaying)
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && now - startTime > 30)
                {
                    Add(smoke, "enter-play-mode", false, "30 秒內未進入 Play Mode。");
                    FinishSmoke();
                }
                return;
            }
            if (now >= nextRepaint)
            {
                // Repaint an existing Game View without creating, focusing or changing it.
                foreach (var window in Resources.FindObjectsOfTypeAll<EditorWindow>())
                    if (window.GetType().Name == "GameView") window.Repaint();
                nextRepaint = now + 1d / 30d;
            }
            if (now < nextStep) return;
            try
            {
                if (FormalSmoke)
                {
                    TickFormal(now);
                    return;
                }
                if (step == 0)
                {
                    watcher = UnityEngine.Object.FindFirstObjectByType<BirdWatchingV1>();
                    if (watcher == null || ReadField(watcher, "hud") == null || CountFlocks(watcher) != 3)
                    {
                        if (now - startTime < 20) { nextStep = now + .2; return; }
                        throw new InvalidOperationException("20 秒內未完成三鳥群與 HUD 初始化。");
                    }
                    Add(smoke, "three-flocks", CountFlocks(watcher) == 3, "三種鳥各一個鳥群。");
                    Add(smoke, "one-stage", UnityEngine.Object.FindObjectsByType<PortalStage>(FindObjectsSortMode.None).Length == 1, "場景僅一個舞台。");
                    Add(smoke, "one-event-system", UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length == 1, "場景僅一個啟用中的 EventSystem。");
                    var huds = UnityEngine.Object.FindObjectsByType<WatchHud>(FindObjectsSortMode.None);
                    Add(smoke, "one-hud", huds.Length == 1 && huds[0].IsConfigured, "唯一 HUD 引用完整。");
                    Invoke(watcher, "ToggleWatching");
                    Add(smoke, "enter-watching", (bool)ReadField(watcher, "watching"), "可進入賞鳥。");
                    float min = (float)ReadField(watcher, "minZoom"), max = (float)ReadField(watcher, "maxZoom");
                    Invoke(watcher, "OnSlider", max + 5f);
                    Add(smoke, "max-clamp", Mathf.Approximately((float)ReadField(watcher, "goal"), max), "超出上限被限制至 " + max);
                    Invoke(watcher, "OnSlider", min - 5f);
                    Add(smoke, "min-clamp", Mathf.Approximately((float)ReadField(watcher, "goal"), min), "低於下限被限制至 " + min);
                    step = 1;
                    nextStep = now + .7;
                    PersistSmoke();
                    return;
                }
                if (step == 1)
                {
                    var candidates = ReadField(watcher, "birds") as IDictionary;
                    object visible = null;
                    foreach (DictionaryEntry entry in candidates)
                        if ((bool)ReadField(entry.Value, "selectable")) { visible = entry.Value; break; }
                    if (visible == null)
                    {
                        if (now - startTime < 25) { nextStep = now + .2; return; }
                        throw new InvalidOperationException("預覽相機內沒有可點選的鳥；需人工檢查預覽視角。");
                    }
                    Invoke(watcher, "Pick", (Vector2)ReadField(visible, "display"));
                    object chosen = ReadField(watcher, "selected");
                    pinnedBody = chosen == null ? null : ReadField(chosen, "body") as UnityEngine.Object;
                    Add(smoke, "pick-single-bird", pinnedBody != null, "以已顯示的鳥隻位置點選單一個體。");
                    step = 2;
                    nextStep = now + .6;
                    PersistSmoke();
                    return;
                }
                if (step == 2)
                {
                    object chosen = ReadField(watcher, "selected");
                    var current = chosen == null ? null : ReadField(chosen, "body") as UnityEngine.Object;
                    Add(smoke, "keep-lock", current != null && current == pinnedBody, "持續追蹤同一隻鳥至少 0.6 秒。");
                    object pass = ReadField(watcher, "pass");
                    Add(smoke, "digital-zoom-pass", !(bool)ReadField(watcher, "zoomUnavailable") &&
                        (float)ReadField(watcher, "factor") > 1.001f && (int)ReadField(pass, "RecordedFrame") >= 0,
                        "放大時數位變焦 Render Graph pass 已實際記錄；需 Game View 持續繪製。");
                    var hud = ReadField(watcher, "hud") as WatchHud;
                    var reticle = ReadField(hud, "reticle") as RectTransform;
                    Add(smoke, "tracking-reticle", reticle != null && reticle.gameObject.activeInHierarchy, "鎖定時追蹤框顯示。");
                    string projectRoot = Directory.GetParent(Application.dataPath).FullName;
                    Directory.CreateDirectory(Path.Combine(projectRoot, "Logs"));
                    smoke.screenshot = Path.Combine(projectRoot, "Logs", "B04PreviewSmoke.png");
                    ScreenCapture.CaptureScreenshot(smoke.screenshot);
                    // Screenshot capture completes at the end of a rendered frame.
                    // Keep the locked/zoomed view alive before resetting and stopping.
                    step = 3;
                    nextStep = now + .4;
                    PersistSmoke();
                    return;
                }
                if (step == 3)
                {
                    Invoke(watcher, "Unpin");
                    Add(smoke, "unpin", ReadField(watcher, "selected") == null &&
                        Mathf.Approximately((float)ReadField(watcher, "goal"), (float)ReadField(watcher, "minZoom")), "解除鎖定回到設定最小倍率。");
                    Invoke(watcher, "Exit");
                    object view = ReadField(watcher, "view");
                    float zoom = (float)view.GetType().GetProperty("Zoom", Members).GetValue(view);
                    Add(smoke, "exit-wide", !(bool)ReadField(watcher, "watching") && Mathf.Approximately(zoom, 1f) &&
                        Mathf.Approximately((float)ReadField(watcher, "factor"), 1f), "結束賞鳥恢復完整 1 倍畫面。");
                    FinishSmoke();
                }
            }
            catch (Exception error)
            {
                Add(smoke, "runtime", false, error.ToString());
                FinishSmoke();
            }
        }

        private static void TickFormal(double now)
        {
            if (step == 0)
            {
                watcher = UnityEngine.Object.FindFirstObjectByType<BirdWatchingV1>();
                formalMission = UnityEngine.Object.FindFirstObjectByType<PortalBirdsMissionController>();
                formalHabitat = UnityEngine.Object.FindFirstObjectByType<WatchingHabitat>();
                if (watcher == null || formalMission == null || formalHabitat == null)
                    throw new InvalidOperationException("正式 B04 缺少必要控制器。");
                Add(smoke, "direct-entry-gated", !(bool)ReadProperty(formalHabitat, "HasAccess"),
                    "未經選單進入自由模式／尚未開始時不可生成；不假設裝置進度是否解鎖。");
                Add(smoke, "no-premature-hud", ReadField(watcher, "hud") == null, "尚未開始不生成賞鳥 HUD。");
                var legacy = UnityEngine.Object.FindObjectsByType<JourneyARSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                Add(smoke, "legacy-disabled-no-content", legacy.Length == 1 && !legacy[0].enabled && CountFlocks(watcher) == 0 &&
                    UnityEngine.Object.FindObjectsByType<PortalStage>(FindObjectsSortMode.None).Length == 0, "保留並停用原生成器，尚無鳥群或舞台。");
                // Synthetic session only: do not choose via a menu or alter saved completion.
                SetField(formalMission, "free", true);
                Invoke(formalMission, "BeginOrResume");
                step = 1;
                nextStep = now + .5;
            }
            else if (step == 1)
            {
                var hud = ReadField(watcher, "hud") as WatchHud;
                Add(smoke, "synthetic-free-access", (bool)ReadProperty(formalHabitat, "HasAccess") && hud != null && hud.Root.activeInHierarchy,
                    "僅於記憶體設定 mission.free=true 並開始互動後啟用 HUD；這不是解鎖機制或實機追蹤驗證。");
                if (hud == null) throw new InvalidOperationException("合成自由模式未建立 HUD。");
                Invoke(watcher, "ToggleWatching");
                Add(smoke, "formal-enter-watching", (bool)ReadField(watcher, "watching"), "正式 B04 可進入賞鳥。");
                Invoke(formalMission, "ShowInstructions");
                step = 2;
                nextStep = now + .4;
            }
            else if (step == 2)
            {
                var hud = ReadField(watcher, "hud") as WatchHud;
                Add(smoke, "modal-hides-observer", hud != null && !hud.Root.activeSelf && !(bool)ReadField(watcher, "watching") &&
                    Mathf.Approximately((float)ReadField(watcher, "factor"), 1f), "正式說明視窗開啟時退出裁切、隱藏 HUD，保留任務操作。");
                Invoke(formalMission, "BeginOrResume");
                step = 3;
                nextStep = now + .4;
            }
            else if (step == 3)
            {
                var hud = ReadField(watcher, "hud") as WatchHud;
                Add(smoke, "modal-resume", hud != null && hud.Root.activeInHierarchy && (bool)ReadProperty(formalHabitat, "HasAccess"), "關閉說明後可再次賞鳥。");
                var manager = ReadField(formalHabitat, "imageManager") as ARTrackedImageManager;
                if (manager == null) throw new InvalidOperationException("正式 B04 缺少 imageManager。");
                int actualImages = 0;
                foreach (var image in manager.trackables) actualImages++;
                Add(smoke, "synthetic-provider-empty", actualImages == 0, "Editor AR manager 沒有 provider trackables；以下直接注入合成有效 pose。");
                manager.enabled = false;
                SetField(formalHabitat, "useSpatialAnchor", false);
                syntheticImages.Clear();
                heldRoots.Clear(); heldPositions.Clear(); heldRotations.Clear();
                string[] names = { "Orange_Stage_Target", "Red_L_Target", "Yellow_I_Target", "Blue_T_Target" };
                Vector3[] poses = { new Vector3(0, 0, 1.2f), new Vector3(.6f, 0, 1.2f), new Vector3(-.6f, 0, 1.2f), new Vector3(0, 0, 1.8f) };
                for (int i = 0; i < names.Length; i++) Invoke(formalHabitat, "Observe", MakeSyntheticImage(i, names[i], poses[i]));
                step = 4;
                nextStep = now + .5;
            }
            else if (step == 4)
            {
                var cards = ReadField(formalHabitat, "cards") as IDictionary;
                Add(smoke, "synthetic-single-content", cards.Count == 4 && CountFlocks(watcher) == 3 &&
                    UnityEngine.Object.FindObjectsByType<PortalStage>(FindObjectsSortMode.None).Length == 1, "四份合成參照只生成三鳥群與一舞台。");
                foreach (DictionaryEntry item in cards)
                {
                    var root = ReadField(item.Value, "root") as Transform;
                    heldRoots.Add(root); heldPositions.Add(root.position); heldRotations.Add(root.rotation);
                }
                string redKey = SyntheticReference(1, "Red_L_Target").guid.ToString("N");
                object red = cards[redKey];
                reacquiredHome = ReadField(red, "home") as Transform;
                reacquiredRoot = ReadField(red, "root") as Transform;
                foreach (var image in syntheticImages) if (image != null) UnityEngine.Object.Destroy(image);
                syntheticImages.Clear();
                step = 5;
                nextStep = now + 2.2;
            }
            else if (step == 5)
            {
                bool held = heldRoots.Count == 4;
                for (int i = 0; i < heldRoots.Count; i++)
                    held &= heldRoots[i] != null && heldRoots[i].gameObject.activeInHierarchy &&
                        Vector3.Distance(heldRoots[i].position, heldPositions[i]) < .0001f &&
                        Quaternion.Angle(heldRoots[i].rotation, heldRotations[i]) < .01f;
                Add(smoke, "synthetic-trackable-removal-hold", held, "銷毀四個假 trackable 後等候 2.2 秒，內容保持顯示且最後 pose 不變；不代表 ARCore 實際失追測試。");
                reacquiredFrom = reacquiredRoot.position;
                reacquiredTarget = reacquiredFrom + new Vector3(.2f, .03f, .07f);
                reacquiredImage = MakeSyntheticImage(1, "Red_L_Target", reacquiredTarget);
                Invoke(formalHabitat, "Observe", reacquiredImage);
                step = 6;
                nextStep = now + .4;
            }
            else if (step == 6)
            {
                Invoke(formalHabitat, "Observe", reacquiredImage);
                var cards = ReadField(formalHabitat, "cards") as IDictionary;
                object red = cards[SyntheticReference(1, "Red_L_Target").guid.ToString("N")];
                Add(smoke, "synthetic-reacquire-no-duplicate", ReadField(red, "home") as Transform == reacquiredHome &&
                    ReadField(red, "root") as Transform == reacquiredRoot && cards.Count == 4 && CountFlocks(watcher) == 3 &&
                    UnityEngine.Object.FindObjectsByType<PortalStage>(FindObjectsSortMode.None).Length == 1, "同參照 GUID 的新假 trackable 沿用同一 home，沒有重複鳥群或舞台。");
                Add(smoke, "synthetic-reacquire-follows", Vector3.Distance(reacquiredRoot.position, reacquiredFrom) > .00001f &&
                    Vector3.Distance(reacquiredRoot.position, reacquiredTarget) < Vector3.Distance(reacquiredFrom, reacquiredTarget), "重新注入同卡有效 pose 後向新位置跟隨。");
                Invoke(watcher, "Exit");
                Add(smoke, "formal-exit-wide", !(bool)ReadField(watcher, "watching") && Mathf.Approximately((float)ReadField(watcher, "factor"), 1f), "正式 B04 結束賞鳥回到完整 1 倍。");
                FinishSmoke();
                return;
            }
            PersistSmoke();
        }

        private static XRReferenceImage SyntheticReference(int index, string name) => new XRReferenceImage(
            new SerializableGuid((ulong)(100 + index), 424242UL), default, new Vector2(.1f, .1f), name, null);

        private static ARTrackedImage MakeSyntheticImage(int index, string name, Vector3 position)
        {
            var root = new GameObject("B04 Synthetic Only " + name);
            root.SetActive(false);
            root.transform.SetPositionAndRotation(position, Quaternion.identity);
            var image = root.AddComponent<ARTrackedImage>();
            typeof(ARTrackedImage).GetProperty("referenceImage", Members).SetValue(image, SyntheticReference(index, name));
            syntheticImages.Add(root);
            return image;
        }

        private static void CheckProgressUnchanged()
        {
            if (!FormalSmoke || smoke.checks.Exists(entry => entry.check == "saved-progress-unchanged")) return;
            Add(smoke, "saved-progress-unchanged", PlayerPrefs.HasKey(BirdJourneySession.ProgressKey) ==
                SessionState.GetBool(Session + "progress-existed", false) && PlayerPrefs.GetInt(BirdJourneySession.ProgressKey, 0) ==
                SessionState.GetInt(Session + "progress-value", 0), "原進度 key 存在狀態與數值均未變更；測試不寫入或修復 PlayerPrefs。");
        }

        private static void ConsumeFixedRequest()
        {
            if (requestPending || EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(Session + "running", false)) return;
            string path = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Temp", "B04Integration.request");
            if (!File.Exists(path))
            {
                requestFailureReported = false;
                return;
            }
            try
            {
                string request = File.ReadAllText(path).Trim();
                // Consume before dispatch: only these three fixed checks are supported.
                File.Delete(path);
                requestFailureReported = false;
                if (request != "assets" && request != "preview" && request != "formal")
                {
                    Debug.LogWarning("忽略未知的 B04 檢查要求；僅接受 assets、preview 或 formal。");
                    return;
                }
                requestPending = true;
                EditorApplication.delayCall += () =>
                {
                    requestPending = false;
                    if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
                        EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(Session + "running", false))
                    {
                        Debug.LogWarning("B04 檢查要求已消耗，但 Editor 狀態已變更；請於閒置時重送要求。");
                        return;
                    }
                    if (request == "assets") ValidateAssets();
                    else if (request == "formal") RunFormalSmoke();
                    else RunPreviewSmoke();
                };
            }
            catch (Exception error)
            {
                if (requestFailureReported) return;
                requestFailureReported = true;
                Debug.LogError("無法消耗 B04 固定檢查要求：" + error);
            }
        }

        private static void FinishSmoke()
        {
            if (smoke == null) smoke = ReadReport();
            SessionState.SetBool(Session + "finishing", true);
            try
            {
                CheckProgressUnchanged();
                PersistSmoke();
                WriteReport(smoke, SmokeReportName);
            }
            catch (Exception error) { Debug.LogError("Smoke Test 報告無法寫入：" + error); }
            finally
            {
                foreach (var image in syntheticImages) if (image != null) UnityEngine.Object.Destroy(image);
                syntheticImages.Clear();
                if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
                else RestoreSetup();
            }
        }

        private static void RestoreSetup()
        {
            try
            {
                var saved = JsonUtility.FromJson<Setup>(SessionState.GetString(Session + "setup", ""));
                if (saved != null && saved.scenes != null)
                {
                    var restore = new SceneSetup[saved.scenes.Length];
                    for (int i = 0; i < restore.Length; i++)
                        restore[i] = new SceneSetup { path = saved.scenes[i].path, isLoaded = saved.scenes[i].loaded, isActive = saved.scenes[i].active };
                    EditorSceneManager.RestoreSceneManagerSetup(restore);
                }
            }
            catch (Exception error) { Debug.LogError("預覽已停止，但恢復場景配置失敗：" + error); }
            finally
            {
                SessionState.SetBool(Session + "running", false);
                SessionState.SetBool(Session + "finishing", false);
                SessionState.EraseString(Session + "setup");
            }
        }

        private static void OnLog(string message, string trace, LogType type)
        {
            if (!SessionState.GetBool(Session + "running", false) || SessionState.GetBool(Session + "finishing", false) ||
                (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)) return;
            if (smoke == null) smoke = ReadReport();
            Add(smoke, "console-" + type, false, message + "\n" + trace);
            PersistSmoke();
        }

        private static int CountFlocks(BirdWatchingV1 observer)
        {
            var habitat = observer.GetComponent<WatchingHabitat>();
            return ((IDictionary)ReadField(habitat, "Flocks")).Count;
        }

        private static List<T> Components<T>(Scene scene) where T : Component
        {
            var result = new List<T>();
            foreach (var root in scene.GetRootGameObjects()) result.AddRange(root.GetComponentsInChildren<T>(true));
            return result;
        }

        private static int MissingScripts(Scene scene)
        {
            int count = 0;
            foreach (var root in scene.GetRootGameObjects()) count += MissingScripts(root);
            return count;
        }

        private static int MissingScripts(GameObject root)
        {
            int count = 0;
            foreach (var item in root.GetComponentsInChildren<Transform>(true))
                count += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(item.gameObject);
            return count;
        }

        private static void CheckReference(Report report, SerializedObject state, string field, string path)
        {
            var value = state.FindProperty(field);
            Add(report, path + "/" + field, value != null && value.objectReferenceValue != null, "必要序列化引用。");
        }

        private static void CheckBool(Report report, SerializedObject state, string field, bool expected, string path)
        {
            var value = state.FindProperty(field);
            Add(report, path + "/" + field, value != null && value.boolValue == expected, "預期=" + expected);
        }

        private static float Float(SerializedObject state, string field) => state.FindProperty(field)?.floatValue ?? float.NaN;
        private static object ReadField(object value, string field) => value.GetType().GetField(field, Members).GetValue(value);
        private static object ReadProperty(object value, string property) => value.GetType().GetProperty(property, Members).GetValue(value);
        private static void SetField(object value, string field, object data) => value.GetType().GetField(field, Members).SetValue(value, data);
        private static void Invoke(object value, string method, params object[] args) => value.GetType().GetMethod(method, Members).Invoke(value, args);
        private static Report NewReport(string kind) => new Report { kind = kind, utc = DateTime.UtcNow.ToString("o") };
        private static void Add(Report report, string check, bool passed, string detail) => report.checks.Add(new Entry { check = check, passed = passed, detail = detail });
        private static void PersistSmoke() => SessionState.SetString(Session + "report", JsonUtility.ToJson(smoke));
        private static Report ReadReport() => JsonUtility.FromJson<Report>(SessionState.GetString(Session + "report", "")) ?? NewReport("preview-smoke");

        private static void WriteReport(Report report, string name)
        {
            report.passed = report.checks.Count > 0 && report.checks.TrueForAll(entry => entry.passed);
            string root = Directory.GetParent(Application.dataPath).FullName;
            string directory = Path.Combine(root, "Logs");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, name);
            File.WriteAllText(path, JsonUtility.ToJson(report, true));
            string summary = "B04 " + report.kind + ": " + (report.passed ? "PASS" : "FAIL") + "，" + report.checks.Count + " 項檢查。報告：" + path;
            if (report.passed) Debug.Log(summary); else Debug.LogError(summary);
        }
    }
}
