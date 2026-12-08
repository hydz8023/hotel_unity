using System;

/// <summary>开档三档预设难度（v0.5 第 17 周）。默认「江湖掌柜」，和 v0.1–v0.4 的数值完全一致。</summary>
public enum InnDifficultyLevel
{
    Leisure = 0,
    Normal = 1,
    Hard = 2
}

/// <summary>
/// 一档难度的系数表。纯数据、纯 C#，离线自检与仿真都能直接读。
///
/// 口径（对应 idear §4.9.1）：
/// - 闲云野鹤：初始银两 +50%、日支出 −20%、客人耐心 +30%、负面事件后果 −40%、事件频率 −30%。
/// - 江湖掌柜：**全部系数 1**，是 v0.1–v0.4 所有仿真表的基准档，不能顺手改。
/// - 龙门客栈：初始银两 −30%、工资 +25%、挑剔客权重 +50%、负面事件后果 +40%、事件频率 +30%。
///
/// 刻意**没有**「收入倍率」这一项：调收入会让所有家具/菜/房费的回本天数同时漂移，
/// 第 9–16 周那张仿真表全部作废。高难度来自「钱更少、人更挑、事更多」，不是把账本整体打折。
/// </summary>
public readonly struct InnDifficultyTier
{
    public readonly InnDifficultyLevel level;
    public readonly string name;
    public readonly string summary;

    public readonly float startingSilverMul;
    public readonly float wageMul;
    public readonly float patienceMul;
    public readonly float pickyWeightBonus;
    public readonly float eventChanceMul;
    public readonly float eventSeverityMul;

    public InnDifficultyTier(
        InnDifficultyLevel level, string name, string summary,
        float startingSilverMul, float wageMul, float patienceMul,
        float pickyWeightBonus, float eventChanceMul, float eventSeverityMul)
    {
        this.level = level;
        this.name = name;
        this.summary = summary;
        this.startingSilverMul = startingSilverMul;
        this.wageMul = wageMul;
        this.patienceMul = patienceMul;
        this.pickyWeightBonus = pickyWeightBonus;
        this.eventChanceMul = eventChanceMul;
        this.eventSeverityMul = eventSeverityMul;
    }
}

/// <summary>
/// 难度系数表与纯函数换算。不引用 UnityEngine，不碰 PlayerPrefs ——
/// 持久化只在 UI 层（<see cref="InnDifficultyTable.Save"/> 的调用方）发生。
/// </summary>
public static class InnDifficultyTable
{
    public const string PrefsKey = "InnDifficulty";
    public const int NormalStartingSilver = 150;

    private static readonly InnDifficultyTier[] Tiers =
    {
        new InnDifficultyTier(
            InnDifficultyLevel.Leisure, "闲云野鹤",
            "银两宽裕、工钱少、客人有耐心；适合先学摆家具。",
            1.5f, 0.8f, 1.3f, 0f, 0.7f, 0.6f),
        new InnDifficultyTier(
            InnDifficultyLevel.Normal, "江湖掌柜",
            "标准账本。第 9–16 周所有仿真数值都按这一档量。",
            1f, 1f, 1f, 0f, 1f, 1f),
        new InnDifficultyTier(
            InnDifficultyLevel.Hard, "龙门客栈",
            "本钱薄、工钱重、客人挑、事件狠；先摆对房再雇人。",
            0.7f, 1.25f, 0.9f, 0.5f, 1.3f, 1.4f)
    };

    public static int Count => Tiers.Length;

    public static InnDifficultyTier Get(InnDifficultyLevel level)
    {
        int index = (int)level;
        return index >= 0 && index < Tiers.Length ? Tiers[index] : Tiers[1];
    }

    public static InnDifficultyTier At(int index)
    {
        return index >= 0 && index < Tiers.Length ? Tiers[index] : Tiers[1];
    }

    /// <summary>存档里的 int 读出档位；脏值兜到「江湖掌柜」，不让旧档/改坏的值变出第五档。</summary>
    public static InnDifficultyLevel FromValue(int value)
    {
        return value == (int)InnDifficultyLevel.Leisure ? InnDifficultyLevel.Leisure
            : value == (int)InnDifficultyLevel.Hard ? InnDifficultyLevel.Hard
            : InnDifficultyLevel.Normal;
    }

    public static int ToValue(InnDifficultyLevel level)
    {
        return (int)Get(level).level;
    }

    /// <summary>初始银两。四舍五入到整数，不产生 225.00001 这种数。</summary>
    public static int StartingSilver(int baseSilver, InnDifficultyTier tier)
    {
        return (int)Math.Round(baseSilver * tier.startingSilverMul, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// 工资倍率只作用在**日薪**，不作用雇金。
    /// 雇金是一次性投资（和家具同性质），乘了会让「今天多雇一人」在高压档直接不可能，
    /// 那不是取舍，是关门。
    /// </summary>
    public static int Wage(int baseWage, InnDifficultyTier tier)
    {
        return Wage(baseWage, tier.wageMul);
    }

    /// <summary>直接给倍率的重载：工资表与离线自检不必先造一个 tier。</summary>
    public static int Wage(int baseWage, float multiplier)
    {
        return (int)Math.Ceiling(baseWage * multiplier);
    }

    public static float Patience(float baseSeconds, InnDifficultyTier tier)
    {
        return Math.Max(1f, baseSeconds * tier.patienceMul);
    }

    /// <summary>挑剔客权重：想要标签房的客人在高压档更容易抽到；倍率只加在「挑」的那部分上。</summary>
    public static float GuestWeight(float baseWeight, bool picky, InnDifficultyTier tier)
    {
        if (baseWeight <= 0f)
        {
            return 0f;   // 敌对势力恒 0，不能靠难度加成复活（第 14 周硬规则）
        }

        return picky ? baseWeight * (1f + tier.pickyWeightBonus) : baseWeight;
    }

    /// <summary>事件触发率：闲云档少出事，龙门档多出事；永远夹在 0–1。</summary>
    public static float Chance(float baseChance, InnDifficultyTier tier)
    {
        return Math.Max(0f, Math.Min(1f, baseChance * tier.eventChanceMul));
    }

    /// <summary>
    /// 事件后果倍率：只放大**负数**（罚钱、扣声誉、扣好感），奖励不放大 ——
    /// 「负面事件惩罚加重」是策划原话，把奖励一起乘会让高难反而更好过。
    /// </summary>
    public static int Severity(int baseAmount, InnDifficultyTier tier)
    {
        return baseAmount >= 0 ? baseAmount
            : -Math.Max(1, (int)Math.Round(-baseAmount * tier.eventSeverityMul, MidpointRounding.AwayFromZero));
    }

    public static float Severity(float baseAmount, InnDifficultyTier tier)
    {
        return baseAmount >= 0f ? baseAmount : -Math.Max(0.1f, -baseAmount * tier.eventSeverityMul);
    }
}
