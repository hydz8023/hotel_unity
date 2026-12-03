using System.Collections.Generic;

/// <summary>
/// 委托表：v0.3 的 5 条基础任务（TimeLine 第 7 周要求 3–5 个）。
/// 写作口径与风闻一致 —— 每条都对应一个**已经实现**的动作，奖励只给三种东西：银两 / 声誉 / 单件家具。
///
/// 数值小心思：
/// - 前两条是「开口就能完成」的引导（接待 3 位、3 位侠客），让玩家知道委托存在；
/// - 中间两条逼玩家往某个方向布置（屏风 / 兵器架），和尊需求标签呼应；
/// - 最后一条盯长期线（单日盈利、声誉），把「多接客」和「口碑」接上。
/// 银两总额刻意压在一日收入的一半左右：委托是奖励，不能把「钱稀缺」这件事抹平。
/// </summary>
public static class InnQuestCatalog
{
    public const string BedId = "bed_01";
    public const string BedName = "床";
    public const string ScreenId = "screen_01";
    public const string ScreenName = "屏风";
    public const string WeaponRackId = "weapon_rack_01";
    public const string WeaponRackName = "兵器架";

    /// <summary>累计接待 3 位客人。</summary>
    public const string FirstServeId = "first_serve";

    /// <summary>累计接待 3 位侠客。</summary>
    public const string SwordsmanId = "swordsman_three";

    /// <summary>累计接待 2 位文人。</summary>
    public const string ScholarId = "scholar_two";

    /// <summary>单日盈利达到该值。</summary>
    public const string DayProfitId = "day_profit";

    /// <summary>声誉达到该值。</summary>
    public const string ReputationId = "reputation_60";

    /// <summary>单日盈利目标：前几天都在买家具，利润被支出压住，60 两约对应「第 4 天」的水位。</summary>
    public const int DayProfitTarget = 60;

    /// <summary>声誉目标：仿真里第 4 天中位数约 53，玩得好 4–5 天能到 60。</summary>
    public const int ReputationTarget = 60;

    /// <summary>新建一份委托列表（每次开局都是新实例，进度不跨局）。</summary>
    public static List<InnQuest> BuildAll()
    {
        return new List<InnQuest>
        {
            new InnQuest
            {
                id = FirstServeId,
                title = "初来乍到",
                description = "接待 3 位客人",
                goal = InnQuestGoal.ServeTotal,
                target = 3,
                rewardSilver = 20
            },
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
            }
        };
    }
}
