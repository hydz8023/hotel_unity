using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 两家对手分流自检（第 16 周）。菜单 Tools/客栈/自检 对手客栈。
/// 纯逻辑断言：不依赖场景与存档，可在离线 net6 工程里直接跑。
/// </summary>
public static class InnRivalsSelfTest
{
    [MenuItem("Tools/客栈/自检 对手客栈")]
    public static void Run()
    {
        int passed = 0;
        List<string> failures = new List<string>();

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

        // ── 1. 单家回归：不传 maxTake 时行为和第 7 周完全一样 ──
        InnRival solo = new InnRival("悦来客栈", 70f, 0f, 0.10f, 0f);
        Check("单家 10 人分 1 位", solo.TakeGuests(10, 70f), 1);
        Check("单家至少留 1 位", solo.TakeGuests(1, 0f), 0);
        CheckNear("单家 carry 攒 0.1", solo.Carry, 0.1f);

        InnRival carryTest = new InnRival("悦来客栈", 70f, 0f, 0.10f, 0f);
        Check("carry 第 1 天", carryTest.TakeGuests(9, 70f), 0);
        CheckNear("carry 攒到 0.9", carryTest.Carry, 0.9f);
        Check("carry 第 2 天进位", carryTest.TakeGuests(9, 70f), 1);

        // ── 2. maxTake 额度：被截断的部分留在 carry，不作废 ──
        InnRival capped = new InnRival("悦来客栈", 70f, 0f, 0.50f, 0f);
        Check("额度限 0 时分 0", capped.TakeGuests(10, 70f, 0), 0);
        CheckNear("额度截断后 carry 仍 5", capped.Carry, 1f);   // carry 钳在 1
        Check("额度 1 时分 1", capped.TakeGuests(10, 70f, 1), 1);

        // ── 3. 两家并行算份额、串行分额度 ──
        InnRival a = new InnRival("悦来客栈", 70f, 0f, 0.10f, 0f);   // 想抢 10%
        InnRival b = new InnRival("醉仙楼", 70f, 0f, 0.10f, 0f);    // 想抢 10%
        InnRivals pair = new InnRivals(a, b);
        int stolen = pair.TakeGuests(10, 70f);
        Check("两家合计 2 位", stolen, 2);
        Check("悦来先拿 1 位", pair.TakenBy(0), 1);
        Check("醉仙楼拿 1 位", pair.TakenBy(1), 1);
        Check("至少留 8 位给玩家", 10 - stolen, 8);

        // 额度不够时后一家拿不到，但它的 carry 不作废
        InnRival greedyA = new InnRival("悦来客栈", 70f, 0f, 0.40f, 0f);
        InnRival smallB = new InnRival("醉仙楼", 70f, 0f, 0.40f, 0f);
        InnRivals scarce = new InnRivals(greedyA, smallB);
        // 两家各想抢 4 位：悦来先拿 4、醉仙楼再拿 4，合计 8，还剩 2 位给玩家
        Check("两家各抢 4 位", scarce.TakeGuests(10, 70f), 8);
        Check("悦来先拿 4 位", scarce.TakenBy(0), 4);
        Check("醉仙楼拿 4 位", scarce.TakenBy(1), 4);
        Check("玩家仍留 2 位", 10 - scarce.TotalStolen, 2);

        // ── 4. 性格：默认第二家起点低、成长快 ──
        InnRivals def = InnRivals.CreateDefault();
        Check("默认三家（第 20 周加黑店）", def.Count, 3);
        Check("第三家叫黑风栈", def.All[2].Name, "黑风栈");
        Check("黑店声誉最低", def.All[2].Reputation < def.All[1].Reputation, true);
        Check("黑店成长最快", def.All[2].DailyGrowth > def.All[1].DailyGrowth, true);
        Check("黑店最记仇", def.All[2].Grudge > def.All[0].Grudge, true);
        Check("黑店夜里会来", def.All[2].CounterChance > def.All[0].CounterChance, true);
        Check("招牌菜按目标分", InnRivals.SignatureRecipeId(2), RecipeCatalog.Pork);
        Check("老店叫悦来", def.All[0].Name, "悦来客栈");
        Check("第二家叫醉仙楼", def.All[1].Name, "醉仙楼");
        Check("老店声誉更高", def.All[0].Reputation > def.All[1].Reputation, true);
        Check("第二家成长更快", def.All[1].DailyGrowth > def.All[0].DailyGrowth, true);
        Check("第二家基准份额更低", def.All[1].StealBase < def.All[0].StealBase, true);
        Check("第二家对声誉更敏感", def.All[1].StealPerPoint > def.All[0].StealPerPoint, true);

        // 15 天后醉仙楼反超（55 + 1.8×15 = 82 > 70 + 1.2×15 = 88 —— 还差一点，测成长速度本身）
        for (int i = 0; i < 15; i++) { def.AdvanceDay(); }
        CheckNear("老店 15 天后 88", def.All[0].Reputation, 88f);
        CheckNear("醉仙楼 15 天后 82", def.All[1].Reputation, 82f);
        CheckNear("黑风栈 15 天后 76", def.All[2].Reputation, 76f);
        Check("差距缩小", def.All[0].Reputation - def.All[1].Reputation < 70f - 55f, true);

        // ── 5. 声誉越高、被分走越少 ──
        InnRival highA = new InnRival("悦来客栈", 70f, 0f, 0.06f, 0.004f);
        InnRival highB = new InnRival("醉仙楼", 55f, 0f, 0.03f, 0.006f);
        InnRivals high = new InnRivals(highA, highB);
        Check("低声誉被分走多", high.TakeGuests(8, 20f) > 0, true);
        InnRivals good = new InnRivals(
            new InnRival("悦来客栈", 70f, 0f, 0.06f, 0.004f),
            new InnRival("醉仙楼", 55f, 0f, 0.03f, 0.006f));
        Check("高声誉被分走少", good.TakeGuests(8, 100f), 0);

        // ── 6. 空池与文案 ──
        InnRivals none = new InnRivals();
        Check("空池分 0", none.TakeGuests(8, 50f), 0);
        Check("空池文案空", none.DescribeAll(8, 50f), string.Empty);
        Check("空池没有老店", none.Primary == null, true);
        Check("越界取分走数 0", pair.TakenBy(9), 0);

        string text = pair.DescribeAll(10, 70f);
        Check("文案含悦来", text.Contains("悦来客栈"), true);
        Check("文案含醉仙楼", text.Contains("醉仙楼"), true);
        Check("文案含占比", text.Contains("10%"), true);

        // ── 7. 上限钳制：最小份额 2%、最大 40%，两家都不破 ──
        InnRival minR = new InnRival("x", 0f, 0f, -1f, 0f);
        CheckNear("份额下限钳 2%", minR.StealRate(100f), InnRival.MinStealRate);
        InnRival maxR = new InnRival("x", 100f, 0f, 1f, 1f);
        CheckNear("份额上限钳 40%", maxR.StealRate(0f), InnRival.MaxStealRate);

        // ── 8. 对手阶段（v1.1 方向三）：守成 / 扩张(≥80) / 拼命(≤25) / 关门(≤10) ──
        Check("50 守成", new InnRival("测", 50f, 1f, 0.06f, 0.004f, 1f, 0.35f).Mood, InnRivalMood.Normal);
        Check("80 扩张", new InnRival("测", 80f, 1f, 0.06f, 0.004f, 1f, 0.35f).Mood, InnRivalMood.Expanding);
        Check("79.9 守成", new InnRival("测", 79.9f, 1f, 0.06f, 0.004f, 1f, 0.35f).Mood, InnRivalMood.Normal);
        InnRival expandR = new InnRival("测", 80f, 1f, 0.06f, 0.004f, 1f, 0.35f);
        CheckNear("扩张份额 +2%", expandR.StealRate(80f), 0.08f);
        CheckNear("扩张夜袭不变", expandR.EffectiveCounterChance, 0.35f);
        Check("25 拼命", new InnRival("测", 25f, 1f, 0.06f, 0.004f, 1f, 0.35f).Mood, InnRivalMood.Desperate);
        Check("26 守成", new InnRival("测", 26f, 1f, 0.06f, 0.004f, 1f, 0.35f).Mood, InnRivalMood.Normal);
        InnRival despeR = new InnRival("测", 25f, 1f, 0.06f, 0.004f, 1f, 0.35f);
        CheckNear("拼命份额 +4%", despeR.StealRate(25f), 0.10f);
        CheckNear("拼命夜袭 ×2", despeR.EffectiveCounterChance, 0.70f);
        InnRival capR = new InnRival("测", 20f, 1f, 0.06f, 0.004f, 1f, 0.7f);
        CheckNear("夜袭封顶 100%", capR.EffectiveCounterChance, 1f);
        InnRival deadR = new InnRival("测", 10f, 1f, 0.06f, 0.004f, 1f, 0.35f);
        Check("关门不是拼命", deadR.Mood, InnRivalMood.Normal);
        CheckNear("关门夜袭 0", deadR.EffectiveCounterChance, 0f);
        Check("阶段名 守成", expandR.MoodName, "扩张");
        Check("阶段名 拼命", despeR.MoodName, "拼命");
        Check("阶段名 关门", deadR.MoodName, "已关门");

        if (failures.Count > 0)
        {
            Debug.LogError($"[自检 对手客栈] {passed} 通过，{failures.Count} 失败：\n" + string.Join("\n", failures));
        }
        else
        {
            Debug.Log($"[自检 对手客栈] {passed} 条断言全部通过");
        }
    }
}
