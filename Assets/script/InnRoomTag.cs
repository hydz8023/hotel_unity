using System;

/// <summary>
/// 房间标签（第 12 周）。与 <see cref="FurnitureTag"/> 分开：
/// FurnitureTag 是「这件家具能干什么」，RoomTag 是「这间房卖什么」。
/// 一间房由**家具组合**检测出候选标签，再由玩家**挂牌**选定其中一个对外出售。
///
/// 位标志：检测结果可能是多个标签的组合，挂牌只能选其一（见 <see cref="InnRoomLayout"/>）。
/// </summary>
[Flags]
public enum RoomTag
{
    None = 0,
    Quiet = 1,      // 静修：屏风 + 远离入口 + 无嘈杂家具
    Weapon = 2,     // 兵器：兵器架 + 练武地毯
    Elegant = 4     // 雅室：花瓶 + 雕花床（高档床榻）
}

/// <summary>房型。v0.4 只做两档：通铺（木床）与地字房（雕花床）。</summary>
public enum RoomType
{
    Common = 0,     // 通铺：多客合住、便宜（本 demo 一床一位）
    Standard = 1    // 地字房：标准单间，床本身带房费加成
}

/// <summary>
/// 房间标签的展示层映射（纯静态，无 Unity 依赖）。
/// 显示名 / 达成条件 / 客人愿望文案集中在这里，避免面板、气泡、日结各写一套。
/// </summary>
public static class RoomTagInfo
{
    /// <summary>可挂牌的标签数量（不含 None）。自检按它遍历。</summary>
    public const int Count = 3;

    /// <summary>按序号取标签（None 之后依次 Quiet / Weapon / Elegant）。</summary>
    public static RoomTag At(int index)
    {
        switch (index)
        {
            case 0: return RoomTag.Quiet;
            case 1: return RoomTag.Weapon;
            case 2: return RoomTag.Elegant;
            default: return RoomTag.None;
        }
    }

    public static string DisplayName(RoomTag tag)
    {
        switch (tag)
        {
            case RoomTag.Quiet: return "静修";
            case RoomTag.Weapon: return "兵器";
            case RoomTag.Elegant: return "雅室";
            default: return "通衢";
        }
    }

    /// <summary>达成条件（面板与自检共用一句话）。</summary>
    public static string Requirement(RoomTag tag)
    {
        switch (tag)
        {
            case RoomTag.Quiet: return "屏风 + 床离入口 ≥4 格 + 房内无桌椅";
            case RoomTag.Weapon: return "兵器架 + 地毯";
            case RoomTag.Elegant: return "花瓶 + 雕花床";
            default: return "无需条件";
        }
    }

    /// <summary>客人头顶气泡里的愿望文案（「要静修房」）。</summary>
    public static string Wish(RoomTag tag)
    {
        return tag == RoomTag.None ? "有张床就行" : $"要{RoomTagInfo.DisplayName(tag)}房";
    }

    /// <summary>把检测结果拼成「静修·兵器」，空结果给「无」。</summary>
    public static string Describe(RoomTag mask)
    {
        if (mask == RoomTag.None)
        {
            return "无";
        }

        string text = string.Empty;
        for (int i = 0; i < Count; i++)
        {
            RoomTag tag = At(i);
            if ((mask & tag) == 0)
            {
                continue;
            }

            text = text.Length == 0 ? DisplayName(tag) : $"{text}·{DisplayName(tag)}";
        }

        return text;
    }

    public static string DisplayName(RoomType type)
    {
        return type == RoomType.Standard ? "地字房" : "通铺";
    }
}
