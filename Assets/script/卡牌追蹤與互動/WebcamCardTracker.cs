using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 電腦鏡頭測試模式（不需要手機、不需要 AR）。
/// 開啟電腦的 Webcam 當背景，用「顏色」找出畫面中的紅、黃、藍、橘圖卡，
/// 讓四個錨點（Anchor）跟著圖卡移動：紅、黃錨點上生成鳥群，藍錨點交給 BlueCardRepulsor 當驅離來源，
/// 橘錨點上是傳送門（PortalStage，由選單「Webcam 測試」用跟虛擬卡測試一樣的程式建立）。
/// 橘卡第一次被看到後，傳送門就留在原地（看不到時不會消失），避免飛進去的鳥群跟著一起不見。
/// 只有 2D 位置，沒有圖卡傾斜的立體姿態；正式的手機 AR 版請用「打包手機 APK」。
/// </summary>
public sealed class WebcamCardTracker : MonoBehaviour
{
    private enum CardColor { Red = 0, Yellow = 1, Blue = 2, Orange = 3 }
    private const int ColorCount = 4;

    [System.Serializable]
    private sealed class ColorRule
    {
        [Tooltip("色相範圍 0~1。紅色會跨過 0，所以 min 大於 max 代表「max 以下或 min 以上」。")]
        public float hueMin;
        public float hueMax;
        [Range(0f, 1f)] public float minSaturation = 0.45f;
        [Range(0f, 1f)] public float minValue = 0.3f;

        public ColorRule(float hueMin, float hueMax, float minSaturation, float minValue)
        {
            this.hueMin = hueMin;
            this.hueMax = hueMax;
            this.minSaturation = minSaturation;
            this.minValue = minValue;
        }

        public bool Match(float h, float s, float v)
        {
            if (s < minSaturation || v < minValue)
                return false;

            return hueMin <= hueMax
                ? h >= hueMin && h <= hueMax
                : h >= hueMin || h <= hueMax;
        }
    }

    [Header("鏡頭")]
    [Tooltip("留空就用第一個鏡頭；有多個鏡頭時填入名稱的一部分。")]
    [SerializeField] private string preferredDeviceName = "";
    [SerializeField] private int requestedWidth = 1280;
    [SerializeField] private int requestedHeight = 720;
    [Tooltip("鏡像顯示，像照鏡子一樣，移動平板時方向比較直覺。")]
    [SerializeField] private bool mirror = true;

    [Header("場景物件（由選單自動建立）")]
    [SerializeField] private Camera viewCamera = null;
    [SerializeField] private RawImage background = null;
    [SerializeField] private Transform redAnchor = null;
    [SerializeField] private Transform yellowAnchor = null;
    [SerializeField] private Transform blueAnchor = null;
    [SerializeField] private Transform orangeAnchor = null;

    [Header("鳥群")]
    [SerializeField] private GameObject redFlockPrefab = null;
    [SerializeField] private GameObject yellowFlockPrefab = null;
    [Tooltip("錨點所在平面離鏡頭的距離（公尺）。0.35 時，畫面高度約 40cm，跟手機看 10cm 圖卡的比例接近。")]
    [SerializeField, Min(0.05f)] private float planeDistance = 0.35f;
    [SerializeField, Min(0.01f)] private float flockScale = 1f;

