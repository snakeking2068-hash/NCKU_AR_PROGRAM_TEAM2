using System;
using UnityEngine;

/// <summary>
/// 每隊各自平滑巡飛，鳥隻透過柔性人字引導與 Boids 維持群聚；可切回原本的封閉廊道。
/// 只移動外層物件；Prefab Animator 繼續播放原有振翅動畫。
/// 路徑與鳥群座標皆相對本物件，適合放在 AR 錨點下。
/// </summary>
[DisallowMultipleComponent]
public class 黑面琵鷺_路線 : MonoBehaviour
{
    public enum 飛行階段 { StraightFlight, TurningFlight, Reformation }

    [Header("鳥群與模型（Prefab 留空時自動從 Resources 載入）")]
    [SerializeField] private GameObject 黑面琵鷺;
    [Tooltip("舊模式的鳥數；穩定人字編隊模式每隊固定 11 隻。")]
    [SerializeField, Min(1)] private int 鳥隻數量 = 11;
    [SerializeField] private bool 自動匹配模型翼展 = true;
    [SerializeField, Min(0.01f)] private float 目標模型翼展 = 0.34f;
    [SerializeField, Min(0.01f)] private float 額外模型倍率 = 1f;

    [Header("多隊穩定人字編隊（停止 Play 後設定）")]
    [Tooltip("每隊固定 11 隻並保留 V 隊形引導；搭配自然群聚編隊時允許局部偏移。") ]
    [SerializeField] private bool 穩定人字編隊 = true;
    [Tooltip("同一張卡一次生成幾隊，每隊 11 隻；改動後重新 Play。")]
    [SerializeField, Range(1, 6)] private int 隊伍數量 = 1;
    [Tooltip("關閉『以隊形尺寸控制間距』時，才以翼展倍率決定間距。")]
    [SerializeField, Range(1.1f, 3f)] private float 翼展間距倍率 = 1.35f;
    [Tooltip("相鄰隊伍的實際高度差，單位為公尺。")]
    [SerializeField, Min(0.001f)] private float 隊伍高度間隔 = 0.015f;

    [Header("緊湊隊形尺寸（實際公尺，重新 Play 後生效）")]
    [SerializeField] private bool 以隊形尺寸控制間距 = true;
    [Tooltip("左右最外側鳥隻的中心距；整隊外觀寬度還需加上單隻翼展。")]
    [SerializeField, Min(0.04f)] private float 隊形寬度 = 0.10f;
    [Tooltip("領頭鳥至最後一排的中心距；每隊仍固定 11 隻。")]
    [SerializeField, Min(0.03f)] private float 隊形長度 = 0.07f;

    [Header("隊伍內自然群聚（Boids，重新 Play 後生效）")]
    [Tooltip("保留每隊 11 隻與路徑引導，加入局部分離、對齊、凝聚及平滑擾動。")]
    [SerializeField] private bool 自然群聚編隊 = true;
    [Tooltip("每隻鳥可偏離引導位置的最大實際距離；0.006 = 6mm。")]
    [SerializeField, Range(0f, 0.015f)] private float 隊形鬆動幅度 = 0.006f;
    [SerializeField, Min(0.005f)] private float 群聚鄰居距離 = 0.035f;
    [SerializeField, Min(0.002f)] private float 個體避讓距離 = 0.010f;

    [Header("各隊獨立巡飛（停止 Play 後設定）")]
    [Tooltip("各隊各自選擇目標與方向；關閉才沿原本的固定廊道繞行。需保留穩定人字編隊。")]
    [SerializeField] private bool 各隊獨立巡飛 = true;
    [Tooltip("領頭鳥相對群體原點的活動半徑，單位公尺；翼側與後方鳥隻會超出此半徑。")]
    [SerializeField, Min(0.04f)] private float 隊伍活動半徑 = 0.16f;
    [Tooltip("實際公尺／秒，各隊另外有小幅速度差。")]
    [SerializeField, Min(0.001f)] private float 隊伍巡飛速度 = 0.018f;
    [SerializeField] private Vector2 隊伍換向間隔 = new Vector2(4f, 9f);
    [SerializeField, Range(15f, 100f)] private float 隊伍轉向速度 = 55f;

    [Header("原本的封閉廊道（關閉各隊獨立巡飛才使用）")]
    [SerializeField, Min(0.25f)] private float 路徑半長X = 3.5f;
    [SerializeField, Min(0.25f)] private float 路徑半長Z = 2.6f;
    [SerializeField, Min(0.1f)] private float 轉彎半徑 = 1.4f;
    [SerializeField] private float 飛行中心高度 = 1.2f;
    [SerializeField, Min(0.05f)] private float 廊道半寬 = 1.7f;
    [SerializeField, Min(0.05f)] private float 廊道半高 = 0.45f;
    [SerializeField, Min(0.05f)] private float 前瞻距離 = 0.55f;
    [SerializeField, Range(0.1f, 0.95f)] private float 邊界預警比例 = 0.7f;
    [SerializeField] private Vector3 展示範圍半徑 = new Vector3(5.4f, 0.6f, 4.5f);

    [Header("人字形編隊（預設領頭鳥加左右各五隻）")]
    [SerializeField, Min(0.05f)] private float 同翼前後間距 = 0.4f;
    [SerializeField, Min(0.05f)] private float 同翼左右間距 = 0.28f;
    [SerializeField, Min(0f)] private float 編隊微小偏差 = 0.035f;
    [SerializeField, Min(0.01f)] private float 近目標容許距離 = 0.16f;
    [SerializeField, Min(0.01f)] private float 遠目標距離 = 0.9f;
    [SerializeField, Range(0.1f, 1f)] private float 彎道編隊比例 = 0.48f;
    [SerializeField, Range(1f, 3f)] private float 彎道分離比例 = 1.5f;
    [SerializeField, Range(0f, 0.5f)] private float 領頭鳥群體影響 = 0.15f;
    [SerializeField] private 飛行階段 目前階段 = 飛行階段.StraightFlight;

