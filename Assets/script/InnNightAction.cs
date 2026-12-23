using System;
using System.Globalization;

/// <summary>
/// 夜间行动类型（v1.0 第 19 周）。三种行动都用同一套「选目标 → 掷成功率 → 结算后果」流程，
/// 差别只在参数表 —— 这样面板不需要为每种行动写一套判定，自检也能只盯一个函数。
/// </summary>
public enum InnNightActionType
{
    /// <summary>派会轻功/刀法的人去对街偷一道菜谱，成功后在自家菜单里多一道可上架的副本菜。</summary>
    StealRecipe = 0,

    /// <summary>让说书人在镇上放话，成功压低对手声誉；被识破则自己掉声誉（反噬）。</summary>
    SpreadRumor = 1,

    /// <summary>不出去，守着店。必然成功，具体收益由第 2 步的行动点/防御流程兑现。</summary>
    GuardNight = 2,

    /// <summary>
    /// 收买（v1.1 方向二）：花银两打点对街伙计散风，必成、不反噬、不惹警觉，对手声誉按表压。
    /// 与造谣的区别：造谣免费但吃概率与反噬，收买花现钱买确定性 —— 也是把对手压到关门的稳定手段。
    /// </summary>
    Bribe = 3
}

/// <summary>
/// 行动的执行人。数值刻意与 <see cref="InnStaffRole"/> 对齐（0 跑堂 / 3 说书 / 4 护院），
/// 但这里不引用那个类型 —— 本文件要在离线 net6 自检里单独编译，不拖整个玩法程序集进来。
/// 第 3 步接员工时做一次显式转换并断言值相等。
/// </summary>
public enum InnNightActor
{
    /// <summary>任意在岗员工都能去（守夜不需要人）。</summary>
    Any = -1,
    Waiter = 0,
    Cook = 1,
    Steward = 2,
    Storyteller = 3,
    Guard = 4
}

/// <summary>
/// 一行夜间行动参数。纯数据、只读，离线自检与仿真都能直接读。
///
/// 口径（对应 doc/v1.0-plan.md 第四节）：
/// - 失败**不罚款**：只扣自己的声誉，对手警觉一天（次日偷同一家成功率减半）。
/// - 成功率**硬上限 75%**，硬下限 5% —— 下限是为了不让高声誉对手变成「永远偷不到」的死分支。
/// - 声誉差只影响偷菜；造谣看说书人本事；守夜必然成功，不受任何参数影响。
/// </summary>
public readonly struct InnNightActionInfo
{
    public readonly InnNightActionType type;
    public readonly string id;
    public readonly string name;
    public readonly string description;

    /// <summary>每次行动消耗的行动点（第 2 步用）。目前三种都是 1。</summary>
    public readonly int pointCost;

    /// <summary>执行人要求：Any = 任意在岗员工；守夜也是 Any（不需要人）。</summary>
    public readonly InnNightActor actor;

    public readonly float baseChance;

    /// <summary>每级技能的成功率加成（轻功/刀法/说书，按行动不同）。</summary>
    public readonly float skillBonusPerLevel;

    /// <summary>每 10 点声誉差改变的成功率：对手声誉高 → 更难。</summary>
    public readonly float chancePerReputationStep;

    public readonly float minChance;
    public readonly float maxChance;

    /// <summary>失败时自己掉的声誉（正数，结算时取负）。失败绝不扣银两。</summary>
    public readonly int selfRepLossMin;
    public readonly int selfRepLossMax;

    /// <summary>成功时对手掉的声誉（正数，结算时取负）。</summary>
    public readonly int rivalRepLossOnSuccess;

    public InnNightActionInfo(
        InnNightActionType type, string id, string name, string description,
        int pointCost, InnNightActor actor, float baseChance, float skillBonusPerLevel,
        float chancePerReputationStep, float minChance, float maxChance,
        int selfRepLossMin, int selfRepLossMax, int rivalRepLossOnSuccess)
    {
        this.type = type;
        this.id = id;
        this.name = name;
        this.description = description;
        this.pointCost = pointCost;
        this.actor = actor;
        this.baseChance = baseChance;
        this.skillBonusPerLevel = skillBonusPerLevel;
        this.chancePerReputationStep = chancePerReputationStep;
        this.minChance = minChance;
        this.maxChance = maxChance;
        this.selfRepLossMin = selfRepLossMin;
        this.selfRepLossMax = selfRepLossMax;
        this.rivalRepLossOnSuccess = rivalRepLossOnSuccess;
    }
}

