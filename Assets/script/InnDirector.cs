using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// HUD 展示用的当日状态快照（值类型，避免 HUD 直接读玩法内部字段）。
/// </summary>
public struct InnHudState
{
    public int day;
    public int silver;
    public float satisfaction;
    public bool hasGuest;
    public string guestName;
    public string guestNeed;
    public float patience01;
    public float patienceSeconds;
    public string toast;
}

/// <summary>
/// 一天结束时落定的经营数据。playtest 埋点用它落 CSV，日结面板用它的前四个字段。
/// </summary>
public struct InnDayReport
{
    public int day;
    public int guests;          // 当日实际到店人数
    public int served;          // 需求被满足并入住
    public int lost;            // 耐心耗尽离场
    public int income;
    public int expense;
    public int silverEnd;
    public float satisfaction;
    public int gridWidth;
    public int gridHeight;
    public int furnitureCount;
    public string layoutSignature;   // 家具构成摘要，用于对照"不同布局 → 不同结果"
    public string lostBreakdown;     // 丢客原因分布，如 "文人:缺少屏风×2;侠客:没有床×1"
    public float seconds;            // 这一天实际耗时
}

/// <summary>
/// 日循环导演：错峰放客 → 判定需求 → 收入/惩罚结算 → 日终出报表 → 次日。
/// 银两走 PlayerWallet（唯一真源），需求判定走 NeedMatcher（本类只负责组装布置快照）。
/// </summary>
public class InnDirector : MonoBehaviour
{
    public static InnDirector Instance { get; private set; }

    [Header("数据（留空则从 Resources 加载，再退回内置默认值）")]
    [SerializeField] private InnConfig config;
    [SerializeField] private List<GuestData> guestPool = new List<GuestData>();

    [Header("场景引用（留空自动查找）")]
    [SerializeField] private FurniturePlacer furniturePlacer;
    [SerializeField] private GridSystem gridSystem;

    [Header("节奏")]
    [Tooltip("到达间隔倍率：测试时调小可加速，1 = 按 InnConfig")]
    [SerializeField] private float spawnIntervalScale = 1f;
    [Tooltip("开局到第一位客人的延迟（秒）")]
    [SerializeField] private float firstGuestDelay = 3f;
    [Tooltip("日结面板关闭到次日的延迟（秒）")]
    [SerializeField] private float nextDayDelay = 1.5f;

    [Header("满意度")]
    [SerializeField] private float initialSatisfaction = 60f;
    [Tooltip("成功接待一位客人涨的满意度")]
    [SerializeField] private float serveSatisfactionGain = 3f;

    private const float SnapshotLifetime = 0.25f;

    private readonly List<Guest> activeGuests = new List<Guest>();
    private readonly List<PlacedFurnitureInfo> snapshot = new List<PlacedFurnitureInfo>();
    private readonly Dictionary<string, int> lostByReason = new Dictionary<string, int>();
    private static readonly FurnitureTag[] EmptyTags = new FurnitureTag[0];

    private int day = 1;
    private int dayIncome;
    private int dayExpense;
    private float satisfaction;
    private int spawnedToday;
    private int servedToday;
    private int lostToday;
    private int targetGuestsToday;
    private float nextSpawnTime;
    private float dayStartedAt;
    private float snapshotValidUntil;
    private bool dayRunning;
    private bool waitingForReport;
    private int lastSilver;
    private string toast;
    private float toastUntil;
    private int sessionId;

    /// <summary>一天结束（日结落定）时触发，供 playtest 埋点使用。日结面板关闭前就已发出。</summary>
    public event System.Action<InnDayReport> OnDaySettled;

    public int Day => day;

    public bool IsDayRunning => dayRunning;

    /// <summary>当前生效的经营配置（playtest 需要读数值时用）。</summary>
    public InnConfig Config => config;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (config == null)
        {
            config = Resources.Load<InnConfig>("InnConfig");
        }

        if (config == null)
        {
            // 没跑过「客栈/生成客人数据」菜单时的兜底，数值与 doc/demo_tuning.csv 一致
            config = ScriptableObject.CreateInstance<InnConfig>();
            config.name = "InnConfig(内置默认)";
        }

        if (guestPool == null || guestPool.Count == 0)
        {
            guestPool = new List<GuestData>(Resources.LoadAll<GuestData>("Guests"));
        }

