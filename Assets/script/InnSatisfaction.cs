using System;

/// <summary>
/// 满意度口碑规则（v1.1 方向一）。
///
/// 口径：**满意度是「当日的服务口碑」，不是第二条声誉**。
/// 每天开盘回到基准（InnDirector.BeginPrep），接待顺畅 / 标签房匹配加分，
/// 流失 / 缺料 / 厨房排满 / 标签不符 / 打烊压单扣分；日结时按当日满意度折成后果：
/// - 当日满意度 ≥ 高线（默认 80）：每位入住多给一份赏钱（接待当刻结），日结再加声誉；
/// - 当日满意度 ≤ 低线（默认 40）：日结扣声誉；
/// - 中间段不奖不罚。
///
/// 设计约束：
/// - 阈值与数值全部从 <see cref="InnConfig"/> 传入，本类不读配置、不持状态；
/// - 判定只在这一处（InnDirector / 仿真都调这里），不要在两处各写一套比较；
/// - 纯 C#，无 UnityEngine 依赖，可进离线断言。
/// </summary>
public static class InnSatisfactionRules
{
    /// <summary>当日满意度是否达到「口碑好」。</summary>
    public static bool IsPleased(float satisfaction, float highLine)
    {
        return satisfaction >= highLine;
    }

    /// <summary>当日满意度是否低到「口碑差」。</summary>
    public static bool IsUpset(float satisfaction, float lowLine)
    {
        return satisfaction <= lowLine;
    }

    /// <summary>口碑好时每位入住多给的赏钱；其他档位为 0。</summary>
    public static int TipBonus(float satisfaction, float highLine, int tip)
    {
        return IsPleased(satisfaction, highLine) ? Math.Max(0, tip) : 0;
    }

    /// <summary>日结把当日满意度折成声誉：高线 +bonus、低线 −penalty、中间 0。</summary>
    public static int ReputationDelta(float satisfaction, float highLine, float lowLine,
        int pleasedBonus, int upsetPenalty)
    {
        if (IsPleased(satisfaction, highLine))
        {
            return Math.Max(0, pleasedBonus);
        }

        if (IsUpset(satisfaction, lowLine))
        {
            return -Math.Max(0, upsetPenalty);
        }

        return 0;
    }
}
