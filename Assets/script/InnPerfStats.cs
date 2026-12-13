using System;

/// <summary>
/// 帧时间统计的纯规则层（v1.0 第 23 周）。
///
/// 为什么先做这个：第 22 周画质三档只写了参数，工程里**没有任何帧率测量**，
/// 于是"稳定 60fps"这类验收根本无法判定。先有数，再谈优化。
///
/// 不引用 UnityEngine：样本按秒传入，自检可以离线喂一串假帧时间断言统计口径。
/// 环形缓冲全预分配，采样路径零 GC —— 否则测量本身会污染测量对象。
/// </summary>
public sealed class InnPerfStats
{
    /// <summary>默认窗口 180 帧 ≈ 60fps 下 3 秒。太短会被偶发卡顿带偏，太长看不见瞬断。</summary>
    public const int DefaultCapacity = 180;

    private readonly float[] frameMs;
    private readonly float[] sortedBuffer;
    private int cursor;
    private int count;

    public InnPerfStats(int capacity = DefaultCapacity)
    {
        int size = capacity < 8 ? 8 : capacity;
        frameMs = new float[size];
        sortedBuffer = new float[size];
    }

    public int Capacity => frameMs.Length;

    /// <summary>已采集的有效样本数（未填满窗口时小于 Capacity）。</summary>
    public int Count => count;

    public void Reset()
    {
        cursor = 0;
        count = 0;
    }

    /// <summary>喂一帧。非正数或 NaN 直接丢弃：暂停/切后台会给出 0，混进来会把均值拉成 0ms。</summary>
    public void Sample(float deltaSeconds)
    {
        if (deltaSeconds <= 0f || float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds))
        {
            return;
        }

        frameMs[cursor] = deltaSeconds * 1000f;
        cursor = (cursor + 1) % frameMs.Length;
        if (count < frameMs.Length)
        {
            count++;
        }
    }

    public float AverageMs => count == 0 ? 0f : Sum() / count;

    public float Fps
    {
        get
        {
            float avg = AverageMs;
            return avg <= 0.0001f ? 0f : 1000f / avg;
        }
    }

    /// <summary>最差 1% 帧的均值（业界口径的 "1% low" 反面：这里给的是最差帧本身）。</summary>
    public float WorstMs => Percentile(0.99f);

    /// <summary>
    /// 分位数（0–1）。用「向上取整」定位，样本很少时 p99 就退化成最差帧，
    /// 不会因为取整成 0 而永远报 0ms。
    /// </summary>
    public float Percentile(float ratio)
    {
        if (count == 0)
        {
            return 0f;
        }

        float clamped = ratio < 0f ? 0f : (ratio > 1f ? 1f : ratio);
        int length = count;
        Array.Copy(frameMs, sortedBuffer, length);
        Array.Sort(sortedBuffer, 0, length);

        int index = (int)Math.Ceiling(clamped * length) - 1;
        if (index < 0)
        {
            index = 0;
        }
        if (index >= length)
        {
            index = length - 1;
        }

        return sortedBuffer[index];
    }

    /// <summary>超过预算的帧占比。60fps 预算是 16.67ms，用它判断「掉帧是否常态」。</summary>
    public float OverBudgetRatio(float budgetMs)
    {
        if (count == 0 || budgetMs <= 0f)
        {
            return 0f;
        }

        int over = 0;
        for (int i = 0; i < count; i++)
        {
            if (frameMs[i] > budgetMs)
            {
                over++;
            }
        }

        return over / (float)count;
    }

    private float Sum()
    {
        float total = 0f;
        for (int i = 0; i < count; i++)
        {
            total += frameMs[i];
        }

        return total;
    }
}