    [Header("六種力量（播放中可獨立調整）")]
    [SerializeField, Min(0f)] private float Separation分離權重 = 2.2f;
    [SerializeField, Min(0f)] private float Alignment對齊權重 = 0.8f;
    [SerializeField, Min(0f)] private float Cohesion凝聚權重 = 0.12f;
    [SerializeField, Min(0f)] private float PathFollowing路徑權重 = 1.8f;
    [SerializeField, Min(0f)] private float BoundarySteering邊界權重 = 2.8f;
    [SerializeField, Min(0f)] private float FormationSeeking編隊權重 = 2.4f;
    [SerializeField, Min(0.01f)] private float 鄰居半徑 = 0.85f;
    [SerializeField, Min(0.01f)] private float 分離距離 = 0.35f;

    [Header("速度、轉向與自然飛行")]
    [SerializeField, Min(0.01f)] private float 基本速度 = 0.65f;
    [SerializeField, Min(0.01f)] private float 最低速度 = 0.35f;
    [SerializeField, Min(0.01f)] private float 最高速度 = 1.0f;
    [SerializeField, Min(0.01f)] private float 最大轉向力 = 1.0f;
    [SerializeField, Min(0.01f)] private float 最大合力 = 1.4f;
    [SerializeField, Min(1f)] private float 最大旋轉角速度 = 220f;
    [SerializeField] private bool 啟用速度差異 = true;
    [SerializeField, Range(0f, 0.25f)] private float 速度差異比例 = 0.08f;
    [SerializeField] private bool 啟用高度差異 = true;
    [SerializeField, Min(0f)] private float 高度差異 = 0.04f;
    [SerializeField] private bool 啟用轉彎側傾 = true;
    [SerializeField, Range(0f, 35f)] private float 最大側傾角 = 13f;
    [SerializeField] private bool 啟用連續擾動 = true;
    [SerializeField, Min(0f)] private float 擾動強度 = 0.025f;
    [SerializeField, Min(0.01f)] private float 擾動頻率 = 0.32f;

    private sealed class Bird
    {
        public Transform root, bankPivot;
        public Vector3 position, velocity;
        public float speedFactor, heightBias, lateralBias, longitudinalBias, noiseSeed;
        public Vector3 flockOffset, flockRelativeVelocity;
    }

    private const float Epsilon = 0.000001f;
    private const int PathSamples = 192;
    private bool stableFormationActive;
    private bool naturalFormationActive;
    private bool independentTeamsActive;
    private HeronCruisePath.WanderState[] teamWander;
    private float[] teamSpeedFactors;
    private float teamFlightRadius, teamFlightSpeed, teamTurnSpeed;
    private Vector2 teamRetargetSeconds;
    private Vector3[] stableSlots, previousSlotMeters, slotVelocitiesMeters, boidPositionsMeters, boidVelocitiesMeters;
    private int activeTeams;
    private float stableFrontGap, stableSideGap, stableHeightGap;
    private Vector3 initialLayoutScale;
    private PortalFlockAdapter portalAdapter;
    private Bird[] birds;
    private Vector3[] oldPositions, oldVelocities, newPositions, newVelocities, samples;
    private float hx, hz, radius, sx, sz, quarter, length;
    private float leaderArc, turnBlend, formationRelax;

    private bool mobileRendering;
    private float cardPatrolRadius;

    /// <summary>Called on the spawned instance before Start; the source prefab stays unchanged.</summary>
    internal void ConfigureMobileFlock(int maxTeams, float cardPatrolRadius)
    {
        if (birds != null) return;
        mobileRendering = true;
        this.cardPatrolRadius = Mathf.Max(0f, cardPatrolRadius);
        int limit = Mathf.Clamp(maxTeams, 1, 6);
        隊伍數量 = Mathf.Clamp(隊伍數量, 1, limit);
        鳥隻數量 = Mathf.Clamp(鳥隻數量, 1, limit * SpoonbillFormationLayout.BirdsPerTeam);
    }

    private void Start()
    {
        if (黑面琵鷺 == null) 黑面琵鷺 = Resources.Load<GameObject>("鳥類/備用模型/Spoonbill_Fly_Loop");
        if (黑面琵鷺 == null)
        {
            Debug.LogError("找不到黑面琵鷺 Prefab。請指定 Inspector，或放入 Assets/Resources/鳥類/備用模型/Spoonbill_Fly_Loop.prefab。", this);
            enabled = false;
            return;
        }
        if (黑面琵鷺.GetComponentInChildren<黑面琵鷺_路線>(true) != null)
        {
            Debug.LogError("黑面琵鷺模型必須指定 Spoonbill_Fly_Loop 單隻模型，不能指定群體 Prefab。", this);
            enabled = false;
            return;
        }
        BuildPath();
        stableFormationActive = 穩定人字編隊;
        if (stableFormationActive)
        {
            InitializeStableTeams();
            return;
        }
        int count = Mathf.Max(1, 鳥隻數量);
        if ((count / 2) * 同翼左右間距 > 廊道半寬 * 0.85f)
            Debug.LogWarning("人字形比廊道寬；執行時會自動壓縮橫向間距。", this);
        birds = new Bird[count];
        oldPositions = new Vector3[count]; oldVelocities = new Vector3[count];
        newPositions = new Vector3[count]; newVelocities = new Vector3[count];
        System.Random random = new System.Random(GetInstanceID());
        leaderArc = sx * 0.5f; // 初始位於直線中央，先呈現完整人字形。
        for (int i = 0; i < count; i++)
        {
            Bird b = new Bird();
            b.speedFactor = 1f + RandomSigned(random) * 速度差異比例;
            b.heightBias = RandomSigned(random) * Mathf.Min(高度差異, 廊道半高 * 0.4f);
            b.lateralBias = RandomSigned(random) * 編隊微小偏差;
            b.longitudinalBias = RandomSigned(random) * 編隊微小偏差;
            b.noiseSeed = (float)random.NextDouble() * 1000f;
            int row = (i + 1) / 2, side = i % 2 == 1 ? -1 : 1;
            Vector3 point, tangent; float curvature;
            SamplePath(leaderArc - row * 同翼前後間距 + b.longitudinalBias,
                out point, out tangent, out curvature);
            b.position = ClampToDisplay(point + (i == 0 ? Vector3.zero :
                Lateral(tangent) * (side * row * 同翼左右間距 + b.lateralBias)
                + Vector3.up * (啟用高度差異 ? b.heightBias : 0f)));
            b.velocity = tangent * CruiseSpeed(b);
            Spawn(i, b);
            birds[i] = b;
        }
    }

