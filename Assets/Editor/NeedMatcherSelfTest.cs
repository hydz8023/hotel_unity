using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// NeedMatcher 自检：项目未引入 Unity Test Framework，这里用菜单项跑纯逻辑断言。
/// 菜单：Tools/客栈/自检 NeedMatcher
/// 接入 com.unity.test-framework 后可直接把这批断言改写为 NUnit 用例。
/// </summary>
public static class NeedMatcherSelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 NeedMatcher")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        GuestData traveler = MakeGuest("traveler", 1.0f, FurnitureTag.Lodging, 0, true);
        GuestData scholar = MakeGuest("scholar", 1.3f, FurnitureTag.Quiet, 4, true);
        GuestData swordsman = MakeGuest("swordsman", 1.4f, FurnitureTag.Weapon, 0, true);

        PlacedFurnitureInfo bed = Info(3, FurnitureTag.Lodging);
        PlacedFurnitureInfo screenFar = Info(5, FurnitureTag.Quiet);
        PlacedFurnitureInfo screenNear = Info(2, FurnitureTag.Quiet);
        PlacedFurnitureInfo weapon = Info(2, FurnitureTag.Weapon);
        PlacedFurnitureInfo stove = Info(1, FurnitureTag.Kitchen);
        PlacedFurnitureInfo table = Info(1, FurnitureTag.Dining);

        // 通衢：只要有床
        Check("普通旅人 + 床 → 满足", NeedMatcher.Matches(traveler, L(bed)), true);
        Check("普通旅人 + 只有屏风无床 → 不满足", NeedMatcher.Matches(traveler, L(screenFar)), false);
        Check("空布置 → 不满足", NeedMatcher.Matches(traveler, L()), false);

        // 静修：床 + 屏风且距入口 ≥ N
        Check("文人 + 床 + 远处屏风(5≥4) → 满足", NeedMatcher.Matches(scholar, L(bed, screenFar)), true);
        Check("文人 + 床 + 近处屏风(2<4) → 不满足", NeedMatcher.Matches(scholar, L(bed, screenNear)), false);
        Check("文人 + 只有床 → 不满足", NeedMatcher.Matches(scholar, L(bed)), false);
        Check("文人 + 屏风距入口刚好 4 → 满足(边界)",
            NeedMatcher.Matches(scholar, L(bed, Info(4, FurnitureTag.Quiet))), true);

        // 兵器：床 + 兵器架
        Check("侠客 + 床 + 兵器架 → 满足", NeedMatcher.Matches(swordsman, L(bed, weapon)), true);
        Check("侠客 + 只有床 → 不满足", NeedMatcher.Matches(swordsman, L(bed)), false);

        // 一物多标签
        Check("床同时带静修标签且距离够 → 文人满足",
            NeedMatcher.Matches(scholar, L(Info(5, FurnitureTag.Lodging, FurnitureTag.Quiet))), true);

        // 收入
        Check("普通旅人 房费 10×1.0", NeedMatcher.CalculateIncome(traveler, L(bed), 10, 8), 10);
        Check("普通旅人 + 灶台桌椅 → 10+8", NeedMatcher.CalculateIncome(traveler, L(bed, stove, table), 10, 8), 18);
        Check("普通旅人 + 只有灶台无桌椅 → 10", NeedMatcher.CalculateIncome(traveler, L(bed, stove), 10, 8), 10);
        Check("文人不点餐 → 13", NeedMatcher.CalculateIncome(
            MakeGuest("scholar_nomeal", 1.3f, FurnitureTag.Quiet, 4, false), L(bed, stove, table), 10, 8), 13);

        // 餐位数（第 10 周）：桌椅从「有/没有」变成「有几桌」
        PlacedFurnitureInfo seat4 = Seat(4, FurnitureTag.Dining);
        PlacedFurnitureInfo seat1 = Seat(1, FurnitureTag.Dining);
        PlacedFurnitureInfo bedPlus = Room(8, FurnitureTag.Lodging);
        PlacedFurnitureInfo cabinet = Meal(2, FurnitureTag.Storage);

        Check("空布置餐位 0", NeedMatcher.TotalDiningSeats(L()), 0);
        Check("一桌 4 椅 1 → 5 餐位", NeedMatcher.TotalDiningSeats(L(seat4, seat1)), 5);
        Check("纯装饰不贡献餐位", NeedMatcher.TotalDiningSeats(L(bed, stove)), 0);

        // 餐位翻台：每 3 个餐位 +1 两，上限 4
        Check("1 餐位不加成（第一件不算）",
            NeedMatcher.MealValue(L(seat1), 8, 3, 4, 3), 8);
        Check("4 餐位 → +1", NeedMatcher.MealValue(L(seat4), 8, 3, 4, 3), 9);
        Check("9 餐位 → +2", NeedMatcher.MealValue(L(seat4, seat4, seat1), 8, 3, 4, 3), 10);
        Check("16 餐位撞上限 → 8+4", NeedMatcher.MealValue(L(seat4, seat4, seat4, seat4), 8, 3, 4, 3), 12);
        Check("餐位为 0 时不出现负加成", NeedMatcher.MealValue(L(bed), 8, 3, 4, 3), 8);

        // 备料（橱柜/货架）：累加后按上限封顶
        Check("1 个橱柜 +2", NeedMatcher.MealValue(L(seat4, cabinet), 8, 3, 4, 3), 11);
        Check("2 个橱柜撞上限 +3", NeedMatcher.MealValue(L(seat4, cabinet, cabinet), 8, 3, 4, 3), 12);
        Check("备料与翻台分开封顶",
            NeedMatcher.MealValue(L(seat4, seat4, seat4, seat4, cabinet, cabinet), 8, 3, 4, 3), 15);

        // 房费加成取最好的那张床
        Check("没有好床 → 0", NeedMatcher.BestRoomFeeBonus(L(bed)), 0);
        Check("雕花床 +8", NeedMatcher.BestRoomFeeBonus(L(bed, bedPlus)), 8);
        Check("两张好床不叠加", NeedMatcher.BestRoomFeeBonus(L(bedPlus, bedPlus)), 8);
        Check("好床房费 10+8", NeedMatcher.CalculateIncome(traveler, L(bedPlus), 10, 8), 18);

        // 缺失原因
        Check("无床原因", NeedMatcher.DescribeMissing(traveler, L()), "没有床");
        Check("缺屏风原因", NeedMatcher.DescribeMissing(scholar, L(bed)), "缺少屏风");
        Check("屏风太近原因", NeedMatcher.DescribeMissing(scholar, L(bed, screenNear)),
            "屏风离入口太近（需≥4格）");

        // 床数统计：接待能力的来源
        Check("1 张床 → 1 个铺位基数", NeedMatcher.CountTag(L(bed), FurnitureTag.Lodging), 1);
        Check("3 张床 → 3", NeedMatcher.CountTag(
            L(bed, Info(4, FurnitureTag.Lodging), Info(9, FurnitureTag.Lodging)), FurnitureTag.Lodging), 3);
        Check("装饰家具不计入床", NeedMatcher.CountTag(L(stove, table), FurnitureTag.Lodging), 0);
        Check("空布置床数为 0", NeedMatcher.CountTag(L(), FurnitureTag.Lodging), 0);

        // 床位账本：一张床每天只接一位客人
        BedLedger ledger = new BedLedger();
        ledger.Configure(3);
        Check("3 铺位空闲", ledger.Used, 0);
        Check("连续占 3 个都成功",
            (ledger.TryOccupy() ? 1 : 0) + (ledger.TryOccupy() ? 1 : 0) + (ledger.TryOccupy() ? 1 : 0), 3);
        Check("第 4 位被拒（床位已满）", ledger.TryOccupy(), false);
        Check("满员标记", ledger.IsFull, true);
        Check("满员时剩余 0", ledger.Free, 0);
        ledger.Release();
        Check("释放后可再占一位", ledger.TryOccupy(), true);
        ledger.ResetUsage();
        Check("次日铺位清零", ledger.Used, 0);
        Check("新一天不改变容量", ledger.Capacity, 3);
        ledger.Configure(0);
        Check("没有床就接不了客", ledger.TryOccupy(), false);

        // 日中撤床：容量变小，已占用按容量截断（不返还已接待的名额）
        ledger.ResetUsage();
        ledger.Configure(2);
        ledger.TryOccupy();
        ledger.TryOccupy();
        ledger.Configure(1);
        Check("撤床后已占用截断到容量", ledger.Used, 1);
        Check("撤床后立即满员", ledger.IsFull, true);

        // 势力展示映射（v0.3 江湖客人）：只做展示，但脏数据不许把气泡刷成空白或崩掉
        Check("最大势力值在内", GuestFactionInfo.IsDefined(GuestFaction.Guild), true);
        Check("越界势力被识别", GuestFactionInfo.IsDefined((GuestFaction)99), false);
        Check("无门派不标势力", GuestFactionInfo.HasFaction(GuestFaction.None), false);
        Check("正派要标势力", GuestFactionInfo.HasFaction(GuestFaction.Orthodox), true);
        Check("正派显示名", GuestFactionInfo.DisplayName(GuestFaction.Orthodox), "正派");
        Check("无门派显示名", GuestFactionInfo.DisplayName(GuestFaction.None), "无门无派");
        Check("越界势力显示名兜底不抛异常", GuestFactionInfo.DisplayName((GuestFaction)99), "无门无派");
        Check("四个势力显示名互不相同", CountDistinctFactionNames(), 4);

        UnityEngine.Object.DestroyImmediate(traveler);
        UnityEngine.Object.DestroyImmediate(scholar);
        UnityEngine.Object.DestroyImmediate(swordsman);

        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"NeedMatcher 自检：通过 {passed} 项，失败 {failures.Count} 项");
        foreach (string f in failures)
        {
            sb.AppendLine("  ✗ " + f);
        }

        if (failures.Count == 0)
        {
            Debug.Log(sb.ToString());
        }
        else
        {
            Debug.LogError(sb.ToString());
        }
    }

    private static GuestData MakeGuest(
        string id, float multiplier, FurnitureTag requiredTag, int minDistance, bool wantsMeal)
    {
        GuestData guest = ScriptableObject.CreateInstance<GuestData>();
        guest.guestTypeId = id;
        guest.displayName = id;
        guest.roomFeeMultiplier = multiplier;
        guest.requiredTag = requiredTag;
        guest.minDistanceToEntry = minDistance;
        guest.wantsMeal = wantsMeal;
        return guest;
    }

    private static PlacedFurnitureInfo Info(int distance, params FurnitureTag[] tags)
    {
        return new PlacedFurnitureInfo(tags, distance);
    }

    /// <summary>带餐位的家具（桌椅）。</summary>
    private static PlacedFurnitureInfo Seat(int seats, params FurnitureTag[] tags)
    {
        return new PlacedFurnitureInfo(tags, 1, seats, 0, 0);
    }

    /// <summary>带房费加成的家具（高档床）。</summary>
    private static PlacedFurnitureInfo Room(int roomFeeBonus, params FurnitureTag[] tags)
    {
        return new PlacedFurnitureInfo(tags, 3, 0, roomFeeBonus, 0);
    }

    /// <summary>带备料加成的家具（橱柜）。</summary>
    private static PlacedFurnitureInfo Meal(int mealBonus, params FurnitureTag[] tags)
    {
        return new PlacedFurnitureInfo(tags, 1, 0, 0, mealBonus);
    }

    private static List<PlacedFurnitureInfo> L(params PlacedFurnitureInfo[] items)
    {
        return new List<PlacedFurnitureInfo>(items);
    }

    /// <summary>四个势力（跳过 None）的显示名去重计数，用来兜住「复制粘贴改漏一处」的错。</summary>
    private static int CountDistinctFactionNames()
    {
        HashSet<string> names = new HashSet<string>();
        for (int i = 1; i < GuestFactionInfo.Count; i++)
        {
            names.Add(GuestFactionInfo.DisplayName((GuestFaction)i));
        }

        return names.Count;
    }

    private static void Check(string name, bool actual, bool expected)
    {
        if (actual == expected)
        {
            passed++;
            return;
        }

        failures.Add($"{name}：期望 {expected}，实际 {actual}");
    }

    private static void Check(string name, int actual, int expected)
    {
        if (actual == expected)
        {
            passed++;
            return;
        }

        failures.Add($"{name}：期望 {expected}，实际 {actual}");
    }

    private static void Check(string name, string actual, string expected)
    {
        if (actual == expected)
        {
            passed++;
            return;
        }

        failures.Add($"{name}：期望 \"{expected}\"，实际 \"{actual}\"");
    }
}
