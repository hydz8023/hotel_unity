using UnityEngine;

/// <summary>
/// 大堂 ↔ 二楼楼梯口约定（Phase 4；Phase 6 起按区给格坐标）。
///
/// 两区楼梯口在**世界 XZ 上是同一个点**，只差每一区自己的 BaseY；「上下楼」就是关掉 agent
/// 把 y 换到另一区再启用。但三区网格各自以 (0,0) 为中心，初建尺寸不同（大堂 7×7、二楼 5×5），
/// 同一个世界格落在大堂与二楼的格索引不一样：
/// - 二楼 5×5（角 (-2.5,-2.5)）的 (4,0) 中心 = 世界 (2.0, -2.0)（最右前一格）；
/// - 大堂 7×7（角 (-3.5,-3.5)）的 (5,1) 中心 = 同一个世界 (2.0, -2.0)。
///
/// 为什么写死格坐标而不是 (gridSize.x - 1, 0)：<see cref="GridSystem.Expand"/> 往右上长、
/// 左下角世界坐标与旧格索引都不变，写死的格在扩建后还是同一格、世界位置也不动；
/// 按尺寸算的楼梯会在扩建后跟着跑。
/// </summary>
public static class InnStairs
{
    /// <summary>大堂里的上楼点格（初建 7×7 时的 (5,1)）。</summary>
    public const int HallCellX = 5;
    public const int HallCellZ = 1;

    /// <summary>二楼里的到达点格（初建 5×5 时的 (4,0)，最右前一格）。</summary>
    public const int SecondFloorCellX = 4;
    public const int SecondFloorCellZ = 0;

    /// <summary>旧名（Phase 4 只有 5×5 时两区同格）：给「二楼到达点」保留，(4,0)。</summary>
    public const int CellX = SecondFloorCellX;
    public const int CellZ = SecondFloorCellZ;

    /// <summary>二楼到达点格（同旧 <see cref="Cell"/>）。</summary>
    public static Vector2Int Cell => new Vector2Int(SecondFloorCellX, SecondFloorCellZ);

    /// <summary>该区的楼梯格：二楼 (4,0)；大堂（与后院，未用）(5,1)。两区中心在世界 XZ 对齐。</summary>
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
}