    [Header("顏色偵測")]
    [SerializeField] private ColorRule red = new ColorRule(0.95f, 0.03f, 0.5f, 0.3f);
    [SerializeField] private ColorRule yellow = new ColorRule(0.11f, 0.19f, 0.45f, 0.45f);
    [SerializeField] private ColorRule blue = new ColorRule(0.56f, 0.70f, 0.45f, 0.25f);
    [Tooltip("橘色在紅、黃之間，容易認錯。認不到或跟紅、黃搶時，調這裡的色相範圍。")]
    [SerializeField] private ColorRule orange = new ColorRule(0.04f, 0.10f, 0.5f, 0.4f);
    [Tooltip("每隔幾個像素取樣一次，越大越快但越不精準。")]
    [SerializeField, Range(1, 16)] private int sampleStep = 4;
    [Tooltip("符合顏色的取樣點至少要佔畫面多少比例才算「看到圖卡」。")]
    [SerializeField, Range(0.0005f, 0.1f)] private float minCoverage = 0.004f;
    [Tooltip("位置平滑程度，越大跟得越快。")]
    [SerializeField, Min(0.1f)] private float followSpeed = 12f;
    [Tooltip("圖卡消失後保留多久才隱藏（秒），避免閃爍。")]
    [SerializeField, Min(0f)] private float lostGraceTime = 0.3f;

    [Header("除錯")]
    [SerializeField] private bool showDebug = true;

    private const int GridX = 32;
    private const int GridY = 18;
    private const int SearchRadius = 4;

    private WebCamTexture webcam;
    private Color32[] pixels;
    private readonly float[][] grids =
    {
        new float[GridX * GridY], new float[GridX * GridY], new float[GridX * GridY], new float[GridX * GridY]
    };
    private readonly Vector2[] viewportPos = new Vector2[ColorCount];
    private readonly bool[] detected = new bool[ColorCount];
    private readonly bool[] visible = new bool[ColorCount];
    private readonly float[] lastSeen = new float[ColorCount];
    private readonly bool[] placedOnce = new bool[ColorCount];
    private Rect cropUv = new Rect(0f, 0f, 1f, 1f);
    private string status = "";

    private void Start()
    {
        if (viewCamera == null)
            viewCamera = Camera.main;

        SetupAnchor(redAnchor, redFlockPrefab, flockScale);
        SetupAnchor(yellowAnchor, yellowFlockPrefab, flockScale);
        SetupAnchor(blueAnchor, null, flockScale);
        SetupAnchor(orangeAnchor, null, 1f); // 傳送門照真實尺寸（公尺）做，不跟著 flockScale 縮放

        WebCamDevice[] devices = WebCamTexture.devices;

        if (devices.Length == 0)
        {
            status = "找不到鏡頭。請確認電腦有鏡頭，並在 Windows「設定 → 隱私權 → 相機」允許桌面應用程式使用相機。";
            Debug.LogWarning(status, this);
            return;
        }

        // 預設跳過虛擬鏡頭（投影、直播軟體裝的，畫面通常是黑的），優先用實體鏡頭。
        string deviceName = devices[0].name;
        string allNames = "";

        foreach (WebCamDevice device in devices)
            allNames += "\n  - " + device.name;

        foreach (WebCamDevice device in devices)
        {
            if (!IsVirtualCamera(device.name))
            {
                deviceName = device.name;
                break;
            }
        }

        Debug.Log("[WebcamCardTracker] 偵測到的鏡頭：" + allNames +
            "\n若用錯鏡頭，請在 Inspector 的 Preferred Device Name 填入正確名稱的一部分。", this);

        if (!string.IsNullOrEmpty(preferredDeviceName))
        {
            foreach (WebCamDevice device in devices)
            {
                if (device.name.ToLowerInvariant().Contains(preferredDeviceName.ToLowerInvariant()))
                {
                    deviceName = device.name;
                    break;
                }
            }
        }

        webcam = new WebCamTexture(deviceName, requestedWidth, requestedHeight, 30);
        webcam.Play();

        if (background != null)
            background.texture = webcam;

        status = "使用鏡頭：" + deviceName;
        Debug.Log("[WebcamCardTracker] " + status, this);
    }

    private static bool IsVirtualCamera(string name)
    {
        string n = name.ToLowerInvariant();
        return n.Contains("virtual") || n.Contains("eshare") || n.Contains("obs") ||
               n.Contains("snap camera") || n.Contains("xsplit") || n.Contains("manycam");
    }

