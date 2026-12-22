using System.Collections.Generic;
using UnityEngine;

/// <summary>一件开局自带家具的落位：家具 id + 所在格（左下角格索引）+ 朝向。</summary>
public struct StarterPlacement
{
    public string furnitureId;
    public int cellX;
    public int cellZ;
    public float rotationY;

    public StarterPlacement(string furnitureId, int cellX, int cellZ, float rotationY = 0f)
    {
        this.furnitureId = furnitureId;
        this.cellX = cellX;
        this.cellZ = cellZ;
        this.rotationY = rotationY;
    }
}

/// <summary>
/// 开局自带家具（Phase 2，设计稿 doc/zone-prep-redesign.md §2.3）：
/// 大堂 1 张木桌 + 4 张板凳 + 1 个柜台，共 7 格、5 个餐位（木桌 1 + 板凳 4 × 1）。
/// 位置用**格坐标**描述（左下角为 0,0），世界坐标由 <see cref="BuildLayout"/> 按当前网格换算，
/// 这样大堂以后从 5×5 扩成 7×7 时只需要调这里的格子，不用碰世界坐标。
///
/// 免费、可移动旋转、不可卖/不可拆：当前游戏没有出售家具的入口，「不可卖」落成
/// <see cref="FurniturePlacer.RemoveFurniture"/> / Delete 键对开局家具不生效（按 id 识别，
/// 设计稿允许 starter 标记不落盘）。二楼、后院开局为空，靠玩家用银两置办。
/// </summary>
public static class InnStarterLayout
{
    /// <summary>开局家具全在大堂。</summary>
    public const int Zone = (int)InnZoneId.Hall;

    public const string TableId = "table_01";
    public const string StoolId = "stool_01";
    public const string CounterId = "counter_01";

    /// <summary>
    /// 初始配置（格坐标 = 家具左下角所在格）。布局在 5×5 大堂里：
    /// 桌在正中 (2,2)，四张板凳围在上下左右；柜台 2×1 贴着后墙右侧 (3,4)-(4,4)。
    /// 顺序无关紧要，但不能互相重叠（自检会验）。
    /// </summary>
    public static readonly StarterPlacement[] Items =
    {
        new StarterPlacement(TableId, 2, 2),
        new StarterPlacement(StoolId, 1, 2),
        new StarterPlacement(StoolId, 3, 2),
        new StarterPlacement(StoolId, 2, 1),
        new StarterPlacement(StoolId, 2, 3),
        new StarterPlacement(CounterId, 3, 4),
    };

    /// <summary>是否是开局自带的家具（t01 桌 / 板凳 / 柜台）—— 这类家具不能卖/不能拆。</summary>
    public static bool IsStarterFurniture(string furnitureId)
    {
        if (string.IsNullOrEmpty(furnitureId))
        {
            return false;
        }

        for (int i = 0; i < Items.Length; i++)
        {
            if (Items[i].furnitureId == furnitureId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>初始配置里某种家具的件数（例如 stool_01 = 4、table_01 = 1）。</summary>
    public static int CountOf(string furnitureId)
    {
        int count = 0;
        for (int i = 0; i < Items.Length; i++)
        {
            if (Items[i].furnitureId == furnitureId)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// 按给定网格把初始配置换算成世界坐标落位。
    /// 坐标口径与拖拽一致：家具位置落在格角点上（<see cref="GridSystem.SnapToGrid"/> 的结果），
    /// 格索引 = 左下角角点 + (cellX, cellZ) × cellSize；用格角点而不是格心，
    /// 才能让 2×1 柜台在 <see cref="GridSystem.GetOccupiedCells"/> 里稳定占 (3,4)-(4,4)。
    /// </summary>
    public static List<PlacedFurniture> BuildLayout(GridSystem grid)
    {
        List<PlacedFurniture> layout = new List<PlacedFurniture>(Items.Length);
        if (grid == null)
        {
            return layout;
        }

        float cell = grid.cellSize;
        Vector2 corner = new Vector2(
            grid.gridOrigin.x - grid.gridSize.x * cell * 0.5f,
            grid.gridOrigin.y - grid.gridSize.y * cell * 0.5f);

        for (int i = 0; i < Items.Length; i++)
        {
            StarterPlacement item = Items[i];
            Vector3 pos = new Vector3(
                corner.x + item.cellX * cell,
                grid.BaseY,
                corner.y + item.cellZ * cell);
            layout.Add(new PlacedFurniture(item.furnitureId, pos, item.rotationY, Zone));
        }

        return layout;
    }
}
