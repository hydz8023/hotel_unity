/// <summary>
/// 跑堂卡住判定（v1.0 第 23 周）。
///
/// 为什么需要它：`InnWaiter.Arrived()` 只看 `remainingDistance`。家具把 NavMesh 挖断、
/// 或目标点落在隔断另一侧时，寻路会给出一个**永远走不完**的路径 ——
/// 跑堂原地站着，客人等到耐心耗尽走人，玩家看到的是"雇了人不干活"。
/// 这类问题自检跑不出来（不涉及数值），只能靠位移监测兜底。
///
/// 纯规则层，不引用 UnityEngine：自检可以直接喂"多少秒没动"来断言阈值。
/// </summary>
public static class InnWaiterStuckRules
{
    /// <summary>多少秒没挪动算卡住。Think 每 0.25 秒决策一次，2.5 秒 = 十次决策原地踏步。</summary>
    public const float AbandonSeconds = 2.5f;

    /// <summary>一次 Think 里位移平方的阈值：0.02 世界单位以内都不算"在走"。</summary>
    public const float MinMoveSqr = 0.0004f;

    /// <summary>连续放弃几位客人之后，把自己拽回门口 —— 说明不是某一位的问题，是自己被困住了。</summary>
    public const int WarpAfterAbandons = 2;

    /// <summary>这一帧的位移够不够算"动了"。</summary>
    public static bool CountsAsMove(float dx, float dz)
    {
        return dx * dx + dz * dz >= MinMoveSqr;
    }

    /// <summary>没动的累计时长是否到了该放弃目标的程度。</summary>
    public static bool ShouldAbandon(float secondsWithoutMove)
    {
        return secondsWithoutMove >= AbandonSeconds;
    }

    /// <summary>连续放弃次数是否到了该重新落位（Warp）的程度。</summary>
    public static bool ShouldWarp(int abandonCount)
    {
        return abandonCount >= WarpAfterAbandons;
    }
}
