using UnityEngine;

/// <summary>
/// demo 经营数值集中配置（纯数据）。
/// 对应 doc/demo_tuning.csv，playtest 只改这里或 Inspector，不改代码。
/// </summary>
[CreateAssetMenu(fileName = "InnConfig", menuName = "客栈/经营配置")]
public class InnConfig : ScriptableObject
{
    [Header("经济")]
    [Tooltip("房费基准，实际房费 = 该值 × GuestData.roomFeeMultiplier")]
    public int baseRoomFee = 15;
    [Tooltip("单客餐饮单价，需同时具备灶台与桌椅")]
    public int mealPrice = 8;
    [Tooltip("首次扩建的花费")]
    public int expandCost = 80;
    [Tooltip("每扩建一次，下次价格增加多少（0 = 固定价）")]
    public int expandCostGrowth = 40;
    [Tooltip("最多扩建几次（5×5 起、每次 +1 时，4 次到 9×9）")]
    public int expandMaxTimes = 4;
    [Tooltip("每扩建一次，每日客流上下限各增加多少位。扩建同时给格子与客流，才有正回报")]
    public int expandGuestBonus = 2;

    [Header("空间")]
    [Tooltip("初始网格尺寸，tuning 为 5×5；仅作扩建次数的计算基准，实际尺寸看场景 GridSystem")]
    public Vector2Int gridSize = new Vector2Int(5, 5);
    [Tooltip("每次扩建在 X/Z 方向各增加的格数")]
    public int expandStep = 1;

    [Header("客人节奏")]
    [Tooltip("本镇每日客流下限。注意这是\"全镇\"的口径：对街会先分走一部分，玩家实际到店通常少 1 位")]
    public int guestsPerDayMin = 6;
    [Tooltip("本镇每日客流上限（同上，分账前）")]
    public int guestsPerDayMax = 8;
    [Tooltip("相邻两位客人到达的间隔区间（秒），用于错峰")]
    public float spawnIntervalMin = 20f;
    public float spawnIntervalMax = 35f;

    [Header("对街对手（阶段一：只争白日客流，没有夜间动作）")]
    [Tooltip("对手客栈的名字，出现在日结、委托面板与 HUD 提示里")]
    public string rivalName = "悦来客栈";
    [Tooltip("对手开局声誉。比玩家高就会分走更多客人（玩家起始 50）")]
    public float rivalReputation = 70f;
    [Tooltip("对手每天自然上涨的声誉。玩家不经营就会被慢慢甩开")]
    public float rivalDailyGrowth = 1.2f;
    [Tooltip("双方声誉相等时对手也要分走的基准份额（0.06 = 6%）。老店起手就有底子")]
    public float rivalStealBase = 0.06f;
    [Tooltip("声誉每差 1 点带来的份额变化（0.004 = 0.4%）。差 20 点约多分走 8%")]
    public float rivalStealPerPoint = 0.004f;

    [Header("接待能力")]
    [Tooltip("一张床每天最多接待几位客人。1 = 一床一人（推荐）：这样\"能接几位\"由床的数量决定，空间与钱才真正稀缺")]
    public int bedCapacityPerDay = 1;

    [Header("需求")]
    [Tooltip("静修要求家具距入口的最小格数，tuning 标 [PLACEHOLDER]")]
    public int quietDistance = 4;

    [Header("餐饮（第 10 周：餐位越多，餐费越高）")]
    [Tooltip("每多几个餐位，单人餐费 +1 两。餐位来自桌椅的 diningSeats 之和")]
    public int mealSeatsPerBonus = 3;
    [Tooltip("翻台加成上限（两）。不封顶的话摆满椅子餐饮就会盖过房费，床位那条主线失效")]
    public int mealSeatBonusMax = 4;
    [Tooltip("备料加成上限（两）。橱柜/货架的 mealBonus 累加后按这个封顶")]
    public int mealCabinetBonusMax = 3;

    [Header("菜谱与食材（第 11 周）")]
    [Tooltip("客人点餐但厨房缺料时扣的满意度。人住下了却没饭吃，比「没灶台」更让客人不满")]
    public float outOfStockPenalty = 3f;
    [Tooltip("手动采买一次每种食材各买多少份（J 面板里的「采买」按钮）")]
    public int ingredientBuyBatch = 5;
    [Tooltip("开局是否已经雇了厨子。关闭后厨房不自动出菜，只能按 K 手动做")]
    public bool cookOnDutyAtStart = true;

    [Header("客房标签（第 12 周）")]
    [Tooltip("掌柜在岗时，客人住上挂牌标签房的溢价（两）。这是「雇掌柜」的直接回报")]
    public int roomTagFeeBonus = 4;
    [Tooltip("住上想要的标签房时加的满意度")]
    public float roomTagMatchGain = 2f;
    [Tooltip("想要标签房却只住到普通房时扣的满意度（没掌柜时才会发生）")]
    public float roomTagMismatchPenalty = 5f;
    [Tooltip("开局是否已经雇了掌柜。关闭后客人先到先住、住不合心意掉满意度，标签房也卖不出溢价")]
    public bool stewardOnDutyAtStart = false;

    [Header("等级与钱庄（第 13 周）")]
    [Tooltip("钱庄日息（0.02 = 每天 2%）。欠款越多利息越重；付不出会滚进本金")]
    public float loanDailyRate = 0.02f;
    [Tooltip("账房面板里一次借/还的步长（两）")]
    public int loanStep = 100;

    [Header("店小二（第 9 周，H 键临时雇佣/解雇）")]    [Tooltip("开局是否已经雇了店小二。关闭后客人自己进屋（等同 v0.2）")]
    public bool waiterOnDutyAtStart = true;
    [Tooltip("跑堂移动速度（米/秒）。比客人走路快一点，否则永远追不上")]
    public float waiterSpeed = 2.2f;
    [Tooltip("有人引路时每位客人的小费（两）。定位是「雇人有回报」的可见信号，不是主收入")]
    public int waiterTip = 2;
    [Tooltip("客人需求满足后最多等跑堂多久（秒）。超时就自己进屋 —— 防止跑堂被家具堵死后客人陪着枯等")]
    public float waiterGraceSeconds = 6f;

    [Header("店小二体力")]
    [Tooltip("体力上限。接待一位扣 waiterServeCost")]
    public float waiterStaminaMax = 100f;
    [Tooltip("接待一位客人扣多少体力。默认 20 → 连轴转 5 位就得歇一次")]
    public float waiterServeCost = 20f;
    [Tooltip("待命（站着）时每秒恢复")]
    public float waiterIdleRegen = 6f;
    [Tooltip("走路时每秒恢复。比待命慢：跑腿本身也在耗神")]
    public float waiterWalkRegen = 2f;
    [Tooltip("在椅子旁歇脚时每秒恢复")]
    public float waiterRestRegen = 20f;

    [Header("声音")]
    [Tooltip("音效音量（0–1）。银两 / 开门 / 抱怨 / 委托 / 更鼓共用这个值")]
    [Range(0f, 1f)]
    public float sfxVolume = 0.85f;
    [Tooltip("背景乐音量（0–1）。默认压得比音效低一截，别盖住铜钱和抱怨")]
    [Range(0f, 1f)]
    public float bgmVolume = 0.28f;
    [Tooltip("开局是否放背景乐。关闭后仍可听到音效，M 键静音对两者都生效")]
    public bool playBgm = true;
}
