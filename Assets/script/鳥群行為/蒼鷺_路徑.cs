using System;
using UnityEngine;

/// <summary>
/// 掛在濕地／AR 錨點下的空物件。每隻蒼鷺獨立選擇可用節點，飛行、降落、停留後再起飛。
/// 沿用前兩種鳥的局部座標、Boids 引導、BankPivot 與 Animator 分工；只有外層 root 移動。
/// </summary>
[DisallowMultipleComponent]
public class 蒼鷺_路徑 : MonoBehaviour
{
    public enum 節點類型 { 水岸, 淺水, 休息, 空中引導 }
    public enum 活動狀態 { Takeoff, Cruising, Approach, Landing, Standing, Wading, Foraging }

    [Serializable]
    public class 活動節點
    {
        public Transform 位置;
        public 節點類型 類型 = 節點類型.淺水;
        [Tooltip("0 表示使用管理器的 Landing Point Capacity；空中引導點不占用。")]
        [Min(0)] public int 容量 = 0;
    }

    [Header("蒼鷺 Prefab 與個體（留空會從 Resources 自動載入）")]
    [SerializeField] private GameObject 蒼鷺Prefab;
    [SerializeField, Min(1)] private int 個體數量 = 3;
    [SerializeField] private bool 自動匹配模型翼展 = true;
    [SerializeField, Min(0.005f)] private float 目標模型翼展 = 0.65f;
    [SerializeField, Min(0.01f)] private float 額外模型倍率 = 1f;
    [SerializeField] private Vector3 模型朝向補償Euler = new Vector3(0f, -90f, 0f);

    [Header("小島上空持續巡飛（啟用後不降落或停棲）")]
    [Tooltip("請在停止 Play 時設定；變更模式後需重新播放。")]
    [SerializeField] private bool 持續巡飛 = false;
    [Tooltip("以實際公尺設定水平範圍，不受群體或 Portal 插槽縮放影響。")]
    [SerializeField, Min(0.005f)] private float 巡飛半徑 = 0.09f;
    [Tooltip("相對鳥群根物件的高度。Portal 的 AboveFlockSlot 本身已在地形上方。")]
    [SerializeField, Min(0.001f)] private float 巡飛高度 = 0.025f;
    [Tooltip("實際公尺／秒。0.016 約比目前八色鳥在舞台上的 0.012 快三成。")]
    [SerializeField, Min(0.001f)] private float 持續巡飛速度 = 0.016f;
    [SerializeField, Range(0f, 0.01f)] private float 巡飛高度起伏 = 0.005f;
    [Tooltip("每隻鳥獨立選擇空中目標並平滑轉向，不固定繞圓；重新 Play 後生效。")]
    [SerializeField] private bool 自然隨機巡飛 = true;
    [SerializeField] private Vector2 隨機換點秒數 = new Vector2(2f, 5f);
    [SerializeField, Range(0f, 0.3f)] private float 巡飛速度起伏 = 0.15f;

    [Header("Landing Points（留空時自動建立濕地節點）")]
    [SerializeField] private 活動節點[] LandingPoints = new 活動節點[0];
    [SerializeField, Min(1)] private int LandingPointCapacity = 1;
    [SerializeField, Min(0.1f)] private float ApproachDistance = 1.05f;
    [SerializeField, Min(0f)] private float MinStandingTime = 8f;
    [SerializeField, Min(0f)] private float MaxStandingTime = 16f;
    [SerializeField] private bool EnableWading = true;
    [SerializeField] private bool EnableForaging = true;
    [SerializeField, Min(0.01f)] private float 涉水活動半徑 = 0.18f;
    [SerializeField, Range(0f, 1f)] private float 使用空中引導點機率 = 0.35f;

    [Header("開放水域三維展示範圍（控制物件局部座標）")]
    [SerializeField] private Vector3 範圍中心偏移 = new Vector3(0f, 0.65f, 0f);
    [SerializeField] private Vector3 範圍半徑 = new Vector3(2.35f, 0.85f, 1.75f);
    [SerializeField, Range(0.1f, 0.95f)] private float 邊界預警比例 = 0.58f;

    [Header("六種引導力量（Formation 預設關閉）")]
    [SerializeField, Min(0f)] private float SeparationWeight = 2.4f;
    [SerializeField, Min(0f)] private float AlignmentWeight = 0.22f;
    [SerializeField, Min(0f)] private float CohesionWeight = 0.04f;
    [SerializeField, Min(0f)] private float PathWeight = 1.7f;
    [SerializeField, Min(0f)] private float BoundaryWeight = 2.8f;
    [SerializeField, Min(0f)] private float FormationWeight = 0f;
    [SerializeField, Min(0.01f)] private float 鄰居半徑 = 1.15f;
    [SerializeField, Min(0.01f)] private float 分離距離 = 0.75f;

    [Header("個體移動（公尺／秒，以控制物件尺度為基準）")]
    [SerializeField, Min(0.01f)] private float CruiseSpeed = 0.55f;
    [SerializeField, Min(0.01f)] private float TakeoffSpeed = 0.32f;
    [SerializeField, Min(0.01f)] private float LandingSpeed = 0.12f;
    [SerializeField, Min(0.01f)] private float Acceleration = 0.45f;
    [SerializeField, Min(1f)] private float RotationSpeed = 95f;
    [Tooltip("巡航時的最小轉彎半徑；起飛與降落接近時會隨低速縮小。")]
    [SerializeField, Min(0.05f)] private float MinimumTurnRadius = 0.62f;
    [SerializeField, Min(0.05f)] private float FlightHeight = 0.75f;
    [SerializeField, Range(0f, 0.2f)] private float 個體速度差異 = 0.08f;
    [SerializeField, Min(0f)] private float 個體高度差異 = 0.035f;
    [SerializeField] private bool 啟用側傾 = true;
    [SerializeField, Range(0f, 25f)] private float 最大側傾角 = 9f;

