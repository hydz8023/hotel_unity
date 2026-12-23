using System;
using System.Collections.Generic;

/// <summary>
/// 一间客房：由一张床 + 周围半径内的家具组成。
///
/// 「房间」在这个 demo 里没有墙，是**按距离聚类**出来的：
/// 每件非床家具归给最近的那张床，距离超过 <see cref="InnRoomLayout.Radius"/> 格就不属于任何房间（大堂）。
/// 这样同一套网格既能摆大堂，也能隔出客房，玩家不用学"画房间"这种额外操作。
/// </summary>
public readonly struct RoomInfo
{
    /// <summary>床在布置快照里的下标（不是房间号）。</summary>
    public int bedIndex { get; }

    /// <summary>稳定标识 "x_z"（床的占地格），挂牌记录用它对齐。</summary>
    public string key { get; }

    public int gridX { get; }
    public int gridZ { get; }
    public RoomType type { get; }

    /// <summary>家具组合检测出的候选标签（可能多个）。</summary>
    public RoomTag detected { get; }

    /// <summary>玩家挂牌的标签（None = 没挂）。</summary>
    public RoomTag hanged { get; }

    /// <summary>对外出售的标签：挂牌且检测支持 → 挂牌；没挂牌且只检测出一个 → 那一个。</summary>
    public RoomTag effective { get; }

    /// <summary>挂牌了但家具已经不满足（家具被搬走/加了桌椅）—— 面板要提示重新挂牌。</summary>
    public bool hangInvalid { get; }

    /// <summary>床到入口的曼哈顿距离（格），静修靠它判「远离大堂」。</summary>
    public int bedDistanceToEntry { get; }

    /// <summary>归到这间房的非床家具件数。</summary>
    public int furnitureCount { get; }

    /// <summary>房间所在分区（<see cref="InnZoneId"/>；旧构造缺省 0 = 大堂）。Phase 4 起房间只认二楼。</summary>
    public int zone { get; }

    public RoomInfo(
        int bedIndex,
        string key,
        int gridX,
        int gridZ,
        RoomType type,
        RoomTag detected,
        RoomTag hanged,
        RoomTag effective,
        bool hangInvalid,
        int bedDistanceToEntry,
        int furnitureCount,
        int zone = 0)
    {
        this.bedIndex = bedIndex;
        this.key = key;
        this.gridX = gridX;
        this.gridZ = gridZ;
        this.type = type;
        this.detected = detected;
        this.hanged = hanged;
        this.effective = effective;
        this.hangInvalid = hangInvalid;
        this.bedDistanceToEntry = bedDistanceToEntry;
        this.furnitureCount = furnitureCount;
        this.zone = zone;
    }
}

/// <summary>分房结论。<see cref="roomIndex"/> 是 <see cref="InnRoomLayout.Build"/> 结果里的下标。</summary>
public readonly struct RoomDecision
{
    public bool canServe { get; }
    public int roomIndex { get; }
    public RoomTag servedTag { get; }
    public bool matched { get; }
    public string reason { get; }

    public RoomDecision(bool canServe, int roomIndex, RoomTag servedTag, bool matched, string reason)
    {
        this.canServe = canServe;
        this.roomIndex = roomIndex;
        this.servedTag = servedTag;
        this.matched = matched;
        this.reason = reason;
    }
}

/// <summary>
/// 客房布局与分房（第 12 周）。纯静态、无 Unity 依赖，可脱离场景验证
/// （见 Assets/Editor/InnRoomSelfTest.cs）。
///
/// 三件事：
/// 1. <see cref="Build"/>：把「一堆家具」聚成「几间房」，并检测每间房能挂什么标签；
/// 2. <see cref="Plan"/>：按客人的愿望挑房间（有掌柜才精挑，没掌柜先到先得）；
/// 3. <see cref="Describe"/>：给面板/日结用的一句话。
/// </summary>
public static class InnRoomLayout
{
    /// <summary>家具离床多少格以内算这间房的（切比雪夫空档格数）。</summary>
    public const int Radius = 2;

