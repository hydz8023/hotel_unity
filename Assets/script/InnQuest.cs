using System.Text;

/// <summary>委托目标类型。前四种是 v0.3 的，后四种是第 18 周做主线时补的。</summary>
public enum InnQuestGoal
{
    /// <summary>累计接待 N 位客人（不分势力）。</summary>
    ServeTotal = 0,

    /// <summary>累计接待 N 位指定类型（按 guestTypeId 匹配，如 swordsman）。</summary>
    ServeGuestType = 1,

    /// <summary>单日盈利达到 N 两（取最好的一天）。</summary>
    DayProfit = 2,

    /// <summary>声誉达到 N。</summary>
    Reputation = 3,

    /// <summary>客栈等级达到 N（1 破店 / 2 小店 / 3 中级 / 4 名号）。</summary>
    Rank = 4,

    /// <summary>扩建次数达到 N。</summary>
    ExpandCount = 5,

    /// <summary>风闻已读条数达到 N（跨局累计，见 <see cref="RumorBook"/>）。</summary>
    RumorRead = 6,

    /// <summary>完成过指定事件（按事件 id 匹配，如 challenge）。</summary>
    EventCleared = 7,

    /// <summary>包打听已入职（第 21 周，第 4 章快照目标）。</summary>
    AnalystHired = 8,

    /// <summary>累计收到 N 份昨夜动向（第 21 周，第 4 章）。雇了包打听后每早 +1。</summary>
    NightIntelRead = 9
}

/// <summary>
/// 一条委托（纯数据，不依赖 Unity）。文案与数值都在 <see cref="InnQuestCatalog"/> 里，
/// 进度推进在 <see cref="InnQuestLog"/> 里，发奖在 <see cref="InnQuestBoard"/> 里 —— 三件事分开才好断言。
/// </summary>
public class InnQuest
{
    public string id;
    public string title;          // 「初来乍到」
    public string description;    // 「接待 3 位客人」
    public InnQuestGoal goal;
    public string guestTypeId;    // 仅 ServeGuestType 使用
    public string eventId;        // 仅 EventCleared 使用
    public int target;
    public int rewardSilver;
    public float rewardReputation;
    public string rewardFurnitureId;
    public string rewardFurnitureName;

    /// <summary>0 = 支线；1–3 = 主线第 N 章。章目文案见 <see cref="InnStory"/>。</summary>
    public int chapter;

    /// <summary>前置委托 id：它没完成之前，这条锁着（面板写「未解锁」）。</summary>
    public string requiresId;

    public bool IsMain => chapter > 0;

    public bool HasRequirement => !string.IsNullOrEmpty(requiresId);

    public bool GrantsFurniture => !string.IsNullOrEmpty(rewardFurnitureId);

    /// <summary>「20 两 + 兵器架 ×1」——奖励全在这一个字符串里，面板与提示共用。</summary>
    public string RewardText
    {
        get
        {
            StringBuilder sb = new StringBuilder();
            if (rewardSilver > 0)
            {
                sb.Append(rewardSilver).Append(" 两");
            }

            if (rewardReputation > 0.05f)
            {
                if (sb.Length > 0) sb.Append(" + ");
                sb.Append("声誉 +").Append(rewardReputation.ToString("0.#"));
            }

            if (GrantsFurniture)
            {
                if (sb.Length > 0) sb.Append(" + ");
                sb.Append(rewardFurnitureName).Append(" ×1");
            }

            return sb.Length > 0 ? sb.ToString() : "无";
        }
    }

    /// <summary>「接待 3 位客人  2/3」。</summary>
    public string ProgressText(int progress)
    {
        int shown = progress > target ? target : (progress < 0 ? 0 : progress);
        return $"{description}  {shown}/{target}";
    }
}