    [Header("選用：障礙迴避（只選環境 Collider 所在圖層）")]
    [SerializeField] private bool 啟用避障 = false;
    [SerializeField] private LayerMask 障礙物圖層 = 0;
    [SerializeField, Min(0.01f)] private float 探測球半徑 = 0.22f;
    [SerializeField, Min(0.05f)] private float 探測距離 = 0.9f;
    [SerializeField, Min(0f)] private float 避障權重 = 2.5f;

    [Header("Animator 介面（目前模型僅有 Fly_Loop）")]
    [SerializeField] private string 飛行動畫 = "Fly_Loop";
    [SerializeField] private string 起飛動畫 = "Takeoff";
    [SerializeField] private string 降落動畫 = "Landing";
    [SerializeField] private string 站立動畫 = "Standing";
    [SerializeField] private string 涉水動畫 = "Wading";
    [SerializeField] private string 覓食動畫 = "Foraging";
    [SerializeField, Range(0.1f, 2f)] private float 巡飛振翅倍率 = 0.72f;

    private sealed class Bird
    {
        public int number;
        public Transform root, bankPivot;
        public Animator[] animators;
        public 活動狀態 state;
        public Vector3 position, velocity, wadeTarget;
        public int currentNode, currentSlot, targetNode = -1, targetSlot = -1;
        public int waypointNode = -1, previousNode = -1;
        public float speedFactor, heightBias, stateTime, dwellRemaining, dwellInitial;
        public float activityRemaining;
        public bool didGroundActivity;
        public float cruisePhase, cruiseRadiusFactor;
        public HeronCruisePath.WanderState wander;
    }

    private const float Epsilon = 0.000001f;
    private bool continuousFlightActive;
    private bool naturalCruiseActive;
    private PortalFlockAdapter portalAdapter;
    private Bird[] birds;
    private Vector3[] oldPositions, oldVelocities, nextPositions, nextVelocities;
    private System.Random random;
    private readonly Collider[] overlapBuffer = new Collider[8];

    private void Start()
    {
        if (蒼鷺Prefab == null) 蒼鷺Prefab = Resources.Load<GameObject>("鳥類/備用模型/GreyHeron_Fly_Loop");
        if (蒼鷺Prefab == null)
        {
            Debug.LogError("找不到蒼鷺 Prefab。請指定 Inspector，或放入 Assets/Resources/鳥類/備用模型/GreyHeron_Fly_Loop.prefab。", this);
            enabled = false;
            return;
        }
        // A group prefab here would recursively spawn groups until memory runs out.
        if (蒼鷺Prefab.GetComponentInChildren<蒼鷺_路徑>(true) != null)
        {
            Debug.LogError("蒼鷺 Prefab 必須指定 GreyHeron_Fly_Loop 單隻模型，不能指定蒼鷺群體。", this);
            enabled = false;
            return;
        }
        portalAdapter = GetComponentInParent<PortalFlockAdapter>();
        continuousFlightActive = 持續巡飛;
        naturalCruiseActive = 自然隨機巡飛;
        if (continuousFlightActive)
        {
            InitializeContinuousFlight();
            return;
        }
        if (LandingPoints == null || LandingPoints.Length == 0) CreateAutomaticNodes();
        int usable = 0;
        foreach (活動節點 node in LandingPoints)
            if (node != null && node.位置 != null && node.類型 != 節點類型.空中引導) usable++;
        if (usable < 2)
        {
            Debug.LogError("蒼鷺需要至少兩個有效的水岸、淺水或休息節點。", this);
            enabled = false;
            return;
        }
        random = new System.Random(GetInstanceID());
        int totalCapacity = 0;
        for (int i = 0; i < LandingPoints.Length; i++)
            if (IsLandingNode(i)) totalCapacity += Capacity(i);
        int count = Mathf.Min(Mathf.Max(1, 個體數量), totalCapacity);
        if (count < 個體數量)
            Debug.LogWarning("可停留節點的總容量不足，已減少蒼鷺生成數量。", this);
        birds = new Bird[count];
        oldPositions = new Vector3[count]; oldVelocities = new Vector3[count];
        nextPositions = new Vector3[count]; nextVelocities = new Vector3[count];
        int landingOrdinal = 0, usedAtNode = 0;
        for (int i = 0; i < count; i++)
        {
            int node = NthLandingNode(landingOrdinal % usable);
            int slot = usedAtNode;
            usedAtNode++;
            if (usedAtNode >= Capacity(node)) { landingOrdinal++; usedAtNode = 0; }
            Bird b = new Bird { number = i + 1, currentNode = node, currentSlot = slot,
                speedFactor = 1f + Range(-個體速度差異, 個體速度差異),
                heightBias = Range(-個體高度差異, 個體高度差異) };
            b.position = GroundPosition(b, false);
            b.state = i % 3 == 0 ? 活動狀態.Cruising :
                i % 3 == 1 ? 活動狀態.Standing : 活動狀態.Takeoff;
            if (b.state == 活動狀態.Takeoff) b.stateTime = Range(-0.6f, 0f);
            b.dwellInitial = Range(MinStandingTime, MaxStandingTime);
            b.dwellRemaining = b.dwellInitial * Range(0.55f, 1.1f);
            birds[i] = b;
        }
        for (int i = 0; i < count; i++)
        {
            Bird b = birds[i];
            if (b.state != 活動狀態.Standing)
            {
                AssignDestination(b);
                if (b.targetNode < 0) b.state = 活動狀態.Standing;
                else b.waypointNode = ChooseAirWaypoint(b);
            }
            if (b.state == 活動狀態.Cruising)
            {
                Vector3 origin = GroundPosition(b, false), destination = GroundPosition(b, true);
                b.position = ClampToBounds(Vector3.Lerp(origin, destination, 0.25f) + Vector3.up * FlightHeight);
                b.velocity = SafeDirection(destination - origin, Vector3.right) * BirdCruiseSpeed(b);
            }
            Spawn(b);
            SetAnimation(b);
        }
    }

