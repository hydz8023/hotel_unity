using System.Collections.Generic;
using System.Text;

/// <summary>
/// <see cref="InnDayForecast.Compute"/> 的输入：全是纯数据 / 纯 C# 对象，自检能直接构造。
/// </summary>
public struct InnDayForecastInput
{
    public int day;

    // ── 本镇客流的三块加成（与 InnDirector.OpenDay 的 guestMin/Max 同口径）──
    public int guestsPerDayMin;
    public int guestsPerDayMax;
    public int expandBonus;
    public int rankBonus;
    public int dishFlowBonus;

    /// <summary>今日变数对客流的修正（<see cref="InnForecast.GuestDelta"/>：节日 +2 / 淡日 −2）。</summary>
    public int forecastGuestDelta;

    /// <summary>说书人招来的增量文人（不满足条件时传 0）。</summary>
    public int storytellerScholars;

    public float playerReputation;

    /// <summary>对街对手列表（只读：预估不碰 carry 池，不掷骰）。</summary>
    public IReadOnlyList<InnRival> rivals;

    // ── 今日固定支出：在岗岗位 × 费率（费率已含难度倍率，与 PayDailyWages 同一份）──
    public bool waiter;
    public bool cook;
    public bool steward;
    public bool storyteller;
    public bool guard;
    public InnPayrollRates payrollRates;

    /// <summary>今日自动备料预估（调用方按当前库存 + 今日单价算好，见 InnInventory.RestockCost）。</summary>
    public int restockCost;
}

public struct InnDayForecastResult
{
    /// <summary>本镇客流区间（已含扩建 / 等级 / 排行 / 今日变数）。</summary>
    public int townMin;
    public int townMax;

    /// <summary>对街预计分走区间。</summary>
    public int rivalTakeMin;
    public int rivalTakeMax;

    /// <summary>扣掉对街分流之后、今天预计能接的客人区间（已含说书人增量）。</summary>
    public int guestsMin;
    public int guestsMax;

    public int wageCost;
    public int restockCost;

    public int FixedCost => wageCost + restockCost;
}

/// <summary>
/// 准备阶段的经营预估（Phase 3）：**纯函数**，不掷骰、不写任何状态。
/// 与 <see cref="InnDirector.OpenDay"/> 的实际结算共用同一套公式：
/// 本镇客流 = 基准 + 扩建 + 等级 + 排行 + 今日变数；对街按份额并行算 want、串行分额度；
/// 工钱走 <see cref="InnPayroll.TotalWage"/>，备料走 <see cref="InnInventory.RestockCost"/>。
/// HUD 的预估行与自检都读这里，不各自再拼一份算法。
/// </summary>
public static class InnDayForecast
{
    /// <summary>
    /// 预估对街今天能分走几位。口径对齐 <see cref="InnRivals.TakeGuests"/>：
    /// 每家按「本镇客流 × 自己的份额 + carry」算想抢几位，再按名单顺序发剩余额度，
    /// 合计最多 townFlow − 1 位。**只读**：不修改 carry 池，所以准备阶段反复调用也不会改变实际分流。
    /// </summary>
    public static int EstimateRivalsTake(int townFlow, float playerReputation, IReadOnlyList<InnRival> rivals)
    {
        if (rivals == null || rivals.Count == 0 || townFlow <= 0)
        {
            return 0;
        }

        int room = townFlow - 1;
        if (room <= 0)
        {
            return 0;
        }

        int taken = 0;
        for (int i = 0; i < rivals.Count; i++)
        {
            InnRival rival = rivals[i];
            if (rival == null || rival.IsRetired)
            {
                continue;
            }

            int quota = room - taken;
            if (quota <= 0)
            {
                break;
            }

            float want = townFlow * rival.StealRate(playerReputation) + rival.Carry;
            int eat = (int)want;   // want ≥ 0，向下取整，与 TakeGuests 一致
            if (eat > quota)
            {
                eat = quota;
            }

            if (eat > 0)
            {
                taken += eat;
            }
        }

        return taken;
    }