    /// <summary>没有床。</summary>
    public const string NoBedReason = "没有床";

    /// <summary>房间全被占了。</summary>
    public const string FullReason = "床位已满";

    /// <summary>
    /// 把布置聚成房间。
    /// </summary>
    /// <param name="placed">布置快照（需要带占地格；不带的只能当"没有家具"处理）。</param>
    /// <param name="quietDistance">静修要求的「床离入口 ≥ N 格」。</param>
    /// <param name="hangs">挂牌表：key → 标签。可为 null。</param>
    public static List<RoomInfo> Build(
        IReadOnlyList<PlacedFurnitureInfo> placed,
        int quietDistance,
        IReadOnlyDictionary<string, RoomTag> hangs)
    {
        return Build(placed, quietDistance, hangs, -1);
    }

    /// <summary>
    /// 把布置聚成房间（Phase 4：按分区过滤）。
    /// <paramref name="requiredBedZone"/> ≥ 0 时只认该区的床当房间来源（运行时传二楼：只认二楼床）；
    /// 传 -1 保持旧口径（所有床都算，自检与迁移用）。
    /// 归房家具必须和床同区：大堂的地毯不能算到正上方的二楼床头上。
    /// </summary>
    public static List<RoomInfo> Build(
        IReadOnlyList<PlacedFurnitureInfo> placed,
        int quietDistance,
        IReadOnlyDictionary<string, RoomTag> hangs,
        int requiredBedZone)
    {
        List<RoomInfo> rooms = new List<RoomInfo>();
        if (placed == null || placed.Count == 0)
        {
            return rooms;
        }

        // 1) 找出所有床，按格子坐标排序 —— 房间号必须稳定，否则挂牌记录会跟错房
        List<int> bedIndices = new List<int>();
        for (int i = 0; i < placed.Count; i++)
        {
            if (!placed[i].HasTag(FurnitureTag.Lodging))
            {
                continue;
            }

            if (requiredBedZone >= 0 && placed[i].zone != requiredBedZone)
            {
                continue;   // 分错区的床不算房间（只能摆在二楼，漏网的按摆设处理）
            }

            bedIndices.Add(i);
        }

        bedIndices.Sort((a, b) =>
        {
            PlacedFurnitureInfo pa = placed[a];
            PlacedFurnitureInfo pb = placed[b];
            int byZ = pa.gridZ.CompareTo(pb.gridZ);
            return byZ != 0 ? byZ : pa.gridX.CompareTo(pb.gridX);
        });

        if (bedIndices.Count == 0)
        {
            return rooms;
        }

        // 2) 每件非床家具归给最近的床（超出半径就丢掉：那是大堂的家具）
        List<List<int>> belongings = new List<List<int>>(bedIndices.Count);
        for (int i = 0; i < bedIndices.Count; i++)
        {
            belongings.Add(new List<int>());
        }

        for (int i = 0; i < placed.Count; i++)
        {
            PlacedFurnitureInfo item = placed[i];
            if (item.HasTag(FurnitureTag.Lodging) || !item.hasCells)
            {
                continue;
            }

            int bestRoom = -1;
            int bestGap = int.MaxValue;
            for (int r = 0; r < bedIndices.Count; r++)
            {
                // 只有和床同区的家具才算「这间房的」：上下两层的同格坐标隔着 3.2 米
                if (item.zone != placed[bedIndices[r]].zone)
                {
                    continue;
                }

                int gap = item.CellGapTo(placed[bedIndices[r]]);
                if (gap < bestGap)
                {
                    bestGap = gap;
                    bestRoom = r;
                }
            }

            if (bestRoom >= 0 && bestGap <= Radius)
            {
                belongings[bestRoom].Add(i);
            }
        }

        // 3) 逐间检测标签
        for (int r = 0; r < bedIndices.Count; r++)
        {
            int bedIndex = bedIndices[r];
            PlacedFurnitureInfo bed = placed[bedIndex];
            List<int> items = belongings[r];

            bool hasScreen = false;
            bool hasWeaponRack = false;
            bool hasRug = false;
            bool hasDecor = false;
            bool hasDining = false;

            for (int k = 0; k < items.Count; k++)
            {
                PlacedFurnitureInfo item = placed[items[k]];
                hasScreen |= item.HasTag(FurnitureTag.Quiet);
                hasWeaponRack |= item.HasTag(FurnitureTag.Weapon);
                hasRug |= item.HasTag(FurnitureTag.Rug);
                hasDecor |= item.HasTag(FurnitureTag.Decor);
                hasDining |= item.HasTag(FurnitureTag.Dining);
            }

            bool deluxeBed = bed.HasTag(FurnitureTag.Deluxe);

            RoomTag detected = RoomTag.None;
            if (hasScreen && !hasDining && bed.distanceToEntry >= quietDistance)
            {
                detected |= RoomTag.Quiet;
            }

            if (hasWeaponRack && hasRug)
            {
                detected |= RoomTag.Weapon;
            }

            if (hasDecor && deluxeBed)
            {
                detected |= RoomTag.Elegant;
            }

            string key = RoomKey(bed.zone, bed.gridX, bed.gridZ);
            RoomTag hanged = RoomTag.None;
            if (hangs != null && hangs.TryGetValue(key, out RoomTag stored) && IsSingle(stored))
            {
                // 一间房只能卖一个标签：存档里若出现组合位（手改/旧版本），按没挂牌处理
                hanged = stored;
            }

            bool hangInvalid = hanged != RoomTag.None && (detected & hanged) == 0;
            RoomTag effective;
            if (hanged != RoomTag.None)
            {
                effective = hangInvalid ? RoomTag.None : hanged;
            }
            else
            {
                // 只有一个候选就自动挂牌：不然玩家每次开局都得先点一遍面板，
                // 而多候选时**必须**让玩家选（一间房不能同时卖静修和兵器）
                effective = IsSingle(detected) ? detected : RoomTag.None;
            }

            rooms.Add(new RoomInfo(
                bedIndex,
                key,
                bed.gridX,
                bed.gridZ,
                deluxeBed ? RoomType.Standard : RoomType.Common,
                detected,
                hanged,
                effective,
                hangInvalid,
                bed.distanceToEntry,
                items.Count,
                bed.zone));
        }

        return rooms;
    }

