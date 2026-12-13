using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

/// <summary>
/// 手機 AR 傳送門版用的生成器（取代 A01 裡的 ImageCubeSpawner，原本的腳本不修改）。
/// - 紅卡、黃卡：在卡片上生成鳥群（跟 ImageCubeSpawner 一樣）。
/// - 橘卡：在卡片上生成傳送門（PortalStage）。
///
/// 跟 ImageCubeSpawner 的差別：鳥群飛進傳送門後，父物件會變成橘卡，
/// 所以不能再用 transform.Find("FlockVisual") 找鳥群（會找不到而重複生成），
/// 改成用字典記住每張圖卡生成過的東西。
/// </summary>
public sealed class PortalARSpawner : MonoBehaviour
{
    [SerializeField] private ARTrackedImageManager imageManager = null;

    [Header("鳥群")]
    [SerializeField] private GameObject redFlockPrefab = null;
    [SerializeField] private GameObject yellowFlockPrefab = null;
    [SerializeField] private float surfaceOffset = 0.02f;

    [Header("傳送門")]
    [SerializeField] private GameObject portalStagePrefab = null;

    [Header("圖卡名稱（要跟 Reference Image Library 裡的名字一樣）")]
    [SerializeField] private string redImageName = "Red_L_Target";
    [SerializeField] private string yellowImageName = "Yellow_I_Target";
    [SerializeField] private string stageImageName = "Orange_Stage_Target";

    private readonly Dictionary<ARTrackedImage, GameObject> spawned = new Dictionary<ARTrackedImage, GameObject>();
    private readonly List<ARTrackedImage> removeBuffer = new List<ARTrackedImage>();

    private void OnEnable()
    {
        if (imageManager == null)
            return;

        imageManager.trackablesChanged.AddListener(OnTrackedImagesChanged);

        foreach (ARTrackedImage image in imageManager.trackables)
            Spawn(image);
    }

    private void OnDisable()
    {
        if (imageManager != null)
            imageManager.trackablesChanged.RemoveListener(OnTrackedImagesChanged);
    }

    private void OnTrackedImagesChanged(ARTrackablesChangedEventArgs<ARTrackedImage> changes)
    {
        foreach (ARTrackedImage image in changes.added)
            Spawn(image);

        foreach (ARTrackedImage image in changes.updated)
            Spawn(image);
    }

    private void Spawn(ARTrackedImage image)
    {
        if (image == null || spawned.ContainsKey(image))
            return;

        string imageName = image.referenceImage.name;
        GameObject prefab = null;
        Vector3 offset = Vector3.zero;
        string objectName = null;

        if (imageName == redImageName)
        {
            prefab = redFlockPrefab;
            offset = Vector3.up * surfaceOffset;
            objectName = "FlockVisual";
        }
        else if (imageName == yellowImageName)
        {
            prefab = yellowFlockPrefab;
            offset = Vector3.up * surfaceOffset;
            objectName = "FlockVisual";
        }
        else if (imageName == stageImageName)
        {
            prefab = portalStagePrefab;
            objectName = "PortalStage";
        }

        if (prefab == null)
            return;

        GameObject instance = Instantiate(prefab, image.transform);
        instance.name = objectName;
        instance.transform.localPosition = offset;
        instance.transform.localRotation = Quaternion.identity;

        // 鳥群邊界改成圓形、邊緣柔和（不改同學的 FlockController）
        if (instance.GetComponent<FlockController>() != null && instance.GetComponent<FlockSoftBoundary>() == null)
            instance.AddComponent<FlockSoftBoundary>();

        spawned.Add(image, instance);
    }

    private void Update()
    {
        removeBuffer.Clear();

        foreach (KeyValuePair<ARTrackedImage, GameObject> pair in spawned)
        {
            ARTrackedImage image = pair.Key;
            GameObject instance = pair.Value;

            if (image == null || instance == null)
            {
                removeBuffer.Add(image);
                continue;
            }

            bool tracking = image.trackingState == TrackingState.Tracking;

            // 還在自己卡片上的東西：追蹤正常才顯示（跟 ImageCubeSpawner 一樣）。
            // 已經飛進傳送門的鳥群：交給傳送門管，這裡不隱藏。
            // （卡片拿走時 PortalStage 會讓鳥飛回來，飛回來之後才會被隱藏）
            bool onOwnCard = instance.transform.parent == image.transform;
            var adapter = instance.GetComponent<PortalFlockAdapter>();
            bool visible = !onOwnCard || tracking || (adapter != null && adapter.IsPortalControlled);

            if (instance.activeSelf != visible)
                instance.SetActive(visible);
        }

        foreach (ARTrackedImage image in removeBuffer)
            spawned.Remove(image);
    }
}
