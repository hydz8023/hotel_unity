/// <summary>
/// 江湖势力（对应 idear §4.14 的四势力）。
/// v0.3 阶段一：客人只带这个标签做**展示**（头顶气泡 / HUD / 日结），不参与任何数值判定；
/// 好感度与势力联动留到 v0.5 第 14 周。
/// </summary>
public enum GuestFaction
{
    None = 0,       // 无门无派（普通旅人、流民）
    Orthodox = 1,   // 正派：书院、名门
    Evil = 2,       // 邪派：江湖游侠、旁门
    Court = 3,      // 朝廷：官差、驿丞
    Guild = 4       // 商帮：镖师、行商
}

/// <summary>
/// 势力的展示层映射（纯静态，无 Unity 依赖，自检可直接断言）。
/// 显示名与颜色集中在这里，避免气泡、HUD、日结各写一套。
/// </summary>
public static class GuestFactionInfo
{
    /// <summary>枚举值总数，用于自检遍历。</summary>
    public const int Count = 5;

    /// <summary>势力显示名；越界值回退为「无门无派」，绝不抛异常（数据脏了也不该崩游戏）。</summary>
    public static string DisplayName(GuestFaction faction)
    {
        switch (faction)
        {
            case GuestFaction.Orthodox: return "正派";
            case GuestFaction.Evil: return "邪派";
            case GuestFaction.Court: return "朝廷";
            case GuestFaction.Guild: return "商帮";
            default: return "无门无派";
        }
    }

    /// <summary>是否是需要标势力的客人（None 表示不标，气泡里省掉这一段）。</summary>
    public static bool HasFaction(GuestFaction faction)
    {
        return faction != GuestFaction.None && IsDefined(faction);
    }

    /// <summary>枚举是否有定义（防手改资产塞进越界整数）。</summary>
    public static bool IsDefined(GuestFaction faction)
    {
        return (int)faction >= (int)GuestFaction.None && (int)faction < Count;
    }

    /// <summary>
    /// 势力配色（RGB，0–1）：正派青、邪派紫红、朝廷金、商帮橙、无门派灰蓝。
    /// 只给气泡的角标 / HUD 前缀用，不用于客人身体颜色（身体色仍按需求标签）。
    /// </summary>
    public static void ColorOf(GuestFaction faction, out float r, out float g, out float b)
    {
        switch (faction)
        {
            case GuestFaction.Orthodox: r = 0.45f; g = 0.85f; b = 0.72f; return;
            case GuestFaction.Evil: r = 0.86f; g = 0.45f; b = 0.78f; return;
            case GuestFaction.Court: r = 0.95f; g = 0.80f; b = 0.42f; return;
            case GuestFaction.Guild: r = 0.95f; g = 0.62f; b = 0.38f; return;
            default: r = 0.62f; g = 0.70f; b = 0.80f; return;
        }
    }
}
