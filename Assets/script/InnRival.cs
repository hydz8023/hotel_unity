using System;

/// <summary>
/// 对街对手客栈（v0.3 阶段一：只争白日客流，没有夜间动作）。
/// 纯 C#、不依赖 Unity 运行时，分流公式可以在 Editor 自检里直接断言。
///
/// 口径：本镇客流（<see cref="InnConfig.guestsPerDayMin"/> / <see cref="InnConfig.guestsPerDayMax"/>
/// 加扩建加成）是全镇总需求，再按「声誉差」决定对街分走多少。
/// **不对整位取整**：小数部分进 carry 池逐日累积 —— 否则 6% 的份额落在 6–8 人的客流里
/// 永远被四舍五入成 0，玩家看不到任何压力，这条机制等于不存在。
/// </summary>
/// <summary>对手的处境阶段（v1.1 方向三），由当前声誉唯一决定，不落盘。</summary>
public enum InnRivalMood
{
    /// <summary>守成：按原始数值经营（25 &lt; 声誉 &lt; 80，或已关门）。</summary>
    Normal = 0,

    /// <summary>扩张：声誉 ≥ 80，基准份额 +2%（老店变强后更挤占本镇客流）。</summary>
    Expanding = 1,

    /// <summary>拼命：声誉 ≤ 25（尚未关门），基准份额 +4%、夜里摸店概率 ×2（逼急了反扑）。</summary>
    Desperate = 2
}

public class InnRival
{
    public const float MinStealRate = 0.02f;
    public const float MaxStealRate = 0.40f;

    /// <summary>
    /// 关门线（v1.1 方向二）：对手声誉 ≤ 此值即「关门歇业」—— 不再涨、不再分客、不再夜里摸店。
    /// 不另设落盘标记：退场后 <see cref="AdvanceDay"/> 不再涨声誉，读档按同一 reputation 判断仍是退场；
    /// 只有玩家再把它压更低，不会自己复活。
    /// </summary>
    public const float RetireReputation = 10f;

    /// <summary>扩张线（v1.1 方向三）：声誉 ≥ 此值进入「扩张」，份额基准 +<see cref="ExpandStealBaseBonus"/>。</summary>
    public const float ExpandAt = 80f;

    /// <summary>拼命线：声誉 ≤ 此值（且没关门）进入「拼命」，份额基准 +<see cref="DesperateStealBaseBonus"/>、夜袭 ×<see cref="DesperateCounterChanceMultiplier"/>。</summary>
    public const float DesperateAt = 25f;

    public const float ExpandStealBaseBonus = 0.02f;
    public const float DesperateStealBaseBonus = 0.04f;
    public const float DesperateCounterChanceMultiplier = 2f;

    private float carry;   // 未凑成整位的分流累计

    public InnRival(
        string name,
        float reputation,
        float dailyGrowth,
        float stealBase,
        float stealPerPoint,
        float grudge = 1f,
        float counterChance = 0f)
    {
        Name = string.IsNullOrEmpty(name) ? "悦来客栈" : name;
        Reputation = Clamp(reputation);
        DailyGrowth = Math.Max(0f, dailyGrowth);
        StealBase = Clamp01(stealBase);
        StealPerPoint = Math.Max(0f, stealPerPoint);
        Grudge = Math.Max(0f, grudge);
        CounterChance = Clamp01(counterChance);
    }

    /// <summary>
    /// 记仇系数（第 20 周）：说书造谣被识破时，反噬声誉 × 这个数。
    /// 悦来/醉仙楼 1.0，黑店 1.5 —— 「最记仇」要有可测的代价，不是文案里写一句。
    /// </summary>
    public float Grudge { get; }

    /// <summary>每晚趁夜摸店的基准概率（第 20 周）。守夜可挡；每晚最多一家反击成功。</summary>
    public float CounterChance { get; }

    public string Name { get; }

    /// <summary>对街声誉（0–100）。每天自然上涨，玩家不经营就会慢慢被拉开。</summary>
    public float Reputation { get; private set; }

    public float DailyGrowth { get; }

    /// <summary>声誉相等时也要分走的基准份额（对街是老店，起手就有底子）。</summary>
    public float StealBase { get; }

    /// <summary>每一步声誉差带来的份额变化。差 1 点 = 0.4%，差 20 点 = 8%。</summary>
    public float StealPerPoint { get; }

    /// <summary>尚未凑成整位的分流累计（0–1），跨天保留。</summary>
    public float Carry => carry;

    /// <summary>今日被对街分走的比例：声誉越差分得越多；基准按阶段加成（v1.1 方向三）。</summary>
    public float StealRate(float playerReputation)
    {
        float rate = EffectiveStealBase + (Reputation - playerReputation) * StealPerPoint;
        return Clamp(rate, MinStealRate, MaxStealRate);
    }

