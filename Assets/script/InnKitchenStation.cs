using System.Text;

/// <summary>
/// 后厨工位（Phase 5）：家具决定能做哪一档菜。
/// <para>
/// 土灶（stove_01）能开火做 3 道家常；大灶（stove_02）覆盖土灶并解锁 3 道硬菜；
/// 蒸笼（steamer_01）只做蒸菜；烤炉（grill_01）能顶替大灶做炭火烤肉。
/// 只有**后院**里的设备算数（导演按分区挑出来拼成掩码）。
/// </para>
/// 顺序即序列化值（FurnitureData.kitchenStation 存的就是这个枚举值），只能追加到末尾。
/// </summary>
public enum KitchenStation
{
    None = 0,
    Stove = 1,      // 土灶
    BigStove = 2,   // 大灶
    Steamer = 3,    // 蒸笼
    Grill = 4       // 烤炉
}

/// <summary>
/// 「设备 → 可做菜谱」的唯一判定（Phase 5）。纯 C#，自检与导演/菜单共用；
/// 不读场景 —— 导演把后院家具的工位拼成掩码传进来。
/// </summary>
public static class KitchenStationRules
{
    public const int MaskStove = 1 << 0;
    public const int MaskBigStove = 1 << 1;
    public const int MaskSteamer = 1 << 2;
    public const int MaskGrill = 1 << 3;

    /// <summary>能开火的设备（土灶/大灶/烤炉都算）。</summary>
    public const int FireMask = MaskStove | MaskBigStove | MaskGrill;

    public static int MaskOf(KitchenStation station)
    {
        switch (station)
        {
            case KitchenStation.Stove: return MaskStove;
            case KitchenStation.BigStove: return MaskBigStove;
            case KitchenStation.Steamer: return MaskSteamer;
            case KitchenStation.Grill: return MaskGrill;
            default: return 0;
        }
    }

    public static string Name(KitchenStation station)
    {
        switch (station)
        {
            case KitchenStation.Stove: return "土灶";
            case KitchenStation.BigStove: return "大灶";
            case KitchenStation.Steamer: return "蒸笼";
            case KitchenStation.Grill: return "烤炉";
            default: return string.Empty;
        }
    }

    /// <summary>某个工位在给定掩码下够不够用：土灶档是「任意明火」，大灶只认大灶，蒸笼/烤炉各自认。</summary>
    public static bool Has(KitchenStation station, int presentMask)
    {
        switch (station)
        {
            case KitchenStation.None: return true;
            case KitchenStation.Stove: return (presentMask & FireMask) != 0;
            case KitchenStation.BigStove: return (presentMask & MaskBigStove) != 0;
            case KitchenStation.Steamer: return (presentMask & MaskSteamer) != 0;
            case KitchenStation.Grill: return (presentMask & MaskGrill) != 0;
            default: return false;
        }
    }

    /// <summary>这道菜在当前设备下能不能做。requiredStation=None（动态菜/招牌/副本）恒为真。</summary>
    public static bool Satisfied(KitchenStation required, KitchenStation alternate, int presentMask)
    {
        if (required == KitchenStation.None)
        {
            return true;
        }

        if (Has(required, presentMask))
        {
            return true;
        }

        return alternate != KitchenStation.None && Has(alternate, presentMask);
    }

    public static bool Satisfied(Recipe recipe, int presentMask)
    {
        return recipe == null || Satisfied(recipe.requiredStation, recipe.alternateStation, presentMask);
    }

    /// <summary>面板上写「需 大灶」；有替代设备写「需 大灶 或 烤炉」。无需设备的菜返回空串。</summary>
    public static string Hint(KitchenStation required, KitchenStation alternate)
    {
        if (required == KitchenStation.None)
        {
            return string.Empty;
        }

        string need = "需 " + Name(required);
        if (alternate != KitchenStation.None)
        {
            need += " 或 " + Name(alternate);
        }

        return need;
    }

    /// <summary>「土灶 · 大灶」这类摘要（面板/HUD 用）。</summary>
    public static string Describe(int presentMask)
    {
        if (presentMask == 0)
        {
            return "没有后厨设备";
        }

        StringBuilder sb = new StringBuilder();
        AppendIf(sb, presentMask, MaskStove, "土灶");
        AppendIf(sb, presentMask, MaskBigStove, "大灶");
        AppendIf(sb, presentMask, MaskSteamer, "蒸笼");
        AppendIf(sb, presentMask, MaskGrill, "烤炉");
        return sb.ToString();
    }

    private static void AppendIf(StringBuilder sb, int mask, int bit, string label)
    {
        if ((mask & bit) == 0)
        {
            return;
        }

        if (sb.Length > 0)
        {
            sb.Append(" · ");
        }

        sb.Append(label);
    }
}
