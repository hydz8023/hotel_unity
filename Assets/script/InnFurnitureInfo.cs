using System.Collections.Generic;

/// <summary>
/// 商店分类页。一个页签可以覆盖多个 <see cref="FurnitureCategory"/> ——
/// 分类枚举是给编辑器/存档用的细粒度，商店没必要让玩家在九个格子之间找东西。
/// </summary>
public struct ShopCategoryTab
{
    public string label;
    public FurnitureCategory[] categories;   // null = 全部

    public ShopCategoryTab(string label, params FurnitureCategory[] categories)
    {
        this.label = label;
        this.categories = categories != null && categories.Length > 0 ? categories : null;
    }

    public bool Contains(FurnitureCategory category)
    {
        if (categories == null)
        {
            return true;
        }

        for (int i = 0; i < categories.Length; i++)
        {
            if (categories[i] == category)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// 家具的「对玩家可见的功能」文案。
/// <para>
/// 唯一真源：商店条目、店铺提示都从这里取，不要在别处再拼一遍 ——
/// 数值改了文案没改，玩家会照着错的说明买东西。
/// </para>
/// </summary>
public static class InnFurnitureInfo
{
    /// <summary>商店分类页。**每个 FurnitureCategory 必须正好落在一个页签里**（自检会验）。</summary>
    public static readonly ShopCategoryTab[] ShopTabs =
    {
        new ShopCategoryTab("全部"),
        new ShopCategoryTab("桌椅", FurnitureCategory.TableAndChair),
        new ShopCategoryTab("床铺", FurnitureCategory.Bed),
        new ShopCategoryTab("厨房", FurnitureCategory.Stove, FurnitureCategory.Cabinet, FurnitureCategory.KitchenGear),
        new ShopCategoryTab("陈设", FurnitureCategory.Screen, FurnitureCategory.Decoration, FurnitureCategory.Lighting),
        new ShopCategoryTab("器物", FurnitureCategory.Counter, FurnitureCategory.WeaponRack)
    };

    public static string CategoryName(FurnitureCategory category)
    {
        switch (category)
        {
            case FurnitureCategory.TableAndChair: return "桌椅";
            case FurnitureCategory.Counter: return "柜台";
            case FurnitureCategory.Screen: return "屏风";
            case FurnitureCategory.Decoration: return "陈设";
            case FurnitureCategory.Lighting: return "照明";
            case FurnitureCategory.Bed: return "床铺";
            case FurnitureCategory.WeaponRack: return "兵器";
            case FurnitureCategory.Stove: return "灶台";
            case FurnitureCategory.Cabinet: return "柜架";
            case FurnitureCategory.KitchenGear: return "厨具";
            default: return category.ToString();
        }
    }

    /// <summary>
    /// 未解锁的家具第二行写什么：告诉玩家去哪一级、那一级还带什么好处。
    /// 商店与建造面板共用同一段文案。
    /// </summary>
    public static string LockText(FurnitureData furniture)
    {
        if (furniture == null)
        {
            return string.Empty;
        }

        InnRankInfo info = InnRank.Of(furniture.requiredRank);
        return $"<color=#E0A870>未解锁：{InnRank.Label(furniture.requiredRank)}起售</color>" +
               $"（升到这一级：客流 +{info.guestBonus}、房费 +{info.roomFeeBonus}）";
    }

    /// <summary>
    /// 一句话说清这件家具干什么用的。按「玩法数值 → 标签 → 纯装饰」的顺序拼，
    /// 带数字的放前面，因为那才是玩家比价时真正看的东西。
    /// </summary>
    public static string FunctionText(FurnitureData data)
    {
        if (data == null)
        {
            return string.Empty;
        }

        List<string> parts = new List<string>();

        if (data.diningSeats > 0)
        {
            parts.Add($"餐位 {data.diningSeats}");
        }

        if (data.roomFeeBonus > 0)
        {
            parts.Add($"房费 +{data.roomFeeBonus}");
        }

        if (data.providesTags != null && data.providesTags.Contains(FurnitureTag.Deluxe))
        {
            parts.Add("地字房");
        }

        if (data.mealBonus > 0)
        {
            parts.Add($"备料 +{data.mealBonus}");
        }

        // 第 11 周：橱柜/货架同时是「食材仓」——每件 +8 份库存上限
        if (data.providesTags != null && data.providesTags.Contains(FurnitureTag.Storage))
        {
            parts.Add($"库存 +{InnInventory.CapPerCabinet}");
        }

        if (data.providesTags != null)
        {
            for (int i = 0; i < data.providesTags.Count; i++)
            {
                string tagText = TagText(data.providesTags[i]);
                if (!string.IsNullOrEmpty(tagText) && !parts.Contains(tagText))
                {
                    parts.Add(tagText);
                }
            }
        }

        // Phase 5：后厨设备决定能做哪些菜；院子里的灯/狗窝夜里压对手摸店概率
        if (data.kitchenStation != KitchenStation.None)
        {
            parts.Add($"后厨设备：{KitchenStationRules.Name(data.kitchenStation)}");
        }

        if (data.nightGuardBonus > 0)
        {
            parts.Add($"院子夜防：摸店 −{data.nightGuardBonus}%");
        }

        // Phase 2：有分区限制的家具把「只能摆在哪」写在功能行末尾，玩家买之前就知道该切到哪个区
        if (data.HasZoneRestriction)
        {
            parts.Add($"仅可摆：{data.AllowedZoneText()}");
        }

        if (parts.Count == 0)
        {
            return "陈设 · 不参与需求判定";
        }

        return string.Join(" · ", parts);
    }

    private static string TagText(FurnitureTag tag)
    {
        switch (tag)
        {
            case FurnitureTag.Lodging: return "床位";
            case FurnitureTag.Quiet: return "静修房条件";
            case FurnitureTag.Weapon: return "兵器房条件";
            case FurnitureTag.Kitchen: return "出菜";
            case FurnitureTag.Dining: return "";
            case FurnitureTag.Storage: return "备料";
            // 第 12 周：这三件是房间标签的「另一半条件」，写清楚玩家才知道买地毯/花瓶干什么
            case FurnitureTag.Rug: return "兵器房条件（配兵器架）";
            case FurnitureTag.Decor: return "雅室条件（配雕花床）";
            case FurnitureTag.Deluxe: return "雅室条件（配花瓶）";
            default: return tag.ToString();
        }
    }
}
