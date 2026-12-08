using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// 判定成就用的一次性快照。做成纯数据（不是 MonoBehaviour），
/// 好处是成就条件可以在 Editor 自检里手搓一份快照直接断言，不用起场景。
/// </summary>
public struct InnProgressSnapshot
{
    public int servedTotal;      // 本局累计接待（RestartSession 归零）
    public int maxDayProfit;     // 本局单日净利最好的一天
    public int reputation;       // 当前声誉
    public int rank;             // 客栈等级 1–4
    public int expansions;       // 扩建次数
    public int guestsMet;        // 图鉴已解锁客人数
    public int guestsTotal;      // 客池总数（分母）
    public int furnitureOwned;   // 图鉴已解锁家具数
    public int furnitureTotal;   // 家具总数（分母）
    public int rumorsRead;       // 风闻已读条数
    public int rumorsTotal;      // 风闻总数
    public int alignmentAbs;     // 正邪绝对值
    public int challengeWins;    // 踢馆赢的次数
    public int staffOnDuty;      // 五岗在岗位掩码（bit = InnStaffRole）
    public int friendlyFactions; // 好感 ≥ 友善的势力数
}

/// <summary>
/// 一条成就。条件是委托（<c>Func&lt;快照, bool&gt;</c>），奖励沿用「银两 / 声誉之外只给家具与称号」的口径。
///
/// 为什么不用事件计数：成就条件几乎全是「累计/最高/当前值」，用快照比用一堆计数器不容易漏。
/// 唯一的例外是踢馆胜场（<see cref="InnProgressSnapshot.challengeWins"/>），那也是导演自己数的。
/// </summary>
public sealed class InnAchievement
{
    public string id;
    public string title;
    public string description;
    public string titleAward;          // 称号（可空）；解锁后在图鉴面板顶部显示
    public int rewardSilver;
    public string rewardFurnitureId;
    public string rewardFurnitureName;

    public Func<InnProgressSnapshot, bool> met;

    public bool IsMet(InnProgressSnapshot snapshot)
    {
        return met != null && met(snapshot);
    }

    public bool GrantsFurniture => !string.IsNullOrEmpty(rewardFurnitureId);

    public string RewardText
    {
        get
        {
            StringBuilder sb = new StringBuilder();
            if (rewardSilver > 0)
            {
                sb.Append(rewardSilver).Append(" 两");
            }

            if (GrantsFurniture)
            {
                if (sb.Length > 0) sb.Append(" + ");
                sb.Append(rewardFurnitureName).Append(" ×1");
            }

            if (!string.IsNullOrEmpty(titleAward))
            {
                if (sb.Length > 0) sb.Append(" + ");
                sb.Append("称号「").Append(titleAward).Append("」");
            }

            return sb.Length > 0 ? sb.ToString() : "无";
        }
    }
}

/// <summary>
/// 12 条成就。分四类：接待量（2）、经营高度（4）、江湖关系（3）、杂项（3）。
///
/// 数值口径：全部对着**已经量过的水位**定，不凭空写。
/// 接待 10 位 ≈ 第 2 天；50 位 ≈ 第 8–10 天；单日净利 100 是「满配的一半」（仿真满配 136–192）；
/// 声誉 85 是长线目标（仿真第 10 天约 70–80）；扩建 4 次 = 9×9 顶格；等级 4 = 通关。
/// </summary>
public static class InnAchievementCatalog
{
    public const string FirstGuestId = "achv_first_guest";
    public const string CrowdId = "achv_crowd";
    public const string CodexGuestId = "achv_codex_guest";
    public const string DayProfitId = "achv_day_profit";
    public const string FameId = "achv_fame";
    public const string ExpandId = "achv_expand";
    public const string RankId = "achv_rank";
    public const string StaffId = "achv_staff";
    public const string FavorId = "achv_favor";
    public const string AlignmentId = "achv_alignment";
    public const string RumorId = "achv_rumor";
    public const string ChallengeId = "achv_challenge";

    /// <summary>五岗齐备的位掩码：跑堂 1 / 厨子 2 / 掌柜 4 / 说书人 8 / 护院 16。</summary>
    public const int AllStaffMask = 31;

