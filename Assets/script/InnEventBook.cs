using System;
using System.Collections.Generic;

/// <summary>
/// 经营事件的触发与冷却记录（第 17 周第 3 步）。纯 C#，不碰 UnityEngine。
/// 与 <see cref="FactionEventBook"/> 是**两本独立的账**：同一天两类事件互斥，
/// 但各自的冷却分开算 —— 共用一本会让「刚演完查案」把踢馆也挡掉，玩家会觉得镇上突然没事发生。
/// </summary>
public class InnEventBook
{
    /// <summary>基础触发率。势力事件 50%/天，这里 45%/天，两类加起来约 72%/天，
    /// 留近三成安静日子给玩家专心摆家具（第 17 周前是 50%）。</summary>
    public const float TriggerChance = 0.45f;

    /// <summary>同一条至少隔 4 天（势力事件是 3 天）：十条池子比八条大，间隔可以稍长。</summary>
    public const int CooldownDays = 4;

    private const int LongAgo = -9999;

    private readonly Dictionary<string, int> lastDay = new Dictionary<string, int>();

    public int SeenCount => lastDay.Count;

    public bool IsCooling(string id, int day)
    {
        if (string.IsNullOrEmpty(id))
        {
            return false;
        }

        int last;
        return lastDay.TryGetValue(id, out last) && day - last < CooldownDays;
    }

    public bool HasSeen(string id)
    {
        return !string.IsNullOrEmpty(id) && lastDay.ContainsKey(id);
    }

    public bool MarkSeen(string id, int day)
    {
        if (!InnEventCatalog.Exists(id))
        {
            return false;
        }

        int last;
        if (lastDay.TryGetValue(id, out last) && last > day)
        {
            return false;
        }

        lastDay[id] = day;
        return true;
    }

    public void Reset()
    {
        lastDay.Clear();
    }

    /// <summary>
    /// 抽今天出哪一件。纯函数（随机数由调用方给）：
    /// <paramref name="chanceRoll"/> 决定有没有事，<paramref name="pickRoll"/> 决定是哪一件。
    ///
    /// 难度只改**负面占比**（idear §4.9.6）：龙门档负面 ×1.5、奖励 ×0.7；闲云档反过来。
    /// 抉择类恒定 1。奖励不随难度放大 —— 高难不该更好过。
    /// </summary>
    public InnEvent Pick(float chanceRoll, float pickRoll, int day, InnDifficultyTier tier,
        float triggerChance = TriggerChance)
    {
        float chance = InnDifficultyTable.Chance(triggerChance, tier);
        if (chanceRoll >= chance)
        {
            return null;
        }

        float total = 0f;
        for (int i = 0; i < InnEventCatalog.Count; i++)
        {
            InnEvent candidate = InnEventCatalog.At(i);
            if (candidate == null || IsCooling(candidate.id, day))
            {
                continue;
            }

            total += KindWeight(candidate.kind, tier);
        }

        if (total <= 0f)
        {
            return null;
        }

        float target = Math.Max(0f, Math.Min(total - 0.0001f, pickRoll * total));
        for (int i = 0; i < InnEventCatalog.Count; i++)
        {
            InnEvent candidate = InnEventCatalog.At(i);
            if (candidate == null || IsCooling(candidate.id, day))
            {
                continue;
            }

            float weight = KindWeight(candidate.kind, tier);
            if (target < weight)
            {
                return candidate;
            }

            target -= weight;
        }

        return null;
    }

    private static float KindWeight(InnEventKind kind, InnDifficultyTier tier)
    {
        if (kind == InnEventKind.Choice)
        {
            return 1f;
        }

        float severity = tier.eventSeverityMul > 0f ? tier.eventSeverityMul : 1f;
        if (kind == InnEventKind.Bad)
        {
            return severity;
        }

        // 奖励事件在高压档更少见，在轻松档更常见；不乘 severity 给奖励，
        // 因为那会把「负面惩罚加重」误读成「所有后果都放大」。
        return 1f / severity;
    }

    /// <summary>导出「id:天数」，按 id 排序，存档 diff 稳定。</summary>
    public void Export(List<string> into)
    {
        if (into == null)
        {
            return;
        }

        into.Clear();
        List<string> keys = new List<string>(lastDay.Keys);
        keys.Sort(string.CompareOrdinal);
        for (int i = 0; i < keys.Count; i++)
        {
            into.Add($"{keys[i]}:{lastDay[keys[i]]}");
        }
    }

    /// <summary>读档：只认表里的 id，坏数据直接丢，不让手改存档把天数算乱。</summary>
    public void Import(IEnumerable<string> entries)
    {
        lastDay.Clear();
        if (entries == null)
        {
            return;
        }

        foreach (string entry in entries)
        {
            if (string.IsNullOrEmpty(entry))
            {
                continue;
            }

            int split = entry.LastIndexOf(':');
            string id = split < 0 ? entry : entry.Substring(0, split);
            if (!InnEventCatalog.Exists(id))
            {
                continue;
            }

            int day = LongAgo;
            if (split >= 0)
            {
                int parsed;
                if (int.TryParse(entry.Substring(split + 1), out parsed))
                {
                    day = parsed;
                }
            }

            lastDay[id] = day;
        }
    }
}
