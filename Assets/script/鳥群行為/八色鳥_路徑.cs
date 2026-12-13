using System;
using UnityEngine;

/// <summary>
/// 掛在森林／AR 展示區的空物件。每隻八色鳥自行選節點、短飛、停棲與起飛。
/// 根物件負責移動，BankPivot 負責側傾，原 Prefab 的 Animator 只負責模型動畫。
/// 所有位置與三維範圍以本物件局部座標計算，可跟隨 AR 追蹤目標。
/// </summary>
[DisallowMultipleComponent]
public class 八色鳥_路徑 : MonoBehaviour
{
    public enum 節點類型 { 飛行轉向點, 枝上停棲, 地面覓食 }
    public enum 活動狀態 { Flying, Landing, Perching, GroundForaging, Takeoff }

    [Serializable]
    public class 活動節點
    {
        public Transform 位置;
        public 節點類型 類型;
        [Tooltip("填可前往節點的索引（從 0 開始）；留空代表可選任何其他節點。")]
        public int[] 可前往節點 = new int[0];
    }

    [Header("模型與個體")]
    [SerializeField] private GameObject 八色鳥Prefab;
    [SerializeField, Range(0.05f, 1f)] private float 生成模型尺寸倍率 = 0.25f;
    [SerializeField, Min(1)] private int 個體數量 = 2;
    [SerializeField] private bool 啟用速度差異 = true;
    [SerializeField, Range(0f, 0.3f)] private float 速度差異比例 = 0.15f;
    [SerializeField] private bool 啟用高度差異 = true;
    [SerializeField, Min(0f)] private float 高度差異 = 0.025f;

    [Header("森林活動節點（留空時自動建立；也可指定飛行／枝上／地面支線）")]
    [SerializeField] private 活動節點[] 節點 = new 活動節點[0];
    [SerializeField, Min(0.01f)] private float 到站半徑 = 0.045f;
    [SerializeField, Min(0.01f)] private float 開始降落距離 = 0.12f;
    [SerializeField, Min(0.001f)] private float 停靠半徑 = 0.018f;
    [SerializeField, Min(0.01f)] private float 起飛高度 = 0.08f;
    [SerializeField] private Vector2 停棲秒數 = new Vector2(2f, 5f);
    [SerializeField] private Vector2 覓食秒數 = new Vector2(3f, 7f);
    [SerializeField, Min(0f)] private float 地面探索半徑 = 0.035f;

    [Header("三維展示範圍（以控制物件為中心，可配合 AR 錨點）")]
    [SerializeField] private Vector3 範圍中心偏移 = Vector3.zero;
    [SerializeField] private Vector3 範圍半徑 = new Vector3(0.45f, 0.20f, 0.45f);
    [SerializeField, Range(0.1f, 0.99f)] private float 邊界預警比例 = 0.72f;

    [Header("五種 Boids 引導力量（播放中可調整）")]
    [SerializeField, Min(0f)] private float Separation分離權重 = 2.2f;
    [SerializeField, Min(0f)] private float Alignment對齊權重 = 0.12f;
    [SerializeField, Min(0f)] private float Cohesion凝聚權重 = 0.02f;
    [SerializeField, Min(0f)] private float PathFollowing路徑權重 = 1.4f;
    [SerializeField, Min(0f)] private float BoundarySteering邊界權重 = 2.4f;
    [SerializeField, Min(0.01f)] private float 鄰居半徑 = 0.20f;
    [SerializeField, Min(0.001f)] private float 分離距離 = 0.085f;

