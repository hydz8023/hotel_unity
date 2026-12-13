using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 主线 / 支线 / 图鉴 / 成就自检（第 18 周）。菜单 Tools/客栈/自检 主线与成就。
///
/// 钉死四件事：
/// 1. 委托表结构（16 条、id 不重、章节归属、乞儿链前置）；
/// 2. **章节门**：第 N 章在第 N-1 章完成前锁着（不锁就会「看不见却照拿奖励」）；
/// 3. 前置链：乞儿入行三步必须按顺序开；
/// 4. 成就条件：手搓快照逐条验，且 <see cref="InnAchievementRules.Check"/> 是纯函数、重复调用不重复返回。
///
/// 自检**不写** PlayerPrefs：成就走 Check 而不是 Evaluate，图鉴只验 catalog 与规则。
/// </summary>
public static class InnStorySelfTest
{
    [MenuItem("Tools/客栈/自检 主线与成就")]
    public static void Run()
    {
        int passed = 0;
        List<string> failures = new List<string>();

        void Check(string label, object actual, object expected)
        {
            if (Equals(actual, expected)) { passed++; return; }
            failures.Add($"{label}：期望 {expected}，实际 {actual}");
        }

        // ── 1. 委托表结构 ──
        List<InnQuest> all = InnQuestCatalog.BuildAll();
        Check("委托总数", all.Count, 19);

        HashSet<string> ids = new HashSet<string>();
        int mainCount = 0;
        int sideCount = 0;
        for (int i = 0; i < all.Count; i++)
        {
            InnQuest quest = all[i];
            Check($"id 不重 {quest.id}", ids.Add(quest.id), true);
            Check($"目标为正 {quest.id}", quest.target > 0, true);
            Check($"有奖励 {quest.id}", quest.rewardSilver > 0 || quest.GrantsFurniture, true);
            if (quest.IsMain) mainCount++; else sideCount++;
        }

        Check("主线条数", mainCount, 12);
        Check("支线条数", sideCount, 7);

        // 章节归属：三章各有委托，且章号连续
        for (int c = 1; c <= InnStory.ChapterCount; c++)
        {
            InnChapter chapter = InnStory.Chapter(c);
            Check($"第 {c} 章存在", chapter != null, true);
            if (chapter == null) continue;
            Check($"第 {c} 章有委托", chapter.QuestCount > 0, true);

            for (int i = 0; i < chapter.questIds.Length; i++)
            {
                InnQuest quest = null;
                for (int k = 0; k < all.Count; k++)
                {
                    if (all[k].id == chapter.questIds[i]) { quest = all[k]; break; }
                }

                Check($"章 {c} 的 {chapter.questIds[i]} 在表里", quest != null, true);
                if (quest != null)
                {
                    Check($"章 {c} 的 {quest.id} 章号一致", quest.chapter, c);
                }
            }
        }

        // 乞儿入行链：三步、后两步有前置
        InnQuest feed = Find(all, InnQuestCatalog.BeggarFeedId);
        InnQuest ear = Find(all, InnQuestCatalog.BeggarEarId);
        InnQuest guard = Find(all, InnQuestCatalog.BeggarGuardId);
        Check("乞儿链第一步存在", feed != null, true);
        Check("乞儿链第二步存在", ear != null, true);
        Check("乞儿链第三步存在", guard != null, true);
        Check("第二步前置", ear != null ? ear.requiresId : null, InnQuestCatalog.BeggarFeedId);
        Check("第三步前置", guard != null ? guard.requiresId : null, InnQuestCatalog.BeggarEarId);
        Check("第三步盯踢馆", guard != null ? guard.eventId : null, InnEventCatalog.ChallengeId);

        // ── 2. 章节门 ──
        InnQuestLog log = new InnQuestLog(all);
        Check("开局在第 1 章", log.CurrentChapter, 1);
        Check("第 1 章未完成", log.ChapterDone(1), false);
        Check("第二章锁着", log.Find(InnQuestCatalog.MainReputationId).locked, true);
        Check("第一章开着", log.Find(InnQuestCatalog.MainServeId).locked, false);

        // 第 2 章的「声誉 70」是快照目标：不锁的话开局就会被日结算白送
        log.RegisterDay(0, 90);
        Check("章节门挡住白送", log.Find(InnQuestCatalog.MainReputationId).done, false);

        // 通关第一章：接待 3 位 + 升到 2 级
        log.RegisterServe("traveler");
        log.RegisterServe("traveler");
        log.RegisterServe("traveler");
        Check("第一章第一条完成", log.Find(InnQuestCatalog.MainServeId).done, true);
        log.RegisterMilestone(2, 0, 0);
        Check("第一章第二条完成", log.Find(InnQuestCatalog.MainRank2Id).done, true);
        Check("第一章完成", log.ChapterDone(1), true);
        Check("第二章解锁", log.Find(InnQuestCatalog.MainReputationId).locked, false);
        Check("当前章推进到 2", log.CurrentChapter, 2);
        Check("已完成章节数", log.ChapterDoneCount, 1);

        // 解锁后同样的快照立刻能完成（进度是覆盖不是累加）
        log.RegisterMilestone(2, 0, 0);
        log.RegisterDay(0, 90);
        Check("第二章声誉目标完成", log.Find(InnQuestCatalog.MainReputationId).done, true);

        // ── 3. 前置链 ──
        InnQuestLog chain = new InnQuestLog(all);
        Check("乞儿第二步锁着", chain.Find(InnQuestCatalog.BeggarEarId).locked, true);
        chain.RegisterServe("beggar");
        chain.RegisterServe("beggar");
        chain.RegisterServe("beggar");
        Check("乞儿第一步完成", chain.Find(InnQuestCatalog.BeggarFeedId).done, true);
        Check("乞儿第二步解锁", chain.Find(InnQuestCatalog.BeggarEarId).locked, false);

        // 风闻是快照：解锁前读到 8 条也不算数，解锁后下一次 tick 才算
        chain.RegisterMilestone(1, 0, 8);
        Check("乞儿第二步按风闻完成", chain.Find(InnQuestCatalog.BeggarEarId).done, true);
        Check("乞儿第三步解锁", chain.Find(InnQuestCatalog.BeggarGuardId).locked, false);
        chain.RegisterEvent("thief");
        Check("别的事件不算踢馆", chain.Find(InnQuestCatalog.BeggarGuardId).done, false);
        chain.RegisterEvent(InnEventCatalog.ChallengeId);
        Check("踢馆算数", chain.Find(InnQuestCatalog.BeggarGuardId).done, true);

        // 重开一局：进度与锁全部归零
        chain.Reset();
        Check("重开后归零", chain.CompletedCount, 0);
        Check("重开后第二步锁回去", chain.Find(InnQuestCatalog.BeggarEarId).locked, true);

        // ── 4. 成就 ──
        Check("成就条数", InnAchievementCatalog.Count, 12);
        HashSet<string> achvIds = new HashSet<string>();
        for (int i = 0; i < InnAchievementCatalog.Count; i++)
        {
            InnAchievement achievement = InnAchievementCatalog.At(i);
            Check($"成就 id 不重 {achievement.id}", achvIds.Add(achievement.id), true);
            Check($"成就有奖励 {achievement.id}",
                achievement.rewardSilver > 0 || achievement.GrantsFurniture || !string.IsNullOrEmpty(achievement.titleAward), true);
            Check($"成就未达成判定为空 {achievement.id}", achievement.IsMet(default), false);
        }

        // 空快照：一条都不该解锁
        Check("空快照零解锁", InnAchievementRules.Check(default, null).Count, 0);

        InnProgressSnapshot snapshot = new InnProgressSnapshot
        {
            servedTotal = 50,
            maxDayProfit = 100,
            reputation = 85,
            rank = 4,
            expansions = 4,
            guestsMet = 8,
            guestsTotal = 8,
            furnitureOwned = 5,
            furnitureTotal = 17,
            rumorsRead = 10,
            rumorsTotal = 10,
            alignmentAbs = 60,
            challengeWins = 1,
            staffOnDuty = InnAchievementCatalog.AllStaffMask,
            friendlyFactions = 4
        };

        List<InnAchievement> fresh = InnAchievementRules.Check(snapshot, null);
        Check("满配快照全解锁", fresh.Count, 12);

        // 幂等：已解锁的不再返回
        HashSet<string> unlocked = new HashSet<string>();
        for (int i = 0; i < fresh.Count; i++) unlocked.Add(fresh[i].id);
        Check("重复判定不重发", InnAchievementRules.Check(snapshot, unlocked).Count, 0);

        // 单条边界：只差一位客人就不算集齐
        InnProgressSnapshot almost = snapshot;
        almost.guestsMet = 7;
        List<InnAchievement> partial = InnAchievementRules.Check(almost, null);
        bool codexUnlocked = false;
        for (int i = 0; i < partial.Count; i++)
        {
            if (partial[i].id == InnAchievementCatalog.CodexGuestId) codexUnlocked = true;
        }

        Check("差一位不解锁图鉴成就", codexUnlocked, false);

        // 五岗：少一个就不算
        InnProgressSnapshot four = snapshot;
        four.staffOnDuty = InnAchievementCatalog.AllStaffMask & ~16;
        List<InnAchievement> staffPartial = InnAchievementRules.Check(four, null);
        bool staffUnlocked = false;
        for (int i = 0; i < staffPartial.Count; i++)
        {
            if (staffPartial[i].id == InnAchievementCatalog.StaffId) staffUnlocked = true;
        }

        Check("四岗不解锁五岗成就", staffUnlocked, false);

        // 称号只来自两条成就
        Check("称号条数", CountAwards(), 2);

        string report = $"[主线与成就自检] {passed} 通过，{failures.Count} 失败";
        if (failures.Count == 0)
        {
            Debug.Log(report);
        }
        else
        {
            for (int i = 0; i < failures.Count; i++)
            {
                Debug.LogError("  " + failures[i]);
            }

            Debug.LogError(report);
        }
    }

    private static InnQuest Find(List<InnQuest> all, string id)
    {
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].id == id)
            {
                return all[i];
            }
        }

        return null;
    }

    private static int CountAwards()
    {
        int n = 0;
        for (int i = 0; i < InnAchievementCatalog.Count; i++)
        {
            if (!string.IsNullOrEmpty(InnAchievementCatalog.At(i).titleAward))
            {
                n++;
            }
        }

        return n;
    }
}
