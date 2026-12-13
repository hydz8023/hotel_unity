using System;

/// <summary>
/// 声誉：长期口碑，决定本镇客流里玩家能分到几成（<see cref="InnRival.StealRate"/>）。
/// 与「满意度」是两件事：满意度是当下的情绪值（涨落快），声誉是按接待结果慢慢积累的长期账。
/// 阶段一只做一条数值线，不参与势力关系（势力好感留 v0.5）。
///
/// 纯 C#、不依赖 Unity，变化量可以在 Editor 自检里直接断言。
/// </summary>
public class InnReputation
{
    public const float Min = 0f;

    /// <summary>
    /// 上限（第 23 周由 100 提到 120）。
    ///
    /// 原来第 4–5 天就顶满 100，此后所有与声誉挂钩的长期线（对街份额、候选池里的高手、
    /// 名号阶位）全部失去意义 —— 一局 30 天，有 25 天这个数是死的。
    /// 提到 120 并加上 <see cref="OnServed"/> 的递减收益后，顶满要 8–9 天，
    /// 而且越接近顶越慢，玩家不会在第 5 天就"没有长期目标"。
    /// </summary>
    public const float Max = 120f;
    public const float Initial = 50f;

    /// <summary>每接待一位客人涨多少（未计递减）。比扣分温和，玩家「一直接客」才能把对街的份额抢回来。</summary>
    public const float GainPerServed = 1.5f;

    /// <summary>差评/罚款型流失扣多少。</summary>
    public const float LossPerBadReview = 3.0f;

    /// <summary>闹事型流失扣多少（侠客饿着走人，传得最快）。</summary>
    public const float LossPerTrouble = 5.0f;

    public InnReputation(float initial = Initial)
    {
        ResetTo(initial);
    }

    public float Value { get; private set; }

    /// <summary>显示的整数声誉（四舍五入，和面板上看到的一致）。</summary>
    public int Rounded => (int)(Value + 0.5f);

    public void ResetTo(float initial = Initial)
    {
        Value = Clamp(initial);
    }

    public void Add(float delta)
    {
        Value = Clamp(Value + delta);
    }

    /// <summary>
    /// 接待一位客人涨多少。返回值是**实际涨了多少**（钳顶时会变小）。
    /// 第 15 周加了 <paramref name="bonus"/>：说书人开讲时每接待一位多攒一点（见 <see cref="InnStoryteller"/>）。
    /// 加成走参数而不是另开一个入口 —— 声望的增长点只有这一处，多一个入口就有两处会走偏。
    /// </summary>
    public float OnServed(float bonus = 0f)
    {
        float before = Value;

        // 越高越难涨（第 23 周）：满值处只剩三成速度。
        // 不做「顶满后溢出转客流」那种新机制 —— 那会让声誉从一个长期目标变成一台印钞机
        float taper = 1f - 0.7f * (Value / Max);
        Add((GainPerServed + bonus) * taper);
        return Value - before;
    }

    /// <summary>
    /// 按失败方式扣分：闹事扣得比差评狠。
    /// 第 15 周加了 <paramref name="calmTrouble"/>：护院在岗时闹事只按差评那一档扣
    /// （见 <see cref="InnGuard"/>）。判定在 <see cref="InnGuard.TroubleLoss"/> 里只写一处，
    /// 这里只负责「把算好的数扣掉」—— 多一个扣分入口就多一处会走偏的账。
    /// 返回**名义**扣分（5 或 3），封底的钳制不算在里面：日报要写「他替你挡下多少」，
    /// 那是 5 与 3 的差，不是「离 0 还有多远」。
    /// </summary>
    public float OnLost(GuestFailBehavior behavior, bool calmTrouble = false)
    {
        bool trouble = behavior == GuestFailBehavior.CauseTrouble;
        // 5 与 3 的换算只写在 InnGuard.TroubleLoss 一处：这里不重新判一遍「护院在不在」，
        // 只把「闹事有没有被压住」这个事实递进去
        float loss = trouble
            ? InnGuard.TroubleLoss(LossPerTrouble, calmTrouble)
            : LossPerBadReview;
        Add(-loss);
        return loss;
    }

    /// <summary>给玩家看的档位描述（面板/日结里的一句话）。阈值按上限 120 等比放大，开局 50 仍是「初露头角」。</summary>
    public static string Tier(float value)
    {
        if (value >= 96f) return "名动一方";
        if (value >= 76f) return "小有名气";
        if (value >= 48f) return "初露头角";
        if (value >= 32f) return "平平无奇";
        return "声名狼藉";
    }

    private static float Clamp(float v)
    {
        return v < Min ? Min : (v > Max ? Max : v);
    }
}
