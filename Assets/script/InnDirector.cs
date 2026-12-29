using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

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

    // ── Phase 3：准备 / 开门 / 打烊 ──
    public int phase;              // (int)InnDayPhase（HUD 只读枚举值，不引用导演内部字段）
    public string phaseLabel;      // 准备中 / 营业中 / 打烊结算 / 夜间
    public string forecastText;    // 准备态：预估行（+ 昨夜情报）；营业态：已到/在店进度行
    public string businessLabel;   // 大按钮文字：开门营业 / 打烊 / 空串
    public bool canToggleBusiness; // 大按钮可不可点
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
    public int kitchenFlushed;       // 打烊时还压在厨房的单数
    public int kitchenLateLost;      // 其中没赶上（做到六成以下）、菜钱没收的单数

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

    // ── v1.1：满意度口碑（不进 CSV）──
    public int satisfactionRepDelta; // 当天日结按满意度加/扣的声誉（0 = 中间段）
    public int tasteMatched;         // v1.1 方向七：当天合口味端上桌的菜数
    public int tasteTip;             // v1.1 方向七：当天合口味赏钱合计（两）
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

    // ── v1.1 方向九：客人进屋（走到座位 / 床边再演吃饭）──
    private const string ChairFurnitureId = "chair_01";
    private const string StoolFurnitureId = "stool_01";
    private const string TableFurnitureId = "table_01";
    private readonly InnSeatLedger seatLedger = new InnSeatLedger();
    private readonly Dictionary<Guest, string> guestRoomKeys = new Dictionary<Guest, string>();   // 接待时分给这位客人的房
    private readonly Dictionary<Guest, string> guestSeatKeys = new Dictionary<Guest, string>();  // 这位客人占着的餐桌位
    private readonly List<InnDiningSpot> chairSpots = new List<InnDiningSpot>();
    private readonly List<InnDiningSpot> tableSpots = new List<InnDiningSpot>();

    // ── 第 11 周：菜单、食材、厨房（都是纯 C#，可脱场景自检）──
    private readonly InnInventory inventory = new InnInventory();
    private readonly InnMenu menu = new InnMenu();
    private readonly InnKitchen kitchen = new InnKitchen();
    private int ingredientCostToday;
    private int dishesSoldToday;
    private int outOfStockToday;
    private int kitchenFlushedToday;
    private int satisfactionRepToday;     // v1.1：当日日结按满意度加/扣的声誉（BeginPrep 清零）
    private int tasteMatchesToday;        // v1.1 方向七：当日合口味端上桌的菜数（出菜结算才加）
    private int tasteTipToday;            // v1.1 方向七：当日合口味赏钱合计（两）
    private float tasteGainToday;         // v1.1 方向七：当日合口味实际加上的满意度（已扣封顶）
    private int kitchenLateLostToday;    // 打烊没赶上、菜钱没收的单数
    private int kitchenLateRefundToday;  // 这些单少收了多少钱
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

    // ── 第 14 周：势力好感 ──
    // 和声誉正交：声誉决定「本镇客流分你几成」，好感决定「来的是哪一路客人」。
    private readonly InnFavor favor = new InnFavor();

    /// <summary>PickGuest 用的临时权重表。复用同一个数组，避免每位客人分配一次。</summary>
    private float[] pickWeights;

    // 事件：谁演过（要存档）、今天是不是正等着玩家回话（决定放不放客人进门）
    private readonly FactionEventBook factionEvents = new FactionEventBook();
    private bool factionEventPending;

    /// <summary>正挂着的那个事件（面板被外力关掉时按它兜底结算）。</summary>
    private FactionEvent pendingFactionEvent;

    // ── 第 17 周：经营事件 + 正邪秤 ──
    // 和势力事件两张表、两套冷却；同一天只弹一类。正秤只从事件选项改，接待客人不改。
    private readonly InnEventBook innEvents = new InnEventBook();
    private bool innEventPending;
    private InnEvent pendingInnEvent;
    private readonly InnAlignment alignment = new InnAlignment();

    // ── 第 15 周：雇工成本 ──
    // 最初三个岗位都是一键免费切换，免费的东西没法取舍：玩家不会关心招谁，
    // 后面的武功词条 / 说书人 / 护院 / 招聘 UI 也就全都立不住。这里先给「用人」定价。
    private readonly bool[] wagePaidToday = new bool[InnPayroll.RoleCount];
    private int wagePaidTodayTotal;
    private int hireCostToday;

    // ── 第 15 周第 5 步：招聘候选池 ──
    // 不落盘：每天天亮按「天数 + 客栈等级 + 声望」确定性重刷，F8 重开自动回到第一批。
    private readonly List<InnCandidate> candidatesToday = new List<InnCandidate>();

    // ── 第 15 周：武功词条 ──
    // 词条跟着**岗位**走（现在没有「张师傅 / 李师傅」这种个体），随存档落盘。
    private readonly InnStaffSkillBook skills = new InnStaffSkillBook();
    private int skillCostToday;
    private int kitchenBusyToday;

    // ── 第 15 周：说书人 ──
    // 他是唯一一个「不碰店里任何流程」的岗位：不进厨房、不迎客、不分房，
    // 只在开门时改三个数（客流 / 声望增速 / 江湖传闻触发率）。
    // 所以状态就一个 bool，不像跑堂厨子那样要挂场景对象。
    private bool storytellerOnDuty;
    private int storytellerScholarsToday;     // 今天还欠几位文人没来（PickGuest 递减）
    private int storytellerScholarsSpawned;   // 今天实际来了几位（日结显示）
    private float storytellerRepToday;        // 今天靠开讲多攒的声望

    // ── 第 15 周：护院 ──
    // 半个岗位：他真正的活（拦踢馆）排在 v0.6 第 17 周，现在只压「闹事」的声誉扣分。
    // 和说书人一样没有场景对象，状态就是本类里一个 bool。
    private bool guardOnDuty;
    private int guardCurbedToday;             // 今天他压下几起闹事（日结显示）
    private float guardSavedRepToday;         // 今天替店里挡下多少点声誉

    private InnReputation reputation = new InnReputation();
    private InnRivals rivals;   // 第 16 周：两家对手（串行分额度、并行算份额）
    private int townFlowToday;
    private int stolenToday;

    // ── 第 19 周：夜间竞争 ──
    // 行动点每夜重置、不累积；账本记跨夜的对手警觉/昨夜动向；副本菜是这一局的战利品。
    // 三者都是纯 C#，判定在 InnNightActionRules / InnNightSettlement，导演只负责落账。
    private readonly InnNightPlan nightPlan = new InnNightPlan();
    private readonly InnNightBook nightBook = new InnNightBook();
    private readonly InnStolenRecipeBook stolenRecipes = new InnStolenRecipeBook();
    private readonly InnDynamicRecipeBook dynamicRecipes = new InnDynamicRecipeBook();  // 第 20 周：招牌/时令
    private readonly InnRecipeMastery recipeMastery = new InnRecipeMastery();           // 第 20 周：火候
    private readonly InnAnalystBook analyst = new InnAnalystBook();                      // 第 21 周：包打听
    private readonly InnEndingBook endingBook = new InnEndingBook();                     // 第 21 周：结局
    private int nightIntelCount;             // 本局累计收到的昨夜动向份数（第 4 章主线目标）
    private string morningIntel = string.Empty;   // 今晨推送的情报（HUD/风闻簿读它，不自己拼）
    private int dishFlowBonus;   // 第 20 周：菜品排行给当日带来的增量客流
    private string currentSeasonalId;   // 换季时从动态层摘掉昨天那道
    private bool nightActive;

    // 第 20 周：夜间目标选择与对手反击。反击在 BeginNight 掷「来不来」，睡觉时统一结算，
    // 这样玩家在最后一刻选守夜也能挡下（守夜就是留给这种时刻的保险）。
    private int nightRivalIndex;
    private int pendingRaidIndex = -1;
    private float pendingRaidRoll;
    private float pendingRaidRepRoll;
    private bool raidGuardedTonight;
    private bool raidSettled;

    private int day = 1;
    private int dayIncome;
    private int dayExpense;
    private float satisfaction;
    private int spawnedToday;
    private int servedToday;
    private int servedTotal;        // 本局累计接待（第 18 周：成就与主线看这个，不随日切清零）
    private int maxDayProfit;       // 本局单日净利最好的一天（成就「日进斗金」）
    private int challengeWins;      // 本局踢馆赢的次数（成就 + 乞儿入行）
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
    // Phase 3：一天四段（准备 → 营业 → 日结 → 夜间），判定规则全在 InnDayFlow；这里只存状态
    private InnDayPhase phase = InnDayFlow.InitialPhase;
    private bool closeRequested;   // 营业中确认打烊：让 WaitForDayEnd 立刻收口，不等厨房自然压完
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

    /// <summary>本局累计接待（不随日切清零，RestartSession 归零）。</summary>
    public int ServedTotal => servedTotal;

    /// <summary>本局单日净利最好的一天。</summary>
    public int MaxDayProfit => maxDayProfit;

    /// <summary>本局踢馆赢的次数。</summary>
    public int ChallengeWins => challengeWins;

    /// <summary>客池里有几种客人（图鉴的分母）。</summary>
    public int GuestTypeCount => guestPool != null ? guestPool.Count : 0;

    /// <summary>客池（图鉴要按顺序列出所有客人，包括没见过的）。</summary>
    public IReadOnlyList<GuestData> GuestTypes => guestPool;

    public string ReputationTier => InnReputation.Tier(reputation.Value);

    /// <summary>对街客栈的名字（没有对手时为空）。</summary>
    /// <summary>老店的名字（日结/HUD 的历史口径）。两家完整信息看 <see cref="Rivals"/>。</summary>
    public string RivalName => rivals != null && rivals.Primary != null ? rivals.Primary.Name : string.Empty;

    public float RivalReputation => rivals != null && rivals.Primary != null ? rivals.Primary.Reputation : 0f;

    /// <summary>两家对手的只读列表（情报面板用）。</summary>
    public IReadOnlyList<InnRival> Rivals => rivals != null ? rivals.All : null;

    /// <summary>第 index 家今天分走几位。</summary>
    public int RivalTakenBy(int index) => rivals != null ? rivals.TakenBy(index) : 0;

    /// <summary>包打听是否已入职（第 21 周）。乞儿链三步完成才能请，入职后每早自动推昨夜动向。</summary>
    public bool AnalystHired => analyst.Hired;

    /// <summary>今晨情报正文。没雇包打听时只有风闻提示，雇了才有昨夜动向 + 分客明细。</summary>
    public string MorningIntel => morningIntel;

    /// <summary>本局累计收到的昨夜动向份数（第 21 周第 4 章主线目标）。</summary>
    public int NightIntelCount => nightIntelCount;

    /// <summary>已达成的结局（第 21 周第 5 章）。</summary>
    public bool EndingReached => endingBook.Reached;
    public string EndingId => endingBook.ReachedId;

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

    /// <summary>当前日流程阶段（Phase 3）。</summary>
    public InnDayPhase Phase => phase;

    /// <summary>准备阶段：时间不流、不放客、不抽事件，可自由布置。</summary>
    public bool IsPrep => phase == InnDayPhase.Prep;

    /// <summary>营业阶段：HUD 的「开门营业」已变成「打烊」。</summary>
    public bool IsBusinessOpen => phase == InnDayPhase.Open;

    /// <summary>HUD 的经营大按钮此刻可不可点（准备 / 营业两态可点）。</summary>
    public bool CanToggleBusiness => InnDayFlow.CanToggleBusiness(phase);

    /// <summary>网格系统。跑堂用来取入口位置，取不到就退回原地待命。</summary>
    public GridSystem Grid => gridSystem;

    /// <summary>
    /// 某分区的网格（Phase 4）：二楼客房与床边落点都按分区网格换算。
    /// 没有分区管理器时退回主网格（老场景 / 自检）。
    /// </summary>
    public GridSystem ResolveZoneGrid(int zoneIndex)
    {
        return ResolveZoneGrid((InnZoneId)zoneIndex);
    }

    public GridSystem ResolveZoneGrid(InnZoneId id)
    {
        if (InnZoneManager.Instance != null)
        {
            GridSystem grid = InnZoneManager.Instance.GetGrid(id);
            if (grid != null)
            {
                return grid;
            }
        }

        return gridSystem;
    }

    /// <summary>
    /// 楼梯口在某区的世界坐标（Phase 4）：大堂是上楼点、二楼是到达点（同格坐标、不同 BaseY）。
    /// 取不到分区网格返回 false（调用方退回原地表现）。
    /// </summary>
    public bool TryGetStairWorldPosition(InnZoneId id, out Vector3 position)
    {
        GridSystem grid = ResolveZoneGrid(id);
        if (grid == null || !InnStairs.InBounds(id, grid.gridSize.x, grid.gridSize.y))
        {
            position = default;
            return false;
        }

        // Phase 6：大堂 7×7 与二楼 5×5 的格索引不同（世界 XZ 对齐），按区取楼梯格
        position = grid.CellToWorld(InnStairs.CellFor(id));
        return true;
    }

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

    // ── 第 15 周：雇工成本 ──
    /// <summary>
    /// 雇工费率。config 缺失时全 0 —— 自检里没有 asset 也能跑，不会因为一个 null 直接崩。
    /// 负数一律夹到 0：工钱是负的等于倒贴，比「雇不起」更难查。
    /// </summary>
    private InnPayrollRates RawPayrollRates => config == null
        ? default
        : new InnPayrollRates(
            waiterHire: Mathf.Max(0, config.waiterHireCost),
            waiterWage: Mathf.Max(0, config.waiterDailyWage),
            cookHire: Mathf.Max(0, config.cookHireCost),
            cookWage: Mathf.Max(0, config.cookDailyWage),
            stewardHire: Mathf.Max(0, config.stewardHireCost),
            stewardWage: Mathf.Max(0, config.stewardDailyWage),
            storytellerHire: Mathf.Max(0, config.storytellerHireCost),
            storytellerWage: Mathf.Max(0, config.storytellerDailyWage),
            guardHire: Mathf.Max(0, config.guardHireCost),
            guardWage: Mathf.Max(0, config.guardDailyWage));

    /// <summary>
    /// 难度系数（第 17 周）。真源是钱包的开局档位；没有钱包时兜到基准档，
    /// 这样离线自检和场景缺组件都不会把仿真表带偏。
    /// </summary>
    public InnDifficultyTier DifficultyTier => PlayerWallet.Instance != null
        ? PlayerWallet.Instance.DifficultyTier
        : InnDifficultyTable.Get(InnDifficultyLevel.Normal);

    /// <summary>全店唯一的工钱口径：原始费率在这一点套难度倍率，雇人/发薪/报价/面板都读它。</summary>
    public InnPayrollRates PayrollRates =>
        InnPayroll.WithWageMultiplier(RawPayrollRates, DifficultyTier.wageMul);

    /// <summary>今日已付工钱合计（日结显示，也用于委托的日盈利判定）。</summary>
    public int WagePaidToday => wagePaidTodayTotal;

    /// <summary>今天谁在岗（给日结与自检看，顺序同 <see cref="InnStaffRole"/>）。</summary>
    public bool IsStaffOnDuty(InnStaffRole role)
    {
        switch (role)
        {
            case InnStaffRole.Waiter: return InnWaiter.HasOnDuty;
            case InnStaffRole.Cook: return InnCook.HasCook;
            case InnStaffRole.Steward: return InnSteward.HasSteward;
            case InnStaffRole.Storyteller: return storytellerOnDuty;
            case InnStaffRole.Guard: return guardOnDuty;
            default: return false;
        }
    }

    // ── 第 15 周：说书人 ──

    /// <summary>大堂当前有多少个餐位（桌椅的 diningSeats 之和，茶座就是这么算的）。</summary>
    public int TeaSeats => NeedMatcher.TotalDiningSeats(GetSnapshot());

    /// <summary>
    /// 说书人**现在**在不在开讲：在岗 + 有茶座。
    /// 判定在 <see cref="InnStoryteller.CanPerform"/> 里只写一遍，这里只负责把布局递进去 ——
    /// 玩家白天搬走桌椅，他的效果应当立刻停，而不是等第二天。
    /// </summary>
    public bool StorytellerPerforming => InnStoryteller.CanPerform(storytellerOnDuty, TeaSeats);

    /// <summary>今天实际来了几位说书人招的文人（日结显示）。</summary>
    public int StorytellerScholarsToday => storytellerScholarsSpawned;

    /// <summary>今天靠开讲多攒的声望合计（日结显示）。</summary>
    public float StorytellerReputationToday => storytellerRepToday;

    // ── 第 15 周：护院 ──

    /// <summary>
    /// 护院在不在岗。**在岗就等于在干活** —— 他没有前置条件（不像说书人要茶座），
    /// 站在门口本身就是他的岗位；第 17 周做踢馆时才会需要判「拦不拦得住」。
    /// </summary>
    public bool GuardOnDuty => guardOnDuty;

    /// <summary>今天他压下几起闹事（日结显示）。</summary>
    public int GuardCurbedToday => guardCurbedToday;

    /// <summary>今天替店里挡下多少点声誉（一起闹事省 2 点）。</summary>
    public float GuardReputationSavedToday => guardSavedRepToday;

    // ── 第 15 周：武功词条 ──

    /// <summary>词条等级簿（面板读、存档写、自检断言都从这里来）。</summary>
    public InnStaffSkillBook Skills => skills;

    /// <summary>今天来应聘的几位（面板只读；请走的那位仍在列表里，taken = true）。</summary>
    public IReadOnlyList<InnCandidate> CandidatesToday => candidatesToday;

    /// <summary>候选池数值。config 缺失时给一份和 InnConfig 默认值一致的兜底。</summary>
    public InnCandidateRules CandidateRules => config == null
        ? new InnCandidateRules(3, 5, 0.8f, 60f, 85f)
        : new InnCandidateRules(
            basePoolSize: Mathf.Max(1, config.candidateBasePoolSize),
            maxPoolSize: Mathf.Max(1, config.candidateMaxPoolSize),
            premiumRate: config.candidatePremiumRate,
            skill1Reputation: config.candidateSkill1Reputation,
            skill2Reputation: config.candidateSkill2Reputation);


    /// <summary>词条数值。config 缺失时给一份和 InnConfig 默认值一致的兜底，自检无 asset 也能跑。</summary>
    public InnSkillRates SkillRates => config == null
        ? new InnSkillRates(20, 45, 15, 35, 1.3f, 1.6f, 0.4f, 0.8f)
        : new InnSkillRates(
            qinggongCost1: Mathf.Max(0, config.qinggongCost1),
            qinggongCost2: Mathf.Max(0, config.qinggongCost2),
            daofaCost1: Mathf.Max(0, config.daofaCost1),
            daofaCost2: Mathf.Max(0, config.daofaCost2),
            qinggongMul1: config.qinggongSpeedMul1,
            qinggongMul2: config.qinggongSpeedMul2,
            daofaBonus1: config.daofaSpeedBonus1,
            daofaBonus2: config.daofaSpeedBonus2);

    /// <summary>跑堂移速倍率（轻功）。**未学必须是 1**，否则没学词条的跑堂和旧版本不一样。</summary>
    public float WaiterSpeedMultiplier =>
        InnStaffSkill.MoveSpeedMultiplier(skills.LevelOf(InnStaffRole.Waiter), SkillRates);

    /// <summary>刀法给厨房的出菜速度加成（直接加在基速上）。</summary>
    public float SkillKitchenBonus =>
        InnStaffSkill.KitchenBonus(skills.LevelOf(InnStaffRole.Cook), SkillRates);

    /// <summary>今天有几位客人因为厨房排满没吃上饭（日结归因）。</summary>
    public int KitchenBusyToday => kitchenBusyToday;

    /// <summary>
    /// 现在能不能教这一级。给面板决定按钮灰不灰 —— 判定理在这里，
    /// 面板只显示 <paramref name="reason"/>，不自己再写一遍门槛。
    /// </summary>
    public bool CanLearnSkill(InnStaffRole role, out int cost, out string reason)
    {
        cost = 0;
        StaffSkillId id = InnStaffSkill.SkillOf(role);
        if (id == StaffSkillId.None)
        {
            reason = $"{InnPayroll.RoleName(role)}没有可教的功夫";
            return false;
        }

        int level = skills.LevelOf(role);
        if (level >= InnStaffSkill.MaxLevel)
        {
            reason = $"「{InnStaffSkill.SkillName(id)}」已经练到{InnStaffSkill.LevelName(level)}了";
            return false;
        }

        if (!IsStaffOnDuty(role))
        {
            // 人不在，教给谁？这条限制不是为了刁难：词条挂在岗位上，
            // 空着岗位升一级只会让玩家付了钱却看不到任何变化
            reason = $"{InnPayroll.RoleName(role)}不在店里，先雇人再请教";
            return false;
        }

        cost = InnStaffSkill.CostOf(id, level + 1, SkillRates);
        int silver = PlayerWallet.Instance != null ? PlayerWallet.Instance.Silver : 0;
        if (silver < cost)
        {
            reason = $"请师傅要 {cost} 两，手上只有 {silver} 两";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    /// <summary>
    /// 花钱请师傅教一级。**扣钱与失败提示只在这一处** ——
    /// 和 TryHire 同一条原则：等级涨了钱没扣，比「学不了」难查得多。
    /// 词条不随雇人重置：换人不退钱，也不清等级（教的是这家店的手艺）。
    /// </summary>
    public bool TryLearnSkill(InnStaffRole role, out string message)
    {
        if (!CanLearnSkill(role, out int cost, out string reason))
        {
            message = reason;
            return false;
        }

        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet == null || !wallet.TrySpend(cost))
        {
            message = "银两不够";
            return false;
        }

        StaffSkillId id = InnStaffSkill.SkillOf(role);
        int before = skills.LevelOf(role);
        skills.SetLevel(role, before + 1);
        if (skills.LevelOf(role) != before + 1)
        {
            // 等级没真的涨（岗位没有词条 / 已到顶）：钱退回去。
            // CanLearnSkill 已经挡过这两种情况，这里是最后一道保险 ——
            // 「扣了钱等级没动」是玩家最难自己发现的一类 bug
            wallet.Add(cost);
            message = "学艺失败（已退回银两）";
            Debug.LogError($"[InnDirector] {InnStaffSkill.FullName(role)} 升级未生效，已退款 {cost} 两");
            return false;
        }

        skillCostToday += cost;
        dayExpense += cost;
        message = $"{InnPayroll.RoleName(role)}的{InnStaffSkill.SkillName(id)}练到" +
                  $"「{InnStaffSkill.LevelName(skills.LevelOf(role))}」（{cost} 两）：" +
                  $"{InnStaffSkill.Describe(id, skills.LevelOf(role), SkillRates)}";
        Debug.Log($"[InnDirector] 第 {day} 日教{InnStaffSkill.FullName(role)}：{before} → {skills.LevelOf(role)}，{cost} 两");
        return true;
    }

    /// <summary>把武功词条等级写进布局档（由 FurniturePlacer 在落盘时调用）。</summary>
    public void ExportSkillsTo(InnLayoutData layout)
    {
        skills.Export(layout);
    }

    /// <summary>读档恢复词条等级。旧档没有这两个字段 → 都是 0 = 还没教过。</summary>
    public void SetSkillsFromSave(InnLayoutData layout)
    {
        skills.Import(layout);
    }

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

    // ── 第 14 周：势力好感 ──
    /// <summary>势力好感（账房第三段、事件结算、独家菜解锁都从这里读）。</summary>
    public InnFavor Favor => favor;

    /// <summary>势力事件簿：演过哪几条、上次是哪天（同一条至少隔 CooldownDays 天）。</summary>
    public FactionEventBook FactionEvents => factionEvents;

    /// <summary>今天是不是正等玩家回话。等回话期间不放客人进门（见 WaitForDayEnd）。</summary>
    public bool FactionEventPending => factionEventPending || innEventPending;

    /// <summary>经营事件簿（十条江湖事，冷却记录随存档落盘）。</summary>
    public InnEventBook InnEvents => innEvents;

    /// <summary>正邪秤（只由事件选项改）。账房面板与抽客权重都从这里读。</summary>
    public InnAlignment Alignment => alignment;

    /// <summary>把好感与已触发事件写进布局档（由 FurniturePlacer 在落盘时调用）。</summary>
    public void ExportFavorTo(InnLayoutData layout)
    {
        if (layout == null)
        {
            return;
        }

        layout.favorOrthodox = favor.Get(GuestFaction.Orthodox);
        layout.favorEvil = favor.Get(GuestFaction.Evil);
        layout.favorCourt = favor.Get(GuestFaction.Court);
        layout.favorGuild = favor.Get(GuestFaction.Guild);
        factionEvents.Export(layout.favorEventsSeen);
        innEvents.Export(layout.eventSeen);
        layout.alignment = alignment.Value;
    }

    /// <summary>
    /// 读档恢复好感与已触发事件。旧档没有这些字段 → 四个 0 + 空表，即「四面中立、一件都没演过」，
    /// 正是新开一局的状态，不需要额外兼容分支。
    /// </summary>
    public void SetFavorFromSave(InnLayoutData layout)
    {
        if (layout == null)
        {
            return;
        }

        favor.Set(GuestFaction.Orthodox, layout.favorOrthodox);
        favor.Set(GuestFaction.Evil, layout.favorEvil);
        favor.Set(GuestFaction.Court, layout.favorCourt);
        favor.Set(GuestFaction.Guild, layout.favorGuild);
        factionEvents.Import(layout.favorEventsSeen);
        innEvents.Import(layout.eventSeen);
        alignment.Set(layout.alignment);   // 旧档读出 0 = 不偏不倚，正是新局状态
    }

    // ── 第 19 周：夜间竞争的对外出口 ──
    // 面板只读这些方法，不自己判点数/声誉/成功率。结算全部走 InnNightSettlement。

    public bool NightActive => nightActive;

    /// <summary>日结面板关闭后由打烊流程调用：开一夜的点数，并弹面板。</summary>
    public void BeginNight()
    {
        nightPlan.BeginNight(day, innRank, storytellerOnDuty);
        nightBook.BeginNight();
        nightActive = true;
        phase = InnDayPhase.Night;   // Phase 3：日结面板关掉后进入夜间阶段（HUD 不再显示经营按钮）
        InnAudio.SetZone(InnBgmZone.Night);   // 第 22 周：夜曲在夜间面板打开时切，不需要新场景
        raidGuardedTonight = false;
        raidSettled = false;
        pendingRaidIndex = -1;

        // 对手今夜来不来：按名单顺序掷，第一家命中就停（每晚最多一家得手）。
        // 掷骰放在夜间开始时，结算放在睡觉时 —— 玩家不知道今夜谁来，但守夜一定挡得住。
        if (rivals != null && rivals.Count > 0)
        {
            nightRivalIndex = Mathf.Clamp(nightRivalIndex, 0, rivals.Count - 1);
            for (int i = 0; i < rivals.Count; i++)
            {
                if (rivals.All[i].IsRetired)
                {
                    continue;   // 已关门的对手夜里不会来摸店
                }

                float roll = UnityEngine.Random.value;
                if (roll < RaidChanceFor(rivals.All[i]))
                {
                    pendingRaidIndex = i;
                    pendingRaidRoll = roll;
                    pendingRaidRepRoll = UnityEngine.Random.value;
                    break;
                }
            }
        }

        OpenNightPanel();
    }

    /// <summary>可选目标数（面板据此生成按钮，不再写死「悦来」一家）。</summary>
    public int NightRivalCount => rivals != null ? rivals.Count : 0;

    public int NightRivalIndex => nightRivalIndex;

    /// <summary>该对手是否已关门（声誉见底，v1.1 方向二）。越界按关门处理。</summary>
    public bool IsNightRivalRetired(int index)
    {
        return rivals == null || index < 0 || index >= rivals.Count || rivals.All[index].IsRetired;
    }

    /// <summary>镇上是否还有没关门的对手。全打垮后夜里只能睡觉。</summary>
    public bool HasOpenNightRival
    {
        get
        {
            if (rivals == null)
            {
                return false;
            }
            for (int i = 0; i < rivals.Count; i++)
            {
                if (!rivals.All[i].IsRetired)
                {
                    return true;
                }
            }
            return false;
        }
    }

    public string NightRivalName(int index)
    {
        return rivals != null && index >= 0 && index < rivals.Count
            ? rivals.All[index].Name : string.Empty;
    }

    /// <summary>面板上一行写完对手性格：声誉、记仇、夜里来不来。</summary>
    public string DescribeNightRival(int index)
    {
        if (rivals == null || index < 0 || index >= rivals.Count)
        {
            return "无对手";
        }
        InnRival rival = rivals.All[index];
        if (rival.IsRetired)
        {
            return $"{rival.Name}｜已关门（声誉见底，不再分客、夜里也不来）";
        }
        string grudge = rival.Grudge > 1f ? $"记仇 ×{rival.Grudge:0.0}" : "寻常脾气";
        float yardBonus = YardGuardBonus();
        float raidChance = RaidChanceFor(rival);
        string raid = rival.EffectiveCounterChance > 0f
            ? $"夜里 {InnCounterRaid.PercentText(raidChance)} 摸店"
              + (yardBonus > 0f ? $"（院子夜防 −{Mathf.RoundToInt(yardBonus * 100f)}%）" : string.Empty)
            : "不来夜里";
        return $"{rival.Name}｜声誉 {Mathf.RoundToInt(rival.Reputation)}｜{grudge}｜{raid}｜{rival.MoodName}";
    }

    /// <summary>面板切目标：只改选择，不扣点、不算判定。</summary>
    public void SelectNightRival(int index)
    {
        if (rivals == null || rivals.Count == 0)
        {
            return;
        }
        nightRivalIndex = Mathf.Clamp(index, 0, rivals.Count - 1);
    }

    /// <summary>
    /// F10 调试入口；正常流程 BeginNight 已弹过。
    /// 白天按 F10 不给开 —— 那时 nightActive=false，面板显示的会是昨夜状态，
    /// 玩家点了行动全被拒，只会以为系统坏了。
    /// </summary>
    public void OpenNightPanel()
    {
        if (!nightActive || UIManager.Instance == null)
        {
            ShowToast("夜间只在打烊后开放", 2f);
            return;
        }
        if (!UIManager.Instance.IsOpen<NightPanel>())
        {
            UIManager.ShowPanel<NightPanel>();
        }
    }

    /// <summary>今夜点数与条件的说明（面板直接显示）。</summary>
    public string DescribeNight()
    {
        return $"第 {day} 夜｜" + nightPlan.Describe() +
            (storytellerOnDuty ? "（说书人在岗）" : string.Empty) +
            (innRank >= InnNightPlan.RankBonusLevel ? "（中级客栈）" : string.Empty);
    }

    /// <summary>每种行动的成功率与门槛（面板只读，不算）。</summary>
    public string DescribeNightAction(InnNightActionType type)
    {
        InnNightActionInfo info = InnNightActionCatalog.Get(type);
        if (type == InnNightActionType.SpreadRumor && !storytellerOnDuty)
        {
            return "需先雇说书人";
        }

        if (type == InnNightActionType.Bribe)
        {
            // 收买必成；面板要写清花多少，否则玩家不知道这是在「买确定性」
            return $"{InnNightActionRules.ChanceText(1f)} {info.name}（花 {InnNightActionCatalog.BribeCost} 两）";
        }

        float chance = NightChance(type, nightRivalIndex);
        string extra = type == InnNightActionType.StealRecipe && IsRivalAlerted(nightRivalIndex)
            ? "（对街有防备）" : string.Empty;
        return InnNightActionRules.ChanceText(chance) + " " + info.name + extra;
    }

    public string DescribeLastNight()
    {
        IReadOnlyList<string> lines = nightBook.LastNightReport;
        if (lines == null || lines.Count == 0)
        {
            return "头一夜，还没人出去过";
        }
        return string.Join("；", lines);
    }

    private bool IsRivalAlerted(int index)
    {
        return nightBook.IsAlerted(index, day);
    }

    private float NightChance(InnNightActionType type, int rivalIndex)
    {
        float rivalRep = rivals != null && rivals.Count > rivalIndex
            ? rivals.All[rivalIndex].Reputation : 50f;
        int skill = type == InnNightActionType.SpreadRumor
            ? skills.LevelOf(InnStaffRole.Storyteller)
            : Mathf.Max(skills.LevelOf(InnStaffRole.Waiter), skills.LevelOf(InnStaffRole.Guard));
        return InnNightActionRules.Chance(type, skill, reputation.Value, rivalRep, IsRivalAlerted(rivalIndex));
    }

    /// <summary>
    /// 执行一次夜间行动。点数不足、未开局、门槛不满足都拒绝且不扣点。
    /// 判成派在 InnNightSettlement：成功写副本菜/压对手声誉，失败扣声誉并让对手警觉 —— **不罚银两**。
    /// </summary>
    public bool TryNightAction(InnNightActionType type, int rivalIndex)
    {
        if (!nightActive || nightPlan.IsDone)
        {
            ShowToast("今夜没有行动点了，点「睡觉」收工", 3f);
            return false;
        }

        if (rivals == null || rivals.Count == 0)
        {
            ShowToast("镇上没有对手客栈，今夜无事可做", 3f);
            return false;
        }

        rivalIndex = Mathf.Clamp(rivalIndex, 0, rivals.Count - 1);
        if (!HasOpenNightRival)
        {
            ShowToast("镇上的对手都关门了，今夜无事可做，点「睡觉」收工", 4f);
            return false;
        }

        if (rivals.All[rivalIndex].IsRetired)
        {
            ShowToast($"{rivals.All[rivalIndex].Name} 已经关门了，换一家", 3f);
            return false;
        }

        if (type == InnNightActionType.SpreadRumor && !storytellerOnDuty)
        {
            ShowToast("造谣得有说书人在岗", 3f);
            return false;
        }

        // v1.1 方向二：收买要现钱，钱不够同样在扣点之前拒绝（门槛全过才扣点）
        PlayerWallet wallet = PlayerWallet.Instance;
        int bribeCost = InnNightActionCatalog.BribeCost;
        if (type == InnNightActionType.Bribe)
        {
            if (wallet == null || wallet.Silver < bribeCost)
            {
                ShowToast($"收买要花 {bribeCost} 两，手上不够", 3f);
                return false;
            }
        }

        // 门槛全过了才扣点：造谣没雇说书人被拒时白扣一点，玩家会觉得系统坑人。
        nightPlan.TrySpend();
        if (type == InnNightActionType.Bribe)
        {
            wallet.TrySpend(bribeCost);
        }

        float roll = UnityEngine.Random.value;
        float repRoll = UnityEngine.Random.value;
        InnNightSettlement.Result result;
        string line;
        string rivalName = rivals.All[rivalIndex].Name;

        if (type == InnNightActionType.StealRecipe)
        {
            float rivalRep = rivals.All[rivalIndex].Reputation;
            int skill = Mathf.Max(skills.LevelOf(InnStaffRole.Waiter), skills.LevelOf(InnStaffRole.Guard));
            result = InnNightSettlement.Steal(rivalIndex, reputation.Value, rivalRep, skill,
                IsRivalAlerted(rivalIndex), roll, repRoll);
            if (result.success)
            {
                Recipe source = RecipeCatalog.ById(InnRivals.SignatureRecipeId(rivalIndex));
                if (source != null && stolenRecipes.Add(rivalIndex, source))
                {
                    line = $"从{rivals.All[rivalIndex].Name}抄来一道菜谱";
                }
                else
                {
                    line = $"去了{rivals.All[rivalIndex].Name}，菜谱已经抄过了";
                }
            }
            else
            {
                nightBook.MarkCaught(rivalIndex, day);
                line = $"夜探{rivals.All[rivalIndex].Name}失手，声誉 −" + (-result.selfRepDelta);
            }
        }
        else if (type == InnNightActionType.SpreadRumor)
        {
            float rivalRep = rivals.All[rivalIndex].Reputation;
            result = InnNightSettlement.Rumor(reputation.Value, rivalRep,
                skills.LevelOf(InnStaffRole.Storyteller), roll, repRoll,
                rivals.All[rivalIndex].Grudge);   // 黑店记仇 ×1.5，反噬更重
            line = result.success
                ? $"说书人放话，{rivals.All[rivalIndex].Name}名声受损"
                : $"造谣被识破，{rivals.All[rivalIndex].Name}记仇，自己声誉 −" + (-result.selfRepDelta);
        }
        else if (type == InnNightActionType.Bribe)
        {
            result = InnNightSettlement.Bribe(roll);
            rivalName = rivals.All[rivalIndex].Name;
            line = $"花 {InnNightActionCatalog.BribeCost} 两打点{rivalName}的伙计，对街招牌被冷落（声誉 −{-result.rivalRepDelta}）";
        }
        else
        {
            result = InnNightSettlement.Guard(roll);
            raidGuardedTonight = true;            // 守夜兑现：今夜对手摸店必被挡下
            line = "守了一夜，店里平安";
        }

        if (result.selfRepDelta != 0)
        {
            AddReputation(result.selfRepDelta);
        }
        if (result.rivalRepDelta != 0)
        {
            rivals.All[rivalIndex].AddReputation(result.rivalRepDelta);
            if (rivals.All[rivalIndex].IsRetired)
            {
                line += $"，{rivalName}关门歇业";   // v1.1：声誉见底即退场，写进夜账与 toast
            }
        }
        nightBook.Note(line);
        ShowToast(line + $"（成功率 {InnNightActionRules.ChanceText(result.chance)}）", 5f);

        if (nightPlan.IsDone)
        {
            SettleCounterRaid();                  // 点用完了也照常结算反击，不能跳过
            nightActive = false;
            if (UIManager.Instance != null)
            {
                UIManager.Instance.Close("Night");
            }
        }
        return true;
    }

    /// <summary>睡觉/外力关面板：结束今夜。夜间记录属于这一局，随存档走，F8 才清。</summary>
    public void EndNight()
    {
        if (!nightActive)
        {
            return;
        }
        nightPlan.EndNight();
        SettleCounterRaid();
        nightActive = false;
        InnAudio.SetZone(InnBgmZone.Hall);
    }

    /// <summary>
    /// 结算对手今夜的反击。只走一次：点数用尽与点「睡觉」都会到达这里，不能双重扣声誉。
    /// 被偷是唯一会惊动风闻的分支 —— 「不许静默扣」是第 20 周的验收条件。
    /// </summary>
    private void SettleCounterRaid()
    {
        if (raidSettled || pendingRaidIndex < 0 || rivals == null
            || pendingRaidIndex >= rivals.Count)
        {
            return;
        }
        raidSettled = true;

        InnRival attacker = rivals.All[pendingRaidIndex];
        if (attacker.IsRetired)
        {
            return;   // 夜里被打到关门的对手，来不及出手
        }
        InnCounterRaidResult result = InnCounterRaid.Resolve(
            pendingRaidIndex, RaidChanceFor(attacker), raidGuardedTonight,
            pendingRaidRoll, pendingRaidRepRoll);

        if (result.outcome == InnRaidOutcome.None)
        {
            return;   // 没来就不要写「今夜平安」，否则每天一条噪声冲淡真预警
        }

        string line = InnCounterRaid.Describe(result, attacker.Name, false);
        nightBook.Note(line);

        if (result.outcome == InnRaidOutcome.Stolen)
        {
            if (result.selfRepDelta != 0)
            {
                AddReputation(result.selfRepDelta);
            }
            attacker.AddReputation(1f);   // 抄到菜后胆子变大：次日分流略多，代价可测
            RumorBook.MarkUnread(InnCounterRaid.TheftWarningRumorId);
            ShowToast(line + "；明日风闻有预警", 6f);
        }
        else
        {
            ShowToast(line, 4f);
        }
    }

    /// <summary>
    /// 开局剧本给的声誉。真源是主界面选择写进的 PlayerPrefs；读档时 by 存档覆盖，
    /// F8 重开才重新读这里 —— 这样读老档不会被新选的剧本偷偷改声誉。
    /// </summary>
    private static float InitialReputation()
    {
        InnScenario scenario = InnScenarioTable.FromValue(
            PlayerPrefs.GetInt(InnScenarioTable.PrefsKey, (int)InnScenario.Roadside));
        return InnScenarioTable.Get(scenario).reputation;
    }

    private static int ParseScenarioId(string raw)
    {
        int value;
        return int.TryParse(raw, out value) ? value : 0;
    }

    /// <summary>
    /// 乞儿链是否走完。委托板自举比导演晚，可能暂时取不到 —— 那时按「没完成」兜底，
    /// 玩家晚一帧再点就有结果，不会误开门。
    /// </summary>
    public bool BeggarChainDone
    {
        get
        {
            InnQuestLog log = InnQuestBoard.Instance != null ? InnQuestBoard.Instance.Log : null;
            if (log == null)
            {
                return false;
            }

            InnQuestState feed = log.Find(InnQuestCatalog.BeggarFeedId);
            InnQuestState ear = log.Find(InnQuestCatalog.BeggarEarId);
            InnQuestState guard = log.Find(InnQuestCatalog.BeggarGuardId);
            return InnAnalystBook.CanHire(feed != null && feed.done,
                ear != null && ear.done, guard != null && guard.done);
        }
    }

    /// <summary>
    /// 请乞儿做包打听（第 21 周）。乞儿是报恩入职，**不花钱也不领日薪** ——
    /// 一旦挂进工资表就会推翻第 17 周配平的经济，而他的产出是信息，不是接客。
    /// </summary>
    public bool TryHireAnalyst(out string message)
    {
        if (analyst.Hired)
        {
            message = "包打听已经在店里了";
            return false;
        }

        if (!BeggarChainDone)
        {
            message = "先走完「乞儿入行」三步（赠食 → 听风闻 → 击退混混）";
            return false;
        }

        analyst.TryHire(true, true, true, day);
        message = "乞儿入了行：明早开始，他会把昨夜对街的动静讲给你听";
        ShowToast(message, 6f);
        return true;
    }

    /// <summary>
    /// 天亮推送情报：昨夜动向从夜账读（判定不在这里重做），今日分客现算。
    /// 没雇包打听时只留一句风闻提示 —— 量化验收的「每天最多 1 条旧风闻」由
    /// <see cref="InnIntelRules.RumorsToPush"/> 控制，这里不替乞丐把风闻全部标已读。
    /// </summary>
    private void PushMorningIntel()
    {
        if (!analyst.Hired)
        {
            morningIntel = $"门口老乞丐今天有 {RumorBook.UnreadCount} 条闲话（点他听一条）";
            return;
        }

        List<string> names = new List<string>();
        List<int> taken = new List<int>();
        if (rivals != null)
        {
            for (int i = 0; i < rivals.Count; i++)
            {
                names.Add(rivals.All[i].Name);
                taken.Add(RivalTakenBy(i));
            }
        }

        morningIntel = InnIntelRules.DescribeNightReport(nightBook.LastNightReport)
            + "；" + InnIntelRules.DescribeFlow(stolenToday, names, taken);
        nightIntelCount++;
        UIToast.Show(morningIntel, 7f);
    }

    /// <summary>
    /// 第五章「客栈的去处」完成时裁定结局。判定只看正邪秤（<see cref="InnEndingRules.Decide"/>），
    /// 触发与否看委托（第五章章节门已保证前四章走完），两件事分开才不会「声誉够了却提前结局」。
    /// </summary>
    public void NotifyMainEnding()
    {
        InnEnding ending = InnEndingRules.Decide(alignment.Value);
        if (!endingBook.TryReach(ending))
        {
            return;
        }

        string text = $"结局 · {InnEndingRules.TitleOf(ending)}：{InnEndingRules.Describe(ending)}";
        ShowToast(text, 12f);
        Debug.Log("[InnDirector] 主线结局：" + InnEndingRules.IdOf(ending));
    }

    /// <summary>夜间状态写进布局档（v9）。旧档读空串 = 从没在夜里动过手。</summary>
    public void ExportNightTo(InnLayoutData layout)
    {
        if (layout == null)
        {
            return;
        }
        layout.nightAlert = nightBook.ExportAlert();
        layout.nightStolenRecipes = nightBook.ExportRecipes();
        layout.analystState = analyst.Export();
        layout.endingId = endingBook.Export();
        layout.nightIntelCount = nightIntelCount;
        layout.scenarioId = InnScenarioTable.ToValue(
            InnScenarioTable.FromValue(PlayerPrefs.GetInt(InnScenarioTable.PrefsKey, 0))).ToString();
        ExportKitchenLabTo(layout);
    }

    /// <summary>第 20 周：只存研发菜，时令菜按 day 重算 —— 存了会在换季后变成「昨天的菜」。</summary>
    public void ExportKitchenLabTo(InnLayoutData layout)
    {
        if (layout == null)
        {
            return;
        }

        StringBuilder sb = new StringBuilder();
        foreach (string id in dynamicRecipes.Ids)
        {
            if (InnSignatureRecipes.IsSeasonalId(id))
            {
                continue;
            }
            if (sb.Length > 0)
            {
                sb.Append("|");
            }
            sb.Append(id);
        }
        layout.researchedRecipes = sb.ToString();
        layout.recipeMastery = recipeMastery.Export();
    }

    /// <summary>旧档空串 = 没研发过、没攒火候；时令菜由 BeginPrep 按天注册。</summary>
    public void SetKitchenLabFromSave(InnLayoutData layout)
    {
        if (layout == null)
        {
            return;
        }
        dynamicRecipes.ImportIds(layout.researchedRecipes, InnSignatureRecipes.Rebuild);
        recipeMastery.Import(layout.recipeMastery);
        currentSeasonalId = string.Empty;   // BeginPrep 会按新的 day 重新挂应季菜
        dishFlowBonus = 0;
    }

    /// <summary>读档恢复夜间账本；顺带把副本菜重新注册到菜单链路。</summary>
    public void SetNightFromSave(InnLayoutData layout)
    {
        if (layout == null)
        {
            return;
        }
        nightBook.Import(layout.nightAlert, layout.nightStolenRecipes);
        analyst.Import(layout.analystState);
        endingBook.Import(layout.endingId);
        nightIntelCount = layout.nightIntelCount < 0 ? 0 : layout.nightIntelCount;

        // 开局剧本随存档走：读老档时把剧本写回 PlayerPrefs 与钱包基准，
        // 否则 F8 重开会拿「当前主界面选的剧本」而不是这一局开档时的剧本。
        InnScenario scenario = InnScenarioTable.FromValue(string.IsNullOrEmpty(layout.scenarioId)
            ? 0
            : ParseScenarioId(layout.scenarioId));
        PlayerPrefs.SetInt(InnScenarioTable.PrefsKey, InnScenarioTable.ToValue(scenario));
        if (PlayerWallet.Instance != null)
        {
            PlayerWallet.Instance.ApplyScenario(scenario);
        }

        stolenRecipes.Reset();
        if (nightBook.StolenRecipes != null)
        {
            for (int i = 0; i < nightBook.StolenRecipes.Count; i++)
            {
                int rivalIndex;
                if (int.TryParse(nightBook.StolenRecipes[i].Replace(InnStolenRecipeBook.IdPrefix, string.Empty), out rivalIndex))
                {
                    // 与偷菜时同一张招牌表：读档前后副本菜的售价/食材必须一致
                    Recipe source = RecipeCatalog.ById(InnRivals.SignatureRecipeId(rivalIndex));
                    if (source != null)
                    {
                        stolenRecipes.Add(rivalIndex, source);
                    }
                }
            }
        }
    }

    /// <summary>这条选项现在付得起吗（面板据此禁用按钮）。免费选项恒为 true。</summary>
    public bool CanAffordFactionEventOption(FactionEventOption option)
    {
        if (option == null || !option.CostsSilver)
        {
            return true;
        }

        PlayerWallet wallet = PlayerWallet.Instance;
        return wallet != null && wallet.Silver >= option.silverCost;
    }

    /// <summary>
    /// 结算一个事件选项：扣钱 → 好感 → 声誉 → 收尾（恢复放客、写盘、关面板）。
    /// 付不起时**不改任何状态**并返回 false，面板只负责把按钮置灰。
    /// </summary>
    public bool TryResolveFactionEvent(FactionEvent raised, int optionIndex, out string message)
    {
        message = string.Empty;

        FactionEventOption option = raised != null ? raised.OptionAt(optionIndex) : null;
        if (option == null)
        {
            message = "这个选项已经不存在了";
            return false;
        }

        if (!CanAffordFactionEventOption(option))
        {
            message = $"银两不足：这项要 {option.silverCost} 两";
            return false;
        }

        PlayerWallet wallet = PlayerWallet.Instance;
        if (option.CostsSilver && (wallet == null || !wallet.TrySpend(option.silverCost)))
        {
            message = $"银两不足：这项要 {option.silverCost} 两";
            return false;
        }

        // 好感是这条事件的正菜；声誉只有「打点」那类选项才动
        for (int i = 0; i < option.DeltaCount; i++)
        {
            FavorDelta delta = option.DeltaAt(i);
            favor.Add(delta.faction, delta.amount);
        }

        if (option.reputation != 0)
        {
            AddReputation(option.reputation);
        }

        message = $"{raised.title}：{option.EffectText()}";
        FinishFactionEvent(message, true);
        return true;
    }

    /// <summary>
    /// 面板唯一入口：同一套选项按钮，按「现在挂着哪一类事件」分流到各自的结算函数。
    /// 面板自己不判断事件类型 —— 判定只有一个地方，以后再加第三类事件也不用改 UI。
    /// </summary>
    public bool TryResolveEventOption(FactionEvent view, int optionIndex, out string message)
    {
        if (innEventPending && pendingInnEvent != null && pendingInnEvent.view == view)
        {
            return TryResolveInnEventOption(pendingInnEvent, optionIndex, out message);
        }

        return TryResolveFactionEvent(view, optionIndex, out message);
    }

    /// <summary>
    /// 结算经营事件选项（第 17 周）。和势力事件共用面板，所以**不能**走同一个结算函数：
    /// 这里有正邪秤、现钱奖励和踢馆判定，而第 14 周那八条一条都不改这些。
    /// 付不起时不改任何状态，面板只负责把按钮置灰。
    /// </summary>
    public bool TryResolveInnEventOption(InnEvent raised, int optionIndex, out string message)
    {
        message = string.Empty;
        FactionEventOption option = raised != null && raised.view != null
            ? raised.view.OptionAt(optionIndex) : null;
        if (option == null)
        {
            message = "这个选项已经不存在了";
            return false;
        }

        if (!CanAffordFactionEventOption(option))
        {
            message = $"银两不足：这项要 {option.silverCost} 两";
            return false;
        }

        PlayerWallet wallet = PlayerWallet.Instance;
        if (option.CostsSilver && (wallet == null || !wallet.TrySpend(option.silverCost)))
        {
            message = $"银两不足：这项要 {option.silverCost} 两";
            return false;
        }

        InnDifficultyTier tier = DifficultyTier;
        string extra = string.Empty;

        // 踢馆：只有「让他进来比划」这一项要真判。护院在岗 + 至少一件兵器架才拦得住；
        // 拦不住照样赔桌椅钱、扣声誉，但正邪 +5 照给 —— 怂不怂是一回事，敢不敢应战是另一回事。
        if (raised.effect == InnEventEffect.Challenge && optionIndex == 0)
        {
            int armories = NeedMatcher.CountTag(GetSnapshot(), FurnitureTag.Weapon);
            // 正邪联动：侠义名头 + 正派友善以上，街坊肯替你搭把手（抵一件兵器）。
            // 判定仍只有 InnGuard.CanIntercept 一处，这里只决定「算不算有一件」。
            int backup = alignment.Tier == InnAlignmentTier.Just
                && favor.Get(GuestFaction.Orthodox) >= 15 ? 1 : 0;
            bool blocked = InnGuard.CanIntercept(guardOnDuty, armories + backup);
            if (blocked)
            {
                if (wallet != null && raised.winSilver > 0)
                {
                    wallet.Add(raised.winSilver);
                }
                AddReputation(2);
                challengeWins++;
                // 乞儿入行第三步要「踢馆赢一次」：这是唯一一处能算赢的地方，直接告诉委托板
                InnQuestBoard questBoard = InnQuestBoard.Instance;
                if (questBoard != null)
                {
                    questBoard.NotifyEventCleared(InnEventCatalog.ChallengeId);
                }

                extra = $"护院带着兵器架拦住了，彩头 +{raised.winSilver} 两、声誉 +2";
            }
            else
            {
                int loss = InnDifficultyTable.Severity(raised.loseSilver, tier);
                if (wallet != null && loss > 0)
                {
                    wallet.TrySpend(loss);
                }
                int repLoss = InnDifficultyTable.Severity(-8, tier);
                AddReputation(repLoss);
                extra = $"没护院撑不住场面，赔 {loss} 两、声誉 {repLoss}";
            }
        }

        if (option.silverGain > 0 && wallet != null)
        {
            wallet.Add(option.silverGain);
        }

        for (int i = 0; i < option.DeltaCount; i++)
        {
            FavorDelta delta = option.DeltaAt(i);
            favor.Add(delta.faction, InnDifficultyTable.Severity(delta.amount, tier));
        }

        if (option.reputation != 0)
        {
            AddReputation(InnDifficultyTable.Severity(option.reputation, tier));
        }

        if (option.alignment != 0)
        {
            alignment.Add(InnDifficultyTable.Severity(option.alignment, tier));
        }

        message = raised.view.title + "：" + option.EffectText()
            + (string.IsNullOrEmpty(extra) ? string.Empty : "　" + extra);
        FinishFactionEvent(message, true);
        return true;
    }

    /// <summary>
    /// 收尾：恢复放客、提示、落盘。
    /// <paramref name="closePanel"/> 由调用方决定 —— 面板自己关的时候不必再 Close 一次。
    /// </summary>
    private void FinishFactionEvent(string message, bool closePanel)
    {
        factionEventPending = false;
        pendingFactionEvent = null;
        innEventPending = false;
        pendingInnEvent = null;

        // 事件期间一个客人都没放（见 WaitForDayEnd），选完立刻开始进人，别让玩家干等
        nextSpawnTime = Mathf.Min(nextSpawnTime, Time.time + 0.5f);

        if (!string.IsNullOrEmpty(message))
        {
            ShowToast(message, 6f);
            Debug.Log($"[InnDirector] 第 {day} 日江湖事件：{message}");
        }

        // 好感与已触发记录都要立刻落盘：玩家可能选完事件就直接关游戏，
        // 防抖写盘（拖家具才用）等不到那一刻。
        if (furniturePlacer != null)
        {
            furniturePlacer.SaveAllFurniture();
        }

        if (closePanel)
        {
            UIManager ui = UIManager.Instance;
            if (ui != null)
            {
                ui.Close("FactionEvent");
            }
        }
    }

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
        reputation = new InnReputation(InitialReputation());
        rivals = CreateRivals(config);

        // 独家菜解锁（第 14 周）：菜单本身不看好感，由这里把「该势力够不够敬重」塞进去。
        // 判定写在一处，上架 / 补菜 / 点菜三条路径就都跑同一个口径，不会出现「面板能上架、客人点不到」。
        menu.SetUnlockCheck(recipe => recipe.UnlockMet(favor.Get(recipe.requiredFaction)));

        // Phase 5：后厨设备门槛 —— 只认后院里的灶/蒸笼/烤炉，由导演按当前布置拼工位掩码；
        // 判定仍在 KitchenStationRules 一处，菜单自己不碰场景（仍是纯 C#）。为 null 的自检不受影响。
        menu.SetStationCheck(recipe => KitchenStationRules.Satisfied(recipe, YardStationMask()));

        // 夜间副本菜（第 19 周）：接到 RecipeCatalog.ById 的动态层，走完整上架/做菜链路
        RecipeCatalog.SetStolenBook(stolenRecipes);

        // 第 20 周：招牌菜 / 时令菜走同一套动态层的第二本，与副本菜分开存、一起查
        RecipeCatalog.SetDynamicBook(dynamicRecipes);
    }

    /// <summary>研发招牌菜：扣银两与食材，成功注册一道比副本菜更强的自家菜。失败不改任何状态。</summary>
    public bool TryResearchSignature(out string message)
    {
        message = string.Empty;
        if (dynamicRecipes.Contains(InnSignatureRecipes.SignatureId))
        {
            message = "秘制花雕鸡已经研发过了";
            return false;
        }
        if (config == null)
        {
            message = "配置缺失，无法研发";
            return false;
        }

        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet == null || wallet.Silver < config.signatureResearchSilver)
        {
            message = $"研发要 {config.signatureResearchSilver} 两，银子不够";
            return false;
        }
        // 研发费走和做菜同一条扣料路径：造一张「只扣料、不上架」的临时配方，
        // 免得库存里再开一个「按类型扣 N 份」的平行真源。
        Recipe researchCost = new Recipe(
            "research_cost", "研发备料", 0, 0f, GuestFaction.None,
            new[] { IngredientType.Wine, IngredientType.Meat },
            new[] { config.signatureResearchWine, config.signatureResearchMeat });
        if (!inventory.CanCook(researchCost))
        {
            message = $"研发要酒×{config.signatureResearchWine}、肉×{config.signatureResearchMeat}，料不够";
            return false;
        }

        Recipe recipe = InnSignatureRecipes.Signature();
        if (recipe == null || !dynamicRecipes.Add(recipe))
        {
            message = "这道菜已经会做了";
            return false;
        }

        wallet.TrySpend(config.signatureResearchSilver);
        inventory.TryConsume(researchCost);
        dayExpense += config.signatureResearchSilver;
        message = $"研出「{recipe.name}」：售价 {recipe.price} 两，比抄来的菜体面";
        ShowToast(message, 5f);
        return true;
    }

    /// <summary>面板列出所有能上架的菜：静态 10 道 + 副本菜 + 研发/时令菜。</summary>
    public IReadOnlyList<string> KnownRecipeIds()
    {
        List<string> ids = new List<string>();
        for (int i = 0; i < RecipeCatalog.Count; i++)
        {
            Recipe recipe = RecipeCatalog.At(i);
            if (recipe != null)
            {
                ids.Add(recipe.id);
            }
        }
        if (stolenRecipes.Ids != null)
        {
            foreach (string id in stolenRecipes.Ids)
            {
                ids.Add(id);
            }
        }
        foreach (string id in dynamicRecipes.Ids)
        {
            ids.Add(id);
        }
        return ids;
    }

    public int SignatureResearchSilver => config != null ? config.signatureResearchSilver : 60;

    public bool HasResearchedSignature => dynamicRecipes.Contains(InnSignatureRecipes.SignatureId);

    /// <summary>当前菜品排行与客流加成（面板/日结都读这里，不自己算）。</summary>
    public string DescribeDishRanking()
    {
        int bonus = InnDishRanking.FlowBonus(menu.ServedIds, recipeMastery);
        string detail = InnDishRanking.Describe(bonus);
        return string.IsNullOrEmpty(detail) ? "菜品排行平平，没招来额外的客" : detail;
    }

    /// <summary>按配置建对街对手（阶段一只争白日客流）。</summary>
    private static InnRivals CreateRivals(InnConfig source)
    {
        if (source == null)
        {
            return InnRivals.CreateDefault();
        }

        return new InnRivals(
            new InnRival(
                source.rivalName, source.rivalReputation, source.rivalDailyGrowth,
                source.rivalStealBase, source.rivalStealPerPoint,
                source.rivalGrudge, source.rivalCounterChance),
            new InnRival(
                source.rival2Name, source.rival2Reputation, source.rival2DailyGrowth,
                source.rival2StealBase, source.rival2StealPerPoint,
                source.rival2Grudge, source.rival2CounterChance),
            new InnRival(
                source.rival3Name, source.rival3Reputation, source.rival3DailyGrowth,
                source.rival3StealBase, source.rival3StealPerPoint,
                source.rival3Grudge, source.rival3CounterChance));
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
            gridSystem = InnZoneManager.ResolveHallGrid();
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

        // Phase 2：开局布置 —— 有布局存档就恢复，没有存档就在大堂摆开局家具（1 桌 4 凳 1 柜台）+ 后院土灶。
        // 必须在 BeginPrep / OpenDay / GetSnapshot 之前完成，否则首日的餐位、房间与后厨设备判定会按空店算。
        if (furniturePlacer != null)
        {
            // Phase 5：布置一变（买了大灶/蒸笼、拆了灶、撤销重做）就刷新菜单里的设备门槛
            furniturePlacer.OnFurniturePlaced -= HandleFurnitureChanged;
            furniturePlacer.OnFurniturePlaced += HandleFurnitureChanged;
            furniturePlacer.EnsureInitialLayout();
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
            // Phase 3：准备 → 等玩家点「开门营业」→ 营业 → 等自然打烊或主动打烊 → 日结 / 夜间
            BeginPrep();
            yield return WaitForOpen(sid);
            if (sid != sessionId)
            {
                yield break;
            }

            OpenDay();
            yield return WaitForDayEnd(sid);
            if (sid != sessionId)
            {
                yield break;
            }

            yield return EndDay(sid);
        }
    }

    /// <summary>准备阶段挂起：时间不走，等玩家点「开门营业」（或 F3 同一入口）把 phase 翻到 Open。</summary>
    private IEnumerator WaitForOpen(int sid)
    {
        while (sid == sessionId && phase != InnDayPhase.Open)
        {
            yield return null;
        }
    }

    /// <summary>
    /// HUD 大按钮 / F3 的同一入口：准备态开门，营业态弹确认打烊；日结与夜间不响应。
    /// </summary>
    public void ToggleBusiness()
    {
        // 有弹窗盖在 HUD 上面时不处理：确认框挂在 HUD 层，开了也会被弹窗压住
        UIManager ui = UIManager.Instance;
        if (ui != null && ui.HasOpenPopup())
        {
            ShowToast(InnDayFlow.CanCloseEarly(phase)
                ? "先把当前面板关掉再打烊（Esc）"
                : "先把当前面板关掉再开门（Esc）", 2f);
            return;
        }

        if (InnDayFlow.CanOpen(phase))
        {
            OpenDay();
        }
        else if (InnDayFlow.CanCloseEarly(phase))
        {
            RequestCloseEarly();
        }
    }

    /// <summary>营业中主动打烊前的确认文案：还有几位客人在店 / 厨房压着几单。</summary>
    public string DescribeEarlyClose()
    {
        return InnDayFlow.CloseConfirmText(ActiveGuestCount, kitchen.PendingCount);
    }

    /// <summary>
    /// 营业中主动打烊（HUD 按钮 / F3）：先弹确认，确认后走 <see cref="CloseDayEarly"/>。
    /// 没有 UI（自检 / 批处理）时直接打烊，不卡死。返回是否真的发出了打烊动作。
    /// </summary>
    public bool RequestCloseEarly()
    {
        if (!InnDayFlow.CanCloseEarly(phase))
        {
            return false;
        }

        string message = DescribeEarlyClose();
        if (UIManager.Instance == null)
        {
            CloseDayEarly();
            return true;
        }

        if (!InnBusinessBar.ShowCloseConfirm(message, CloseDayEarly))
        {
            CloseDayEarly();   // 没有 HUD 条（极端情况）时不把玩家卡在营业态
        }

        return true;
    }

    /// <summary>
    /// 立刻收口：停止放客、在店客人无惩罚离场（不额外扣声誉，少赚就是代价），
    /// 厨房剩余订单交给 <see cref="FlushKitchenBeforeReport"/> 按清算规则处理（不等自然压完）。
    /// </summary>
    public void CloseDayEarly()
    {
        if (!InnDayFlow.CanCloseEarly(phase))
        {
            return;
        }

        closeRequested = true;
        spawnedToday = targetGuestsToday;
        for (int i = activeGuests.Count - 1; i >= 0; i--)
        {
            if (activeGuests[i] != null)
            {
                activeGuests[i].ForceDismiss();
            }
        }

        Debug.Log($"[InnDirector] 第 {day} 日营业中主动打烊：在店 {ActiveGuestCount} 位按规则离场，厨房 {kitchen.PendingCount} 单交打烊清算");
    }

    // ── 第 15 周：雇工成本 ─────────────────────────────
    //
    // 三件事只有在这里才有一个口径：谁在岗、雇一个人多少钱、付不出工钱砍谁。
    // 有场景组件的三个岗位（InnWaiter / InnCook / InnSteward）不自己判钱、不自己改 onDuty。

    /// <summary>
    /// 现在雇这个人要一次扣多少：「雇金 + 当天工钱」（当天已付过工钱就只剩雇金）。
    /// 面板按钮上写的就是这个数 —— 如果只写雇金，玩家按下去会发现少了几两。
    /// </summary>
    public int HireQuote(InnStaffRole role)
    {
        InnPayrollRates rates = PayrollRates;
        int hire = InnPayroll.HireCostOf(role, rates);
        bool wageDue = !wagePaidToday[(int)role];
        return hire + (wageDue ? InnPayroll.WageOf(role, rates) : 0);
    }

    /// <summary>
    /// 雇一个岗位（H / C / P 键与伙计面板的普通雇人按钮）。
    /// 失败提示由这里 toast —— 候选人那条路自己 toast，别弹两遍。
    /// </summary>
    public bool TryHire(InnStaffRole role)
    {
        bool ok = TryHireInternal(role, 0, null, out string message);
        if (!ok && !string.IsNullOrEmpty(message))
        {
            UIToast.ShowWarning(message);
        }

        return ok;
    }

    /// <summary>
    /// 雇人的**唯一扣钱处**。extraHire 是候选人自带手艺折进雇金的溢价；
    /// 工钱部分一律从 HireQuote 反推，不另写一份「报价 vs 实扣」的算法。
    /// </summary>
    private bool TryHireInternal(InnStaffRole role, int extraHire, string label, out string message)
    {
        message = null;
        if (IsStaffOnDuty(role))
        {
            return true;   // 已经在岗，不重复扣钱
        }

        InnPayrollRates rates = PayrollRates;
        int hire = InnPayroll.HireCostOf(role, rates) + extraHire;
        int total = HireQuote(role) + extraHire;
        int wage = total - hire;
        bool wageDue = !wagePaidToday[(int)role];

        PlayerWallet wallet = PlayerWallet.Instance;
        int silver = wallet != null ? wallet.Silver : 0;
        string who = string.IsNullOrEmpty(label) ? InnPayroll.RoleName(role) : label;
        if (wallet == null || silver < total)
        {
            message = $"雇不起{who}：雇金 {hire} 两"
                + (wageDue && wage > 0 ? $" + 今日工钱 {wage} 两" : string.Empty)
                + $"（共 {total} 两），手上只有 {silver} 两";
            return false;
        }

        if (!wallet.TrySpend(total))
        {
            message = "银两不够";
            return false;
        }

        if (wageDue)
        {
            wagePaidToday[(int)role] = true;
            wagePaidTodayTotal += wage;
        }

        hireCostToday += hire;
        dayExpense += total;
        SetStaffOnDuty(role, true);
        Debug.Log($"[InnDirector] 第 {day} 日雇{who}：雇金 {hire} + 工钱 {wage}");
        return true;
    }

    /// <summary>面板上那位候选人的实际扣款额：HireQuote（含当天工钱）+ 手艺溢价。</summary>
    public int CandidateHireQuote(int index)
    {
        if (index < 0 || index >= candidatesToday.Count)
        {
            return 0;
        }

        return HireQuote(candidatesToday[index].role) + candidatesToday[index].hirePremium;
    }

    /// <summary>
    /// 这一位现在能不能请。面板只读这里的结论（按钮灰不灰 + 为什么），
    /// 不自己再判一遍钱够不够、人在不在。
    /// </summary>
    public bool CanHireCandidate(int index, out string reason)
    {
        reason = null;
        if (index < 0 || index >= candidatesToday.Count)
        {
            reason = "这位已经走了";
            return false;
        }

        InnCandidate c = candidatesToday[index];
        if (c.taken)
        {
            reason = "今天已经请走了";
            return false;
        }

        if (IsStaffOnDuty(c.role))
        {
            reason = $"{InnPayroll.RoleName(c.role)}已经有人，先解雇";
            return false;
        }

        // 白身候选人永远可雇；只有「带手艺却买不到提升」才拦下，
        // 免得玩家为一条店里已经有的手艺多付一笔溢价
        if (c.skillLevel > 0 && InnCandidates.UpgradeGain(c, skills.LevelOf(c.role)) <= 0)
        {
            reason = "手艺已到顶";
            return false;
        }

        int quote = CandidateHireQuote(index);
        int silver = PlayerWallet.Instance != null ? PlayerWallet.Instance.Silver : 0;
        if (silver < quote)
        {
            reason = $"差 {quote - silver} 两";
            return false;
        }

        return true;
    }

    /// <summary>
    /// 请走一位候选人。**手艺买断进店**：自带的等级写进岗位词条簿，
    /// 和「请师傅」买的是同一种资产 —— 解雇他手艺仍在，存档仍是 v7。
    /// </summary>
    public bool TryHireCandidate(int index, out string message)
    {
        if (!CanHireCandidate(index, out message))
        {
            return false;
        }

        InnCandidate c = candidatesToday[index];
        string label = $"{c.name}（{InnPayroll.RoleName(c.role)}）";
        if (!TryHireInternal(c.role, c.hirePremium, label, out message))
        {
            return false;
        }

        int before = skills.LevelOf(c.role);
        int gain = InnCandidates.UpgradeGain(c, before);
        if (gain > 0)
        {
            skills.SetLevel(c.role, before + gain);
        }

        c.taken = true;
        message = gain > 0
            ? $"{c.name}上工了，{InnStaffSkill.SkillName(InnStaffSkill.SkillOf(c.role))}带到" +
              $"{InnStaffSkill.LevelName(skills.LevelOf(c.role))}（手艺留在店里）"
            : $"{c.name}上工了";
        return true;
    }

    /// <summary>天亮换一批。纯函数生成，同参同果；不落盘、不进存档。</summary>
    private void RefreshCandidates()
    {
        candidatesToday.Clear();
        List<InnCandidate> batch = InnCandidates.Generate(
            day, innRank, reputation.Value, CandidateRules, SkillRates);
        for (int i = 0; i < batch.Count; i++)
        {
            candidatesToday.Add(batch[i]);
        }
    }

    /// <summary>解雇：只切状态，**不退雇金、不退当天工钱**。退了就能「雇—解雇—再雇」反复套利。</summary>
    public void Fire(InnStaffRole role)
    {
        if (!IsStaffOnDuty(role))
        {
            return;
        }

        SetStaffOnDuty(role, false);
        Debug.Log($"[InnDirector] 第 {day} 日解雇{InnPayroll.RoleName(role)}");
    }

    /// <summary>
    /// 雇/解雇的唯一开关。有场景组件的三个岗位不自己改 onDuty —— 免得出现「钱扣了人没在岗」
    /// 或「人在岗没扣钱」两套口径（和需求判定、分房判定同一条原则）。
    ///
    /// 说书人没有场景组件，状态就落在本类的 <c>storytellerOnDuty</c> 上；
    /// 所以这个方法从 static 改成了实例方法（其余三个岗位仍然转发给各自的组件）。
    /// </summary>
    private void SetStaffOnDuty(InnStaffRole role, bool value)
    {
        switch (role)
        {
            case InnStaffRole.Waiter:
                if (InnWaiter.Instance != null)
                {
                    InnWaiter.Instance.SetOnDuty(value);
                }

                break;

            case InnStaffRole.Cook:
                if (InnCook.Instance != null)
                {
                    InnCook.Instance.SetOnDuty(value);
                }

                break;

            case InnStaffRole.Steward:
                if (InnSteward.Instance != null)
                {
                    InnSteward.Instance.SetOnDuty(value);
                }

                break;

            case InnStaffRole.Storyteller:
                storytellerOnDuty = value;
                break;

            case InnStaffRole.Guard:
                guardOnDuty = value;
                break;
        }
    }

    /// <summary>
    /// 开工结工钱（第 15 周）。**预付**而不是打烊再扣，两个理由：
    /// ① 开门就知道今天养人花多少，钱不够可以当场看明白谁走了，而不是干了一天再发现付不出；
    /// ② 门一开就没法「下午雇人、晚上解雇」白用半天 —— 当天工钱在雇的那一刻已经收过。
    ///
    /// 返回一句拼进开门 toast 的话（空串 = 都付得起）。
    /// </summary>
    private string PayDailyWages()
    {
        wagePaidTodayTotal = 0;
        for (int i = 0; i < wagePaidToday.Length; i++)
        {
            wagePaidToday[i] = false;
        }

        InnPayrollRates rates = PayrollRates;
        bool waiter = IsStaffOnDuty(InnStaffRole.Waiter);
        bool cook = IsStaffOnDuty(InnStaffRole.Cook);
        bool steward = IsStaffOnDuty(InnStaffRole.Steward);
        bool storyteller = IsStaffOnDuty(InnStaffRole.Storyteller);
        bool guard = IsStaffOnDuty(InnStaffRole.Guard);

        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet == null)
        {
            // 没有钱包就无从结算（编辑器自检 / 场景缺对象）。
            // 这时候**一个都别解雇** —— 「以为是 0 两」会把人全赶走，比不收钱严重得多。
            return string.Empty;
        }

        int silver = wallet.Silver;

        string left = string.Empty;
        List<InnStaffRole> cuts = InnPayroll.WhoToCut(waiter, cook, steward, silver, rates, storyteller, guard);
        for (int i = 0; i < cuts.Count; i++)
        {
            InnStaffRole role = cuts[i];
            SetStaffOnDuty(role, false);
            switch (role)
            {
                case InnStaffRole.Waiter: waiter = false; break;
                case InnStaffRole.Cook: cook = false; break;
                case InnStaffRole.Steward: steward = false; break;
                case InnStaffRole.Storyteller: storyteller = false; break;
                case InnStaffRole.Guard: guard = false; break;
            }

            left += $"（工钱付不出，{InnPayroll.RoleName(role)}走了）";
            Debug.Log($"[InnDirector] 第 {day} 日工钱不够，{InnPayroll.RoleName(role)}离店");
        }

        int owed = InnPayroll.TotalWage(waiter, cook, steward, rates, storyteller, guard);
        if (owed <= 0)
        {
            return left;
        }

        if (wallet.TrySpend(owed))
        {
            wagePaidTodayTotal = owed;
            dayExpense += owed;
            if (waiter)
            {
                wagePaidToday[(int)InnStaffRole.Waiter] = true;
            }

            if (cook)
            {
                wagePaidToday[(int)InnStaffRole.Cook] = true;
            }

            if (steward)
            {
                wagePaidToday[(int)InnStaffRole.Steward] = true;
            }

            if (storyteller)
            {
                wagePaidToday[(int)InnStaffRole.Storyteller] = true;
            }

            if (guard)
            {
                wagePaidToday[(int)InnStaffRole.Guard] = true;
            }
        }

        return left;
    }

    /// <summary>
    /// 准备阶段（Phase 3）：把一天里「不依赖玩家点开门」的部分先做完 ——
    /// 计数器归位、刷新应聘候选、换时令菜、同步今日食材单价与库存容量。
    /// **不放客、不扣工钱、不备料、不抽事件、不摇客流**：那些都挪到 <see cref="OpenDay"/>。
    /// </summary>
    private void BeginPrep()
    {
        phase = InnDayPhase.Prep;
        dayRunning = false;
        closeRequested = false;
        InnAudio.SetZone(InnBgmZone.Hall);   // 兜底：异常退出夜间也不能把夜曲带到白天
        // v1.1：满意度是「当日的服务口碑」，每天开盘回基准 —— 否则它会变成第二条单调冲顶的声誉
        satisfaction = initialSatisfaction;
        satisfactionRepToday = 0;
        dayIncome = 0;
        dayExpense = 0;
        skillCostToday = 0;
        spawnedToday = 0;
        servedToday = 0;
        storytellerScholarsToday = 0;
        storytellerScholarsSpawned = 0;
        storytellerRepToday = 0f;
        guardCurbedToday = 0;
        guardSavedRepToday = 0f;
        mealIncomeToday = 0;
        mealsServedToday = 0;
        waiterServedToday = 0;
        lostToday = 0;
        lostByReason.Clear();
        roomLedger.ResetUsage();   // 新的一天：所有客房空出来（一间房每天只接一位客人）
        favor.BeginDay();          // 新的一天：各势力的接待额度（+3）重新算

        // 第 15 周第 5 步：天亮换一批应聘的。用「天 + 等级 + 声望」当种子，
        // 同一天反复开面板看到的是同一批人（不落盘，重开自动回第一批）。
        RefreshCandidates();

        // 第 20 周：换季菜每天更新（昨天的那道从动态层摘掉，菜单里的旧项由 EnsureValid 清），
        // 菜品排行给当日客流一个可归因的小加成 —— 排行只由「在售菜 + 火候」算，不掷骰。
        if (!string.IsNullOrEmpty(currentSeasonalId) && currentSeasonalId != InnSignatureRecipes.SeasonalForDay(day).id)
        {
            dynamicRecipes.Remove(currentSeasonalId);
        }

        Recipe seasonal = InnSignatureRecipes.SeasonalForDay(day);
        dynamicRecipes.Add(seasonal);
        currentSeasonalId = seasonal.id;
        menu.EnsureValid();
        dishFlowBonus = InnDishRanking.FlowBonus(menu.ServedIds, recipeMastery);

        // 今日食材单价（涨价日 2 倍）：准备阶段的备料预估与开门后的自动进货必须同一个价
        inventory.PriceMultiplier = InnForecast.IngredientMultiplier(day);
        SyncInventoryCapacity();
    }

    /// <summary>扩建带来的客流加成（与等级加成并列相加、不乘倍率）。</summary>
    private int ExpandGuestBonus()
    {
        InnExpansion expansion = InnExpansion.Instance;
        if (expansion != null && config != null && config.expandGuestBonus > 0)
        {
            return Mathf.Max(0, expansion.ExpandCount) * config.expandGuestBonus;
        }

        return 0;
    }

    /// <summary>说书人今日能招来的增量文人（正派被打成敌对时招不来）。</summary>
    private int StorytellerRecruitToday()
    {
        return StorytellerPerforming && !favor.IsHostile(GuestFaction.Orthodox)
            ? InnStoryteller.ScholarGuests(true)
            : 0;
    }

    /// <summary>
    /// 开门营业（Phase 3）：只有玩家点了「开门营业」才走到这里。
    /// 顺序固定：付工钱 → 备料 → 摇客流 + 对街分流 → 晨报情报 → 说书人增量 → 进入营业态 → 抽今日事件。
    /// 事件面板没答完之前 <see cref="WaitForDayEnd"/> 不放客进门。
    /// </summary>
    public bool OpenDay()
    {
        if (!InnDayFlow.CanOpen(phase))
        {
            return false;
        }

        phase = InnDayPhase.Open;
        dayStartedAt = Time.time;

        // ── 第 15 周：先付人，再备料 ──
        // 顺序有意：人是今天能不能开门的前提，菜钱排在后面。
        // 反过来的话，自动采买把银两花光，工钱就永远付不出、伙计天天走。
        string wageHint = PayDailyWages();

        // ── 第 11 周：开门前先备料 ──
        // 库存上限跟着橱柜走（每件 +8），所以先按当前布置同步一次容量，再进货
        string kitchenHint = PrepareKitchenForNewDay();

        // 客流随扩建次数上涨：扩建只给格子时对玩家是纯支出（实测 3 天内是负收益），
        // 加上客流加成后「扩地 = 更多客人 = 更高收入」，才构成可权衡的投入。
        int expandBonus = ExpandGuestBonus();

        // 第 13 周：客栈等级也给客流（升级的第一层回报）。
        // 刻意和扩建加成并列相加、不乘倍率 —— 乘起来会让「先升级再扩建」变成唯一正解。
        int rankBonus = Rank.guestBonus;

        // 准备阶段玩家可能改过菜单：排行加成按此刻在售菜重算（与准备行预估同一口径）
        dishFlowBonus = InnDishRanking.FlowBonus(menu.ServedIds, recipeMastery);

        int guestMin = config.guestsPerDayMin + expandBonus + rankBonus + dishFlowBonus;
        int guestMax = config.guestsPerDayMax + expandBonus + rankBonus + dishFlowBonus;
        townFlowToday = Mathf.Max(1, Random.Range(guestMin, guestMax + 1) + InnForecast.GuestDelta(day));

        // 本镇客流先按声誉分账：对街分走的部分不进生成队列（不是"来了再走"，而是根本没来）。
        // TakeGuests 内部按小数池累积，声誉差 1 点也能在几天内体现出来。
        stolenToday = rivals != null
            ? rivals.TakeGuests(townFlowToday, reputation.Value)
            : 0;
        targetGuestsToday = Mathf.Max(1, townFlowToday - stolenToday);

        // 第 21 周：天亮推情报。放在分客之后 —— 包打听的晨报要报「今晨被抢了几位」，
        // 提前一行就是昨天数，玩家会对不上账。
        PushMorningIntel();

        // ── 第 15 周：说书人开讲 ──
        // 他招来的是**增量客流**（镇上本来不来的人，听说了才来），所以接在声誉分账之后加，
        // 不去动 townFlowToday / stolenToday 这两个数 —— 那两个是「本镇有多少人、对街抢走多少」的口径。
        // 但正派被打成敌对（≤ −35）时招不来：说书人再会说，也没人敢进一家的门。
        int scholars = StorytellerRecruitToday();
        if (scholars > 0)
        {
            storytellerScholarsToday = scholars;
            targetGuestsToday += storytellerScholarsToday;
        }

        nextSpawnTime = Time.time + Mathf.Max(0.5f, firstGuestDelay);
        kitchenEmptySince = -1f;
        dayRunning = true;

        PlayerWallet wallet = PlayerWallet.Instance;
        lastSilver = wallet != null ? wallet.Silver : 0;

        string expandHint = expandBonus > 0 ? $"（扩建 +{expandBonus}）" : string.Empty;
        string rankHint = rankBonus > 0 ? $"（{Rank.name} +{rankBonus}）" : string.Empty;
        string rivalHint = rivals != null
            ? $"，对街 {rivals.DescribeAll(townFlowToday, reputation.Value)}"
            : string.Empty;
        string forecastHint = string.IsNullOrEmpty(InnForecast.ResolveText(day))
            ? string.Empty
            : $" · {InnForecast.ResolveText(day)}";
        // 第 1 天顺手把几个最该按的键写进提示：换摆法（B）、看委托（L）、配菜单（J）、账房（Y）
        string tips = day == 1 ? " · B 买家具 · L 看委托 · J 配菜单 · Y 账房" : string.Empty;
        // 没床不拦开门，但要告诉玩家今天只做得了吃饭生意（准备阶段不强制布置）
        string bedHint = BedsTotal <= 0
            ? " · 还没摆床：今天客人只能吃饭不能住店（按 2 切二楼摆床）"
            : string.Empty;
        ShowToast(
            $"第 {day} 日 · 本镇来客 {townFlowToday} 位{expandHint}{rankHint}{rivalHint}{forecastHint}；你要接 {targetGuestsToday} 位{tips}{bedHint}{kitchenHint}{wageHint}",
            7f);
        Debug.Log(
            $"[InnDirector] 第 {day} 日开门：本镇客流 {townFlowToday}{expandHint}{rankHint}，" +
            $"对街分走 {stolenToday}（玩家声誉 {reputation.Rounded}，{rivals.DescribeAll(townFlowToday, reputation.Value)}），" +
            $"实际到店 {targetGuestsToday}，等级 {InnRank.Label(innRank)}，欠款 {bank.Principal}，工钱 {wagePaidTodayTotal}");

        // 开门事件：先抽势力事件（50%/天），没抽到再抽经营事件（45%/天）。
        // 同一天只弹一类 —— 两类都弹会把「开门出事」变成每天两次打断，
        // 玩家点完第二个弹窗时已经忘了第一个选了什么。
        // 放在开门提示之后：先让玩家看到「今天来几位」，再被敲门。
        if (!TryRaiseFactionEvent())
        {
            TryRaiseInnEvent();
        }

        return true;
    }

    /// <summary>
    /// 抽今天出事没有，出哪一件，弹出对应面板。
    /// **同一条事件至少隔 CooldownDays 天**（见 FactionEventBook 类注释），不是一局一次 ——
    /// 一局一次会让四股势力最多各被压 −30 上下，「冷淡 / 敌对」两档永远走不到。
    /// 面板打不开就当日跳过（**不标记已演**，明天还有机会），不让一个 UI 故障吃掉一条事件。
    /// </summary>
    private bool TryRaiseFactionEvent()
    {
        // 第 15 周：说书人开讲 → 江湖传闻传得更快（0.5 → 0.65）。
        // 概率算在 InnStoryteller.RumorChance 里，这里只把「开讲中」递进去；
        // 阈值走 Pick 的参数而不是改 FactionEventBook.TriggerChance 常量，
        // 免得自检里那两条「0.49 出 / 0.5 不出」的边界跟着漂。
        float chance = InnStoryteller.RumorChance(FactionEventBook.TriggerChance, StorytellerPerforming);
        FactionEvent raised = factionEvents.Pick(Random.value, Random.value, day, chance);
        if (raised == null || UIManager.Instance == null)
        {
            return false;
        }

        if (UIManager.ShowPanel<FactionEventPanel>(raised) == null)
        {
            Debug.LogWarning($"[InnDirector] 事件「{raised.title}」的面板打不开，今日跳过");
            return false;
        }

        factionEvents.MarkSeen(raised.id, day);
        pendingFactionEvent = raised;
        factionEventPending = true;
        Debug.Log($"[InnDirector] 第 {day} 日势力事件：{raised.title}（{raised.speaker}上门）");
        return true;
    }

    /// <summary>
    /// 经营事件（第 17 周）。面板和势力事件共用同一个 <see cref="FactionEventPanel"/>：
    /// 数据层是两张表，展示层没必要做两套一模一样的选项按钮。
    /// 面板打不开就当日跳过（不记冷却），不让一个 UI 故障吃掉一条事件。
    /// </summary>
    private void TryRaiseInnEvent()
    {
        InnEvent raised = innEvents.Pick(Random.value, Random.value, day, DifficultyTier);
        if (raised == null || raised.view == null || UIManager.Instance == null)
        {
            return;
        }

        if (UIManager.ShowPanel<FactionEventPanel>(raised.view) == null)
        {
            Debug.LogWarning($"[InnDirector] 经营事件「{raised.view.title}」的面板打不开，今日跳过");
            return;
        }

        innEvents.MarkSeen(raised.id, day);
        pendingInnEvent = raised;
        innEventPending = true;
        Debug.Log($"[InnDirector] 第 {day} 日经营事件：{raised.view.title}（{raised.view.speaker}上门）");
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
        kitchenBusyToday = 0;
        kitchenFlushedToday = 0;
        kitchenLateLostToday = 0;
        kitchenLateRefundToday = 0;
        roomTagMatchedToday = 0;
        roomTagMissedToday = 0;
        roomTagPremiumToday = 0;
        loanInterestToday = 0;
        loanRolledToday = 0;
        tasteMatchesToday = 0;
        tasteTipToday = 0;
        tasteGainToday = 0f;

        IReadOnlyList<PlacedFurnitureInfo> placed = GetSnapshot();
        SyncInventoryCapacity(placed);
        // 第 16 周：今日食材单价（涨价日 1.5 倍）。必须在问价之前同步 ——
        // 否则「今日涨价」只写在风闻里、扣款还是原价，预告就成了假消息
        inventory.PriceMultiplier = InnForecast.IngredientMultiplier(day);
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

        // 第 15 周：厨房同时能排几单。跟着配置走，至少 1（设成 0 会让厨房永远接不了单）
        kitchen.Capacity = config != null ? Mathf.Max(1, config.kitchenQueueLimit) : 3;
    }

    // ── Phase 5：后院设备与院子夜防 ─────────────────────────

    /// <summary>
    /// 后院现有后厨工位掩码：只认摆在后院的家具（大堂/二楼的灶不算，分区限制也禁摆）。
    /// 蒸笼/烤炉没有 Kitchen 标签，不参与「有没有灶」与出菜提速，只在这里给菜谱开门。
    /// </summary>
    private int YardStationMask()
    {
        int mask = 0;
        if (furniturePlacer == null)
        {
            return mask;
        }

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

            if (item.zone != (int)InnZoneId.Courtyard)
            {
                continue;
            }

            mask |= KitchenStationRules.MaskOf(item.furnitureData.kitchenStation);
        }

        return mask;
    }

    /// <summary>院子夜防加成（0–1）：灯笼/狗窝等只认后院的家具，按百分点累加（封顶在 InnNightActionRules.RaidChance）。</summary>
    private float YardGuardBonus()
    {
        int points = 0;
        if (furniturePlacer != null)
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
                if (item == null || item.furnitureData == null || item.zone != (int)InnZoneId.Courtyard)
                {
                    continue;
                }

                points += Mathf.Max(0, item.furnitureData.nightGuardBonus);
            }
        }

        return points / 100f;
    }

    /// <summary>某家对手今夜摸店的最终概率：对手反击率 − 院子夜防；唯一判定口 InnNightActionRules.RaidChance。</summary>
    private float RaidChanceFor(InnRival rival)
    {
        return rival == null ? 0f : InnNightActionRules.RaidChance(rival.EffectiveCounterChance, YardGuardBonus());
    }

    /// <summary>布置一变（加/拆/移动/撤销家具）：做不了的菜立刻从菜单摘掉并补足下限（Phase 5）。</summary>
    private void HandleFurnitureChanged()
    {
        if (menu != null)
        {
            menu.EnsureValid();
        }

        SyncInventoryCapacity();
    }

    /// <summary>
    /// 出菜速度：一个厨子 1.6 倍，每多一口灶 +0.15，**再加刀法加成**（第 15 周）；
    /// 没厨子返回 0（厨房不会自己转，只能玩家按 K 手动做）。
    /// 上限从 3 提到 4：刀法是花银子买来的，不该被「满灶台」的天花板吃掉。
    /// Phase 5 的蒸笼/烤炉不挂 Kitchen 标签，所以不计入「每多一口灶」。
    /// </summary>
    private float KitchenSpeed(IReadOnlyList<PlacedFurnitureInfo> placed)
    {
        if (!InnCook.HasCook)
        {
            return 0f;
        }

        int stoves = NeedMatcher.CountTag(placed, FurnitureTag.Kitchen);
        float speed = 1.6f + Mathf.Max(0, stoves - 1) * 0.15f + SkillKitchenBonus;
        return Mathf.Min(speed, 4f);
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
            float mastery = recipeMastery.CookSpeedFactor(kitchen.FrontRecipeId);
            kitchen.Tick(mastery > 0f ? Time.deltaTime / mastery : Time.deltaTime);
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

        int payout = order.Payout;
        dayIncome += Mathf.Max(0, payout);
        mealIncomeToday += Mathf.Max(0, payout);
        mealsServedToday++;
        dishesSoldToday++;
        recipeMastery.AddCook(order.recipeId);   // 第 20 周：每道菜的火候按出锅次数涨

        // v1.1 方向七：合口味的菜端上桌才兑现 —— 赏钱已经在 payout 里，满意度在这里加。
        // 打烊没赶上的单走 AbandonKitchenOrder，不会进到这里，所以「没端上桌就没有」
        if (order.tasteMatch)
        {
            float gain = config != null ? Mathf.Max(0f, config.tasteMatchGain) : 0f;
            float before = satisfaction;
            satisfaction = Mathf.Clamp(satisfaction + gain, 0f, 100f);
            tasteMatchesToday++;
            tasteTipToday += Mathf.Max(0, order.tasteTip);
            tasteGainToday += satisfaction - before;
        }

        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet != null && payout > 0)
        {
            wallet.Add(payout);
        }

        ShowToast($"{order.guestName} 的{order.recipeName}上桌 +{payout} 两{(order.tasteMatch ? "（合口味）" : string.Empty)}", 3f);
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
    /// 打烊清算：厨房里还剩的单，按「做了几成」决定收不收钱（第 15 周末改）。
    /// <para>
    /// 以前这里把剩余单统统标成已出锅、全额入账，等于「打烊压着的菜白送钱」——
    /// 厨子快慢、刀法几级在账面上只差个数字。现在：
    /// 做到 <see cref="kitchenLateDoneRatio"/> 以上的算**赶上**（客人肯等，菜钱照收、计一道菜）；
    /// 不到的就是**没赶上**（客人上路了，这顿白做：菜钱不收、料已扣、满意度扣一笔）。
    /// </para>
    /// 为了让「没赶上」不是纯数字，这里同时把没收到的钱记进日结，玩家才知道厨房值多少钱。
    /// </summary>
    private void FlushKitchenBeforeReport()
    {
        // 已经出锅的照常入账：这些菜真的端上桌了
        KitchenOrder ready;
        while ((ready = kitchen.TakeReady()) != null)
        {
            SettleKitchenOrder(ready);
        }

        List<KitchenOrder> rest = kitchen.TakeRemaining();
        kitchenFlushedToday = rest.Count;

        float doneRatio = config != null ? Mathf.Clamp01(config.kitchenLateDoneRatio) : 0.6f;
        for (int i = 0; i < rest.Count; i++)
        {
            KitchenOrder order = rest[i];
            if (InnKitchenClose.Caught(order, doneRatio))
            {
                // 差一口气但赶上了：菜端上桌，钱照收
                order.ready = true;
                order.remaining = 0f;
                SettleKitchenOrder(order);
            }
            else
            {
                AbandonKitchenOrder(order);
            }
        }

        if (kitchenFlushedToday > 0)
        {
            Debug.Log(
                $"[InnDirector] 打烊时厨房还有 {kitchenFlushedToday} 单：赶上 {kitchenFlushedToday - kitchenLateLostToday} 单，" +
                $"没赶上 {kitchenLateLostToday} 单（少收 {kitchenLateRefundToday} 两）");
        }
    }

    /// <summary>
    /// 打烊没赶上的单：客人已经上路，这顿饭白做。
    /// 菜钱不收（本来也没入账，这里只是别把它算成售出）、料已经扣掉了、满意度扣一笔。
    /// </summary>
    private void AbandonKitchenOrder(KitchenOrder order)
    {
        if (order == null)
        {
            return;
        }

        kitchenLateLostToday++;
        kitchenLateRefundToday += Mathf.Max(0, order.Payout);
        satisfaction = Mathf.Clamp(
            satisfaction - Mathf.Max(0f, config != null ? config.kitchenLatePenalty : 4f), 0f, 100f);
    }

    private IEnumerator WaitForDayEnd(int sid)
    {
        while (sid == sessionId)
        {
            // 正等玩家回话时不放客人进来：弹窗只是挡住输入，时间照常在走，
            // 这时候放人进来玩家根本来不及接待，等于事件额外罚了一笔流失。
            // Phase 3：准备阶段不进这里；营业态一旦确认主动打烊（closeRequested）也不再放新客。
            if (InnDayFlow.CanSpawnGuests(phase) && !closeRequested && !factionEventPending
                && spawnedToday < targetGuestsToday && Time.time >= nextSpawnTime)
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
                // Phase 3：主动打烊（closeRequested）不陪厨房等——剩余订单直接交给 EndDay 的清算规则。
                if (kitchen.IsEmpty || closeRequested)
                {
                    yield break;
                }

                if (kitchenEmptySince < 0f)
                {
                    kitchenEmptySince = Time.time;
                }

                float limit = config != null
                    ? Mathf.Max(0f, InnCook.HasCook ? config.kitchenClosingWaitWithCook : config.kitchenClosingWaitNoCook)
                    : (InnCook.HasCook ? 20f : 6f);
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
        phase = InnDayPhase.Settle;
        dayRunning = false;

        // 打烊前把厨房清空：剩下的单强制出菜并入账，否则日结会少一截餐饮收入
        FlushKitchenBeforeReport();

        // 钱庄日息（第 13 周）：打烊时结息。付得出就扣钱进当日支出，
        // 付不出就滚进本金（复利）—— 后者必须写进日结，否则玩家会发现欠款莫名变多。
        AccrueLoanInterest();

        // v1.1：满意度是当日服务口碑。打烊把当天的高/低口碑折成声誉 ——
        // 「口碑好」加、「口碑差」扣、中间段不动。必须排在委托结算之前，
        // 否则委托看到的声誉还是口碑结算前的旧值。口径只在 InnSatisfactionRules 一处。
        if (config != null)
        {
            int repDelta = InnSatisfactionRules.ReputationDelta(
                satisfaction, config.satisfactionHighLine, config.satisfactionLowLine,
                config.satisfactionHighRepBonus, config.satisfactionLowRepPenalty);
            if (repDelta != 0)
            {
                reputation.Add(repDelta);
                satisfactionRepToday = repDelta;
            }
        }

        // 单日净利的最好成绩记在这里：成就「日进斗金」与主线「日进百两」都要它，
        // 而 dayIncome/dayExpense 会在次日开盘时清零，所以必须先落一份。
        int netToday = dayIncome - dayExpense;
        if (netToday > maxDayProfit)
        {
            maxDayProfit = netToday;
        }

        // 先让委托板按今天的成绩结算（可能完成「日盈利/声誉」类委托并发奖），
        // 再落报告 —— 否则报告里的委托数会永远比面板慢一天。
        InnQuestBoard board = InnQuestBoard.Instance;
        if (board != null)
        {
            board.ProcessDaySettled(netToday, reputation.Rounded);
        }

        InnDayReport report = BuildDayReport();
        Debug.Log(
            $"[InnDirector] 第 {day} 日结：到店 {report.guests}，入住 {report.served}，流失 {report.lost}，" +
            $"收入 {dayIncome}，支出 {dayExpense}，满意度 {satisfaction:F1}（口碑 {satisfactionRepToday:+0;-0;0}），" +
            $"声誉 {reputation.Rounded}，布局 {report.layoutSignature}");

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

        // 第 19 周：日结关掉 → 夜间行动 → 玩家睡觉后才进次日。
        // 顺序是硬口径（doc/v1.0-plan.md）：日结 → 夜间 → 次日事件。
        // 放在 rivals.AdvanceDay() 之前：夜里的声誉变化要按「今天」的对手声誉算，
        // 先涨再做夜活会让玩家看到的成功率和结算用的不是一个数。
        BeginNight();
        while (nightActive && sid == sessionId)
        {
            yield return null;
        }
        nightActive = false;

        if (sid != sessionId)
        {
            yield break;
        }

        // 对街也在过日子：夜间收工之后才涨，玩家看到的是「今天赢/输在谁的声誉上」
        if (rivals != null)
        {
            rivals.AdvanceDay();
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
        if (rivals == null || rivals.Count == 0)
        {
            return string.Empty;
        }

        StringBuilder sb = new StringBuilder();
        sb.Append($"对街 {rivals.Count} 家：玩家声誉 {reputation.Rounded}");
        if (satisfactionRepToday != 0)
        {
            sb.Append(satisfactionRepToday > 0
                ? $"（今日口碑好 +{satisfactionRepToday}）"
                : $"（今日口碑差 {satisfactionRepToday}）");
        }
        for (int i = 0; i < rivals.All.Count; i++)
        {
            InnRival r = rivals.All[i];
            string mood = r.MoodName == "守成" ? string.Empty : $"（{r.MoodName}）";
            sb.Append($"　{r.Name} {Mathf.RoundToInt(r.Reputation)}{mood}");
        }

        sb.Append(stolenToday > 0
            ? $"\n　今日共分走 {stolenToday}/{townFlowToday} 位（{rivals.DescribeAll(townFlowToday, reputation.Value)}）"
            : $"\n　今日一位没抢走（本镇 {townFlowToday} 位）");

        string forecastLine = InnForecast.ResolveText(day);
        if (!string.IsNullOrEmpty(forecastLine))
        {
            sb.Append($"\n　{forecastLine}");
        }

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
        // 第 20 周：招牌/时令/火候值不值，要在日结里能归因（客流 +N 从这里来）
        sb.Append($"\n菜品排行：{DescribeDishRanking()}（本镇客流 +{dishFlowBonus}）");
        if (dishesSoldToday > 0)
        {
            sb.Append($"\n今日餐饮 {mealIncomeToday} 两（端出 {dishesSoldToday} 道，餐位 {DiningSeatsNow}）");
        }
        else
        {
            sb.Append("\n今日没有客人吃到饭（需要灶台 + 桌椅 + 料，且点餐）");
        }

        if (tasteMatchesToday > 0)
        {
            sb.Append($"\n合口味 {tasteMatchesToday} 道（赏钱 +{tasteTipToday} 两，满意度 +{tasteGainToday:F0}）");
        }

        if (outOfStockToday > 0)
        {
            sb.Append($"\n缺料 {outOfStockToday} 位没吃上饭（按 J 换菜单或补货）");
        }

        if (kitchenBusyToday > 0)
        {
            // 单列一行、和「缺料」分开写：一种是没备够料，一种是来不及做，改法不一样
            sb.Append($"\n厨房忙不过来，{kitchenBusyToday} 位的菜没接（雇个刀法好的厨子，或多摆一口灶）");
        }

        if (kitchenFlushedToday > 0)
        {
            // 第 15 周末：打烊压单不再白给钱 —— 赶上的照收，没赶上的这顿白做。
            // 分两种写法，玩家才分得清「差一口气」和「根本来不及」
            int caught = kitchenFlushedToday - kitchenLateLostToday;
            if (caught > 0)
            {
                sb.Append($"\n打烊时厨房还压着 {kitchenFlushedToday} 单，赶上 {caught} 单（客人肯等，菜钱照收）");
            }
            else
            {
                sb.Append($"\n打烊时厨房还压着 {kitchenFlushedToday} 单");
            }

            if (kitchenLateLostToday > 0)
            {
                sb.Append(
                    $"\n　其中 {kitchenLateLostToday} 道没赶上，客人上路了：少收 {kitchenLateRefundToday} 两、料白扣" +
                    $"（满意度 −{kitchenLateLostToday * Mathf.Max(0f, config != null ? config.kitchenLatePenalty : 4f):F0}）");
            }
        }

        sb.Append($"\n食材支出 {ingredientCostToday} 两｜库存 {inventory.Describe()}");

        // 工钱（第 15 周）：开门时就预付了，这里只报到明细。
        // 明细按「今天真的付过谁」来写（wagePaidToday），不是按当前谁在岗 ——
        // 玩家午间解雇了伙计，钱照付，日结也得照写，否则对不上账。
        if (wagePaidTodayTotal > 0 || hireCostToday > 0)
        {
            string who = InnPayroll.DescribeWages(
                wagePaidToday[(int)InnStaffRole.Waiter],
                wagePaidToday[(int)InnStaffRole.Cook],
                wagePaidToday[(int)InnStaffRole.Steward],
                PayrollRates,
                wagePaidToday[(int)InnStaffRole.Storyteller],
                wagePaidToday[(int)InnStaffRole.Guard]);
            sb.Append($"\n工钱 {wagePaidTodayTotal} 两（{who}）");
            if (hireCostToday > 0)
            {
                sb.Append($"｜今日雇金 {hireCostToday} 两");
            }
        }
        else
        {
            sb.Append("\n今日没雇人开工（按 H 店小二 / C 厨子 / P 掌柜，说书人与护院在 N 伙计面板里）");
        }

        // 说书人（第 15 周）：只在真雇了人时提。
        // 「雇了但闲着」必须写出来 —— 这是本作唯一一个「花了钱、什么都看不到」的状态，
        // 不写清楚缺什么，玩家只会以为他坏了。
        if (storytellerOnDuty)
        {
            if (StorytellerPerforming)
            {
                sb.Append($"\n说书人开讲：招来 {storytellerScholarsSpawned} 位文人，多攒声望 +{storytellerRepToday:0.0}");
            }
            else
            {
                sb.Append($"\n说书人闲着：大堂只有 {TeaSeats} 个餐位，摆够 {InnStoryteller.TeaSeatsRequired} 个（一桌两椅）才开得了讲");
            }
        }

        // 护院（第 15 周）：只在真雇了人时提。
        // 和说书人同一条理由 —— 「雇了但一次都没用上」必须写出来，否则玩家
        // 只会觉得那 3 两工钱凭空消失了（布局配齐之后闹事几乎为零，这正是常态）。
        if (guardOnDuty)
        {
            if (guardCurbedToday > 0)
            {
                sb.Append($"\n护院压住 {guardCurbedToday} 起闹事，声誉少扣 {guardSavedRepToday:0} 点");
            }
            else
            {
                sb.Append("\n护院站了一天，没人闹事（他只在侠客饿着走人时有用）");
            }
        }

        // 武功词条（第 15 周）：学过的功夫常驻，所以每天都要提一句 ——
        // 不然玩家花了 20 两请师傅，第二天就忘了自己买过什么
        if (skillCostToday > 0)
        {
            sb.Append($"\n今日请师傅 {skillCostToday} 两｜{skills.Describe()}");
        }
        else
        {
            sb.Append($"\n功夫：{skills.Describe()}（按 N 请师傅）");
        }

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

        // 第 17 周：正邪只由事件选项改，不写出来玩家会以为账房那一栏是死的。
        sb.Append($"\n江湖口碑：{alignment.Describe()}（按 Y 看正邪与四势力）");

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
            rivalReputation = rivals != null && rivals.Primary != null ? Mathf.RoundToInt(rivals.Primary.Reputation) : 0,
            questsDone = board != null && board.Log != null ? board.Log.CompletedCount : 0,
            questsTotal = board != null && board.Log != null ? board.Log.TotalCount : 0,
            waiterServed = waiterServedToday,
            mealIncome = mealIncomeToday,
            ingredientCost = ingredientCostToday,
            dishesSold = dishesSoldToday,
            outOfStock = outOfStockToday,
            menuCount = menu.ServedCount,
            kitchenFlushed = kitchenFlushedToday,
            kitchenLateLost = kitchenLateLostToday,
            satisfactionRepDelta = satisfactionRepToday,
            tasteMatched = tasteMatchesToday,
            tasteTip = tasteTipToday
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

        // 夜间面板被 Esc 关掉：等同「睡觉」，必须收工。
        // 否则 EndDay 里的 while(nightActive) 会永远挂着，日子再也不往前走。
        if (panelId == "Night" && nightActive)
        {
            EndNight();
        }

        // 事件面板被外力关掉（F8 重开、或以后加了「关闭全部」）：不能让 pending 一直挂着 ——
        // 那会让当天一个客人都不放进来。按第一条付得起的选项结掉，然后照常开门。
        if (panelId == "FactionEvent" && factionEventPending)
        {
            ResolvePendingEventSilently();
        }
        else if (panelId == "FactionEvent" && innEventPending)
        {
            ResolvePendingInnEventSilently();
        }
    }

    private void ResolvePendingInnEventSilently()
    {
        InnEvent raised = pendingInnEvent;
        if (raised != null)
        {
            for (int i = 0; i < raised.view.OptionCount; i++)
            {
                if (TryResolveInnEventOption(raised, i, out _))
                {
                    return;
                }
            }
        }

        // 兜底中的兜底：十件事件都有免费项，正常走不到这里
        FinishFactionEvent(string.Empty, false);
    }

    private void ResolvePendingEventSilently()
    {
        FactionEvent raised = pendingFactionEvent;
        if (raised != null)
        {
            for (int i = 0; i < raised.OptionCount; i++)
            {
                if (TryResolveFactionEvent(raised, i, out _))
                {
                    return;
                }
            }
        }

        // 兜底中的兜底：一个选项都结不成（每条事件都有免费项，正常走不到）
        FinishFactionEvent(string.Empty, false);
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

        // 第 23 周：走对象池。长局一天七八位客，全量 new/Destroy 是 GC 尖峰的主因
        Guest guest = InnGuestPool.Rent();
        guest.Initialize(data, this, outside, waitSpot);
        activeGuests.Add(guest);
    }

    private GuestData PickGuest()
    {
        if (guestPool == null || guestPool.Count == 0)
        {
            return null;
        }

        // 第 15 周：说书人招来的文人**先安排**。他们不参与下面的势力加权 ——
        // 是「专门请来听书的」，不是按好感到访的过路人。
        // 客池里找不到文人（删了资产 / 改了 id）就把欠账清零：
        // 否则 targetGuests 已经多算了一位，这位却永远不来，一天就白白少接一位客人。
        if (storytellerScholarsToday > 0)
        {
            for (int i = 0; i < guestPool.Count; i++)
            {
                GuestData candidate = guestPool[i];
                if (candidate != null && candidate.guestTypeId == InnStoryteller.ScholarGuestId)
                {
                    storytellerScholarsToday--;
                    storytellerScholarsSpawned++;
                    return candidate;
                }
            }

            storytellerScholarsToday = 0;
            Debug.LogWarning($"[InnDirector] 客池里没有文人（{InnStoryteller.ScholarGuestId}），说书人今天白开一场");
        }

        // 第 14 周：按势力好感加权抽客（原来是无差别等概率）。
        // 权重：敌对 0（不来）、冷淡 0.5、中立 1.0、友善/敬重 1.5；旅人恒 1.0。
        // 注意这里改的是「来的是哪一路」，不是「来几位」—— 客流总量仍由声誉与等级决定，
        // 所以三势力被压低时不会没人来，只是店里慢慢只剩过路客。
        int count = guestPool.Count;
        if (pickWeights == null || pickWeights.Length < count)
        {
            pickWeights = new float[count];
        }

        float total = 0f;
        for (int i = 0; i < count; i++)
        {
            float weight = GuestWeight(guestPool[i]);
            pickWeights[i] = weight;
            total += weight;
        }

        // 总权重为 0 只可能出现在「客池里没有旅人 + 全部势力敌对」这种脏配置下。
        // 这时退化成等概率：宁可破一次「敌对不来」，也不让整局一个客人都没有。
        if (total <= 0f)
        {
            return guestPool[Random.Range(0, count)];
        }

        // 加权抽取本身是纯函数（InnFavor.PickIndex），自检能传固定 roll 断言结果
        int index = InnFavor.PickIndex(pickWeights, Random.Range(0f, total));
        return index >= 0 ? guestPool[index] : null;
    }

    private float GuestWeight(GuestData data)
    {
        if (data == null)
        {
            return 0f;
        }

        // 第 17 周：龙门档「挑剔客人 +50%」只加在想要标签房的客人身上。
        // 敌对势力的 0 权重先过 InnDifficultyTable.GuestWeight 的原样返回，不能被难度救活。
        bool picky = data.desiredRoomTag != RoomTag.None;
        float weight = favor.WeightOf(data.faction)
            * InnAlignment.WeightMultiplier(data.faction, alignment.Tier);
        return InnDifficultyTable.GuestWeight(weight, picky, DifficultyTier);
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
        servedTotal++;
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

        // 声誉是长期账：接一位客人涨 1.5 点，慢慢把对街的份额抢回来。
        // 第 15 周：说书人开讲时每位多攒 0.5（判定在 InnStoryteller.CanPerform 里，
        // 这里只把「开讲中」这一个 bool 递进去）——
        // 声望只走这一个入口，不要为加成另开一条 Add 的岔路，否则两处会慢慢走偏。
        float storytellerBonus = InnStoryteller.ReputationBonus(StorytellerPerforming);
        float gained = reputation.OnServed(storytellerBonus);
        if (storytellerBonus > 0f)
        {
            // 只把「开讲带来的那一份」记进日报。声望到 100 顶了的时候实际没吃满，
            // 所以取二者较小值，别让日结写一个没到账的数字
            storytellerRepToday += Mathf.Min(storytellerBonus, gained);
        }

        // 势力好感同理，但每条势力单独记、每天每势力封顶 +3（见 InnFavor 类注释第 2 条）。
        // 旅人没有势力，OnServed 内部会直接忽略。
        if (guest != null && guest.Data != null)
        {
            favor.OnServed(guest.Data.faction);
        }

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

        // 差评/闹事都算在声誉上：闹事扣得更狠（5 点 vs 3 点），对应「侠客饿着走人会传遍江湖」。
        // 第 15 周：护院在岗时闹事只按差评那一档扣（换算在 InnGuard.TroubleLoss 一处），
        // **满意度照扣** —— 他护的是店的名声，不是这位客人的脾气。
        bool calmTrouble = data.failBehavior == GuestFailBehavior.CauseTrouble && guardOnDuty;
        float repLost = reputation.OnLost(data.failBehavior, calmTrouble);
        if (calmTrouble)
        {
            guardCurbedToday++;
            guardSavedRepToday += InnReputation.LossPerTrouble - repLost;
        }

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

        string roomKey = rooms[decision.roomIndex].key;
        if (!roomLedger.TryOccupy(roomKey))
        {
            return false;   // 抢房失败（同一帧被别人先占）：退回等待
        }

        // v1.1 方向九：记下分到的房，客人进屋时回这间房的床边
        guestRoomKeys[guest] = roomKey;

        int baseIncome = 0;
        string roomNote = null;   // 分房结果（标签房溢价 / 没住上想要的房）
        string mealNote = null;   // 点餐结果（下单 / 缺料）
        bool mealOrdered = false; // v1.1 方向九：点上了菜才往座位走，否则回房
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

            // 第 16 周：节日房费溢价（和等级溢价相加，不相乘）
            baseIncome += Mathf.Max(0, InnForecast.RoomFeeBonus(day));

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
                else if (kitchen.IsFull)
                {
                    // 第 15 周：厨房排满了。**料不扣**（没做就不耗），这顿就是没吃上。
                    // 这是「出菜慢」唯一的真实代价 —— 没有它，刀法几级都一分钱不差
                    kitchenBusyToday++;
                    satisfaction = Mathf.Clamp(
                        satisfaction - Mathf.Max(0f, config.kitchenBusyPenalty), 0f, 100f);
                    mealNote = "，厨房忙不过来，这顿没吃上";
                }
                else
                {
                    inventory.TryConsume(dish);
                    int mealPart = NeedMatcher.MealValueFor(
                        dish.price, placed,
                        config.mealSeatsPerBonus, config.mealSeatBonusMax, config.mealCabinetBonusMax);
                    // v1.1 方向七：合客人口味的菜（Recipe.crowd == 客人势力）上桌多给赏钱、加满意度。
                    // 这里只判定并写进订单，兑现放在 SettleKitchenOrder —— 没端上桌就不算
                    bool tasteMatch = InnTasteRules.Matches(dish, guest.Data.faction);
                    int tasteTip = InnTasteRules.Tip(dish, guest.Data.faction, config.tasteMatchTip);
                    kitchen.Enqueue(dish, guest.Data.displayName, mealPart, tasteMatch, tasteTip);
                    mealOrdered = true;
                    mealNote = $"，{dish.name}已下单（+{mealPart} 待上菜{(tasteMatch ? "，合口味" : string.Empty)}）";
                }
            }
        }

        // 有人引路的小费：客人自己进屋没有。数值很小（默认 2 两），
        // 定位是"雇人有回报"的可见信号，不是主要收入来源
        int tip = source != InnServeSource.Self && config != null ? Mathf.Max(0, config.waiterTip) : 0;

        // v1.1：当日口碑好时每位入住多一份赏钱（口径在 InnSatisfactionRules，阈值/金额从配置读）。
        // 用此刻的当日满意度判定：越接近打烊、当天服务越顺，赏钱越容易给出来
        int gladTip = config != null
            ? InnSatisfactionRules.TipBonus(satisfaction, config.satisfactionHighLine, config.satisfactionTip)
            : 0;

        income = baseIncome + tip + gladTip;

        // 两段提示都要留下：分房结果 + 点餐结果，不能互相覆盖
        OnGuestServed(guest, income, source,
            (roomNote ?? string.Empty) + (mealNote ?? string.Empty)
            + (gladTip > 0 ? $"，口碑赏 +{gladTip}" : string.Empty));

        // 通知客人收尾。跑堂是「外部」接的人，客人自己的状态机不知道，
        // 不回调的话它下一帧还会判定成"还在等"，超时兜底时会再收一次钱
        guest.MarkServed(income, mealOrdered);
        return true;
    }

    // ── v1.1 方向九：客人进屋（走到座位 / 床边）──────────

    /// <summary>
    /// 给刚接待成功的客人挑一个屋内落脚点：点了菜去空座位（椅子优先、桌子兜底），
    /// 没点菜 / 座位坐满就回分到的那间房到床边。
    /// 座位用 <see cref="InnSeatLedger"/> 先占先得；找不到落脚点返回 false（客人留在门口开吃）。
    /// 纯表现：不改收入、房间账本与满意度。
    /// </summary>
    public bool TryPickIndoorSpot(Guest guest, bool gotMeal, out InnIndoorSpot spot)
    {
        spot = default;
        if (guest == null || gridSystem == null)
        {
            return false;
        }

        GetSnapshot();

        if (gotMeal)
        {
            if (TryPickDiningSpot(guest, chairSpots, true, out spot))
            {
                return true;
            }

            if (TryPickDiningSpot(guest, tableSpots, false, out spot))
            {
                return true;
            }
        }

        if (guestRoomKeys.TryGetValue(guest, out string roomKey))
        {
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomInfo room = rooms[i];
                if (room.key != roomKey)
                {
                    continue;
                }

                if (room.bedIndex >= 0 && room.bedIndex < snapshot.Count)
                {
                    PlacedFurnitureInfo bed = snapshot[room.bedIndex];
                    // Phase 4：床边落点按房间所在分区的网格换算（房间只认二楼，所以这里就是二楼网格）
                    GridSystem bedGrid = ResolveZoneGrid(room.zone);
                    if (bedGrid != null
                        && TryResolveSideSpot(bedGrid, room.zone, InnIndoorSpotKind.Bedside, "bed_" + room.key,
                            false, room.gridX, room.gridZ, bed.sizeX, bed.sizeZ, out spot))
                    {
                        return true;
                    }
                }

                break;
            }
        }

        return false;
    }

    private bool TryPickDiningSpot(
        Guest guest, List<InnDiningSpot> spots, bool isChair, out InnIndoorSpot spot)
    {
        spot = default;
        for (int i = 0; i < spots.Count; i++)
        {
            InnDiningSpot seat = spots[i];
            if (!seatLedger.TryTake(seat.key))
            {
                continue;   // 已经被别的客人占着（正在走过去或坐着吃）
            }

            if (TryResolveSideSpot(gridSystem, (int)InnZoneId.Hall, InnIndoorSpotKind.DiningSeat, seat.key, isChair,
                    seat.gridX, seat.gridZ, seat.sizeX, seat.sizeZ, out spot))
            {
                guestSeatKeys[guest] = seat.key;
                return true;
            }

            seatLedger.Release(seat.key);
        }

        return false;
    }

    /// <summary>
    /// 把「家具旁边一格」变成落脚点：四周四邻格按到入口从近到远试，取第一块 NavMesh 可走的面；
    /// 四周全被家具堵住就退到家具中心附近最近的可走点。都没有返回 false。
    /// v1.1 方向九第二段：顺手带上家具中心（坐/躺的锚点）与朝向（椅子朝最近的桌子、床顺长边）。
    /// </summary>
    private bool TryResolveSideSpot(
        GridSystem grid, int zone,
        InnIndoorSpotKind kind, string key, bool isChair,
        int gridX, int gridZ, int sizeX, int sizeZ,
        out InnIndoorSpot spot)
    {
        spot = default;
        if (grid == null)
        {
            return false;
        }

        Vector3 center = grid.CellRectCenter(gridX, gridZ, sizeX, sizeZ);
        ComputeIndoorFacing(grid, kind, isChair, sizeX, sizeZ, center.x, center.z,
            out float faceX, out float faceZ);

        List<InnCell> cells = InnGuestIndoorRules.SideCells(
            gridX, gridZ, sizeX, sizeZ,
            grid.gridSize.x, grid.gridSize.y,
            grid.entryCell.x, grid.entryCell.y);

        for (int i = 0; i < cells.Count; i++)
        {
            Vector3 world = grid.CellToWorld(new Vector2Int(cells[i].x, cells[i].z));
            if (NavMesh.SamplePosition(world, out NavMeshHit hit, 0.25f, NavMesh.AllAreas))
            {
                spot = new InnIndoorSpot(kind, key, hit.position.x, hit.position.z,
                    isChair, center.x, center.z, faceX, faceZ, zone);
                return true;
            }
        }

        if (NavMesh.SamplePosition(center, out NavMeshHit fallback, 2.5f, NavMesh.AllAreas))
        {
            spot = new InnIndoorSpot(kind, key, fallback.position.x, fallback.position.z,
                isChair, center.x, center.z, faceX, faceZ, zone);
            return true;
        }

        return false;
    }

    /// <summary>
    /// 到位后的朝向（XZ 单位向量，0,0 = 不改朝向）：
    /// 椅子朝最近的桌子（没桌子朝门口）；桌子朝门口；床顺着长边（sizeX ≥ sizeZ 朝 X，否则朝 Z）。
    /// </summary>
    private void ComputeIndoorFacing(
        GridSystem grid, InnIndoorSpotKind kind, bool isChair, int sizeX, int sizeZ,
        float anchorX, float anchorZ, out float faceX, out float faceZ)
    {
        faceX = 0f;
        faceZ = 0f;

        if (kind == InnIndoorSpotKind.Bedside)
        {
            if (sizeX >= sizeZ)
            {
                faceX = 1f;
            }
            else
            {
                faceZ = 1f;
            }

            return;
        }

        if (kind != InnIndoorSpotKind.DiningSeat)
        {
            return;
        }

        if (isChair)
        {
            float best = float.MaxValue;
            bool found = false;
            float targetX = 0f;
            float targetZ = 0f;
            for (int i = 0; i < tableSpots.Count; i++)
            {
                InnDiningSpot table = tableSpots[i];
                Vector3 tc = grid != null
                    ? grid.CellRectCenter(table.gridX, table.gridZ, table.sizeX, table.sizeZ)
                    : Vector3.zero;
                float dx = tc.x - anchorX;
                float dz = tc.z - anchorZ;
                float sqr = dx * dx + dz * dz;
                if (sqr < best)
                {
                    best = sqr;
                    targetX = tc.x;
                    targetZ = tc.z;
                    found = true;
                }
            }

            if (found && InnGuestIndoorRules.FaceDirection(anchorX, anchorZ, targetX, targetZ,
                    out faceX, out faceZ))
            {
                return;
            }
        }

        Vector3 entry = grid != null ? grid.EntryWorldPosition : Vector3.zero;
        if (!InnGuestIndoorRules.FaceDirection(anchorX, anchorZ, entry.x, entry.z, out faceX, out faceZ))
        {
            faceX = 0f;
            faceZ = 0f;
        }
    }

    /// <summary>客人回收 / 走不成时归还屋内落脚点（房间登记与座位占用）。</summary>
    public void ReleaseIndoorSpot(Guest guest)
    {
        if (guest == null)
        {
            return;
        }

        guestRoomKeys.Remove(guest);
        if (guestSeatKeys.TryGetValue(guest, out string seatKey))
        {
            guestSeatKeys.Remove(guest);
            seatLedger.Release(seatKey);
        }
    }

    /// <summary>
    /// 只归还堂食座位（Phase 4）：客人吃完从大堂座位起身去二楼客房时调，
    /// 房号（guestRoomKeys）要留着给他找床。座位账本放掉，后来者才能坐。
    /// </summary>
    public void ReleaseSeatOnly(Guest guest)
    {
        if (guest == null)
        {
            return;
        }

        if (guestSeatKeys.TryGetValue(guest, out string seatKey))
        {
            guestSeatKeys.Remove(guest);
            seatLedger.Release(seatKey);
        }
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
        chairSpots.Clear();
        tableSpots.Clear();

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
                // Phase 4：每件家具按它自己所在分区的网格算格坐标与到入口距离 ——
                // 二楼与后院是独立网格，不能再拿大堂网格量（否则同格坐标的上下层家具会互相串房）
                int zone = item.zone;
                GridSystem zoneGrid = ResolveZoneGrid(zone);
                if (zoneGrid == null)
                {
                    zoneGrid = gridSystem;
                }

                int distance = zoneGrid.GetDistanceToEntry(go.transform.position);
                Vector2Int footprint = GridSystem.GetFootprint(data.GridSizeInt, go.transform.eulerAngles.y);
                GetCellRect(zoneGrid, go.transform.position, footprint, out int cellX, out int cellZ);

                snapshot.Add(new PlacedFurnitureInfo(
                    tags,
                    distance,
                    data.diningSeats,
                    data.roomFeeBonus,
                    data.mealBonus,
                    cellX,
                    cellZ,
                    footprint.x,
                    footprint.y,
                    zone));

                // v1.1 方向九：登记可坐的餐桌位（椅子优先、桌子兜底），客人进屋时按这个顺序挑
                // Phase 2：板凳（stool_01）跟椅子一样算「坐人位」（优先于桌子兜底），
                // 开局 4 张板凳 + 1 张木桌都能有客人落座；客人会朝最近的桌子坐
                // Phase 4：餐位只认大堂里的家具（二/后院的桌椅不算大厅座位）
                if (zone == (int)InnZoneId.Hall
                    && (data.furnitureId == ChairFurnitureId || data.furnitureId == StoolFurnitureId
                        || data.furnitureId == TableFurnitureId))
                {
                    InnDiningSpot seat = new InnDiningSpot(
                        $"seat_{cellX}_{cellZ}", cellX, cellZ, footprint.x, footprint.y);
                    if (data.furnitureId == ChairFurnitureId || data.furnitureId == StoolFurnitureId)
                    {
                        chairSpots.Add(seat);
                    }
                    else
                    {
                        tableSpots.Add(seat);
                    }
                }
            }
        }

        // 房间跟着布置走：一张床 = 一间房（一间房每天只接一位客人）
        // Phase 4：房间只认二楼里的床（一楼大堂/后院的床不算房，也不会抢房）
        int quietDistance = config != null ? Mathf.Max(1, config.quietDistance) : 4;
        rooms.Clear();
        rooms.AddRange(InnRoomLayout.Build(snapshot, quietDistance, InnRoomBook.Entries,
            (int)InnZoneId.SecondFloor));
        roomLedger.Configure(rooms);   // 顺手清掉已拆掉的房间占用

        snapshotValidUntil = Time.time + SnapshotLifetime;
        return snapshot;
    }

    /// <summary>世界坐标 → 占地格左下角（与 GridSystem.GetOccupiedCells 同一套换算）。</summary>
    private static void GetCellRect(GridSystem grid, Vector3 worldPos, Vector2Int footprint, out int cellX, out int cellZ)
    {
        cellX = 0;
        cellZ = 0;
        if (grid == null)
        {
            return;
        }

        Vector2Int[] cells = grid.GetOccupiedCells(worldPos, footprint);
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

    // HUD 每 0.05s 拉一次：客人名/需求文案只有来源变了才重新拼（字符串内部不变时复用引用）。
    private string hudGuestNameText = string.Empty;
    private string hudGuestNameKeySource;
    private GuestFaction hudGuestNameKeyFaction;
    private string hudGuestNeedText = string.Empty;
    private string hudGuestNeedKeyNeed;
    private string hudGuestNeedKeyMissing;

    /// <summary>
    /// HUD 准备行 / 营业进度行（Phase 3）。
    /// 准备态用纯函数 <see cref="InnDayForecast"/> 预估今天（来客区间 / 工钱 + 备料 / 时令菜 / 昨夜情报）；
    /// 营业态报「已到 N / 目标 · 在店 · 厨房压单」；日结与夜间不带这一行（返回空串）。
    /// </summary>
    private string BuildPhaseHintText()
    {
        if (phase == InnDayPhase.Prep)
        {
            // 准备阶段随时可能拆/摆橱柜：先同步一次库存上限，预估的备料额才和开门时扣的钱对得上
            SyncInventoryCapacity();
            int restock = inventory.RestockCost();
            InnDayForecastInput input = new InnDayForecastInput
            {
                day = day,
                guestsPerDayMin = config != null ? config.guestsPerDayMin : 0,
                guestsPerDayMax = config != null ? config.guestsPerDayMax : 0,
                expandBonus = ExpandGuestBonus(),
                rankBonus = Rank.guestBonus,
                dishFlowBonus = InnDishRanking.FlowBonus(menu.ServedIds, recipeMastery),
                forecastGuestDelta = InnForecast.GuestDelta(day),
                storytellerScholars = StorytellerRecruitToday(),
                playerReputation = reputation.Value,
                rivals = rivals != null ? rivals.All : null,
                waiter = IsStaffOnDuty(InnStaffRole.Waiter),
                cook = IsStaffOnDuty(InnStaffRole.Cook),
                steward = IsStaffOnDuty(InnStaffRole.Steward),
                storyteller = IsStaffOnDuty(InnStaffRole.Storyteller),
                guard = IsStaffOnDuty(InnStaffRole.Guard),
                payrollRates = PayrollRates,
                restockCost = restock
            };
            InnDayForecastResult result = InnDayForecast.Compute(input);
            Recipe seasonal = InnSignatureRecipes.SeasonalForDay(day);
            string line = InnDayForecast.Describe(result, seasonal != null ? seasonal.name : string.Empty);

            // 包打听入职后，准备行第二行补上昨夜动向（判定真源仍是夜间结算，不在这里重做）
            if (analyst.Hired)
            {
                line += "\n" + InnIntelRules.DescribeNightReport(nightBook.LastNightReport);
            }

            return line;
        }

        if (phase == InnDayPhase.Open)
        {
            return closeRequested
                ? "正在打烊：厨房剩余订单按清算规则处理"
                : InnDayForecast.DescribeOpen(spawnedToday, targetGuestsToday, ActiveGuestCount, kitchen.PendingCount);
        }

        return string.Empty;
    }

    /// <summary>HUD 每帧（限频）拉取的当日状态。字符串部分全部走缓存，稳态下不产生垃圾。</summary>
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
            menuText = menu.DescribeToday(),
            kitchenText = kitchen.Describe(),
            hasCook = InnCook.HasCook,
            outOfStock = outOfStockToday > 0,
            // ── Phase 3：阶段与经营按钮 ──
            phase = (int)phase,
            phaseLabel = InnDayFlow.Label(phase),
            businessLabel = InnDayFlow.ActionLabel(phase),
            canToggleBusiness = InnDayFlow.CanToggleBusiness(phase),
            forecastText = BuildPhaseHintText()
        };

        Guest focus = GetFocusGuest();
        if (focus != null && focus.Data != null)
        {
            string missing = DescribeMissing(focus.Data);
            string need = string.IsNullOrEmpty(focus.Data.requirementHint) ? missing : focus.Data.requirementHint;
            bool satisfied = missing == NeedMatcher.SatisfiedText;

            if (!ReferenceEquals(hudGuestNameKeySource, focus.Data.displayName)
                || hudGuestNameKeyFaction != focus.Data.faction)
            {
                hudGuestNameKeySource = focus.Data.displayName;
                hudGuestNameKeyFaction = focus.Data.faction;
                hudGuestNameText = GuestFactionInfo.HasFaction(focus.Data.faction)
                    ? $"{focus.Data.displayName}·{GuestFactionInfo.DisplayName(focus.Data.faction)}"
                    : focus.Data.displayName;
            }

            state.hasGuest = true;
            state.guestName = hudGuestNameText;
            if (satisfied || string.IsNullOrEmpty(missing))
            {
                state.guestNeed = need;
            }
            else
            {
                if (!ReferenceEquals(hudGuestNeedKeyNeed, need)
                    || !ReferenceEquals(hudGuestNeedKeyMissing, missing))
                {
                    hudGuestNeedKeyNeed = need;
                    hudGuestNeedKeyMissing = missing;
                    hudGuestNeedText = $"{need}｜{missing}";
                }

                state.guestNeed = hudGuestNeedText;
            }
            state.patience01 = focus.PatienceNormalized;
            state.patienceSeconds = focus.RemainingPatience;
        }
        else
        {
            state.hasGuest = false;
            state.guestName = string.Empty;
            state.guestNeed = phase == InnDayPhase.Prep
                ? "准备中：先布置 / 雇人 / 配菜单，准备好点下方「开门营业」"
                : phase == InnDayPhase.Open
                    ? (closeRequested ? "正在打烊…" : "等待客人上门…")
                    : (phase == InnDayPhase.Night ? "夜深了，回房歇息" : "打烊结算中");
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

    /// <summary>把某个分区的网格缩回 <see cref="InnConfig"/> 的基准尺寸并清占用（Phase 6 按区扩建后 F8 用）。</summary>
    private void ResetZoneGrid(InnZoneId zone)
    {
        GridSystem grid = ResolveZoneGrid(zone);
        if (grid == null)
        {
            return;
        }

        if (config != null)
        {
            Vector2Int baseSize = zone == InnZoneId.SecondFloor
                ? config.secondFloorGridSize
                : (zone == InnZoneId.Courtyard ? config.courtyardGridSize : config.gridSize);
            grid.Expand(baseSize.x - grid.gridSize.x, baseSize.y - grid.gridSize.y);
        }

        grid.ClearOccupancy();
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
        // Phase 3：F8 是新开一局 —— 直接回到第 1 天准备阶段（StartCoroutine(DayLoop) 会同步跑 BeginPrep）
        phase = InnDayFlow.InitialPhase;
        closeRequested = false;

        for (int i = activeGuests.Count - 1; i >= 0; i--)
        {
            if (activeGuests[i] != null)
            {
                activeGuests[i].RecycleNow();
            }
        }

        activeGuests.Clear();
        InnGuestPool.ResetForNewSession();

        if (furniturePlacer != null)
        {
            furniturePlacer.ClearAll();
        }

        // Phase 6：扩建按区算 —— 三区各自缩回基准尺寸（V2：大堂 9×9 / 二楼 9×9 / 后院 5×5）
        // Expand 支持负增量：从扩建后的尺寸缩回基准，左下角世界坐标同样保持不变
        if (InnZoneManager.Instance != null)
        {
            for (int z = 0; z < InnZones.Count; z++)
            {
                ResetZoneGrid((InnZoneId)z);
            }
        }
        else if (gridSystem != null)
        {
            if (config != null)
            {
                gridSystem.Expand(
                    config.gridSize.x - gridSystem.gridSize.x,
                    config.gridSize.y - gridSystem.gridSize.y);
            }

            gridSystem.ClearOccupancy();
        }

        // Phase 2：F8 是新开一局 —— 清档后重新摆开局自带的 1 桌 4 凳 1 柜台（大堂）
        if (furniturePlacer != null)
        {
            furniturePlacer.PlaceStarterLayout();
        }

        UIManager ui = UIManager.Instance;
        if (ui != null)
        {
            // 先清事件标志再关面板：Close 会回调 HandlePanelClosed，
            // 那时若 pending 还在，就会被当成「被外力关掉」自动结算一次。
            factionEventPending = false;
            pendingFactionEvent = null;
            innEventPending = false;
            pendingInnEvent = null;
            ui.Close("DailyReport");
            ui.Close("Shop");
            ui.Close("FactionEvent");
        }
        else
        {
            factionEventPending = false;
            pendingFactionEvent = null;
            innEventPending = false;
            pendingInnEvent = null;
        }

        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet != null)
        {
            wallet.ResetToInitial();
            lastSilver = wallet.Silver;
        }

        day = 1;
        satisfaction = initialSatisfaction;
        reputation.ResetTo(InitialReputation());
        rivals = CreateRivals(config);
        inventory.PriceMultiplier = 1f;
        townFlowToday = 0;
        stolenToday = 0;
        dayIncome = 0;
        dayExpense = 0;
        spawnedToday = 0;
        servedToday = 0;
        servedTotal = 0;
        maxDayProfit = 0;
        challengeWins = 0;
        mealIncomeToday = 0;
        mealsServedToday = 0;
        waiterServedToday = 0;
        lostToday = 0;
        ingredientCostToday = 0;
        dishesSoldToday = 0;
        outOfStockToday = 0;
        kitchenBusyToday = 0;
        kitchenFlushedToday = 0;
        kitchenLateLostToday = 0;
        kitchenLateRefundToday = 0;
        roomTagMatchedToday = 0;
        roomTagMissedToday = 0;
        roomTagPremiumToday = 0;
        loanInterestToday = 0;
        loanRolledToday = 0;
        tasteMatchesToday = 0;
        tasteTipToday = 0;
        tasteGainToday = 0f;
        skillCostToday = 0;
        // 雇工账目不跨局：新的一局所有岗位回到 config 的初始雇佣状态，
        // 「今天付过谁」的记录必须一起清，否则第 1 天会少收一份工钱
        wagePaidTodayTotal = 0;
        hireCostToday = 0;
        for (int i = 0; i < wagePaidToday.Length; i++)
        {
            wagePaidToday[i] = false;
        }

        innRank = InnRank.MinLevel;   // F8 是「新开一局」：等级和债务一起归零
        bank.Reset();
        favor.Reset();                // 好感同理，不跨局（含当日接待额度）
        alignment.Reset();            // 正邪秤也回到不偏不倚 —— F8 是新开一局，不是换门派
        factionEvents.Reset();        // 冷却记录也清空：新的一局八条事件重新排得上
        innEvents.Reset();            // 十条经营事件同理
        skills.Reset();               // 词条是最贵的一笔花销，新局不该带着上一局的手艺
        inventory.Reset();
        menu.ResetToDefault();
        kitchen.Clear();
        lostByReason.Clear();
        roomLedger.ResetUsage();
        roomLedger.Configure(0);
        rooms.Clear();
        seatLedger.Reset();
        guestRoomKeys.Clear();
        guestSeatKeys.Clear();
        chairSpots.Clear();
        tableSpots.Clear();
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

        // 说书人没有场景对象，状态就在本类里：新局一律未雇（他是最贵的那一位，
        // 不该像跑堂那样默认在岗），三个日报计数也一起清
        storytellerOnDuty = false;
        storytellerScholarsToday = 0;
        storytellerScholarsSpawned = 0;
        storytellerRepToday = 0f;

        // 护院同理（默认未雇，新开一局要重新决定雇不雇）
        guardOnDuty = false;
        guardCurbedToday = 0;
        guardSavedRepToday = 0f;

        // 候选池不落盘：清掉旧局那批，DayLoop 第一次 BeginPrep 会按新局重刷
        candidatesToday.Clear();

        // 夜间状态属于这一局：点数、警觉、副本菜全清（图鉴/成就跨局保留，不在这里）
        nightPlan.Reset();
        nightBook.Reset();
        stolenRecipes.Reset();
        analyst.Reset();       // 第 21 周：包打听是本局入职，F8 重开要重新走乞儿链
        endingBook.Reset();
        nightIntelCount = 0;
        morningIntel = string.Empty;
        nightActive = false;
        nightRivalIndex = 0;
        pendingRaidIndex = -1;
        raidGuardedTonight = false;
        raidSettled = false;

        // 第 20 周：研发菜、时令菜、火候都属于这一局，F8 全清
        dynamicRecipes.Reset();
        recipeMastery.Reset();
        currentSeasonalId = string.Empty;
        dishFlowBonus = 0;
        if (UIManager.Instance != null)
        {
            UIManager.Instance.Close("Night");
        }

        StartCoroutine(DayLoop(sessionId));
        ShowToast("已重开一局：开局家具复位、银两归位、回到第 1 天", 5f);
    }

    /// <summary>当前在场的客人（含正在吃饭/离场表现的）。性能浮层与自检读这个数。</summary>
    public int ActiveGuestCount
    {
        get
        {
            int live = 0;
            for (int i = 0; i < activeGuests.Count; i++)
            {
                if (activeGuests[i] != null)
                {
                    live++;
                }
            }

            return live;
        }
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

    /// <summary>
    /// 压力测试入口（第 23 周）：补 N 位客人但**不计入当日客流**。
    /// 走 SpawnGuestNow 会把 spawnedToday 顶到日目标之上，测完这一天的报表全废，
    /// 于是单独给一条只影响同屏、不影响结算的路。
    /// </summary>
    public int DebugSpawnGuests(int count)
    {
        if (!dayRunning || count <= 0)
        {
            return 0;
        }

        int added = 0;
        for (int i = 0; i < count; i++)
        {
            SpawnGuest();
            added++;
        }

        return added;
    }

    /// <summary>
    /// 立刻打烊（调试 / 自检用，跳过确认）：在店客人无惩罚离场、不再放新客，
    /// 厨房剩余订单交给 EndDay 的清算规则。Phase 3 起与 HUD 确认后的 <see cref="CloseDayEarly"/> 同一路径。
    /// </summary>
    public void EndDayNow()
    {
        if (!InnDayFlow.CanCloseEarly(phase))
        {
            return;
        }

        CloseDayEarly();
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
                GuestFaction.Guild, "这屋子粗陋得像柴房，谈生意岂不让人笑话？"),
            MakeGuest("official", "官差", 1.25f, 26f, RoomTag.None,
                "通衢：有床即可", GuestFailBehavior.BadReview, 9f,
                GuestFaction.Court, "公差在身，连间空房都腾不出？")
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
