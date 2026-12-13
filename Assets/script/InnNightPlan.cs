using System;
using System.Collections.Generic;

/// <summary>
/// 一夜的行动点状态（v1.0 第 19 周第 2 步）。纯 C#、不碰 Unity 与 PlayerPrefs，
/// 运行时状态；跨局的「昨夜动向 / 对手警觉 / 副本菜谱」由第 3 步的账本负责，不在这里。
///
/// 口径（doc/v1.0-plan.md）：
/// - 每夜 **1 点**，说书人在岗**或**客栈到「中级」（等级 3）再 +1 点。
/// - 两个条件都满足也只有 **2 点**（取「或」，不叠加）—— 否则「雇说书人」会变成夜间唯一解，
///   升等级这条线就白做了。第 5 节的待定项也要靠这一点去验。
/// - **不跨夜累积**：每夜 BeginNight 重新按当前条件算满，昨夜剩的点直接作废。
///   囤点会让玩家攒三夜一次梭哈，夜间从「每天的小抉择」退化成偶发事件。
/// - 点数用完或玩家选「睡觉」结束当夜，EndNight 后 IsDone 恒真，直到下一次 BeginNight。
/// </summary>
public sealed class InnNightPlan
{
    /// <summary>保底行动点：哪怕什么人也没雇、店还是破店，夜里也能做一件事。</summary>
    public const int BasePoints = 1;

    /// <summary>等级 ≥ 此值（中级客栈）给第二点。数值对齐 InnRank 的 level 3。</summary>
    public const int RankBonusLevel = 3;

    /// <summary>一夜最多两点，写死上限防止以后加条件时悄悄变成三点。</summary>
    public const int MaxPointsPerNight = 2;

    private int pointsPerNight;
    private int pointsLeft;
    private int nightDay;
    private bool began;
    private bool ended;

    public int Day => nightDay;
    public int PointsPerNight => pointsPerNight;
    public int Remaining => pointsLeft;
    public int Spent => pointsPerNight - pointsLeft;
    public bool Began => began;
    public bool IsDone => ended || (began && pointsLeft <= 0);

    /// <summary>
    /// 当夜应有几点。说书人在岗与中级等级取「或」，不叠加。
    /// 脏等级（0、负数、大于 4）按不满足处理 —— 等级由 InnRank.Clamp 兜过，这里再防一次。
    /// </summary>
    public static int PointsFor(int rank, bool storytellerOnDuty)
    {
        bool rankOk = rank >= RankBonusLevel;
        int points = BasePoints + ((storytellerOnDuty || rankOk) ? 1 : 0);
        return Math.Max(BasePoints, Math.Min(MaxPointsPerNight, points));
    }

    /// <summary>开始一夜。重复调用等于重开当夜，点数按当下条件重算，不保留昨夜剩余。</summary>
    public void BeginNight(int day, int rank, bool storytellerOnDuty)
    {
        nightDay = day;
        pointsPerNight = PointsFor(rank, storytellerOnDuty);
        pointsLeft = pointsPerNight;
        began = true;
        ended = false;
    }

    /// <summary>花一点。没开局、已结束或点用完都拒绝，绝不把点数扣成负数。</summary>
    public bool TrySpend()
    {
        if (!began || ended || pointsLeft <= 0)
        {
            return false;
        }

        pointsLeft--;
        return true;
    }

    /// <summary>玩家主动收工（「睡觉」）。已花的点不退，未花的点作废。</summary>
    public void EndNight()
    {
        ended = true;
        pointsLeft = 0;
    }

    /// <summary>F8 重开一局：回到「还没开始任何一夜」。</summary>
    public void Reset()
    {
        began = false;
        ended = false;
        pointsPerNight = 0;
        pointsLeft = 0;
        nightDay = 0;
    }

    /// <summary>面板文案：把剩余点数写成一句话，不散落在 UI 里拼。</summary>
    public string Describe()
    {
        if (!began)
        {
            return "夜还没开始";
        }
        if (ended)
        {
            return "已歇下";
        }
        return $"今夜还可行动 {pointsLeft} / {pointsPerNight} 点";
    }
}

