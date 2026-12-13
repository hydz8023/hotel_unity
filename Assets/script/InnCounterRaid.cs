using System.Globalization;

/// <summary>
/// 对手夜间反击的结果（v1.0 第 20 周第 1 步）。纯数据，不碰 Unity。
/// 三种结果：这一夜没来（None）、被守夜挡下（Blocked）、摸进后厨抄走一道菜（Stolen）。
/// </summary>
public enum InnRaidOutcome
{
    None = 0,
    Blocked = 1,
    Stolen = 2
}

/// <summary>一次反击结算。声誉损益只有玩家一侧；对手声誉由导演单独 +1（抄到菜后胆子变大）。</summary>
public readonly struct InnCounterRaidResult
{
    public readonly InnRaidOutcome outcome;
    public readonly int attackerIndex;
    public readonly float chance;
    public readonly float roll;
    public readonly int selfRepDelta;

    public InnCounterRaidResult(InnRaidOutcome outcome, int attackerIndex,
                                float chance, float roll, int selfRepDelta)
    {
        this.outcome = outcome;
        this.attackerIndex = attackerIndex;
        this.chance = chance;
        this.roll = roll;
        this.selfRepDelta = selfRepDelta;
    }

    /// <summary>是否要在次日风闻里出预警。只有真被偷才出，挡下和没来都不惊动玩家。</summary>
    public bool NeedsWarning => outcome == InnRaidOutcome.Stolen;
}

/// <summary>
/// 对手夜间反击的判定真源（第 20 周）。
///
/// 为什么放在夜里而不放白天：白日分流已经在 <see cref="InnRivals"/> 里按声誉算过了，
/// 再加一层「对手偷菜」会把经济表全推翻。夜里只扣声誉（软成本）与一道菜的"泄密"，
/// 不动银两 —— 与玩家夜行动「失败不罚款」对称。
///
/// 守夜必挡：玩家花掉唯一一点在家里守着，就不该还被掷骰子偷走东西。
/// 反击每晚最多一家（导演按对手顺序掷，命中即停），否则三家一起上玩家永远守不住。
/// </summary>
public static class InnCounterRaid
{
    /// <summary>次日风闻预警的固定 id。发布后不改 id，否则老玩家的已读记录会错位。</summary>
    public const string TheftWarningRumorId = "night_theft";

    /// <summary>对手性格里的原始反击率，夹到 0–1。守夜不是改这个数，而是在结算时拦下结果。</summary>
    public static float ChanceFor(float counterChance)
    {
        float v = counterChance;
        return v < 0f ? 0f : (v > 1f ? 1f : v);
    }

    /// <summary>
    /// 结算一次反击。roll ∈ [0,1) 由调用方注入，自检可复现。
    /// 先掷「对手今夜来不来」，再判守夜 —— 守夜挡下时也要知道本来会不会来，
    /// 面板才能写「挡下一次摸店」而不是含糊的「今夜平安」。
    /// 被偷的声誉损失沿用玩家偷菜失败的区间（2–3），两边一个尺度。
    /// </summary>
    public static InnCounterRaidResult Resolve(
        int attackerIndex, float counterChance, bool guarded, float roll, float repRoll)
    {
        float chance = ChanceFor(counterChance);
        if (chance <= 0f || roll >= chance)
        {
            return new InnCounterRaidResult(InnRaidOutcome.None, attackerIndex, chance, roll, 0);
        }
        if (guarded)
        {
            return new InnCounterRaidResult(InnRaidOutcome.Blocked, attackerIndex, chance, roll, 0);
        }

        int loss = InnNightActionRules.SelfReputationLoss(InnNightActionType.StealRecipe, repRoll);
        return new InnCounterRaidResult(InnRaidOutcome.Stolen, attackerIndex, chance, roll, -loss);
    }

    /// <summary>面板/提示用的一行，不散落在 UI 里拼。</summary>
    public static string Describe(InnCounterRaidResult result, string rivalName, bool showRoll)
    {
        string chance = InnNightActionRules.ChanceText(result.chance);
        switch (result.outcome)
        {
            case InnRaidOutcome.Stolen:
                return $"{rivalName}趁夜摸进后厨，抄走一道菜；声誉 {result.selfRepDelta}（反击 {chance}）";
            case InnRaidOutcome.Blocked:
                return $"守夜挡下{rivalName}的摸店（反击 {chance}）";
            default:
                return showRoll ? $"今夜对街没有动静（反击 {chance}）" : string.Empty;
        }
    }

    /// <summary>存档里不需要存「今夜会不会来」：反击在 BeginNight 掷，睡觉时结算，F8 直接清零。</summary>
    public static string PercentText(float chance)
    {
        return (chance * 100f).ToString("0", CultureInfo.InvariantCulture) + "%";
    }
}