    [Header("速度、轉彎及連續擾動")]
    [SerializeField, Min(0.001f)] private float 巡航速度 = 0.15f;
    [SerializeField, Min(0.001f)] private float 最低飛行速度 = 0.06f;
    [SerializeField, Min(0.001f)] private float 最高飛行速度 = 0.25f;
    [SerializeField, Min(0.001f)] private float 最大轉向力 = 0.50f;
    [SerializeField, Min(0.001f)] private float 最大合力 = 0.8f;
    [SerializeField, Min(1f)] private float 最大朝向角速度 = 180f;
    [SerializeField] private bool 啟用轉彎側傾 = true;
    [SerializeField, Range(0f, 35f)] private float 最大側傾角 = 12f;
    [SerializeField] private bool 啟用連續擾動 = true;
    [SerializeField, Min(0f)] private float 擾動強度 = 0.018f;
    [SerializeField, Min(0.01f)] private float 擾動頻率 = 0.45f;

    [Header("選用：林間障礙物 Collider（指定環境專用 Layer）")]
    [SerializeField] private bool 啟用避障 = false;
    [SerializeField] private LayerMask 障礙物圖層 = 0;
    [SerializeField, Min(0.001f)] private float 探測球半徑 = 0.025f;
    [SerializeField, Min(0.01f)] private float 探測距離 = 0.12f;
    [SerializeField, Min(0f)] private float 避障權重 = 2.5f;

    [Header("選用：日後新增的 Animator 狀態名稱")]
    [SerializeField] private string 飛行動畫狀態 = "Fly_Loop";
    [SerializeField] private string 降落動畫狀態 = "Landing";
    [SerializeField] private string 停棲動畫狀態 = "Perching";
    [SerializeField] private string 覓食動畫狀態 = "GroundForaging";
    [SerializeField] private string 起飛動畫狀態 = "Takeoff";

    private sealed class Bird
    {
        public Transform root;
        public Transform bankPivot;
        public Animator[] animators;
        public 活動狀態 state;
        public Vector3 position;
        public Vector3 velocity;
        public int currentNode;
        public int previousNode = -1;
        public int targetNode;
        public float speedFactor;
        public float heightBias;
        public float noiseSeed;
        public float stateTime;
        public float dwellTime;
        public float forageTime;
        public Vector3 forageOffset;
    }

    private Bird[] birds;
    private Vector3[] nodePositions;
    private Vector3[] positionsBeforeStep;
    private Vector3[] velocitiesBeforeStep;
    private Vector3[] positionsAfterStep;
    private Vector3[] velocitiesAfterStep;
    private System.Random random;
    private readonly Collider[] overlapBuffer = new Collider[8];
    private const float Epsilon = 0.000001f;