    private void SetupAnchor(Transform anchor, GameObject flockPrefab, float scale)
    {
        if (anchor == null)
            return;

        // 讓錨點的 up 朝向鏡頭，FlockController 才會在「畫面平面」上移動。
        anchor.rotation = Quaternion.Euler(-90f, 0f, 0f);
        anchor.localScale = Vector3.one * scale;

        if (flockPrefab != null)
        {
            GameObject flock = Instantiate(flockPrefab, anchor);
            flock.name = "FlockVisual";
            flock.transform.localPosition = Vector3.zero;
            flock.transform.localRotation = Quaternion.identity;
        }

        anchor.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (webcam != null)
        {
            webcam.Stop();
            Destroy(webcam);
        }
    }

    private void Update()
    {
        if (webcam == null || webcam.width < 32)
            return; // 鏡頭還在啟動

        UpdateBackgroundCrop();

        if (webcam.didUpdateThisFrame)
            DetectColors();

        UpdateAnchor(CardColor.Red, redAnchor);
        UpdateAnchor(CardColor.Yellow, yellowAnchor);
        UpdateAnchor(CardColor.Blue, blueAnchor);
        UpdateAnchor(CardColor.Orange, orangeAnchor);
    }

    /// <summary>把鏡頭畫面置中裁切成跟螢幕一樣的比例，背景和偵測座標才會對得上。</summary>
    private void UpdateBackgroundCrop()
    {
        float camAspect = (float)webcam.width / webcam.height;
        float screenAspect = viewCamera != null ? viewCamera.aspect : (float)Screen.width / Screen.height;

        if (camAspect > screenAspect)
        {
            float w = screenAspect / camAspect;
            cropUv = new Rect((1f - w) * 0.5f, 0f, w, 1f);
        }
        else
        {
            float h = camAspect / screenAspect;
            cropUv = new Rect(0f, (1f - h) * 0.5f, 1f, h);
        }

        if (background == null)
            return;

        Rect display = cropUv;

        if (mirror)
            display = new Rect(cropUv.xMax, display.y, -cropUv.width, display.height);

        if (webcam.videoVerticallyMirrored)
            display = new Rect(display.x, display.yMax, display.width, -display.height);

        background.uvRect = display;
    }

    private void DetectColors()
    {
        int width = webcam.width;
        int height = webcam.height;

        if (pixels == null || pixels.Length != width * height)
            pixels = new Color32[width * height];

        webcam.GetPixels32(pixels);

        for (int c = 0; c < ColorCount; c++)
            System.Array.Clear(grids[c], 0, grids[c].Length);

        int step = Mathf.Max(1, sampleStep);
        int x0 = Mathf.FloorToInt(cropUv.xMin * width);
        int x1 = Mathf.CeilToInt(cropUv.xMax * width);
        int y0 = Mathf.FloorToInt(cropUv.yMin * height);
        int y1 = Mathf.CeilToInt(cropUv.yMax * height);
        float invW = 1f / Mathf.Max(1, x1 - x0);
        float invH = 1f / Mathf.Max(1, y1 - y0);
        int samples = 0;

        for (int y = y0; y < y1; y += step)
        {
            int row = y * width;
            int gy = Mathf.Min(GridY - 1, (int)((y - y0) * invH * GridY));

            for (int x = x0; x < x1; x += step)
            {
                samples++;
                Color32 p = pixels[row + x];
                float h, s, v;
                Color.RGBToHSV(p, out h, out s, out v);

                int c;
                if (red.Match(h, s, v)) c = 0;
                else if (orange.Match(h, s, v)) c = 3;
                else if (yellow.Match(h, s, v)) c = 1;
                else if (blue.Match(h, s, v)) c = 2;
                else continue;

                int gx = Mathf.Min(GridX - 1, (int)((x - x0) * invW * GridX));
                grids[c][gy * GridX + gx] += 1f;
            }
        }

        int minCount = Mathf.Max(8, Mathf.RoundToInt(samples * minCoverage));

        for (int c = 0; c < ColorCount; c++)
        {
            Vector2 uv;
            detected[c] = FindBlob(grids[c], minCount, out uv);

            if (!detected[c])
                continue;

            if (webcam.videoVerticallyMirrored)
                uv.y = 1f - uv.y;
            if (mirror)
                uv.x = 1f - uv.x;

            viewportPos[c] = uv;
            lastSeen[c] = Time.time;
        }
    }

