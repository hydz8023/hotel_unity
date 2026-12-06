using System.Collections;
using System.Collections.Generic;
using System.Text;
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
    public int bedsUsed;      // 今日已占铺位（一张床每天只接一位客人）
    public int bedsTotal;     // 今日总铺位 = 床数 × InnConfig.bedCapacityPerDay
    public int reputation;    // 当前声誉（长期口碑，决定本镇客流分配）
    public int stolenToday;   // 今日被对街分走的客人数
    public int townFlow;      // 今日本镇总客流（分走之前）

    // ── 第 11 周：菜单 / 食材 / 厨房 ──
    public string stockText;  // 「米 12 · 菜 8 · 肉 4 · 酒 2」
    public string menuText;   // 「今日 3 道：白粥、清炒时蔬、阳春面」
    public string kitchenText;// 「厨房 2 单（红烧肉 8s）」/「厨房空闲」
    public bool hasCook;      // 有没有雇厨子（决定厨房会不会自己转）
    public bool outOfStock;   // 今天出过缺料（HUD 用红色提示玩家补货）

    // ── 第 12 周：客房标签 ──
    public int taggedRooms;   // 挂了牌的房间数（对外出售标签的）
    public bool stewardOnDuty;// 掌柜在不在岗（分房精挑 + 标签溢价）

    // ── 第 13 周：等级与钱庄 ──
    public int innRank;       // 客栈等级 1–4（HUD 左上角显示「小店 Lv2」，名字走 InnRank.Label）
    public int loanPrincipal;// 当前欠款（>0 时 HUD 显示「欠 N」）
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
    public int bedsUsed;             // 当天用掉的铺位（= 入住的床位数）
    public int bedsTotal;            // 当天总铺位 = 床数 × 每床每日接待数
    public int townFlow;             // 当日本镇总客流（对街分走之前）
    public int rivalStolen;          // 被对街分走的客人数
    public int reputation;           // 当天结束时的声誉
    public int rivalReputation;      // 当天结束时对街的声誉
    public int questsDone;           // 当天结束时已完成的委托数
    public int questsTotal;          // 委托总数
    public int waiterServed;         // 当天由店小二引路入住的客人数（0 = 没雇人或跑堂没赶上）

    // ── 第 11 周：菜谱与食材（不进 CSV，只在日结面板显示；加列会让旧日志的行对不齐）──
    public int mealIncome;           // 当天餐饮部分收入（与 income 里的餐饮一致）
    public int ingredientCost;       // 当天食材支出（自动进货 + 手动采买）
    public int dishesSold;           // 当天实际端出去的菜数（≠ 入住人数：缺料时有人吃不上）
    public int outOfStock;           // 当天因为缺料没吃上饭的人数
    public int menuCount;            // 当天在售菜数
    public int kitchenFlushed;       // 打烊时还压在厨房、被强制出掉的单数

    // ── 第 12 周：客房标签（同样不进 CSV）──
    public int roomsTagged;          // 当天挂了牌的房间数
    public int roomTagMatched;       // 客人要标签房、并且真住上了的位数
    public int roomTagMissed;        // 客人要标签房、只住到普通房（或没房）的位数
    public int roomTagPremium;       // 标签溢价合计（两）
    public bool stewardOnDuty;       // 当天有没有掌柜

    // ── 第 13 周：等级与钱庄（同样不进 CSV）──
    public int innRank;              // 当天结束时的客栈等级
    public int loanPrincipal;        // 当天结束时的欠款本金
    public int loanInterest;         // 当天扣掉的日息（滚进本金的记 0，另看 loanRolled）
    public int loanRolled;           // 当天付不出、滚进本金的利息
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

    /// <summary>房间已满时的流失原因文案（HUD 与日结共用）。口径唯一来源是 InnRoomLayout。</summary>
    public const string BedFullReason = InnRoomLayout.FullReason;

    private readonly List<Guest> activeGuests = new List<Guest>();
    private readonly List<PlacedFurnitureInfo> snapshot = new List<PlacedFurnitureInfo>();
    private readonly Dictionary<string, int> lostByReason = new Dictionary<string, int>();
    private readonly InnRoomLedger roomLedger = new InnRoomLedger();
    private readonly List<RoomInfo> rooms = new List<RoomInfo>();
    private static readonly FurnitureTag[] EmptyTags = new FurnitureTag[0];

    // ── 第 11 周：菜单、食材、厨房（都是纯 C#，可脱场景自检）──
    private readonly InnInventory inventory = new InnInventory();
    private readonly InnMenu menu = new InnMenu();
    private readonly InnKitchen kitchen = new InnKitchen();
    private int ingredientCostToday;
    private int dishesSoldToday;
    private int outOfStockToday;
    private int kitchenFlushedToday;
    private int roomTagMatchedToday;
    private int roomTagMissedToday;
    private int roomTagPremiumToday;

    // ── 第 13 周：等级与钱庄 ──
    private readonly InnBank bank = new InnBank();
    private int innRank = InnRank.MinLevel;
    private int loanInterestToday;
    private int loanRolledToday;

    /// <summary>还款不该被算成「今日经营支出」—— 那是资产/负债的置换，不是亏钱。</summary>
    private bool suppressExpenseTracking;

    private InnReputation reputation = new InnReputation();
    private InnRival rival;
    private int townFlowToday;
    private int stolenToday;

    private int day = 1;
    private int dayIncome;
    private int dayExpense;
    private float satisfaction;
    private int spawnedToday;
    private int servedToday;
    private int mealIncomeToday;    // 当天餐饮部分合计（日结拆账用）
    private int mealsServedToday;   // 当天吃到饭的人数
    private int waiterServedToday;
    private int lostToday;
    private int targetGuestsToday;
    private float nextSpawnTime;
    private float kitchenEmptySince = -1f;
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

    /// <summary>一位客人入住并结算收入后触发，供委托板推进进度（此时银两与满意度都已到账）。</summary>
    public event System.Action<GuestData> GuestServed;

    public int Day => day;

    /// <summary>会话号：RestartSession 会自增，委托板据此判断要不要清空进度。</summary>
    public int SessionId => sessionId;

    /// <summary>当前声誉（长期口碑）。</summary>
    public float ReputationValue => reputation.Value;

    public int ReputationRounded => reputation.Rounded;

    public string ReputationTier => InnReputation.Tier(reputation.Value);

    /// <summary>对街客栈的名字（没有对手时为空）。</summary>
    public string RivalName => rival != null ? rival.Name : string.Empty;

    public float RivalReputation => rival != null ? rival.Reputation : 0f;

    /// <summary>今日被对街分走的客人数。</summary>
    public int StolenToday => stolenToday;

    /// <summary>今日本镇总客流（对街分走之前的口径）。</summary>
    public int TownFlowToday => townFlowToday;

    /// <summary>委托奖励用：直接加声誉（银两走 PlayerWallet，不在这里）。</summary>
    public void AddReputation(float delta)
    {
        reputation.Add(delta);
    }

    public bool IsDayRunning => dayRunning;

    /// <summary>网格系统。跑堂用来取入口位置，取不到就退回原地待命。</summary>
    public GridSystem Grid => gridSystem;

    /// <summary>今日已占用房间数。读之前先保证房间是最新的（面板/存档都可能随时来问）。</summary>
    public int BedsUsed
    {
        get
        {
            GetSnapshot();
            return roomLedger.Used;
        }
    }

    /// <summary>今日房间总数（0 表示还没有床）。</summary>
    public int BedsTotal
    {
        get
        {
            GetSnapshot();
            return roomLedger.Capacity;
        }
    }

    /// <summary>今日剩余空房数。</summary>
    public int BedsFree
    {
        get
        {
            GetSnapshot();
            return roomLedger.Free;
        }
    }

    // ── 第 12 周：客房与挂牌 ──
    /// <summary>
    /// 当前房间列表（按床的格子坐标排序）。
    /// 访问时保证快照不过期 —— 否则摆完床不开客人，HUD 会一直显示 0 间房。
    /// </summary>
    public IReadOnlyList<RoomInfo> Rooms
    {
        get
        {
            GetSnapshot();
            return rooms;
        }
    }

    /// <summary>挂了牌的房间数（对外出售标签的）。</summary>
    public int TaggedRooms
    {
        get
        {
            GetSnapshot();
            return InnRoomLayout.CountTagged(rooms);
        }
    }

    /// <summary>客房账本（面板要显示哪间已入住）。只读使用，占房仍然只走 TryServeGuest。</summary>
    public InnRoomLedger RoomLedger => roomLedger;

    /// <summary>
    /// 让布置快照立刻失效。挂牌/摘牌后必须调它：
    /// 否则面板点了「挂牌」，房间里 effective 还是 0.25 秒前的旧值，玩家会以为没生效。
    /// </summary>
    public void InvalidateSnapshot()
    {
        snapshotValidUntil = 0f;
    }

    /// <summary>强制重建布置快照并返回最新房间列表（存档前、打开面板时用）。</summary>
    public IReadOnlyList<RoomInfo> RebuildRooms()
    {
        InvalidateSnapshot();
        GetSnapshot();
        return rooms;
    }

    // ── 第 11 周：菜单 / 食材 / 厨房 ──
    public InnInventory Inventory => inventory;
    public InnMenu Menu => menu;
    public InnKitchen Kitchen => kitchen;
    public int IngredientCostToday => ingredientCostToday;
    public int OutOfStockToday => outOfStockToday;
    public int DishesSoldToday => dishesSoldToday;
    public bool CookOnDuty => InnCook.HasCook;

    /// <summary>当前生效的经营配置（playtest 需要读数值时用）。</summary>
    public InnConfig Config => config;

    // ── 第 13 周：等级与钱庄 ──
    /// <summary>当前等级的完整定义（加成、额度、解锁文案都从这里取）。</summary>
    public InnRankInfo Rank => InnRank.Of(innRank);

    public int RankLevel => innRank;

    /// <summary>钱庄账本。面板只读展示；借钱还钱走 TryBorrow / TryRepay。</summary>
    public InnBank Bank => bank;

    public int LoanInterestToday => loanInterestToday;
    public int LoanRolledToday => loanRolledToday;

    /// <summary>当前欠款本金（HUD 用它决定要不要显示「欠 N」）。</summary>
    public int LoanPrincipal => bank.Principal;

    /// <summary>已经扩建了几次（升级门槛要看它）。取不到 InnExpansion 时按 0 算。</summary>
    public int ExpandCount
    {
        get
        {
            InnExpansion expansion = InnExpansion.Instance;
            return expansion != null ? Mathf.Max(0, expansion.ExpandCount) : 0;
        }
    }

    /// <summary>能不能升到下一级（只判条件，不改任何状态）。</summary>
    public bool CanUpgradeRank(out string reason)
    {
        int silver = PlayerWallet.Instance != null ? PlayerWallet.Instance.Silver : 0;
        return InnRank.CanUpgrade(innRank, ExpandCount, Rooms.Count, silver, out reason);
    }

    /// <summary>
    /// 升一级：先校验门槛，再扣钱，最后改等级。
    /// 失败时**不扣钱也不改等级**，<paramref name="message"/> 是给玩家看的原因。
    /// </summary>
    public bool TryUpgradeRank(out string message)
    {
        int silver = PlayerWallet.Instance != null ? PlayerWallet.Instance.Silver : 0;
        if (!InnRank.CanUpgrade(innRank, ExpandCount, Rooms.Count, silver, out message))
        {
            return false;
        }

        InnRankInfo next = InnRank.Next(innRank);
        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet == null)
        {
            message = "升级失败：未找到 PlayerWallet";
            return false;
        }

        // CanUpgrade 已经查过余额，这里失败只可能是并发扣款
        if (!wallet.TrySpend(next.upgradeCost))
        {
            message = $"银两不足：升级需 {next.upgradeCost} 两";
            return false;
        }

        innRank = next.level;
        message = $"升到「{next.name}」：每日客流 +{next.guestBonus}、房费 +{next.roomFeeBonus}，" +
                  $"钱庄额度 {next.loanLimit} 两，解锁 {next.unlockText}";
        ShowToast(message, 6f);
        return true;
    }

    /// <summary>读档恢复等级（存档里的值可能被手改，这里钳到 1–4）。</summary>
    public void SetRankFromSave(int level)
    {
        innRank = InnRank.Clamp(level);
    }

    /// <summary>借一笔进钱包。额度跟着等级走。</summary>
    public bool TryBorrow(int amount, out string message)
    {
        int limit = Rank.loanLimit;
        if (!bank.TryBorrow(amount, limit))
        {
            int available = bank.Available(limit);
            message = available <= 0
                ? $"钱庄额度已用满（{limit} 两），先还一部分再借"
                : $"超出钱庄额度：最多还能借 {available} 两";
            return false;
        }

        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet == null)
        {
            // 回滚账本：钱没到账就不该记这笔债
            bank.Repay(amount);
            message = "借钱失败：未找到 PlayerWallet";
            return false;
        }

        wallet.Add(amount);
        message = $"向钱庄借了 {amount} 两（日息 {bank.InterestDue} 两，共欠 {bank.Principal} 两）";
        return true;
    }

    /// <summary>还一笔。实际还款额可能小于请求额（欠款封顶 / 银两不够），按实际扣钱。</summary>
    public bool TryRepay(int amount, out string message)
    {
        if (!bank.HasDebt)
        {
            message = "没有欠款";
            return false;
        }

        PlayerWallet wallet = PlayerWallet.Instance;
        int silver = wallet != null ? wallet.Silver : 0;

        // 先按「欠多少」和「有多少钱」取小，再动钱包 —— 否则会扣掉一笔还不上的钱
        int pay = Mathf.Min(Mathf.Min(amount, bank.Principal), silver);
        if (pay <= 0)
        {
            message = silver <= 0 ? "银两不足，还不上" : "没有可还的金额";
            return false;
        }

        // 还款不算当日支出：这是还债，不是今天亏的钱
        suppressExpenseTracking = true;
        bool spent = wallet.TrySpend(pay);
        suppressExpenseTracking = false;

        if (!spent)
        {
            message = "银两不足，还不上";
            return false;
        }

        int paid = bank.Repay(pay);
        message = bank.HasDebt
            ? $"还了 {paid} 两，还欠 {bank.Principal} 两"
            : $"还清欠款 {paid} 两，无债一身轻";
        return true;
    }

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

        // 钱庄日息来自配置（面板改 Inspector 即时生效，不用重启）
        bank.DailyRate = Mathf.Max(0f, config.loanDailyRate);

        if (guestPool == null || guestPool.Count == 0)
        {
            guestPool = new List<GuestData>(Resources.LoadAll<GuestData>("Guests"));
        }

        if (guestPool.Count == 0)
        {
            guestPool = CreateDefaultGuests();
        }

        satisfaction = initialSatisfaction;
        reputation = new InnReputation();
        rival = CreateRival(config);
    }

    /// <summary>按配置建对街对手（阶段一只争白日客流）。</summary>
    private static InnRival CreateRival(InnConfig source)
    {
        if (source == null)
        {
            return new InnRival("悦来客栈", 70f, 1.2f, 0.06f, 0.004f);
        }

        return new InnRival(
            source.rivalName,
            source.rivalReputation,
            source.rivalDailyGrowth,
            source.rivalStealBase,
            source.rivalStealPerPoint);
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
        mealIncomeToday = 0;
        mealsServedToday = 0;
        waiterServedToday = 0;
        lostToday = 0;
        dayStartedAt = Time.time;
        lostByReason.Clear();
        roomLedger.ResetUsage();   // 新的一天：所有客房空出来（一间房每天只接一位客人）

        // ── 第 11 周：开门前先备料 ──
        // 库存上限跟着橱柜走（每件 +8），所以先按当前布置同步一次容量，再进货
        string kitchenHint = PrepareKitchenForNewDay();

        // 客流随扩建次数上涨：扩建只给格子时对玩家是纯支出（实测 3 天内是负收益），
        // 加上客流加成后「扩地 = 更多客人 = 更高收入」，才构成可权衡的投入。
        int expandBonus = 0;
        InnExpansion expansion = InnExpansion.Instance;
        if (expansion != null && config != null && config.expandGuestBonus > 0)
        {
            expandBonus = Mathf.Max(0, expansion.ExpandCount) * config.expandGuestBonus;
        }

        // 第 13 周：客栈等级也给客流（升级的第一层回报）。
        // 刻意和扩建加成并列相加、不乘倍率 —— 乘起来会让「先升级再扩建」变成唯一正解。
        int rankBonus = Rank.guestBonus;

        int guestMin = config.guestsPerDayMin + expandBonus + rankBonus;
        int guestMax = config.guestsPerDayMax + expandBonus + rankBonus;
        townFlowToday = Random.Range(guestMin, guestMax + 1);

        // 本镇客流先按声誉分账：对街分走的部分不进生成队列（不是"来了再走"，而是根本没来）。
        // TakeGuests 内部按小数池累积，声誉差 1 点也能在几天内体现出来。
        stolenToday = rival != null
            ? rival.TakeGuests(townFlowToday, reputation.Value)
            : 0;
        targetGuestsToday = Mathf.Max(1, townFlowToday - stolenToday);

        nextSpawnTime = Time.time + Mathf.Max(0.5f, firstGuestDelay);
        kitchenEmptySince = -1f;
        dayRunning = true;

        PlayerWallet wallet = PlayerWallet.Instance;
        lastSilver = wallet != null ? wallet.Silver : 0;

        string expandHint = expandBonus > 0 ? $"（扩建 +{expandBonus}）" : string.Empty;
        string rankHint = rankBonus > 0 ? $"（{Rank.name} +{rankBonus}）" : string.Empty;
        string rivalHint = rival != null
            ? $"，{rival.DescribeSteal(stolenToday, townFlowToday, reputation.Value)}"
            : string.Empty;
        // 第 1 天顺手把几个最该按的键写进提示：换摆法（B）、看委托（L）、配菜单（J）、账房（Y）
        string tips = day == 1 ? " · B 买家具 · L 看委托 · J 配菜单 · Y 账房" : string.Empty;
        ShowToast(
            $"第 {day} 日 · 本镇来客 {townFlowToday} 位{expandHint}{rankHint}{rivalHint}；你要接 {targetGuestsToday} 位{tips}{kitchenHint}",
            7f);
        Debug.Log(
            $"[InnDirector] 第 {day} 日开始：本镇客流 {townFlowToday}{expandHint}{rankHint}，" +
            $"对街分走 {stolenToday}（声誉 {reputation.Rounded} vs {(rival != null ? Mathf.RoundToInt(rival.Reputation) : 0)}），" +
            $"实际到店 {targetGuestsToday}，等级 {InnRank.Label(innRank)}，欠款 {bank.Principal}");
    }

    /// <summary>
    /// 开门前备料：同步库存上限、校验菜单、自动进货（先问价再扣钱）、清空厨房。
    /// 返回一句要拼进开门提示的补充（进货花了多少 / 钱不够没进货），无异常时为空。
    /// </summary>
    private string PrepareKitchenForNewDay()
    {
        ingredientCostToday = 0;
        dishesSoldToday = 0;
        outOfStockToday = 0;
        kitchenFlushedToday = 0;
        roomTagMatchedToday = 0;
        roomTagMissedToday = 0;
        roomTagPremiumToday = 0;
        loanInterestToday = 0;
        loanRolledToday = 0;

        IReadOnlyList<PlacedFurnitureInfo> placed = GetSnapshot();
        SyncInventoryCapacity(placed);
        menu.EnsureValid();

        kitchen.Clear();
        kitchen.Speed = KitchenSpeed(placed);

        // 自动到货也要花钱：先问价，钱不够就不进货（否则等于赊账）。
        // 注意这段跑在 dayRunning = true 之前，钱包变化不会被 HandleSilverChanged 重复记成支出。
        int cost = inventory.RestockCost();
        if (cost <= 0)
        {
            return string.Empty;
        }

        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet != null && wallet.Silver >= cost && wallet.TrySpend(cost))
        {
            inventory.RestockDaily();
            dayExpense += cost;
            ingredientCostToday += cost;
            return $" · 进货 {cost} 两";
        }

        return $" · 银两不足，今日没进货（需 {cost} 两）";
    }

    /// <summary>
    /// 按当前橱柜件数同步库存上限。开门时调一次；营业中买了柜子，
    /// 菜单面板打开时也会调一次，否则面板上显示的上限要等到第二天才变。
    /// </summary>
    public void SyncInventoryCapacity()
    {
        SyncInventoryCapacity(GetSnapshot());
    }

    private void SyncInventoryCapacity(IReadOnlyList<PlacedFurnitureInfo> placed)
    {
        inventory.SetCapacityByCabinets(NeedMatcher.CountTag(placed, FurnitureTag.Storage));
    }

    /// <summary>
    /// 出菜速度：一个厨子 1.6 倍，每多一口灶 +0.15；没厨子返回 0（厨房不会自己转，只能玩家按 K 手动做）。
    /// 上限压住，别让「摆满灶台」比雇人还划算。
    /// </summary>
    private float KitchenSpeed(IReadOnlyList<PlacedFurnitureInfo> placed)
    {
        if (!InnCook.HasCook)
        {
            return 0f;
        }

        int stoves = NeedMatcher.CountTag(placed, FurnitureTag.Kitchen);
        float speed = 1.6f + Mathf.Max(0, stoves - 1) * 0.15f;
        return Mathf.Min(speed, 3f);
    }

    /// <summary>
    /// 每帧推进厨房：只有雇了厨子才会自动做菜；做好的单立刻结算。
    /// 由日循环调用，不依赖 InnCook 是否存在（它只负责雇佣状态与按键）。
    /// </summary>
    private void PumpKitchen()
    {
        if (kitchen.IsEmpty)
        {
            return;
        }

        if (InnCook.HasCook)
        {
            // 营业中雇/解雇厨子、加灶台都会改变速度，所以这里每次现算（快照有缓存，代价可忽略）
            kitchen.Speed = KitchenSpeed(GetSnapshot());
            kitchen.Tick(Time.deltaTime);
        }

        KitchenOrder order;
        while ((order = kitchen.TakeReady()) != null)
        {
            SettleKitchenOrder(order);
        }
    }

    /// <summary>订单出锅：餐饮收入在**这一刻**入账（入住时只收了房费）。</summary>
    private void SettleKitchenOrder(KitchenOrder order)
    {
        if (order == null)
        {
            return;
        }

        dayIncome += Mathf.Max(0, order.income);
        mealIncomeToday += Mathf.Max(0, order.income);
        mealsServedToday++;
        dishesSoldToday++;

        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet != null && order.income > 0)
        {
            wallet.Add(order.income);
        }

        ShowToast($"{order.guestName} 的{order.recipeName}上桌 +{order.income} 两", 3f);
    }

    /// <summary>
    /// 玩家亲自下厨（无厨子时按 K）：队首立刻出锅。
    /// 返回端出去的菜名；队列空返回 null。
    /// </summary>
    public string CookFrontManually()
    {
        KitchenOrder order = kitchen.CompleteFront();
        if (order == null)
        {
            return null;
        }

        SettleKitchenOrder(order);
        return order.recipeName;
    }

    /// <summary>
    /// 打烊清算：还压在厨房的单全部做完入账。
    /// 不做的话，已经入住的客人那顿饭菜钱就凭空消失了。
    /// </summary>
    private void FlushKitchenBeforeReport()
    {
        KitchenOrder ready;
        while ((ready = kitchen.TakeReady()) != null)
        {
            SettleKitchenOrder(ready);
        }

        List<KitchenOrder> rest = kitchen.DrainAll();
        kitchenFlushedToday = rest.Count;
        for (int i = 0; i < rest.Count; i++)
        {
            SettleKitchenOrder(rest[i]);
        }

        if (rest.Count > 0)
        {
            Debug.Log($"[InnDirector] 打烊时厨房还有 {rest.Count} 单，已强制出菜并入账");
        }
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

            PumpKitchen();

            if (spawnedToday >= targetGuestsToday && activeGuests.Count == 0)
            {
                // 客人走完 ≠ 一天结束：厨房可能还有没端出去的菜（第 11 周）。
                // 等它做完，玩家才能看到「上桌 +N」；有厨子等 20 秒、没厨子等 6 秒（给玩家按 K 的机会），
                // 超时就走打烊清算 —— 不然「没雇厨子」会把这局卡死在这里。
                if (kitchen.IsEmpty)
                {
                    yield break;
                }

                if (kitchenEmptySince < 0f)
                {
                    kitchenEmptySince = Time.time;
                }

                float limit = InnCook.HasCook ? 20f : 6f;
                if (Time.time - kitchenEmptySince >= limit)
                {
                    yield break;
                }
            }
            else
            {
                kitchenEmptySince = -1f;
            }

            yield return null;
        }
    }

    private IEnumerator EndDay(int sid)
    {
        dayRunning = false;

        // 打烊前把厨房清空：剩下的单强制出菜并入账，否则日结会少一截餐饮收入
        FlushKitchenBeforeReport();

        // 钱庄日息（第 13 周）：打烊时结息。付得出就扣钱进当日支出，
        // 付不出就滚进本金（复利）—— 后者必须写进日结，否则玩家会发现欠款莫名变多。
        AccrueLoanInterest();

        // 先让委托板按今天的成绩结算（可能完成「日盈利/声誉」类委托并发奖），
        // 再落报告 —— 否则报告里的委托数会永远比面板慢一天。
        InnQuestBoard board = InnQuestBoard.Instance;
        if (board != null)
        {
            board.ProcessDaySettled(dayIncome - dayExpense, reputation.Rounded);
        }

        InnDayReport report = BuildDayReport();
        Debug.Log(
            $"[InnDirector] 第 {day} 日结：到店 {report.guests}，入住 {report.served}，流失 {report.lost}，" +
            $"收入 {dayIncome}，支出 {dayExpense}，满意度 {satisfaction:F1}，声誉 {reputation.Rounded}，" +
            $"布局 {report.layoutSignature}");

        // 先埋点再弹面板：即使玩家中途退出，这一天的数据也已经落盘
        OnDaySettled?.Invoke(report);

        UIManager ui = UIManager.Instance;
        if (ui != null)
        {
            ui.OnPanelClosed -= HandlePanelClosed;
            ui.OnPanelClosed += HandlePanelClosed;

            DailyReportPanel panel = UIManager.ShowPanel<DailyReportPanel>(
                day, dayIncome, dayExpense, satisfaction,
                report.lostBreakdown, report.guests, report.served, report.lost,
                BuildRivalLine());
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

        // 对街也在过日子：日结之后才涨，玩家看到的是「今天赢/输在谁的声誉上」
        if (rival != null)
        {
            rival.AdvanceDay();
        }

        day++;
        yield return new WaitForSeconds(Mathf.Max(0f, nextDayDelay));
    }

    /// <summary>
    /// 打烊结息。付得出 → 扣钱进当日支出；付不出 → 滚进本金（复利）。
    /// 注意这里 dayRunning 已经是 false，钱包变化不会被 HandleSilverChanged 再记一次。
    /// </summary>
    private void AccrueLoanInterest()
    {
        int due = bank.InterestDue;
        if (due <= 0)
        {
            return;
        }

        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet != null && wallet.Silver >= due && wallet.TrySpend(due))
        {
            dayExpense += due;
            loanInterestToday = due;
            return;
        }

        // 付不出：滚进本金。这是「不还钱会越欠越多」的唯一体现，必须让玩家在日结看到
        bank.RollInterest(due);
        loanRolledToday = due;
    }

    /// <summary>日结面板底部的一句形势：本镇客流被对街分走多少、声誉差多少。</summary>
    private string BuildRivalLine()
    {
        if (rival == null)
        {
            return string.Empty;
        }

        StringBuilder sb = new StringBuilder();
        sb.Append($"对街 {rival.Name}：声誉 {reputation.Rounded} vs {Mathf.RoundToInt(rival.Reputation)}");
        sb.Append(stolenToday > 0
            ? $"　今日分走 {stolenToday}/{townFlowToday} 位"
            : $"　今日一位没抢走（本镇 {townFlowToday} 位）");

        InnQuestBoard board = InnQuestBoard.Instance;
        if (board != null && board.Log != null)
        {
            sb.Append($"\n委托 {board.Log.CompletedCount}/{board.Log.TotalCount} 已完成");
            if (board.PendingCount > 0)
            {
                sb.Append($"，有 {board.PendingCount} 件奖励待领（按 G）");
            }

            sb.Append("　按 L 查看");
        }

        // 跑堂的产出一行交代清楚：不写的话「雇人花了钱、到底换来了什么」永远是个谜
        sb.Append(InnWaiter.HasOnDuty
            ? $"\n小二引路 {waiterServedToday}/{servedToday} 位（每位多收 {WaiterTip} 文小费）"
            : "\n小二未雇，客人自己进屋（按 H 雇一个）");

        // 餐饮明细（第 11 周）：菜单、端出去几道菜、缺料、食材支出 —— 全写出来，
        // 否则玩家看不出「换菜单/囤料」到底有没有用。
        sb.Append($"\n菜单 {menu.ServedCount} 道：{menu.DescribeServed()}");
        if (dishesSoldToday > 0)
        {
            sb.Append($"\n今日餐饮 {mealIncomeToday} 两（端出 {dishesSoldToday} 道，餐位 {DiningSeatsNow}）");
        }
        else
        {
            sb.Append("\n今日没有客人吃到饭（需要灶台 + 桌椅 + 料，且点餐）");
        }

        if (outOfStockToday > 0)
        {
            sb.Append($"\n缺料 {outOfStockToday} 位没吃上饭（按 J 换菜单或补货）");
        }

        if (kitchenFlushedToday > 0)
        {
            sb.Append($"\n打烊时厨房还压着 {kitchenFlushedToday} 单，已强制出菜");
        }

        sb.Append($"\n食材支出 {ingredientCostToday} 两｜库存 {inventory.Describe()}");

        // 客房标签（第 12 周）：先报「有几间、挂了几间」，再报今天的匹配结果。
        // 不写这两行，玩家看不出「挂牌 + 雇掌柜」到底换来了什么。
        sb.Append($"\n客房 {rooms.Count} 间（挂牌 {InnRoomLayout.CountTagged(rooms)}）：{InnRoomLayout.DescribeTags(rooms)}");
        if (roomTagMatchedToday > 0 || roomTagPremiumToday > 0)
        {
            sb.Append($"\n标签房匹配 {roomTagMatchedToday} 位，溢价 +{roomTagPremiumToday} 两");
        }

        if (roomTagMissedToday > 0)
        {
            // 只有「没掌柜」才会走到这里：有掌柜时没有对应房，客人直接走（记在流失归因里）
            float penalty = config != null ? Mathf.Max(0f, config.roomTagMismatchPenalty) : 0f;
            sb.Append($"\n有 {roomTagMissedToday} 位没住上想要的房（将就住下，满意度 −{penalty:0}；按 P 雇掌柜可避免）");
        }

        sb.Append(InnSteward.HasSteward
            ? "\n掌柜在岗：按房间标签分房，标签房收溢价"
            : "\n掌柜未雇：客人先到先住（按 P 雇一个，标签房才卖得出价钱）");

        // 等级与钱庄（第 13 周）：等级说明「今天的客流里有多少是升级换来的」，
        // 欠款说明「明天还要付多少利息」。不写的话，玩家只会觉得钱莫名少了。
        InnRankInfo rank = Rank;
        string rankBonus = rank.guestBonus > 0 ? $"（客流 +{rank.guestBonus}、房费 +{rank.roomFeeBonus}）" : string.Empty;
        sb.Append($"\n客栈 {InnRank.Label(innRank)}{rankBonus}");
        if (!InnRank.IsMax(innRank))
        {
            InnRankInfo next = InnRank.Next(innRank);
            sb.Append($"　下一级「{next.name}」需 {next.upgradeCost} 两 · 按 Y 开账房");
        }

        if (bank.HasDebt)
        {
            sb.Append($"\n钱庄欠 {bank.Principal} 两");
            sb.Append(loanInterestToday > 0
                ? $"，今日利息 {loanInterestToday} 两"
                : loanRolledToday > 0
                    ? $"，今日利息 {loanRolledToday} 两付不出、已滚进本金"
                    : "，今日未结息");
        }

        return sb.ToString();
    }

    private int WaiterTip => config != null ? Mathf.Max(0, config.waiterTip) : 0;

    /// <summary>把当日统计组装成 playtest 报告（不触发任何副作用）。</summary>
    private InnDayReport BuildDayReport()
    {
        PlayerWallet wallet = PlayerWallet.Instance;
        Vector2Int grid = gridSystem != null ? gridSystem.gridSize : Vector2Int.zero;
        IReadOnlyList<GameObject> placed = furniturePlacer != null ? furniturePlacer.PlacedObjects : null;
        InnQuestBoard board = InnQuestBoard.Instance;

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
            seconds = Mathf.Max(0f, Time.time - dayStartedAt),
            bedsUsed = roomLedger.Used,
            bedsTotal = roomLedger.Capacity,
            roomsTagged = InnRoomLayout.CountTagged(rooms),
            roomTagMatched = roomTagMatchedToday,
            roomTagMissed = roomTagMissedToday,
            roomTagPremium = roomTagPremiumToday,
            stewardOnDuty = InnSteward.HasSteward,
            innRank = innRank,
            loanPrincipal = bank.Principal,
            loanInterest = loanInterestToday,
            loanRolled = loanRolledToday,
            townFlow = townFlowToday,
            rivalStolen = stolenToday,
            reputation = reputation.Rounded,
            rivalReputation = rival != null ? Mathf.RoundToInt(rival.Reputation) : 0,
            questsDone = board != null && board.Log != null ? board.Log.CompletedCount : 0,
            questsTotal = board != null && board.Log != null ? board.Log.TotalCount : 0,
            waiterServed = waiterServedToday,
            mealIncome = mealIncomeToday,
            ingredientCost = ingredientCostToday,
            dishesSold = dishesSoldToday,
            outOfStock = outOfStockToday,
            menuCount = menu.ServedCount,
            kitchenFlushed = kitchenFlushedToday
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
        if (delta < 0 && dayRunning && !suppressExpenseTracking)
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
        // 等待位抖动范围放宽到 ±0.45 格：门口排队时人与人分开，头顶气泡才不会糊在一起
        Vector3 waitSpot = Vector3.Lerp(entry, outside, 0.75f)
                           + new Vector3(Random.Range(-0.45f, 0.45f), 0f, Random.Range(-0.45f, 0.45f)) * cell;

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
        OnGuestServed(guest, income, InnServeSource.Self);
    }

    private void OnGuestServed(Guest guest, int income, InnServeSource source, string mealNote = null)
    {
        dayIncome += Mathf.Max(0, income);
        servedToday++;
        if (source == InnServeSource.Waiter)
        {
            waiterServedToday++;
        }

        satisfaction = Mathf.Clamp(satisfaction + serveSatisfactionGain, 0f, 100f);

        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet != null && income > 0)
        {
            wallet.Add(income);
        }

        string name = guest != null && guest.Data != null ? guest.Data.displayName : "客人";
        // 把「谁招呼的」写进 toast：不写的话玩家永远不知道雇跑堂到底换来了什么
        string via = source == InnServeSource.Waiter
            ? "（小二引路）"
            : source == InnServeSource.Player ? "（你亲自招呼）" : string.Empty;
        ShowToast($"{name} 满意入住 +{income}{via}{mealNote}");

        // 声誉是长期账：接一位客人涨 1 点，慢慢把对街的份额抢回来
        reputation.OnServed();
        GuestServed?.Invoke(guest != null ? guest.Data : null);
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

        // 差评/闹事都算在声誉上：闹事扣得更狠（5 点 vs 3 点），对应「侠客饿着走人会传遍江湖」
        reputation.OnLost(data.failBehavior);

        // 按「客人:原因」聚合，日结时能直接看出是缺哪件家具导致的流失
        string key = $"{data.displayName}:{(string.IsNullOrEmpty(reason) ? "需求未满足" : reason)}";
        lostByReason.TryGetValue(key, out int count);
        lostByReason[key] = count + 1;

        ShowToast($"{data.displayName} 走了：{reason}（{detail}）", 6f);
    }

    // ── 布置判定（分房 + 收入的唯一入口）────────────────

    /// <summary>
    /// 尝试接待一位客人：需求满足 **且** 还有空铺位才成立，成立后立刻占用铺位并结算收入。
    /// 判定与占用必须放在同一个方法里 —— 否则两位客人同时看到"最后一张空床"会重复入住。
    /// 返回 false 时客人继续等待（可能是缺家具，也可能是床位已满）。
    /// </summary>
    public bool TryServeGuest(Guest guest, out int income)
    {
        return TryServeGuest(guest, InnServeSource.Self, out income);
    }

    /// <summary>
    /// 带接待来源的版本。判定逻辑与上面**完全相同**，来源只影响两件事：
    /// 跑堂/玩家招呼时加一笔小费，以及日结里分开计数。
    /// 刻意不给跑堂任何独立的判定路径 —— 否则玩家手动接待和跑堂接待会得出两套结论。
    /// </summary>
    public bool TryServeGuest(Guest guest, InnServeSource source, out int income)
    {
        income = 0;
        if (guest == null || guest.Data == null)
        {
            return false;
        }

        // 已被接过一次：跑堂和客人自己的兜底可能在同一帧都想接他，
        // 不拦的话会重复占床（一次接待吃掉两个铺位）并重复入账
        if (guest.IsServed)
        {
            return false;
        }

        IReadOnlyList<PlacedFurnitureInfo> placed = GetSnapshot();
        RoomDecision decision = PlanRoom(guest.Data);
        if (!decision.canServe)
        {
            return false;   // 缺对应标签的房，或者房间已满：这一位接不了
        }

        if (!roomLedger.TryOccupy(rooms[decision.roomIndex].key))
        {
            return false;   // 抢房失败（同一帧被别人先占）：退回等待
        }

        int baseIncome = 0;
        string roomNote = null;   // 分房结果（标签房溢价 / 没住上想要的房）
        string mealNote = null;   // 点餐结果（下单 / 缺料）
        if (config != null)
        {
            // 房费当场收；餐饮改成「下单 → 厨房做 → 出锅才入账」（第 11 周）。
            // mealValue 传 0 只是为了拿 roomPart —— 拆账口径仍然只有 IncomeBreakdown 一处。
            NeedMatcher.IncomeBreakdown(
                guest.Data, placed, config.baseRoomFee, 0,
                out int roomPart, out _);

            baseIncome = roomPart;

            // 第 13 周：客栈等级带来的房费加成（「店有名号，房钱自然也贵些」）。
            // 和家具的 roomFeeBonus 相加，不相乘 —— 乘法会让满配雕花床变成唯一解。
            baseIncome += Mathf.Max(0, Rank.roomFeeBonus);

            // 第 12 周：标签房溢价。只有掌柜在岗才收得到 —— 分房是他的活，
            // 没人分房时客人只是「先到先住」，卖不出标签的价钱。
            if (decision.matched && guest.Data.desiredRoomTag != RoomTag.None && InnSteward.HasSteward)
            {
                int premium = Mathf.Max(0, config.roomTagFeeBonus);
                baseIncome += premium;
                roomTagPremiumToday += premium;
                roomTagMatchedToday++;
                satisfaction = Mathf.Clamp(satisfaction + Mathf.Max(0f, config.roomTagMatchGain), 0f, 100f);
                roomNote = $"，{RoomTagInfo.DisplayName(guest.Data.desiredRoomTag)}房 +{premium}";
            }
            else if (guest.Data.desiredRoomTag != RoomTag.None && !decision.matched)
            {
                // 想要标签房却只住到普通房：人住下了，但住得不合心意。
                // 这是「摆错家具」的明确惩罚（有掌柜时更狠：客人直接走，根本不会进到这里）
                roomTagMissedToday++;
                satisfaction = Mathf.Clamp(
                    satisfaction - Mathf.Max(0f, config.roomTagMismatchPenalty), 0f, 100f);
                roomNote = $"，没住上{RoomTagInfo.DisplayName(guest.Data.desiredRoomTag)}房";
            }

            if (guest.Data.wantsMeal && NeedMatcher.GetsMeal(guest.Data, placed))
            {
                Recipe dish = menu.PickFor(guest.Data.faction, inventory.CanCook, null);
                if (dish == null)
                {
                    // 缺料：人住得下，这顿饭没有 —— 满意度掉一点，日结归因里能看到
                    outOfStockToday++;
                    satisfaction = Mathf.Clamp(
                        satisfaction - Mathf.Max(0f, config.outOfStockPenalty), 0f, 100f);
                    mealNote = "，厨房缺料没吃上饭";
                }
                else
                {
                    inventory.TryConsume(dish);
                    int mealPart = NeedMatcher.MealValueFor(
                        dish.price, placed,
                        config.mealSeatsPerBonus, config.mealSeatBonusMax, config.mealCabinetBonusMax);
                    kitchen.Enqueue(dish, guest.Data.displayName, mealPart);
                    mealNote = $"，{dish.name}已下单（+{mealPart} 待上菜）";
                }
            }
        }

        // 有人引路的小费：客人自己进屋没有。数值很小（默认 2 两），
        // 定位是"雇人有回报"的可见信号，不是主要收入来源
        int tip = source != InnServeSource.Self && config != null ? Mathf.Max(0, config.waiterTip) : 0;

        income = baseIncome + tip;

        // 两段提示都要留下：分房结果 + 点餐结果，不能互相覆盖
        OnGuestServed(guest, income, source, (roomNote ?? string.Empty) + (mealNote ?? string.Empty));

        // 通知客人收尾。跑堂是「外部」接的人，客人自己的状态机不知道，
        // 不回调的话它下一帧还会判定成"还在等"，超时兜底时会再收一次钱
        guest.MarkServed(income);
        return true;
    }

    /// <summary>
    /// 当前「需求已满足、正在等接待」的客人。跑堂靠它挑目标；
    /// 每次访问都重建缓存（6 位客人 × 4Hz，代价可忽略），避免列表失效后残留野引用。
    /// </summary>
    public IReadOnlyList<Guest> ReadyGuests
    {
        get
        {
            readyCache.Clear();
            for (int i = 0; i < activeGuests.Count; i++)
            {
                Guest g = activeGuests[i];
                if (g != null && g.IsReady)
                {
                    readyCache.Add(g);
                }
            }

            return readyCache;
        }
    }

    private readonly List<Guest> readyCache = new List<Guest>();

    /// <summary>
    /// 需求是否满足（只读查询，**不占房**）。真正接待走 <see cref="TryServeGuest"/>。
    /// 房间全满时同样返回 false：从玩家视角就是"这位客人接不了"。
    /// </summary>
    public bool IsSatisfied(GuestData data)
    {
        return PlanRoom(data).canServe;
    }

    /// <summary>
    /// 命中后的收入估算（房费 × 倍率 + 最好的床加成 + 最便宜在售菜的餐饮）。
    /// 第 11 周起餐饮是**下单后才结算**，这里只做预览（假设客人点最便宜的那道、料也够）。
    /// </summary>
    public int CalculateIncome(GuestData data)
    {
        IReadOnlyList<PlacedFurnitureInfo> placed = GetSnapshot();
        return config != null
            ? NeedMatcher.CalculateIncome(data, placed, config.baseRoomFee, CheapestDishValue(placed))
            : 0;
    }

    /// <summary>
    /// 当前菜单里最便宜那道菜的到手价（菜价 + 餐位翻台 + 备料）。
    /// 面板/HUD 用它说「单人 8 两起」—— 具体收多少看客人点了什么。
    /// </summary>
    public int MealValueNow => config != null ? CheapestDishValue(GetSnapshot()) : 0;

    /// <summary>全场餐位之和。</summary>
    public int DiningSeatsNow => NeedMatcher.TotalDiningSeats(GetSnapshot());

    private int CheapestDishValue(IReadOnlyList<PlacedFurnitureInfo> placed)
    {
        if (config == null)
        {
            return 0;
        }

        int cheapest = int.MaxValue;
        for (int i = 0; i < menu.ServedIds.Count; i++)
        {
            Recipe recipe = RecipeCatalog.ById(menu.ServedIds[i]);
            if (recipe != null && recipe.price < cheapest)
            {
                cheapest = recipe.price;
            }
        }

        if (cheapest == int.MaxValue)
        {
            cheapest = config.mealPrice;
        }

        return NeedMatcher.MealValueFor(
            cheapest,
            placed,
            config.mealSeatsPerBonus,
            config.mealSeatBonusMax,
            config.mealCabinetBonusMax);
    }

    /// <summary>
    /// 手动采买记账（菜单面板调）。
    /// 日营业中采买时，钱包的负向变化已被 HandleSilverChanged 记进 dayExpense，这里只补食材口径；
    /// 日结间隙采买没人记账，得自己补一笔 —— 否则日结的支出会凭空少一截。
    /// </summary>
    public void NoteIngredientPurchase(int cost)
    {
        if (cost <= 0)
        {
            return;
        }

        ingredientCostToday += cost;
        if (!dayRunning)
        {
            dayExpense += cost;
        }
    }

    /// <summary>
    /// 未满足的原因文案（"没有床"/"没有静修房"/"床位已满"）。
    /// 第 12 周起口径统一在 <see cref="InnRoomLayout.Plan"/>：
    /// 缺什么房、房满没满，都由分房结论给，不再各写一套。
    /// </summary>
    public string DescribeMissing(GuestData data)
    {
        RoomDecision decision = PlanRoom(data);
        return decision.canServe ? NeedMatcher.SatisfiedText : decision.reason;
    }

    /// <summary>
    /// 分房结论（唯一入口）：房间来自布置快照，占用来自客房账本，
    /// 精挑与否来自掌柜在不在岗。IsSatisfied / TryServeGuest / DescribeMissing 都走这里。
    /// </summary>
    public RoomDecision PlanRoom(GuestData data)
    {
        GetSnapshot();   // 顺手把 rooms / roomLedger 更新到最新
        RoomTag wish = data != null ? data.desiredRoomTag : RoomTag.None;
        return InnRoomLayout.Plan(rooms, roomLedger, wish, InnSteward.HasSteward);
    }

    /// <summary>
    /// 组装"已放置家具 → 标签 + 占地格 + 到入口距离"的快照，短时缓存避免每帧重建。
    /// 房间与客房账本跟着快照一起刷新（<see cref="SnapshotLifetime"/> 内复用），
    /// 所以拖动家具时 HUD/气泡最多晚 0.25 秒才反应。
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

                FurnitureData data = item.furnitureData;
                int distance = gridSystem.GetDistanceToEntry(go.transform.position);
                Vector2Int footprint = GridSystem.GetFootprint(data.GridSizeInt, go.transform.eulerAngles.y);
                GetCellRect(go.transform.position, footprint, out int cellX, out int cellZ);

                snapshot.Add(new PlacedFurnitureInfo(
                    tags,
                    distance,
                    data.diningSeats,
                    data.roomFeeBonus,
                    data.mealBonus,
                    cellX,
                    cellZ,
                    footprint.x,
                    footprint.y));
            }
        }

        // 房间跟着布置走：一张床 = 一间房（一间房每天只接一位客人）
        int quietDistance = config != null ? Mathf.Max(1, config.quietDistance) : 4;
        rooms.Clear();
        rooms.AddRange(InnRoomLayout.Build(snapshot, quietDistance, InnRoomBook.Entries));
        roomLedger.Configure(rooms);   // 顺手清掉已拆掉的房间占用

        snapshotValidUntil = Time.time + SnapshotLifetime;
        return snapshot;
    }

    /// <summary>世界坐标 → 占地格左下角（与 GridSystem.GetOccupiedCells 同一套换算）。</summary>
    private void GetCellRect(Vector3 worldPos, Vector2Int footprint, out int cellX, out int cellZ)
    {
        Vector2Int[] cells = gridSystem.GetOccupiedCells(worldPos, footprint);
        int minX = int.MaxValue;
        int minZ = int.MaxValue;
        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i].x < minX) minX = cells[i].x;
            if (cells[i].y < minZ) minZ = cells[i].y;
        }

        cellX = cells.Length > 0 ? minX : 0;
        cellZ = cells.Length > 0 ? minZ : 0;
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
            toast = Time.time < toastUntil ? toast : null,
            bedsUsed = roomLedger.Used,
            bedsTotal = roomLedger.Capacity,
            taggedRooms = InnRoomLayout.CountTagged(rooms),
            stewardOnDuty = InnSteward.HasSteward,
            innRank = innRank,
            loanPrincipal = bank.Principal,
            reputation = reputation.Rounded,
            stolenToday = stolenToday,
            townFlow = townFlowToday,
            stockText = inventory.Describe(),
            menuText = $"今日 {menu.ServedCount} 道：{menu.DescribeServed()}",
            kitchenText = kitchen.Describe(),
            hasCook = InnCook.HasCook,
            outOfStock = outOfStockToday > 0
        };

        Guest focus = GetFocusGuest();
        if (focus != null && focus.Data != null)
        {
            string missing = DescribeMissing(focus.Data);
            string need = string.IsNullOrEmpty(focus.Data.requirementHint) ? missing : focus.Data.requirementHint;
            bool satisfied = missing == NeedMatcher.SatisfiedText;

            state.hasGuest = true;
            state.guestName = GuestFactionInfo.HasFaction(focus.Data.faction)
                ? $"{focus.Data.displayName}·{GuestFactionInfo.DisplayName(focus.Data.faction)}"
                : focus.Data.displayName;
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

            if (guest.IsAtDoor && (!focus.IsAtDoor || guest.RemainingPatience < focus.RemainingPatience))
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
        reputation.ResetTo();
        rival = CreateRival(config);
        townFlowToday = 0;
        stolenToday = 0;
        dayIncome = 0;
        dayExpense = 0;
        spawnedToday = 0;
        servedToday = 0;
        mealIncomeToday = 0;
        mealsServedToday = 0;
        waiterServedToday = 0;
        lostToday = 0;
        ingredientCostToday = 0;
        dishesSoldToday = 0;
        outOfStockToday = 0;
        kitchenFlushedToday = 0;
        roomTagMatchedToday = 0;
        roomTagMissedToday = 0;
        roomTagPremiumToday = 0;
        loanInterestToday = 0;
        loanRolledToday = 0;
        innRank = InnRank.MinLevel;   // F8 是「新开一局」：等级和债务一起归零
        bank.Reset();
        inventory.Reset();
        menu.ResetToDefault();
        kitchen.Clear();
        lostByReason.Clear();
        roomLedger.ResetUsage();
        roomLedger.Configure(0);
        rooms.Clear();
        InnRoomBook.Clear();   // F8 是新开一局，布局都清了，挂牌也不该留
        snapshotValidUntil = 0f;
        toast = null;
        toastUntil = 0f;
        Time.timeScale = 1f;

        // 跑堂是自举对象（DontDestroyOnLoad），不跟着 RestartSession 重建：
        // 这里必须手动把他拉回门口、体力回满，否则重开一局会看到一个累瘫在旧位置的小二
        InnWaiter waiter = InnWaiter.Instance;
        if (waiter != null)
        {
            waiter.ResetForNewSession();
        }

        // 厨子同理：回到配置里的初始雇佣状态
        InnCook cook = InnCook.Instance;
        if (cook != null)
        {
            cook.ResetForNewSession();
        }

        // 掌柜同理（默认未雇，新开一局要重新决定雇不雇）
        InnSteward steward = InnSteward.Instance;
        if (steward != null)
        {
            steward.ResetForNewSession();
        }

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
            MakeGuest("traveler", "普通旅人", 1.0f, 30f, RoomTag.None,
                "通衢：有床即可", GuestFailBehavior.BadReview, 8f,
                GuestFaction.None, "连张床都没有，难道睡街上去？"),
            MakeGuest("scholar", "文人", 1.3f, 20f, RoomTag.Quiet,
                "静修：屏风 + 远离入口", GuestFailBehavior.LeaveWithPenalty, 10f,
                GuestFaction.Orthodox, "无屏风遮隔，如何静得下心读书？"),
            MakeGuest("swordsman", "侠客", 1.4f, 25f, RoomTag.Weapon,
                "兵器：兵器架 + 地毯", GuestFailBehavior.CauseTrouble, 12f,
                GuestFaction.Evil, "连个兵器架都没有，也敢留我这样的江湖人？"),
            MakeGuest("merchant", "商贾", 1.5f, 22f, RoomTag.Elegant,
                "雅室：花瓶 + 雕花床", GuestFailBehavior.BadReview, 10f,
                GuestFaction.Guild, "这屋子粗陋得像柴房，谈生意岂不让人笑话？")
        };
    }

    private static GuestData MakeGuest(
        string id,
        string displayName,
        float feeMultiplier,
        float patience,
        RoomTag desiredRoomTag,
        string hint,
        GuestFailBehavior failBehavior,
        float failSatisfactionPenalty,
        GuestFaction faction,
        string complaintLine)
    {
        GuestData data = ScriptableObject.CreateInstance<GuestData>();
        data.name = $"Guest_{id}(内置默认)";
        data.guestTypeId = id;
        data.displayName = displayName;
        data.faction = faction;
        data.complaintLine = complaintLine;
        data.roomFeeMultiplier = feeMultiplier;
        data.wantsMeal = true;
        data.desiredRoomTag = desiredRoomTag;
        data.requirementHint = hint;
        data.patienceSeconds = patience;
        data.failBehavior = failBehavior;
        data.failSilverPenalty = failBehavior == GuestFailBehavior.LeaveWithPenalty ? 10 : 0;
        data.failSatisfactionPenalty = failSatisfactionPenalty;
        return data;
    }
}