        if (guestPool.Count == 0)
        {
            guestPool = CreateDefaultGuests();
        }

        satisfaction = initialSatisfaction;
    }

    private IEnumerator Start()
    {
        if (furniturePlacer == null)
        {
            furniturePlacer = FindObjectOfType<FurniturePlacer>();
        }

        if (gridSystem == null && furniturePlacer != null)
        {
            gridSystem = furniturePlacer.gridSystem;
        }

        if (gridSystem == null)
        {
            gridSystem = FindObjectOfType<GridSystem>();
        }

        // 主界面还开着就不算营业时间：等 HUD 打开（EnterGame）后再开局
        while (UIManager.Instance == null || !UIManager.Instance.IsOpen<HUDPanel>())
        {
            yield return null;
        }

        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet != null)
        {
            lastSilver = wallet.Silver;
            wallet.OnSilverChanged += HandleSilverChanged;
        }
        else
        {
            Debug.LogWarning("[InnDirector] 场景缺少 PlayerWallet，客人收入不会结算。");
        }

        yield return DayLoop(sessionId);
    }

    private void OnDestroy()
    {
        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet != null)
        {
            wallet.OnSilverChanged -= HandleSilverChanged;
        }

        UIManager ui = UIManager.Instance;
        if (ui != null)
        {
            ui.OnPanelClosed -= HandlePanelClosed;
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>
    /// 日循环。sid 是会话号：RestartSession 会自增它，旧协程在下一次检查点自行退出，
    /// 避免重开后出现两条日循环同时跑。
    /// </summary>
    private IEnumerator DayLoop(int sid)
    {
        while (sid == sessionId)
        {
            StartDay();
            yield return WaitForDayEnd(sid);
            if (sid != sessionId)
            {
                yield break;
            }

            yield return EndDay(sid);
        }
    }

    private void StartDay()
    {
        dayIncome = 0;
        dayExpense = 0;
        spawnedToday = 0;
        servedToday = 0;
        lostToday = 0;
        dayStartedAt = Time.time;
        lostByReason.Clear();

        // 客流随扩建次数上涨：扩建只给格子时对玩家是纯支出（实测 3 天内是负收益），
        // 加上客流加成后「扩地 = 更多客人 = 更高收入」，才构成可权衡的投入。
        int expandBonus = 0;
        InnExpansion expansion = InnExpansion.Instance;
        if (expansion != null && config != null && config.expandGuestBonus > 0)
        {
            expandBonus = Mathf.Max(0, expansion.ExpandCount) * config.expandGuestBonus;
        }

        int guestMin = config.guestsPerDayMin + expandBonus;
        int guestMax = config.guestsPerDayMax + expandBonus;
        targetGuestsToday = Random.Range(guestMin, guestMax + 1);
        nextSpawnTime = Time.time + Mathf.Max(0.5f, firstGuestDelay);
        dayRunning = true;

        PlayerWallet wallet = PlayerWallet.Instance;
        lastSilver = wallet != null ? wallet.Silver : 0;

        string expandHint = expandBonus > 0 ? $"（扩建 +{expandBonus}）" : string.Empty;
        ShowToast($"第 {day} 日开始 · 预计来客 {targetGuestsToday} 位{expandHint} · B 买家具 · 左上角可扩建", 6f);
        Debug.Log($"[InnDirector] 第 {day} 日开始，预计来客 {targetGuestsToday} 位{expandHint}");
    }

    private IEnumerator WaitForDayEnd(int sid)
    {
        while (sid == sessionId)
        {
            if (spawnedToday < targetGuestsToday && Time.time >= nextSpawnTime)
            {
                SpawnGuest();
                spawnedToday++;
                float interval = Random.Range(config.spawnIntervalMin, config.spawnIntervalMax);
                nextSpawnTime = Time.time + Mathf.Max(0.5f, interval * Mathf.Max(0.01f, spawnIntervalScale));
            }

            if (spawnedToday >= targetGuestsToday && activeGuests.Count == 0)
            {
                yield break;
            }

            yield return null;
        }
    }

    private IEnumerator EndDay(int sid)
    {
        dayRunning = false;
        InnDayReport report = BuildDayReport();
        Debug.Log(
            $"[InnDirector] 第 {day} 日结：到店 {report.guests}，入住 {report.served}，流失 {report.lost}，" +
            $"收入 {dayIncome}，支出 {dayExpense}，满意度 {satisfaction:F1}，布局 {report.layoutSignature}");

        // 先埋点再弹面板：即使玩家中途退出，这一天的数据也已经落盘
        OnDaySettled?.Invoke(report);

        UIManager ui = UIManager.Instance;
        if (ui != null)
        {
            ui.OnPanelClosed -= HandlePanelClosed;
            ui.OnPanelClosed += HandlePanelClosed;

            DailyReportPanel panel = UIManager.ShowPanel<DailyReportPanel>(
                day, dayIncome, dayExpense, satisfaction,
                report.lostBreakdown, report.guests, report.served, report.lost);
            if (panel != null)
            {
                waitingForReport = true;
                while (waitingForReport && sid == sessionId)
                {
                    yield return null;
                }
            }

            waitingForReport = false;
            ui.OnPanelClosed -= HandlePanelClosed;
        }

        if (sid != sessionId)
        {
            yield break;
        }

        day++;
        yield return new WaitForSeconds(Mathf.Max(0f, nextDayDelay));
    }

    /// <summary>把当日统计组装成 playtest 报告（不触发任何副作用）。</summary>
    private InnDayReport BuildDayReport()
    {
        PlayerWallet wallet = PlayerWallet.Instance;
        Vector2Int grid = gridSystem != null ? gridSystem.gridSize : Vector2Int.zero;
        IReadOnlyList<GameObject> placed = furniturePlacer != null ? furniturePlacer.PlacedObjects : null;

        return new InnDayReport
        {
            day = day,
            guests = spawnedToday,
            served = servedToday,
            lost = lostToday,
            income = dayIncome,
            expense = dayExpense,
            silverEnd = wallet != null ? wallet.Silver : 0,
            satisfaction = satisfaction,
            gridWidth = grid.x,
            gridHeight = grid.y,
            furnitureCount = placed != null ? placed.Count : 0,
            layoutSignature = BuildLayoutSignature(placed),
            lostBreakdown = BuildLostBreakdown(),
            seconds = Mathf.Max(0f, Time.time - dayStartedAt)
        };
    }

    /// <summary>布局摘要：按家具摆放顺序拼「id×数量」，用于对照不同布局的结果差异（失败信号 A）。</summary>
    private static string BuildLayoutSignature(IReadOnlyList<GameObject> placed)
    {
        if (placed == null || placed.Count == 0)
        {
            return "empty";
        }

        Dictionary<string, int> counts = new Dictionary<string, int>();
        for (int i = 0; i < placed.Count; i++)
        {
            GameObject go = placed[i];
            if (go == null)
            {
                continue;
            }

            FurnitureItem item = go.GetComponent<FurnitureItem>();
            string id = item != null && item.furnitureData != null
                ? item.furnitureData.furnitureId
                : go.name;

            if (string.IsNullOrEmpty(id))
            {
                id = "unknown";
            }

            counts.TryGetValue(id, out int n);
            counts[id] = n + 1;
        }

        List<string> parts = new List<string>(counts.Count);
        foreach (KeyValuePair<string, int> pair in counts)
        {
            parts.Add(pair.Value > 1 ? $"{pair.Key}x{pair.Value}" : pair.Key);
        }

        parts.Sort(System.StringComparer.Ordinal);
        return string.Join("|", parts);
    }

    /// <summary>丢客原因分布，如「文人:缺少屏风x2;侠客:没有床x1」。空表示当天无人流失。</summary>
    private string BuildLostBreakdown()
    {
        if (lostByReason.Count == 0)
        {
            return "none";
        }

        List<string> parts = new List<string>(lostByReason.Count);
        foreach (KeyValuePair<string, int> pair in lostByReason)
        {
            parts.Add(pair.Value > 1 ? $"{pair.Key}x{pair.Value}" : pair.Key);
        }

        parts.Sort(System.StringComparer.Ordinal);
        return string.Join(";", parts);
    }

    private void HandlePanelClosed(string panelId)
    {
        if (panelId == "DailyReport")
        {
            waitingForReport = false;
        }
    }

    /// <summary>
    /// 记录当日支出：钱包的负向变化（买家具/扩建/罚款）都算支出；
    /// 正向变化是客人收入，已在 OnGuestServed 里显式累计，不重复计。
    /// </summary>
    private void HandleSilverChanged(int value)
    {
        int delta = value - lastSilver;
        if (delta < 0 && dayRunning)
        {
            dayExpense += -delta;
        }

        lastSilver = value;
    }

    // ── 客人 ─────────────────────────────────────────────

    private void SpawnGuest()
    {
        GuestData data = PickGuest();
        if (data == null)
        {
            return;
        }

        float cell = gridSystem != null ? gridSystem.cellSize : 1f;
        Vector3 entry = gridSystem != null ? gridSystem.EntryWorldPosition : Vector3.zero;
        Vector3 outside = entry + new Vector3(-cell, 0f, -cell) * 1.2f;
        Vector3 waitSpot = Vector3.Lerp(entry, outside, 0.75f)
                           + new Vector3(Random.Range(-0.15f, 0.15f), 0f, Random.Range(-0.15f, 0.15f)) * cell;

        GameObject go = new GameObject($"Guest_{data.guestTypeId}");
        Guest guest = go.AddComponent<Guest>();
        guest.Initialize(data, this, outside, waitSpot);
        activeGuests.Add(guest);
    }

    private GuestData PickGuest()
    {
        if (guestPool == null || guestPool.Count == 0)
        {
            return null;
        }

        return guestPool[Random.Range(0, guestPool.Count)];
    }

    /// <summary>由 Guest 在离场/入住时回调，从活跃列表摘掉（日结靠它判断当天是否跑完）。</summary>
    public void NotifyGuestFinished(Guest guest)
    {
        if (guest != null)
        {
            activeGuests.Remove(guest);
        }
    }

    /// <summary>客人需求被满足：结算收入（银两唯一入口 PlayerWallet.Add）。</summary>
    public void OnGuestServed(Guest guest, int income)
    {
        dayIncome += Mathf.Max(0, income);
        servedToday++;
        satisfaction = Mathf.Clamp(satisfaction + serveSatisfactionGain, 0f, 100f);

        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet != null && income > 0)
        {
            wallet.Add(income);
        }

        string name = guest != null && guest.Data != null ? guest.Data.displayName : "客人";
        ShowToast($"{name} 满意入住 +{income}");
    }

    /// <summary>客人耐心耗尽：按 GuestData.failBehavior 扣满意度/扣银两。</summary>
    public void OnGuestLeft(Guest guest, string reason)
    {
        GuestData data = guest != null ? guest.Data : null;
        if (data == null)
        {
            return;
        }

        string detail;
        switch (data.failBehavior)
        {
            case GuestFailBehavior.LeaveWithPenalty:
            {
                PlayerWallet wallet = PlayerWallet.Instance;
                bool paid = wallet != null
                            && data.failSilverPenalty > 0
                            && wallet.TrySpend(data.failSilverPenalty);
                if (!paid)
                {
                    satisfaction = Mathf.Clamp(satisfaction - data.failSatisfactionPenalty, 0f, 100f);
                }

                detail = paid ? $"扣 {data.failSilverPenalty} 银两" : "差评";
                break;
            }
            case GuestFailBehavior.CauseTrouble:
                satisfaction = Mathf.Clamp(satisfaction - data.failSatisfactionPenalty * 2f, 0f, 100f);
                detail = "闹事，满意度大跌";
                break;
            default:
                satisfaction = Mathf.Clamp(satisfaction - data.failSatisfactionPenalty, 0f, 100f);
                detail = "差评";
                break;
        }

        lostToday++;

        // 按「客人:原因」聚合，日结时能直接看出是缺哪件家具导致的流失
        string key = $"{data.displayName}:{(string.IsNullOrEmpty(reason) ? "需求未满足" : reason)}";
        lostByReason.TryGetValue(key, out int count);
        lostByReason[key] = count + 1;

        ShowToast($"{data.displayName} 走了：{reason}（{detail}）", 6f);
    }

    // ── 布置判定（NeedMatcher 的唯一入口）────────────────

    /// <summary>当前布置是否满足该客人需求。</summary>
    public bool IsSatisfied(GuestData data)
    {
        return NeedMatcher.Matches(data, GetSnapshot());
    }

    /// <summary>命中后的收入（房费 × 倍率 + 餐饮）。</summary>
    public int CalculateIncome(GuestData data)
    {
        return config != null
            ? NeedMatcher.CalculateIncome(data, GetSnapshot(), config.baseRoomFee, config.mealPrice)
            : 0;
    }

    /// <summary>未满足的原因文案（"没有床"/"缺少屏风"/"屏风离入口太近"）。</summary>
    public string DescribeMissing(GuestData data)
    {
        return NeedMatcher.DescribeMissing(data, GetSnapshot());
    }

    /// <summary>
    /// 组装"已放置家具 → 标签 + 到入口曼哈顿距离"的快照，短时缓存避免每帧重建。
    /// </summary>
    private IReadOnlyList<PlacedFurnitureInfo> GetSnapshot()
    {
        if (Time.time < snapshotValidUntil)
        {
            return snapshot;
        }

        snapshot.Clear();

        if (furniturePlacer != null && gridSystem != null)
        {
            IReadOnlyList<GameObject> placed = furniturePlacer.PlacedObjects;
            for (int i = 0; i < placed.Count; i++)
            {
                GameObject go = placed[i];
                if (go == null)
                {
                    continue;
                }

                FurnitureItem item = go.GetComponent<FurnitureItem>();
                if (item == null || item.furnitureData == null)
                {
                    continue;
                }

                FurnitureTag[] tags = ToTagArray(item.furnitureData.providesTags);
                if (tags.Length == 0)
                {
                    continue;   // 纯装饰家具不参与玩法判定
                }

                int distance = gridSystem.GetDistanceToEntry(go.transform.position);
                snapshot.Add(new PlacedFurnitureInfo(tags, distance));
            }
        }

        snapshotValidUntil = Time.time + SnapshotLifetime;
        return snapshot;
    }

    private static FurnitureTag[] ToTagArray(List<FurnitureTag> tags)
    {
        return tags == null || tags.Count == 0 ? EmptyTags : tags.ToArray();
    }

    // ── HUD ─────────────────────────────────────────────

    /// <summary>HUD 每帧（限频）拉取的当日状态。</summary>
    public InnHudState GetHudState()
    {
        PlayerWallet wallet = PlayerWallet.Instance;

        InnHudState state = new InnHudState
        {
            day = day,
            silver = wallet != null ? wallet.Silver : 0,
            satisfaction = satisfaction,
            toast = Time.time < toastUntil ? toast : null
        };

        Guest focus = GetFocusGuest();
        if (focus != null && focus.Data != null)
        {
            string missing = DescribeMissing(focus.Data);
            string need = string.IsNullOrEmpty(focus.Data.requirementHint) ? missing : focus.Data.requirementHint;
            bool satisfied = missing == "需求已满足";

            state.hasGuest = true;
            state.guestName = focus.Data.displayName;
            state.guestNeed = satisfied || string.IsNullOrEmpty(missing) ? need : $"{need}｜{missing}";
            state.patience01 = focus.PatienceNormalized;
            state.patienceSeconds = focus.RemainingPatience;
        }
        else
        {
            state.hasGuest = false;
            state.guestName = string.Empty;
            state.guestNeed = dayRunning ? "等待客人上门…" : "打烊结算中";
            state.patience01 = 0f;
            state.patienceSeconds = 0f;
        }

        return state;
    }

    /// <summary>焦点客人：正在等待且耐心最少的那位（最紧急）。</summary>
    private Guest GetFocusGuest()
    {
        Guest focus = null;
        for (int i = 0; i < activeGuests.Count; i++)
        {
            Guest guest = activeGuests[i];
            if (guest == null || guest.Data == null)
            {
                continue;
            }

            if (focus == null)
            {
                focus = guest;
                continue;
            }

            if (guest.IsWaiting && (!focus.IsWaiting || guest.RemainingPatience < focus.RemainingPatience))
            {
                focus = guest;
            }
        }

        return focus;
    }

    private void ShowToast(string message, float seconds = 4f)
    {
        toast = message;
        toastUntil = Time.time + Mathf.Max(0.5f, seconds);
    }

    // ── 调试 / playtest ──────────────────────────────────

    /// <summary>playtest 用的时间倍速（1 = 正常）。只改 Time.timeScale，不动任何数值。</summary>
    public float TimeScale
    {
        get => Time.timeScale;
        set => Time.timeScale = Mathf.Clamp(value, 0.5f, 8f);
    }

    /// <summary>
    /// 重开一局：清客人、清家具（含存档）、网格回基准尺寸、钱包回起始银两、天数回第 1 天。
    /// 用于 playtest 不退出运行就换一套摆法重来。
    /// </summary>
    public void RestartSession()
    {
        sessionId++;
        StopAllCoroutines();

        waitingForReport = false;
        dayRunning = false;

        for (int i = activeGuests.Count - 1; i >= 0; i--)
        {
            if (activeGuests[i] != null)
            {
                Destroy(activeGuests[i].gameObject);
            }
        }

        activeGuests.Clear();

        if (furniturePlacer != null)
        {
            furniturePlacer.ClearAll();
        }

        if (gridSystem != null)
        {
            if (config != null)
            {
                // Expand 支持负增量：从扩建后的尺寸缩回基准，左下角世界坐标同样保持不变
                gridSystem.Expand(
                    config.gridSize.x - gridSystem.gridSize.x,
                    config.gridSize.y - gridSystem.gridSize.y);
            }

            gridSystem.ClearOccupancy();
        }

        UIManager ui = UIManager.Instance;
        if (ui != null)
        {
            ui.Close("DailyReport");
            ui.Close("Shop");
        }

        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet != null)
        {
            wallet.ResetToInitial();
            lastSilver = wallet.Silver;
        }

        day = 1;
        satisfaction = initialSatisfaction;
        dayIncome = 0;
        dayExpense = 0;
        spawnedToday = 0;
        servedToday = 0;
        lostToday = 0;
        lostByReason.Clear();
        snapshotValidUntil = 0f;
        toast = null;
        toastUntil = 0f;
        Time.timeScale = 1f;

        StartCoroutine(DayLoop(sessionId));
        ShowToast("已重开一局：家具清空、银两归位、回到第 1 天", 5f);
    }

    /// <summary>立刻来一位客人（调试用）。</summary>
    public void SpawnGuestNow()
    {
        if (!dayRunning)
        {
            return;
        }

        SpawnGuest();
        spawnedToday++;
    }

    /// <summary>立刻打烊出报表（调试用）：剩余客人无惩罚离场。</summary>
    public void EndDayNow()
    {
        if (!dayRunning)
        {
            return;
        }

        spawnedToday = targetGuestsToday;
        for (int i = activeGuests.Count - 1; i >= 0; i--)
        {
            if (activeGuests[i] != null)
            {
                activeGuests[i].ForceDismiss();
            }
        }
    }

    /// <summary>没有生成客人资产时的兜底配置，数值取自 doc/demo_tuning.csv。</summary>
    private static List<GuestData> CreateDefaultGuests()
    {
        return new List<GuestData>
        {
            MakeGuest("traveler", "普通旅人", 1.0f, 30f, FurnitureTag.Lodging, 0,
                "通衢：有床即可", GuestFailBehavior.BadReview, 8f),
            MakeGuest("scholar", "文人", 1.3f, 20f, FurnitureTag.Quiet, 4,
                "静修：屏风 + 远离入口", GuestFailBehavior.LeaveWithPenalty, 10f),
            MakeGuest("swordsman", "侠客", 1.4f, 25f, FurnitureTag.Weapon, 0,
                "兵器：兵器架", GuestFailBehavior.CauseTrouble, 12f)
        };
    }

    private static GuestData MakeGuest(
        string id,
        string displayName,
        float feeMultiplier,
        float patience,
        FurnitureTag requiredTag,
        int minDistance,
        string hint,
        GuestFailBehavior failBehavior,
        float failSatisfactionPenalty)
    {
        GuestData data = ScriptableObject.CreateInstance<GuestData>();
        data.name = $"Guest_{id}(内置默认)";
        data.guestTypeId = id;
        data.displayName = displayName;
        data.roomFeeMultiplier = feeMultiplier;
        data.wantsMeal = true;
        data.requiredTag = requiredTag;
        data.minDistanceToEntry = minDistance;
        data.requirementHint = hint;
        data.patienceSeconds = patience;
        data.failBehavior = failBehavior;
        data.failSilverPenalty = failBehavior == GuestFailBehavior.LeaveWithPenalty ? 10 : 0;
        data.failSatisfactionPenalty = failSatisfactionPenalty;
        return data;
    }
}
