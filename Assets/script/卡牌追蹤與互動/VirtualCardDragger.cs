using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

/// <summary>
/// 掛在測試場景的鏡頭上。
/// 卡片：左鍵拖曳移動，拖曳時滾輪旋轉。
/// 視角：右鍵拖曳環繞、中鍵（或 Shift＋右鍵）拖曳平移、滾輪縮放，
///       F 拉近看傳送門、T 從正上方看進窗戶、R 回到初始視角。
/// 這個專案只啟用新版 Input System，所以用 Mouse.current / Keyboard.current 讀輸入。
/// </summary>
[RequireComponent(typeof(Camera))]
public sealed class VirtualCardDragger : MonoBehaviour
{
    [Header("卡片")]
    [SerializeField] private float tableHeight = 0f;
    [SerializeField] private float rotateDegreesPerNotch = 15f;

    [Header("視角")]
    [SerializeField] private float orbitDegreesPerPixel = 0.25f;
    [SerializeField] private float zoomPerNotch = 0.12f;
    [SerializeField] private float minDistance = 0.03f;
    [SerializeField] private float maxDistance = 2f;
    [Tooltip("按 F 拉近看傳送門時，鏡頭跟窗戶的距離（公尺）。")]
    [SerializeField] private float focusDistance = 0.16f;
    [Tooltip("鏡頭動到新視角要多快（越大越快）。")]
    [SerializeField] private float smoothing = 12f;

    // [SerializeField] private bool showHelp = true; // 操作說明已暫停顯示。

    private Camera cam;
    private VirtualCard dragging;
    private Vector3 grabOffset;

    // 環繞鏡頭：繞著 pivot，用水平角 yaw、俯角 pitch、距離 distance 決定位置。
    private Vector3 pivot, targetPivot;
    private float yaw, targetYaw;
    private float pitch, targetPitch;
    private float distance, targetDistance;
    private Vector3 homePivot;
    private float homeYaw, homePitch, homeDistance;

    private void Awake()
    {
        cam = GetComponent<Camera>();
        cam.nearClipPlane = 0.002f; // 拉很近看撕紙層時不要被切掉

        // 以鏡頭目前看向桌面的那一點當作環繞中心。
        Ray ray = new Ray(transform.position, transform.forward);
        float enter;
        Plane table = new Plane(Vector3.up, new Vector3(0f, tableHeight, 0f));
        pivot = table.Raycast(ray, out enter) ? ray.GetPoint(enter) : transform.position + transform.forward;
        distance = Vector3.Distance(transform.position, pivot);

        Vector3 euler = transform.rotation.eulerAngles;
        yaw = euler.y;
        pitch = euler.x > 180f ? euler.x - 360f : euler.x;

        homePivot = targetPivot = pivot;
        homeYaw = targetYaw = yaw;
        homePitch = targetPitch = pitch;
        homeDistance = targetDistance = distance;
    }