    /// <summary>床的稳定标识（大堂旧口径，等价于 <c>RoomKey(0, gridX, gridZ)</c>）。</summary>
    public static string RoomKey(int gridX, int gridZ)
    {
        return RoomKey((int)InnZoneId.Hall, gridX, gridZ);
    }

    /// <summary>
    /// 床的稳定标识。用格坐标而不是世界坐标：浮点数不该参与存档对齐。
    /// Phase 4 起带分区：大堂沿用 "x_z"（兼容旧档记录），二/后院写成 "zone_x_z"，
    /// 免得上下两层的床同格坐标撞成同一间房。
    /// </summary>
    public static string RoomKey(int zone, int gridX, int gridZ)
    {
        return zone == (int)InnZoneId.Hall
            ? $"{gridX}_{gridZ}"
            : $"{zone}_{gridX}_{gridZ}";
    }

    /// <summary>检测结果是否只有一个标签（位运算判断 2 的幂）。</summary>
    public static bool IsSingle(RoomTag mask)
    {
        return mask != RoomTag.None && (mask & (mask - 1)) == 0;
    }

    /// <summary>
    /// 分房。
    ///
    /// 规则（也是本作对「掌柜」这个岗位的定义）：
    /// - 客人不挑（<see cref="RoomTag.None"/>）：优先给没挂牌的房，把挂牌房留给识货的客人；
    /// - 客人有愿望、有对应房：给匹配房（有掌柜才算「匹配成功」，才收标签溢价）；
    /// - 客人有愿望、没有对应房：
    ///   * **有掌柜** → 不将就，客人走（"没有静修房"）—— 摆错家具的明确惩罚；
    ///   * **没掌柜** → 先到先得，随便给一间，客人住下但不满意（满意度 −，无溢价）。
    /// </summary>
    public static RoomDecision Plan(
        IReadOnlyList<RoomInfo> rooms,
        InnRoomLedger ledger,
        RoomTag wish,
        bool steward)
    {
        if (rooms == null || rooms.Count == 0)
        {
            return new RoomDecision(false, -1, RoomTag.None, false, NoBedReason);
        }

        if (ledger == null || ledger.Free <= 0)
        {
            return new RoomDecision(false, -1, RoomTag.None, false, FullReason);
        }

        if (wish == RoomTag.None)
        {
            int plain = FirstFree(rooms, ledger, RoomTag.None, matchTag: true);
            int any = plain >= 0 ? plain : FirstFree(rooms, ledger, RoomTag.None, matchTag: false);
            if (any < 0)
            {
                return new RoomDecision(false, -1, RoomTag.None, false, FullReason);
            }

            return new RoomDecision(true, any, rooms[any].effective, plain >= 0, null);
        }

        int matched = FirstFree(rooms, ledger, wish, matchTag: true);
        if (matched >= 0)
        {
            return new RoomDecision(true, matched, wish, true, null);
        }

        if (steward)
        {
            return new RoomDecision(false, -1, RoomTag.None, false, $"没有{RoomTagInfo.DisplayName(wish)}房");
        }

        int fallback = FirstFree(rooms, ledger, wish, matchTag: false);
        if (fallback < 0)
        {
            return new RoomDecision(false, -1, RoomTag.None, false, FullReason);
        }

        return new RoomDecision(true, fallback, rooms[fallback].effective, false, null);
    }

