using System.Text;

/// <summary>
/// 一天的四段（Phase 3）：准备 → 营业 → 日结 → 夜间。
/// 枚举值只在内存里流转、不落盘：读档 / F8 重开都回到第 1 天准备阶段。
/// </summary>
public enum InnDayPhase
{
    /// <summary>准备：时间不流、不放客、不抽事件，可自由布置 / 雇人 / 改菜单。</summary>
    Prep = 0,

    /// <summary>营业：点「开门营业」后开始错峰放客，可手动打烊。</summary>
    Open = 1,

    /// <summary>日结：客人走完或主动打烊，厨房清算 + 日结面板。</summary>
    Settle = 2,

    /// <summary>夜间：日结关闭后，睡觉 / 点数用尽即进次日。</summary>
    Night = 3
}

/// <summary>
/// 日流程的纯规则：什么阶段能放客、能抽事件、能打烊，按钮与确认文案怎么写。
/// 纯 C#、不依赖 UnityEngine —— 自检直接断言；<see cref="InnDirector"/> 的所有阶段判定都从这里取，
/// 不在导演里再写一份「phase == Open」的散装判断。
/// </summary>
public static class InnDayFlow
{
    public const InnDayPhase InitialPhase = InnDayPhase.Prep;

    public const int PhaseCount = 4;

    /// <summary>
    /// 营业中主动打烊：在店客人 / 厨房压单按规则离场，**不额外扣声誉**（少赚就是代价）。
    /// 数值钉死在 0，自检直接断言 —— 以后要加罚必须改这里，而不是在 EndDay 里偷偷加一笔。
    /// </summary>
    public const int EarlyCloseRepPenalty = 0;

    /// <summary>客人只在营业态生成（准备态不放客）。</summary>
    public static bool CanSpawnGuests(InnDayPhase phase) => phase == InnDayPhase.Open;

    /// <summary>事件只在点开门时抽（准备阶段不弹，避免布置被面板打断）。</summary>
    public static bool CanRaiseEvent(InnDayPhase phase) => phase == InnDayPhase.Open;

    /// <summary>只有准备阶段能点「开门营业」（防止重复开门）。</summary>
    public static bool CanOpen(InnDayPhase phase) => phase == InnDayPhase.Prep;

    /// <summary>只有营业中能主动打烊。</summary>
    public static bool CanCloseEarly(InnDayPhase phase) => phase == InnDayPhase.Open;

    /// <summary>夜里才开放夜间行动。</summary>
    public static bool CanUseNightActions(InnDayPhase phase) => phase == InnDayPhase.Night;

    /// <summary>HUD 的大按钮在准备 / 营业两态可点；日结与夜间没有可点的经营按钮。</summary>
    public static bool CanToggleBusiness(InnDayPhase phase)
    {
        return phase == InnDayPhase.Prep || phase == InnDayPhase.Open;
    }

    /// <summary>阶段的标准下一站：Prep → Open → Settle → Night → Prep。</summary>
    public static InnDayPhase Next(InnDayPhase phase)
    {
        switch (phase)
        {
            case InnDayPhase.Prep: return InnDayPhase.Open;
            case InnDayPhase.Open: return InnDayPhase.Settle;
            case InnDayPhase.Settle: return InnDayPhase.Night;
            default: return InnDayPhase.Prep;
        }
    }

    /// <summary>HUD 顶栏的阶段名：第 N 天 · 准备中 / 营业中 / 打烊结算 / 夜间。</summary>
    public static string Label(InnDayPhase phase)
    {
        switch (phase)
        {
            case InnDayPhase.Prep: return "准备中";
            case InnDayPhase.Open: return "营业中";
            case InnDayPhase.Settle: return "打烊结算";
            default: return "夜间";
        }
    }

    /// <summary>HUD 大按钮的文字；日结 / 夜间没有按钮，返回空串。</summary>
    public static string ActionLabel(InnDayPhase phase)
    {
        switch (phase)
        {
            case InnDayPhase.Prep: return "开门营业";
            case InnDayPhase.Open: return "打烊";
            default: return string.Empty;
        }
    }

    /// <summary>
    /// 营业中主动打烊的确认文案：写清在店人数与厨房压单，并说明按规则离场、不额外扣声誉。
    /// 两样都没有时也要问一句，不直接关。
    /// </summary>
    public static string CloseConfirmText(int guestsInside, int kitchenPending)
    {
        int guests = guestsInside < 0 ? 0 : guestsInside;
        int orders = kitchenPending < 0 ? 0 : kitchenPending;

        StringBuilder sb = new StringBuilder();
        if (guests > 0)
        {
            sb.Append($"还有 {guests} 位客人在店");
        }

        if (orders > 0)
        {
            if (sb.Length > 0)
            {
                sb.Append("、");
            }

            sb.Append($"厨房压着 {orders} 单");
        }

        if (sb.Length == 0)
        {
            return "现在打烊？";
        }

        sb.Append("，现在打烊他们按规则离场（不额外扣声誉），确认？");
        return sb.ToString();
    }
}