    private void Update()
    {
        Mouse mouse = Mouse.current;

        if (mouse == null)
            return;

        var mission = PortalBirdsMissionController.Active;
        if ((mission != null && !mission.InputEnabled) ||
            (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
        { dragging = null; return; }
        UpdateCardDrag(mouse);
        UpdateCameraInput(mouse, Keyboard.current);
        ApplyCamera();
    }

    // ---------------------------------------------------------------- 卡片

    private void UpdateCardDrag(Mouse mouse)
    {
        Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
        Plane table = new Plane(Vector3.up, new Vector3(0f, tableHeight, 0f));

        if (mouse.leftButton.wasPressedThisFrame)
        {
            RaycastHit hit;
            float enter;

            if (Physics.Raycast(ray, out hit, 10f) &&
                (dragging = hit.collider.GetComponentInParent<VirtualCard>()) != null &&
                table.Raycast(ray, out enter))
            {
                var mission = PortalBirdsMissionController.Active;
                if (mission != null && !mission.CanDrag(dragging)) { dragging = null; return; }
                grabOffset = dragging.transform.position - ray.GetPoint(enter);
                grabOffset.y = 0f;
            }
        }

        if (dragging != null && mouse.leftButton.isPressed)
        {
            float enter;

            if (table.Raycast(ray, out enter))
            {
                Vector3 p = ray.GetPoint(enter) + grabOffset;
                p.y = dragging.transform.position.y;
                dragging.transform.position = p;
            }

            float scroll = mouse.scroll.ReadValue().y;

            if (Mathf.Abs(scroll) > 0.01f)
                dragging.transform.Rotate(Vector3.up, -Mathf.Sign(scroll) * rotateDegreesPerNotch, Space.World);
        }

        if (mouse.leftButton.wasReleasedThisFrame)
            dragging = null;
    }

    // ---------------------------------------------------------------- 視角

    private void UpdateCameraInput(Mouse mouse, Keyboard keyboard)
    {
        Vector2 delta = mouse.delta.ReadValue();
        bool shift = keyboard != null && keyboard.shiftKey.isPressed;
        bool panning = mouse.middleButton.isPressed || (shift && mouse.rightButton.isPressed);

        if (panning)
        {
            // 平移：沿著鏡頭的左右、上下移動中心點，速度跟距離成正比。
            float scale = targetDistance * 0.0015f;
            targetPivot -= (transform.right * delta.x + transform.up * delta.y) * scale;
        }
        else if (mouse.rightButton.isPressed)
        {
            targetYaw += delta.x * orbitDegreesPerPixel;
            targetPitch = Mathf.Clamp(targetPitch - delta.y * orbitDegreesPerPixel, 2f, 89.5f);
        }

        float scroll = mouse.scroll.ReadValue().y;

        if (dragging == null && Mathf.Abs(scroll) > 0.01f)
        {
            float factor = Mathf.Pow(1f - zoomPerNotch, Mathf.Sign(scroll));
            targetDistance = Mathf.Clamp(targetDistance * factor, minDistance, maxDistance);
        }

        if (keyboard == null)
            return;

        if (keyboard.fKey.wasPressedThisFrame)
            FocusPortal(false);

        if (keyboard.tKey.wasPressedThisFrame)
            FocusPortal(true);

        if (keyboard.gKey.wasPressedThisFrame)
        {
            PortalStage stage = FindFirstObjectByType<PortalStage>();

            if (stage != null)
                stage.Regenerate();
        }

        if (keyboard.rKey.wasPressedThisFrame)
        {
            targetPivot = homePivot;
            targetYaw = homeYaw;
            targetPitch = homePitch;
            targetDistance = homeDistance;
        }
    }

    /// <summary>把鏡頭對準傳送門窗戶。topDown = 從正上方往下看。</summary>
    private void FocusPortal(bool topDown)
    {
        PortalStage stage = FindFirstObjectByType<PortalStage>();

        if (stage == null)
            return;

        targetPivot = stage.transform.position;
        targetDistance = focusDistance;
        targetPitch = topDown ? 89.5f : 50f;
    }

    private void ApplyCamera()
    {
        float k = 1f - Mathf.Exp(-smoothing * Time.unscaledDeltaTime);
        pivot = Vector3.Lerp(pivot, targetPivot, k);
        yaw = Mathf.LerpAngle(yaw, targetYaw, k);
        pitch = Mathf.Lerp(pitch, targetPitch, k);
        distance = Mathf.Lerp(distance, targetDistance, k);

        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        transform.SetPositionAndRotation(pivot - rotation * Vector3.forward * distance, rotation);
    }

    /* 左上角操作說明暫停顯示，需要時可取消此區塊註解。
    private void OnGUI()
    {
        if (!showHelp)
            return;

        GUIStyle style = new GUIStyle(GUI.skin.box) { fontSize = 15, alignment = TextAnchor.UpperLeft };
        GUI.Box(new Rect(10, 10, 560, 200),
            "虛擬圖卡測試\n" +
            "・左鍵拖曳卡片移動，拖曳時滾輪旋轉卡片\n" +
            "・右鍵拖曳：環繞視角　中鍵（或 Shift＋右鍵）拖曳：平移\n" +
            "・滾輪：拉近／拉遠\n" +
            "・F：拉近看橘卡　T：從正上方看　R：回到初始視角　G：重新生成沙丘\n" +
            "・紅卡／黃卡拖到橘卡旁 → 鳥群鑽進窗口，高山／峽谷從窗口擴散，鳥群飛出\n" +
            "・拿開卡片 → 鳥群飛回，地形縮回窗口\n" +
            "・藍卡拖到橘卡旁 → 漲潮；靠近鳥群 → 鳥被推開",
            style);
    }
    */
}
