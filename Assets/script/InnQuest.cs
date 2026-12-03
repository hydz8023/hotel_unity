using System.Text;

/// <summary>委托目标类型（v0.3 只要这四种就够跑完「接待 3 位侠客」「日盈利达 X」这类）。</summary>
public enum InnQuestGoal
{
    /// <summary>累计接待 N 位客人（不分势力）。</summary>
    ServeTotal = 0,

    /// <summary>累计接待 N 位指定类型（按 guestTypeId 匹配，如 swordsman）。</summary>
    ServeGuestType = 1,

    /// <summary>单日盈利达到 N 两（取最好的一天）。</summary>
    DayProfit = 2,

    /// <summary>声誉达到 N。</summary>
    Reputation = 3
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
    public int target;
    public int rewardSilver;
    public float rewardReputation;
    public string rewardFurnitureId;
    public string rewardFurnitureName;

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
