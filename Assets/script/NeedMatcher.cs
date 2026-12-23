using System;
using System.Collections.Generic;

/// <summary>
/// 一件已放置家具的玩法快照：标签 + 占地格 + 到入口的曼哈顿距离（格）。
/// 由 InnDirector 在判断需求时组装，避免 NeedMatcher / InnRoomLayout 依赖 GridSystem / MonoBehaviour。
///
/// 第 12 周加占地格：分房要算「这件家具属于哪间房」，光有标签不够。
/// 旧的构造函数保留（hasCells = false），纯数值断言仍然可以用它。
/// </summary>
public readonly struct PlacedFurnitureInfo
{
    private readonly FurnitureTag[] tags;

    public int distanceToEntry { get; }

    /// <summary>餐位（仅 Dining 类有值）。</summary>
    public int diningSeats { get; }

    /// <summary>房费加成（仅 Lodging 类有值）。</summary>
    public int roomFeeBonus { get; }

    /// <summary>餐费加成（仅 Storage 类有值）。</summary>
    public int mealBonus { get; }

    /// <summary>占用格左下角的格坐标（含）。</summary>
    public int gridX { get; }
    public int gridZ { get; }

    /// <summary>占地格数（已按朝向换算过）。</summary>
    public int sizeX { get; }
    public int sizeZ { get; }

    /// <summary>是否带占地格信息。false 时只参与数值计算，不参与分房。</summary>
    public bool hasCells { get; }

    /// <summary>
    /// 所属分区（<see cref="InnZoneId"/> 的数值；旧构造缺省 0 = 大堂）。
    /// 分房只认二楼床、且同区家具才归进房间 —— 大堂地毯不能算到正上方的二楼床头上。
    /// </summary>
    public int zone { get; }

    public PlacedFurnitureInfo(FurnitureTag[] tags, int distanceToEntry)
        : this(tags, distanceToEntry, 0, 0, 0)
    {
    }

    public PlacedFurnitureInfo(FurnitureTag[] tags, int distanceToEntry, int diningSeats, int roomFeeBonus, int mealBonus)
        : this(tags, distanceToEntry, diningSeats, roomFeeBonus, mealBonus, 0, 0, 0, 0, false, 0)
    {
    }

    public PlacedFurnitureInfo(
        FurnitureTag[] tags,
        int distanceToEntry,
        int diningSeats,
        int roomFeeBonus,
        int mealBonus,
        int gridX,
        int gridZ,
        int sizeX,
        int sizeZ)
        : this(tags, distanceToEntry, diningSeats, roomFeeBonus, mealBonus,
            gridX, gridZ, sizeX, sizeZ, true, 0)
    {
    }

    /// <summary>带分区的完整构造（Phase 4）：zone 缺省 0 的老构造仍按大堂算。</summary>
    public PlacedFurnitureInfo(
        FurnitureTag[] tags,
        int distanceToEntry,
        int diningSeats,
        int roomFeeBonus,
        int mealBonus,
        int gridX,
        int gridZ,
        int sizeX,
        int sizeZ,
        int zone)
        : this(tags, distanceToEntry, diningSeats, roomFeeBonus, mealBonus,
            gridX, gridZ, sizeX, sizeZ, true, zone)
    {
    }

    private PlacedFurnitureInfo(
        FurnitureTag[] tags,
        int distanceToEntry,
        int diningSeats,
        int roomFeeBonus,
        int mealBonus,
        int gridX,
        int gridZ,
        int sizeX,
        int sizeZ,
        bool hasCells,
        int zone)
    {
        this.tags = tags;
        this.distanceToEntry = distanceToEntry;
        this.diningSeats = diningSeats;
        this.roomFeeBonus = roomFeeBonus;
        this.mealBonus = mealBonus;
        this.gridX = gridX;
        this.gridZ = gridZ;
        this.sizeX = sizeX < 1 ? 1 : sizeX;
        this.sizeZ = sizeZ < 1 ? 1 : sizeZ;
        this.hasCells = hasCells;
        this.zone = zone;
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

    /// <summary>两个占地格矩形之间的空档格数（切比雪夫）：相邻 = 0，隔一格 = 1。</summary>
    public int CellGapTo(PlacedFurnitureInfo other)
    {
        if (!hasCells || !other.hasCells)
        {
            return int.MaxValue;
        }

        int gapX = Math.Max(0, Math.Max(other.gridX - (gridX + sizeX - 1), gridX - (other.gridX + other.sizeX - 1)) - 1);
        int gapZ = Math.Max(0, Math.Max(other.gridZ - (gridZ + sizeZ - 1), gridZ - (other.gridZ + other.sizeZ - 1)) - 1);
        return Math.Max(gapX, gapZ);
    }
}

/// <summary>
/// 需求判定：布置"算不算数"的唯一真源。
/// 纯静态、无 Unity 依赖，可脱离场景验证（见 Assets/Editor/NeedMatcherSelfTest.cs）。
///
/// 第 12 周起，「客人要什么房」交给 <see cref="InnRoomLayout"/>（房间标签 + 分房），
/// 本类只保留与房间无关的数值口径：餐位、备料、房费、收入拆账。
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

    /// <summary>有没有床（房间的来源）。没有床就谈不上分房。</summary>
    public static bool HasBed(IReadOnlyList<PlacedFurnitureInfo> placed)
    {
        return HasTag(placed, FurnitureTag.Lodging);
    }

    /// <summary>
    /// 全店餐位之和。桌椅不再只是「有/没有」，数量直接决定餐饮翻台加成。
    /// </summary>
    public static int TotalDiningSeats(IReadOnlyList<PlacedFurnitureInfo> placed)
    {
        if (placed == null)
        {
            return 0;
        }

        int seats = 0;
        for (int i = 0; i < placed.Count; i++)
        {
            seats += Math.Max(0, placed[i].diningSeats);
        }

        return seats;
    }

    /// <summary>全场最好的那张床的房费加成。不追踪客人实际住哪张，取最大值即可。</summary>
    public static int BestRoomFeeBonus(IReadOnlyList<PlacedFurnitureInfo> placed)
    {
        if (placed == null)
        {
            return 0;
        }

        int best = 0;
        for (int i = 0; i < placed.Count; i++)
        {
            if (placed[i].roomFeeBonus > best)
            {
                best = placed[i].roomFeeBonus;
            }
        }

        return best;
    }

    /// <summary>备料加成（橱柜/货架）累加，调用方负责封顶。</summary>
    public static int TotalMealBonus(IReadOnlyList<PlacedFurnitureInfo> placed)
    {
        if (placed == null)
        {
            return 0;
        }

        int bonus = 0;
        for (int i = 0; i < placed.Count; i++)
        {
            bonus += Math.Max(0, placed[i].mealBonus);
        }

        return bonus;
    }

    /// <summary>
    /// 单人餐饮价 = 菜价 + 翻台加成（餐位越多越高）+ 备料加成（橱柜累加）。
    /// 两段加成都封顶：不封顶的话摆满椅子就能让餐饮盖过房费，床位这条主线就失效了。
    /// </summary>
    public static int MealValue(
        IReadOnlyList<PlacedFurnitureInfo> placed,
        int baseMealPrice,
        int seatsPerBonus,
        int seatBonusMax,
        int cabinetBonusMax)
    {
        return MealValueFor(baseMealPrice, placed, seatsPerBonus, seatBonusMax, cabinetBonusMax);
    }

    /// <summary>
    /// 第 11 周：餐价由**菜谱**给（白粥 6 两、花雕鸡 15 两），
    /// 餐位与备料加成仍然加在菜价上。老接口 <see cref="MealValue"/> 保留，走同一条公式。
    /// </summary>
    public static int MealValueFor(
        int dishPrice,
        IReadOnlyList<PlacedFurnitureInfo> placed,
        int seatsPerBonus,
        int seatBonusMax,
        int cabinetBonusMax)
    {
        int per = Math.Max(1, seatsPerBonus);
        int seats = TotalDiningSeats(placed);

        // 第一件餐饮家具不算加成：给「有没有」留一档，避免 0 餐位和 1 个座位之间出现断崖
        int seatBonus = seats <= 0 ? 0 : Math.Min(Math.Max(0, seatBonusMax), (seats - 1) / per);
        int cabinetBonus = Math.Min(Math.Max(0, cabinetBonusMax), TotalMealBonus(placed));

        return Math.Max(0, dishPrice) + seatBonus + cabinetBonus;
    }

    /// <summary>
    /// 命中后的收入：房费（基准 × 倍率 + 最好的床的加成）+ 餐饮。
    /// <paramref name="mealValue"/> 由 <see cref="MealValue"/> 算好传进来（已含餐位与备料加成），
    /// 这样这里不必知道配置口径，纯数值函数。
    /// </summary>
    public static int CalculateIncome(
        GuestData guest,
        IReadOnlyList<PlacedFurnitureInfo> placed,
        int baseRoomFee,
        int mealValue)
    {
        IncomeBreakdown(guest, placed, baseRoomFee, mealValue, out int room, out int meal);
        return room + meal;
    }

    /// <summary>
    /// 收入的拆账版本。日结要显示「房费 / 餐饮」各多少，拆账口径必须和 <see cref="CalculateIncome"/> 同源 ——
    /// 各算一遍迟早对不上，所以上面那个直接调这个。
    /// </summary>
    public static void IncomeBreakdown(
        GuestData guest,
        IReadOnlyList<PlacedFurnitureInfo> placed,
        int baseRoomFee,
        int mealValue,
        out int room,
        out int meal)
    {
        room = 0;
        meal = 0;
        if (guest == null)
        {
            return;
        }

        room = (int)Math.Round(
            baseRoomFee * guest.roomFeeMultiplier,
            MidpointRounding.AwayFromZero) + BestRoomFeeBonus(placed);

        if (GetsMeal(guest, placed))
        {
            meal = Math.Max(0, mealValue);
        }
    }

    /// <summary>这位客人今天能不能吃上饭：点了餐 + 有灶台 + 有桌椅。</summary>
    public static bool GetsMeal(GuestData guest, IReadOnlyList<PlacedFurnitureInfo> placed)
    {
        return guest != null
            && guest.wantsMeal
            && placed != null
            && HasTag(placed, FurnitureTag.Kitchen)
            && HasTag(placed, FurnitureTag.Dining);
    }

    private static bool HasTag(IReadOnlyList<PlacedFurnitureInfo> placed, FurnitureTag tag)
    {
        if (placed == null)
        {
            return false;
        }

        for (int i = 0; i < placed.Count; i++)
        {
            if (placed[i].HasTag(tag))
            {
                return true;
            }
        }

        return false;
    }
}