    /// <summary>
    /// 找第一间空房。<paramref name="matchTag"/> = true 时要求 effective 恰好等于 <paramref name="tag"/>；
    /// false 时只要空着就行。
    /// </summary>
    private static int FirstFree(IReadOnlyList<RoomInfo> rooms, InnRoomLedger ledger, RoomTag tag, bool matchTag)
    {
        for (int i = 0; i < rooms.Count; i++)
        {
            if (ledger.IsOccupied(rooms[i].key))
            {
                continue;
            }

            if (!matchTag || rooms[i].effective == tag)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>挂了牌的房（effective 非 None）数量。</summary>
    public static int CountTagged(IReadOnlyList<RoomInfo> rooms)
    {
        if (rooms == null)
        {
            return 0;
        }

        int count = 0;
        for (int i = 0; i < rooms.Count; i++)
        {
            if (rooms[i].effective != RoomTag.None)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>按标签数房：「静修 1 · 兵器 0 · 雅室 0」。</summary>
    public static string DescribeTags(IReadOnlyList<RoomInfo> rooms)
    {
        int quiet = 0, weapon = 0, elegant = 0;
        if (rooms != null)
        {
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomTag tag = rooms[i].effective;
                if ((tag & RoomTag.Quiet) != 0) quiet++;
                if ((tag & RoomTag.Weapon) != 0) weapon++;
                if ((tag & RoomTag.Elegant) != 0) elegant++;
            }
        }

        return $"静修 {quiet} · 兵器 {weapon} · 雅室 {elegant}";
    }

    /// <summary>面板里一行房的描述。</summary>
    public static string Describe(RoomInfo room)
    {
        string tag = room.effective != RoomTag.None
            ? RoomTagInfo.DisplayName(room.effective)
            : room.hangInvalid
                ? "挂牌失效"
                : "通衢";

        string detected = room.detected != RoomTag.None
            ? $"可挂 {RoomTagInfo.Describe(room.detected)}"
            : "无可挂标签";

        return $"{RoomTagInfo.DisplayName(room.type)}｜{detected}｜在售 {tag}｜家具 {room.furnitureCount} 件";
    }
}