    /// <summary>
    /// 算出今天的经营预估。确定性：同输入同输出（不含随机数）。
    /// 区间取「小客流 + 多分流」为下限、「大客流 + 少分流」为上限，至少 1 位（与 targetGuestsToday 的保底一致）。
    /// </summary>
    public static InnDayForecastResult Compute(InnDayForecastInput input)
    {
        int baseMin = input.guestsPerDayMin + input.expandBonus + input.rankBonus + input.dishFlowBonus;
        int baseMax = input.guestsPerDayMax + input.expandBonus + input.rankBonus + input.dishFlowBonus;
        if (baseMax < baseMin)
        {
            int swap = baseMin;
            baseMin = baseMax;
            baseMax = swap;
        }

        int townMin = baseMin + input.forecastGuestDelta;
        int townMax = baseMax + input.forecastGuestDelta;
        if (townMin < 1) townMin = 1;
        if (townMax < 1) townMax = 1;
        if (townMax < townMin)
        {
            int swap = townMin;
            townMin = townMax;
            townMax = swap;
        }

        int takeAtMin = ClampTake(EstimateRivalsTake(townMin, input.playerReputation, input.rivals), townMin);
        int takeAtMax = ClampTake(EstimateRivalsTake(townMax, input.playerReputation, input.rivals), townMax);
        int rivalMin = takeAtMin < takeAtMax ? takeAtMin : takeAtMax;
        int rivalMax = takeAtMin > takeAtMax ? takeAtMin : takeAtMax;

        int scholars = input.storytellerScholars > 0 ? input.storytellerScholars : 0;
        int guestsMin = KeepOne(townMin - takeAtMax) + scholars;
        int guestsMax = KeepOne(townMax - takeAtMin) + scholars;

        int wage = InnPayroll.TotalWage(
            input.waiter, input.cook, input.steward, input.payrollRates, input.storyteller, input.guard);
        int restock = input.restockCost > 0 ? input.restockCost : 0;

        return new InnDayForecastResult
        {
            townMin = townMin,
            townMax = townMax,
            rivalTakeMin = rivalMin,
            rivalTakeMax = rivalMax,
            guestsMin = guestsMin,
            guestsMax = guestsMax,
            wageCost = wage,
            restockCost = restock
        };
    }

    /// <summary>
    /// HUD 准备行的一句话：预计来客区间（含本镇与对街）、固定支出（工钱 + 备料）、时令菜。
    /// 没有任何预估时也给出完整骨架，不写空串 —— 空行会让玩家以为预估坏了。
    /// </summary>
    public static string Describe(InnDayForecastResult result, string seasonalName)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append($"今日预计来客 {result.guestsMin}–{result.guestsMax} 位（本镇 {result.townMin}–{result.townMax}");
        if (result.rivalTakeMax > 0)
        {
            sb.Append(result.rivalTakeMin == result.rivalTakeMax
                ? $"，对街约分 {result.rivalTakeMax}"
                : $"，对街约分 {result.rivalTakeMin}–{result.rivalTakeMax}");
        }

        sb.Append("）｜固定支出 工钱 ").Append(result.wageCost)
            .Append(" + 备料约 ").Append(result.restockCost).Append(" 两");
        if (!string.IsNullOrEmpty(seasonalName))
        {
            sb.Append("｜时令菜：").Append(seasonalName);
        }

        return sb.ToString();
    }

    /// <summary>营业中 HUD 的进度行：已到 / 目标 / 在店 / 厨房压单。</summary>
    public static string DescribeOpen(int spawned, int target, int inside, int kitchenPending)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append($"营业中：已到 {spawned}/{target} 位");
        if (inside > 0)
        {
            sb.Append($" · 在店 {inside} 位");
        }

        if (kitchenPending > 0)
        {
            sb.Append($" · 厨房压着 {kitchenPending} 单");
        }

        return sb.ToString();
    }

    private static int ClampTake(int estimate, int townFlow)
    {
        int limit = townFlow - 1;
        if (limit < 0) limit = 0;
        if (estimate < 0) return 0;
        return estimate > limit ? limit : estimate;
    }

    private static int KeepOne(int value)
    {
        return value < 1 ? 1 : value;
    }
}
