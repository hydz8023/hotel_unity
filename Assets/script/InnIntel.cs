using System.Collections.Generic;
using System.Text;

/// <summary>
/// 包打听与晨间情报（第 21 周）。纯 C#，不依赖 Unity，可离线断言。
///
/// 为什么包打听**不做成第 6 个正式岗位**：
/// - 正式岗位要进 <see cref="InnPayroll.RoleCount"/>、解雇顺序、技能簿、日薪，牵一发动全身；
///   乞儿是报恩入职，本来就不领工钱 —— 塞进工资表只会给第 17 周配平的经济添一条假支出。
/// - 他的产出是**信息**（每早的昨夜动向），不是接待/做菜/守夜，和那五个岗位的判定不重叠。
/// 所以状态就一个 bool + 入职天数，随布局存档走，F8 才清。
///
/// 晨报口径（TimeLine 第 21 周量化验收）：
/// - **没雇**：每天最多 1 条旧风闻（老乞丐那儿听一句），不给昨夜动向。
/// - **雇了**：每早自动收到昨夜动向 —— 对手偷没偷、造没造谣（读 <see cref="InnNightBook.LastNightReport"/>，
///   判定不在本类重做），外加今日被对街分走几位。旧风闻不再限量。
/// </summary>
public sealed class InnAnalystBook
{
    /// <summary>入职写进存档的格式：`1:天数`。没雇是空串（旧档读出即没雇）。</summary>
    public const string HiredFlag = "1";

    private bool hired;
    private int hiredDay;

    public bool Hired => hired;
    public int HiredDay => hiredDay;

    /// <summary>
    /// 乞儿链三步全做完才能入职。门槛判定是纯函数，账房面板与导演共用同一个出口。
    /// </summary>
    public static bool CanHire(bool feedDone, bool earDone, bool guardDone)
    {
        return feedDone && earDone && guardDone;
    }

    /// <summary>入职。已经雇过就返回 false，不重复写天数。</summary>
    public bool TryHire(bool feedDone, bool earDone, bool guardDone, int day)
    {
        if (hired || !CanHire(feedDone, earDone, guardDone))
        {
            return false;
        }

        hired = true;
        hiredDay = day < 1 ? 1 : day;
        return true;
    }

    public void Reset()
    {
        hired = false;
        hiredDay = 0;
    }

    public string Export()
    {
        return hired ? HiredFlag + ":" + hiredDay : string.Empty;
    }

    /// <summary>旧档空串、脏值都按「没雇」兜底，不让一条坏存档把包打听白送。</summary>
    public void Import(string data)
    {
        hired = false;
        hiredDay = 0;
        if (string.IsNullOrEmpty(data))
        {
            return;
        }

        string[] parts = data.Split(':');
        int parsedDay;
        if (parts.Length == 2 && parts[0] == HiredFlag && int.TryParse(parts[1], out parsedDay))
        {
            hired = true;
            hiredDay = parsedDay < 1 ? 1 : parsedDay;
        }
    }
}

/// <summary>
/// 晨报规则：把「昨夜动向」与「今日分客」拼成给玩家看的几行。
/// 只做文案与上限，不读 PlayerPrefs、不掷骰、不改任何玩法状态 ——
/// 「对手到底偷没偷」的唯一真源仍是 <see cref="InnCounterRaid"/> 的结算结果，这里只转述。
/// </summary>
public static class InnIntelRules
{
    /// <summary>没雇包打听时，每天最多能从老乞丐那儿听一条旧风闻。</summary>
    public const int OldRumorLimitWithoutAnalyst = 1;

    public static int OldRumorLimit(bool analystHired)
    {
        return analystHired ? int.MaxValue : OldRumorLimitWithoutAnalyst;
    }

    public static bool ShowsNightReport(bool analystHired)
    {
        return analystHired;
    }

    /// <summary>
    /// 昨夜动向正文。夜账空（没开过夜、或昨夜谁都没来）时给一句「平静」，
    /// 不写空串 —— 情报面板空着会让玩家以为功能坏了。
    /// </summary>
    public static string DescribeNightReport(IReadOnlyList<string> lastNightLines)
    {
        if (lastNightLines == null || lastNightLines.Count == 0)
        {
            return "昨夜无事，对街没动静";
        }

        StringBuilder sb = new StringBuilder("昨夜：");
        for (int i = 0; i < lastNightLines.Count; i++)
        {
            if (i > 0)
            {
                sb.Append("；");
            }
            sb.Append(lastNightLines[i]);
        }

        return sb.ToString();
    }

    /// <summary>今日分客一行，逐家点名，玩家能对着账本看出是谁抢的。</summary>
    public static string DescribeFlow(int stolen, IReadOnlyList<string> rivalNames, IReadOnlyList<int> takenBy)
    {
        if (stolen <= 0)
        {
            return "今晨分客：对街一位没抢走";
        }

        StringBuilder sb = new StringBuilder();
        sb.Append("今晨分客：对街抢走 ").Append(stolen).Append(" 位");
        if (rivalNames != null && takenBy != null)
        {
            for (int i = 0; i < rivalNames.Count && i < takenBy.Count; i++)
            {
                if (takenBy[i] > 0)
                {
                    sb.Append("，").Append(rivalNames[i]).Append(" ").Append(takenBy[i]).Append(" 位");
                }
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// 未读风闻里今天该推几条。没雇 = 1；雇了也不把 10 条一次灌完，
    /// 每早最多 2 条，免得情报面板变成说明书 —— 包打听的价值在昨夜动向，不在刷文案。
    /// </summary>
    public const int OldRumorsPerMorningWithAnalyst = 2;

    public static int RumorsToPush(bool analystHired, int unreadCount)
    {
        int limit = analystHired ? OldRumorsPerMorningWithAnalyst : OldRumorLimitWithoutAnalyst;
        if (unreadCount <= 0)
        {
            return 0;
        }

        return unreadCount < limit ? unreadCount : limit;
    }
}