/// <summary>
/// 夜间行动表。数值只有这一处，面板/导演/仿真都读它 ——
/// 「成功率写死在按钮上」是这类系统最常见的漂移源。
/// </summary>
public static class InnNightActionCatalog
{
    public const string StealRecipeId = "night_steal_recipe";
    public const string SpreadRumorId = "night_spread_rumor";
    public const string GuardNightId = "night_guard";
    public const string BribeId = "night_bribe";

    /// <summary>收买一次的银两成本（两）。在导演层扣（不走成功/失败），钱不够时行动直接被拒、不扣点。</summary>
    public const int BribeCost = 12;

    /// <summary>声誉差换算步长：每 10 点声誉差改变 chancePerReputationStep。</summary>
    public const float ReputationStep = 10f;

    /// <summary>警觉：次日偷同一家成功率减半。持续天数见 <see cref="AlertDays"/>。</summary>
    public const float AlertChanceMultiplier = 0.5f;
    public const int AlertDays = 1;

    /// <summary>全局硬上下限。任何行动、任何加成都不许越界。</summary>
    public const float HardMaxChance = 0.75f;
    public const float HardMinChance = 0.05f;

    /// <summary>技能等级上限，与 InnStaffSkill.MaxLevel 一致；这里单独写是为了离线自检自包含。</summary>
    public const int MaxSkillLevel = 2;

    /// <summary>副本菜售价系数：偷来的菜比原价便宜一点，避免「偷」彻底替代研发。</summary>
    public const float StolenRecipePriceFactor = 0.9f;

    /// <summary>副本菜被点权重：来源可疑，客人点得比自家菜少两成。</summary>
    public const float StolenRecipeWeightFactor = 0.8f;

    private static readonly InnNightActionInfo[] All =
    {
        new InnNightActionInfo(
            InnNightActionType.StealRecipe, StealRecipeId, "偷菜谱",
            "派会轻功或刀法的伙计溜进对街后厨，偷一道菜谱回来。",
            1, InnNightActor.Any,
            0.35f,       // 基础 35%
            0.10f,       // 每级技能 +10%（轻功取轻功等级，护院取刀法等级）
            0.06f,       // 对手每高 10 点声誉 −6%
            0.05f, 0.75f,
            2, 3,        // 失败：声誉 −2~−3，不罚银两
            0),
        new InnNightActionInfo(
            InnNightActionType.SpreadRumor, SpreadRumorId, "说书造谣",
            "让说书人在茶摊放话，坏对街的名声。被识破会反噬自己。",
            1, InnNightActor.Storyteller,
            0.45f,       // 基础 45%
            0.08f,       // 说书人每级 +8%
            0f,          // 声誉差不影响造谣（那是「偷」的防守难度）
            0.05f, 0.75f,
            3, 5,        // 反噬：声誉 −3~−5
            5),          // 成功：对手声誉 −5
        new InnNightActionInfo(
            InnNightActionType.GuardNight, GuardNightId, "守夜",
            "哪儿也不去，守着自己的店。今夜不会有人来偷你的菜谱。",
            1, InnNightActor.Any,
            1f, 0f, 0f, 1f, 1f,
            0, 0, 0),
        new InnNightActionInfo(
            InnNightActionType.Bribe, BribeId, "收买",
            "使银子打点对街的伙计散风，必成、不反噬、不惹警觉，但要现钱。",
            1, InnNightActor.Any,
            1f, 0f, 0f, 1f, 1f,   // 必成（Chance 提前返回 1，不吃声誉差/警觉/上下限）
            0, 0,                  // 不反噬（失败这条路不存在）
            6)                     // 成功：对手声誉 −6（约 2.4% 份额，12 两要压几天才回本 —— 终局是把它压关门）
    };

    public static int Count => All.Length;

    public static InnNightActionInfo At(int index)
    {
        return index >= 0 && index < All.Length ? All[index] : All[0];
    }

    public static InnNightActionInfo Get(InnNightActionType type)
    {
        return At((int)type);
    }

    public static InnNightActionInfo Get(string id)
    {
        for (int i = 0; i < All.Length; i++)
        {
            if (All[i].id == id)
            {
                return All[i];
            }
        }
        return All[0];
    }

    /// <summary>存档里的 int 读出行动类型；脏值兜到偷菜，不让改坏的值变出一种不存在的行动。</summary>
    public static InnNightActionType FromValue(int value)
    {
        return value == (int)InnNightActionType.SpreadRumor ? InnNightActionType.SpreadRumor
            : value == (int)InnNightActionType.GuardNight ? InnNightActionType.GuardNight
            : value == (int)InnNightActionType.Bribe ? InnNightActionType.Bribe
            : InnNightActionType.StealRecipe;
    }
}

