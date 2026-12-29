using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 二楼住宿自检（Phase 4）。菜单：Tools/客栈/自检 二楼住宿。
/// 只查脱离场景也能钉死的口径：
/// 1) 房间只认二楼床、同区家具才归房（大堂地毯不算二楼床头上）；
/// 2) 房间 key 带分区（大堂沿用旧格式，二楼 "1_x_z"），挂牌导出/导入带 zone 往返；
/// 3) 楼梯格固定 (7, 1)（V2 起两区同格、同一世界 XZ (3,-3)），扩建不跟着跑；
/// 4) 二楼 NavMesh 烘焙资产存在且顶面在二楼地面高度（客人上楼寻路的前提）。
/// 真正的上下楼动画（走楼梯 → 传送 → 床上躺下 → 下楼离店）靠编辑器实跑验证。
/// </summary>
public static class InnSecondFloorSelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 二楼住宿")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckRoomZoneFilter();
        CheckRoomKeyAndHangPersistence();
        CheckStairs();
        CheckSecondFloorNavMesh();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== 二楼住宿自检 ===");
        sb.AppendLine($"通过 {passed} 项，失败 {failures.Count} 项");
        for (int i = 0; i < failures.Count; i++)
        {
            sb.AppendLine("  ✗ " + failures[i]);
        }

        if (failures.Count == 0)
        {
            Debug.Log(sb.ToString());
        }
        else
        {
            Debug.LogError(sb.ToString());
        }
    }

    // ── 1. 分区过滤 ───────────────────────────────────

    private static void CheckRoomZoneFilter()
    {
        int second = (int)InnZoneId.SecondFloor;
        int hall = (int)InnZoneId.Hall;
        int courtyard = (int)InnZoneId.Courtyard;

        PlacedFurnitureInfo hallBed = F(hall, 1, 1, 1, 2, 4, FurnitureTag.Lodging);
        PlacedFurnitureInfo secondBed = F(second, 1, 1, 1, 2, 4, FurnitureTag.Lodging);

        Check("只认二楼床：二楼床成 1 间房",
            InnRoomLayout.Build(L(secondBed), 4, null, second).Count, 1);
        Check("只认二楼床：大堂里的床不算房",
            InnRoomLayout.Build(L(hallBed), 4, null, second).Count, 0);
        Check("只认二楼床：后院过滤同样不认二楼床",
            InnRoomLayout.Build(L(secondBed), 4, null, courtyard).Count, 0);
        Check("旧口径（-1）两区床都算，兼容老自检",
            InnRoomLayout.Build(L(hallBed, secondBed), 4, null, -1).Count, 2);

        List<RoomInfo> secondRooms = InnRoomLayout.Build(L(secondBed), 4, null, second);
        if (secondRooms.Count == 1)
        {
            Check("二楼房间 zone = 1", secondRooms[0].zone, second);
            Check("二楼房间 key 带分区", secondRooms[0].key, "1_1_1");
            Check("二楼房间仍按床头格坐标读", secondRooms[0].gridX == 1 && secondRooms[0].gridZ == 1);
        }

        // 同格坐标、不同分区：大堂地毯不能算进正上方的二楼床头
        PlacedFurnitureInfo bed2 = F(second, 2, 2, 1, 2, 4, FurnitureTag.Lodging);
        PlacedFurnitureInfo hallRug = F(hall, 2, 3, 2, 1, 4, FurnitureTag.Rug);
        PlacedFurnitureInfo secondRug = F(second, 2, 3, 2, 1, 4, FurnitureTag.Rug);

        List<RoomInfo> crossZone = InnRoomLayout.Build(L(bed2, hallRug), 4, null, second);
        if (crossZone.Count == 1)
        {
            Check("大堂家具不算二楼房间的家具", crossZone[0].furnitureCount, 0);
        }

        List<RoomInfo> sameZone = InnRoomLayout.Build(L(bed2, secondRug), 4, null, second);
        if (sameZone.Count == 1)
        {
            Check("同区家具才算房间家具", sameZone[0].furnitureCount, 1);
            Check("只有地毯（没有兵器架）不算兵器房", (sameZone[0].detected & RoomTag.Weapon) == 0, true);
        }

        PlacedFurnitureInfo rack2F = F(second, 1, 1, 1, 1, 4, FurnitureTag.Weapon);
        PlacedFurnitureInfo rackHall = F(hall, 1, 1, 1, 1, 4, FurnitureTag.Weapon);
        List<RoomInfo> weapon2F = InnRoomLayout.Build(L(bed2, secondRug, rack2F), 4, null, second);
        Check("二楼床 + 二楼兵器架 + 二楼地毯 → 检出兵器",
            weapon2F.Count == 1 && (weapon2F[0].detected & RoomTag.Weapon) != 0, true);
        List<RoomInfo> weaponCross = InnRoomLayout.Build(L(bed2, secondRug, rackHall), 4, null, second);
        Check("大堂兵器架不能给二楼床凑兵器",
            weaponCross.Count == 1 && (weaponCross[0].detected & RoomTag.Weapon) == 0, true);

        // 静修靠屏风 + 远离入口：屏风摆错层不算
        PlacedFurnitureInfo bedQuiet = F(second, 2, 2, 1, 2, 4, FurnitureTag.Lodging);
        PlacedFurnitureInfo screen2F = F(second, 2, 3, 2, 1, 4, FurnitureTag.Quiet);
        PlacedFurnitureInfo screenHall = F(hall, 2, 3, 2, 1, 4, FurnitureTag.Quiet);

        List<RoomInfo> quiet2F = InnRoomLayout.Build(L(bedQuiet, screen2F), 4, null, second);
        Check("二楼床 + 二楼屏风 → 检出静修",
            quiet2F.Count == 1 && (quiet2F[0].detected & RoomTag.Quiet) != 0, true);

        List<RoomInfo> quietCross = InnRoomLayout.Build(L(bedQuiet, screenHall), 4, null, second);
        Check("大堂屏风不能给二楼床凑静修",
            quietCross.Count == 1 && (quietCross[0].detected & RoomTag.Quiet) == 0, true);
    }

    // ── 2. 挂牌 key 与分区往返 ─────────────────────────

    private static void CheckRoomKeyAndHangPersistence()
    {
        int second = (int)InnZoneId.SecondFloor;
        int hall = (int)InnZoneId.Hall;

        Check("大堂 RoomKey 沿用旧格式 x_z", InnRoomLayout.RoomKey(3, 7), "3_7");
        Check("带 zone 的大堂 key 也是 x_z", InnRoomLayout.RoomKey(hall, 3, 7), "3_7");
        Check("二楼 key 带分区前缀 1_x_z", InnRoomLayout.RoomKey(second, 3, 7), "1_3_7");
        Check("旧 2 参 RoomKey 等价于大堂", InnRoomLayout.RoomKey(3, 7), InnRoomLayout.RoomKey(hall, 3, 7));

        InnRoomBook.Clear();
        PlacedFurnitureInfo bed = F(second, 2, 2, 1, 2, 4, FurnitureTag.Lodging);
        PlacedFurnitureInfo screen = F(second, 2, 3, 2, 1, 4, FurnitureTag.Quiet);
        List<RoomInfo> rooms = InnRoomLayout.Build(L(bed, screen), 4, InnRoomBook.Entries, second);
        Check("挂牌测试：二楼先聚出 1 间房", rooms.Count, 1);
        if (rooms.Count == 1)
        {
            InnRoomBook.Set(rooms[0].key, RoomTag.Quiet);
            List<RoomRecord> records = InnRoomBook.Export(rooms);
            Check("导出 1 条挂牌", records.Count, 1);
            Check("导出记录带分区 zone = 1", records[0].zone, second);
            Check("导出记录存床头格", records[0].gridX == 2 && records[0].gridZ == 2);

            InnRoomBook.Clear();
            InnRoomBook.Import(records);
            Check("导入后按带区 key 恢复", InnRoomBook.Get("1_2_2"), RoomTag.Quiet);

            // 重新 Build：新 key 能对回挂牌
            List<RoomInfo> rebuilt = InnRoomLayout.Build(L(bed, screen), 4, InnRoomBook.Entries, second);
            Check("重建后挂牌仍生效", rebuilt.Count == 1 && rebuilt[0].effective == RoomTag.Quiet, true);
        }

        // 脏数据：分区越界直接忽略
        InnRoomBook.Clear();
        List<RoomRecord> dirty = new List<RoomRecord>
        {
            new RoomRecord { gridX = 1, gridZ = 1, zone = 99, tag = RoomTag.Quiet },
            new RoomRecord { gridX = 1, gridZ = 1, zone = -1, tag = RoomTag.Weapon },
            new RoomRecord { gridX = 1, gridZ = 1, zone = 0, tag = RoomTag.Quiet }
        };
        InnRoomBook.Import(dirty);
        Check("越界分区记录忽略，只留合法的大堂记录", InnRoomBook.Count, 1);
        Check("合法记录落在大堂旧 key 上", InnRoomBook.Get("1_1"), RoomTag.Quiet);

        InnRoomBook.Clear();
    }

    // ── 3. 楼梯格约定 ─────────────────────────────────

    private static void CheckStairs()
    {
        // V2（基准 9×9）：大堂与二楼楼梯格统一 (7,1)，世界 XZ 对齐在 (3,-3)
        Check("二楼楼梯格 x = 7", InnStairs.CellX, 7);
        Check("二楼楼梯格 z = 1", InnStairs.CellZ, 1);
        Check("二楼楼梯格坐标", InnStairs.Cell, new Vector2Int(7, 1));
        Check("二楼楼梯格 = CellFor(SecondFloor)", InnStairs.CellFor(InnZoneId.SecondFloor), new Vector2Int(7, 1));
        Check("大堂楼梯格 = (7,1)（两区同格）", InnStairs.CellFor(InnZoneId.Hall), new Vector2Int(7, 1));
        Check("二楼楼梯格在初建 9×9 内", InnStairs.InBounds(InnZoneId.SecondFloor, 9, 9), true);
        Check("网格宽 7 时二楼楼梯越界", InnStairs.InBounds(InnZoneId.SecondFloor, 7, 9), false);
        Check("网格高 1 时二楼楼梯越界", InnStairs.InBounds(InnZoneId.SecondFloor, 9, 1), false);
        Check("二楼楼梯格不在 5×5 内", InnStairs.InBounds(InnZoneId.SecondFloor, 5, 5), false);
        Check("大堂楼梯格在初建 9×9 内（基准尺寸 - 2）",
            InnStairs.InBounds(InnZoneId.Hall, InnZoneManager.DefaultHallGridSize.x, InnZoneManager.DefaultHallGridSize.y), true);
        Check("大堂楼梯格不在 7×7 内", InnStairs.InBounds(InnZoneId.Hall, 7, 7), false);
    }

    // ── 4. 二楼 NavMesh 烘焙资产 ───────────────────────

    private static void CheckSecondFloorNavMesh()
    {
        Check("大堂烘焙资产存在", Resources.Load<NavMeshData>(InnNavMesh.ResourcePath) != null);
        NavMeshData second = Resources.Load<NavMeshData>(InnNavMesh.SecondFloorResourcePath);
        Check("二楼烘焙资产存在", second != null);
        if (second == null)
        {
            failures.Add("烘焙资产缺失：跑菜单 Tools/客栈/烘焙地面 NavMesh（客人上楼会退化为直接落位）");
            return;
        }

        NavMeshDataInstance probe = NavMesh.AddNavMeshData(second);
        try
        {
            float floorY = InnZoneManager.DefaultSecondFloorOrigin.y;

            // 二楼的网格中心（场景默认原点 (0,0)）必须能采到
            Vector3 center = new Vector3(0f, floorY, 0f);
            bool ok = NavMesh.SamplePosition(center, out NavMeshHit hit, 0.5f, NavMesh.AllAreas);
            Check("二楼中心在二楼 NavMesh 上", ok);
            if (ok)
            {
                Check("二楼 NavMesh 顶面高度 = 二楼地面", Mathf.Abs(hit.position.y - floorY) < 0.05f, true);
            }

            // 楼梯格（二楼到达点）也必须在面上。V2：二楼网格 9×9 居中 (0,0)，楼梯格按二楼的格索引算
            GridSystem hall = Object.FindObjectOfType<GridSystem>();
            if (hall != null)
            {
                float cell = hall.cellSize;
                Vector2Int zoneSize = InnZoneManager.DefaultSecondFloorSize;
                Vector2Int stairCell = InnStairs.CellFor(InnZoneId.SecondFloor);
                Vector2 corner = new Vector2(
                    -zoneSize.x * cell * 0.5f,
                    -zoneSize.y * cell * 0.5f);
                Vector3 stair = new Vector3(
                    corner.x + (stairCell.x + 0.5f) * cell,
                    floorY,
                    corner.y + (stairCell.y + 0.5f) * cell);
                Check("二楼楼梯到达点在二楼 NavMesh 上",
                    NavMesh.SamplePosition(stair, out _, 0.5f, NavMesh.AllAreas));
            }
            else
            {
                failures.Add("场景里找不到 GridSystem（跳过二楼楼梯格 NavMesh 采样检查）");
            }
        }
        finally
        {
            probe.Remove();
        }
    }

    // ── 工具 ─────────────────────────────────────────

    private static PlacedFurnitureInfo F(int zone, int x, int z, int sx, int sz, int distance, params FurnitureTag[] tags)
    {
        return new PlacedFurnitureInfo(tags, distance, 0, 0, 0, x, z, sx, sz, zone);
    }

    private static List<PlacedFurnitureInfo> L(params PlacedFurnitureInfo[] items)
    {
        return new List<PlacedFurnitureInfo>(items);
    }

    private static void Check(string label, object actual, object expected)
    {
        if (Equals(actual, expected))
        {
            passed++;
            return;
        }

        failures.Add($"{label}：期望 {expected}，实际 {actual}");
    }

    private static void Check(string label, bool condition)
    {
        Check(label, condition, true);
    }
}
