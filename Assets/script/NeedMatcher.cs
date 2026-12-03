using System;
using System.Collections.Generic;

/// <summary>
/// 一件已放置家具的玩法快照：标签 + 到入口的曼哈顿距离（格）。
/// 由 InnDirector 在判断需求时组装，避免 NeedMatcher 依赖 GridSystem / MonoBehaviour。
/// </summary>
public readonly struct PlacedFurnitureInfo
{
    private readonly FurnitureTag[] tags;

    public int distanceToEntry { get; }

    public PlacedFurnitureInfo(FurnitureTag[] tags, int distanceToEntry)
    {
        this.tags = tags;
        this.distanceToEntry = distanceToEntry;
    }

    public bool HasTag(FurnitureTag tag)
    {
        if (tags == null)
        {
            return false;
        }

        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i] == tag)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// 需求判定：布置"算不算数"的唯一真源。
/// 纯静态、无 Unity 依赖，可脱离场景验证（见 Assets/Editor/NeedMatcherSelfTest.cs）。
/// </summary>
public static class NeedMatcher
{
    /// <summary>「需求已被布置满足」的统一文案：HUD 与日结用它区分「缺家具」和「床位不够」。</summary>
    public const string SatisfiedText = "需求已满足";

    /// <summary>
    /// 统计带某标签的家具件数。床位数 = CountTag(placed, Lodging)，是接待能力的来源。
    /// </summary>
    public static int CountTag(IReadOnlyList<PlacedFurnitureInfo> placed, FurnitureTag tag)
    {
        if (placed == null)
        {
            return 0;
        }

        int count = 0;
        for (int i = 0; i < placed.Count; i++)
        {
            if (placed[i].HasTag(tag))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// 需求是否被当前布置满足。
    /// 规则：所有客人都需要床（Lodging）；requiredTag 为 Lodging 时到此为止（通衢）；
    /// 否则还要求存在该标签的家具，且其到入口距离不小于 minDistanceToEntry。
    /// </summary>
    public static bool Matches(GuestData guest, IReadOnlyList<PlacedFurnitureInfo> placed)
    {
        if (guest == null || placed == null || placed.Count == 0)
        {
            return false;
        }

        if (!HasTag(placed, FurnitureTag.Lodging))
        {
            return false;
        }

        if (guest.requiredTag == FurnitureTag.Lodging)
        {
            return true;
        }

        return HasQualifyingTag(placed, guest.requiredTag, guest.minDistanceToEntry);
    }

    /// <summary>
    /// 命中后的收入：房费（基准 × 倍率）+ 餐饮（需点餐且同时具备灶台与桌椅）。
    /// </summary>
    public static int CalculateIncome(
        GuestData guest,
        IReadOnlyList<PlacedFurnitureInfo> placed,
        int baseRoomFee,
        int mealPrice)
    {
        if (guest == null)
        {
            return 0;
        }

        int roomFee = (int)Math.Round(
            baseRoomFee * guest.roomFeeMultiplier,
            MidpointRounding.AwayFromZero);

        int meal = 0;
        if (guest.wantsMeal
            && placed != null
            && HasTag(placed, FurnitureTag.Kitchen)
            && HasTag(placed, FurnitureTag.Dining))
        {
            meal = mealPrice;
        }

        return roomFee + meal;
    }

    /// <summary>
    /// 未满足时给玩家看的缺失原因，用于 HUD 浮字与日结归因。
    /// </summary>
    public static string DescribeMissing(GuestData guest, IReadOnlyList<PlacedFurnitureInfo> placed)
    {
        if (guest == null)
        {
            return "客人数据缺失";
        }

        if (placed == null || placed.Count == 0 || !HasTag(placed, FurnitureTag.Lodging))
        {
            return "没有床";
        }

        if (guest.requiredTag == FurnitureTag.Lodging)
        {
            return SatisfiedText;
        }

        string tagName = TagDisplayName(guest.requiredTag);
        if (!HasTag(placed, guest.requiredTag))
        {
            return $"缺少{tagName}";
        }

        return $"{tagName}离入口太近（需≥{guest.minDistanceToEntry}格）";
    }

    private static bool HasTag(IReadOnlyList<PlacedFurnitureInfo> placed, FurnitureTag tag)
    {
        for (int i = 0; i < placed.Count; i++)
        {
            if (placed[i].HasTag(tag))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasQualifyingTag(
        IReadOnlyList<PlacedFurnitureInfo> placed,
        FurnitureTag tag,
        int minDistance)
    {
        for (int i = 0; i < placed.Count; i++)
        {
            if (placed[i].HasTag(tag) && placed[i].distanceToEntry >= minDistance)
            {
                return true;
            }
        }

        return false;
    }

    private static string TagDisplayName(FurnitureTag tag)
    {
        switch (tag)
        {
            case FurnitureTag.Lodging: return "床";
            case FurnitureTag.Quiet: return "屏风";
            case FurnitureTag.Weapon: return "兵器架";
            case FurnitureTag.Kitchen: return "灶台";
            case FurnitureTag.Dining: return "桌椅";
            default: return tag.ToString();
        }
    }
}