    private static readonly InnAchievement[] All =
    {
        new InnAchievement
        {
            id = FirstGuestId,
            title = "初来乍到",
            description = "累计接待 10 位客人",
            rewardSilver = 20,
            met = s => s.servedTotal >= 10
        },
        new InnAchievement
        {
            id = CrowdId,
            title = "客似云来",
            description = "累计接待 50 位客人",
            rewardSilver = 60,
            met = s => s.servedTotal >= 50
        },
        new InnAchievement
        {
            id = CodexGuestId,
            title = "座上宾",
            description = "八类客人都来过店里（图鉴集齐）",
            rewardSilver = 50,
            titleAward = "识客",
            met = s => s.guestsTotal > 0 && s.guestsMet >= s.guestsTotal
        },
        new InnAchievement
        {
            id = DayProfitId,
            title = "日进斗金",
            description = "单日净利达到 100 两",
            rewardSilver = 40,
            met = s => s.maxDayProfit >= 100
        },
        new InnAchievement
        {
            id = FameId,
            title = "金字招牌",
            description = "声誉达到 85",
            rewardSilver = 50,
            met = s => s.reputation >= 85
        },
        new InnAchievement
        {
            id = ExpandId,
            title = "广厦千间",
            description = "扩建 4 次（把店面扩到 9×9）",
            rewardSilver = 80,
            met = s => s.expansions >= 4
        },
        new InnAchievement
        {
            id = RankId,
            title = "名号客栈",
            description = "把客栈升到 4 级",
            rewardSilver = 100,
            rewardFurnitureId = "lantern_01",
            rewardFurnitureName = "灯笼",
            met = s => s.rank >= 4
        },
        new InnAchievement
        {
            id = StaffId,
            title = "五岗齐备",
            description = "跑堂 / 厨子 / 掌柜 / 说书人 / 护院同时在岗",
            rewardSilver = 60,
            met = s => (s.staffOnDuty & AllStaffMask) == AllStaffMask
        },
        new InnAchievement
        {
            id = FavorId,
            title = "四方来朝",
            description = "四势力好感都到「友善」",
            rewardSilver = 80,
            met = s => s.friendlyFactions >= 4
        },
        new InnAchievement
        {
            id = AlignmentId,
            title = "亦正亦邪",
            description = "正邪秤绝对值达到 60（一条道走到黑）",
            rewardSilver = 60,
            met = s => s.alignmentAbs >= 60
        },
        new InnAchievement
        {
            id = RumorId,
            title = "听风者",
            description = "读完全部风闻",
            rewardSilver = 30,
            met = s => s.rumorsTotal > 0 && s.rumorsRead >= s.rumorsTotal
        },
        new InnAchievement
        {
            id = ChallengeId,
            title = "一脚踢回去",
            description = "踢馆赢一次",
            rewardSilver = 40,
            titleAward = "硬骨头",
            met = s => s.challengeWins >= 1
        }
    };

    public static int Count => All.Length;

    public static InnAchievement At(int index)
    {
        return index >= 0 && index < All.Length ? All[index] : null;
    }

    public static InnAchievement Get(string id)
    {
        for (int i = 0; i < All.Length; i++)
        {
            if (All[i].id == id)
            {
                return All[i];
            }
        }

        return null;
    }
}

/// <summary>
/// 成就判定规则（纯函数，不碰 PlayerPrefs）。自检走这里，真实流程由
/// <see cref="InnAchievementBook.Evaluate"/> 调它再落盘 —— 判定与存储分开，自检才不会改玩家的成就记录。
/// </summary>
public static class InnAchievementRules
{
    public static List<InnAchievement> Check(InnProgressSnapshot snapshot, ICollection<string> unlockedIds)
    {
        List<InnAchievement> fresh = new List<InnAchievement>();
        for (int i = 0; i < InnAchievementCatalog.Count; i++)
        {
            InnAchievement achievement = InnAchievementCatalog.At(i);
            if (achievement == null)
            {
                continue;
            }

            if (unlockedIds != null && unlockedIds.Contains(achievement.id))
            {
                continue;
            }

            if (achievement.IsMet(snapshot))
            {
                fresh.Add(achievement);
            }
        }

        return fresh;
    }
}
