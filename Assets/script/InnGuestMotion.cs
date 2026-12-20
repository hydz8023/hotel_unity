using System;

/// <summary>客人的可视姿态（第 22 周 + v1.1 方向九第二段）。只描述"看起来在干什么"，不参与任何结算。</summary>
public enum InnGuestPose
{
    Walk,    // 进门走路：摆臂摆腿
    Stand,   // 站定等待：轻微呼吸
    Sit,     // 落座等待：身体下沉、腿前伸（有餐位时才用）
    Eat,     // 站着吃饭：小幅咀嚼 + 手腕动作
    Leave,   // 离场：幅度小、步频快
    EatSit,  // v1.1 方向九：坐在椅子上吃（坐姿 + 咀嚼）
    Lie      // v1.1 方向九：躺上床（身体放平、腿伸直，不咀嚼）
}

/// <summary>一帧姿态采样。四个数都是 0–1 附近的相对量，Guest 把它们换算成位移/角度。</summary>
public readonly struct InnGuestPoseSample
{
    public readonly float armSwing;
    public readonly float legSwing;
    public readonly float bodyDrop;
    public readonly float chew;

    public InnGuestPoseSample(float armSwing, float legSwing, float bodyDrop, float chew)
    {
        this.armSwing = armSwing;
        this.legSwing = legSwing;
        this.bodyDrop = bodyDrop;
        this.chew = chew;
    }
}

/// <summary>
/// 客人动作的纯函数层（v1.0 第 22 周）。
///
/// 为什么单独抽出来：动画数值改坏不会报错，只会"看起来像抽搐"。把它做成纯函数后，
/// 自检能直接验摆幅、坐姿高度、咀嚼周期，不必在 Unity 里肉眼看。
/// **这里不改任何经营数值**：坐下不加速需求、吃饭不提前收钱，结算仍只走 InnDirector.TryServeGuest。
/// </summary>
public static class InnGuestMotion
{
    /// <summary>走路一个完整步态周期（秒）。0.56 秒对应约 1.8 步/秒，和 1.2 秒走完 3 格的速度相称。</summary>
    public const float WalkCycleSeconds = 0.56f;

    /// <summary>站定多久之后坐下。太早坐下会盖掉"招呼语 → 需求气泡"这条新手指引链。</summary>
    public const float SitAfterSeconds = 2.6f;

    /// <summary>入住后吃饭动画时长。结算在动画开始前就已完成，这只是收尾表现。</summary>
    public const float EatSeconds = 1.05f;

    /// <summary>脚步声间隔。同屏多人时由 Guest 全局节流，不能靠这里限流。</summary>
    public const float StepIntervalSeconds = 0.42f;

    private const float TwoPi = (float)(Math.PI * 2.0);

    /// <summary>
    /// 取某时刻的姿态。time 是"进入该姿态后的秒数"，不是全局时间 ——
    /// 这样同一位客人从走路切到坐下不会继承一个乱七八糟的相位。
    /// </summary>
    public static InnGuestPoseSample Sample(InnGuestPose pose, float time)
    {
        float t = time < 0f ? 0f : time;

        switch (pose)
        {
            case InnGuestPose.Walk:
            {
                float phase = TwoPi * t / WalkCycleSeconds;
                float swing = (float)Math.Sin(phase) * 0.85f;
                return new InnGuestPoseSample(swing, -swing, 0f, 0f);
            }
            case InnGuestPose.Sit:
                // 腿前伸、身体沉下去；手臂搭在桌沿不动
                return new InnGuestPoseSample(-0.22f, 0.72f, 1f, 0f);
            case InnGuestPose.Eat:
            {
                float chew = (float)Math.Abs((float)Math.Sin(TwoPi * t / 0.32f)) * 0.75f;
                return new InnGuestPoseSample(0.38f, 0f, 0.55f, chew);
            }
            case InnGuestPose.EatSit:
            {
                // 坐姿底子（身体下沉、腿前伸）加咀嚼；手臂在桌沿小幅动
                float chew = (float)Math.Abs((float)Math.Sin(TwoPi * t / 0.32f)) * 0.75f;
                float arm = 0.25f + (float)Math.Sin(TwoPi * t / 0.32f) * 0.12f;
                return new InnGuestPoseSample(arm, 0.72f, 1f, chew);
            }
            case InnGuestPose.Lie:
                // 躺平：身体完全放平、腿伸直，没有咀嚼（Guest 在 ApplyPose 里另有躺姿几何）
                return new InnGuestPoseSample(-0.08f, 0.95f, 1f, 0f);
            case InnGuestPose.Leave:
            {
                float phase = TwoPi * t / (WalkCycleSeconds * 0.7f);
                float swing = (float)Math.Sin(phase) * 0.42f;
                return new InnGuestPoseSample(swing, -swing, 0f, 0f);
            }
            case InnGuestPose.Stand:
            default:
                // 站着时只留一点点呼吸起伏，不能像走路一样摆手 —— 那会让玩家误以为客人还要走
                return new InnGuestPoseSample((float)Math.Sin(t * 1.6f) * 0.05f, 0f, 0f, 0f);
        }
    }

    /// <summary>有餐位、且站定够久，才坐下来。没摆桌椅的店让客人站着等，行为与第 22 周前一致。</summary>
    public static bool ShouldSit(float waitedSeconds, bool hasDiningSeat)
    {
        return hasDiningSeat && waitedSeconds >= SitAfterSeconds;
    }

    /// <summary>走路 elapsed 秒内应该响过几次脚步（从 0 起算，第 0.42 秒第一声）。</summary>
    public static int StepCount(float walkElapsed)
    {
        if (walkElapsed < StepIntervalSeconds)
        {
            return 0;
        }

        return (int)Math.Floor(walkElapsed / StepIntervalSeconds);
    }
}
