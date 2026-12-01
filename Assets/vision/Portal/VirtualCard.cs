using UnityEngine;

/// <summary>
/// 虛擬圖卡：在不用 AR 的測試場景裡，代替手機辨識到的實體圖卡。
/// 掛在卡片的根物件上（根物件的 up 就是卡面朝上的方向），可以被 VirtualCardDragger 用滑鼠拖曳。
/// 指定 flockPrefab 時，會像 ImageCubeSpawner 一樣在卡片上生成鳥群。
/// </summary>
public sealed class VirtualCard : MonoBehaviour
{
    [SerializeField] private GameObject flockPrefab = null;
    [SerializeField] private float surfaceOffset = 0.02f;

    private void Start()
    {
        if (flockPrefab == null)
            return;

        GameObject flock = Instantiate(flockPrefab, transform);
        flock.name = "FlockVisual";
        flock.transform.localPosition = Vector3.up * surfaceOffset;
        flock.transform.localRotation = Quaternion.identity;

        // 鳥群邊界改成圓形、邊緣柔和（不改同學的 FlockController）
        if (flock.GetComponent<FlockController>() != null && flock.GetComponent<FlockSoftBoundary>() == null)
            flock.AddComponent<FlockSoftBoundary>();
    }
}
