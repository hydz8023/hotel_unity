using System;

/// <summary>正邪档位（第 17 周第 4 步）。和「势力好感」不是一回事：好感是四本账，正邪是全店的一杆秤。</summary>
public enum InnAlignmentTier
{
    Wicked = -1,    // 邪道：邪派客人更愿上门，正派敬而远之
    Neutral = 0,
    Just = 1        // 侠义：正派客人更愿上门，邪派绕着走
}

/// <summary>
/// 正邪声望（纯 C#，不引用 UnityEngine）。
///
/// 口径：−100 ~ +100，开局 0（不站队）。
/// 只从事件选项改（<see cref="InnEventCatalog"/> 的 alignmentDelta），接待客人不改 ——
/// 否则接待量一多就自动变成「正派」，玩家什么都没选却站了队。
///
/// 它不直接给钱：回报走两条链 —— ① 改势力抽客权重 ② 踢馆时决定有没有人帮腔。
/// </summary>
public sealed class InnAlignment
{
    public const int Min = -100;
    public const int Max = 100;
    public const int JustThreshold = 35;

    /// <summary>
    /// 邪道线。**这条是正邪秤，不是势力好感的「敌对」线**（后者在 <see cref="InnFavor.HostileAt"/>）。
    /// 第 23 周核对时差点改错对象：仿真里「专压一派走不到 −35」说的是势力好感，
    /// 而结局判定用的正是这里 —— 它由事件选项逐点累积，正常一局能走到，不动。
    /// </summary>
    public const int WickedThreshold = -35;

    private int value;

    public int Value => value;

    public InnAlignmentTier Tier => value >= JustThreshold ? InnAlignmentTier.Just
        : value <= WickedThreshold ? InnAlignmentTier.Wicked
        : InnAlignmentTier.Neutral;

    public void Reset() => value = 0;

    public void Set(int raw) => value = Clamp(raw);

    /// <summary>返回实际改动量（顶到 ±100 时不足额），日结回声只报真正到账的数。</summary>
    public int Add(int delta)
    {
        int before = value;
        value = Clamp(value + delta);
        return value - before;
    }

    public static int Clamp(int raw) => raw < Min ? Min : raw > Max ? Max : raw;

    /// <summary>
    /// 抽客权重倍率：正邪只动正派与邪派，朝廷/商帮/无门无派不受影响。
    /// 幅度刻意压在 ±20% —— 第 14 周已经证明「敌对不来」这种硬规则才是有力量的，
    /// 正邪若也做成 0/2 倍，玩家会被选项锁死在单一客池里。
    /// </summary>
    public static float WeightMultiplier(GuestFaction faction, InnAlignmentTier tier)
    {
        switch (faction)
        {
            case GuestFaction.Orthodox:
                return tier == InnAlignmentTier.Just ? 1.2f
                    : tier == InnAlignmentTier.Wicked ? 0.8f : 1f;
            case GuestFaction.Evil:
                return tier == InnAlignmentTier.Wicked ? 1.2f
                    : tier == InnAlignmentTier.Just ? 0.8f : 1f;
            default:
                return 1f;
        }
    }

    public static string TierName(InnAlignmentTier tier)
    {
        switch (tier)
        {
            case InnAlignmentTier.Just: return "侠义名头";
            case InnAlignmentTier.Wicked: return "邪道名声";
            default: return "不偏不倚";
        }
    }

    public string Describe() => $"{TierName(Tier)}（{Signed(value)}）";

    /// <summary>ASCII 正负号：美术字体不一定有 U+2212。</summary>
    public static string Signed(int amount) => amount > 0 ? "+" + amount : amount.ToString();
}
