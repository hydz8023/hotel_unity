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

        // 缺失原因
        Check("无床原因", NeedMatcher.DescribeMissing(traveler, L()), "没有床");
        Check("缺屏风原因", NeedMatcher.DescribeMissing(scholar, L(bed)), "缺少屏风");
        Check("屏风太近原因", NeedMatcher.DescribeMissing(scholar, L(bed, screenNear)),
            "屏风离入口太近（需≥4格）");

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

    private static List<PlacedFurnitureInfo> L(params PlacedFurnitureInfo[] items)
    {
        return new List<PlacedFurnitureInfo>(items);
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
