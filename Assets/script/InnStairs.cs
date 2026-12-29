using UnityEngine;

/// <summary>
/// 大堂 ↔ 二楼楼梯口约定（Phase 4；Phase 6 起按区给格坐标；V2 起两区统一 (7,1)）。
///
/// 两区楼梯口在**世界 XZ 上是同一个点**，只差每一区自己的 BaseY；「上下楼」就是关掉 agent
/// 把 y 换到另一区再启用。V2 基准下大堂 9×9 与二楼 9×9 同尺寸同中心（角 (-4.5,-4.5)），
/// 所以同一格索引在世界 XZ 上自然重合：
/// - 大堂楼梯占 (7,1)(7,2) 两格，上楼点 (7,1) 中心 = 世界 (3.0, -3.0)；
/// - 二楼楼梯口占 (7,1)(7,2) 两格，到达点 (7,1) = 同一个世界点。
/// - 贴 +X 右墙靠前（右边贴墙的是第 8 列，楼梯在第 7 列，第 8 列留作通行）。
///
/// 为什么写死格坐标而不是 (gridSize.x - 1, 0)：<see cref="GridSystem.Expand"/> 往右上长、
/// 左下角世界坐标与旧格索引都不变，写死的格在扩建后还是同一格、世界位置也不动；
/// 按尺寸算的楼梯会在扩建后跟着跑。
/// </summary>
public static class InnStairs
{
    /// <summary>大堂里的上楼点格（9×9 的 (7,1)）。</summary>
    public const int HallCellX = 7;
    public const int HallCellZ = 1;

    /// <summary>二楼里的到达点格（9×9 的 (7,1)，与大堂楼梯格重合）。</summary>
    public const int SecondFloorCellX = 7;
    public const int SecondFloorCellZ = 1;

    /// <summary>旧名（给「二楼到达点」保留的别名），= (7,1)。</summary>
    public const int CellX = SecondFloorCellX;
    public const int CellZ = SecondFloorCellZ;

    /// <summary>二楼到达点格。</summary>
    public static Vector2Int Cell => new Vector2Int(SecondFloorCellX, SecondFloorCellZ);

    /// <summary>该区的楼梯格：两区都是 (7,1)（同一世界 XZ）。</summary>
    public static Vector2Int CellFor(InnZoneId zone)
    {
        return zone == InnZoneId.SecondFloor
            ? new Vector2Int(SecondFloorCellX, SecondFloorCellZ)
            : new Vector2Int(HallCellX, HallCellZ);
    }

    /// <summary>该区的楼梯格是否在当前网格范围内（网格被改小/坏档时兜底用）。</summary>
    public static bool InBounds(InnZoneId zone, int gridWidth, int gridHeight)
    {
        Vector2Int cell = CellFor(zone);
        return cell.x >= 0 && cell.x < gridWidth && cell.y >= 0 && cell.y < gridHeight;
    }

    /// <summary>二楼楼梯格的边界检查（旧签名，给只关心二楼的老调用/自检保留）。</summary>
    public static bool InBounds(int gridWidth, int gridHeight)
    {
        return InBounds(InnZoneId.SecondFloor, gridWidth, gridHeight);
    }

    /// <summary>
    /// 该格是否是本区的楼梯格（(7,1) 或 (7,2) 两格之一）：点楼梯格 = 上楼 / 下楼。
    /// 后院没有楼梯，恒 false。
    /// </summary>
    public static bool IsStairCell(InnZoneId zone, Vector2Int cell)
    {
        if (zone != InnZoneId.Hall && zone != InnZoneId.SecondFloor)
        {
            return false;
        }

        Vector2Int origin = CellFor(zone);
        return cell.x == origin.x && (cell.y == origin.y || cell.y == origin.y + 1);
    }

    public static bool IsStairCell(InnZoneId zone, int x, int z)
    {
        return IsStairCell(zone, new Vector2Int(x, z));
    }
}
