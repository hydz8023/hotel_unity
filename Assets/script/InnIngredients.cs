using System;

/// <summary>
/// 食材种类（第 11 周）。
/// <para>
/// 只有 4 种，刻意不做「鸡鸭鱼羊」那种细表：这一周要验证的是
/// 「**有没有料决定今天能卖什么**」，不是菜市场模拟。
/// 每种食材一个单价、一个每日到货量，采买/进货都走这里。
/// </para>
/// </summary>
public enum IngredientType
{
    Rice = 0,       // 米：最便宜的主食底
    Vegetable = 1,  // 菜
    Meat = 2,       // 肉：贵，好菜都要它
    Wine = 3        // 酒：调味兼卖点，醉鱼/花雕鸡
}

/// <summary>
/// 食材的展示层与价格（纯静态，无 Unity 依赖，自检可直接断言）。
/// 单价改了这里一处，采买、每日进货、日结成本全部跟着变。
/// </summary>
public static class IngredientInfo
{
    /// <summary>枚举值总数，自检遍历用。</summary>
    public const int Count = 4;

    /// <summary>越界值兜底显示，不抛异常（存档脏了也不该崩）。</summary>
    public static string DisplayName(IngredientType type)
    {
        switch (type)
        {
            case IngredientType.Rice: return "米";
            case IngredientType.Vegetable: return "菜";
            case IngredientType.Meat: return "肉";
            case IngredientType.Wine: return "酒";
            default: return "未知食材";
        }
    }

    /// <summary>采买单价（两/份）。肉最贵 —— 好菜的成本要能感觉出来。</summary>
    public static int UnitPrice(IngredientType type)
    {
        switch (type)
        {
            case IngredientType.Rice: return 1;
            case IngredientType.Vegetable: return 1;
            case IngredientType.Meat: return 3;
            case IngredientType.Wine: return 2;
            default: return 1;
        }
    }

    /// <summary>
    /// 每日开门自动到的货。**只给米和菜**：这两样是跑通基础菜单的底线，自动补上，
    /// 玩家不会一开局就卡在「没米下锅」。肉和酒故意不给 —— 卖贵菜就得自己去买，
    /// 于是「今天卖哪几道」和「要不要囤货」变成同一个决定。
    /// </summary>
    public static int DailyRestock(IngredientType type)
    {
        switch (type)
        {
            case IngredientType.Rice: return 10;
            case IngredientType.Vegetable: return 8;
            case IngredientType.Meat: return 0;
            case IngredientType.Wine: return 0;
            default: return 0;
        }
    }

    public static bool IsDefined(IngredientType type)
    {
        return (int)type >= 0 && (int)type < Count;
    }

    /// <summary>按枚举顺序列一遍，UI 与自检共用，避免各处手写数组漏一种。</summary>
    public static IngredientType[] All()
    {
        IngredientType[] all = new IngredientType[Count];
        for (int i = 0; i < Count; i++)
        {
            all[i] = (IngredientType)i;
        }

        return all;
    }

    /// <summary>「米 12 · 菜 8 · 肉 4 · 酒 2」这类一行摘要。</summary>
    public static string DescribeStock(Func<IngredientType, int> get)
    {
        if (get == null)
        {
            return string.Empty;
        }

        string text = string.Empty;
        for (int i = 0; i < Count; i++)
        {
            IngredientType type = (IngredientType)i;
            if (i > 0)
            {
                text += " · ";
            }

            text += $"{DisplayName(type)} {get(type)}";
        }

        return text;
    }
}