    private void Start()
    {
        if (八色鳥Prefab == null)
            八色鳥Prefab = Resources.Load<GameObject>("鳥類/備用模型/FairyPitta_Fly_Loop");
        if (八色鳥Prefab == null)
        {
            Debug.LogError("找不到八色鳥 Prefab。請將 FairyPitta_Fly_Loop 指定到 Inspector，或放在 Assets/Resources/鳥類/備用模型/FairyPitta_Fly_Loop.prefab。", this);
            enabled = false;
            return;
        }
        if (節點 == null || 節點.Length < 2)
            CreateAutomaticNodes();
        nodePositions = new Vector3[節點.Length];
        for (int i = 0; i < 節點.Length; i++)
        {
            if (節點[i] == null || 節點[i].位置 == null)
            {
                Debug.LogError("每個森林活動節點都必須指定位置 Transform。", this);
                enabled = false;
                return;
            }
            Vector3 placed = transform.InverseTransformPoint(節點[i].位置.position);
            nodePositions[i] = ClampToBounds(placed);
            if ((placed - nodePositions[i]).sqrMagnitude > Epsilon)
                Debug.LogWarning("活動節點 " + i + " 位於三維展示範圍外；運行時已使用範圍內最近位置。", this);
        }
        random = new System.Random(GetInstanceID());
        int count = Mathf.Max(1, 個體數量);
        birds = new Bird[count];
        positionsBeforeStep = new Vector3[count];
        velocitiesBeforeStep = new Vector3[count];
        positionsAfterStep = new Vector3[count];
        velocitiesAfterStep = new Vector3[count];

        for (int i = 0; i < count; i++)
        {
            Bird bird = new Bird();
            bird.currentNode = i % 節點.Length;
            bird.targetNode = ChooseNextNode(bird);
            bird.speedFactor = 1f + Range(-速度差異比例, 速度差異比例);
            bird.heightBias = Range(-高度差異, 高度差異);
            bird.noiseSeed = Range(0f, 1000f);
            bird.position = ClampToBounds(nodePositions[bird.currentNode] +
                new Vector3(Range(-0.015f, 0.015f), 0f, Range(-0.015f, 0.015f)));
            Vector3 toTarget = nodePositions[bird.targetNode] - bird.position;
            bird.velocity = SafeDirection(toTarget, Vector3.right) * CruiseSpeed(bird);

            GameObject root = new GameObject("八色鳥_" + (i + 1));
            bird.root = root.transform;
            bird.root.SetParent(transform, false);
            bird.root.localPosition = bird.position;
            bird.root.localRotation = Facing(bird.velocity);
            GameObject pivot = new GameObject("BankPivot_側傾");
            bird.bankPivot = pivot.transform;
            bird.bankPivot.SetParent(bird.root, false);
            GameObject visual = Instantiate(八色鳥Prefab, bird.bankPivot, false);
            visual.name = 八色鳥Prefab.name;
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localScale *= Mathf.Max(0.05f, 生成模型尺寸倍率);
            bird.animators = visual.GetComponentsInChildren<Animator>(true);
            foreach (Animator animator in bird.animators)
                animator.applyRootMotion = false;
            foreach (BirdMove oldMove in visual.GetComponentsInChildren<BirdMove>(true))
                oldMove.enabled = false;
            bird.state = 活動狀態.Flying;
            birds[i] = bird;
        }
    }

    private void CreateAutomaticNodes()
    {
        // 供第一次掛腳本時直接預覽；之後在 Inspector 指定兩個以上節點即可覆蓋。
        Vector3 extents = PositiveExtents();
        Vector3[] layout =
        {
            new Vector3(-0.68f, -0.20f, -0.48f),
            new Vector3( 0.10f,  0.18f, -0.72f),
            new Vector3( 0.72f, -0.32f, -0.28f),
            new Vector3( 0.55f, -0.08f,  0.48f),
            new Vector3(-0.18f, -0.55f,  0.68f),
            new Vector3(-0.72f,  0.12f,  0.22f),
            new Vector3( 0.18f, -0.18f,  0.05f)
        };
        節點 = new 活動節點[layout.Length];
        for (int i = 0; i < layout.Length; i++)
        {
            GameObject marker = new GameObject("自動活動節點_" + (i + 1));
            marker.transform.SetParent(transform, false);
            marker.transform.localPosition = 範圍中心偏移 + Vector3.Scale(layout[i], extents);
            節點[i] = new 活動節點
            {
                位置 = marker.transform,
                類型 = i == 4 ? 節點類型.地面覓食 :
                    i == 2 || i == 5 ? 節點類型.枝上停棲 : 節點類型.飛行轉向點
            };
        }
    }

