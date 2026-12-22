using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 委托 / 声誉 / 对街对手自检（v0.3 第 7 周）。
/// 菜单：Tools/客栈/自检 委托与对手
///
/// 这三个都是纯 C# 模型（InnRival / InnReputation / InnQuestLog），没有 MonoBehaviour 依赖，
/// 所以能在这里把「分流公式」「进度推进」「奖励文案」逐条断言，不用进 Play 模式。
/// </summary>
public static class InnProgressSelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 委托与对手")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckRival();
        CheckReputation();
        CheckQuestLog();
        CheckCatalog();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== 委托与对手自检 ===");
        sb.AppendLine($"通过 {passed}，失败 {failures.Count}");
        if (failures.Count > 0)
        {
            sb.AppendLine();
            for (int i = 0; i < failures.Count; i++)
            {
                sb.AppendLine("  ✗ " + failures[i]);
            }

            Debug.LogError(sb.ToString());
        }
        else
        {
            Debug.Log(sb.ToString());
        }
    }

    // ── 对街分流 ────────────────────────────────────────
    private static void CheckRival()
    {
        InnRival rival = new InnRival("悦来客栈", 70f, 1.2f, 0.06f, 0.004f);

        // 声誉相等 → 只吃基准份额
        float parity = rival.StealRate(70f);
        Check("声誉相等时份额 = 基准份额", Mathf.RoundToInt(parity * 1000f), 60);

        // 玩家声誉比对街低 20 点 → 多分走 8%
        Check("落后 20 点份额 14%", Mathf.RoundToInt(rival.StealRate(50f) * 1000f), 140);

        // 玩家大幅领先 → 触底（对街老店总有底子，不会归零）
        Check("领先 40 点时份额触底", Mathf.RoundToInt(rival.StealRate(100f) * 1000f),
            Mathf.RoundToInt(InnRival.MinStealRate * 1000f));

        // 玩家崩盘 + 对街极强 → 触顶（份额不会超过 MaxStealRate）
        InnRival strong = new InnRival("黑店", 100f, 0f, 0.06f, 0.01f);
        Check("声誉崩盘时份额触顶", Mathf.RoundToInt(strong.StealRate(0f) * 1000f),
            Mathf.RoundToInt(InnRival.MaxStealRate * 1000f));

        Check("本镇无人时不产客流", rival.TakeGuests(0, 50f), 0);

        // 至少给玩家留 1 位
        InnRival greedy = new InnRival("黑店", 100f, 0f, 0.9f, 0.01f);
        Check("极端劣势也至少留 1 位客", greedy.TakeGuests(1, 0f), 0);

        // 小数池：每天只分 6%，6 位客流连着几天必然凑出整位
        InnRival slow = new InnRival("慢店", 70f, 0f, 0.06f, 0f);
        int total = 0;
        for (int day = 0; day < 10; day++)
        {
            total += slow.TakeGuests(6, 70f);
        }

        Check("十天按 6% 分账至少凑出 3 位（小数池生效）", total >= 3, true);
        Check("十天不会多过分账上限（≤6 位）", total <= 6, true);

        // 跨日成长
        rival.AdvanceDay();
        Check("对街每天成长 1.2", Mathf.RoundToInt(rival.Reputation * 10f), 712);

        Check("描述里带对街名字", rival.DescribeSteal(1, 7, 60f).Contains("悦来客栈"), true);
        Check("没抢到时给出说明", rival.DescribeSteal(0, 7, 60f).Contains("没抢到"), true);
    }

    // ── 声誉 ────────────────────────────────────────────
    private static void CheckReputation()
    {
        InnReputation rep = new InnReputation();
        Check("声誉初始 50", rep.Rounded, 50);

        rep.OnServed();
        // 第 23 周加递减收益：50 分时 1.5 × (1 − 0.7×50/120) = 1.0625
        Check("接一位客人 +1.06（递减）", rep.Rounded, 51);

        rep.OnLost(GuestFailBehavior.BadReview);
        Check("差评 -3", rep.Rounded, 48);

        rep.OnLost(GuestFailBehavior.CauseTrouble);
        Check("闹事 -5", rep.Rounded, 43);

        rep.Add(200f);
        Check("声誉上限 120", rep.Rounded, 120);

        rep.Add(-500f);
        Check("声誉下限 0", rep.Rounded, 0);

        rep.ResetTo();
        Check("Reset 回到 50", rep.Rounded, 50);

        // 第 23 周：上限 100 → 120，档位阈值等比放大（开局 50 仍是「初露头角」）
        Check("96 以上是名动一方", InnReputation.Tier(100f), "名动一方");
        Check("76 是小有名气", InnReputation.Tier(80f), "小有名气");
        Check("50 是初露头角", InnReputation.Tier(50f), "初露头角");
        Check("低分是声名狼藉", InnReputation.Tier(20f), "声名狼藉");
    }

    // ── 委托进度 ────────────────────────────────────────
    private static void CheckQuestLog()
    {
        InnQuestLog log = new InnQuestLog(InnQuestCatalog.BuildAll());
        Check("初始没有已完成委托", log.CompletedCount, 0);
        // 第 18 周：主线 8 + 支线 7 = 15（删掉了与主线第一章重复的「初来乍到」）
        Check("委托总数 19", log.TotalCount, 19);

        // 普通接待 3 位 → 初来乍到完成，且只完成这一条
        List<InnQuest> done = null;
        for (int i = 0; i < 3; i++)
        {
            done = log.RegisterServe("traveler");
        }

        Check("接待 3 位后完成 1 条", log.CompletedCount, 1);
        Check("完成的是主线「开门迎客」", done != null && done.Count == 1 && done[0].id == InnQuestCatalog.MainServeId, true);

        // 普通旅人不推进侠客/文人委托
        InnQuestState swordsman = log.Find(InnQuestCatalog.SwordsmanId);
        Check("旅人不推进侠客委托", swordsman.progress, 0);

        // 3 位侠客 → 兵器无缺
        for (int i = 0; i < 3; i++)
        {
            log.RegisterServe("swordsman");
        }

        Check("3 位侠客完成兵器无缺", log.Find(InnQuestCatalog.SwordsmanId).done, true);

        // 2 位文人 → 静室生香
        for (int i = 0; i < 2; i++)
        {
            log.RegisterServe("scholar");
        }

        Check("2 位文人完成静室生香", log.Find(InnQuestCatalog.ScholarId).done, true);

        // 日盈利取历史最好，不累加（目标值见 InnQuestCatalog.DayProfitTarget）
        log.RegisterDay(45, 55);
        Check("首次日盈利记录 45", log.Find(InnQuestCatalog.DayProfitId).progress, 45);
        Check("未达目标不完成日进斗金", log.Find(InnQuestCatalog.DayProfitId).done, false);
        log.RegisterDay(30, 56);
        Check("较差的一天不覆盖记录", log.Find(InnQuestCatalog.DayProfitId).progress, 45);
        log.RegisterDay(InnQuestCatalog.DayProfitTarget, 55);
        Check("达到目标即完成日进斗金", log.Find(InnQuestCatalog.DayProfitId).done, true);

        // 声誉线：上面几次传入的声誉分别是 55/56/55，都低于目标（60）
        Check("声誉未达标时口碑在外未完成", log.Find(InnQuestCatalog.ReputationId).done, false);
        log.RegisterDay(0, InnQuestCatalog.ReputationTarget);
        Check("声誉达标完成口碑在外", log.Find(InnQuestCatalog.ReputationId).done, true);

        // 首条主线 + 4 条支线（侠客/文人/日盈利/声誉）；主线其余条目要等级与扩建，这里没喂
        Check("已完成 5 条", log.CompletedCount, 5);

        // 完成后的进度不再超过目标（面板显示 3/3 而不是 4/3）
        InnQuestState first = log.Find(InnQuestCatalog.MainServeId);
        log.RegisterServe("traveler");
        Check("已完成委托进度封顶", first.progress, first.quest.target);

        // 重开
        log.Reset();
        Check("Reset 后没有完成项", log.CompletedCount, 0);
        Check("Reset 后开门迎客进度归零", log.Find(InnQuestCatalog.MainServeId).progress, 0);
    }

    // ── 委托表 ──────────────────────────────────────────
    private static void CheckCatalog()
    {
        List<InnQuest> quests = InnQuestCatalog.BuildAll();
        Check("委托数 19 条", quests.Count, 19);

        HashSet<string> ids = new HashSet<string>();
        bool unique = true;
        bool targetsPositive = true;
        bool rewardFilled = true;
        for (int i = 0; i < quests.Count; i++)
        {
            if (!ids.Add(quests[i].id)) unique = false;
            if (quests[i].target <= 0) targetsPositive = false;
            if (quests[i].rewardSilver <= 0 && quests[i].rewardReputation <= 0f && !quests[i].GrantsFurniture)
            {
                rewardFilled = false;
            }
        }

        Check("id 唯一", unique, true);
        Check("目标值都大于 0", targetsPositive, true);
        Check("每条都有奖励", rewardFilled, true);

        InnQuest sample = null;
        InnQuest first = null;
        for (int i = 0; i < quests.Count; i++)
        {
            if (quests[i].id == InnQuestCatalog.SwordsmanId) sample = quests[i];
            if (quests[i].id == InnQuestCatalog.MainServeId) first = quests[i];
        }

        Check("找得到侠客委托", sample != null, true);
        Check("侠客委托带家具奖励", sample != null && sample.GrantsFurniture, true);
        Check("奖励文案含银两与家具",
            sample != null && sample.RewardText.Contains("两") && sample.RewardText.Contains("×1"), true);

        Check("找得到主线首条", first != null, true);
        Check("进度文案格式", first != null ? first.ProgressText(2) : null, "接待 3 位客人  2/3");
        Check("进度超目标时截断", first != null ? first.ProgressText(9) : null, "接待 3 位客人  3/3");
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
