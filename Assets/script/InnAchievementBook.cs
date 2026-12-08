using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// 成就解锁记录（跨局保留，存 PlayerPrefs）。
/// 和 <see cref="RumorBook"/> / <see cref="InnCodexBook"/> 同一口径：成就属于「玩家」，不属于「这一局」。
/// </summary>
public static class InnAchievementBook
{
    private const string PrefsKey = "hotel.achv";

    private static HashSet<string> unlocked;

    private static HashSet<string> Unlocked
    {
        get
        {
            if (unlocked == null)
            {
                unlocked = Load();
            }

            return unlocked;
        }
    }

    public static int UnlockedCount => Unlocked.Count;

    public static bool IsUnlocked(string id)
    {
        return !string.IsNullOrEmpty(id) && Unlocked.Contains(id);
    }

    /// <summary>
    /// 按快照检查一遍：返回**本次新解锁**的成就（调用方负责发奖）。
    /// 已解锁的不再返回，所以重复调用安全。
    /// </summary>
    public static List<InnAchievement> Evaluate(InnProgressSnapshot snapshot)
    {
        List<InnAchievement> fresh = InnAchievementRules.Check(snapshot, Unlocked);
        if (fresh.Count == 0)
        {
            return fresh;
        }

        for (int i = 0; i < fresh.Count; i++)
        {
            Unlocked.Add(fresh[i].id);
        }

        Save();
        return fresh;
    }

    /// <summary>清空成就（调试用）。</summary>
    public static void ResetAll()
    {
        unlocked = new HashSet<string>();
        PlayerPrefs.DeleteKey(PrefsKey);
        PlayerPrefs.Save();
    }

    /// <summary>已获得的称号（按成就表顺序，逗号分隔）；没有则空串。</summary>
    public static string TitleAwards()
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < InnAchievementCatalog.Count; i++)
        {
            InnAchievement achievement = InnAchievementCatalog.At(i);
            if (string.IsNullOrEmpty(achievement.titleAward) || !IsUnlocked(achievement.id))
            {
                continue;
            }

            if (sb.Length > 0) sb.Append('、');
            sb.Append(achievement.titleAward);
        }

        return sb.ToString();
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
            if (id.Length > 0)
            {
                set.Add(id);
            }
        }

        return set;
    }

    private static void Save()
    {
        List<string> ids = new List<string>(Unlocked);
        ids.Sort(StringComparer.Ordinal);
        PlayerPrefs.SetString(PrefsKey, string.Join(",", ids));
        PlayerPrefs.Save();
    }
}
