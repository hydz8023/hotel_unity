using System.Collections.Generic;
using UnityEngine;

/// <summary>一件开局自带家具的落位：家具 id + 所在格（左下角格索引）+ 朝向。</summary>
public struct StarterPlacement
{
    public string furnitureId;
    public int cellX;
    public int cellZ;
    public float rotationY;

    /// <summary>所在分区（<see cref="InnZoneId"/> 整数值）；缺省大堂。</summary>
    public int zone;

    public StarterPlacement(string furnitureId, int cellX, int cellZ, float rotationY = 0f,
                            int zone = (int)InnZoneId.Hall)
    {
        this.furnitureId = furnitureId;
        this.cellX = cellX;
        this.cellZ = cellZ;
        this.rotationY = rotationY;
        this.zone = zone;
    }
}

/// <summary>
/// 开局自带家具（Phase 2，设计稿 doc/zone-prep-redesign.md §2.3）：
/// 大堂 1 张木桌 + 4 张板凳 + 1 个柜台，共 7 格、5 个餐位（木桌 1 + 板凳 4 × 1）。
/// 位置用**格坐标**描述（左下角为 0,0），世界坐标由 <see cref="BuildLayout"/> 按当前网格换算；
/// V2 大堂基准改成 9×9 后，格子搬到 9×9 的左前桌位与后右角（桌 (2,2)、四凳 (1,2)(3,2)(2,1)(2,3)、柜台 (7,8)-(8,8)），
/// 不用碰世界坐标，也不用改 <see cref="BuildLayout"/>。
///
/// Phase 5 追加：**后院自带一口土灶**（stove_01，格 (0,0)）—— 没有它连白粥都煮不了，
/// 新局「只有土灶能开 3 道菜」的验收就是靠它；大灶/蒸笼/烤炉仍靠玩家置办。二楼开局为空。
///
/// 免费、可移动旋转、不可卖/不可拆：当前游戏没有出售家具的入口，「不可卖」落成
/// <see cref="FurniturePlacer.RemoveFurniture"/> / Delete 键对开局家具不生效（按 id 识别，
/// 设计稿允许 starter 标记不落盘）。
/// </summary>
public static class InnStarterLayout
{
    /// <summary>大堂是开局家具的默认分区（Phase 2 的老常量，保留给旧断言/旧调用方）。</summary>
    public const int Zone = (int)InnZoneId.Hall;

    public const string TableId = "table_01";
    public const string StoolId = "stool_01";
    public const string CounterId = "counter_01";
    public const string StoveId = "stove_01";

    /// <summary>
    /// 初始配置（格坐标 = 家具左下角所在格）。V2 布局在 9×9 大堂里：
    /// 桌在左前桌位 (2,2)，四张板凳围在上下左右；柜台 2×1 贴着背墙最右角 (7,8)-(8,8)。
    /// （桌面五组桌位见 doc/tongfu-inn-layout.md：其余 4 组是玩家自己加桌的空间。）
    /// 顺序无关紧要，但不能互相重叠（自检会验），也不能压固定占位（楼梯 (7,1)(7,2)、后门 (1,8)）。
    /// </summary>
    public static readonly StarterPlacement[] Items =
    {
        new StarterPlacement(TableId, 2, 2),
        new StarterPlacement(StoolId, 1, 2),
        new StarterPlacement(StoolId, 3, 2),
        new StarterPlacement(StoolId, 2, 1),
        new StarterPlacement(StoolId, 2, 3),
        new StarterPlacement(CounterId, 7, 8),
        // Phase 5：后院自带一口土灶（1×2，占 (0,0)-(0,1)）；不摆它新局一道菜都做不了
        new StarterPlacement(StoveId, 0, 0, 0f, (int)InnZoneId.Courtyard),
    };

    /// <summary>是否是开局自带的家具（木桌 / 板凳 / 柜台 / 土灶）—— 这类家具不能卖/不能拆。</summary>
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
    /// 按分区网格把初始配置换算成世界坐标落位（Phase 5 起跨大堂 + 后院）。
    /// 坐标口径与拖拽一致：家具位置落在格角点上（<see cref="GridSystem.SnapToGrid"/> 的结果），
    /// 格索引 = 左下角角点 + (cellX, cellZ) × cellSize；用格角点而不是格心，
    /// 才能让 2×1 柜台在 <see cref="GridSystem.GetOccupiedCells"/> 里稳定占 (3,4)-(4,4)。
    /// 对应分区的网格为 null 时跳过那一区的家具（只在只搭了大堂网格的测试里出现）。
    /// </summary>
    public static List<PlacedFurniture> BuildLayout(GridSystem hall, GridSystem courtyard)
    {
        List<PlacedFurniture> layout = new List<PlacedFurniture>(Items.Length);
        for (int i = 0; i < Items.Length; i++)
        {
            StarterPlacement item = Items[i];
            GridSystem grid = item.zone == (int)InnZoneId.Courtyard ? courtyard : hall;
            if (grid == null)
            {
                continue;
            }

            float cell = grid.cellSize;
            Vector2 corner = new Vector2(
                grid.gridOrigin.x - grid.gridSize.x * cell * 0.5f,
                grid.gridOrigin.y - grid.gridSize.y * cell * 0.5f);
            Vector3 pos = new Vector3(
                corner.x + item.cellX * cell,
                grid.BaseY,
                corner.y + item.cellZ * cell);
            layout.Add(new PlacedFurniture(item.furnitureId, pos, item.rotationY, item.zone));
        }

        return layout;
    }
}
