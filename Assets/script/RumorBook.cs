using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 风闻已读状态（跨局保留）。
/// 存 PlayerPrefs 而不是布局存档：布局是"这一局怎么摆"，风闻是"玩家已经知道什么"，
/// 后者不该被 F8 重开或读档清掉 —— 否则老玩家每局都要重读一遍说明书。
///
/// 纯静态、无场景引用；UI 只调这里，不自己记 state。
/// </summary>
public static class RumorBook
{
    /// <summary>PlayerPrefs 键：逗号分隔的已读 id。改键名等于把所有人的已读记录清空。</summary>
    private const string PrefsKey = "hotel.rumor.read";

    private static HashSet<string> read;

    private static HashSet<string> Read
    {
        get
        {
            if (read == null)
            {
                read = Load();
            }

            return read;
        }
    }

    public static bool IsRead(string id)
    {
        return !string.IsNullOrEmpty(id) && Read.Contains(id);
    }

    public static void MarkRead(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        if (Read.Add(id))
        {
            Save();
        }
    }

    /// <summary>
    /// 把一条风闻重新变成未读（第 20 周：自家菜被抄后的次日预警）。
    /// 只有目录里存在的 id 才能进 —— 否则未读数会凭空多一条，玩家翻不到。
    /// 已被玩家读过也没关系：新事件发生就该重新提醒一次，这是预警而非说明书。
    /// </summary>
    public static bool MarkUnread(string id)
    {
        if (string.IsNullOrEmpty(id) || RumorCatalog.IndexOf(id) < 0)
        {
            return false;
        }

        if (!Read.Remove(id))
        {
            return false;   // 本来就没读过，不需要写盘
        }

        Save();
        return true;
    }

    public static void MarkAllRead()
    {
        bool changed = false;
        IReadOnlyList<RumorEntry> all = RumorCatalog.All;
        for (int i = 0; i < all.Count; i++)
        {
            if (Read.Add(all[i].id))
            {
                changed = true;
            }
        }

        if (changed)
        {
            Save();
        }
    }

    /// <summary>未读条数（小乞丐头顶的角标与 HUD 提示用）。</summary>
    public static int UnreadCount => CountUnread(Read);

    /// <summary>
    /// 已读条数。委托「读过 6 条风闻」与成就「读完全部风闻」都读它 ——
    /// 只数条数、不暴露 id 集合，免得调用方自己判「算不算读过」。
    /// </summary>
    public static int ReadCount => Read.Count;

    /// <summary>
    /// 未读条数的纯函数版本：传入「已读 id 集合」，不碰 PlayerPrefs。
    /// 抽出来是为了自检能脱离存档验算法（自检不该改玩家的已读记录）。
    /// </summary>
    public static int CountUnread(ICollection<string> readIds)
    {
        IReadOnlyList<RumorEntry> all = RumorCatalog.All;
        if (readIds == null || readIds.Count == 0)
        {
            return all.Count;
        }

        int count = 0;
        for (int i = 0; i < all.Count; i++)
        {
            if (!readIds.Contains(all[i].id))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>第一条未读的下标；全读过了返回 -1。</summary>
    public static int FirstUnreadIndex()
    {
        IReadOnlyList<RumorEntry> all = RumorCatalog.All;
        for (int i = 0; i < all.Count; i++)
        {
            if (!Read.Contains(all[i].id))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>全部标为未读。只给调试/自检用，不挂在正常流程上。</summary>
    public static void ResetRead()
    {
        read = new HashSet<string>();
        PlayerPrefs.DeleteKey(PrefsKey);
        PlayerPrefs.Save();
    }

    private static HashSet<string> Load()
    {
        HashSet<string> set = new HashSet<string>();
        string raw = PlayerPrefs.GetString(PrefsKey, string.Empty);
        if (string.IsNullOrEmpty(raw))
        {
            return set;
        }

        string[] parts = raw.Split(',');
        for (int i = 0; i < parts.Length; i++)
        {
            string id = parts[i].Trim();
            // 只收目录里还存在的 id：文案改过 id 后残留的旧记录直接忽略，不占未读数
            if (!string.IsNullOrEmpty(id) && RumorCatalog.IndexOf(id) >= 0)
            {
                set.Add(id);
            }
        }

        return set;
    }

    private static void Save()
    {
        PlayerPrefs.SetString(PrefsKey, string.Join(",", Read));
        PlayerPrefs.Save();
    }
}