    private float CruisePortalFactor()
    {
        // Keep the above-island range in metres. Compress it further in the
        // small inside slot so birds still fit through the portal window.
        if (portalAdapter == null) return 1f;
        float ratio = Mathf.Clamp01(portalAdapter.AreaScale / 0.24f);
        return Mathf.Max(0.001f, ratio * ratio);
    }

    private Vector3 ContinuousPosition(Bird b, float factor)
    {
        if (naturalCruiseActive && b.wander != null)
            return HeronCruisePath.WanderPosition(b.wander,
                Mathf.Max(0.005f, 巡飛半徑) * factor, 巡飛高度 * factor,
                巡飛高度起伏 * factor, transform.lossyScale);
        float height = 巡飛高度 + Mathf.Sin(b.cruisePhase * 2f + b.number) * 巡飛高度起伏;
        return HeronCruisePath.Position(b.cruisePhase,
            Mathf.Max(0.005f, 巡飛半徑) * b.cruiseRadiusFactor * factor,
            Mathf.Max(0.001f, height) * factor, transform.lossyScale);
    }

    private void InitializeContinuousFlight()
    {
        random = new System.Random(GetInstanceID());
        int count = Mathf.Max(1, 個體數量);
        birds = new Bird[count];
        oldPositions = new Vector3[count]; oldVelocities = new Vector3[count];
        nextPositions = new Vector3[count]; nextVelocities = new Vector3[count];
        float factor = CruisePortalFactor();
        for (int i = 0; i < count; i++)
        {
            var b = new Bird { number = i + 1, state = 活動狀態.Cruising,
                speedFactor = 1f + Range(-個體速度差異, 個體速度差異),
                cruisePhase = i * Mathf.PI * 2f / count,
                cruiseRadiusFactor = Range(0.8f, 1f) };
            if (naturalCruiseActive) b.wander = new HeronCruisePath.WanderState(random.Next());
            b.position = ContinuousPosition(b, factor);
            float initialPhase = b.cruisePhase;
            b.cruisePhase += 0.01f;
            b.velocity = ContinuousPosition(b, factor) - b.position;
            b.cruisePhase = initialPhase;
            if (b.wander != null)
                b.velocity = HeronCruisePath.LocalPosition(Mathf.Cos(b.wander.Heading), 0f,
                    Mathf.Sin(b.wander.Heading), transform.lossyScale);
            birds[i] = b;
            Spawn(b);
            SetAnimation(b);
        }
    }

    private void StepContinuousFlight(int index, float dt)
    {
        Bird b = birds[index];
        float factor = CruisePortalFactor();
        float radius = Mathf.Max(0.005f, 巡飛半徑) * b.cruiseRadiusFactor * factor;
        float speed = Mathf.Max(0.001f, 持續巡飛速度) * b.speedFactor * factor;
        if (naturalCruiseActive && b.wander != null)
            HeronCruisePath.Wander(b.wander, dt, Mathf.Max(0.005f, 巡飛半徑),
                Mathf.Max(0.001f, 持續巡飛速度) * b.speedFactor,
                Mathf.Max(1f, RotationSpeed), 巡飛速度起伏, 隨機換點秒數.x, 隨機換點秒數.y);
        else b.cruisePhase = HeronCruisePath.Advance(b.cruisePhase, dt, speed, radius);
        nextPositions[index] = ContinuousPosition(b, factor);
        nextVelocities[index] = (nextPositions[index] - oldPositions[index]) / dt;
    }

    private void CreateAutomaticNodes()
    {
        Vector3[] layout = {
            new Vector3(-1.45f, 0f, -0.8f), new Vector3(1.3f, -0.03f, -0.8f),
            new Vector3(1.45f, 0f, 0.78f), new Vector3(-1.25f, -0.03f, 0.95f),
            new Vector3(0.1f, 0f, -1.08f), new Vector3(0.05f, 0.92f, 0.05f) };
        LandingPoints = new 活動節點[layout.Length];
        for (int i = 0; i < layout.Length; i++)
        {
            GameObject marker = new GameObject("自動濕地節點_" + (i + 1));
            marker.transform.SetParent(transform, false);
            marker.transform.localPosition = layout[i];
            LandingPoints[i] = new 活動節點 { 位置 = marker.transform,
                類型 = i == 0 || i == 2 ? 節點類型.水岸 :
                    i == 5 ? 節點類型.空中引導 : i == 4 ? 節點類型.休息 : 節點類型.淺水 };
        }
    }

    private void Spawn(Bird b)
    {
        GameObject root = new GameObject("蒼鷺_" + b.number + " [" + b.state + "]");
        b.root = root.transform;
        b.root.SetParent(transform, false);
        b.root.localPosition = b.position;
        b.root.localRotation = Facing(b.velocity.sqrMagnitude > Epsilon ? b.velocity : Vector3.right);
        b.bankPivot = new GameObject("BankPivot_側傾").transform;
        b.bankPivot.SetParent(b.root, false);
        GameObject visual = Instantiate(蒼鷺Prefab, b.bankPivot, false);
        visual.name = 蒼鷺Prefab.name;
        visual.transform.localPosition = Vector3.zero;
        if (自動匹配模型翼展) MatchSpan(visual);
        visual.transform.localScale *= Mathf.Max(0.01f, 額外模型倍率);
        b.animators = visual.GetComponentsInChildren<Animator>(true);
        foreach (Animator animator in b.animators) animator.applyRootMotion = false;
        foreach (BirdMove oldMove in visual.GetComponentsInChildren<BirdMove>(true)) oldMove.enabled = false;
    }

