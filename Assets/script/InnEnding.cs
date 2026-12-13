/// <summary>
/// 主线结局（第 21 周）。至少两条分支的雏形：侠义 / 邪道 / 中立，共三条。
///
/// 判定只看 <see cref="InnAlignment"/> 的正邪秤 —— 那是「玩家选项改出来的立场」唯一真源。
/// 刻意不看好感：好感是四本势力账（接待 +1、事件 ±），把两家凑在一起会让结局变成
/// 「多接谁家的客」的副产品，而不是玩家在事件里做的选择。
///
/// 纯 C#，判定是纯函数，可离线断言；存档只记「已达成哪个结局 id」，不记判定过程。
/// </summary>
public enum InnEnding
{
    Neutral = 0,
    Just = 1,
    Wicked = 2
}

public static class InnEndingRules
{
    public const string NeutralId = "ending_neutral";
    public const string JustId = "ending_just";
    public const string WickedId = "ending_wicked";

    /// <summary>
    /// 结局 id 是存档的一部分，发布后不改。改文案可以，改 id 会让老档读到空结局。
    /// </summary>
    public static string IdOf(InnEnding ending)
    {
        switch (ending)
        {
            case InnEnding.Just: return JustId;
            case InnEnding.Wicked: return WickedId;
            default: return NeutralId;
        }
    }

    public static InnEnding FromId(string id)
    {
        return id == JustId ? InnEnding.Just
            : id == WickedId ? InnEnding.Wicked
            : InnEnding.Neutral;
    }

    /// <summary>
    /// 判定：正邪秤过 ±35 就走对应分支，中间是中立。阈值直接读 <see cref="InnAlignment"/>，
    /// 这里不另写数字 —— 否则「事件加多少算侠义」会出现两个口径。
    /// </summary>
    public static InnEnding Decide(int alignmentValue)
    {
        if (alignmentValue >= InnAlignment.JustThreshold)
        {
            return InnEnding.Just;
        }
        if (alignmentValue <= InnAlignment.WickedThreshold)
        {
            return InnEnding.Wicked;
        }
        return InnEnding.Neutral;
    }

    public static string TitleOf(InnEnding ending)
    {
        switch (ending)
        {
            case InnEnding.Just: return "侠义客栈";
            case InnEnding.Wicked: return "黑店魁首";
            default: return "一方安稳字号";
        }
    }

    public static string Describe(InnEnding ending)
    {
        switch (ending)
        {
            case InnEnding.Just:
                return "镇上都说，这家店从不亏待落难人。门楣挂起了侠义匾，四面八方的江湖客都认这块牌子。";
            case InnEnding.Wicked:
                return "夜里过来的都是熟人。别的客栈怕你去，你也懒得去——这条街的暗面，从此归你管。";
            default:
                return "没站队，也没塌。招牌旧了就重漆，客人来了就上茶——镇上人记得的，是这家店一直开着。";
        }
    }
}

/// <summary>已达成结局的存档册（纯 C#）。空串 = 还没走到第五章结局。</summary>
public sealed class InnEndingBook
{
    private string reachedId = string.Empty;

    public bool Reached => !string.IsNullOrEmpty(reachedId);
    public string ReachedId => reachedId;
    public InnEnding ReachedEnding => InnEndingRules.FromId(reachedId);

    /// <summary>只记第一次：重开一局前不再改结局，避免反复横跳。</summary>
    public bool TryReach(InnEnding ending)
    {
        if (Reached)
        {
            return false;
        }
        reachedId = InnEndingRules.IdOf(ending);
        return true;
    }

    public string Export() => reachedId;

    public void Import(string id)
    {
        reachedId = string.IsNullOrEmpty(id) ? string.Empty : id;
    }

    public void Reset()
    {
        reachedId = string.Empty;
    }
}
