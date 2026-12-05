using System;
using System.Collections.Generic;

/// <summary>
/// 客房账本：本日每间房的占用情况。
///
/// 第 12 周从「铺位计数」升级为「按房间记账」—— 分房要按标签挑房间，
/// 光知道"还剩 2 个铺位"不够，必须知道**哪一间**空着。
/// 规则不变：一间房每天只接一位客人（入住即占用，次日清零）。
///
/// 用**房间 key**（床的格坐标，见 <see cref="InnRoomLayout.RoomKey"/>）而不是下标：
/// 房间列表按格坐标排序，玩家在低 z 处插一张新床就会让所有下标后移 ——
/// 用下标记账会把"已入住"标到隔壁房上。key 稳定，插床/移床都不会错位。
///
/// 纯 C#（不依赖 UnityEngine），可脱离场景验证（见 Assets/Editor/InnRoomSelfTest.cs）。
/// </summary>
public sealed class InnRoomLedger
{
    private readonly HashSet<string> occupied = new HashSet<string>();
    private int capacity;

    /// <summary>房间总数。</summary>
    public int Capacity => capacity;

    /// <summary>已占用房间数（按容量截断，避免显示 4/3）。</summary>
    public int Used
    {
        get
        {
            int used = occupied.Count;
            return used > capacity ? capacity : used;
        }
    }

    public int Free => capacity - Used;

    public bool IsFull => Used >= capacity;

    /// <summary>设置房间数。不清占用：key 稳定，房还在的占用本来就该保留。</summary>
    public void Configure(int roomCount)
    {
        capacity = roomCount < 0 ? 0 : roomCount;
    }

    /// <summary>
    /// 按当前房间列表设置容量，并清掉**已经不存在**的房间占用
    /// （撤床、移动床都会让旧 key 失效；不清的话会把名额白白占着）。
    /// 返回清掉的条数。
    /// </summary>
    public int Configure(IReadOnlyList<RoomInfo> rooms)
    {
        capacity = rooms != null ? rooms.Count : 0;
        if (occupied.Count == 0)
        {
            return 0;
        }

        HashSet<string> alive = new HashSet<string>();
        for (int i = 0; i < rooms.Count; i++)
        {
            alive.Add(rooms[i].key);
        }

        List<string> dead = null;
        foreach (string key in occupied)
        {
            if (!alive.Contains(key))
            {
                (dead ??= new List<string>()).Add(key);
            }
        }

        if (dead == null)
        {
            return 0;
        }

        for (int i = 0; i < dead.Count; i++)
        {
            occupied.Remove(dead[i]);
        }

        return dead.Count;
    }

    public bool IsOccupied(string key)
    {
        return !string.IsNullOrEmpty(key) && occupied.Contains(key);
    }

    /// <summary>占用指定房间。已占用、没房间、或已达容量都返回 false。</summary>
    public bool TryOccupy(string key)
    {
        if (string.IsNullOrEmpty(key) || capacity <= 0 || occupied.Contains(key) || Used >= capacity)
        {
            return false;
        }

        occupied.Add(key);
        return true;
    }

    /// <summary>退房（当前日循环不使用，留给「客人提前离店」类玩法）。</summary>
    public void Release(string key)
    {
        if (!string.IsNullOrEmpty(key))
        {
            occupied.Remove(key);
        }
    }

    /// <summary>新的一天：房间全部空出来。</summary>
    public void ResetUsage()
    {
        occupied.Clear();
    }

    /// <summary>第一间空房的下标；全满返回 -1。</summary>
    public int FirstFree(IReadOnlyList<RoomInfo> rooms)
    {
        if (rooms == null)
        {
            return -1;
        }

        for (int i = 0; i < rooms.Count; i++)
        {
            if (!IsOccupied(rooms[i].key))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>调试/自检用的可读摘要，如 "2/5"。</summary>
    public override string ToString()
    {
        return $"{Used}/{Capacity}";
    }
}
