using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 店小二（第 9 周：先只做这一个岗位）。
///
/// **职责边界**：跑堂只替代「谁去把客人领进屋」这一步。需求满足与否、铺位够不够，
/// 仍然只有 InnDirector.TryServeGuest 一个入口 —— 它内部走 InnRoomLayout.Plan + 客房账本。
/// 跑堂类里没有任何 providesTags / 床位判断，这是刻意的：一旦跑堂自己判一次需求，
/// 就会和玩家手动接待走出两套结论，日结归因立刻对不上。
///
/// 自举（RuntimeInitializeOnLoadMethod）而不是挂场景：和 InnAudio / InnQuestBoard 一致，
/// 场景里少一个要手工维护的对象。缺 NavMesh 时退化为直线移动，不阻断游戏。
/// </summary>
public class InnWaiter : MonoBehaviour
{
    /// <summary>目标刷新间隔。每帧扫全部等待客人没必要，6 位客人 × 4Hz 完全够。</summary>
    private const float ThinkInterval = 0.25f;

    /// <summary>接客失败（家具被撤/床位满了）后，先跳过这位多久。防止跑堂贴着同一位客人反复尝试。</summary>
    private const float BlockSeconds = 3f;

    /// <summary>直线兜底模式下的到达判定距离。</summary>
    private const float FallbackArriveDistance = 0.45f;

    /// <summary>v1.1 方向九：领进屋最多跟多久（客人走不到时别把跑堂一直占着）。</summary>
    private const float EscortSeconds = 3f;

    private static readonly Color ColorIdle = new Color(0.55f, 0.72f, 0.80f);
    private static readonly Color ColorServing = new Color(0.98f, 0.82f, 0.40f);
    private static readonly Color ColorResting = new Color(0.55f, 0.55f, 0.58f);

    public static InnWaiter Instance { get; private set; }

    /// <summary>场上有没有在岗的跑堂。客人用它决定「要不要等他过来」。</summary>
    public static bool HasOnDuty => Instance != null && Instance.onDuty;

    /// <summary>在岗跑堂的体力（0–1）；没雇人时返回 0。HUD 直接读。</summary>
    public static float Stamina01 => Instance != null && Instance.onDuty && Instance.stamina != null
        ? Instance.stamina.Normalized
        : 0f;

    private static int statusTextKey = int.MinValue;
    private static string statusTextCache;

    /// <summary>
    /// StatusText 的变更签名。HUD 每 0.05s 拿它做脏判定的输入，**不能分配字符串** ——
    /// 所以数值先取整成 int，而不是去拼 StatusText 再比。
    /// </summary>
    public static int StatusKey
    {
        get
        {
            if (Instance == null || !Instance.onDuty)
            {
                return -1;
            }

            if (Instance.stamina == null)
            {
                return -2;
            }

            int percent = Mathf.RoundToInt(Instance.stamina.Normalized * 100f);
            return (Instance.IsResting ? 1000 : 0) + percent;
        }
    }

    public static string StatusText
    {
        get
        {
            int key = StatusKey;
            if (statusTextCache != null && statusTextKey == key)
            {
                return statusTextCache;
            }

            statusTextKey = key;
            if (key == -1)
            {
                statusTextCache = "未雇";
            }
            else if (key == -2)
            {
                statusTextCache = "在岗";
            }
            else
            {
                int percent = key % 1000;
                statusTextCache = Instance.IsResting ? $"歇脚 {percent}%" : $"在岗 {percent}%";
            }

            return statusTextCache;
        }
    }

    private InnDirector director;
    private InnWaiterStamina stamina;
    private NavMeshAgent agent;
    private Renderer[] renderers;
    private Renderer markerRenderer;
    private MaterialPropertyBlock propertyBlock;
    private CharacterAnim characterAnim;
    private Vector3 lastAnimPos;
    private float serveVisualUntil;

    /// <summary>上菜动作播一轮的时长（= Blender 里 Serve 1.2s 一个循环，只影响表现）。</summary>
    private const float ServeVisualSeconds = 1.2f;

    private readonly List<Guest> targets = new List<Guest>();
    private readonly List<Vector3> targetPositions = new List<Vector3>();
    private readonly List<float> targetBlocked = new List<float>();
    private readonly Dictionary<Guest, float> blockedUntil = new Dictionary<Guest, float>();

    /// <summary>清理封锁表时的临时篮子。每帧 new 一个 List 就白做了这次优化。</summary>
    private readonly List<Guest> pruneBuffer = new List<Guest>();

