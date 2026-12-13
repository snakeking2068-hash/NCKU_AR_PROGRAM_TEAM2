using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

/// <summary>
/// 讓鳥群的邊界變圓、變柔和（不修改同學的 FlockController）。
///
/// FlockController 讓鳥在一個矩形範圍（areaWidth × areaDepth）裡飛，飛出一邊就從對面瞬移回來，
/// 所以畫面上看得到方方正正的邊界，還有鳥突然出現、消失。這裡在它算完之後：
/// 1. 把矩形範圍「對應」成圓形（正方形對圓形的對應，中間幾乎不變形，越靠邊越彎）
/// 2. 鳥靠近邊界時慢慢縮小消失，瞬移到對面後再慢慢長大，看不出瞬移
///
/// FlockController 用自己記住的位置移動鳥、只讀 Transform 的方向，所以改 Transform 的位置和大小不會打亂它。
/// 掛在有 FlockController 的物件上；PortalStage、PortalARSpawner、VirtualCard 會自動加上。
/// </summary>
[DefaultExecutionOrder(-50)] // 要比 PortalStage 早：PortalStage 讀到的「群飛位置」就已經是圓形範圍裡的位置
[RequireComponent(typeof(FlockController))]
public sealed class FlockSoftBoundary : MonoBehaviour
{
    [Tooltip("離邊界多近開始縮小（佔範圍的比例）。")]
    [SerializeField, Range(0.02f, 0.5f)] private float edgeFade = 0.2f;

    [Tooltip("畫面上鳥群的水平半徑上限（公尺），0 沿用原本的群飛範圍。")]
    [SerializeField, Min(0f)] private float maxFlightRadius;

    /// <summary>鳥的大小補償（鳥群範圍被縮小時，把鳥放大回來）。由 PortalStage 設定。</summary>
    public float ScaleCompensation { get; set; } = 1f;

    private readonly List<Transform> birds = new List<Transform>();
    private readonly Dictionary<Transform, Vector3> baseScales = new Dictionary<Transform, Vector3>();
    private float halfWidth = 0.5f;
    private float halfDepth = 0.25f;

    private void Awake()
    {
        // FlockController 的範圍是 private 欄位，用反射讀（讀不到就用 FlockEffect prefab 的 1m × 0.5m）
        FlockController flock = GetComponent<FlockController>();
        halfWidth = ReadFloat(flock, "areaWidth", 1f) * 0.5f;
        halfDepth = ReadFloat(flock, "areaDepth", 0.5f) * 0.5f;
    }

    private static float ReadFloat(FlockController flock, string field, float fallback)
    {
        FieldInfo info = typeof(FlockController).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
        return info != null ? Mathf.Max(0.01f, (float)info.GetValue(flock)) : fallback;
    }

    /// <summary>鳥原本（prefab）的大小。PortalStage 用它來算飛行中的大小。</summary>
    public Vector3 GetBaseScale(Transform bird)
    {
        Collect();
        Vector3 scale;
        return baseScales.TryGetValue(bird, out scale) ? scale : bird.localScale;
    }

    private void Collect()
    {
        // FlockController 在 Start 才生成鳥，所以等子物件數量變了再收集
        if (birds.Count == transform.childCount)
            return;

        foreach (Transform child in transform)
        {
            if (baseScales.ContainsKey(child))
                continue;

            birds.Add(child);
            baseScales.Add(child, child.localScale);
        }
    }

    private void LateUpdate()
    {
        Collect();

        float radius = Mathf.Max(halfWidth, halfDepth);
        if (maxFlightRadius > 0f)
        {
            // Compare the radius in world units so a smaller Portal slot keeps its existing footprint.
            Vector3 scale = transform.lossyScale;
            float horizontalScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            radius = Mathf.Min(radius, maxFlightRadius / Mathf.Max(horizontalScale, 0.0001f));
        }

        foreach (Transform bird in birds)
        {
            if (bird == null)
                continue;

            // FlockController 這一幀寫入的位置（矩形範圍裡）
            Vector3 raw = bird.localPosition;
            float u = Mathf.Clamp(raw.x / halfWidth, -1f, 1f);
            float v = Mathf.Clamp(raw.z / halfDepth, -1f, 1f);

            // 正方形 → 圓形
            float x = u * Mathf.Sqrt(1f - v * v * 0.5f);
            float z = v * Mathf.Sqrt(1f - u * u * 0.5f);
            bird.localPosition = new Vector3(x * radius, raw.y, z * radius);

            // 靠近邊界就縮小，瞬移時剛好看不到
            float edge = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v));
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, 1f - edgeFade, edge));
            bird.localScale = baseScales[bird] * (ScaleCompensation * Mathf.Max(fade, 0.0001f));
        }
    }
}
