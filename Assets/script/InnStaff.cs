using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 一次接待「是谁促成的」。决定要不要加跑堂小费，也让日结能按来源分开统计。
/// </summary>
public enum InnServeSource
{
    /// <summary>客人自己进屋。没有跑堂时的兜底，行为等同 v0.2。</summary>
    Self,

    /// <summary>店小二引路（会带小费）。</summary>
    Waiter,

    /// <summary>玩家直接点客人（手动回退，也给小费 —— 玩家亲自招呼比小二更周到）。</summary>
    Player
}

/// <summary>
/// 店小二体力（纯数据，不碰 MonoBehaviour）。
/// 单独抽出来的理由：体力/疲劳/回岗这三条规则的边界条件（刚好耗尽、刚好回到阈值、
/// 休息期间又被叫走）最容易写反，而这些都能在编辑器自检里纯逻辑跑到，
/// 不需要真的摆一局等 3 分钟看跑堂会不会累死。
/// </summary>
public class InnWaiterStamina
{
    /// <summary>掉到这个值以下就必须去歇着。留 20 的余量，是为了让「最后一位客人」还能被接住。</summary>
    public const float TiredAt = 20f;

    /// <summary>休息回到这个值才回岗。不能设太低 —— 否则刚回岗接一位又累倒，来回跑更费时间。</summary>
    public const float ResumeAt = 60f;

    private readonly float max;
    private readonly float serveCost;
    private readonly float idleRegen;
    private readonly float walkRegen;
    private readonly float restRegen;

    /// <summary>当前体力值。只读：外部只能通过 SpendServing / Regenerate 改它。</summary>
    public float Value { get; private set; }

    public InnWaiterStamina(float max, float serveCost, float idleRegen, float walkRegen, float restRegen)
    {
        this.max = Mathf.Max(1f, max);
        this.serveCost = Mathf.Max(0f, serveCost);
        // 三种恢复速率都至少给一点点：设成 0 会让「站一会儿回血」这条规则完全失灵，
        // 玩家看到的就是跑堂永远躺着，却不知道为什么
        this.idleRegen = Mathf.Max(0.01f, idleRegen);
        this.walkRegen = Mathf.Max(0.01f, walkRegen);
        this.restRegen = Mathf.Max(0.01f, restRegen);
        Value = this.max;
    }

    public float Max => max;

    /// <summary>0–1，HUD 的体力条直接用这个。</summary>
    public float Normalized => Mathf.Clamp01(Value / max);

    /// <summary>累到该休息了。</summary>
    public bool IsTired => Value <= TiredAt;

    /// <summary>休息够了可以回岗。</summary>
    public bool CanResume => Value >= ResumeAt;

    /// <summary>扣一次接待的体力。不做「不够就不让接」——那会让跑堂在客人面前站着不动，比累倒更难理解。</summary>
    public void SpendServing()
    {
        Value = Mathf.Max(0f, Value - serveCost);
    }

    /// <summary>按当前状态回体力。resting=true 时用休息速率。</summary>
    public void Regenerate(float deltaTime, bool resting, bool walking)
    {
        if (deltaTime <= 0f)
        {
            return;
        }

        float rate = resting ? restRegen : (walking ? walkRegen : idleRegen);
        Value = Mathf.Min(max, Value + rate * deltaTime);
    }

    public void ResetToFull()
    {
        Value = max;
    }
}

/// <summary>
/// 跑堂选客人的规则（纯函数）。抽出来是因为「谁先被伺候」直接决定玩家看到的公平感：
/// 如果总挑最近的，离门口远的那位会被饿死；所以带一档冷却，接过又失败的先跳过。
/// </summary>
public static class InnWaiterPick
{
    /// <summary>
    /// 从候选里挑最近的一个，跳过冷却未结束的。
    /// 返回下标；没有可用的返回 -1。
    /// </summary>
    public static int Nearest(Vector3 self, IReadOnlyList<Vector3> positions, IReadOnlyList<float> blockedUntil, float now)
    {
        if (positions == null || positions.Count == 0)
        {
            return -1;
        }

        int best = -1;
        float bestSqr = float.MaxValue;

        for (int i = 0; i < positions.Count; i++)
        {
            if (blockedUntil != null && i < blockedUntil.Count && now < blockedUntil[i])
            {
                continue;
            }

            float sqr = (positions[i] - self).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                best = i;
            }
        }

        return best;
    }
}