    private Guest currentTarget;
    private Guest escortGuest;      // v1.1 方向九：刚接待完、正领进屋的那位客人
    private float escortUntil;
    private Vector3 restSpot;
    private bool hasRestSpot;

    // ── 第 23 周：卡住检测 ──
    private Vector3 lastProgressPos;
    private float noMoveSeconds;
    private int abandonStreak;

    private bool onDuty;
    private bool spawned;
    private bool initialized;
    private bool resting;
    private float nextThink;

    public bool IsResting => resting;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null)
        {
            return;
        }

        GameObject go = new GameObject("InnWaiter");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<InnWaiter>();
    }

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }

        name = "InnWaiter";
        BuildVisual();
        ApplyColor(ColorIdle);
        ApplyDutyVisibility(false);
    }

    private void Update()
    {
        if (director == null)
        {
            director = InnDirector.Instance;
            if (director == null)
            {
                return;
            }
        }

        if (!initialized)
        {
            initialized = true;
            // 开局默认雇人（配置可关）。关掉后客人自己进屋，和 v0.2 完全一致
            onDuty = director.Config == null || director.Config.waiterOnDutyAtStart;
            if (onDuty)
            {
                stamina = BuildStamina();
            }

            ApplyColor(onDuty ? ColorIdle : ColorResting);
            ApplyDutyVisibility(onDuty);
        }

        HandleHireKey();

        if (!onDuty)
        {
            return;
        }

        if (!spawned)
        {
            SpawnAtHome();
        }

        float dt = Time.deltaTime;

        if (stamina == null)
        {
            stamina = BuildStamina();
        }

        // NavMesh 可能在开局之后才就绪（或第一次落点不在 NavMesh 上），
        // 这里持续重试：一旦能建 agent 就升级成真正的寻路，否则一直用直线兜底
        if (agent == null)
        {
            EnsureAgent();
        }

        // 第 15 周：营业中请师傅学了轻功，速度要当场变 ——
        // agent.speed 是建 agent 那一刻写死的，不会自己跟着词条走
        if (agent != null && !Mathf.Approximately(agent.speed, Speed()))
        {
            agent.speed = Speed();
        }

        stamina.Regenerate(dt, resting, IsWalking());
        UpdateRestState();

        if (Time.time >= nextThink)
        {
            nextThink = Time.time + ThinkInterval;
            Think();
        }

        Step();
        UpdateWalkAnimation();
    }

    /// <summary>
    /// 动作切换（骨骼动画）：到桌上完菜先播一轮「上菜」Serve；
    /// 其余按真实位移切——走动用端托盘的 Carry，站着 Idle。兜底模式下 IsWalking() 恒为 true，
    /// 不能拿它当动画开关，否则站着也一直迈腿。
    /// </summary>
    private void UpdateWalkAnimation()
    {
        if (characterAnim == null)
        {
            return;
        }

        if (Time.time < serveVisualUntil)
        {
            characterAnim.SetAction(CharacterAction.Serve);
            lastAnimPos = transform.position;
            return;
        }

        bool moving = agent != null && agent.isOnNavMesh
            ? agent.velocity.sqrMagnitude > 0.04f
            : (transform.position - lastAnimPos).sqrMagnitude > 0.000001f;
        characterAnim.SetAction(moving ? CharacterAction.Carry : CharacterAction.Idle);
        lastAnimPos = transform.position;
    }

    // ── 招聘 / 解雇 ──────────────────────────────────────

    /// <summary>
    /// H 键雇 / 解雇（完整界面是第 15 周的 N 键伙计面板；这里留一个快捷键方便 playtest 来回切）。
    /// 放在按键上而不是配置里，是为了让 playtest 能在一局里对比「有/没有跑堂」的差别。
    ///
    /// 这里**不做节流**：Input.GetKeyDown 只在按下的那一帧为 true，
    /// 任何"每 N 秒才检查一次"的优化都会把按键整个吃掉。
    /// </summary>
    private void HandleHireKey()
    {
        if (!GameInputGate.AllowsWorldInput || !Input.GetKeyDown(KeyCode.H))
        {
            return;
        }

        // 第 15 周：雇人开始收钱（雇金 + 当天工钱），扣钱与失败提示都在
        // InnDirector.TryHire 里。这里只管按结果给岗位自己的文案。
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return;
        }

        if (onDuty)
        {
            director.Fire(InnStaffRole.Waiter);
            UIToast.Show("店小二走了，客人改成自己进屋", 4f);
            return;
        }

        if (director.TryHire(InnStaffRole.Waiter))
        {
            UIToast.Show("雇了个店小二（H 键解雇）", 4f);
            InnAudio.Play(InnSfx.Coin);
        }
    }

    /// <summary>
    /// 切在岗状态。**只由 InnDirector.SetStaffOnDuty 调用** ——
    /// 第 15 周起雇人是要扣钱的，绕开导演直接改这里就会出现「人在岗但没扣钱」。
    /// </summary>
    public void SetOnDuty(bool value)
    {
        onDuty = value;
        if (onDuty && stamina == null)
        {
            stamina = BuildStamina();
        }

        if (!onDuty)
        {
            ClearTarget();
            ClearEscort();
            resting = false;
            hasRestSpot = false;
        }

        ApplyColor(onDuty ? ColorIdle : ColorResting);
        ApplyDutyVisibility(onDuty);
    }

    /// <summary>
    /// 重开一局时把跑堂拉回门口、体力回满。
    /// 跑堂是 DontDestroyOnLoad 的自举对象，不会随主体重开而重建 —— 不手动重置的话，
    /// 重开后会看到一个累瘫在上一局位置的小二，且他会继续用旧的体力值。
    /// </summary>
    public void ResetForNewSession()
    {
        ClearTarget();
        ClearEscort();
        blockedUntil.Clear();
        resting = false;
        hasRestSpot = false;
        spawned = false;

        // 卡住计数属于上一局：不清的话新局第一次卡顿就会直接触发 Warp
        noMoveSeconds = 0f;
        abandonStreak = 0;
        lastProgressPos = transform.position;

        if (stamina == null)
        {
            stamina = BuildStamina();
        }
        else
        {
            stamina.ResetToFull();
        }

        onDuty = director == null || director.Config == null || director.Config.waiterOnDutyAtStart;
        ApplyColor(onDuty ? ColorIdle : ColorResting);
        ApplyDutyVisibility(onDuty);
    }

    /// <summary>体力模型按配置建。配置读不到时用和 InnConfig 一致的默认值，不能返回 null。</summary>
    private InnWaiterStamina BuildStamina()
    {
        InnConfig cfg = director != null ? director.Config : null;
        return cfg != null
            ? new InnWaiterStamina(
                cfg.waiterStaminaMax,
                cfg.waiterServeCost,
                cfg.waiterIdleRegen,
                cfg.waiterWalkRegen,
                cfg.waiterRestRegen)
            : new InnWaiterStamina(100f, 20f, 6f, 2f, 20f);
    }

    // ── 体力与休息 ───────────────────────────────────────

    private void UpdateRestState()
    {
        if (stamina.IsTired && !resting)
        {
            // 累倒不去找椅子，就站在门口发呆 —— 那位客人会一直等到兜底超时，
            // 玩家看到的是「小二不干活」，而不是「小二累了」，所以必须先去找椅子
            resting = true;
            ClearTarget();
            ClearEscort();   // 累倒了就别跟着客人进屋了，先去找椅子
            FindRestSpot();
        }
        else if (resting && stamina.CanResume)
        {
            resting = false;
            hasRestSpot = false;
        }
    }

    /// <summary>休息点 = 最近的一把椅子。椅子本来就是「餐饮」需求件，多给一个用途不用新增美术。</summary>
    private void FindRestSpot()
    {
        hasRestSpot = false;
        restSpot = transform.position;

        FurniturePlacer placer = FindObjectOfType<FurniturePlacer>();
        if (placer == null || placer.PlacedObjects == null)
        {
            return;
        }

        IReadOnlyList<GameObject> placed = placer.PlacedObjects;
        float bestSqr = float.MaxValue;

        for (int i = 0; i < placed.Count; i++)
        {
            GameObject go = placed[i];
            if (go == null)
            {
                continue;
            }

            FurnitureItem item = go.GetComponent<FurnitureItem>();
            if (item == null || item.furnitureData == null
                || (item.furnitureData.furnitureId != InnWaiterChairId
                    && item.furnitureData.furnitureId != InnWaiterStoolId))
            {
                continue;
            }

            float sqr = (go.transform.position - transform.position).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                restSpot = go.transform.position;
                hasRestSpot = true;
            }
        }
    }

    /// <summary>椅子 id。写死在这里而不是查标签：椅子是「餐饮」需求件，用标签会跨语义复用。</summary>
    private const string InnWaiterChairId = "chair_01";
    private const string InnWaiterStoolId = "stool_01";

    // ── 决策 ─────────────────────────────────────────────

    private void Think()
    {
        // 客人池化后对象不会销毁，封锁表里的旧 key 必须靠客人回收时主动清；
        // 这里再兜一次"被外部销毁"造成的真空引用
        PruneBlocked();

        if (resting)
        {
            if (hasRestSpot)
            {
                MoveTo(restSpot);
                if (Arrived(restSpot))
                {
                    ApplyColor(ColorResting);
                }
            }

            ResetProgress();
            return;
        }

        // v1.1 方向九：刚领进屋的客人还在往座位 / 床边走 —— 跑堂跟着走同一段路，
        // 客人到位（开始吃 / 躺下）或超时就收工，再回门口待命
        if (escortGuest != null)
        {
            if (!escortGuest.IsEntering || escortGuest.IsUpstairs || Time.time >= escortUntil)
            {
                // Phase 4：客人已经从楼梯口上二楼了，跑堂只送到大堂楼梯口为止，不跟着上楼
                escortGuest = null;
            }
            else
            {
                ApplyColor(ColorServing);
                MoveTo(escortGuest.transform.position);
                ResetProgress();
                return;
            }
        }

        if (currentTarget != null && !IsServable(currentTarget))
        {
            // 目标跑了 / 家具被撤了 / 床位满了：立刻换人，不要黏在原地
            ClearTarget();
        }

        if (currentTarget == null)
        {
            currentTarget = PickTarget();
            if (currentTarget == null)
            {
                GoHome();
                ResetProgress();
                return;
            }

            ResetProgress();
        }

        ApplyColor(ColorServing);
        MoveTo(currentTarget.transform.position);

        if (Arrived(currentTarget.transform.position))
        {
            ResetProgress();
            TryServe();
            return;
        }

        // 第 23 周：走不到就得认。没有这段时，家具挖断 NavMesh 的局里
        // 跑堂会站在隔断这边一动不动，直到客人超时走人
        TrackProgress();
        if (InnWaiterStuckRules.ShouldAbandon(noMoveSeconds))
        {
            AbandonStuckTarget();
        }
    }

    /// <summary>按 Think 节拍累计"没挪动"的时长；一旦真的走动了就清零。</summary>
    private void TrackProgress()
    {
        Vector3 delta = transform.position - lastProgressPos;
        lastProgressPos = transform.position;

        if (InnWaiterStuckRules.CountsAsMove(delta.x, delta.z))
        {
            noMoveSeconds = 0f;
            abandonStreak = 0;   // 能在走就说明没被困住，累计次数清零
            return;
        }

        noMoveSeconds += ThinkInterval;
    }

    private void ResetProgress()
    {
        lastProgressPos = transform.position;
        noMoveSeconds = 0f;
    }

    /// <summary>
    /// 放弃当前目标：给这位客人上冷却（玩家仍可点他进屋），
    /// 连续放弃多次说明是自己被困住了，直接回门口重新落位。
    /// </summary>
    private void AbandonStuckTarget()
    {
        Guest stuck = currentTarget;
        ClearTarget();
        ResetProgress();

        if (stuck != null)
        {
            blockedUntil[stuck] = Time.time + BlockSeconds;
        }

        abandonStreak++;
        if (InnWaiterStuckRules.ShouldWarp(abandonStreak))
        {
            abandonStreak = 0;
            WarpToHome();
        }
    }

    /// <summary>把自己拽回门口附近最近的 NavMesh 点，清掉 agent 内部的失效路径。</summary>
    private void WarpToHome()
    {
        if (agent == null)
        {
            return;
        }

        Vector3 home = HomePosition();
        if (NavMesh.SamplePosition(home, out NavMeshHit hit, 8f, NavMesh.AllAreas))
        {
            agent.Warp(hit.position);
            transform.position = hit.position;
        }

        ResetProgress();
    }

    /// <summary>
    /// 客人被对象池回收时调用：清掉他的封锁记录。
    /// 不清的话，复用出来的新客人会继承上一位"被跳过"的 3 秒冷却 —— 表现为刚到店就没人管。
    /// </summary>
    public static void ForgetGuest(Guest guest)
    {
        if (Instance != null && guest != null)
        {
            Instance.blockedUntil.Remove(guest);
        }
    }

    private void PruneBlocked()
    {
        if (blockedUntil.Count == 0)
        {
            return;
        }

        pruneBuffer.Clear();
        foreach (KeyValuePair<Guest, float> pair in blockedUntil)
        {
            if (pair.Key == null)
            {
                pruneBuffer.Add(pair.Key);
            }
        }

        for (int i = 0; i < pruneBuffer.Count; i++)
        {
            blockedUntil.Remove(pruneBuffer[i]);
        }

        pruneBuffer.Clear();
    }

    private void TryServe()
    {
        Guest guest = currentTarget;
        ClearTarget();

        if (guest == null || director == null)
        {
            return;
        }

        if (director.TryServeGuest(guest, InnServeSource.Waiter, out int income))
        {
            stamina.SpendServing();
            ApplyColor(ColorIdle);
            // 小费在 TryServeGuest 里已经加进收入，这里只管声音
            // v1.1 方向九：客人真起步进屋了才跟（原地开吃的不跟）
            if (guest.IsEntering)
            {
                escortGuest = guest;
                escortUntil = Time.time + EscortSeconds;
            }
            else
            {
                // 原地吃完的客人：跑堂先做一轮「上菜」递盘动作再走
                serveVisualUntil = Time.time + ServeVisualSeconds;
            }

            return;
        }

        // 失败：给这位客人上冷却，别让跑堂在他面前反复试探
        blockedUntil[guest] = Time.time + BlockSeconds;
    }

    private Guest PickTarget()
    {
        IReadOnlyList<Guest> ready = director.ReadyGuests;
        if (ready == null || ready.Count == 0)
        {
            return null;
        }

        targets.Clear();
        targetPositions.Clear();
        targetBlocked.Clear();

        for (int i = 0; i < ready.Count; i++)
        {
            Guest g = ready[i];
            if (g == null)
            {
                continue;
            }

            blockedUntil.TryGetValue(g, out float until);
            targets.Add(g);
            targetPositions.Add(g.transform.position);
            targetBlocked.Add(until);
        }

        int index = InnWaiterPick.Nearest(transform.position, targetPositions, targetBlocked, Time.time);
        return index >= 0 && index < targets.Count ? targets[index] : null;
    }

    private bool IsServable(Guest guest)
    {
        if (guest == null || !guest.IsReady)
        {
            return false;
        }

        return !blockedUntil.TryGetValue(guest, out float until) || Time.time >= until;
    }

    private void ClearTarget()
    {
        currentTarget = null;
    }

    private void ClearEscort()
    {
        escortGuest = null;
    }

    /// <summary>没活干时回门口内侧待命，别堵在客人排队位上。</summary>
    private void GoHome()
    {
        Vector3 home = HomePosition();
        MoveTo(home);
        if (Arrived(home))
        {
            ApplyColor(ColorIdle);
        }
    }

    private Vector3 HomePosition()
    {
        if (director == null || director.Grid == null)
        {
            return transform.position;
        }

        GridSystem grid = director.Grid;
        Vector3 entry = grid.EntryWorldPosition;
        // 入口往里一格半：既看得见客流，又不挡住客人站位
        Vector3 inside = entry + new Vector3(1f, 0f, 1f) * (grid.cellSize * 1.5f);
        return inside;
    }

    // ── 移动 ─────────────────────────────────────────────

    private void SpawnAtHome()
    {
        spawned = true;

        // 先落位再建 agent：EnsureAgent 是围绕当前位置找最近的 NavMesh 点，
        // 顺序反过来会在世界原点附近找一个点，把那当成"家"
        transform.position = HomePosition();
        EnsureAgent();

        if (agent != null && agent.isOnNavMesh)
        {
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 4f, NavMesh.AllAreas))
            {
                agent.Warp(hit.position);
            }
        }

        // 站定在门口待客时面朝入口（模型 +Z 正面朝外，玩家能看到店小二正面）
        if (director != null && director.Grid != null)
        {
            Vector3 dir = director.Grid.EntryWorldPosition - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.0004f)
            {
                transform.rotation = Quaternion.LookRotation(dir);
            }
        }
    }

    private void EnsureAgent()
    {
        if (agent != null || !InnNavMesh.IsReady)
        {
            return;
        }

        if (!NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3f, NavMesh.AllAreas))
        {
            // 落点不在 NavMesh 上：不硬加 agent，否则 Unity 会每帧刷 "Failed to create agent"
            return;
        }

        agent = gameObject.AddComponent<NavMeshAgent>();
        agent.radius = 0.26f;
        agent.height = 1.55f;
        agent.baseOffset = 0f;
        agent.speed = Speed();
        agent.acceleration = 12f;
        agent.angularSpeed = 720f;
        agent.stoppingDistance = 0.75f;
        agent.autoBraking = true;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
        agent.Warp(hit.position);
    }

    private void MoveTo(Vector3 worldPos)
    {
        if (agent != null && agent.isOnNavMesh)
        {
            agent.SetDestination(worldPos);
            return;
        }

        // 兜底：没 NavMesh 就直线走。会穿家具，但至少能演示「有人跑堂」，
        // 而且玩家漏跑烘焙工具时不至于看到一个站着不动的假人
        Vector3 flat = worldPos;
        flat.y = transform.position.y;
        transform.position = Vector3.MoveTowards(transform.position, flat, Speed() * Time.deltaTime);
        FaceTowards(flat);
    }

    private bool Arrived(Vector3 worldPos)
    {
        if (agent != null && agent.isOnNavMesh)
        {
            if (agent.pathPending)
            {
                return false;
            }

            return agent.remainingDistance <= agent.stoppingDistance + 0.05f;
        }

        Vector3 flat = worldPos;
        flat.y = transform.position.y;
        return (transform.position - flat).sqrMagnitude <= FallbackArriveDistance * FallbackArriveDistance;
    }

    private bool IsWalking()
    {
        if (agent != null && agent.isOnNavMesh)
        {
            return agent.velocity.sqrMagnitude > 0.01f;
        }

        return true;   // 兜底模式下 MoveTo 每帧都在推，按「在走」算恢复速率
    }

    private float Speed()
    {
        if (director == null || director.Config == null)
        {
            return 2.2f;
        }

        // 第 15 周：轻功。倍率在 InnDirector 里算（词条等级 × 配置倍率），
        // 这里只管乘上去 —— 跑堂自己不判「学没学轻功」
        return director.Config.waiterSpeed * director.WaiterSpeedMultiplier;
    }

    private void FaceTowards(Vector3 worldPos)
    {
        Vector3 dir = worldPos - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.0004f)
        {
            transform.rotation = Quaternion.LookRotation(dir);
        }
    }

    private void Step()
    {
        if (agent != null && agent.isOnNavMesh && agent.velocity.sqrMagnitude > 0.01f)
        {
            FaceTowards(transform.position + agent.velocity);
        }
    }

    // ── 表现 ─────────────────────────────────────────────

    private void BuildVisual()
    {
        gameObject.layer = 2;

        // 店小二真实模型（char_staff_waiter，白衣蓝围腰 + 肩毛巾 + 托盘）
        GameObject model = CharacterVisuals.Attach(transform, CharacterVisuals.StaffModelId(InnStaffRole.Waiter), "Model");
        characterAnim = model != null ? model.GetComponent<CharacterAnim>() : null;

        // 脚下状态环：待客=蓝、接客=金、歇脚=灰（改色只染色环，模型保持调色板配色）
        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        marker.name = "StateMarker";
        marker.layer = 2;
        marker.transform.SetParent(transform, false);
        marker.transform.localScale = new Vector3(0.50f, 0.012f, 0.50f);
        marker.transform.localPosition = new Vector3(0f, 0.02f, 0f);
        Collider markerCollider = marker.GetComponent<Collider>();
        if (markerCollider != null)
        {
            Destroy(markerCollider);
        }

        markerRenderer = marker.GetComponent<Renderer>();
        List<Renderer> list = new List<Renderer>();
        if (model != null)
        {
            list.AddRange(model.GetComponentsInChildren<Renderer>(true));
        }
        if (markerRenderer != null)
        {
            list.Add(markerRenderer);
        }
        renderers = list.ToArray();
        propertyBlock = new MaterialPropertyBlock();
    }

    private void ApplyDutyVisibility(bool visible)
    {
        if (renderers == null)
        {
            return;
        }

        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
            {
                renderers[i].enabled = visible;
            }
        }
    }

    private void ApplyColor(Color color)
    {
        if (markerRenderer == null || propertyBlock == null)
        {
            return;
        }

        markerRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetColor(ColorId, color);
        propertyBlock.SetColor(BaseColorId, color);
        markerRenderer.SetPropertyBlock(propertyBlock);
    }

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        // 场景卸载时卸掉烘焙数据，避免编辑器里第二次进播放还留着上一份
        InnNavMesh.Uninstall();
    }
}
