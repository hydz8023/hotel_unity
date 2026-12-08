using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 图鉴已解锁记录：**遇过哪些客人、摆过哪些家具**（跨局保留）。
///
/// 存 PlayerPrefs 而不是布局存档，理由和 <see cref="RumorBook"/> 完全一样：
/// 图鉴是「玩家知道什么」，不是「这一局怎么摆」。F8 重开一局不该把图鉴清空，
/// 否则玩家每局都要重新遇一遍八类客人才能看全条目。
///
/// 纯静态、无场景引用。判定「有没有解锁」只在这里一处，面板与成就都读它。
/// </summary>
public static class InnCodexBook
{
    /// <summary>PlayerPrefs 键：逗号分隔的客人 guestTypeId。改键名等于把所有人的图鉴清空。</summary>
    private const string GuestKey = "hotel.codex.guests";

    /// <summary>PlayerPrefs 键：逗号分隔的家具 furnitureId。</summary>
    private const string FurnitureKey = "hotel.codex.furniture";

    private static HashSet<string> guests;
    private static HashSet<string> furniture;

    private static HashSet<string> Guests
    {
        get
        {
            if (guests == null)
            {
                guests = Load(GuestKey);
            }

            return guests;
        }
    }

    private static HashSet<string> Furniture
    {
        get
        {
            if (furniture == null)
            {
                furniture = Load(FurnitureKey);
            }

            return furniture;
        }
    }

    /// <summary>已解锁的客人数。</summary>
    public static int MetGuestCount => Guests.Count;

    /// <summary>已解锁的家具数。</summary>
    public static int OwnedFurnitureCount => Furniture.Count;

    public static bool GuestMet(string guestTypeId)
    {
        return !string.IsNullOrEmpty(guestTypeId) && Guests.Contains(guestTypeId);
    }

    public static bool FurnitureOwned(string furnitureId)
    {
        return !string.IsNullOrEmpty(furnitureId) && Furniture.Contains(furnitureId);
    }

    /// <summary>记一位客人「遇过」。已经记过就什么都不做（不写盘）。</summary>
    public static void MarkGuestMet(string guestTypeId)
    {
        if (string.IsNullOrEmpty(guestTypeId) || !Guests.Add(guestTypeId))
        {
            return;
        }

        Save(GuestKey, Guests);
    }

    /// <summary>记一件家具「摆过」。</summary>
    public static void MarkFurnitureOwned(string furnitureId)
    {
        if (string.IsNullOrEmpty(furnitureId) || !Furniture.Add(furnitureId))
        {
            return;
        }

        Save(FurnitureKey, Furniture);
    }

    /// <summary>清空图鉴（调试用，正式流程不调）。</summary>
    public static void ResetAll()
    {
        guests = new HashSet<string>();
        furniture = new HashSet<string>();
        PlayerPrefs.DeleteKey(GuestKey);
        PlayerPrefs.DeleteKey(FurnitureKey);
        PlayerPrefs.Save();
    }

    private static HashSet<string> Load(string key)
    {
        HashSet<string> set = new HashSet<string>();
        string raw = PlayerPrefs.GetString(key, string.Empty);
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

    private static void Save(string key, HashSet<string> set)
    {
        List<string> ids = new List<string>(set);
        ids.Sort(System.StringComparer.Ordinal);   // 排序只为存档可读、diff 稳定，不影响判定
        PlayerPrefs.SetString(key, string.Join(",", ids));
        PlayerPrefs.Save();
    }
}
