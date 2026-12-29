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
    [Tooltip("每个区最多扩建几次（Phase 6 按区扩建：每区各 2 次 —— 大堂 7×7→9×9、二楼/后院 5×5→7×7）")]
    public int expandMaxTimes = 2;
    [Tooltip("每扩建一次，每日客流上下限各增加多少位。扩建同时给格子与客流，才有正回报")]
    public int expandGuestBonus = 2;

    [Header("空间（V2：大堂 9×9，二楼 9×9，后院 5×5，按区各自扩建）")]
    [Tooltip("大堂初始网格尺寸（9×9）；场景 GridSystem 与 InnConfig.asset 必须一致")]
    public Vector2Int gridSize = new Vector2Int(9, 9);
    [Tooltip("二楼初始网格尺寸（9×9）；运行时网格尺寸看 InnZoneManager.secondFloorSize")]
    public Vector2Int secondFloorGridSize = new Vector2Int(9, 9);
    [Tooltip("后院初始网格尺寸（5×5）；运行时网格尺寸看 InnZoneManager.courtyardSize")]
    public Vector2Int courtyardGridSize = new Vector2Int(5, 5);
    [Tooltip("每次扩建在 X/Z 方向各增加的格数（每区各自 +1 格，左下角不动）")]
    public int expandStep = 1;

    [Header("客人节奏")]
    [Tooltip("本镇每日客流下限。注意这是\"全镇\"的口径：对街会先分走一部分，玩家实际到店通常少 1 位")]
    public int guestsPerDayMin = 6;
    [Tooltip("本镇每日客流上限（同上，分账前）")]
    public int guestsPerDayMax = 8;
    [Tooltip("相邻两位客人到达的间隔区间（秒），用于错峰")]
    public float spawnIntervalMin = 20f;
    public float spawnIntervalMax = 35f;

    [Header("对街对手（白日分流 + 第 20 周夜间反击）")]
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

    [Tooltip("第 16 周第二家对手。性格与悦来不同：起点低、基准份额低，但成长快、对声誉差更敏感")]
    public string rival2Name = "醉仙楼";
    public float rival2Reputation = 55f;
    public float rival2DailyGrowth = 1.8f;
    public float rival2StealBase = 0.03f;
    public float rival2StealPerPoint = 0.006f;

    [Tooltip("记仇系数：造谣被识破时自己掉的声誉 × 这个数。悦来/醉仙楼 1.0")]
    public float rivalGrudge = 1f;
    [Tooltip("每晚趁夜摸店的概率。守夜可挡；每晚最多一家得手")]
    public float rivalCounterChance = 0.12f;
    [Tooltip("醉仙楼的记仇系数")]
    public float rival2Grudge = 1f;
    [Tooltip("醉仙楼的夜间摸店概率")]
    public float rival2CounterChance = 0.18f;

    [Tooltip("第 20 周第三家：黑店型。声誉低但抢得凶、涨得快、最记仇、夜里还来摸店")]
    public string rival3Name = "黑风栈";
    public float rival3Reputation = 40f;
    public float rival3DailyGrowth = 2.4f;
    public float rival3StealBase = 0.09f;
    public float rival3StealPerPoint = 0.005f;
    [Tooltip("黑店的记仇系数：造谣被识破时声誉反噬 ×1.5")]
    public float rival3Grudge = 1.5f;
    [Tooltip("黑店的夜间摸店概率 0.35 —— 放着不管，夜里就别想安稳")]
    public float rival3CounterChance = 0.35f;

    [Header("菜谱研发（第 20 周）")]
    [Tooltip("研发秘制花雕鸡的银两成本。招牌菜要比偷来的菜强，代价必须真金白银")]
    public int signatureResearchSilver = 60;
    [Tooltip("研发招牌菜要额外备的酒")]
    public int signatureResearchWine = 2;
    [Tooltip("研发招牌菜要额外备的肉")]
    public int signatureResearchMeat = 2;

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
    [Tooltip("开局是否已经雇了厨子。关闭后厨房不自动出菜，只能按 K 手动做。开局的伙计算「店里的老人」，不收雇金，工钱照付")]
    public bool cookOnDutyAtStart = true;
    [Tooltip("厨房同时能排几单。排满了后来的客人这顿就吃不上（少一份餐饮收入、掉一点满意度）。" +
             "这是「出菜慢」唯一的真实代价 —— 不设上限的话做不完的单打烊也会全结，厨子快慢根本无所谓")]
    public int kitchenQueueLimit = 3;
    [Tooltip("厨房排满、客人没吃上时扣的满意度。比缺料轻：不是备货失误，只是来不及")]
    public float kitchenBusyPenalty = 2f;
    [Tooltip("打烊时厨房还剩的单，做到这个比例以上算「赶上了」（客人肯等，菜钱照收）；不到就算这顿白做。" +
             "0.6 = 做到六成才收钱。这是「等出菜」第一次有真金白银的代价")]
    public float kitchenLateDoneRatio = 0.6f;
    [Tooltip("打烊没赶上（做到六成以下）的单，每位扣的满意度。同时这单的菜钱不收 —— 满意度只是让玩家在下一天看见后果")]
    public float kitchenLatePenalty = 4f;
    [Tooltip("客人走完、厨房还有单时，打烊前等出菜的秒数（有厨子）。等得越短，「上慢菜 + 厨房跟不上」越容易真的丢单")]
    public float kitchenClosingWaitWithCook = 20f;
    [Tooltip("同上，没厨子时只等这么久 —— 留给玩家按 K 手动出锅的机会")]
    public float kitchenClosingWaitNoCook = 6f;

    [Header("客房标签（第 12 周）")]
    [Tooltip("掌柜在岗时，客人住上挂牌标签房的溢价（两）。这是「雇掌柜」的直接回报")]
    public int roomTagFeeBonus = 4;
    [Tooltip("住上想要的标签房时加的满意度")]
    public float roomTagMatchGain = 2f;
    [Tooltip("想要标签房却只住到普通房时扣的满意度（没掌柜时才会发生）")]
    public float roomTagMismatchPenalty = 5f;
    [Tooltip("开局是否已经雇了掌柜。关闭后客人先到先住、住不合心意掉满意度，标签房也卖不出溢价。开局的伙计算「店里的老人」，不收雇金，工钱照付")]
    public bool stewardOnDutyAtStart = false;

    [Header("满意度口碑（v1.1：满意度是当日服务分，每天回基准）")]
    [Tooltip("满意线：当日满意度 ≥ 该值算「口碑好」—— 每位入住多给赏钱，日结再加声誉")]
    public float satisfactionHighLine = 80f;
    [Tooltip("不满线：当日满意度 ≤ 该值算「口碑差」—— 日结扣声誉")]
    public float satisfactionLowLine = 40f;
    [Tooltip("口碑好时每位入住多给的赏钱（两）。与跑堂小费叠加，钱在接待当刻结")]
    public int satisfactionTip = 1;
    [Tooltip("日结「口碑好」额外加的声誉")]
    public int satisfactionHighRepBonus = 2;
    [Tooltip("日结「口碑差」额外扣的声誉")]
    public int satisfactionLowRepPenalty = 2;

    [Header("菜谱与客人（v1.1 方向七：合口味）")]
    [Tooltip("客人吃到自己势力偏爱的菜（Recipe.crowd == 客人势力）时，上桌加的当日满意度。家常菜（crowd = 无）不算")]
    public float tasteMatchGain = 2f;
    [Tooltip("合口味时上桌多给的赏钱（两）。与菜钱同一刻入账；打烊没赶上的单端不上桌，不给")]
    public int tasteMatchTip = 1;

    [Header("等级与钱庄（第 13 周）")]
    [Tooltip("钱庄日息（0.02 = 每天 2%）。欠款越多利息越重；付不出会滚进本金")]
    public float loanDailyRate = 0.02f;
    [Tooltip("账房面板里一次借/还的步长（两）")]
    public int loanStep = 100;

    [Header("雇工成本（第 15 周：雇金一次性，工钱按天预付）")]
    [Tooltip("店小二的雇金（两）。雇的时候连同当天工钱一起扣，所以第一次雇人比往后贵")]
    public int waiterHireCost = 15;
    [Tooltip("店小二的日薪（两）。他的产出是小费（waiterTip × 引路人数），日薪必须低于这个数，否则雇人纯亏")]
    public int waiterDailyWage = 6;
    [Tooltip("厨子的雇金（两）")]
    public int cookHireCost = 10;
    [Tooltip("厨子的日薪（两）。当前厨子只有「省得玩家自己按 K」的价值，没有现金产出，所以定得最低")]
    public int cookDailyWage = 4;
    [Tooltip("掌柜的雇金（两）")]
    public int stewardHireCost = 25;
    [Tooltip("掌柜的日薪（两）。他的产出是标签房溢价（roomTagFeeBonus × 匹配人数），摆对房子约 +17 两/日")]
    public int stewardDailyWage = 8;
    [Tooltip("说书人的雇金（两）。他不干活，只在大堂开讲：声望、文人客、江湖传闻三件事，前提是有茶座（2 个餐位）")]
    public int storytellerHireCost = 20;
    [Tooltip("说书人的日薪（两）。产出是「每天多一位文人客」，但客人进得来还得住得下 —— " +
             "床位满的时候他招来的人白跑。仿真里满配 8 床时只有 +12 两/日毛，" +
             "所以按**最坏情况**定价（6 两，和店小二同级），不按「一位文人 38 两」定")]
    public int storytellerDailyWage = 6;
    [Tooltip("护院的雇金（两）。他站在门口压闹事：侠客饿着走人本来扣 5 点声誉，他在岗只扣 3 点")]
    public int guardHireCost = 8;
    [Tooltip("护院的日薪（两）。仿真里他值多少钱全看布局：缺兵器房又雇了掌柜时 +5.8 两/日，" +
             "标签房配齐后 -2 两/日（没闹事可压）。第 23 周由 3 降到 2：" +
             "他是五个岗位里唯一的**纯保险**，钱紧时第一个走，价格要贴着「白站一天」的心理线")]
    public int guardDailyWage = 2;

    [Header("招聘（第 15 周第 5 步：候选人每天天亮换一批）")]
    [Tooltip("1 级店每天来几位候选人。等级每高一级多 1 位，封顶 candidateMaxPoolSize")]
    public int candidateBasePoolSize = 3;
    [Tooltip("候选人数上限。伙计面板一屏最多放得下 5 行，别调大")]
    public int candidateMaxPoolSize = 5;
    [Tooltip("自带手艺折进雇金的折扣：0.8 = 比「先雇白身再请师傅」便宜两成，但要一次付清。" +
             "溢价按 InnStaffSkill.CostOf 的学费累加算，不另写一份价目表")]
    [Range(0f, 1f)]
    public float candidatePremiumRate = 0.8f;
    [Tooltip("声望到这条线，候选池才可能刷出带「入门」功夫的人")]
    public float candidateSkill1Reputation = 60f;
    [Tooltip("声望到这条线，候选池才可能刷出带「精通」功夫的人")]
    public float candidateSkill2Reputation = 85f;

    [Header("武功词条（第 15 周：请师傅教，一次性花费，不随雇人重置）")]
    [Tooltip("轻功学到「入门」的花费（两）。效果是跑堂移速倍率。" +
             "第 23 周由 20 降到 12：正常日客流下跑堂不是瓶颈（同屏只有 2–4 位、到店间隔 20–35 秒），" +
             "这门功夫买的是高峰抗压，不该按日均收益定价")]
    public int qinggongCost1 = 12;
    [Tooltip("轻功学到「精通」的花费（两）。第 23 周由 45 降到 24，理由同上")]
    public int qinggongCost2 = 24;
    [Tooltip("刀法学到「入门」的花费（两）。效果是厨房出菜速度加成。" +
             "第 23 周由 15 降到 9：厨房队列峰值只有 1 单、上限 3 从不满，刀法只在高客流日显形")]
    public int daofaCost1 = 9;
    [Tooltip("刀法学到「精通」的花费（两）。第 23 周由 35 降到 18，理由同上")]
    public int daofaCost2 = 18;
    [Tooltip("轻功「入门」的移速倍率（1 = 不加速）。乘在 waiterSpeed 上")]
    public float qinggongSpeedMul1 = 1.3f;
    [Tooltip("轻功「精通」的移速倍率")]
    public float qinggongSpeedMul2 = 1.6f;
    [Tooltip("刀法「入门」给厨房的出菜速度加成（加在 1.6 的基速上）")]
    public float daofaSpeedBonus1 = 0.4f;
    [Tooltip("刀法「精通」给厨房的出菜速度加成")]
    public float daofaSpeedBonus2 = 0.8f;

    [Header("店小二（第 9 周，H 键雇佣/解雇）")]
    [Tooltip("开局是否已经有店小二。开局的伙计算「店里的老人」，**不收雇金**，但工钱照付")]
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
