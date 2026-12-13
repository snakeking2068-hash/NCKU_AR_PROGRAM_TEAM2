using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Object = UnityEngine.Object;

public static class PortalBirdsBuilder
{
    private const string FlockFolder = "Assets/Resources/鳥類/鳥群";
    private const string StageFolder = "Assets/Resources/地形與傳送門";
    public const string Preview = "Assets/vision/PortalBirdsTest.unity";
    public const string AR = "Assets/vision/AR_Integrated.unity";

    [MenuItem("Tools/TEAM2/鳥類整合/打包整合版 APK")]
    public static void BuildApk()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(AR) == null) throw new Exception("請先重建整合場景。");
        if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            throw new Exception("請在 Unity Hub 安裝此版本的 Android Build Support。");
        System.IO.Directory.CreateDirectory("Builds");
        EditorUserBuildSettings.buildAppBundle = false;
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { AR },
            locationPathName = "Builds/NCKU_AR_PortalBirds.apk", target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android });
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            throw new Exception("整合版 APK 打包失敗，請查看 Console。");
        EditorUtility.RevealInFinder("Builds/NCKU_AR_PortalBirds.apk");
    }

    [MenuItem("Tools/TEAM2/鳥類整合/重建整合場景")]
    public static void BuildFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Preview) != null &&
            !EditorUtility.DisplayDialog("重建鳥類整合", "會覆寫 Assets/vision 內的整合場景與 Resources 內的整合 Prefab。", "重建", "取消")) return;
        Build();
    }

    public static void Build()
    {
        if (!AssetDatabase.IsValidFolder(FlockFolder)) AssetDatabase.CreateFolder("Assets/Resources/鳥類", "鳥群");
        if (!AssetDatabase.IsValidFolder(StageFolder)) AssetDatabase.CreateFolder("Assets/Resources", "地形與傳送門");
        Shader mesh = Shader.Find("Portal/MeshInside");
        if (mesh == null) throw new Exception("Missing Portal/MeshInside shader");
        var source = EditorSceneManager.OpenScene("Assets/vision/test01.unity", OpenSceneMode.Single);
        var red = CreateGroup(source, "Red_FairyPitta", new[] { typeof(八色鳥_路徑) }, new[] { 0.1f });
        var yellow = CreateGroup(source, "Yellow_Wetland", new[] { typeof(黑面琵鷺_路線), typeof(蒼鷺_路徑) }, new[] { 0.04f, 0.08f });
        // Clone source assets; the classmate's rebuild menu still targets only their originals.
        Copy(PortalSceneBuilder.ScenePath, Preview);
        var preview = EditorSceneManager.OpenScene(Preview, OpenSceneMode.Single);
        foreach (VirtualCard card in Object.FindObjectsByType<VirtualCard>(FindObjectsSortMode.None))
        {
            var so = new SerializedObject(card);
            if (card.name.Contains("Red")) so.FindProperty("flockPrefab").objectReferenceValue = red;
            if (card.name.Contains("Yellow")) so.FindProperty("flockPrefab").objectReferenceValue = yellow;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        var stage = Object.FindFirstObjectByType<PortalStage>();
        SetMeshShader(stage, mesh);
        EditorSceneManager.SaveScene(preview);

        // Preserve the existing four-image library, and create our own stage prefab.
        var stageRoot = new GameObject("PortalStage_Birds");
        PortalSceneBuilder.BuildPortal(stageRoot.transform, PortalSceneBuilder.EnsurePortalMaterials());
        SetMeshShader(stageRoot.GetComponent<PortalStage>(), mesh);
        var stagePrefab = PrefabUtility.SaveAsPrefabAsset(stageRoot, StageFolder + "/PortalStage_Birds.prefab");
        Object.DestroyImmediate(stageRoot);
        Copy("Assets/vision/A01.unity", AR);
        var arScene = EditorSceneManager.OpenScene(AR, OpenSceneMode.Single);
        var old = Object.FindFirstObjectByType<ImageCubeSpawner>();
        if (old == null) throw new Exception("A01 must contain ImageCubeSpawner");
        var oldSo = new SerializedObject(old);
        var manager = (ARTrackedImageManager)oldSo.FindProperty("imageManager").objectReferenceValue;
        var spawner = old.gameObject.AddComponent<PortalARSpawner>();
        var spawnSo = new SerializedObject(spawner);
        spawnSo.FindProperty("imageManager").objectReferenceValue = manager;
        spawnSo.FindProperty("redFlockPrefab").objectReferenceValue = red;
        spawnSo.FindProperty("yellowFlockPrefab").objectReferenceValue = yellow;
        spawnSo.FindProperty("portalStagePrefab").objectReferenceValue = stagePrefab;
        spawnSo.FindProperty("surfaceOffset").floatValue = oldSo.FindProperty("surfaceOffset").floatValue;
        spawnSo.ApplyModifiedPropertiesWithoutUndo();
        Object.DestroyImmediate(old);
        var library = AssetDatabase.LoadAssetAtPath<XRReferenceImageLibrary>("Assets/vision/Portal/ImageTargets_Portal.asset");
        if (library == null || library.count != 4) throw new Exception("Expected four-image portal library");
        var managerSo = new SerializedObject(manager);
        managerSo.FindProperty("m_SerializedLibrary").objectReferenceValue = library;
        managerSo.FindProperty("m_MaxNumberOfMovingImages").intValue = 4;
        managerSo.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.SaveScene(arScene);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(AR, true) };
        AssetDatabase.SaveAssets();
        EditorSceneManager.OpenScene(Preview, OpenSceneMode.Single);
        Debug.Log("[PortalBirds] Generated preview + AR scene, preserving native bird controllers and source scenes.");
    }

    private static GameObject CreateGroup(Scene source, string name, Type[] types, float[] scales)
    {
        var group = new GameObject(name);
        group.AddComponent<PortalFlockAdapter>();
        for (int i = 0; i < types.Length; i++)
        {
            var candidates = source.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren(types[i], true)).Cast<MonoBehaviour>().ToArray();
            if (candidates.Length == 0) throw new Exception("Missing source controller: " + types[i].Name);
            var original = candidates.FirstOrDefault(x => x.name == "GameObject (2)") ?? candidates[0];
            var habitat = new GameObject(types[i].Name);
            habitat.transform.SetParent(group.transform, false);
            habitat.transform.localScale = Vector3.one * scales[i];
            var copied = habitat.AddComponent(types[i]);
            EditorUtility.CopySerialized(original, copied);
            // Heron/spoonbill MatchSpan measures world-space renderer bounds.
            // Scale its target as well as the habitat, otherwise it undoes the
            // tabletop normalization and creates half-metre birds.
            var so = new SerializedObject(copied);
            var span = so.FindProperty("目標模型翼展");
            if (span != null) { span.floatValue *= scales[i]; so.ApplyModifiedPropertiesWithoutUndo(); }
        }
        var prefab = PrefabUtility.SaveAsPrefabAsset(group, FlockFolder + "/" + name + ".prefab");
        Object.DestroyImmediate(group);
        return prefab;
    }

    private static void SetMeshShader(PortalStage stage, Shader shader)
    {
        var so = new SerializedObject(stage);
        so.FindProperty("insideMeshShader").objectReferenceValue = shader;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void Copy(string from, string to)
    {
        if (AssetDatabase.LoadAssetAtPath<Object>(to) != null) AssetDatabase.DeleteAsset(to);
        if (!AssetDatabase.CopyAsset(from, to)) throw new Exception("Cannot copy " + from);
    }

    // Batch validation enters actual Play Mode and drives both cards through
    // the public portal states. No Android camera is required for this check.
    public static void Validate()
    {
        try
        {
            Build();
            SessionState.SetBool("PortalBirds.Legacy", false);
            foreach (string path in AssetDatabase.FindAssets("t:Shader", new[] { "Assets/vision/Portal/Shaders" }).Select(AssetDatabase.GUIDToAssetPath))
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                if (ShaderUtil.ShaderHasError(shader)) throw new Exception("Shader error: " + path);
            }
            SessionState.SetBool("PortalBirds.Validate", true);
            EditorApplication.isPlaying = true;
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    public static void ValidateLegacy()
    {
        EditorSceneManager.OpenScene(PortalSceneBuilder.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool("PortalBirds.Legacy", true);
        SessionState.SetBool("PortalBirds.Validate", true);
        EditorApplication.isPlaying = true;
    }

    [InitializeOnLoadMethod]
    private static void WatchPlayMode()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool("PortalBirds.Validate", false)) return;
            SessionState.SetBool("PortalBirds.Validate", false);
            SmokeStart();
        };
    }

    private static double started, stepStarted;
    private static int step;
    private static PortalStage portal;
    private static Transform redCard, yellowCard, blueCard;
    private static PortalFlockAdapter[] groups;
    private static Vector3[] initial;
    private static bool runtimeError;
    private static bool sawInsideMaterial;
    private static bool legacyCheck;

    private static void SmokeStart()
    {
        started = EditorApplication.timeSinceStartup; stepStarted = started; step = 0; runtimeError = false; sawInsideMaterial = false;
        legacyCheck = SessionState.GetBool("PortalBirds.Legacy", false);
        Application.logMessageReceived += OnLog;
        EditorApplication.update += SmokeUpdate;
    }

    private static void OnLog(string message, string trace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) runtimeError = true;
    }

    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

    private static bool AllPhase(string phase) => groups.All(x => portal.TryGetPhase(x, out string current) && current == phase);

    private static void SmokeUpdate()
    {
        try
        {
            double now = EditorApplication.timeSinceStartup;
            Check(!runtimeError, "Runtime error during integration test; see earlier log.");
            Check(now - started < 140, "Timed out at smoke-test step " + step);
            if (now - stepStarted < 2) return;
            if (step == 0)
            {
                portal = Object.FindFirstObjectByType<PortalStage>();
                redCard = GameObject.Find("Card_Red_L").transform;
                yellowCard = GameObject.Find("Card_Yellow_I").transform;
                blueCard = GameObject.Find("Card_Blue_T").transform;
                groups = Object.FindObjectsByType<PortalFlockAdapter>(FindObjectsSortMode.None);
                Check(groups.Length == 2 && groups.All(x => x.Birds.Count > 0), "Expected two initialized bird groups");
                if (!legacyCheck)
                {
                    Check(Object.FindObjectsByType<八色鳥_路徑>(FindObjectsSortMode.None).Length == 1, "Missing pitta");
                    Check(Object.FindObjectsByType<蒼鷺_路徑>(FindObjectsSortMode.None).Length == 1, "Missing heron");
                    Check(Object.FindObjectsByType<黑面琵鷺_路線>(FindObjectsSortMode.None).Length == 1, "Missing spoonbill");
                }
                initial = groups.Select(x => x.Birds[0].position).ToArray();
                step++;
            }
            else if (step == 1)
            {
                Check(groups.Select((x,i) => Vector3.Distance(x.Birds[0].position, initial[i]) > 0.00001f).All(x=>x), "Native bird simulation did not advance");
                foreach (var animator in Object.FindObjectsByType<Animator>(FindObjectsSortMode.None))
                    Check(animator.runtimeAnimatorController != null, "Missing bird animation controller: " + animator.name);
                redCard.position = portal.transform.position + new Vector3(-0.08f,0,0);
                yellowCard.position = portal.transform.position + new Vector3(0.08f,0,0);
                blueCard.position = portal.transform.position + new Vector3(0,0,0.09f);
                step++;
            }
            else if (step == 2)
            {
                sawInsideMaterial |= groups.SelectMany(x=>x.Birds).SelectMany(x=>x.GetComponentsInChildren<Renderer>()).SelectMany(x=>x.sharedMaterials).Any(x=>x != null && x.shader.name == (legacyCheck ? "Portal/SpriteInside" : "Portal/MeshInside"));
                if (!AllPhase("OnStage")) return;
                Check(sawInsideMaterial, "3D birds never received inside stencil material");
                foreach (var animator in Object.FindObjectsByType<Animator>(FindObjectsSortMode.None))
                    Check(animator.GetCurrentAnimatorStateInfo(0).normalizedTime > 0, "Animation did not advance through transit: " + animator.name);
                Check(groups.All(x=>x.IsPortalControlled), "Portal did not retain group control");
                foreach (var bird in groups.SelectMany(x=>x.Birds))
                {
                    var renderers = bird.GetComponentsInChildren<Renderer>();
                    var bounds = renderers[0].bounds;
                    foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                    Check(Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z) < 0.08f, "Bird exceeds tabletop scale: " + bird.name + " " + bounds.size);
                }
                var sea = GameObject.Find("Sea").GetComponent<Renderer>();
                Check(sea.enabled && sea.transform.localPosition.y > 0, "Blue card did not raise sea");
                CapturePreview();
                redCard.position += Vector3.left * 0.5f;
                yellowCard.position += Vector3.right * 0.5f;
                step++;
            }
            else if (step == 3)
            {
                if (!AllPhase("OnCard")) return;
                Check(groups.All(x=>!x.IsPortalControlled), "Return did not release group control");
                foreach (var group in groups)
                {
                    foreach (var bird in group.Birds)
                    {
                        if (!legacyCheck) Check(Vector3.Distance(bird.localScale, group.GetBaseScale(bird)) < 0.001f, "Bird scale failed to restore");
                        foreach (var renderer in bird.GetComponentsInChildren<Renderer>())
                            Check(renderer.sharedMaterials.All(x=>x != null && x.shader.name != "Portal/MeshInside"), "Inside material failed to restore");
                    }
                }
                redCard.position = portal.transform.position + Vector3.left * 0.08f;
                yellowCard.position = portal.transform.position + Vector3.right * 0.08f;
                step++;
            }
            else if (step == 4)
            {
                if (!AllPhase("OnStage")) return;
                redCard.gameObject.SetActive(false);
                yellowCard.gameObject.SetActive(false);
                step++;
            }
            else if (step == 5)
            {
                if (!AllPhase("OnCard")) return;
                redCard.gameObject.SetActive(true); yellowCard.gameObject.SetActive(true);
                redCard.position += Vector3.left * 0.5f; yellowCard.position += Vector3.right * 0.5f;
                Debug.Log("[PortalBirds] PASS: " + (legacyCheck ? "legacy sprite regression" : "three native species") + ", motion, animation, dual-card round trip, inside stencil, blue tide, scale/material restore, loss/reacquisition.");
                EditorApplication.update -= SmokeUpdate;
                Application.logMessageReceived -= OnLog;
                EditorApplication.Exit(0);
                return;
            }
            stepStarted = now;
        }
        catch (Exception e)
        {
            EditorApplication.update -= SmokeUpdate;
            Debug.LogException(e);
            EditorApplication.Exit(1);
        }
    }

    private static void CapturePreview()
    {
        string directory = Environment.GetEnvironmentVariable("PORTAL_BIRDS_VALIDATION_OUTPUT");
        if (string.IsNullOrEmpty(directory)) return;
        var camera = Camera.main;
        var image = new RenderTexture(1280, 960, 24);
        var previous = RenderTexture.active;
        var oldPosition = camera.transform.position;
        var oldRotation = camera.transform.rotation;
        camera.transform.position = portal.transform.position + new Vector3(0,0.35f,-0.3f);
        camera.transform.LookAt(portal.transform.position + Vector3.up * 0.025f);
        var request = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = image };
        UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera, request);
        RenderTexture.active = image;
        var pixels = new Texture2D(1280,960,TextureFormat.RGB24,false);
        pixels.ReadPixels(new Rect(0,0,1280,960),0,0); pixels.Apply();
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory, legacyCheck ? "portal-legacy.png" : "portal-birds.png"), pixels.EncodeToPNG());
        RenderTexture.active = previous;
        camera.transform.SetPositionAndRotation(oldPosition, oldRotation);
        Object.Destroy(pixels); image.Release(); Object.Destroy(image);
    }
}
