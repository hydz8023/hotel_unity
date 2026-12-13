using System.Collections.Generic;

/// <summary>
/// 委托表：v0.3 的 5 条基础支线 + 第 18 周的主线 8 条与「乞儿入行」链 3 条。
/// 写作口径与风闻一致 —— 每条都对应一个**已经实现**的动作，奖励只给三种东西：银两 / 声誉 / 单件家具。
///
/// 数值小心思：
/// - 前两条是「开口就能完成」的引导（接待 3 位、3 位侠客），让玩家知道委托存在；
/// - 中间两条逼玩家往某个方向布置（屏风 / 兵器架），和尊需求标签呼应；
/// - 最后一条盯长期线（单日盈利、声誉），把「多接客」和「口碑」接上。
/// 银两总额刻意压在一日收入的一半左右：委托是奖励，不能把「钱稀缺」这件事抹平。
///
/// 第 18 周加主线时守住同一条：**主线不额外给钱**，它给的是「下一步该干什么」。
/// 章末那条（升到 N 级）奖励略厚，是因为升级本身已经把玩家的钱掏空了。
/// </summary>
public static class InnQuestCatalog
{
    public const string BedId = "bed_01";
    public const string BedName = "床";
    public const string ScreenId = "screen_01";
    public const string ScreenName = "屏风";
    public const string WeaponRackId = "weapon_rack_01";
    public const string WeaponRackName = "兵器架";
    public const string DeluxeBedId = "bed_02";
    public const string DeluxeBedName = "雕花床";

    /// <summary>累计接待 3 位侠客。</summary>
    public const string SwordsmanId = "swordsman_three";

    /// <summary>累计接待 2 位文人。</summary>
    public const string ScholarId = "scholar_two";

    /// <summary>单日盈利达到该值。</summary>
    public const string DayProfitId = "day_profit";

    /// <summary>声誉达到该值。</summary>
    public const string ReputationId = "reputation_60";

    // ── 主线（第 18 周）：id 以 main_ 开头，chapter 标它是第几章 ──

    /// <summary>第一章：接待 3 位客人。</summary>
    public const string MainServeId = "main_serve";

    /// <summary>第一章：升到小店（2 级）。</summary>
    public const string MainRank2Id = "main_rank2";

    /// <summary>第二章：声誉 70。</summary>
    public const string MainReputationId = "main_reputation_70";

    /// <summary>第二章：扩建 2 次。</summary>
    public const string MainExpandId = "main_expand_2";

    /// <summary>第二章：升到中级客栈（3 级）。</summary>
    public const string MainRank3Id = "main_rank3";

    /// <summary>第三章：声誉 85。</summary>
    public const string MainFameId = "main_fame_85";

    /// <summary>第三章：单日净利 120 两。</summary>
    public const string MainProfitId = "main_profit_120";

    /// <summary>第三章：升到名号客栈（4 级）。</summary>
    public const string MainRank4Id = "main_rank4";

    // ── 第四、五章（第 21 周）：情报线 → 结局线 ──

    /// <summary>第四章：请乞儿做包打听（引用乞儿链尾作为前置）。</summary>
    public const string MainAnalystId = "main_analyst";

    /// <summary>第四章：收够 N 份昨夜动向。</summary>
    public const string MainIntelId = "main_intel";

    /// <summary>第五章：声誉达到结局门槛。</summary>
    public const string MainEndingRepId = "main_ending_rep";

    /// <summary>第五章：走完主线结局（由正邪秤裁定是哪一条）。</summary>
    public const string MainEndingId = "main_ending";

    // ── 支线「乞儿入行」（第 18 周）：三步前置链，完整入职留 v1.0 ──

    /// <summary>第一步：接待 3 位乞丐。</summary>
    public const string BeggarFeedId = "beggar_feed";

    /// <summary>第二步：读过 6 条风闻（先知道江湖上在传什么，才谈得上「打听」）。</summary>
    public const string BeggarEarId = "beggar_ear";

