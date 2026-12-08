using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 前瞻风闻自检（第 16 周）。菜单 Tools/客栈/自检 前瞻风闻。
/// 钉死两件事：预告与生效错开一天、每条预告都真的改明天的账。
/// </summary>
public static class InnForecastSelfTest
{
    [MenuItem("Tools/客栈/自检 前瞻风闻")]
    public static void Run()
    {
        int passed = 0;
        System.Collections.Generic.List<string> failures = new System.Collections.Generic.List<string>();

        void Check(string label, object actual, object expected)
        {
            if (Equals(actual, expected)) { passed++; return; }
            failures.Add($"{label}：期望 {expected}，实际 {actual}");
        }

        void CheckNear(string label, float actual, float expected)
        {
            if (Math.Abs(actual - expected) < 0.005f) { passed++; return; }
            failures.Add($"{label}：期望 {expected:0.###}，实际 {actual:0.###}");
        }

        // ── 1. 开局三天没有变数（先学会摆床接客）──
        Check("第 0 天无预告", InnForecast.ForDay(0), InnForecast.Kind.None);
        Check("第 1 天无预告", InnForecast.ForDay(1), InnForecast.Kind.None);
        Check("第 2 天无预告", InnForecast.ForDay(2), InnForecast.Kind.None);
        Check("第 1 天无生效", InnForecast.ActiveOn(1), InnForecast.Kind.None);

        // ── 2. 预告 = 明天的生效（错开一天，不提前太多也不当天才说）──
        for (int d = 1; d <= 20; d++)
        {
            Check($"第 {d} 天预告 = 第 {d + 1} 天生效",
                InnForecast.ActiveOn(d + 1), InnForecast.ForDay(d));
        }

        // ── 3. 三类变数都在 8 天循环里出现，且不连着两天涨价 ──
        bool sawPrice = false, sawFestival = false, sawQuiet = false;
        for (int d = 3; d < 3 + 16; d++)
        {
            InnForecast.Kind k = InnForecast.ForDay(d);
            if (k == InnForecast.Kind.PriceHike) sawPrice = true;
            if (k == InnForecast.Kind.Festival) sawFestival = true;
            if (k == InnForecast.Kind.QuietDay) sawQuiet = true;
            if (k == InnForecast.Kind.PriceHike)
            {
                Check($"第 {d} 天涨价不连着", InnForecast.ForDay(d + 1) != InnForecast.Kind.PriceHike, true);
            }
        }
        Check("涨价出现过", sawPrice, true);
        Check("节日出现过", sawFestival, true);
        Check("淡日出现过", sawQuiet, true);

        // ── 4. 三类数值：每条预告都真的改明天的账 ──
        int priceDay = -1, festivalDay = -1, quietDay = -1, plainDay = -1;
        for (int d = 3; d < 3 + 8; d++)
        {
            InnForecast.Kind k = InnForecast.ForDay(d);
            if (k == InnForecast.Kind.PriceHike && priceDay < 0) priceDay = d + 1;
            if (k == InnForecast.Kind.Festival && festivalDay < 0) festivalDay = d + 1;
            if (k == InnForecast.Kind.QuietDay && quietDay < 0) quietDay = d + 1;
            if (k == InnForecast.Kind.None && plainDay < 0) plainDay = d + 1;
        }

        CheckNear("涨价日倍率 2", InnForecast.IngredientMultiplier(priceDay), 2f);
        CheckNear("平日倍率 1.0", InnForecast.IngredientMultiplier(plainDay), 1f);
        Check("节日客流 +2", InnForecast.GuestDelta(festivalDay), 2);
        Check("淡日客流 −2", InnForecast.GuestDelta(quietDay), -2);
        Check("平日客流 0", InnForecast.GuestDelta(plainDay), 0);
        Check("节日房费 +4", InnForecast.RoomFeeBonus(festivalDay), 4);
        Check("非节日房费 0", InnForecast.RoomFeeBonus(plainDay), 0);
        Check("节日不涨价", InnForecast.IngredientMultiplier(festivalDay), 1f);
        Check("涨价不加房费", InnForecast.RoomFeeBonus(priceDay), 0);

        // ── 5. 文案：预告不说精确数字，日结说清楚 ──
        Check("涨价文案提醒囤货", InnForecast.Hint(priceDay - 1).Contains("囤"), true);
        Check("节日文案提醒空床", InnForecast.Hint(festivalDay - 1).Contains("床"), true);
        Check("淡日文案提醒别囤", InnForecast.Hint(quietDay - 1).Contains("囤"), true);
        Check("平日无预告", InnForecast.Hint(plainDay - 1), string.Empty);
        Check("涨价日结有回声", InnForecast.ResolveText(priceDay).Contains("2"), true);
        Check("节日日结有回声", InnForecast.ResolveText(festivalDay).Contains("+4"), true);
        Check("淡日日结有回声", InnForecast.ResolveText(quietDay).Contains("−2"), true);
        Check("平日日结无内容", InnForecast.ResolveText(plainDay), string.Empty);

        // ── 6. 采买倍率真的进价：涨价日同一批货更贵 ──
        InnInventory normal = new InnInventory();
        int baseCost = normal.RestockCost();
        InnInventory hiked = new InnInventory();
        hiked.PriceMultiplier = InnForecast.PriceHikeMultiplier;
        int hikedCost = hiked.RestockCost();
        Check("涨价后到货更贵", hikedCost > baseCost, true);
        Check("涨价后花费正好翻倍", hikedCost, baseCost * 2);

        InnInventory manual = new InnInventory();
        int buyBase = manual.Buy(IngredientType.Rice, 2, out int addedBase);
        InnInventory manualHiked = new InnInventory();
        manualHiked.PriceMultiplier = 1.5f;
        int buyHiked = manualHiked.Buy(IngredientType.Rice, 2, out int addedHiked);
        Check("手动采买数量不变", addedBase, addedHiked);
        Check("手动采买涨价更贵", buyHiked > buyBase, true);

        // 倍率下限：不能因为配置写 0 而让食材免费
        InnInventory zero = new InnInventory();
        zero.PriceMultiplier = 0f;
        Check("倍率 0 时单价仍 ≥1", zero.RestockCost() > 0, true);

        if (failures.Count > 0)
        {
            Debug.LogError($"[自检 前瞻风闻] {passed} 通过，{failures.Count} 失败：\n" + string.Join("\n", failures));
        }
        else
        {
            Debug.Log($"[自检 前瞻风闻] {passed} 条断言全部通过");
        }
    }
}
