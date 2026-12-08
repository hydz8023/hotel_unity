using System.Collections.Generic;

/// <summary>
/// 雇工角色（v0.5 第 15 周）。
/// 只是「谁在上班」的标识 —— 前三个岗位的实现分别在 InnWaiter / InnCook / InnSteward 里，
/// 说书人（Storyteller）没有场景组件，状态落在 InnDirector 上；
/// 这里**不碰任何表现**，也不判需求。
/// </summary>
public enum InnStaffRole
{
    Waiter = 0,
    Cook = 1,
    Steward = 2,

    /// <summary>第 15 周第 3 步加的第四个岗位。他不干活，只在大堂开讲（见 <see cref="InnStoryteller"/>）。</summary>
    Storyteller = 3,

    /// <summary>第 15 周第 4 步加的第五个岗位。站在门口压闹事（见 <see cref="InnGuard"/>）。</summary>
    Guard = 4
}

/// <summary>
/// 雇工费率（纯数据）。
/// 从 InnConfig 拷一份进来，让 <see cref="InnPayroll"/> 不依赖 ScriptableObject ——
/// 「付不出工资先砍谁」「雇金 + 首日工钱」这些边界都能在编辑器自检里纯逻辑跑到。
///
/// 构造参数按角色分组，调用时请用命名参数，六个 int 挨着写极易错序。
/// </summary>
public readonly struct InnPayrollRates
{
    public readonly int waiterHire;
    public readonly int waiterWage;
    public readonly int cookHire;
    public readonly int cookWage;
    public readonly int stewardHire;
    public readonly int stewardWage;

    /// <summary>
    /// 说书人（第 15 周第 3 步）。给了默认值 0，是为了让第 1 步写下的那些
    /// 六参数构造不用全改一遍 —— 少一处改动就少一次「某个自检读到 0 两工钱」的机会。
    /// </summary>
    public readonly int storytellerHire;
    public readonly int storytellerWage;

    /// <summary>
    /// 护院（第 15 周第 4 步）。同样给默认值 0，理由同上：
    /// 少一处改动就少一次「某个自检读到 0 两工钱」的机会。
    /// </summary>
    public readonly int guardHire;
    public readonly int guardWage;

    public InnPayrollRates(
        int waiterHire, int waiterWage,
        int cookHire, int cookWage,
        int stewardHire, int stewardWage,
        int storytellerHire = 0, int storytellerWage = 0,
        int guardHire = 0, int guardWage = 0)
    {
        this.waiterHire = waiterHire;
        this.waiterWage = waiterWage;
        this.cookHire = cookHire;
        this.cookWage = cookWage;
        this.stewardHire = stewardHire;
        this.stewardWage = stewardWage;
        this.storytellerHire = storytellerHire;
        this.storytellerWage = storytellerWage;
        this.guardHire = guardHire;
        this.guardWage = guardWage;
    }
}

/// <summary>
/// 雇工成本（v0.5 第 15 周，第 1 步）。
///
/// **为什么要有这一层**：最初三个岗位都是 H / C / P 一键免费切换，
/// 免费的东西没法取舍 —— 玩家没有任何理由关心「招谁」，后面要做的
/// 武功词条、说书人 / 护院、招聘 UI 全都立不住。所以先给「用人」定价。
///
/// 两条规则（改之前先读 doc/staff-skill.md 第 1 节）：
/// 1. **雇金一次性，工钱按天**。雇的时候扣「雇金 + 当天工钱」，不是只扣雇金 ——
///    否则玩家会「下午雇、第二天一早解雇」，白用半天还倒赚。当天工钱按全份收，不按比例。
/// 2. **付不出工钱就有人走**，走法见 <see cref="WhoToCut"/>：按性价比从高到低
///    （掌柜 → 跑堂 → 厨子 → 说书人 → 护院）逐个「能付就先付」，付不起的那位当场走人。
///    不是「挑最不划算的减掉」—— 那样手里只剩 7 两时会把店里的人全赶光。
///
/// 纯 C#，不引用 UnityEngine。
/// </summary>
public static class InnPayroll
{
    /// <summary>岗位数量。五个角色枚举是连号 0/1/2/3/4，可以直接当数组下标（存档、词条簿、工钱标记都靠它）。</summary>
    public const int RoleCount = 5;