/// <summary>
/// 夜间账本：跨夜但要跨局清理的状态 —— 对手警觉、昨夜动向、偷到的菜谱来源。
/// 纯 C#；落盘字段由第 6 步的存档 v9 接（这里先提供 Export/Import 的字符串格式）。
///
/// 警觉记录格式 **`对手序号:天数`**，天数 = 被抓那夜的 day。
/// 判定「今夜是否警觉」用 <see cref="IsAlerted"/>：只警觉**次日一夜**，
/// 第 N 夜被抓 → 第 N+1 夜减半 → 第 N+2 夜恢复，不做永久标记。
/// </summary>
public sealed class InnNightBook
{
    private readonly Dictionary<int, int> alertedOn = new Dictionary<int, int>();
    private readonly List<string> stolenRecipes = new List<string>();
    private readonly List<string> lastNightReport = new List<string>();

    /// <summary>昨夜做了什么，第 21 周包打听入职后要自动推送这几行。</summary>
    public IReadOnlyList<string> LastNightReport => lastNightReport;

    /// <summary>已偷到的菜谱 id（来源对手序号另存，见 Export）。</summary>
    public IReadOnlyList<string> StolenRecipes => stolenRecipes;

    /// <summary>记一次失败：对手在当天起警觉一天，不罚款。</summary>
    public void MarkCaught(int rivalIndex, int day)
    {
        alertedOn[rivalIndex] = day;
    }

    /// <summary>第 N 夜被抓只影响第 N+1 夜；更早或更晚都恢复。</summary>
    public bool IsAlerted(int rivalIndex, int currentDay)
    {
        int day;
        if (!alertedOn.TryGetValue(rivalIndex, out day))
        {
            return false;
        }
        return currentDay > day && currentDay - day <= InnNightActionCatalog.AlertDays;
    }

    /// <summary>记一道偷来的菜，同一道不重复记。</summary>
    public bool AddStolenRecipe(string recipeId)
    {
        if (string.IsNullOrEmpty(recipeId) || stolenRecipes.Contains(recipeId))
        {
            return false;
        }
        stolenRecipes.Add(recipeId);
        return true;
    }

    public void BeginNight()
    {
        lastNightReport.Clear();
    }

    public void Note(string line)
    {
        if (!string.IsNullOrEmpty(line))
        {
            lastNightReport.Add(line);
        }
    }

    /// <summary>F8 重开：夜间记录属于这一局，全清。图鉴/成就跨局保留，不在这里。</summary>
    public void Reset()
    {
        alertedOn.Clear();
        stolenRecipes.Clear();
        lastNightReport.Clear();
    }

    /// <summary>存进 InnLayoutData.v9 的格式：警觉与菜谱各一段，用 "|" 分隔。</summary>
    public string ExportAlert()
    {
        List<string> parts = new List<string>();
        foreach (KeyValuePair<int, int> pair in alertedOn)
        {
            parts.Add(pair.Key + ":" + pair.Value);
        }
        parts.Sort(StringComparer.Ordinal);
        return string.Join("|", parts);
    }

    public string ExportRecipes()
    {
        return string.Join("|", stolenRecipes);
    }

    /// <summary>旧档读出空串 = 从没在夜里动过手，正是新局状态。</summary>
    public void Import(string alertData, string recipeData)
    {
        alertedOn.Clear();
        stolenRecipes.Clear();
        lastNightReport.Clear();

        if (!string.IsNullOrEmpty(alertData))
        {
            string[] parts = alertData.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                string[] kv = parts[i].Split(':');
                int index, day;
                if (kv.Length == 2 && int.TryParse(kv[0], out index) && int.TryParse(kv[1], out day)
                    && index >= 0 && day >= 0)
                {
                    alertedOn[index] = day;
                }
            }
        }

        if (!string.IsNullOrEmpty(recipeData))
        {
            string[] ids = recipeData.Split('|');
            for (int i = 0; i < ids.Length; i++)
            {
                if (!string.IsNullOrEmpty(ids[i]) && !stolenRecipes.Contains(ids[i]))
                {
                    stolenRecipes.Add(ids[i]);
                }
            }
        }
    }
}
