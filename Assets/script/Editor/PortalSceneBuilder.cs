using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 選單：Tools → TEAM2 → 傳送門 → 虛擬卡測試。
/// 建立一張虛擬桌面和四張可拖曳的虛擬圖卡（紅、黃、藍、橘），橘卡是傳送門舞台。
/// 不需要手機或鏡頭，也不會修改原本的 A01 手機 AR 場景。
///
/// 這個檔案也是三個選單共用的「傳送門本體」：
/// EnsurePortalMaterials（材質）、BuildPortal（橘卡上的地形、傳送窗、PortalStage）、
/// 圖卡圖片 / 鳥群 Prefab 路徑、AddBlueRepulsor（藍卡驅離）。
/// 改這些地方，「打包手機 APK」（PortalARBuilder）和「Webcam 測試」（WebcamSceneBuilder）
/// 下次執行時就會跟著更新；只有 Build() 裡的虛擬桌面、鏡頭、卡片擺放是虛擬卡測試自己的。
///
/// 橘卡的樣子（跟同學卡片的風格一致：米色紙、黑墨版畫線條、一個主色）：
/// - 卡面上 = 一層一層撕紙疊出來的沙漠地形（每次隨機生成），中央凹下去是傳送窗
/// - 窗內 = 兩層圓形撕紙隧道，洞底是版畫地形圖（鳥群一進窗就先長出家鄉的地形）
/// - 鳥群從窗口飛出後，家鄉的地形從窗口往外擴散（紅 = 高山、黃 = 峽谷），藍卡靠近 = 漲潮
/// </summary>
public static class PortalSceneBuilder
{
    private const float WindowRadius = 0.016f;   // 中央傳送窗的半徑
    private const float TerrainSize = 0.32f;     // 地形紙的大小（撕紙小島直徑約 26cm，從卡片長到桌面上）
    private const float TerrainStep = 0.0025f;   // 每層紙的高度差
    private const int TerrainLayerCount = 22;    // 最高約 5.5cm
    private const float SeaSize = 0.48f;         // 海的大小（小島外圍還有一圈海）
    private const float AboveHeight = 0.075f;    // 鳥群在地形上方飛的高度（比地形最高處還高）
    private const float InsideBirdDepth = 0.028f;
    private const float InsideFloorDepth = 0.05f;
    private const string Root = "Assets/vision/Portal";
    private const string MaterialFolder = Root + "/Materials";
    internal const string ScenePath = "Assets/vision/PortalTest.unity";
    // ---------- 三個選單共用 ----------
    private const string ImageFolder = "Assets/vision/Reference_image/";
    internal const string RedImage = ImageFolder + "ChatGPT 圖像 2026年10月28日 下午03_14_02.png";
    internal const string YellowImage = ImageFolder + "ChatGPT 圖像 2026年10月28日 下午03_14_17.png";
    internal const string BlueImage = ImageFolder + "ChatGPT 圖像 2026年10月29日 上午11_58_01.png";
    internal const string OrangeImage = ImageFolder + "ChatGPT 圖像 2026年10月29日 上午11_58_41.png";
    internal const string RedFlockPrefab = "Assets/Resources/鳥類/鳥群/八色鳥群體.prefab";
    internal const string YellowFlockPrefab = "Assets/Resources/鳥類/鳥群/FlockEffect_Yellow.prefab";
    internal const float CardSize = 0.1f;     // 跟 ImageTargets 設定的 10cm 一樣

    private const float FloorSize = 0.3f;
    private const float LayerSize = 0.2f;

    /// <summary>傳送門用到的材質。AR 版的打包工具也會用到。</summary>
    internal sealed class PortalMaterials
    {
        public Material mask;
        public Material terrain;
        public Material sea;
        public Material bake;
        public Material floor;
        public Material bird;
        public Material[] layers;
    }

    /// <summary>窗內圓形撕紙隧道的設定：深度、開口直徑、紙色、墨色、等高線多寡、明暗。</summary>
    private static readonly (float depth, float opening, Color paper, Color ink, float lines, float shade)[] Layers =
    {
        (0.005f, 0.029f, new Color(1f, 0.45f, 0.1f), new Color(0.08f, 0.07f, 0.06f), 0.5f, 0.95f),     // 橘色紙
        (0.013f, 0.024f, new Color(0.25f, 0.24f, 0.22f), new Color(0.6f, 0.57f, 0.52f), 0.45f, 0.85f), // 炭灰紙
    };

