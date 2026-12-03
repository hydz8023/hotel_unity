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
    public const float Max = 100f;
    public const float Initial = 50f;

    /// <summary>每接待一位客人涨多少。比扣分温和，玩家「一直接客」才能把对街的份额抢回来。</summary>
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

    public void OnServed()
    {
        Add(GainPerServed);
    }

    /// <summary>按失败方式扣分：闹事扣得比差评狠。</summary>
    public void OnLost(GuestFailBehavior behavior)
    {
        Add(-(behavior == GuestFailBehavior.CauseTrouble ? LossPerTrouble : LossPerBadReview));
    }

    /// <summary>给玩家看的档位描述（面板/日结里的一句话）。</summary>
    public static string Tier(float value)
    {
        if (value >= 80f) return "名动一方";
        if (value >= 65f) return "小有名气";
        if (value >= 50f) return "初露头角";
        if (value >= 35f) return "平平无奇";
        return "声名狼藉";
    }

    private static float Clamp(float v)
    {
        return v < Min ? Min : (v > Max ? Max : v);
    }
}
