using System;
using System.Collections.Generic;

/// <summary>
/// 势力事件的**触发与冷却记录**（v0.5 第 14 周）。纯 C#，不依赖 UnityEngine。
///
/// 为什么单独一个类：<see cref="FactionEventCatalog"/> 是「有什么事件」，
/// 这里是「这一局已经演过哪些、上次是哪天」—— 后者要存档、要能重置，不该混进静态数据里。
///
/// 三条硬规则（推翻会破坏玩法）：
/// 1. **同一个事件至少隔 <see cref="CooldownDays"/> 天**：完全不设限会让同一件事连着三天上门，
///    玩家只会当成噪音点掉，数值上的「选择」就退化成「随便点」。
///    早先是「一局一次」，但那样四股势力加起来最多被压 −30 上下，
///    「冷淡 / 敌对」两档永远走不到（仿真实测单局最低 −4），负向文案等于没上线。
/// 2. **冷却窗口必须短于「一局能演几次」**：8 条池 × 35%/天，15 天局只演 5 次左右 ——
///    冷却设成 7 天就等于没重复，设成 1 天又太密。3 天是「同一件事一个月最多听 3 遍」。
/// 3. **触发率是天数上的节奏**：池子从 4 条扩到 8 条后提到 50%/天 ≈ 每 2 天一次；
///    内容翻倍了，节奏不跟上，玩家在一局里连一半事件都见不到。
/// </summary>
public class FactionEventBook
{
    /// <summary>每天开门时触发事件的概率。</summary>
    public const float TriggerChance = 0.5f;

    /// <summary>同一事件两次之间至少隔几天（第 1 天演过，第 4 天才能再来）。</summary>
    public const int CooldownDays = 3;

    /// <summary>旧存档只有 id、没有日期时的占位值：当成「很久以前」，立即可再演。</summary>
    private const int LongAgo = -9999;

    /// <summary>事件 id → 最近一次演出的天数。</summary>
    private readonly Dictionary<string, int> lastDay = new Dictionary<string, int>();

    /// <summary>这一局见识过几件**不同**的事件（重复演不重复计数）。</summary>
    public int SeenCount => lastDay.Count;

    /// <summary>今天能演几条（不在冷却里的）。</summary>
    public int AvailableCount(int day)
    {
        int count = 0;

        for (int i = 0; i < FactionEventCatalog.Count; i++)
        {
            FactionEvent candidate = FactionEventCatalog.At(i);
            if (candidate != null && !IsCooling(candidate.id, day))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>演过没有（不论哪天）。</summary>
    public bool HasSeen(string id)
    {
        return !string.IsNullOrEmpty(id) && lastDay.ContainsKey(id);
    }

    /// <summary>这条今天还在冷却里吗。从没演过 → false。</summary>
    public bool IsCooling(string id, int day)
    {
        if (string.IsNullOrEmpty(id))
        {
            return false;
        }

        int last;
        if (!lastDay.TryGetValue(id, out last))
        {
            return false;
        }

        return day - last < CooldownDays;
    }

    /// <summary>
    /// 记一次「今天演了这条」。只接受事件表里存在的 id —— 脏 id 写进存档后
    /// 会让可用数永远对不上，所以入口就挡掉。
    /// <paramref name="day"/> 早于上次记录时**不倒退**（读档后手改天数也不该把冷却拉长）。
    /// </summary>
    public bool MarkSeen(string id, int day)
    {
        if (!FactionEventCatalog.Exists(id))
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

    /// <summary>F8 重开一局：冷却记录清空，八条事件重新排得上。</summary>
    public void Reset()
    {
        lastDay.Clear();
    }

    /// <summary>
    /// 抽今天要不要出事、出哪一件。**纯函数**（随机数由调用方给）：
    /// <paramref name="chanceRoll"/> 决定「今天有没有事」，<paramref name="pickRoll"/> 决定「是哪一件」。
    /// 返回 null 表示今天没事（或八条都在冷却里）。
    ///
    /// <paramref name="triggerChance"/> 默认就是 <see cref="TriggerChance"/>；
    /// 说书人开讲时由调用方传一个更高的值（见 <see cref="InnStoryteller.RumorChance"/>）。
    /// 阈值走参数而不是改常量：常量一改，自检里「0.49 出 / 0.5 不出」那两条边界就跟着漂。
    /// </summary>
    public FactionEvent Pick(float chanceRoll, float pickRoll, int day,
        float triggerChance = TriggerChance)
    {
        int available = AvailableCount(day);
        if (chanceRoll >= triggerChance || available == 0)
        {
            return null;
        }

        // 在「今天能演的」里等概率取一条，不预先建表（每天最多调一次，不值得分配）
        int target = (int)(pickRoll * available);
        if (target < 0)
        {
            target = 0;
        }

        if (target >= available)
        {
            target = available - 1;   // pickRoll == 1 的边界
        }

        for (int i = 0; i < FactionEventCatalog.Count; i++)
        {
            FactionEvent candidate = FactionEventCatalog.At(i);
            if (candidate == null || IsCooling(candidate.id, day))
            {
                continue;
            }

            if (target == 0)
            {
                return candidate;
            }

            target--;
        }

        return null;
    }

    /// <summary>
    /// 导出成「id:天数」（按 id 排序，存档 diff 才稳定）。
    /// 天数要一起存：只记「演过」不记「哪天」，读档后冷却窗口就无从算起。
    /// </summary>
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

    /// <summary>
    /// 读档：不认识/重复的 id 直接忽略（手改存档不该把状态搞乱）。
    /// **兼容 version 5 的旧档** —— 那时只存 id、没有冒号，一律当成「很久以前演过」，
    /// 读出来立刻可以再演，不会因为升级存档而白白多冷却三天。
    /// </summary>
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
            if (!FactionEventCatalog.Exists(id))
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