    /// <summary>第三步：踢馆赢一次。</summary>
    public const string BeggarGuardId = "beggar_guard";

    /// <summary>单日盈利目标：前几天都在买家具，利润被支出压住，60 两约对应「第 4 天」的水位。</summary>
    public const int DayProfitTarget = 60;

    /// <summary>声誉目标：仿真里第 4 天中位数约 53，玩得好 4–5 天能到 60。</summary>
    public const int ReputationTarget = 60;

    /// <summary>主线第三章的单日净利目标：仿真满配净额 136–192 两/日，120 是「摆得差不多」的水位。</summary>
    public const int MainProfitTarget = 120;

    /// <summary>主线第三章的声誉目标。</summary>
    public const int MainFameTarget = 85;

    /// <summary>第四章：收够 3 份昨夜动向才叫「情报线立住」。</summary>
    public const int MainIntelTarget = 3;

    /// <summary>第五章的声誉门槛：比第三章的 85 再高一档。</summary>
    public const int MainEndingRepTarget = 90;

    /// <summary>新建一份委托列表（每次开局都是新实例，进度不跨局）。</summary>
    public static List<InnQuest> BuildAll()
    {
        return new List<InnQuest>
        {
            // ── 主线 第一章 ──
            new InnQuest
            {
                id = MainServeId,
                title = "开门迎客",
                description = "接待 3 位客人",
                goal = InnQuestGoal.ServeTotal,
                target = 3,
                rewardSilver = 20,
                chapter = 1
            },
            new InnQuest
            {
                id = MainRank2Id,
                title = "挂起招牌",
                description = "把客栈升到「小店」（2 级）",
                goal = InnQuestGoal.Rank,
                target = 2,
                rewardSilver = 50,
                rewardReputation = 2f,
                chapter = 1
            },

            // ── 主线 第二章 ──
            new InnQuest
            {
                id = MainReputationId,
                title = "名声渐起",
                description = "声誉达到 70",
                goal = InnQuestGoal.Reputation,
                target = 70,
                rewardSilver = 30,
                chapter = 2
            },
            new InnQuest
            {
                id = MainExpandId,
                title = "添置厢房",
                description = "扩建 2 次",
                goal = InnQuestGoal.ExpandCount,
                target = 2,
                rewardSilver = 40,
                rewardFurnitureId = BedId,
                rewardFurnitureName = BedName,
                chapter = 2
            },
            new InnQuest
            {
                id = MainRank3Id,
                title = "中级客栈",
                description = "把客栈升到「中级客栈」（3 级）",
                goal = InnQuestGoal.Rank,
                target = 3,
                rewardSilver = 90,
                rewardReputation = 3f,
                chapter = 2
            },

            // ── 主线 第三章 ──
            new InnQuest
            {
                id = MainFameId,
                title = "镇上有名",
                description = $"声誉达到 {MainFameTarget}",
                goal = InnQuestGoal.Reputation,
                target = MainFameTarget,
                rewardSilver = 50,
                chapter = 3
            },
            new InnQuest
            {
                id = MainProfitId,
                title = "日进百两",
                description = $"单日净利达 {MainProfitTarget} 两",
                goal = InnQuestGoal.DayProfit,
                target = MainProfitTarget,
                rewardSilver = 60,
                chapter = 3
            },
            new InnQuest
            {
                id = MainRank4Id,
                title = "名号客栈",
                description = "把客栈升到「名号客栈」（4 级）",
                goal = InnQuestGoal.Rank,
                target = 4,
                rewardSilver = 120,
                rewardReputation = 5f,
                rewardFurnitureId = DeluxeBedId,
                rewardFurnitureName = DeluxeBedName,
                chapter = 3
            },

            // ── 主线 第四章（第 21 周）：情报线 ──
            new InnQuest
            {
                id = MainAnalystId,
                title = "乞儿入伙",
                description = "走完乞儿链后，请他做包打听",
                goal = InnQuestGoal.AnalystHired,
                target = 1,
                rewardSilver = 40,
                rewardReputation = 2f,
                chapter = 4,
                requiresId = BeggarGuardId
            },
            new InnQuest
            {
                id = MainIntelId,
                title = "知己知彼",
                description = $"收够 {MainIntelTarget} 份昨夜动向",
                goal = InnQuestGoal.NightIntelRead,
                target = MainIntelTarget,
                rewardSilver = 50,
                chapter = 4,
                requiresId = MainAnalystId
            },

            // ── 主线 第五章（第 21 周）：结局线 ──
            new InnQuest
            {
                id = MainEndingRepId,
                title = "名动一方",
                description = $"声誉达到 {MainEndingRepTarget}",
                goal = InnQuestGoal.Reputation,
                target = MainEndingRepTarget,
                rewardSilver = 80,
                chapter = 5
            },
            new InnQuest
            {
                id = MainEndingId,
                title = "客栈的去处",
                description = $"声誉达到 {MainEndingRepTarget}，由你这些日子的作为定结局",
                goal = InnQuestGoal.Reputation,
                target = MainEndingRepTarget,
                rewardSilver = 100,
                rewardReputation = 5f,
                chapter = 5,
                requiresId = MainEndingRepId
            },

            // ── 支线（v0.3 原有 5 条，第 18 周删掉与主线重复的「初来乍到」，剩 4 条）──
            new InnQuest
            {
                id = SwordsmanId,
                title = "兵器无缺",
                description = "接待 3 位侠客",
                goal = InnQuestGoal.ServeGuestType,
                guestTypeId = "swordsman",
                target = 3,
                rewardSilver = 30,
                rewardFurnitureId = WeaponRackId,
                rewardFurnitureName = WeaponRackName
            },
            new InnQuest
            {
                id = ScholarId,
                title = "静室生香",
                description = "接待 2 位文人",
                goal = InnQuestGoal.ServeGuestType,
                guestTypeId = "scholar",
                target = 2,
                rewardSilver = 25,
                rewardFurnitureId = ScreenId,
                rewardFurnitureName = ScreenName
            },
            new InnQuest
            {
                id = DayProfitId,
                title = "日进斗金",
                description = $"单日盈利达 {DayProfitTarget} 两",
                goal = InnQuestGoal.DayProfit,
                target = DayProfitTarget,
                rewardSilver = 35,
                rewardReputation = 3f
            },
            new InnQuest
            {
                id = ReputationId,
                title = "口碑在外",
                description = $"声誉达到 {ReputationTarget}",
                goal = InnQuestGoal.Reputation,
                target = ReputationTarget,
                rewardSilver = 30,
                rewardFurnitureId = BedId,
                rewardFurnitureName = BedName
            },

            // ── 支线「乞儿入行」：三步前置链 ──
            new InnQuest
            {
                id = BeggarFeedId,
                title = "乞儿入行 · 赠衣赠食",
                description = "接待 3 位乞丐",
                goal = InnQuestGoal.ServeGuestType,
                guestTypeId = "beggar",
                target = 3,
                rewardSilver = 15
            },
            new InnQuest
            {
                id = BeggarEarId,
                title = "乞儿入行 · 打听虚实",
                description = "读过 6 条风闻",
                goal = InnQuestGoal.RumorRead,
                target = 6,
                rewardSilver = 20,
                requiresId = BeggarFeedId
            },
            new InnQuest
            {
                id = BeggarGuardId,
                title = "乞儿入行 · 击退混混",
                description = "踢馆赢一次",
                goal = InnQuestGoal.EventCleared,
                eventId = "challenge",
                target = 1,
                rewardSilver = 30,
                rewardReputation = 2f,
                requiresId = BeggarEarId
            }
        };
    }
}
