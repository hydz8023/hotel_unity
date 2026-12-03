using System;

/// <summary>
/// 床位账本：本日可接待的铺位总数与已占用铺位。
///
/// 规则：一张床每天只服务一位客人（入住即占用，次日清零）。这决定了「一天最多能接几位客人」，
/// 而不只是「有没有床」—— 后者会让一张床无限接待，空间和家具就永远不构成取舍。
///
/// 纯 C#（不依赖 UnityEngine），可脱离场景验证（见 Assets/Editor/NeedMatcherSelfTest.cs）。
/// 铺位不由具体某张床持有：同类型床容量一致，计数即可；将来若出现「大床接两位」，
/// 再按家具实例分桶即可，本类的 Capacity/Used 语义不用变。
/// </summary>
public sealed class BedLedger
{
    private int capacity;
    private int used;

    /// <summary>本日总铺位 = 床数 × 每床每日接待数。</summary>
    public int Capacity => capacity;

    /// <summary>已占用铺位。撤床导致容量变小时按容量截断，避免显示 4/3 这种数字。</summary>
    public int Used => used < 0 ? 0 : (used > capacity ? capacity : used);

    public int Free => capacity - Used;

    public bool IsFull => used >= capacity;

    /// <summary>重新设定容量（布置变化时调用）。不重置占用：日中撤床不返还已接待的名额。</summary>
    public void Configure(int slots)
    {
        capacity = slots < 0 ? 0 : slots;
        if (used > capacity)
        {
            used = capacity;
        }
    }

    /// <summary>新的一天：铺位全部空出来。</summary>
    public void ResetUsage()
    {
        used = 0;
    }

    /// <summary>尝试占用一个铺位。满员返回 false，调用方应把客人判为「床位已满」。</summary>
    public bool TryOccupy()
    {
        if (used >= capacity)
        {
            return false;
        }

        used++;
        return true;
    }

    /// <summary>退还一个铺位（当前日循环不使用，留给「客人提前离店」类玩法）。</summary>
    public void Release()
    {
        if (used > 0)
        {
            used--;
        }
    }

    /// <summary>调试/自检用的可读摘要，如 "2/5"。</summary>
    public override string ToString()
    {
        return $"{Used}/{Capacity}";
    }
}
