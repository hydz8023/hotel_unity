using System.Collections.Generic;

/// <summary>建筑类型选项（「建造」二级选择的第一级）：一个家具分类 + 该分类下可建造的数量。</summary>
public struct InnBuildCategory
{
    public FurnitureCategory category;
    public string label;
    public int count;
}

/// <summary>点选建筑时被拦下的原因。</summary>
public enum InnBuildBlock
{
    None,
    NoFurniture,
    MissingPrefab,
    RankLocked,
    NotEnoughSilver,
    /// <summary>这件家具不能摆在当前分区（Phase 2，见 FurnitureData.allowedZoneMask）。</summary>
    WrongZone,
}

/// <summary>建造前置校验结果。<see cref="shortfall"/> 只在 <see cref="InnBuildBlock.NotEnoughSilver"/> 时有意义。</summary>
public struct InnBuildCheck
{
    public InnBuildBlock block;
    public int shortfall;

    public bool Ok => block == InnBuildBlock.None;
}

/// <summary>
/// 「建造」面板与商店共用的纯逻辑口径（不依赖场景，可离线断言）：
/// ① 建筑类型分组（只列库里有货的分类，按枚举顺序）；
/// ② 点选建筑前的前置校验（等级 → 预制体 → 银两），顺序即提示优先级。
/// <para>
/// 这里**不扣款**：落位成功后才由 PlacementPreview 走 PlayerWallet.TrySpend。
/// 两个面板都不许再各自写一份等级/银两判定，否则商店和建造会出现两种说法。
/// </para>
/// </summary>
public static class InnBuildRules
{
    /// <summary>这件家具能否摆在指定分区。分区过滤的唯一判定口（商店 / 建造 / 放置预览 / 自检共用）。</summary>
    public static bool AllowedInZone(FurnitureData furniture, int zoneIndex)
    {
        return furniture != null && furniture.AllowsZone(zoneIndex);
    }

    /// <summary>建筑类型列表：按 FurnitureCategory 枚举顺序，只返回至少有一件建筑的分类（不限分区）。</summary>
    public static List<InnBuildCategory> CollectCategories(IList<FurnitureData> all)
    {
        return CollectCategories(all, -1);
    }

    /// <summary>
    /// 按分区过滤后的建筑类型列表（Phase 2）：某分类在该区一件都不能摆就不列出来。
    /// zoneIndex &lt; 0 表示不限分区（等价于旧行为）。
    /// </summary>
    public static List<InnBuildCategory> CollectCategories(IList<FurnitureData> all, int zoneIndex)
    {
        List<InnBuildCategory> result = new List<InnBuildCategory>();
        if (all == null)
        {
            return result;
        }

        System.Array categories = System.Enum.GetValues(typeof(FurnitureCategory));
        foreach (FurnitureCategory category in categories)
        {
            int count = 0;
            for (int i = 0; i < all.Count; i++)
            {
                FurnitureData data = all[i];
                if (data != null && data.category == category && (zoneIndex < 0 || data.AllowsZone(zoneIndex)))
                {
                    count++;
                }
            }

            if (count == 0)
            {
                continue;
            }

            result.Add(new InnBuildCategory
            {
                category = category,
                label = InnFurnitureInfo.CategoryName(category),
                count = count
            });
        }

        return result;
    }

    /// <summary>某个分类下的具体建筑（保持数据库里的原始顺序，不限分区）。</summary>
    public static List<FurnitureData> CollectItems(IList<FurnitureData> all, FurnitureCategory category)
    {
        return CollectItems(all, category, -1);
    }

    /// <summary>
    /// 某个分类下、能摆在指定分区的具体建筑（Phase 2，保持数据库原始顺序）。
    /// zoneIndex &lt; 0 表示不限分区。
    /// </summary>
    public static List<FurnitureData> CollectItems(IList<FurnitureData> all, FurnitureCategory category, int zoneIndex)
    {
        List<FurnitureData> result = new List<FurnitureData>();
        if (all == null)
        {
            return result;
        }

        for (int i = 0; i < all.Count; i++)
        {
            FurnitureData data = all[i];
            if (data != null && data.category == category && (zoneIndex < 0 || data.AllowsZone(zoneIndex)))
            {
                result.Add(data);
            }
        }

        return result;
    }

    /// <summary>整个库里被当前分区挡在门外的家具件数（给商店/建造面板拼提示用）。</summary>
    public static int CountHiddenInZone(IList<FurnitureData> all, int zoneIndex)
    {
        if (all == null || zoneIndex < 0)
        {
            return 0;
        }

        int hidden = 0;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] != null && !all[i].AllowsZone(zoneIndex))
            {
                hidden++;
            }
        }

        return hidden;
    }

    /// <summary>
    /// 被分区挡下时给玩家的一句原因：「木床」只能摆在 二楼（当前在 大堂）。
    /// 面板在过滤掉商品后用底部提示或 toast 展示，不让玩家以为商品消失了。
    /// </summary>
    public static string ZoneBlockText(FurnitureData furniture, int zoneIndex)
    {
        if (furniture == null)
        {
            return string.Empty;
        }

        return $"「{furniture.furnitureName}」只能摆在 {furniture.AllowedZoneText()}（当前在 {InnZones.Label(zoneIndex)}）";
    }

    /// <summary>面板底部提示：当前区有 N 件家具不让摆，要切到别的区才买得到。</summary>
    public static string ZoneFilterHint(int zoneIndex, int hiddenCount)
    {
        if (hiddenCount <= 0)
        {
            return string.Empty;
        }

        return $"{InnZones.Label(zoneIndex)}只能摆本区能用的家具，另有 {hiddenCount} 件要切到别的区域买（按 1/2/3 切区）";
    }

    /// <summary>
    /// 点选建筑时的前置校验（不限分区）。不校验钱包/放置组件是否存在（面板自己先拦），也不扣银两。
    /// </summary>
    public static InnBuildCheck Check(FurnitureData furniture, int currentRank, int silver)
    {
        return Check(furniture, currentRank, silver, -1);
    }

    /// <summary>
    /// 带分区校验的前置校验（Phase 2）：顺序是 分区 → 等级 → 预制体 → 银两。
    /// 「放这里不合适」比「钱不够」更根本：钱不够攒攒就有，区域不对买来也摆不下。
    /// zoneIndex &lt; 0 表示不限分区。
    /// </summary>
    public static InnBuildCheck Check(FurnitureData furniture, int currentRank, int silver, int zoneIndex)
    {
        if (furniture == null)
        {
            return new InnBuildCheck { block = InnBuildBlock.NoFurniture };
        }

        if (zoneIndex >= 0 && !furniture.AllowsZone(zoneIndex))
        {
            return new InnBuildCheck { block = InnBuildBlock.WrongZone };
        }

        if (furniture.requiredRank > currentRank)
        {
            return new InnBuildCheck { block = InnBuildBlock.RankLocked };
        }

        if (furniture.prefab == null)
        {
            return new InnBuildCheck { block = InnBuildBlock.MissingPrefab };
        }

        if (silver < furniture.price)
        {
            return new InnBuildCheck
            {
                block = InnBuildBlock.NotEnoughSilver,
                shortfall = furniture.price - silver
            };
        }

        return new InnBuildCheck { block = InnBuildBlock.None };
    }
}