    [MenuItem("Tools/TEAM2/傳送門/虛擬卡測試", priority = 1)]
    public static void Build()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
            !EditorUtility.DisplayDialog("傳送門測試",
                "已經有 PortalTest 場景了，要重新建立並覆蓋嗎？", "覆蓋", "取消"))
            return;

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        PortalMaterials portal = EnsurePortalMaterials();

        if (portal == null)
            return;

        // ---------- 桌面與卡片材質 ----------
        Material tableMat = MakeMaterial("Mat_Table", "Portal/Outside");
        tableMat.SetColor("_BaseColor", new Color(0.55f, 0.5f, 0.45f));
        Material orangeMat = MakeMaterial("Mat_Card_Orange", "Portal/Outside");
        orangeMat.SetTexture("_BaseMap", LoadTexture(OrangeImage));

        Material redMat = MakeCardMaterial("Mat_Card_Red", RedImage);
        Material yellowMat = MakeCardMaterial("Mat_Card_Yellow", YellowImage);
        Material blueMat = MakeCardMaterial("Mat_Card_Blue", BlueImage);
        AssetDatabase.SaveAssets();

        // ---------- 場景 ----------
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 鏡頭：從斜上方往下看桌面，像拿手機對著桌上的卡片。
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        camGo.transform.position = new Vector3(0f, 0.55f, -0.38f);
        camGo.transform.LookAt(new Vector3(0f, 0f, 0.02f));
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.12f, 0.12f, 0.14f);
        cam.fieldOfView = 50f;
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = 10f;
        camGo.AddComponent<VirtualCardDragger>();

        var lightGo = new GameObject("Directional Light");
        lightGo.AddComponent<Light>().type = LightType.Directional;
        lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

        // 虛擬桌面（真正的 AR 裡這是相機畫面）
        GameObject table = MakeQuad("Table", null, tableMat, false);
        table.transform.localScale = new Vector3(1.4f, 0.9f, 1f);

        GameObject red = MakeCard("Card_Red_L", redMat, new Vector3(-0.28f, 0.003f, 0.12f));
        GameObject yellow = MakeCard("Card_Yellow_I", yellowMat, new Vector3(-0.28f, 0.0035f, -0.1f));
        GameObject blue = MakeCard("Card_Blue_T", blueMat, new Vector3(0.3f, 0.004f, -0.08f));
        GameObject orange = MakeCard("Card_Orange_Stage", orangeMat, new Vector3(0.05f, 0.002f, 0.05f));

        SetFlock(red, RedFlockPrefab);
        SetFlock(yellow, YellowFlockPrefab);

        BuildPortal(orange.transform, portal);
        AddBlueRepulsor(new GameObject("Systems"), blue.transform);

        EditorSceneManager.SaveScene(scene, ScenePath);
        Selection.activeGameObject = orange;
        EditorUtility.DisplayDialog("傳送門測試",
            "已建立 " + ScenePath + "\n\n按 ▶ Play：\n" +
            "・紅卡拖到橘卡旁 → 鳥群鑽進中央窗口 → 高山從窗口往外擴散 → 鳥群飛出\n" +
            "・黃卡拖到橘卡旁 → 峽谷（紅黃都來時各占一邊）\n" +
            "・藍卡拖到橘卡旁 → 漲潮\n" +
            "・按 G 重新隨機生成沙丘，按 F 拉近看",
            "好");
    }

    /// <summary>建立（或更新）傳送門用的材質。找不到 Shader 時回傳 null。</summary>
    internal static PortalMaterials EnsurePortalMaterials()
    {
        if (!AssetDatabase.IsValidFolder(MaterialFolder))
            AssetDatabase.CreateFolder(Root, "Materials");

        var m = new PortalMaterials
        {
            mask = MakeMaterial("Mat_PortalMaskTorn", "Portal/MaskTorn"),
            terrain = MakeMaterial("Mat_PaperTerrain", "Portal/PaperTerrain"),
            sea = MakeMaterial("Mat_PaperSea", "Portal/PaperSea"),
            bake = MakeMaterial("Mat_TerrainBake", "Hidden/Portal/TerrainBake"),
            floor = MakeMaterial("Mat_PortalTopoFloor", "Portal/TopoFloor"),
            bird = MakeMaterial("Mat_BirdInside", "Portal/SpriteInside"),
            layers = new Material[Layers.Length]
        };

        m.mask.SetFloat("_Size", WindowRadius * 3f);
        m.mask.SetFloat("_Radius", WindowRadius);
        m.mask.SetFloat("_Tear", 0.003f); // 跟地形窗口的撕痕一樣，邊緣才對得齊

        m.terrain.SetFloat("_Size", TerrainSize);
        m.terrain.SetFloat("_LayerStep", TerrainStep);
        m.terrain.SetFloat("_MaxHeight", TerrainStep * TerrainLayerCount);
        // 影子取樣往光源方向偏 3.5mm（換算成 UV）
        m.terrain.SetVector("_LightOffset", new Vector4(0.6f, 0.8f, 0f, 0f) * (0.0035f / TerrainSize));

        // 海比地形紙大：小島外圍還有一圈海
        m.sea.SetFloat("_Size", SeaSize);
        m.sea.SetFloat("_TerrainSize", TerrainSize);
        m.sea.SetFloat("_MaxHeight", TerrainStep * TerrainLayerCount);
        m.sea.SetFloat("_HoleRadius", WindowRadius);
        m.floor.SetFloat("_Size", FloorSize);

        for (int i = 0; i < Layers.Length; i++)
        {
            Material layer = MakeMaterial("Mat_PortalPaper" + (i + 1), "Portal/PaperLayer");
            layer.SetColor("_PaperColor", Layers[i].paper);
            layer.SetColor("_InkColor", Layers[i].ink);
            layer.SetFloat("_Size", LayerSize);
            layer.SetFloat("_Opening", Layers[i].opening);
            layer.SetFloat("_Seed", i + 1);
            layer.SetFloat("_LineAmount", Layers[i].lines);
            layer.SetFloat("_Shade", Layers[i].shade);
            layer.SetFloat("_Round", 1f);
            layer.SetFloat("_Tear", 0.0015f);
            m.layers[i] = layer;
        }

        AssetDatabase.SaveAssets();

        if (m.mask.shader.name != "Portal/MaskTorn" || m.terrain.shader.name != "Portal/PaperTerrain" ||
            m.bake.shader.name != "Hidden/Portal/TerrainBake" ||
            m.floor.shader.name != "Portal/TopoFloor" || m.layers[0].shader.name != "Portal/PaperLayer")
        {
            EditorUtility.DisplayDialog("傳送門測試",
                "找不到 Portal 系列的 Shader，請等 Unity 匯入完成後再試一次。\n（如果 Console 有紅字，代表 Shader 有錯誤）", "好");
            return null;
        }

        return m;
    }

    /// <summary>在 stage 底下建立撕紙地形、傳送窗、窗內世界，並加上 PortalStage。AR 版的打包工具也會用到。</summary>
    internal static void BuildPortal(Transform stage, PortalMaterials m)
    {
        // 傳送窗：圓形、手撕邊緣，只寫 Stencil，不畫顏色。稍微高於卡面，避免跟卡面重疊閃爍。
        GameObject mask = MakeQuad("PortalMask", stage, m.mask, false);
        mask.transform.localPosition = new Vector3(0f, 0.0005f, 0f);
        mask.transform.localScale = new Vector3(WindowRadius * 3f, WindowRadius * 3f, 1f);

        // 撕紙地形：每一層紙放在自己的高度，越高的層越小，疊起來就是沙丘。
        var terrainRoot = new GameObject("PaperTerrain").transform;
        terrainRoot.SetParent(stage, false);
        var layers = new Renderer[TerrainLayerCount];

        for (int i = 0; i < TerrainLayerCount; i++)
        {
            GameObject layer = MakeQuad("Layer" + (i + 1).ToString("00"), terrainRoot, m.terrain, false);
            layer.transform.localPosition = new Vector3(0f, TerrainStep * (i + 1), 0f);
            layer.transform.localScale = new Vector3(TerrainSize, TerrainSize, 1f);
            layers[i] = layer.GetComponent<Renderer>();
        }

        // 海（藍卡靠近時才出現，高度由 PortalStage 控制）
        GameObject sea = MakeQuad("Sea", terrainRoot, m.sea, false);
        sea.transform.localScale = new Vector3(SeaSize, SeaSize, 1f);
        sea.GetComponent<Renderer>().enabled = false;

        // 窗內世界：圓形撕紙隧道 + 洞底地形圖
        var world = new GameObject("PortalWorld").transform;
        world.SetParent(stage, false);

        for (int i = 0; i < m.layers.Length; i++)
        {
            GameObject layer = MakeQuad("TunnelLayer" + (i + 1), world, m.layers[i], false);
            layer.transform.localPosition = new Vector3(0f, -Layers[i].depth, 0f);
            layer.transform.localScale = new Vector3(LayerSize, LayerSize, 1f);
        }

        GameObject floor = MakeQuad("TopoFloor", world, m.floor, false);
        floor.transform.localPosition = new Vector3(0f, -InsideFloorDepth, 0f);
        floor.transform.localScale = new Vector3(FloorSize, FloorSize, 1f);

        var insideSlot = new GameObject("InsideFlockSlot").transform;
        insideSlot.SetParent(world, false);
        insideSlot.localPosition = new Vector3(0f, -InsideBirdDepth, 0f);

        // 鳥群從窗口飛出後，在地形上方飛的位置
        var aboveSlot = new GameObject("AboveFlockSlot").transform;
        aboveSlot.SetParent(stage, false);
        aboveSlot.localPosition = new Vector3(0f, AboveHeight, 0f);

        var portal = stage.gameObject.AddComponent<PortalStage>();
        var so = new SerializedObject(portal);
        so.FindProperty("insideSlot").objectReferenceValue = insideSlot;
        so.FindProperty("aboveSlot").objectReferenceValue = aboveSlot;
        so.FindProperty("insideBirdMaterial").objectReferenceValue = m.bird;
        so.FindProperty("holeRadius").floatValue = WindowRadius;
        so.FindProperty("windowMask").objectReferenceValue = mask.GetComponent<Renderer>();
        so.FindProperty("seaLayer").objectReferenceValue = sea.GetComponent<Renderer>();
        so.FindProperty("insideFloor").objectReferenceValue = floor.GetComponent<Renderer>();
        so.FindProperty("bakeMaterial").objectReferenceValue = m.bake;
        so.FindProperty("terrainSize").floatValue = TerrainSize;
        so.FindProperty("maxHeight").floatValue = TerrainStep * TerrainLayerCount;

        SerializedProperty layerProp = so.FindProperty("terrainLayers");
        layerProp.arraySize = layers.Length;

        for (int i = 0; i < layers.Length; i++)
            layerProp.GetArrayElementAtIndex(i).objectReferenceValue = layers[i];

        so.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>
    /// 藍卡驅離：沿用同學 BlueCardRepulsor 的「電腦預覽」功能，把 blueTarget 當成藍卡。
    /// 虛擬卡測試和 Webcam 測試共用（手機 AR 版直接用 A01 裡原本的 BlueCardRepulsor）。
    /// </summary>
    internal static void AddBlueRepulsor(GameObject host, Transform blueTarget)
    {
        var repulsor = host.AddComponent<BlueCardRepulsor>();
        var so = new SerializedObject(repulsor);
        so.FindProperty("editorPreview").boolValue = true;
        so.FindProperty("previewTarget").objectReferenceValue = blueTarget;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>卡片根物件不旋轉（up = 卡面朝上），圖片是底下一片平躺的 Quad。</summary>
    private static GameObject MakeCard(string name, Material mat, Vector3 position)
    {
        var root = new GameObject(name);
        root.transform.position = position;
        GameObject visual = MakeQuad("Visual", root.transform, mat, true);
        visual.transform.localScale = new Vector3(CardSize, CardSize, 1f);
        root.AddComponent<VirtualCard>();
        return root;
    }

    /// <summary>建立一片平躺、朝上的 Quad。</summary>
    private static GameObject MakeQuad(string name, Transform parent, Material mat, bool keepCollider)
    {
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = name;

        if (!keepCollider)
            Object.DestroyImmediate(quad.GetComponent<Collider>());

        quad.GetComponent<MeshRenderer>().sharedMaterial = mat;

        if (parent != null)
            quad.transform.SetParent(parent, false);

        quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        return quad;
    }

    private static void SetFlock(GameObject card, string prefabPath)
    {
        var so = new SerializedObject(card.GetComponent<VirtualCard>());
        so.FindProperty("flockPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Material MakeCardMaterial(string name, string imagePath)
    {
        Material mat = MakeMaterial(name, "Universal Render Pipeline/Unlit");
        mat.SetTexture("_BaseMap", LoadTexture(imagePath));
        return mat;
    }

    /// <summary>已經有同名材質就沿用並更新，沒有才新建。</summary>
    private static Material MakeMaterial(string name, string shaderName)
    {
        string path = MaterialFolder + "/" + name + ".mat";
        Shader shader = Shader.Find(shaderName);
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);

        if (mat == null)
        {
            mat = new Material(shader != null ? shader : Shader.Find("Hidden/InternalErrorShader"));
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (shader != null)
        {
            mat.shader = shader;
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Texture2D LoadTexture(string path)
    {
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);

        if (tex == null)
            Debug.LogWarning("找不到圖片：" + path);

        return tex;
    }
}
