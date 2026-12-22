using System.Collections.Generic;
using UnityEditor;

/// <summary>
/// 包打听 / 情报 / 五章主线 / 结局 / 开局剧本自检（第 21 周）。
/// 菜单 Tools/客栈/自检 包打听与主线。
///
/// 与离线断言同一套口径：判定都是纯函数，这里只验「接线后口径没漂」——
/// 委托扩到 19 条、章节门到第 5 章、结局阈值仍读正邪秤、剧本银两与声誉的取舍。
/// </summary>
public static class InnIntelSelfTest
{
    private static int passed;
    private static readonly List<string> failures = new List<string>();

    private static void Check(string label, object actual, object expected)
    {
        if (Equals(actual, expected)) { passed++; return; }
        failures.Add($"{label}: 期望 {expected}, 实际 {actual}");
    }

    private static void CheckNear(string label, float actual, float expected)
    {
        if (UnityEngine.Mathf.Abs(actual - expected) < 0.001f) { passed++; return; }
        failures.Add($"{label}: 期望 {expected}, 实际 {actual}");
    }

    [MenuItem("Tools/客栈/自检 包打听与主线")]
    public static void Run()
    {
        passed = 0;
        failures.Clear();

        // ── 1. 乞儿链 → 包打听 ──
        Check("乞儿链缺一不可", InnAnalystBook.CanHire(true, true, false), false);
        Check("乞儿链全完成", InnAnalystBook.CanHire(true, true, true), true);
        InnAnalystBook book = new InnAnalystBook();
        Check("未雇", book.Hired, false);
        Check("门槛不足拒", book.TryHire(true, false, true, 3), false);
        Check("门槛齐可雇", book.TryHire(true, true, true, 3), true);
        Check("入职日", book.HiredDay, 3);
        Check("重复雇拒", book.TryHire(true, true, true, 9), false);
        Check("导出", book.Export(), "1:3");
        InnAnalystBook restored = new InnAnalystBook();
        restored.Import("1:3");
        Check("读档已雇", restored.Hired, true);
        restored.Import("");
        Check("旧档未雇", restored.Hired, false);
        restored.Import("1:-2");
        Check("负日兜底", restored.HiredDay, 1);

        // ── 2. 晨报上限 ──
        Check("没雇风闻限1", InnIntelRules.OldRumorLimit(false), 1);
        Check("雇了不限", InnIntelRules.OldRumorLimit(true), int.MaxValue);
        Check("没雇推1条", InnIntelRules.RumorsToPush(false, 9), 1);
        Check("雇了推2条", InnIntelRules.RumorsToPush(true, 9), 2);
        Check("没雇不给昨夜", InnIntelRules.ShowsNightReport(false), false);
        Check("空夜账写平静", InnIntelRules.DescribeNightReport(new string[0]), "昨夜无事，对街没动静");
        Check("分客点名", InnIntelRules.DescribeFlow(2,
            new[] { "悦来客栈", "醉仙楼" }, new[] { 2, 0 }), "今晨分客：对街抢走 2 位，悦来客栈 2 位");

        // ── 3. 五章主线 ──
        Check("章节数5", InnStory.ChapterCount, 5);
        Check("第四章有委托", InnStory.Chapter(4).QuestCount, 2);
        Check("第五章有委托", InnStory.Chapter(5).QuestCount, 2);
        Check("章节位置", InnStory.Position(5), "第 5 / 5 章");

        var all = InnQuestCatalog.BuildAll();
        InnQuestLog log = new InnQuestLog(all);
        Check("委托19条", all.Count, 19);
        Check("主线12条", CountMain(log), 12);
        Check("开局第一章", log.CurrentChapter, 1);
        Check("第四章锁着", log.Find(InnQuestCatalog.MainAnalystId).locked, true);
        Check("第五章锁着", log.Find(InnQuestCatalog.MainEndingId).locked, true);

        // 快照目标：包打听入职 + 昨夜动向份数（与委托板调用同一签名）
        Check("入职推进第4章", log.RegisterMilestone(1, 0, 0, true, 0).Count, 0); // 第4章还锁着
        Check("入职未越章节门", log.Find(InnQuestCatalog.MainAnalystId).done, false);

        // ── 4. 结局 ──
        Check("中立", InnEndingRules.Decide(0), InnEnding.Neutral);
        Check("侠义过线", InnEndingRules.Decide(InnAlignment.JustThreshold), InnEnding.Just);
        Check("邪道过线", InnEndingRules.Decide(InnAlignment.WickedThreshold), InnEnding.Wicked);
        Check("侠义差一分", InnEndingRules.Decide(InnAlignment.JustThreshold - 1), InnEnding.Neutral);
        InnEndingBook endings = new InnEndingBook();
        Check("无结局", endings.Reached, false);
        Check("达成", endings.TryReach(InnEnding.Just), true);
        Check("不重复", endings.TryReach(InnEnding.Wicked), false);
        Check("结局保持", endings.ReachedEnding, InnEnding.Just);

        // ── 5. 开局剧本 ──
        Check("剧本2个", InnScenarioTable.Count, 2);
        Check("破败银150", InnScenarioTable.Get(InnScenario.Roadside).silver, 150);
        Check("破败声誉45", InnScenarioTable.Get(InnScenario.Roadside).reputation, 45f);
        Check("繁华银90", InnScenarioTable.Get(InnScenario.Prosperous).silver, 90);
        Check("繁华声誉60", InnScenarioTable.Get(InnScenario.Prosperous).reputation, 60f);
        Check("脏值兜破败", InnScenarioTable.FromValue(99), InnScenario.Roadside);
        Check("脏索引兜破败", InnScenarioTable.At(-1).scenario, InnScenario.Roadside);

        // ── 6. 存档 ──
        Check("存档v12", InnLayoutData.CurrentVersion, 12);
        InnLayoutData fresh = new InnLayoutData();
        Check("新档无包打听", fresh.analystState, "");
        Check("新档无结局", fresh.endingId, "");
        Check("新档无剧本id", fresh.scenarioId, "");

        string report = $"[包打听与主线自检] {passed} 通过，{failures.Count} 失败";
        if (failures.Count > 0)
        {
            for (int i = 0; i < failures.Count; i++)
            {
                report += "\n  FAIL " + failures[i];
            }
            UnityEngine.Debug.LogError(report);
        }
        else
        {
            UnityEngine.Debug.Log(report);
        }
    }

    private static int CountMain(InnQuestLog log)
    {
        int n = 0;
        for (int i = 0; i < log.States.Count; i++)
        {
            if (log.States[i].quest != null && log.States[i].quest.IsMain)
            {
                n++;
            }
        }
        return n;
    }
}