    /// <summary>
    /// 付不起时的解雇顺序：护院 → 说书人 → 厨子 → 跑堂 → 掌柜。
    ///
    /// **护院排第一**：他值钱的前提是「店里正在闹事」—— 有掌柜却没挂兵器房，或者床位满。
    /// 布局一配齐，他在岗一分钱也多不出来（实测 0 两/日），却天天要领 3 两。
    /// 钱紧的时候先请走「今天可能白站一天」的人。
    ///
    /// **说书人排第二**：他的产出最短视 —— 声望是长期账、文人客要多来几天才看出差别。
    /// 而厨子是当天就少一半餐饮收入、跑堂是当天就少小费，钱紧时那两位才是当天的流水。
    /// </summary>
    private static readonly InnStaffRole[] CutOrder =
    {
        InnStaffRole.Guard,
        InnStaffRole.Storyteller,
        InnStaffRole.Cook,
        InnStaffRole.Waiter,
        InnStaffRole.Steward
    };

    /// <summary>
    /// 开工发钱的顺序：掌柜 → 跑堂 → 厨子 → 说书人 → 护院（**按性价比从高到低**）。
    ///
    /// 为什么不按 <see cref="CutOrder"/> 反过来「砍到付得起为止」：那样手里只剩 7 两时，
    /// 会先把厨子砍了（14 两仍付不起）、再砍跑堂（8 两仍付不起）、最后连掌柜也砍光 ——
    /// 明明 6 两就能留下跑堂，结果一个不剩。反过来「能付就先付最值的」不会出现这种事。
    /// </summary>
    private static readonly InnStaffRole[] KeepOrder =
    {
        InnStaffRole.Steward,
        InnStaffRole.Waiter,
        InnStaffRole.Cook,
        InnStaffRole.Storyteller,
        InnStaffRole.Guard
    };

    /// <summary>
    /// 难度工资倍率（第 17 周）。只改日薪、不改雇金，理由见 <see cref="InnDifficultyTable.Wage"/>：
    /// 雇金是一次性投资，一起放大只会让高压档「今天没人可雇」，不是取舍。
    /// 所有发薪 / 雇人 / 报价 / 面板都从 <see cref="InnDirector.PayrollRates"/> 取，
    /// 在那里套一次就够，不让倍率散落到五处。
    /// </summary>
    public static InnPayrollRates WithWageMultiplier(InnPayrollRates rates, float multiplier)
    {
        return new InnPayrollRates(
            rates.waiterHire, InnDifficultyTable.Wage(rates.waiterWage, multiplier),
            rates.cookHire, InnDifficultyTable.Wage(rates.cookWage, multiplier),
            rates.stewardHire, InnDifficultyTable.Wage(rates.stewardWage, multiplier),
            rates.storytellerHire, InnDifficultyTable.Wage(rates.storytellerWage, multiplier),
            rates.guardHire, InnDifficultyTable.Wage(rates.guardWage, multiplier));
    }

    public static int HireCostOf(InnStaffRole role, InnPayrollRates rates)
    {
        switch (role)
        {
            case InnStaffRole.Waiter: return rates.waiterHire;
            case InnStaffRole.Cook: return rates.cookHire;
            case InnStaffRole.Steward: return rates.stewardHire;
            case InnStaffRole.Storyteller: return rates.storytellerHire;
            case InnStaffRole.Guard: return rates.guardHire;
            default: return 0;
        }
    }

    public static int WageOf(InnStaffRole role, InnPayrollRates rates)
    {
        switch (role)
        {
            case InnStaffRole.Waiter: return rates.waiterWage;
            case InnStaffRole.Cook: return rates.cookWage;
            case InnStaffRole.Steward: return rates.stewardWage;
            case InnStaffRole.Storyteller: return rates.storytellerWage;
            case InnStaffRole.Guard: return rates.guardWage;
            default: return 0;
        }
    }