    /// <summary>
    /// 从本镇客流里分走若干位（含跨天的小数累计）。至少给玩家留下 1 位：
    /// 一位客人都分不到的局面没有可玩性，只会让玩家觉得被系统针对。
    /// </summary>
    /// <summary>
    /// 从本镇客流里分走若干位（含跨天的小数累计）。至少给玩家留下 1 位。
    /// <paramref name="maxTake"/> 是第 16 周加的**外部额度**：多家客栈共享一个客流池时，
    /// 前一家先拿，后一家只能拿剩下的 —— 不传时和单家版行为完全一致。
    /// 被额度截断的那部分不做废：继续留在 carry 里，明天还能抢。
    /// </summary>
    public int TakeGuests(int townFlow, float playerReputation, int maxTake = -1)
    {
        if (townFlow <= 0)
        {
            return 0;
        }

        float want = townFlow * StealRate(playerReputation) + carry;
        int taken = (int)want;                       // want ≥ 0，向下取整即可
        int limit = Math.Max(0, townFlow - 1);       // 至少留 1 位给玩家
        if (maxTake >= 0)
        {
            limit = Math.Min(limit, maxTake);
        }

        if (taken > limit)
        {
            taken = limit;
        }

        carry = want - taken;
        if (carry < 0f)
        {
            carry = 0f;
        }
        else if (carry > 1f)
        {
            carry = 1f;                              // 兜底，避免 clamp 后无限攒
        }

        return taken;
    }

    /// <summary>跨日：对街自己也在经营。关门的对手不再涨声誉（否则退场会在次日复活）。</summary>
    public void AdvanceDay()
    {
        if (IsRetired)
        {
            return;
        }
        Reputation = Clamp(Reputation + DailyGrowth);
    }

    /// <summary>
    /// 夜间说书造谣压低对手声誉（第 19 周）。delta 传负数；自然成长仍走 AdvanceDay。
    /// 口径：只由夜间结算调用，别处不许改对手声誉 —— 否则日结的「对街形势」和面板会对不上。
    /// </summary>
    public void AddReputation(float delta)
    {
        Reputation = Clamp(Reputation + delta);
    }

    /// <summary>是否已被打垮关门（声誉 ≤ <see cref="RetireReputation"/>）。</summary>
    public bool IsRetired => Reputation <= RetireReputation;

    /// <summary>当前处境。关门后不再参与任何阶段（按 Normal 处理，夜里也不出手）。</summary>
    public InnRivalMood Mood
    {
        get
        {
            if (IsRetired)
            {
                return InnRivalMood.Normal;
            }
            if (Reputation >= ExpandAt)
            {
                return InnRivalMood.Expanding;
            }
            if (Reputation <= DesperateAt)
            {
                return InnRivalMood.Desperate;
            }
            return InnRivalMood.Normal;
        }
    }

    /// <summary>面板/日结用的阶段名：守成 / 扩张 / 拼命 / 已关门。</summary>
    public string MoodName
    {
        get
        {
            if (IsRetired)
            {
                return "已关门";
            }
            switch (Mood)
            {
                case InnRivalMood.Expanding: return "扩张";
                case InnRivalMood.Desperate: return "拼命";
                default: return "守成";
            }
        }
    }

    /// <summary>计份额时用的基准：原始 StealBase + 阶段加成（扩张 +2%、拼命 +4%）。</summary>
    public float EffectiveStealBase
    {
        get
        {
            switch (Mood)
            {
                case InnRivalMood.Expanding: return Clamp01(StealBase + ExpandStealBaseBonus);
                case InnRivalMood.Desperate: return Clamp01(StealBase + DesperateStealBaseBonus);
                default: return StealBase;
            }
        }
    }

    /// <summary>掷夜袭时用的概率：拼命 ×2、封顶 100%；已关门为 0。</summary>
    public float EffectiveCounterChance
    {
        get
        {
            if (IsRetired)
            {
                return 0f;
            }
            float chance = CounterChance;
            if (Mood == InnRivalMood.Desperate)
            {
                chance *= DesperateCounterChanceMultiplier;
            }
            return Clamp01(chance);
        }
    }

    /// <summary>日结/提示里的一句话，如「对街悦来客栈分走 1 位（声誉 56 vs 71）」。</summary>
    public string DescribeSteal(int stolen, int townFlow, float playerReputation)
    {
        int percent = townFlow > 0 ? RoundToInt(stolen * 100f / townFlow) : 0;
        return stolen > 0
            ? $"对街{Name}分走 {stolen} 位（{percent}%｜声誉 {RoundToInt(playerReputation)} vs {RoundToInt(Reputation)}）"
            : $"对街{Name}没抢到客（声誉 {RoundToInt(playerReputation)} vs {RoundToInt(Reputation)}）";
    }

    private static float Clamp(float v, float min = 0f, float max = 100f)
    {
        return v < min ? min : (v > max ? max : v);
    }

    private static float Clamp01(float v)
    {
        return v < 0f ? 0f : (v > 1f ? 1f : v);
    }

    private static int RoundToInt(float v)
    {
        return (int)(v + (v >= 0f ? 0.5f : -0.5f));
    }
}