    /// <summary>找出數量最多的格子，再用它附近的格子算加權中心，避免被畫面別處的同色雜點拉走。</summary>
    private static bool FindBlob(float[] grid, int minCount, out Vector2 uv)
    {
        uv = Vector2.zero;
        int best = -1;
        float bestValue = 0f;

        for (int i = 0; i < grid.Length; i++)
        {
            if (grid[i] > bestValue)
            {
                bestValue = grid[i];
                best = i;
            }
        }

        if (best < 0)
            return false;

        int bx = best % GridX;
        int by = best / GridX;
        float total = 0f, sx = 0f, sy = 0f;

        for (int y = Mathf.Max(0, by - SearchRadius); y <= Mathf.Min(GridY - 1, by + SearchRadius); y++)
        {
            for (int x = Mathf.Max(0, bx - SearchRadius); x <= Mathf.Min(GridX - 1, bx + SearchRadius); x++)
            {
                float w = grid[y * GridX + x];
                total += w;
                sx += (x + 0.5f) * w;
                sy += (y + 0.5f) * w;
            }
        }

        if (total < minCount)
            return false;

        uv = new Vector2(sx / total / GridX, sy / total / GridY);
        return true;
    }

    private void UpdateAnchor(CardColor color, Transform anchor)
    {
        if (anchor == null || viewCamera == null)
            return;

        int c = (int)color;
        bool shouldShow = detected[c] || Time.time - lastSeen[c] < lostGraceTime;

        // 傳送門：出現過一次就一直留著（鳥群可能正在裡面），看不到時停在最後的位置。
        if (color == CardColor.Orange && placedOnce[c])
            shouldShow = true;

        if (shouldShow)
        {
            Vector3 target = viewCamera.ViewportToWorldPoint(
                new Vector3(viewportPos[c].x, viewportPos[c].y, planeDistance));

            if (!placedOnce[c] || !visible[c])
            {
                anchor.position = target; // 第一次出現時直接跳過去
                placedOnce[c] = true;
            }
            else
            {
                float t = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
                anchor.position = Vector3.Lerp(anchor.position, target, t);
            }
        }

        if (visible[c] != shouldShow)
        {
            visible[c] = shouldShow;
            anchor.gameObject.SetActive(shouldShow);
        }
    }

    private void OnGUI()
    {
        if (!showDebug)
            return;

        GUIStyle style = new GUIStyle(GUI.skin.box) { fontSize = 16, alignment = TextAnchor.UpperLeft };
        string text =
            status + "\n" +
            "紅卡 (L)：" + (visible[0] ? "看到" : "—") + "\n" +
            "黃卡 (I)：" + (visible[1] ? "看到" : "—") + "\n" +
            "藍卡 (T)：" + (visible[2] ? "看到（驅離中）" : "—") + "\n" +
            "橘卡（傳送門）：" + (detected[3] ? "看到" : placedOnce[3] ? "沒看到，停在最後位置" : "—");
        GUI.Box(new Rect(10, 10, 420, 124), text, style);

        Color[] colors = { Color.red, Color.yellow, Color.cyan, new Color(1f, 0.55f, 0f) };

        for (int c = 0; c < ColorCount; c++)
        {
            if (!visible[c])
                continue;

            Vector2 p = viewportPos[c];
            GUI.color = colors[c];
            GUI.Box(new Rect(p.x * Screen.width - 12, (1f - p.y) * Screen.height - 12, 24, 24), "+");
        }

        GUI.color = Color.white;
    }
}