    /// <summary>岗位名（toast / 日结里用）。</summary>
    public static string RoleName(InnStaffRole role)
    {
        switch (role)
        {
            case InnStaffRole.Waiter: return "店小二";
            case InnStaffRole.Cook: return "厨子";
            case InnStaffRole.Steward: return "掌柜";
            case InnStaffRole.Storyteller: return "说书人";
            case InnStaffRole.Guard: return "护院";
            default: return "伙计";
        }
    }

    /// <summary>今天在岗的几位合计工钱。</summary>
    public static int TotalWage(bool waiter, bool cook, bool steward, InnPayrollRates rates,
        bool storyteller = false, bool guard = false)
    {
        int sum = 0;
        if (waiter)
        {
            sum += rates.waiterWage;
        }

        if (cook)
        {
            sum += rates.cookWage;
        }

        if (steward)
        {
            sum += rates.stewardWage;
        }

        if (storyteller)
        {
            sum += rates.storytellerWage;
        }

        if (guard)
        {
            sum += rates.guardWage;
        }

        return sum;
    }

    /// <summary>
    /// 开工时按「手上有多少银两、谁在岗」算出今天要解雇谁。
    /// 返回**要走的角色**（按 <see cref="CutOrder"/> 排序，方便调用方与自检断言），空列表表示都留得住。
    ///
    /// 走法：按性价比从高到低（掌柜 → 跑堂 → 厨子）逐个「能付就先付」，
    /// 付不起的那位当场走人，剩下的钱继续给下一位。这样做的好处是
    /// **手里还有钱就不会把人赶光** —— 见 <see cref="KeepOrder"/> 的注释。
    ///
    /// 纯函数：真正的解雇与发钱由 InnDirector 做，这里只回答「砍谁」。
    /// </summary>
    public static List<InnStaffRole> WhoToCut(bool waiter, bool cook, bool steward, int silver,
        InnPayrollRates rates, bool storyteller = false, bool guard = false)
    {
        List<InnStaffRole> cuts = new List<InnStaffRole>();
        int budget = silver >= 0 ? silver : 0;

        for (int i = 0; i < KeepOrder.Length; i++)
        {
            InnStaffRole role = KeepOrder[i];
            bool onDuty = role == InnStaffRole.Waiter ? waiter
                : role == InnStaffRole.Cook ? cook
                : role == InnStaffRole.Steward ? steward
                : role == InnStaffRole.Storyteller ? storyteller
                : guard;
            if (!onDuty)
            {
                continue;
            }

            int wage = WageOf(role, rates);
            if (wage <= budget)
            {
                budget -= wage;
                continue;
            }

            cuts.Add(role);
        }

        // 统一按 CutOrder 排一遍：Dictionary / 枚举顺序一旦被改，
        // 调用方与自检看到的东西不该跟着变
        cuts.Sort((a, b) => IndexIn(CutOrder, a).CompareTo(IndexIn(CutOrder, b)));
        return cuts;
    }

    private static int IndexIn(InnStaffRole[] order, InnStaffRole role)
    {
        for (int i = 0; i < order.Length; i++)
        {
            if (order[i] == role)
            {
                return i;
            }
        }

        return order.Length;
    }

    /// <summary>日结里那一行的明细，如「店小二 6 + 厨子 4」。</summary>
    public static string DescribeWages(bool waiter, bool cook, bool steward, InnPayrollRates rates,
        bool storyteller = false, bool guard = false)
    {
        List<string> parts = new List<string>();
        if (waiter)
        {
            parts.Add($"{RoleName(InnStaffRole.Waiter)} {rates.waiterWage}");
        }

        if (cook)
        {
            parts.Add($"{RoleName(InnStaffRole.Cook)} {rates.cookWage}");
        }

        if (steward)
        {
            parts.Add($"{RoleName(InnStaffRole.Steward)} {rates.stewardWage}");
        }

        if (storyteller)
        {
            parts.Add($"{RoleName(InnStaffRole.Storyteller)} {rates.storytellerWage}");
        }

        if (guard)
        {
            parts.Add($"{RoleName(InnStaffRole.Guard)} {rates.guardWage}");
        }

        return parts.Count == 0 ? "今日无人在岗" : string.Join(" + ", parts);
    }
}
