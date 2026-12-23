using System.Collections.Generic;

/// <summary>
/// 客房挂牌表（第 12 周）：房间 key → 对外出售的标签。
///
/// 为什么是静态而不是 MonoBehaviour：挂牌只是「玩家的一句话」，
/// 没有 Update、没有场景引用，跟 <see cref="InnMenu"/> 一样属于纯数据；
/// 挂在导演身上反而会让存档/读档多一条同步路径。
///
/// key 用床的**占地格坐标**（见 <see cref="InnRoomLayout.RoomKey"/>）：
/// 床一移动 key 就变，旧挂牌自动变成孤儿（下次 Build/Export 时清掉），
/// 这正是设计里要的「移动/拆除关键家具 → 标签失效，提示重新挂牌」。
/// </summary>
public static class InnRoomBook
{
    private static readonly Dictionary<string, RoomTag> entries = new Dictionary<string, RoomTag>();

    /// <summary>只读视图，供 <see cref="InnRoomLayout.Build"/> 查询。</summary>
    public static IReadOnlyDictionary<string, RoomTag> Entries => entries;

    /// <summary>已挂牌的房间数（含已失效但还没清理的记录）。</summary>
    public static int Count => entries.Count;

    public static RoomTag Get(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return RoomTag.None;
        }

        return entries.TryGetValue(key, out RoomTag tag) ? tag : RoomTag.None;
    }

    /// <summary>挂牌；传 <see cref="RoomTag.None"/> 等于摘牌。</summary>
    public static void Set(string key, RoomTag tag)
    {
        if (string.IsNullOrEmpty(key))
        {
            return;
        }

        if (tag == RoomTag.None)
        {
            entries.Remove(key);
            return;
        }

        entries[key] = tag;
    }

    public static void Clear()
    {
        entries.Clear();
    }

    /// <summary>
    /// 清掉已经不存在房间的挂牌（床被搬走/拆掉）。返回清掉的条数，供日志与自检断言。
    /// </summary>
    public static int Prune(IReadOnlyList<RoomInfo> rooms)
    {
        if (entries.Count == 0)
        {
            return 0;
        }

        HashSet<string> alive = new HashSet<string>();
        if (rooms != null)
        {
            for (int i = 0; i < rooms.Count; i++)
            {
                alive.Add(rooms[i].key);
            }
        }

        List<string> dead = null;
        foreach (KeyValuePair<string, RoomTag> pair in entries)
        {
            if (!alive.Contains(pair.Key))
            {
                (dead ??= new List<string>()).Add(pair.Key);
            }
        }

        if (dead == null)
        {
            return 0;
        }

        for (int i = 0; i < dead.Count; i++)
        {
            entries.Remove(dead[i]);
        }

        return dead.Count;
    }

    /// <summary>
    /// 导出存档记录：只导出「当前还存在的房间」，
    /// 顺手把孤儿记录丢掉 —— 存档里不该留着已经拆掉的床。
    /// </summary>
    public static List<RoomRecord> Export(IReadOnlyList<RoomInfo> rooms)
    {
        List<RoomRecord> records = new List<RoomRecord>();
        if (rooms == null)
        {
            return records;
        }

        for (int i = 0; i < rooms.Count; i++)
        {
            RoomInfo room = rooms[i];
            RoomTag tag = Get(room.key);
            if (tag == RoomTag.None)
            {
                continue;
            }

            records.Add(new RoomRecord
            {
                gridX = room.gridX,
                gridZ = room.gridZ,
                zone = room.zone,
                tag = tag
            });
        }

        return records;
    }

    /// <summary>
    /// 读档恢复挂牌。越界/脏数据直接忽略（不抛异常，也不清空已有记录）。
    /// </summary>
    public static void Import(List<RoomRecord> records)
    {
        entries.Clear();
        if (records == null)
        {
            return;
        }

        for (int i = 0; i < records.Count; i++)
        {
            RoomRecord record = records[i];
            if (record == null || record.tag == RoomTag.None)
            {
                continue;
            }

            // 只接受已定义的、单一标签位：组合位（静修|兵器）不是合法挂牌，
            // 手改存档塞进 1<<7 这种不存在的房型也要拦住
            if ((record.tag & ~AllTags) != RoomTag.None || !InnRoomLayout.IsSingle(record.tag))
            {
                continue;
            }

            // 分区越界（手改存档）直接忽略；旧档缺省 0 = 大堂，由读档迁移改成二楼
            if (record.zone < 0 || record.zone >= InnZones.Count)
            {
                continue;
            }

            entries[InnRoomLayout.RoomKey(record.zone, record.gridX, record.gridZ)] = record.tag;
        }
    }

    /// <summary>所有合法标签位的并集，供存档校验。</summary>
    public static RoomTag AllTags => RoomTag.Quiet | RoomTag.Weapon | RoomTag.Elegant;
}
