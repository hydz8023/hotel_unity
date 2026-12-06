/// <summary>
/// 客栈等级（第 13 周）。**纯 C# 静态表**，不依赖 UnityEngine —— 数值自检可以离线跑。
///
/// 等级不是「数值放大器」，它解决三件事：
/// 1. **门槛**：高档家具要够等级才买得到（<see cref="FurnitureData.requiredRank"/>），
///    否则开局就能买雕花床，第 12 周的雅室标签第一天就没了追求。
/// 2. **上限**：钱庄额度跟着等级走 —— 越大的店越借得起钱。
/// 3. **反馈**：客流与房费各加一点，让「升级」这件事在日结里看得见。
///
/// 升级条件同时卡**面积**（扩建次数）与**房间数**，是为了让「升级」不是纯攒钱：
/// 光有钱、店里还是五张床挤在一间，不该叫中级客栈。
/// </summary>
public struct InnRankInfo
{
    public int level;

    /// <summary>等级名，出现在 HUD 与账房面板。</summary>
    public string name;

    /// <summary>升到这一级要花的银两（1 级没有意义，填 0）。</summary>
    public int upgradeCost;

    /// <summary>升到这一级要求的扩建次数。</summary>
    public int minExpand;

    /// <summary>升到这一级要求的客房数。</summary>
    public int minRooms;

    /// <summary>每日客流加成（位）。</summary>
    public int guestBonus;

    /// <summary>每位客人的房费加成（两）。</summary>
    public int roomFeeBonus;

    /// <summary>钱庄可借上限（两）。</summary>
    public int loanLimit;

    /// <summary>这一级解锁的家具（文案，真正的门槛在 FurnitureData.requiredRank）。</summary>
    public string unlockText;
}

public static class InnRank
{
    public const int MinLevel = 1;
    public const int MaxLevel = 4;

    /// <summary>等级表。下标 0 是 1 级 —— 用 Of() 访问，不要直接索引。</summary>
    private static readonly InnRankInfo[] Table =
    {
        new InnRankInfo
        {
            level = 1, name = "破店", upgradeCost = 0, minExpand = 0, minRooms = 0,
            guestBonus = 0, roomFeeBonus = 0, loanLimit = 200,
            unlockText = "木桌、木椅、木床、屏风、兵器架、灶台、长凳、地毯"
        },
        new InnRankInfo
        {
            level = 2, name = "小店", upgradeCost = 150, minExpand = 1, minRooms = 2,
            guestBonus = 1, roomFeeBonus = 1, loanLimit = 400,
            unlockText = "雕花床、方桌、橱柜、货架"
        },
        new InnRankInfo
        {
            level = 3, name = "中级客栈", upgradeCost = 600, minExpand = 2, minRooms = 4,
            guestBonus = 2, roomFeeBonus = 2, loanLimit = 700,
            unlockText = "大灶、刀枪架、灯笼"
        },
        new InnRankInfo
        {
            level = 4, name = "名号客栈", upgradeCost = 1500, minExpand = 3, minRooms = 6,
            guestBonus = 3, roomFeeBonus = 3, loanLimit = 1200,
            unlockText = "柜台"
        }
    };

    /// <summary>把任意等级钳到 1–4（读档字段可能被手改成 0 或 99）。</summary>
    public static int Clamp(int level)
    {
        if (level < MinLevel) return MinLevel;
        if (level > MaxLevel) return MaxLevel;
        return level;
    }

    /// <summary>取某一级的定义。越界自动钳制，调用方不用先判断。</summary>
    public static InnRankInfo Of(int level)
    {
        return Table[Clamp(level) - 1];
    }

    public static string NameOf(int level)
    {
        return Of(level).name;
    }

    /// <summary>「小店 Lv2」—— HUD 与面板共用这一个写法。</summary>
    public static string Label(int level)
    {
        InnRankInfo info = Of(level);
        return $"{info.name} Lv{info.level}";
    }

    public static bool IsMax(int level)
    {
        return Clamp(level) >= MaxLevel;
    }

    /// <summary>下一级的定义（已满级时返回当前级）。</summary>
    public static InnRankInfo Next(int level)
    {
        return Of(Clamp(level) + 1);
    }

    /// <summary>
    /// 能不能升到下一级。不能时 <paramref name="reason"/> 是给玩家看的一句话。
    /// **只判条件、不扣钱** —— 扣钱与改等级在 InnDirector.TryUpgradeRank 里。
    /// </summary>
    public static bool CanUpgrade(int level, int expandCount, int roomCount, int silver, out string reason)
    {
        int current = Clamp(level);
        if (current >= MaxLevel)
        {
            reason = "已是名号客栈，没有更高的等级了";
            return false;
        }

        InnRankInfo next = Of(current + 1);

        if (expandCount < next.minExpand)
        {
            reason = $"还需扩建 {next.minExpand - expandCount} 次（现在 {expandCount}/{next.minExpand}）";
            return false;
        }

        if (roomCount < next.minRooms)
        {
            reason = $"还需 {next.minRooms - roomCount} 间客房（现在 {roomCount}/{next.minRooms}）";
            return false;
        }

        if (silver < next.upgradeCost)
        {
            reason = $"银两不足：需 {next.upgradeCost}，现有 {silver}";
            return false;
        }

        reason = null;
        return true;
    }

    /// <summary>
    /// 升级条件的完整清单（面板里逐条显示，达标打勾）。
    /// 和 <see cref="CanUpgrade"/> 用同一份门槛，避免两处各写一遍判断。
    /// </summary>
    public static string RequirementText(int level, int expandCount, int roomCount, int silver)
    {
        int current = Clamp(level);
        if (current >= MaxLevel)
        {
            return "已到顶：名号客栈";
        }

        InnRankInfo next = Of(current + 1);
        return $"扩建 {expandCount}/{next.minExpand}" +
               $"｜客房 {roomCount}/{next.minRooms}" +
               $"｜银两 {silver}/{next.upgradeCost}";
    }
}
