using UnityEngine;

/// <summary>
/// 固定布景占位表（V2）：环境壳里钉死在某个格子上的布景（楼梯、井、石磨、灶棚、院门门道）不允许摆家具。
///
/// 只有 <see cref="StyleTongfu"/> 环境才有预留格；清风（Default）与老档不受影响。
/// 表的坐标必须与壳几何（InnShellLayoutTongfu）和设计文档 doc/tongfu-inn-layout.md §2.4 完全一致。
/// 查法：<see cref="GridSystem.reservedStyle"/> + <see cref="GridSystem.zoneIndex"/> 在
/// <see cref="GridSystem.IsPositionAvailable(Vector3, Vector2Int)"/> 里自动拦截。
/// </summary>
public static class InnReservedCells
{
    /// <summary>清风（Default）环境：无预留格。</summary>
    public const int StyleDefault = 0;

    /// <summary>同福（Tongfu）环境：按下方三张表预留。</summary>
    public const int StyleTongfu = 1;

    /// <summary>同福大堂：楼梯占 (7,1)(7,2) 两格 + 后门门道 (1,8) 一格（同屏直通后院，不能摆家具堵住）。</summary>
    public static readonly Vector2Int[] TongfuHall =
    {
        new Vector2Int(7, 1), new Vector2Int(7, 2), new Vector2Int(1, 8),
    };

    /// <summary>同福二楼：楼梯口 (7,1)(7,2) 两格。</summary>
    public static readonly Vector2Int[] TongfuSecondFloor =
    {
        new Vector2Int(7, 1), new Vector2Int(7, 2),
    };

    /// <summary>同福后院：灶棚 2×2（(3,3)-(4,4)）+ 井 (4,2) + 石磨 (0,4) + 院门门道 (1,0)。</summary>
    public static readonly Vector2Int[] TongfuCourtyard =
    {
        new Vector2Int(3, 3), new Vector2Int(4, 3), new Vector2Int(3, 4), new Vector2Int(4, 4),
        new Vector2Int(4, 2), new Vector2Int(0, 4), new Vector2Int(1, 0),
    };

    /// <summary>某个风格下某分区的预留格表；没有预留返回 null。</summary>
    public static Vector2Int[] Cells(int style, InnZoneId zone)
    {
        if (style != StyleTongfu)
        {
            return null;
        }

        switch (zone)
        {
            case InnZoneId.Hall: return TongfuHall;
            case InnZoneId.SecondFloor: return TongfuSecondFloor;
            case InnZoneId.Courtyard: return TongfuCourtyard;
            default: return null;
        }
    }

    /// <summary>该格是否被固定布景占用。</summary>
    public static bool IsReserved(int style, InnZoneId zone, int x, int z)
    {
        Vector2Int[] cells = Cells(style, zone);
        if (cells == null)
        {
            return false;
        }

        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i].x == x && cells[i].y == z)
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsReserved(int style, int zoneIndex, int x, int z)
    {
        return IsReserved(style, (InnZoneId)zoneIndex, x, z);
    }
}