    private void MatchSpan(GameObject visual)
    {
        Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
        Bounds bounds = new Bounds(); bool found = false;
        foreach (Renderer renderer in renderers)
        {
            if (!renderer.enabled) continue;
            if (!found) { bounds = renderer.bounds; found = true; }
            else bounds.Encapsulate(renderer.bounds);
        }
        if (!found) return;
        float span = Mathf.Max(bounds.size.x, bounds.size.z);
        if (span > 0.0001f)
            visual.transform.localScale *= Mathf.Clamp(目標模型翼展 / span, 0.01f, 100f);
    }

    private void Update()
    {
        if (birds == null) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0f) return;
        for (int i = 0; i < birds.Length; i++)
        { oldPositions[i] = birds[i].position; oldVelocities[i] = birds[i].velocity; }
        for (int i = 0; i < birds.Length; i++)
        {
            if (continuousFlightActive) StepContinuousFlight(i, dt);
            else Step(i, dt);
        }
        for (int i = 0; i < birds.Length; i++)
        {
            Bird b = birds[i];
            Vector3 before = b.velocity;
            b.position = nextPositions[i]; b.velocity = nextVelocities[i];
            b.root.localPosition = b.position;
            if (b.velocity.sqrMagnitude > Epsilon)
                b.root.localRotation = Quaternion.RotateTowards(b.root.localRotation,
                    Facing(b.velocity), Mathf.Max(1f, RotationSpeed) * dt);
            float turn = before.sqrMagnitude > Epsilon && b.velocity.sqrMagnitude > Epsilon
                ? Vector3.Cross(before.normalized, b.velocity.normalized).y / dt : 0f;
            float bank = 啟用側傾 && IsAirborne(b.state)
                ? Mathf.Clamp(-turn * Mathf.Rad2Deg * 0.15f, -最大側傾角, 最大側傾角) : 0f;
            b.bankPivot.localRotation = Quaternion.Slerp(b.bankPivot.localRotation,
                Quaternion.AngleAxis(bank, Vector3.right), 1f - Mathf.Exp(-4f * dt));
        }
    }

    private void Step(int index, float dt)
    {
        Bird b = birds[index];
        b.stateTime += dt;
        Vector3 p = oldPositions[index], v = oldVelocities[index], next = p, nextV = Vector3.zero;
        if (IsAirborne(b.state) && !TargetAvailable(b))
        {
            AssignDestination(b);
            b.waypointNode = ChooseAirWaypoint(b);
            if (b.targetNode < 0)
            { b.targetNode = b.currentNode; b.targetSlot = b.currentSlot; } // 所有節點滿載時返回原節點。
        }
        switch (b.state)
        {
            case 活動狀態.Takeoff:
                AirMove(index, b, p, v, dt, out next, out nextV);
                if (b.stateTime > 0.4f && next.y >= GroundPosition(b, false).y + FlightHeight * 0.72f)
                    EnterState(b, 活動狀態.Cruising);
                break;
            case 活動狀態.Cruising:
                if (b.waypointNode >= 0)
                {
                    Vector3 towardWaypoint = NodePosition(b.waypointNode) - p;
                    if (towardWaypoint.magnitude < Mathf.Max(0.35f, MinimumTurnRadius * 1.1f) ||
                        (b.stateTime > 2f && towardWaypoint.magnitude < MinimumTurnRadius * 1.8f &&
                         Vector3.Dot(v, towardWaypoint) < 0f)) b.waypointNode = -1;
                }
                if (HorizontalDistance(p, GroundPosition(b, true)) <= Mathf.Max(0.2f, ApproachDistance)
                    && b.waypointNode < 0) EnterState(b, 活動狀態.Approach);
                AirMove(index, b, p, v, dt, out next, out nextV);
                break;
            case 活動狀態.Approach:
                if (Vector3.Distance(p, GroundPosition(b, true)) <
                    Mathf.Max(0.32f, MinimumTurnRadius * 0.75f))
                { EnterState(b, 活動狀態.Landing); Land(b, p, v, dt, out next, out nextV); }
                else AirMove(index, b, p, v, dt, out next, out nextV);
                break;
            case 活動狀態.Landing:
                if (!TargetAvailable(b))
                {
                    AssignDestination(b);
                    if (b.targetNode < 0)
                    { b.targetNode = b.currentNode; b.targetSlot = b.currentSlot; }
                    EnterState(b, 活動狀態.Cruising);
                    AirMove(index, b, p, v, dt, out next, out nextV);
                }
                else Land(b, p, v, dt, out next, out nextV);
                break;
            case 活動狀態.Standing:
                b.dwellRemaining -= dt;
                if (b.dwellRemaining <= 0f)
                {
                    AssignDestination(b);
                    if (b.targetNode >= 0)
                    { b.waypointNode = ChooseAirWaypoint(b); EnterState(b, 活動狀態.Takeoff); }
                    else b.dwellRemaining = 1f; // 暫無空位，稍後重試。
                }
                else if (!b.didGroundActivity && b.dwellRemaining < b.dwellInitial * 0.55f)
                {
                    b.didGroundActivity = true;
                    if (EnableWading && LandingPoints[b.currentNode].類型 == 節點類型.淺水)
                    { b.activityRemaining = Range(2f, 4f); b.wadeTarget = NewWadeTarget(b); EnterState(b, 活動狀態.Wading); }
                    else if (EnableForaging)
                    { b.activityRemaining = Range(1.5f, 3f); EnterState(b, 活動狀態.Foraging); }
                }
                break;
            case 活動狀態.Wading:
                b.dwellRemaining -= dt; b.activityRemaining -= dt;
                next = Vector3.MoveTowards(p, b.wadeTarget, Mathf.Max(0.01f, LandingSpeed * 0.35f) * dt);
                nextV = (next - p) / dt;
                if (Vector3.Distance(next, b.wadeTarget) < 0.015f) b.wadeTarget = NewWadeTarget(b);
                if (b.activityRemaining <= 0f || b.dwellRemaining <= 0f) EnterState(b, 活動狀態.Standing);
                break;
            case 活動狀態.Foraging:
                b.dwellRemaining -= dt; b.activityRemaining -= dt;
                if (b.activityRemaining <= 0f || b.dwellRemaining <= 0f) EnterState(b, 活動狀態.Standing);
                break;
        }
        nextPositions[index] = next; nextVelocities[index] = nextV;
    }

    private void AirMove(int index, Bird b, Vector3 position, Vector3 velocity, float dt,
        out Vector3 next, out Vector3 nextV)
    {
        Vector3 node = GroundPosition(b, true);
        Vector3 target;
        float desiredSpeed;
        if (b.state == 活動狀態.Takeoff)
        {
            Vector3 direction = SafeDirection(node - GroundPosition(b, false), Vector3.right);
            target = GroundPosition(b, false) + direction * 0.55f + Vector3.up * FlightHeight;
            desiredSpeed = Mathf.Max(0.01f, TakeoffSpeed);
        }
        else if (b.state == 活動狀態.Cruising)
        {
            target = b.waypointNode >= 0 ? NodePosition(b.waypointNode) : node + Vector3.up * FlightHeight;
            target.y += b.heightBias;
            desiredSpeed = BirdCruiseSpeed(b);
        }
        else
        {
            target = node;
            float distance = Vector3.Distance(position, node);
            desiredSpeed = Mathf.Lerp(Mathf.Max(0.01f, LandingSpeed), BirdCruiseSpeed(b),
                Mathf.Clamp01(distance / Mathf.Max(0.1f, ApproachDistance)));
        }
        target = ClampToBounds(target);
        Vector3 toTarget = target - position;
        if (velocity.sqrMagnitude > Epsilon && toTarget.sqrMagnitude > Epsilon &&
            Vector3.Dot(velocity.normalized, toTarget.normalized) < -0.72f)
        {
            // 目標落在身後時給一點側向引導，避免純煞車造成無法完成迴轉。
            Vector3 side = Vector3.Cross(Vector3.up, velocity.normalized);
            target = ClampToBounds(target + side * ((index & 1) == 0 ? 1f : -1f)
                * Mathf.Max(0.05f, MinimumTurnRadius));
        }
        float limit = Mathf.Max(0.01f, Acceleration);
        Vector3 sep = Vector3.zero, align = Vector3.zero, group = Vector3.zero;
        int neighbors = 0;
        float nearSq = Mathf.Max(0.01f, 鄰居半徑) * Mathf.Max(0.01f, 鄰居半徑);
        float sepSq = Mathf.Max(0.01f, 分離距離) * Mathf.Max(0.01f, 分離距離);
        for (int j = 0; j < birds.Length; j++)
        {
            if (j == index || !IsAirborne(birds[j].state)) continue;
            Vector3 offset = oldPositions[j] - position;
            float sq = offset.sqrMagnitude;
            if (sq > nearSq) continue;
            neighbors++; align += oldVelocities[j]; group += oldPositions[j];
            if (sq < sepSq)
                sep += sq < Epsilon ? Vector3.right * (index < j ? -1f : 1f)
                    : -offset / Mathf.Max(sq, Epsilon);
        }
        Vector3 separation = sep.sqrMagnitude > Epsilon ? Steer(sep, velocity, desiredSpeed, limit) : Vector3.zero;
        Vector3 alignment = neighbors > 0 && align.sqrMagnitude > Epsilon
            ? Steer(align / neighbors, velocity, desiredSpeed, limit) : Vector3.zero;
        Vector3 cohesion = neighbors > 0
            ? Seek(ClampToBounds(group / neighbors), position, velocity, desiredSpeed, limit) : Vector3.zero;
        Vector3 path = Seek(target, position, velocity, desiredSpeed, limit);
        Vector3 boundary = BoundaryForce(position, b.state, limit);
        Vector3 obstacle = ObstacleForce(position, velocity, limit);
        Vector3 formation = FormationWeight > 0f && index > 0
            ? Seek(FormationTarget(index), position, velocity, desiredSpeed, limit) : Vector3.zero;
        // 碰撞與展示邊界先取得加速度預算；其他力量不得抵銷其方向。
        Vector3 safety = Vector3.ClampMagnitude(separation * SeparationWeight
            + boundary * BoundaryWeight + obstacle * 避障權重, limit);
        Vector3 guidance = alignment * AlignmentWeight + cohesion * CohesionWeight
            + path * PathWeight + formation * FormationWeight;
        if (safety.sqrMagnitude > Epsilon && Vector3.Dot(guidance, safety) < 0f)
            guidance -= Vector3.Project(guidance, safety);
        Vector3 force = safety + Vector3.ClampMagnitude(guidance, Mathf.Max(0f, limit - safety.magnitude));
        IntegrateAir(position, velocity, force, desiredSpeed, b.state, dt, out next, out nextV);
    }

    private void IntegrateAir(Vector3 position, Vector3 velocity, Vector3 force, float desiredSpeed,
        活動狀態 state, float dt, out Vector3 next, out Vector3 nextV)
    {
        float accel = Mathf.Max(0.01f, Acceleration);
        Vector3 raw = velocity + Vector3.ClampMagnitude(force, accel) * dt;
        Vector3 current = SafeDirection(velocity, raw);
        Vector3 wanted = SafeDirection(raw, SafeDirection(force, current));
        float radiusFactor = state == 活動狀態.Approach ? 0.45f :
            state == 活動狀態.Takeoff ? 0.65f : 1f;
        float turnRadians = Mathf.Min(Mathf.Deg2Rad * Mathf.Max(1f, RotationSpeed),
            Mathf.Max(0.01f, velocity.magnitude) /
            Mathf.Max(0.05f, MinimumTurnRadius * radiusFactor)) * dt;
        Vector3 heading = Vector3.RotateTowards(current, wanted, turnRadians, 0f);
        float target = Mathf.Max(0.01f, desiredSpeed);
        float speed = Mathf.MoveTowards(velocity.magnitude, target, accel * dt);
        if (state == 活動狀態.Cruising) speed = Mathf.Max(Mathf.Min(0.12f, target), speed);
        nextV = heading * Mathf.Min(speed, Mathf.Max(target, BirdCruiseSpeedMaximum()));
        next = position + nextV * dt;
        PreventEscape(position, dt, ref next, ref nextV);
    }

    private void Land(Bird b, Vector3 position, Vector3 velocity, float dt,
        out Vector3 next, out Vector3 nextV)
    {
        Vector3 target = GroundPosition(b, true);
        float distance = Vector3.Distance(position, target);
        float speed = Mathf.MoveTowards(velocity.magnitude, Mathf.Max(0.01f, LandingSpeed),
            Mathf.Max(0.01f, Acceleration) * dt);
        next = Vector3.MoveTowards(position, target, Mathf.Max(0.01f, speed) * dt);
        nextV = (next - position) / dt;
        if (Vector3.Distance(next, target) <= 0.012f)
        {
            next = target; nextV = Vector3.zero;
            b.previousNode = b.currentNode;
            b.currentNode = b.targetNode;
            b.currentSlot = b.targetSlot;
            b.targetNode = -1; b.targetSlot = -1; b.waypointNode = -1;
            b.dwellInitial = Range(MinStandingTime, MaxStandingTime);
            b.dwellRemaining = b.dwellInitial;
            b.didGroundActivity = false;
            EnterState(b, 活動狀態.Standing);
        }
    }

    private void EnterState(Bird b, 活動狀態 next)
    {
        if (b.state == next) return;
        b.state = next; b.stateTime = 0f;
        if (b.root != null) b.root.name = "蒼鷺_" + b.number + " [" + next + "]";
        SetAnimation(b);
    }

    private void SetAnimation(Bird b)
    {
        string name = b.state == 活動狀態.Takeoff ? 起飛動畫 :
            b.state == 活動狀態.Cruising ? 飛行動畫 :
            b.state == 活動狀態.Approach || b.state == 活動狀態.Landing ? 降落動畫 :
            b.state == 活動狀態.Standing ? 站立動畫 :
            b.state == 活動狀態.Wading ? 涉水動畫 : 覓食動畫;
        foreach (Animator animator in b.animators)
        {
            if (animator == null || animator.runtimeAnimatorController == null) continue;
            int hash = Animator.StringToHash("Base Layer." + name);
            bool hasState = !string.IsNullOrEmpty(name) && animator.HasState(0, hash);
            if (hasState)
            {
                animator.speed = b.state == 活動狀態.Cruising ? 巡飛振翅倍率 : 1f;
                animator.CrossFade(hash, 0.2f, 0);
            }
            else
            {
                // 現有蒼鷺只有 Fly_Loop；缺少陸上動畫時停住模型動畫，並保留狀態介面。
                animator.speed = b.state == 活動狀態.Cruising ? 巡飛振翅倍率 :
                    b.state == 活動狀態.Takeoff ? 1f :
                    b.state == 活動狀態.Approach ? 巡飛振翅倍率 * 0.7f :
                    b.state == 活動狀態.Landing ? 0.35f : 0f;
            }
        }
    }

    private int ChooseDestination(Bird b)
    {
        float total = 0f;
        float[] weights = new float[LandingPoints.Length];
        Vector3 origin = GroundPosition(b, false);
        for (int i = 0; i < LandingPoints.Length; i++)
        {
            if (!IsLandingNode(i) || i == b.currentNode || NodeUsage(i, b) >= Capacity(i)) continue;
            float distance = HorizontalDistance(origin, NodePosition(i));
            if (distance < 0.2f) continue;
            float weight = Mathf.Clamp(distance, 0.4f, 3f);
            if (i == b.previousNode) weight *= 0.3f;
            weights[i] = weight; total += weight;
        }
        if (total <= Epsilon) return -1;
        float ticket = Range(0f, total);
        for (int i = 0; i < weights.Length; i++)
        { ticket -= weights[i]; if (weights[i] > 0f && ticket <= 0f) return i; }
        for (int i = weights.Length - 1; i >= 0; i--)
            if (weights[i] > 0f) return i;
        return -1;
    }

    private void AssignDestination(Bird b)
    {
        b.targetNode = ChooseDestination(b);
        b.targetSlot = b.targetNode >= 0 ? FindFreeSlot(b.targetNode, b) : -1;
    }

    private int FindFreeSlot(int index, Bird except)
    {
        bool[] taken = new bool[Capacity(index)];
        foreach (Bird other in birds)
        {
            if (other == null || other == except) continue;
            if (other.targetNode == index && other.targetSlot >= 0 && other.targetSlot < taken.Length)
                taken[other.targetSlot] = true;
            if (((!IsAirborne(other.state) && other.currentNode == index) ||
                 (other.state == 活動狀態.Takeoff && other.currentNode == index)) &&
                other.currentSlot >= 0 && other.currentSlot < taken.Length)
                taken[other.currentSlot] = true;
        }
        for (int i = 0; i < taken.Length; i++) if (!taken[i]) return i;
        return 0;
    }

    private bool TargetAvailable(Bird b)
    {
        return IsLandingNode(b.targetNode) &&
            (b.targetNode == b.currentNode ||
             (b.targetSlot >= 0 && b.targetSlot < Capacity(b.targetNode) &&
              NodeUsage(b.targetNode, b) < Capacity(b.targetNode)));
    }

    private int ChooseAirWaypoint(Bird b)
    {
        if (b.targetNode < 0 || Range(0f, 1f) > 使用空中引導點機率) return -1;
        Vector3 from = GroundPosition(b, false), to = GroundPosition(b, true);
        int selected = -1; float best = float.PositiveInfinity;
        for (int i = 0; i < LandingPoints.Length; i++)
        {
            if (LandingPoints[i] == null || LandingPoints[i].位置 == null ||
                LandingPoints[i].類型 != 節點類型.空中引導) continue;
            Vector3 waypoint = NodePosition(i);
            float length = Vector3.Distance(from, waypoint) + Vector3.Distance(waypoint, to);
            if (length < best && length < Vector3.Distance(from, to) * 1.8f)
            { best = length; selected = i; }
        }
        return selected;
    }

    private int NodeUsage(int index, Bird except)
    {
        int used = 0;
        if (birds == null) return used;
        foreach (Bird other in birds)
        {
            if (other == null || other == except) continue;
            if (other.targetNode == index ||
                (!IsAirborne(other.state) && other.currentNode == index) ||
                (other.state == 活動狀態.Takeoff && other.currentNode == index)) used++;
        }
        return used;
    }

    private int Capacity(int index)
    { return Mathf.Max(1, LandingPoints[index].容量 > 0 ? LandingPoints[index].容量 : LandingPointCapacity); }
    private bool IsLandingNode(int index)
    { return index >= 0 && index < LandingPoints.Length && LandingPoints[index] != null &&
        LandingPoints[index].位置 != null && LandingPoints[index].類型 != 節點類型.空中引導; }
    private int NthLandingNode(int ordinal)
    {
        for (int i = 0; i < LandingPoints.Length; i++)
            if (IsLandingNode(i) && ordinal-- == 0) return i;
        return 0;
    }
    private Vector3 NodePosition(int index)
    {
        if (index < 0 || index >= LandingPoints.Length || LandingPoints[index] == null ||
            LandingPoints[index].位置 == null) return ClampToBounds(範圍中心偏移);
        return ClampToBounds(transform.InverseTransformPoint(LandingPoints[index].位置.position));
    }
    private Vector3 GroundPosition(Bird b, bool destination)
    {
        int index = destination ? b.targetNode : b.currentNode;
        Vector3 center = NodePosition(index);
        if (!IsLandingNode(index) || Capacity(index) <= 1) return center;
        int count = Capacity(index), slot = destination ? b.targetSlot : b.currentSlot;
        float radius = Mathf.Min(0.44f, Mathf.Max(0.01f, 分離距離) /
            (2f * Mathf.Sin(Mathf.PI / count)));
        float angle = (slot + 0.5f) * Mathf.PI * 2f / count;
        return ClampToBounds(center + new Vector3(Mathf.Cos(angle) * radius,
            0f, Mathf.Sin(angle) * radius));
    }
    private Vector3 NewWadeTarget(Bird b)
    {
        Vector2 offset = UnityEngine.Random.insideUnitCircle * Mathf.Max(0.01f, 涉水活動半徑);
        return ClampToBounds(GroundPosition(b, false) + new Vector3(offset.x, 0f, offset.y));
    }

    private Vector3 FormationTarget(int index)
    {
        Vector3 forward = SafeDirection(oldVelocities[0], Vector3.right);
        Vector3 left = Vector3.Cross(Vector3.up, forward).normalized;
        int row = (index + 1) / 2, side = index % 2 == 1 ? -1 : 1;
        return ClampToBounds(oldPositions[0] - forward * (row * 0.55f)
            + left * (side * row * 0.38f));
    }

    private Vector3 BoundaryForce(Vector3 position, 活動狀態 state, float limit)
    {
        Vector3 e = PositiveExtents(), d = position - 範圍中心偏移;
        float edge = Mathf.Clamp(邊界預警比例, 0.1f, 0.95f);
        Vector3 force = Vector3.zero;
        for (int axis = 0; axis < 3; axis++)
        {
            if (axis == 1 && (state == 活動狀態.Takeoff || state == 活動狀態.Approach ||
                state == 活動狀態.Landing) && d.y < 0f) continue;
            float amount = Mathf.Clamp01((Mathf.Abs(d[axis]) / e[axis] - edge) / (1f - edge));
            force[axis] = -Mathf.Sign(d[axis]) * amount * amount * limit;
        }
        if (state == 活動狀態.Cruising && position.y < FlightHeight * 0.75f)
            force.y += limit * Mathf.Clamp01((FlightHeight * 0.75f - position.y) / Mathf.Max(0.1f, FlightHeight));
        return Vector3.ClampMagnitude(force, limit);
    }

    private Vector3 ObstacleForce(Vector3 position, Vector3 velocity, float limit)
    {
        if (!啟用避障 || 障礙物圖層.value == 0 || velocity.sqrMagnitude < Epsilon)
            return Vector3.zero;
        Vector3 origin = transform.TransformPoint(position);
        Vector3 direction = transform.TransformDirection(velocity.normalized);
        float scale = Mathf.Max(0.001f, transform.lossyScale.magnitude / Mathf.Sqrt(3f));
        float radius = Mathf.Max(0.01f, 探測球半徑) * scale;
        int overlaps = Physics.OverlapSphereNonAlloc(origin, radius, overlapBuffer,
            障礙物圖層.value, QueryTriggerInteraction.Ignore);
        if (overlaps > 0)
        {
            Vector3 escape = origin - overlapBuffer[0].bounds.center;
            for (int i = 0; i < overlaps; i++) overlapBuffer[i] = null;
            return SafeDirection(transform.InverseTransformDirection(escape), -velocity) * limit;
        }
        RaycastHit hit;
        if (!Physics.SphereCast(origin, radius, direction, out hit,
            Mathf.Max(0.05f, 探測距離) * scale, 障礙物圖層.value,
            QueryTriggerInteraction.Ignore)) return Vector3.zero;
        Vector3 away = transform.InverseTransformDirection(hit.normal);
        if (away.sqrMagnitude < Epsilon || Vector3.Dot(away, velocity) > 0.8f)
            away = Vector3.Cross(Vector3.up, velocity);
        return SafeDirection(away, -velocity) * limit;
    }

    private void PreventEscape(Vector3 position, float dt, ref Vector3 candidate, ref Vector3 velocity)
    {
        Vector3 min = 範圍中心偏移 - PositiveExtents(), max = 範圍中心偏移 + PositiveExtents();
        for (int axis = 0; axis < 3; axis++)
        {
            if (candidate[axis] < min[axis] && velocity[axis] < 0f)
            { velocity[axis] = (min[axis] - position[axis]) / dt; candidate[axis] = min[axis]; }
            else if (candidate[axis] > max[axis] && velocity[axis] > 0f)
            { velocity[axis] = (max[axis] - position[axis]) / dt; candidate[axis] = max[axis]; }
        }
    }

    private Vector3 PositiveExtents()
    { return new Vector3(Mathf.Max(0.1f, Mathf.Abs(範圍半徑.x)),
        Mathf.Max(0.1f, Mathf.Abs(範圍半徑.y)), Mathf.Max(0.1f, Mathf.Abs(範圍半徑.z))); }
    private Vector3 ClampToBounds(Vector3 p)
    {
        Vector3 low = 範圍中心偏移 - PositiveExtents(), high = 範圍中心偏移 + PositiveExtents();
        return new Vector3(Mathf.Clamp(p.x, low.x, high.x),
            Mathf.Clamp(p.y, low.y, high.y), Mathf.Clamp(p.z, low.z, high.z));
    }
    private float BirdCruiseSpeed(Bird b)
    { return Mathf.Max(0.01f, CruiseSpeed * b.speedFactor); }
    private float BirdCruiseSpeedMaximum()
    { return Mathf.Max(CruiseSpeed, TakeoffSpeed, LandingSpeed) * 1.25f; }
    private float Range(float low, float high)
    { return Mathf.Lerp(Mathf.Min(low, high), Mathf.Max(low, high), (float)random.NextDouble()); }
    private static float HorizontalDistance(Vector3 a, Vector3 b)
    { a.y = b.y = 0f; return Vector3.Distance(a, b); }
    private static bool IsAirborne(活動狀態 state)
    { return state == 活動狀態.Takeoff || state == 活動狀態.Cruising || state == 活動狀態.Approach; }
    private static Vector3 SafeDirection(Vector3 value, Vector3 fallback)
    { return value.sqrMagnitude > Epsilon ? value.normalized :
        fallback.sqrMagnitude > Epsilon ? fallback.normalized : Vector3.right; }
    private static Vector3 Steer(Vector3 desired, Vector3 velocity, float speed, float limit)
    { return desired.sqrMagnitude > Epsilon
        ? Vector3.ClampMagnitude(desired.normalized * speed - velocity, limit) : Vector3.zero; }
    private static Vector3 Seek(Vector3 target, Vector3 position, Vector3 velocity, float speed, float limit)
    { return Steer(target - position, velocity, speed, limit); }
    private Quaternion Facing(Vector3 velocity)
    {
        Vector3 direction = SafeDirection(velocity, Vector3.right);
        Vector3 up = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.98f ? Vector3.forward : Vector3.up;
        return Quaternion.LookRotation(direction, up) * Quaternion.Euler(模型朝向補償Euler);
    }

    private void OnDrawGizmosSelected()
    {
        if (持續巡飛)
        {
            Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
            Gizmos.color = new Color(0.35f, 0.75f, 1f, 0.75f);
            Gizmos.DrawWireSphere(Vector3.up * 巡飛高度, 巡飛半徑);
            Gizmos.matrix = Matrix4x4.identity;
            return;
        }
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.35f, 0.75f, 1f, 0.75f);
        Gizmos.DrawWireCube(範圍中心偏移, PositiveExtents() * 2f);
        Gizmos.matrix = Matrix4x4.identity;
        if (LandingPoints == null || LandingPoints.Length == 0) return;
        foreach (活動節點 node in LandingPoints)
        {
            if (node == null || node.位置 == null) continue;
            Gizmos.color = node.類型 == 節點類型.空中引導 ? Color.cyan :
                node.類型 == 節點類型.淺水 ? Color.blue :
                node.類型 == 節點類型.水岸 ? Color.yellow : Color.green;
            Gizmos.DrawSphere(node.位置.position, 0.045f);
        }
    }
}
