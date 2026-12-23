using UnityEngine;

/// <summary>
/// 大堂 ↔ 二楼楼梯口约定（Phase 4）。
///
/// 两区共用同一个格坐标 <see cref="Cell"/>：大堂里是上楼点、二楼里是到达点，
/// 世界 XZ 对齐、只差每一区自己的 BaseY；「上下楼」就是关掉 agent 把 y 换到另一区再启用。
///
/// 为什么是写死的 (4, 0) 而不是 (gridSize.x - 1, 0)：GridSystem.Expand 往右上长、旧格索引不变，
/// 按尺寸算的楼梯会在扩建后跟着跑；写死的是初建 5×5 的最右前一格，扩建后它还是同一格。
/// </summary>
public static class InnStairs
{
    /// <summary>楼梯格（大堂 / 二楼通用）。</summary>
    public const int CellX = 4;
    public const int CellZ = 0;

    public static Vector2Int Cell => new Vector2Int(CellX, CellZ);

    /// <summary>该格是否在当前网格范围内（网格被改小/坏档时兜底用）。</summary>
    public static bool InBounds(int gridWidth, int gridHeight)
    {
        return CellX >= 0 && CellX < gridWidth && CellZ >= 0 && CellZ < gridHeight;
    }
}