    private void Update()
    {
        if (birds == null) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0f) return;
        for (int i = 0; i < birds.Length; i++)
        {
            positionsBeforeStep[i] = birds[i].position;
            velocitiesBeforeStep[i] = birds[i].velocity;
        }
        for (int i = 0; i < birds.Length; i++)
        {
            Bird bird = birds[i];
            bird.stateTime += dt;
            Vector3 position = positionsBeforeStep[i];
            Vector3 velocity = velocitiesBeforeStep[i];
            Vector3 nextPosition = position;
            Vector3 nextVelocity = velocity;

            switch (bird.state)
            {
                case 活動狀態.Flying:
                    Fly(i, bird, position, velocity, dt, out nextPosition, out nextVelocity);
                    break;
                case 活動狀態.Landing:
                    Land(bird, position, velocity, dt, out nextPosition, out nextVelocity);
                    break;
                case 活動狀態.Perching:
                    nextVelocity = Vector3.zero;
                    if (bird.stateTime >= bird.dwellTime)
                        EnterState(bird, 活動狀態.Takeoff);
                    break;
                case 活動狀態.GroundForaging:
                    nextVelocity = Vector3.zero;
                    Forage(bird, position, dt, out nextPosition);
                    if (bird.stateTime >= bird.dwellTime)
                        EnterState(bird, 活動狀態.Takeoff);
                    break;
                case 活動狀態.Takeoff:
                    TakeOff(bird, position, velocity, dt, out nextPosition, out nextVelocity);
                    break;
            }
            positionsAfterStep[i] = nextPosition;
            velocitiesAfterStep[i] = nextVelocity;
        }
        for (int i = 0; i < birds.Length; i++)
        {
            Bird bird = birds[i];
            Vector3 before = bird.velocity;
            bird.position = positionsAfterStep[i];
            bird.velocity = velocitiesAfterStep[i];
            bird.root.localPosition = bird.position;
            if (bird.velocity.sqrMagnitude > Epsilon)
            {
                Quaternion desired = Facing(bird.velocity);
                bird.root.localRotation = Quaternion.RotateTowards(bird.root.localRotation,
                    desired, Mathf.Max(1f, 最大朝向角速度) * dt);
            }
            float turn = before.sqrMagnitude > Epsilon && bird.velocity.sqrMagnitude > Epsilon
                ? Vector3.Cross(before.normalized, bird.velocity.normalized).y / dt : 0f;
            float bank = 啟用轉彎側傾 && bird.state == 活動狀態.Flying
                ? Mathf.Clamp(-turn * Mathf.Rad2Deg * 0.18f, -最大側傾角, 最大側傾角) : 0f;
            bird.bankPivot.localRotation = Quaternion.Slerp(bird.bankPivot.localRotation,
                Quaternion.AngleAxis(bank, Vector3.right), 1f - Mathf.Exp(-6f * dt));
        }
    }

    private void Fly(int i, Bird bird, Vector3 position, Vector3 velocity, float dt,
        out Vector3 nextPosition, out Vector3 nextVelocity)
    {
        Vector3 target = nodePositions[bird.targetNode];
        float distance = Vector3.Distance(position, target);
        if (節點[bird.targetNode].類型 != 節點類型.飛行轉向點 &&
            distance <= Mathf.Max(停靠半徑, 開始降落距離))
        {
            EnterState(bird, 活動狀態.Landing);
            Land(bird, position, velocity, dt, out nextPosition, out nextVelocity);
            return;
        }
        if (節點[bird.targetNode].類型 == 節點類型.飛行轉向點 &&
            distance <= Mathf.Max(0.01f, 到站半徑))
        {
            bird.previousNode = bird.currentNode;
            bird.currentNode = bird.targetNode;
            bird.targetNode = ChooseNextNode(bird);
            target = nodePositions[bird.targetNode];
        }

        float speed = CruiseSpeed(bird);
        Vector3 sep = Vector3.zero, align = Vector3.zero, group = Vector3.zero;
        int neighbors = 0;
        float nearSq = 鄰居半徑 * 鄰居半徑;
        float separationSq = 分離距離 * 分離距離;
        for (int j = 0; j < birds.Length; j++)
        {
            if (i == j || birds[j].state != 活動狀態.Flying) continue;
            Vector3 offset = positionsBeforeStep[j] - position;
            float sq = offset.sqrMagnitude;
            if (sq > nearSq) continue;
            neighbors++;
            align += velocitiesBeforeStep[j];
            group += positionsBeforeStep[j];
            if (sq < separationSq)
                sep += sq < Epsilon ? Vector3.right * (i < j ? -1f : 1f)
                    : -offset / Mathf.Max(sq, Epsilon);
        }
        float steer = Mathf.Max(Epsilon, 最大轉向力);
        Vector3 separationForce = sep.sqrMagnitude > Epsilon
            ? Steer(sep, velocity, speed, steer) : Vector3.zero;
        Vector3 alignmentForce = neighbors > 0 && align.sqrMagnitude > Epsilon
            ? Steer(align / neighbors, velocity, speed, steer) : Vector3.zero;
        Vector3 cohesionForce = neighbors > 0
            ? Seek(ClampToBounds(group / neighbors), position, velocity, speed, steer)
            : Vector3.zero;
        if (啟用高度差異)
            target += Vector3.up * bird.heightBias;
        target = ClampToBounds(target);
        Vector3 pathForce = Seek(target, position, velocity, speed, steer);
        Vector3 boundaryForce = BoundaryForce(position, steer);
        Vector3 force = separationForce * Separation分離權重 +
            alignmentForce * Alignment對齊權重 +
            cohesionForce * Cohesion凝聚權重 +
            pathForce * PathFollowing路徑權重 +
            boundaryForce * BoundarySteering邊界權重 +
            ObstacleForce(position, velocity, steer) * 避障權重;
        if (啟用連續擾動 && 擾動強度 > 0f)
        {
            float t = Time.time * 擾動頻率;
            force += new Vector3(Mathf.PerlinNoise(bird.noiseSeed, t) * 2f - 1f,
                Mathf.PerlinNoise(bird.noiseSeed + 71f, t) * 2f - 1f,
                Mathf.PerlinNoise(bird.noiseSeed + 139f, t) * 2f - 1f) * 擾動強度;
        }
        Integrate(position, velocity, force, speed, dt, true, out nextPosition, out nextVelocity);
    }

    private void Land(Bird bird, Vector3 position, Vector3 velocity, float dt,
        out Vector3 nextPosition, out Vector3 nextVelocity)
    {
        Vector3 target = ClampToBounds(nodePositions[bird.targetNode]);
        float distance = Vector3.Distance(position, target);
        float stop = Mathf.Max(0.002f, 停靠半徑);
        if (distance <= stop && velocity.magnitude <= Mathf.Max(0.02f, 最低飛行速度))
        {
            nextPosition = position;
            nextVelocity = Vector3.zero;
            bird.previousNode = bird.currentNode;
            bird.currentNode = bird.targetNode;
            bird.dwellTime = 節點[bird.currentNode].類型 == 節點類型.枝上停棲
                ? Range(停棲秒數.x, 停棲秒數.y)
                : Range(覓食秒數.x, 覓食秒數.y);
            EnterState(bird, 節點[bird.currentNode].類型 == 節點類型.枝上停棲
                ? 活動狀態.Perching : 活動狀態.GroundForaging);
            return;
        }
        float speed = Mathf.Max(0.012f,
            CruiseSpeed(bird) * Mathf.Clamp01(distance / Mathf.Max(stop, 開始降落距離)));
        Vector3 desired = SafeDirection(target - position, velocity) * speed;
        Vector3 force = Vector3.ClampMagnitude((desired - velocity) * 4f,
            Mathf.Max(Epsilon, 最大合力));
        force += BoundaryForce(position, Mathf.Max(Epsilon, 最大轉向力)) * BoundarySteering邊界權重;
        force += ObstacleForce(position, velocity, Mathf.Max(Epsilon, 最大轉向力)) * 避障權重;
        Integrate(position, velocity, force, speed, dt, false, out nextPosition, out nextVelocity);
        // 最後一小段用每幀可達的距離靠近，無瞬間重設。
        if (distance < stop * 2f)
        {
            nextPosition = Vector3.MoveTowards(position, target, speed * dt);
            nextVelocity = (nextPosition - position) / dt;
        }
    }

    private void Forage(Bird bird, Vector3 position, float dt, out Vector3 nextPosition)
    {
        bird.forageTime -= dt;
        if (bird.forageTime <= 0f)
        {
            Vector2 offset = UnityEngine.Random.insideUnitCircle * 地面探索半徑;
            bird.forageOffset = new Vector3(offset.x, 0f, offset.y);
            bird.forageTime = Range(0.8f, 1.8f);
        }
        Vector3 target = ClampToBounds(nodePositions[bird.currentNode] + bird.forageOffset);
        nextPosition = Vector3.MoveTowards(position, target, Mathf.Max(0.005f, 巡航速度 * 0.22f) * dt);
    }

    private void TakeOff(Bird bird, Vector3 position, Vector3 velocity, float dt,
        out Vector3 nextPosition, out Vector3 nextVelocity)
    {
        Vector3 from = nodePositions[bird.currentNode];
        Vector3 to = nodePositions[bird.targetNode];
        Vector3 direction = SafeDirection(to - from, Vector3.right);
        Vector3 launch = ClampToBounds(from + direction * Mathf.Max(0.02f, 起飛高度)
            + Vector3.up * Mathf.Max(0.01f, 起飛高度));
        float speed = CruiseSpeed(bird);
        Vector3 force = Seek(launch, position, velocity, speed, Mathf.Max(Epsilon, 最大轉向力))
            * Mathf.Max(0.1f, PathFollowing路徑權重)
            + BoundaryForce(position, Mathf.Max(Epsilon, 最大轉向力)) * BoundarySteering邊界權重
            + ObstacleForce(position, velocity, Mathf.Max(Epsilon, 最大轉向力)) * 避障權重;
        Integrate(position, velocity, force, speed, dt, true, out nextPosition, out nextVelocity);
        if (bird.stateTime >= 0.35f &&
            (Vector3.Distance(nextPosition, from) >= Mathf.Max(0.02f, 起飛高度) ||
             bird.stateTime >= 1.5f))
            EnterState(bird, 活動狀態.Flying);
    }

    private void EnterState(Bird bird, 活動狀態 next)
    {
        bird.state = next;
        bird.stateTime = 0f;
        if (next == 活動狀態.Takeoff)
            bird.targetNode = ChooseNextNode(bird);
        string animationState = next == 活動狀態.Flying ? 飛行動畫狀態 :
            next == 活動狀態.Landing ? 降落動畫狀態 :
            next == 活動狀態.Perching ? 停棲動畫狀態 :
            next == 活動狀態.GroundForaging ? 覓食動畫狀態 :
            next == 活動狀態.Takeoff ? 起飛動畫狀態 : string.Empty;
        foreach (Animator animator in bird.animators)
        {
            if (animator == null || animator.runtimeAnimatorController == null) continue;
            int hash = Animator.StringToHash(animationState);
            bool hasAnimation = !string.IsNullOrEmpty(animationState) && animator.HasState(0, hash);
            // 目前只有 Fly_Loop；停棲／覓食時暫停它，日後有新狀態就切換。
            animator.speed = hasAnimation || next == 活動狀態.Flying || next == 活動狀態.Takeoff
                ? 1f : next == 活動狀態.Landing ? 0.65f : 0f;
            if (hasAnimation) animator.CrossFade(hash, 0.12f, 0);
        }
    }

    private int ChooseNextNode(Bird bird)
    {
        int[] connected = 節點[bird.currentNode].可前往節點;
        float sum = 0f;
        float[] weights = new float[節點.Length];
        for (int i = 0; i < 節點.Length; i++)
        {
            if (i == bird.currentNode || 節點[i] == null || 節點[i].位置 == null) continue;
            if (connected != null && connected.Length > 0 && Array.IndexOf(connected, i) < 0) continue;
            int others = 0;
            if (birds != null)
                foreach (Bird other in birds)
                    if (other != null && other != bird && other.targetNode == i) others++;
            float weight = 1f / (1f + others * 2f);
            if (i == bird.previousNode) weight *= 0.25f;
            weights[i] = weight;
            sum += weight;
        }
        if (sum <= Epsilon)
        {
            // 連線設錯時仍可移動，避免停在原地；優先選另一個有效節點。
            for (int i = 0; i < 節點.Length; i++)
                if (i != bird.currentNode && 節點[i] != null && 節點[i].位置 != null) return i;
            return bird.currentNode;
        }
        float ticket = Range(0f, sum);
        for (int i = 0; i < weights.Length; i++)
        {
            ticket -= weights[i];
            if (weights[i] > 0f && ticket <= 0f) return i;
        }
        for (int i = weights.Length - 1; i >= 0; i--)
            if (weights[i] > 0f) return i;
        return bird.currentNode;
    }

    private float CruiseSpeed(Bird bird)
    {
        float min = Mathf.Max(0.001f, Mathf.Min(最低飛行速度, 最高飛行速度));
        float max = Mathf.Max(min, 最高飛行速度);
        return Mathf.Clamp(巡航速度 * (啟用速度差異 ? bird.speedFactor : 1f), min, max);
    }

    private float Range(float a, float b)
    {
        return Mathf.Lerp(Mathf.Min(a, b), Mathf.Max(a, b), (float)random.NextDouble());
    }

    private static Vector3 SafeDirection(Vector3 value, Vector3 fallback)
    {
        return value.sqrMagnitude > Epsilon ? value.normalized :
            fallback.sqrMagnitude > Epsilon ? fallback.normalized : Vector3.right;
    }

    private static Vector3 Steer(Vector3 desired, Vector3 velocity, float speed, float limit)
    {
        return desired.sqrMagnitude > Epsilon
            ? Vector3.ClampMagnitude(desired.normalized * speed - velocity, limit) : Vector3.zero;
    }

    private static Vector3 Seek(Vector3 target, Vector3 position,
        Vector3 velocity, float speed, float limit)
    {
        return Steer(target - position, velocity, speed, limit);
    }

    private static Quaternion Facing(Vector3 velocity)
    {
        Vector3 heading = SafeDirection(velocity, Vector3.right);
        Vector3 up = Mathf.Abs(Vector3.Dot(heading, Vector3.up)) > 0.98f
            ? Vector3.forward : Vector3.up;
        // 八色鳥 FBX 以模型局部 +X 為前方。
        return Quaternion.LookRotation(heading, up) * Quaternion.Euler(0f, -90f, 0f);
    }

    private Vector3 ClampToBounds(Vector3 position)
    {
        Vector3 min = 範圍中心偏移 - PositiveExtents();
        Vector3 max = 範圍中心偏移 + PositiveExtents();
        return new Vector3(Mathf.Clamp(position.x, min.x, max.x),
            Mathf.Clamp(position.y, min.y, max.y), Mathf.Clamp(position.z, min.z, max.z));
    }

    private Vector3 PositiveExtents()
    {
        return new Vector3(Mathf.Max(0.01f, Mathf.Abs(範圍半徑.x)),
            Mathf.Max(0.01f, Mathf.Abs(範圍半徑.y)),
            Mathf.Max(0.01f, Mathf.Abs(範圍半徑.z)));
    }

    private Vector3 BoundaryForce(Vector3 position, float limit)
    {
        Vector3 extents = PositiveExtents();
        Vector3 relative = position - 範圍中心偏移;
        Vector3 force = Vector3.zero;
        for (int axis = 0; axis < 3; axis++)
        {
            float fraction = Mathf.Abs(relative[axis]) / extents[axis];
            float amount = Mathf.Clamp01((fraction - 邊界預警比例) /
                Mathf.Max(0.01f, 1f - 邊界預警比例));
            force[axis] = -Mathf.Sign(relative[axis]) * amount * amount * limit;
        }
        return Vector3.ClampMagnitude(force, limit);
    }

    private Vector3 ObstacleForce(Vector3 position, Vector3 velocity, float limit)
    {
        if (!啟用避障 || 障礙物圖層.value == 0 || velocity.sqrMagnitude < Epsilon)
            return Vector3.zero;
        Vector3 heading = transform.TransformDirection(velocity.normalized);
        Vector3 origin = transform.TransformPoint(position);
        float scale = Mathf.Max(0.001f, transform.lossyScale.magnitude / Mathf.Sqrt(3f));
        RaycastHit hit;
        float radius = Mathf.Max(0.001f, 探測球半徑) * scale;
        int overlaps = Physics.OverlapSphereNonAlloc(origin, radius, overlapBuffer,
            障礙物圖層.value, QueryTriggerInteraction.Ignore);
        if (overlaps > 0)
        {
            Vector3 escape = origin - overlapBuffer[0].bounds.center;
            for (int i = 0; i < overlaps; i++) overlapBuffer[i] = null;
            return SafeDirection(transform.InverseTransformDirection(escape), -velocity) * limit;
        }
        if (!Physics.SphereCast(origin, radius, heading, out hit,
            Mathf.Max(0.01f, 探測距離) * scale,
            障礙物圖層.value, QueryTriggerInteraction.Ignore)) return Vector3.zero;
        Vector3 away = transform.InverseTransformDirection(hit.normal);
        if (away.sqrMagnitude < Epsilon || Vector3.Dot(away, velocity) > 0.8f)
            away = Vector3.Cross(Vector3.up, velocity);
        return Vector3.ClampMagnitude(SafeDirection(away, -velocity) * limit, limit);
    }

    private void Integrate(Vector3 position, Vector3 velocity, Vector3 force,
        float targetSpeed, float dt, bool keepMinimumSpeed,
        out Vector3 nextPosition, out Vector3 nextVelocity)
    {
        Vector3 acceleration = Vector3.ClampMagnitude(force, Mathf.Max(Epsilon, 最大合力));
        nextVelocity = velocity + acceleration * dt;
        if (nextVelocity.sqrMagnitude < Epsilon)
            nextVelocity = SafeDirection(velocity, Vector3.right) * targetSpeed;
        float max = Mathf.Max(0.001f, 最高飛行速度);
        float min = keepMinimumSpeed ? Mathf.Min(max, Mathf.Max(0.001f, 最低飛行速度)) : 0f;
        nextVelocity = nextVelocity.normalized * Mathf.Clamp(nextVelocity.magnitude, min, max);
        nextPosition = position + nextVelocity * dt;
        // 預先逐軸限制這一幀的外移速度，只消除越界分量，不重設鳥的位置。
        Vector3 minPoint = 範圍中心偏移 - PositiveExtents();
        Vector3 maxPoint = 範圍中心偏移 + PositiveExtents();
        for (int axis = 0; axis < 3; axis++)
        {
            if (nextPosition[axis] < minPoint[axis] && nextVelocity[axis] < 0f)
            {
                nextVelocity[axis] = (minPoint[axis] - position[axis]) / dt;
                nextPosition[axis] = minPoint[axis];
            }
            else if (nextPosition[axis] > maxPoint[axis] && nextVelocity[axis] > 0f)
            {
                nextVelocity[axis] = (maxPoint[axis] - position[axis]) / dt;
                nextPosition[axis] = maxPoint[axis];
            }
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.2f, 0.8f, 0.35f, 0.8f);
        Gizmos.DrawWireCube(範圍中心偏移, PositiveExtents() * 2f);
        Gizmos.matrix = Matrix4x4.identity;
        if (節點 == null) return;
        for (int i = 0; i < 節點.Length; i++)
        {
            if (節點[i] == null || 節點[i].位置 == null) continue;
            Vector3 a = 節點[i].位置.position;
            Gizmos.color = 節點[i].類型 == 節點類型.枝上停棲 ? Color.yellow :
                節點[i].類型 == 節點類型.地面覓食 ? Color.green : Color.cyan;
            Gizmos.DrawSphere(a, 0.012f);
            int[] links = 節點[i].可前往節點;
            if (links == null) continue;
            foreach (int next in links)
                if (next >= 0 && next < 節點.Length && 節點[next] != null &&
                    節點[next].位置 != null && next != i)
                    Gizmos.DrawLine(a, 節點[next].位置.position);
        }
    }
}
