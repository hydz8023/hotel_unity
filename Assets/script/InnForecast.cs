using System;
using System.Text;

/// <summary>
/// 经营前瞻（第 16 周）：**今天预告、明天生效**的三类变数。
/// <para>
/// 三类：涨价（食材贵 50%）、节日（文人/商贾多来、房费溢价）、淡日（客流少 2 位）。
/// 风闻若只是"说的话"就没有意义——这里每条都真的改明天的账，玩家囤粮 / 加床才有回报。
/// </para>
/// 纯函数生成：种子 = 天数 + 一个固定 salt，和局内随机数无关。F8 重开后同一个第 N 天
/// 预告还是同一件事（申报过的风闻不该重开就变卦），不落盘、不进存档。
/// <b>只预告明天一天</b>：提前太多玩家记不住，提前太少来不及准备；隔天给一次窗口正好。
/// </summary>
public static class InnForecast
{
    public enum Kind
    {
        None = 0,
        PriceHike = 1,      // 食材涨价
        Festival = 2,       // 节日：文人/商贾多、房费溢价
        QuietDay = 3        // 淡日：客流减少
    }

    /// <summary>涨价：食材单价翻倍。米/菜单价只有 1 两，×1.5 会被整数取整成 ×2 —— 
    /// 与其写 1.5 再让代码偷偷变成 2，不如诚实写 2。</summary>
    public const float PriceHikeMultiplier = 2f;

    /// <summary>节日：每位客人房费额外 +4 两（在等级溢价之上再加）。</summary>
    public const int FestivalRoomFeeBonus = 4;

    /// <summary>节日：本镇客流 +2 位（和扩建/等级加成并列相加，不乘倍率）。</summary>
    public const int FestivalGuestBonus = 2;

    /// <summary>淡日：本镇客流 −2 位（下限仍保 1 位）。</summary>
    public const int QuietDayGuestPenalty = 2;

    private static readonly Kind[] Cycle =
    {
        Kind.None, Kind.PriceHike, Kind.None, Kind.Festival,
        Kind.QuietDay, Kind.None, Kind.PriceHike, Kind.Festival
    };

    /// <summary>
    /// 第 day 天早上该预告什么（即第 day+1 天生效的变数）。
    /// 用固定循环 + 天数取模：可预期、自检能钉死，也避免"随机到连续三天涨价"把开局劝退。
    /// </summary>
    public static Kind ForDay(int day)
    {
        if (day <= 0)
        {
            return Kind.None;
        }

        // 前 3 天不放变数：开局先让玩家学会摆床接客，第 4 天起才有余力囤粮 / 加房
        if (day < 3)
        {
            return Kind.None;
        }

        int index = (day - 3 + Cycle.Length * 1000) % Cycle.Length;
        return Cycle[index];
    }

    /// <summary>第 day 天实际生效的变数 = 第 day-1 天的预告。</summary>
    public static Kind ActiveOn(int day)
    {
        return ForDay(day - 1);
    }

    /// <summary>今日客流修正（叠加在扩建/等级加成之后）。</summary>
    public static int GuestDelta(int day)
    {
        Kind kind = ActiveOn(day);
        if (kind == Kind.Festival) return FestivalGuestBonus;
        if (kind == Kind.QuietDay) return -QuietDayGuestPenalty;
        return 0;
    }

    /// <summary>今日房费额外加成（在等级溢价之上、按位加）。</summary>
    public static int RoomFeeBonus(int day)
    {
        return ActiveOn(day) == Kind.Festival ? FestivalRoomFeeBonus : 0;
    }

    /// <summary>今日食材单价倍率（涨价日 1.5，其余 1.0）。</summary>
    public static float IngredientMultiplier(int day)
    {
        return ActiveOn(day) == Kind.PriceHike ? PriceHikeMultiplier : 1f;
    }

    /// <summary>给风闻簿的预告文案（模糊口径，不报精确数值）。</summary>
    public static string Hint(int day)
    {
        Kind kind = ForDay(day);
        switch (kind)
        {
            case Kind.PriceHike:
                return "听说明日粮行要抬价，米肉都紧。要囤，趁今晚。";
            case Kind.Festival:
                return "明日镇上赶集，读书人和商贾都要来住店。空着床的，赶紧拾掇。";
            case Kind.QuietDay:
                return "明日路上不太平，过路的会少。别在这天囤太多货。";
            default:
                return string.Empty;
        }
    }

    /// <summary>日结里写"今天兑现了什么"，让预告有回声 —— 玩家才会信下一次风闻。</summary>
    public static string ResolveText(int day)
    {
        Kind kind = ActiveOn(day);
        switch (kind)
        {
            case Kind.PriceHike:
                return $"粮行抬价：今日食材贵 {PriceHikeMultiplier:0.#} 倍";
            case Kind.Festival:
                return $"赶集：今日房费每位 +{FestivalRoomFeeBonus} 两、客流 +{FestivalGuestBonus}";
            case Kind.QuietDay:
                return $"路上不太平：今日客流 −{QuietDayGuestPenalty}";
            default:
                return string.Empty;
        }
    }

    /// <summary>调试/自检用：把接下来 8 天的预告列成一行，确认循环没有连着两天涨价。</summary>
    public static string Preview(int fromDay, int count)
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            if (i > 0) sb.Append(" / ");
            sb.Append($"{fromDay + i}:{ForDay(fromDay + i)}");
        }
        return sb.ToString();
    }
}