/// <summary>
/// 夜间判定的唯一真源：成功率、声誉损益、警觉换算都是纯函数。
/// 不碰 PlayerPrefs、不碰随机数、不读场景状态 —— 面板只把算好的参数传进来。
/// </summary>
public static class InnNightActionRules
{
    /// <summary>
    /// 成功率。技能上限锁在 <see cref="InnNightActionCatalog.MaxSkillLevel"/>，
    /// 声誉差只作用于偷菜，警觉只对当夜生效，最后统一夹到硬上下限。
    /// </summary>
    public static float Chance(
        InnNightActionType type,
        int skillLevel,
        float playerReputation,
        float rivalReputation,
        bool rivalAlerted)
    {
        InnNightActionInfo info = InnNightActionCatalog.Get(type);
        if (type == InnNightActionType.GuardNight || type == InnNightActionType.Bribe)
        {
            return 1f;   // 守夜/收买必成：别让声誉差、警觉或 75% 上限把「必成」变成掷骰子
        }

        int level = Math.Max(0, Math.Min(InnNightActionCatalog.MaxSkillLevel, skillLevel));
        float reputationDiff = rivalReputation - playerReputation;
        float chance = info.baseChance
            + level * info.skillBonusPerLevel
            - (reputationDiff / InnNightActionCatalog.ReputationStep) * info.chancePerReputationStep;

        if (rivalAlerted && type == InnNightActionType.StealRecipe)
        {
            chance *= InnNightActionCatalog.AlertChanceMultiplier;
        }

        return Clamp(chance, info.minChance, info.maxChance);
    }

    /// <summary>
    /// 院子夜防封顶（Phase 5）：灯笼 +10%、狗窝 +15%，再多也不超过 25 个百分点。
    /// 加成是「压对手夜里摸店的成功率」，不是改对手性格表 —— 对手面板仍读 EffectiveCounterChance。
    /// </summary>
    public const float YardGuardMaxBonus = 0.25f;

    /// <summary>
    /// 对手夜里来摸店的最终概率（Phase 5 唯一判定口）：对手反击率减去院子夜防加成，
    /// 夹在硬下限 5% 与硬上限 75%；对手本来就不来（≤0）时给多少加成都还是 0。
    /// 院子空着时 <paramref name="yardGuardBonus"/> = 0，结果与原值完全一致（不影响现状数值）。
    /// </summary>
    public static float RaidChance(float counterChance, float yardGuardBonus)
    {
        float chance = counterChance <= 0f ? 0f : (counterChance >= 1f ? 1f : counterChance);
        if (chance <= 0f)
        {
            return 0f;
        }

        float bonus = yardGuardBonus < 0f ? 0f
            : (yardGuardBonus > YardGuardMaxBonus ? YardGuardMaxBonus : yardGuardBonus);
        return Clamp(chance - bonus, InnNightActionCatalog.HardMinChance, InnNightActionCatalog.HardMaxChance);
    }

    /// <summary>失败时自己掉的声誉量（正数）。roll ∈ [0,1]，线性映射到表里的 min~max。</summary>
    public static int SelfReputationLoss(InnNightActionType type, float roll)
    {
        InnNightActionInfo info = InnNightActionCatalog.Get(type);
        float t = roll <= 0f ? 0f : roll >= 1f ? 1f : roll;
        return info.selfRepLossMin
            + (int)Math.Round((info.selfRepLossMax - info.selfRepLossMin) * t, MidpointRounding.AwayFromZero);
    }

    /// <summary>成功时对手掉的声誉量（正数）。</summary>
    public static int RivalReputationLoss(InnNightActionType type)
    {
        return InnNightActionCatalog.Get(type).rivalRepLossOnSuccess;
    }

    /// <summary>面板用：把 0~1 的成功率写成「N%」，不做写死的文案。</summary>
    public static string ChanceText(float chance)
    {
        // +1e-4 抵消 float32 乘法误差：0.355f×100 实际是 35.499998，否则半进一会被误判成 35
        int percent = (int)Math.Round(Clamp01(chance) * 100f + 1e-4f, MidpointRounding.AwayFromZero);
        return percent.ToString(CultureInfo.InvariantCulture) + "%";
    }

    private static float Clamp(float value, float min, float max)
    {
        float hardMin = Math.Max(min, InnNightActionCatalog.HardMinChance);
        float hardMax = Math.Min(max, InnNightActionCatalog.HardMaxChance);
        return Math.Max(hardMin, Math.Min(hardMax, value));
    }

    private static float Clamp01(float value)
    {
        return Math.Max(0f, Math.Min(1f, value));
    }
}