    private void InitializeStableTeams()
    {
        activeTeams = Mathf.Clamp(隊伍數量, 1, 6);
        naturalFormationActive = 自然群聚編隊;
        independentTeamsActive = 各隊獨立巡飛;
        teamFlightRadius = Mathf.Max(0.04f, 隊伍活動半徑);
        teamFlightSpeed = Mathf.Max(0.001f, 隊伍巡飛速度);
        teamTurnSpeed = Mathf.Clamp(隊伍轉向速度, 15f, 100f);
        teamRetargetSeconds = 隊伍換向間隔;
        initialLayoutScale = transform.lossyScale;
        portalAdapter = GetComponentInParent<PortalFlockAdapter>();
        int count = activeTeams * SpoonbillFormationLayout.BirdsPerTeam;
        birds = new Bird[count];
        oldPositions = new Vector3[count]; oldVelocities = new Vector3[count];
        newPositions = new Vector3[count]; newVelocities = new Vector3[count];
        stableSlots = new Vector3[count]; previousSlotMeters = new Vector3[count];
        slotVelocitiesMeters = new Vector3[count]; boidPositionsMeters = new Vector3[count]; boidVelocitiesMeters = new Vector3[count];
        var random = new System.Random(GetInstanceID());
        if (independentTeamsActive)
        {
            // Reuse the bounded, continuous target steering already used by herons.
            // Every squad has its own RNG, heading, target clock and speed.
            teamWander = new HeronCruisePath.WanderState[activeTeams];
            teamSpeedFactors = new float[activeTeams];
            for (int team = 0; team < activeTeams; team++)
            {
                teamWander[team] = new HeronCruisePath.WanderState(random.Next());
                teamSpeedFactors[team] = 0.92f + (float)random.NextDouble() * 0.16f;
            }
        }
        float worldSpan = 0f;
        for (int i = 0; i < count; i++)
        {
            var b = new Bird { speedFactor = 1f + RandomSigned(random) * 速度差異比例,
                noiseSeed = (float)random.NextDouble() * 100f,
                heightBias = RandomSigned(random) * Mathf.Min(高度差異, 廊道半高 * 0.4f),
                lateralBias = RandomSigned(random) * 編隊微小偏差,
                longitudinalBias = RandomSigned(random) * 編隊微小偏差,
                velocity = Vector3.left * Mathf.Max(0.01f, 基本速度) };
            birds[i] = b;
            Spawn(i, b);
            int slot = i % SpoonbillFormationLayout.BirdsPerTeam;
            string role = slot == 0 ? "領頭鳥" : (slot % 2 == 1 ? "左翼_" : "右翼_") + ((slot + 1) / 2);
            b.root.name = "黑面琵鷺_第" + (i / SpoonbillFormationLayout.BirdsPerTeam + 1) + "隊_" + role;
            // Measure once after model normalization, including non-normalized models.
            Bounds modelBounds = new Bounds();
            bool hasBounds = false;
            foreach (Renderer renderer in b.root.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled) continue;
                if (!hasBounds) { modelBounds = renderer.bounds; hasBounds = true; }
                else modelBounds.Encapsulate(renderer.bounds);
            }
            if (hasBounds) worldSpan = Mathf.Max(worldSpan, modelBounds.size.x, modelBounds.size.z);
        }
        if (worldSpan < 0.001f) worldSpan = Mathf.Max(0.001f, 目標模型翼展 * 額外模型倍率);
        float horizontalScale = Mathf.Max(0.00001f, Mathf.Min(Mathf.Abs(initialLayoutScale.x), Mathf.Abs(initialLayoutScale.z)));
        if (以隊形尺寸控制間距)
        {
            // Five rows behind the leader, five lateral steps to each side.
            // This deliberately permits staggered wings instead of requiring
            // a full wingspan in both directions for every slot.
            stableFrontGap = SpoonbillFormationLayout.CompactGap(隊形長度, 5, horizontalScale);
            stableSideGap = SpoonbillFormationLayout.CompactGap(隊形寬度, 10, horizontalScale);
        }
        else
        {
            stableFrontGap = SpoonbillFormationLayout.RequiredGap(同翼前後間距, worldSpan, horizontalScale, 翼展間距倍率);
            stableSideGap = SpoonbillFormationLayout.RequiredGap(同翼左右間距, worldSpan, horizontalScale, 翼展間距倍率);
        }
        stableHeightGap = Mathf.Max(0.001f, 隊伍高度間隔) / Mathf.Max(0.00001f, Mathf.Abs(initialLayoutScale.y));
        // Leave one complete formation length between consecutive team leaders.
        float requiredLength = activeTeams * (5f * stableFrontGap + 2f * stableSideGap + worldSpan / horizontalScale);
        float stretch = independentTeamsActive ? 1f : Mathf.Max(1f, requiredLength / Mathf.Max(0.001f, length));
        hx *= stretch; hz *= stretch; radius *= stretch;
        sx *= stretch; sz *= stretch; quarter *= stretch; length *= stretch;
        leaderArc = sx * 0.5f;
        UpdateStableTeams(0f);
        Debug.Log("[黑面琵鷺] 已生成 " + activeTeams + " 隊，每隊 11 隻，共 " + count + " 隻。", this);
    }

    private float PatrolRadius(float areaScale)
    {
        return areaScale >= 1f && cardPatrolRadius > 0f
            ? Mathf.Clamp(cardPatrolRadius, 0.04f, teamFlightRadius)
            : teamFlightRadius;
    }

    private void UpdateStableTeams(float dt)
    {
        if (!independentTeamsActive)
            leaderArc = Mathf.Repeat(leaderArc + Mathf.Max(0.01f, 基本速度) * dt, length);
        float areaScale = portalAdapter != null ? portalAdapter.AreaScale : 1f;
        float patrolRadius = PatrolRadius(areaScale);
        Vector3 layoutScale = SpoonbillFormationLayout.Scale(initialLayoutScale, transform.lossyScale, areaScale);
        // Build all moving reference slots first, then snapshot all agents.
        // Neighbor forces therefore do not depend on bird update order.
        for (int team = 0; team < activeTeams; team++)
        {
            Vector3 center, tangent; float curvature;
            if (independentTeamsActive)
            {
                var wander = teamWander[team];
                float previousHeading = wander.Heading;
                HeronCruisePath.Wander(wander, dt, patrolRadius,
                    teamFlightSpeed * teamSpeedFactors[team], teamTurnSpeed, 0.12f,
                    teamRetargetSeconds.x, teamRetargetSeconds.y);
                center = HeronCruisePath.WanderPosition(wander, patrolRadius,
                    Mathf.Max(0.005f, 飛行中心高度 * Mathf.Abs(initialLayoutScale.y)),
                    啟用高度差異 ? 0.002f : 0f, initialLayoutScale);
                tangent = SafeDirection(new Vector3(
                    (float)Math.Cos(wander.Heading) / Mathf.Max(0.00001f, Mathf.Abs(initialLayoutScale.x)), 0f,
                    (float)Math.Sin(wander.Heading) / Mathf.Max(0.00001f, Mathf.Abs(initialLayoutScale.z))), Vector3.forward);
                float headingChange = wander.Heading - previousHeading;
                curvature = dt > 0f ? (float)Math.Atan2(Math.Sin(headingChange), Math.Cos(headingChange)) / dt : 0f;
            }
            else SamplePath(SpoonbillFormationLayout.TeamArc(leaderArc, length, team, activeTeams),
                out center, out tangent, out curvature);
            center.y += team * stableHeightGap;
            if (team == 0) 目前階段 = Mathf.Abs(curvature) > Epsilon ? 飛行階段.TurningFlight : 飛行階段.StraightFlight;
            for (int slot = 0; slot < SpoonbillFormationLayout.BirdsPerTeam; slot++)
            {
                int index = team * SpoonbillFormationLayout.BirdsPerTeam + slot;
                Vector3 position = SpoonbillFormationLayout.Slot(center, tangent, slot, stableFrontGap, stableSideGap);
                if (啟用高度差異) position.y += birds[index].heightBias;
                stableSlots[index] = position;
                Vector3 meters = Vector3.Scale(position, initialLayoutScale);
                slotVelocitiesMeters[index] = dt > 0f ? (meters - previousSlotMeters[index]) / dt
                    : independentTeamsActive
                        ? new Vector3((float)Math.Cos(teamWander[team].Heading), 0f,
                            (float)Math.Sin(teamWander[team].Heading)) * teamFlightSpeed * teamSpeedFactors[team]
                        : Vector3.Scale(tangent * Mathf.Max(0.01f, 基本速度), initialLayoutScale);
                previousSlotMeters[index] = meters;
                boidPositionsMeters[index] = meters + birds[index].flockOffset;
                boidVelocitiesMeters[index] = slotVelocitiesMeters[index] + birds[index].flockRelativeVelocity;
            }
        }
        var settings = new SpoonbillBoids.Settings { MaxOffset = 隊形鬆動幅度,
            NeighborRadius = 群聚鄰居距離, SeparationDistance = 個體避讓距離,
            SeparationWeight = Separation分離權重, AlignmentWeight = Alignment對齊權重,
            CohesionWeight = Cohesion凝聚權重, FormationWeight = FormationSeeking編隊權重 };
        for (int index = 0; index < birds.Length; index++)
        {
            Bird b = birds[index];
            if (naturalFormationActive && dt > 0f)
                SpoonbillBoids.Step(index, boidPositionsMeters, boidVelocitiesMeters, slotVelocitiesMeters[index],
                    b.flockOffset, b.flockRelativeVelocity, Time.time, b.noiseSeed,
                    啟用速度差異 ? b.speedFactor - 1f : 0f, dt, settings, out b.flockOffset, out b.flockRelativeVelocity);
            else if (!naturalFormationActive) { b.flockOffset = Vector3.zero; b.flockRelativeVelocity = Vector3.zero; }
            Vector3 position = stableSlots[index] + new Vector3(
                b.flockOffset.x / Mathf.Max(0.00001f, Mathf.Abs(initialLayoutScale.x)),
                b.flockOffset.y / Mathf.Max(0.00001f, Mathf.Abs(initialLayoutScale.y)),
                b.flockOffset.z / Mathf.Max(0.00001f, Mathf.Abs(initialLayoutScale.z)));
            Vector3 velocity = dt > 0f ? (position - b.position) / dt : new Vector3(
                slotVelocitiesMeters[index].x / Mathf.Max(0.00001f, Mathf.Abs(initialLayoutScale.x)),
                slotVelocitiesMeters[index].y / Mathf.Max(0.00001f, Mathf.Abs(initialLayoutScale.y)),
                slotVelocitiesMeters[index].z / Mathf.Max(0.00001f, Mathf.Abs(initialLayoutScale.z)));
            Vector3 oldHeading = SafeDirection(b.velocity, Vector3.left);
            b.position = position; b.velocity = velocity;
            b.root.localPosition = Vector3.Scale(position, layoutScale);
            if (dt > 0f)
                b.root.localRotation = Quaternion.RotateTowards(b.root.localRotation, Facing(velocity), Mathf.Max(1f, 最大旋轉角速度) * dt);
            else b.root.localRotation = Facing(velocity);
            float turn = dt > 0f ? Vector3.Cross(oldHeading, SafeDirection(velocity, oldHeading)).y / dt : 0f;
            float bank = 啟用轉彎側傾 ? Mathf.Clamp(-turn * Mathf.Rad2Deg * 0.18f, -最大側傾角, 最大側傾角) : 0f;
            if (dt > 0f) b.bankPivot.localRotation = Quaternion.Slerp(b.bankPivot.localRotation,
                Quaternion.AngleAxis(bank, Vector3.right), 1f - Mathf.Exp(-5f * dt));
        }
    }

    private void Spawn(int index, Bird b)
    {
        GameObject root = new GameObject(index == 0 ? "黑面琵鷺_領頭鳥" :
            "黑面琵鷺_" + (index % 2 == 1 ? "左" : "右") + "翼_" + ((index + 1) / 2));
        b.root = root.transform;
        b.root.SetParent(transform, false);
        b.root.localPosition = b.position;
        b.root.localRotation = Facing(b.velocity);
        b.bankPivot = new GameObject("BankPivot_側傾").transform;
        b.bankPivot.SetParent(b.root, false);
        GameObject visual = Instantiate(黑面琵鷺, b.bankPivot, false);
        visual.name = 黑面琵鷺.name;
        visual.transform.localPosition = Vector3.zero;
        if (自動匹配模型翼展) MatchSpan(visual);
        visual.transform.localScale *= Mathf.Max(0.01f, 額外模型倍率);
        foreach (Animator animator in visual.GetComponentsInChildren<Animator>(true))
            animator.applyRootMotion = false;
        if (mobileRendering)
            foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        foreach (BirdMove mover in visual.GetComponentsInChildren<BirdMove>(true))
            mover.enabled = false;
    }

    private void MatchSpan(GameObject visual)
    {
        Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
        Bounds bounds = new Bounds();
        bool found = false;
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

    private void BuildPath()
    {
        hx = Mathf.Max(0.25f, Mathf.Abs(路徑半長X));
        hz = Mathf.Max(0.25f, Mathf.Abs(路徑半長Z));
        radius = Mathf.Clamp(Mathf.Abs(轉彎半徑), 0.1f, Mathf.Min(hx, hz) - 0.1f);
        sx = 2f * (hx - radius); sz = 2f * (hz - radius);
        quarter = Mathf.PI * radius * 0.5f;
        length = 2f * (sx + sz) + 4f * quarter;
        samples = new Vector3[PathSamples];
        for (int i = 0; i < PathSamples; i++)
        {
            Vector3 tangent; float curvature;
            SamplePath(i * length / PathSamples, out samples[i], out tangent, out curvature);
        }
    }

    private void Update()
    {
        if (birds == null) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0f) return;
        if (stableFormationActive)
        {
            UpdateStableTeams(dt);
            return;
        }
        for (int i = 0; i < birds.Length; i++)
        { oldPositions[i] = birds[i].position; oldVelocities[i] = birds[i].velocity; }
        leaderArc = Mathf.Repeat(leaderArc + Mathf.Max(0.01f, 基本速度) * dt, length);
        UpdatePhase(dt);
        for (int i = 0; i < birds.Length; i++) Step(i, dt);
        for (int i = 0; i < birds.Length; i++)
        {
            Bird b = birds[i];
            Vector3 oldHeading = SafeDirection(b.velocity, Vector3.right);
            b.position = newPositions[i]; b.velocity = newVelocities[i];
            b.root.localPosition = b.position;
            b.root.localRotation = Quaternion.RotateTowards(b.root.localRotation,
                Facing(b.velocity), Mathf.Max(1f, 最大旋轉角速度) * dt);
            float turnRate = Vector3.Cross(oldHeading, SafeDirection(b.velocity, oldHeading)).y / dt;
            float bank = 啟用轉彎側傾 ? Mathf.Clamp(-turnRate * Mathf.Rad2Deg * 0.18f,
                -最大側傾角, 最大側傾角) : 0f;
            b.bankPivot.localRotation = Quaternion.Slerp(b.bankPivot.localRotation,
                Quaternion.AngleAxis(bank, Vector3.right), 1f - Mathf.Exp(-5f * dt));
        }
    }

    private void UpdatePhase(float dt)
    {
        float raw = 0f;
        for (int k = -2; k <= 2; k++)
        {
            Vector3 p, t; float curvature;
            SamplePath(leaderArc + k * Mathf.Max(0.05f, 前瞻距離) * 0.4f,
                out p, out t, out curvature);
            raw += Mathf.Clamp01(Mathf.Abs(curvature) * radius) * 0.2f;
        }
        turnBlend = Mathf.Lerp(turnBlend, raw, 1f - Mathf.Exp(-dt / 0.5f));
        formationRelax = Mathf.MoveTowards(formationRelax, turnBlend,
            dt / (turnBlend > formationRelax ? 0.7f : 2.2f));
        目前階段 = turnBlend > 0.45f ? 飛行階段.TurningFlight :
            formationRelax > 0.12f ? 飛行階段.Reformation : 飛行階段.StraightFlight;
    }

    private void Step(int index, float dt)
    {
        Bird b = birds[index];
        Vector3 position = oldPositions[index], velocity = oldVelocities[index];
        Vector3 near, tangent; float arc;
        NearestOnPath(position, out near, out tangent, out arc);
        float speed = CruiseSpeed(b), steer = Mathf.Max(0.01f, 最大轉向力);
        Vector3 sep = Vector3.zero, align = Vector3.zero, group = Vector3.zero;
        int neighbors = 0;
        float nearSq = Mathf.Max(0.01f, 鄰居半徑) * Mathf.Max(0.01f, 鄰居半徑);
        float sepSq = Mathf.Max(0.01f, 分離距離) * Mathf.Max(0.01f, 分離距離);
        for (int j = 0; j < birds.Length; j++)
        {
            if (j == index) continue;
            Vector3 offset = oldPositions[j] - position;
            float sq = offset.sqrMagnitude;
            if (sq > nearSq) continue;
            neighbors++; align += oldVelocities[j]; group += oldPositions[j];
            if (sq < sepSq)
                sep += sq < Epsilon ? Lateral(tangent) * (index < j ? -1f : 1f)
                    : -offset / Mathf.Max(sq, Epsilon);
        }
        Vector3 sepForce = sep.sqrMagnitude > Epsilon ? Steer(sep, velocity, speed, steer) : Vector3.zero;
        Vector3 alignForce = neighbors > 0 && align.sqrMagnitude > Epsilon
            ? Steer(align / neighbors, velocity, speed, steer) : Vector3.zero;
        Vector3 cohesionForce = neighbors > 0
            ? Seek(ClampToDisplay(group / neighbors), position, velocity, speed, steer) : Vector3.zero;
        Vector3 pathForce, formationForce = Vector3.zero;
        if (index == 0)
        {
            Vector3 target, forward; float curvature;
            SamplePath(leaderArc + Mathf.Max(0.05f, 前瞻距離),
                out target, out forward, out curvature);
            pathForce = Steer(forward * 0.8f + (target - position) * 1.6f,
                velocity, speed, steer);
        }
        else
        {
            Vector3 target, targetTangent; float curvature, sideOffset;
            FormationTarget(index, out target, out targetTangent, out curvature, out sideOffset);
            speed = Mathf.Clamp(speed * Mathf.Clamp(1f - sideOffset * curvature * turnBlend,
                0.75f, 1.25f), Mathf.Max(0.01f, 最低速度), Mathf.Max(最低速度, 最高速度));
            pathForce = Steer(tangent + (near - position) * 0.12f, velocity, speed, steer);
            float error = Vector3.Distance(position, target);
            float t = Mathf.InverseLerp(Mathf.Max(0.01f, 近目標容許距離),
                Mathf.Max(近目標容許距離 + 0.01f, 遠目標距離), error);
            float correction = Mathf.Lerp(0.2f, 1f, t * t * (3f - 2f * t));
            formationForce = Steer(targetTangent * 0.7f + (target - position) * 1.2f,
                velocity, speed, steer) * FormationSeeking編隊權重 * correction
                * Mathf.Lerp(1f, 彎道編隊比例, formationRelax);
        }
        // 先保留分離與邊界的加速度預算，再加入編隊及路徑力量。
        Vector3 safety = sepForce * Separation分離權重
            * Mathf.Lerp(1f, 彎道分離比例, turnBlend)
            + BoundaryForce(position, steer) * BoundarySteering邊界權重;
        safety = Vector3.ClampMagnitude(safety, Mathf.Max(0.01f, 最大合力));
        float groupFactor = index == 0 ? 領頭鳥群體影響 : 1f;
        Vector3 guidance = alignForce * Alignment對齊權重 * groupFactor
            + cohesionForce * Cohesion凝聚權重 * groupFactor
            + pathForce * PathFollowing路徑權重 + formationForce;
        if (啟用連續擾動 && 擾動強度 > 0f)
        {
            float time = Time.time * Mathf.Max(0.01f, 擾動頻率);
            guidance += (Lateral(tangent) * (Mathf.PerlinNoise(b.noiseSeed, time) * 2f - 1f)
                + Vector3.up * (Mathf.PerlinNoise(b.noiseSeed + 37.1f, time) * 2f - 1f))
                * 擾動強度;
        }
        if (safety.sqrMagnitude > Epsilon)
        {
            Vector3 direction = safety.normalized;
            float against = Vector3.Dot(guidance, direction);
            if (against < 0f) guidance -= direction * against;
        }
        Vector3 force = safety + Vector3.ClampMagnitude(guidance,
            Mathf.Max(0f, 最大合力 - safety.magnitude));
        Vector3 nextVelocity = velocity + force * dt;
        if (nextVelocity.sqrMagnitude < Epsilon)
            nextVelocity = SafeDirection(velocity, tangent) * Mathf.Max(0.01f, 最低速度);
        float minSpeed = Mathf.Max(0.01f, Mathf.Min(最低速度, 最高速度));
        float maxSpeed = Mathf.Max(minSpeed, 最高速度);
        nextVelocity = nextVelocity.normalized * Mathf.Clamp(nextVelocity.magnitude, minSpeed, maxSpeed);
        Vector3 nextPosition = position + nextVelocity * dt;
        PreventEscape(position, dt, ref nextPosition, ref nextVelocity);
        newPositions[index] = nextPosition; newVelocities[index] = nextVelocity;
    }

    private void FormationTarget(int index, out Vector3 target,
        out Vector3 tangent, out float curvature, out float sideOffset)
    {
        int row = (index + 1) / 2, side = index % 2 == 1 ? -1 : 1;
        Bird b = birds[index];
        Vector3 center, ignoredTangent, behind; float ignoredCurvature;
        SamplePath(leaderArc, out center, out ignoredTangent, out ignoredCurvature);
        SamplePath(leaderArc - row * Mathf.Max(0.05f, 同翼前後間距) + b.longitudinalBias,
            out behind, out tangent, out curvature);
        int rows = Mathf.Max(1, birds.Length / 2);
        float fit = Mathf.Min(1f, Mathf.Max(0.05f, 廊道半寬) * 0.85f /
            (rows * Mathf.Max(0.05f, 同翼左右間距)));
        sideOffset = side * row * 同翼左右間距 * fit
            * Mathf.Lerp(1f, 0.75f, formationRelax) + b.lateralBias;
        Vector3 leaderDrift = oldPositions[0] - center;
        Vector3 leaderHeading = SafeDirection(oldVelocities[0], tangent);
        Vector3 formationHeading = SafeDirection(Vector3.Lerp(tangent, leaderHeading,
            0.25f * (1f - turnBlend)), tangent);
        target = ClampToDisplay(behind + leaderDrift * 0.65f
            + Lateral(formationHeading) * sideOffset
            + Vector3.up * (啟用高度差異 ? b.heightBias : 0f));
    }

    private void SamplePath(float distance, out Vector3 point,
        out Vector3 tangent, out float curvature)
    {
        float d = Mathf.Repeat(distance, length), y = 飛行中心高度;
        curvature = 0f;
        if (d < sx) { point = new Vector3(hx - radius - d, y, hz); tangent = Vector3.left; return; }
        d -= sx;
        if (d < quarter) { Corner(-hx + radius, hz - radius, Mathf.PI * 0.5f + d / radius,
            y, out point, out tangent); curvature = -1f / radius; return; }
        d -= quarter;
        if (d < sz) { point = new Vector3(-hx, y, hz - radius - d); tangent = Vector3.back; return; }
        d -= sz;
        if (d < quarter) { Corner(-hx + radius, -hz + radius, Mathf.PI + d / radius,
            y, out point, out tangent); curvature = -1f / radius; return; }
        d -= quarter;
        if (d < sx) { point = new Vector3(-hx + radius + d, y, -hz); tangent = Vector3.right; return; }
        d -= sx;
        if (d < quarter) { Corner(hx - radius, -hz + radius, Mathf.PI * 1.5f + d / radius,
            y, out point, out tangent); curvature = -1f / radius; return; }
        d -= quarter;
        if (d < sz) { point = new Vector3(hx, y, -hz + radius + d); tangent = Vector3.forward; return; }
        d -= sz;
        Corner(hx - radius, hz - radius, d / radius, y, out point, out tangent);
        curvature = -1f / radius;
    }

    private void Corner(float x, float z, float angle, float y,
        out Vector3 point, out Vector3 tangent)
    {
        float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
        point = new Vector3(x + radius * c, y, z + radius * s);
        tangent = new Vector3(-s, 0f, c);
    }

    private void NearestOnPath(Vector3 position, out Vector3 nearest,
        out Vector3 tangent, out float arc)
    {
        float best = float.PositiveInfinity; arc = 0f;
        for (int i = 0; i < samples.Length; i++)
        {
            Vector3 a = samples[i], segment = samples[(i + 1) % samples.Length] - a;
            float sq = segment.sqrMagnitude;
            if (sq < Epsilon) continue;
            float t = Mathf.Clamp01(Vector3.Dot(position - a, segment) / sq);
            float distanceSq = (position - a - segment * t).sqrMagnitude;
            if (distanceSq >= best) continue;
            best = distanceSq; arc = (i + t) * length / samples.Length;
        }
        float curvature; SamplePath(arc, out nearest, out tangent, out curvature);
    }

    private Vector3 BoundaryForce(Vector3 position, float limit)
    {
        Vector3 near, tangent; float arc;
        NearestOnPath(position, out near, out tangent, out arc);
        Vector3 side = Lateral(tangent);
        float lateral = Vector3.Dot(position - near, side);
        float vertical = position.y - 飛行中心高度;
        float w = Mathf.Max(0.05f, 廊道半寬), h = Mathf.Max(0.05f, 廊道半高);
        float edge = Mathf.Clamp(邊界預警比例, 0.1f, 0.95f);
        float sideFactor = Mathf.Clamp01((Mathf.Abs(lateral) / w - edge) / (1f - edge));
        float upFactor = Mathf.Clamp01((Mathf.Abs(vertical) / h - edge) / (1f - edge));
        Vector3 force = -side * Mathf.Sign(lateral) * sideFactor * sideFactor * limit
            - Vector3.up * Mathf.Sign(vertical) * upFactor * upFactor * limit;
        Vector3 e = DisplayExtents(), relative = position - new Vector3(0f, 飛行中心高度, 0f);
        for (int axis = 0; axis < 3; axis++)
        {
            float amount = Mathf.Clamp01((Mathf.Abs(relative[axis]) / e[axis] - edge) / (1f - edge));
            force[axis] -= Mathf.Sign(relative[axis]) * amount * amount * limit;
        }
        return Vector3.ClampMagnitude(force, limit);
    }

    private void PreventEscape(Vector3 position, float dt,
        ref Vector3 candidate, ref Vector3 velocity)
    {
        Vector3 near, tangent; float arc;
        NearestOnPath(candidate, out near, out tangent, out arc);
        Vector3 side = Lateral(tangent);
        float lateral = Vector3.Dot(candidate - near, side);
        if (Mathf.Abs(lateral) > Mathf.Max(0.05f, 廊道半寬)
            && Vector3.Dot(velocity, side) * lateral > 0f)
        { velocity -= side * Vector3.Dot(velocity, side); candidate = position + velocity * dt; }
        if (Mathf.Abs(candidate.y - 飛行中心高度) > Mathf.Max(0.05f, 廊道半高)
            && velocity.y * (candidate.y - 飛行中心高度) > 0f)
        { velocity.y = 0f; candidate.y = position.y; }
        Vector3 e = DisplayExtents(), center = new Vector3(0f, 飛行中心高度, 0f);
        for (int axis = 0; axis < 3; axis++)
        {
            float low = center[axis] - e[axis], high = center[axis] + e[axis];
            if (candidate[axis] < low && velocity[axis] < 0f)
            { velocity[axis] = (low - position[axis]) / dt; candidate[axis] = low; }
            else if (candidate[axis] > high && velocity[axis] > 0f)
            { velocity[axis] = (high - position[axis]) / dt; candidate[axis] = high; }
        }
    }

    private Vector3 DisplayExtents()
    {
        if (stableFormationActive)
        {
            float reach = 5f * Mathf.Sqrt(stableFrontGap * stableFrontGap + stableSideGap * stableSideGap);
            return new Vector3(Mathf.Max(Mathf.Abs(展示範圍半徑.x), hx + reach),
                Mathf.Max(Mathf.Abs(展示範圍半徑.y), (activeTeams - 1) * stableHeightGap + 高度差異),
                Mathf.Max(Mathf.Abs(展示範圍半徑.z), hz + reach));
        }
        return new Vector3(Mathf.Max(0.1f, Mathf.Abs(展示範圍半徑.x)),
            Mathf.Max(0.1f, Mathf.Abs(展示範圍半徑.y)),
            Mathf.Max(0.1f, Mathf.Abs(展示範圍半徑.z)));
    }
    private Vector3 ClampToDisplay(Vector3 p)
    {
        Vector3 e = DisplayExtents();
        return new Vector3(Mathf.Clamp(p.x, -e.x, e.x),
            Mathf.Clamp(p.y, 飛行中心高度 - e.y, 飛行中心高度 + e.y),
            Mathf.Clamp(p.z, -e.z, e.z));
    }
    private float CruiseSpeed(Bird b)
    {
        float min = Mathf.Max(0.01f, Mathf.Min(最低速度, 最高速度));
        return Mathf.Clamp(Mathf.Max(0.01f, 基本速度)
            * (啟用速度差異 ? b.speedFactor : 1f), min, Mathf.Max(min, 最高速度));
    }
    private static float RandomSigned(System.Random random)
    { return (float)(random.NextDouble() * 2.0 - 1.0); }
    private static Vector3 SafeDirection(Vector3 v, Vector3 fallback)
    { return v.sqrMagnitude > Epsilon ? v.normalized :
        fallback.sqrMagnitude > Epsilon ? fallback.normalized : Vector3.right; }
    private static Vector3 Steer(Vector3 desired, Vector3 velocity, float speed, float limit)
    { return desired.sqrMagnitude > Epsilon
        ? Vector3.ClampMagnitude(desired.normalized * speed - velocity, limit) : Vector3.zero; }
    private static Vector3 Seek(Vector3 target, Vector3 position, Vector3 velocity, float speed, float limit)
    { return Steer(target - position, velocity, speed, limit); }
    private static Vector3 Lateral(Vector3 tangent)
    { Vector3 side = Vector3.Cross(Vector3.up, tangent);
      return side.sqrMagnitude > Epsilon ? side.normalized : Vector3.right; }
    private static Quaternion Facing(Vector3 velocity)
    {
        Vector3 direction = SafeDirection(velocity, Vector3.right);
        Vector3 up = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.98f
            ? Vector3.forward : Vector3.up;
        return Quaternion.LookRotation(direction, up) * Quaternion.Euler(0f, -90f, 0f);
    }

    private void OnDrawGizmosSelected()
    {
        bool randomMode = Application.isPlaying ? stableFormationActive && independentTeamsActive
            : 穩定人字編隊 && 各隊獨立巡飛;
        if (randomMode)
        {
            // This ring indicates the allowed leader area, never a prescribed route.
            Vector3 scale = Application.isPlaying ? initialLayoutScale : transform.lossyScale;
            float areaScale = portalAdapter != null ? portalAdapter.AreaScale : 1f;
            float range = Application.isPlaying ? PatrolRadius(areaScale) : Mathf.Max(0.04f, 隊伍活動半徑);
            Gizmos.matrix = transform.localToWorldMatrix;
            if (Application.isPlaying)
                Gizmos.matrix *= Matrix4x4.Scale(SpoonbillFormationLayout.Scale(initialLayoutScale,
                    transform.lossyScale, areaScale));
            float y = Mathf.Max(0.005f, 飛行中心高度 * Mathf.Abs(scale.y));
            Vector3 ringPrevious = Vector3.zero;
            Gizmos.color = new Color(0f, 1f, 1f, 0.4f);
            for (int i = 0; i <= 96; i++)
            {
                float a = i * Mathf.PI * 2f / 96f;
                Vector3 point = HeronCruisePath.LocalPosition(Mathf.Cos(a) * range, y, Mathf.Sin(a) * range, scale);
                if (i > 0) Gizmos.DrawLine(ringPrevious, point);
                ringPrevious = point;
            }
            Gizmos.matrix = Matrix4x4.identity;
            return;
        }
        // Gizmos 使用同一條解析式路徑；先暫存參數，避免編輯模式改動執行中的資料。
        float ox = hx, oz = hz, or = radius, osx = sx, osz = sz, oq = quarter, ol = length;
        if (!Application.isPlaying || !stableFormationActive)
        {
            hx = Mathf.Max(0.25f, Mathf.Abs(路徑半長X)); hz = Mathf.Max(0.25f, Mathf.Abs(路徑半長Z));
            radius = Mathf.Clamp(Mathf.Abs(轉彎半徑), 0.1f, Mathf.Min(hx, hz) - 0.1f);
            sx = 2f * (hx - radius); sz = 2f * (hz - radius);
            quarter = Mathf.PI * radius * 0.5f; length = 2f * (sx + sz) + 4f * quarter;
        }
        Gizmos.matrix = transform.localToWorldMatrix;
        if (Application.isPlaying && stableFormationActive)
        {
            float area = portalAdapter != null ? portalAdapter.AreaScale : 1f;
            Gizmos.matrix *= Matrix4x4.Scale(SpoonbillFormationLayout.Scale(initialLayoutScale, transform.lossyScale, area));
        }
        Gizmos.color = new Color(1f, 1f, 1f, 0.4f);
        Gizmos.DrawWireCube(new Vector3(0f, 飛行中心高度, 0f), DisplayExtents() * 2f);
        Vector3 previous = Vector3.zero, previousLeft = Vector3.zero, previousRight = Vector3.zero;
        for (int i = 0; i <= 96; i++)
        {
            Vector3 p, t; float curvature;
            SamplePath(i * length / 96f, out p, out t, out curvature);
            Vector3 side = Lateral(t) * Mathf.Max(0.05f, 廊道半寬, stableFormationActive ? 5f * stableSideGap : 0f);
            if (i > 0)
            {
                Gizmos.color = Color.cyan; Gizmos.DrawLine(previous, p);
                Gizmos.color = Color.yellow;
                Gizmos.DrawLine(previousLeft, p + side);
                Gizmos.DrawLine(previousRight, p - side);
            }
            previous = p; previousLeft = p + side; previousRight = p - side;
        }
        Gizmos.matrix = Matrix4x4.identity;
        hx = ox; hz = oz; radius = or; sx = osx; sz = osz; quarter = oq; length = ol;
    }
}
