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
    /// <summary>建筑类型列表：按 FurnitureCategory 枚举顺序，只返回至少有一件建筑的分类。</summary>
    public static List<InnBuildCategory> CollectCategories(IList<FurnitureData> all)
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
                if (data != null && data.category == category)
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

    /// <summary>某个分类下的具体建筑（保持数据库里的原始顺序）。</summary>
    public static List<FurnitureData> CollectItems(IList<FurnitureData> all, FurnitureCategory category)
    {
        List<FurnitureData> result = new List<FurnitureData>();
        if (all == null)
        {
            return result;
        }

        for (int i = 0; i < all.Count; i++)
        {
            FurnitureData data = all[i];
            if (data != null && data.category == category)
            {
                result.Add(data);
            }
        }

        return result;
    }

    /// <summary>
    /// 点选建筑时的前置校验。不校验钱包/放置组件是否存在（面板自己先拦），也不扣银两。
    /// </summary>
    public static InnBuildCheck Check(FurnitureData furniture, int currentRank, int silver)
    {
        if (furniture == null)
        {
            return new InnBuildCheck { block = InnBuildBlock.NoFurniture };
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
