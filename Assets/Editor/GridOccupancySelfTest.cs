using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 占用表自检：验证「已放置列表是唯一真源、占用表是派生物」这套口径在网格层是对的。
/// 项目未引入 Unity Test Framework，这里用菜单项跑纯逻辑断言（全程在编辑器里跑，不需要进播放模式）。
/// 菜单：Tools/客栈/自检 占用表
/// </summary>
public static class GridOccupancySelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;
    private static GridSystem grid;

    [MenuItem("Tools/客栈/自检 占用表")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        GameObject host = new GameObject("__GridOccupancySelfTest");
        try
        {
            grid = host.AddComponent<GridSystem>();
            grid.cellSize = 1f;
            grid.gridOrigin = Vector2.zero;
            grid.gridSize = new Vector2Int(8, 8);
            grid.entryCell = Vector2Int.zero;

            TestGeometry();
            TestFootprintRotation();
            TestSingleFurniture();
            TestDragIgnore();
            TestRebuild();
            TestOverlapDetection();
            TestExpandKeepsOccupancy();
        }
        finally
        {
            Object.DestroyImmediate(host);
            grid = null;
        }

        Report();
    }

    // ── 用例 ─────────────────────────────────────────────

    private static void TestGeometry()
    {
        // 测试自建 8×8 网格（与游戏基准 5×5 无关），原点居中、格 1 米 → 左下角角点在 (-4, -4)
        Check("左下角角点", Node(0, 0) == new Vector3(-4f, 0f, -4f), true);

        // 世界坐标 → 格子索引 往返一致（家具位置永远落在网格角点上）
        Check("WorldToCell 往返", grid.WorldToCell(Node(2, 3)), new Vector2Int(2, 3));
        Check("WorldToCell 往返(边界)", grid.WorldToCell(Node(7, 7)), new Vector2Int(7, 7));

        // 已吸附的位置再吸附应保持不动
        Check("吸附幂等", grid.SnapToGrid(Node(2, 3)) == Node(2, 3), true);

        // 入口默认 (0,0)
        Check("入口格距离", grid.GetCellDistanceToEntry(new Vector2Int(3, 5)), 8);
    }

    private static void TestFootprintRotation()
    {
        Vector2Int baseSize = new Vector2Int(1, 2);
        Check("0° footprint", GridSystem.GetFootprint(baseSize, 0f), baseSize);
        Check("90° 交换长宽", GridSystem.GetFootprint(baseSize, 90f), new Vector2Int(2, 1));
        Check("180° 复原", GridSystem.GetFootprint(baseSize, 180f), baseSize);
        Check("270° 交换长宽", GridSystem.GetFootprint(baseSize, 270f), new Vector2Int(2, 1));
        Check("负角度 -90° 等价 270°", GridSystem.GetFootprint(baseSize, -90f), new Vector2Int(2, 1));
        Check("正方形不受旋转影响", GridSystem.GetFootprint(new Vector2Int(2, 2), 90f), new Vector2Int(2, 2));
    }

    private static void TestSingleFurniture()
    {
        Reset();

        Vector3 pos = Node(2, 2);
        Vector2Int size = new Vector2Int(1, 1);

        Check("空网格可放", grid.IsPositionAvailable(pos, size), true);

        grid.RebuildOccupancy(new List<GridOccupancy> { new GridOccupancy(pos, size) });

        Check("占用后同格不可放", grid.IsPositionAvailable(pos, size), false);
        Check("占用后邻格仍可放", grid.IsPositionAvailable(Node(3, 2), size), true);
        Check("越界位置不可放", grid.IsPositionAvailable(Node(8, 2), size), false);

        // 1×2 长条：格 (2,2) 与 (2,3) 都被占
        Reset();
        Vector2Int tall = new Vector2Int(1, 2);
        grid.RebuildOccupancy(new List<GridOccupancy> { new GridOccupancy(pos, tall) });
        Check("长条占 2 格", grid.GetOccupiedCells(pos, tall).Length, 2);
        Check("长条第二格不可放", grid.IsPositionAvailable(Node(2, 3), new Vector2Int(1, 1)), false);
    }

    private static void TestDragIgnore()
    {
        Reset();

        Vector3 aPos = Node(2, 2);
        Vector3 bPos = Node(3, 2);
        Vector2Int size = new Vector2Int(1, 1);

        grid.RebuildOccupancy(new List<GridOccupancy>
        {
            new GridOccupancy(aPos, size),
            new GridOccupancy(bPos, size)
        });

        // 不忽略自己：原地放下被视为「已被自己占着」→ 不可放（拖动之外的正常判定）
        Check("不忽略自己 → 原地不可放", grid.IsPositionAvailable(aPos, size), false);

        // 忽略自己抬起前那块：原地放下应当合法
        Check("忽略自己 → 原地可放", grid.IsPositionAvailable(aPos, size, aPos, size), true);

        // 忽略自己后仍然撞到别人 → 不可放
        Check("忽略自己仍撞到别的家具", grid.IsPositionAvailable(bPos, size, aPos, size), false);

        // 忽略的是「原位置」而不是「当前位置」：挪到空格照样可放
        Check("忽略自己后挪到空格可放", grid.IsPositionAvailable(Node(6, 6), size, aPos, size), true);
    }

    private static void TestRebuild()
    {
        Reset();

        Vector3 pos = Node(4, 4);
        Vector2Int size = new Vector2Int(1, 1);
        List<GridOccupancy> items = new List<GridOccupancy> { new GridOccupancy(pos, size) };

        Check("重建无冲突", grid.RebuildOccupancy(items), 0);
        Check("重建后格子被占", grid.IsPositionAvailable(pos, size), false);

        // 幂等：重复重建不应累计冲突
        Check("重复重建仍无冲突", grid.RebuildOccupancy(items), 0);
        Check("重复重建后占用保持", grid.IsPositionAvailable(pos, size), false);

        // 家具被删光 → 重建空表 → 占用释放
        Check("空表重建无冲突", grid.RebuildOccupancy(new List<GridOccupancy>()), 0);
        Check("空表重建后格子释放", grid.IsPositionAvailable(pos, size), true);
    }

    private static void TestOverlapDetection()
    {
        Reset();

        Vector3 pos = Node(1, 1);
        Vector2Int size = new Vector2Int(1, 1);

        Check("两件同格 → 报 1 处冲突", grid.RebuildOccupancy(new List<GridOccupancy>
        {
            new GridOccupancy(pos, size),
            new GridOccupancy(pos, size)
        }), 1);

        Reset();
        Check("相邻不重叠 → 0 冲突", grid.RebuildOccupancy(new List<GridOccupancy>
        {
            new GridOccupancy(pos, size),
            new GridOccupancy(Node(2, 1), size)
        }), 0);
    }

    private static void TestExpandKeepsOccupancy()
    {
        Reset();

        Vector3 cornerBefore = Node(0, 0);
        Vector3 pos = Node(2, 2);
        Vector2Int size = new Vector2Int(1, 1);

        grid.RebuildOccupancy(new List<GridOccupancy> { new GridOccupancy(pos, size) });
        grid.Expand(2, 2);

        Check("扩建后尺寸", grid.gridSize, new Vector2Int(10, 10));
        Check("扩建后左下角角点不变", Node(0, 0) == cornerBefore, true);
        Check("扩建后旧家具仍占着原格", grid.IsPositionAvailable(pos, size), false);
        Check("扩建后新区域可放", grid.IsPositionAvailable(Node(9, 9), size), true);

        // 缩回基准尺寸（重开一局走这条路）
        grid.Expand(-2, -2);
        Check("缩回后尺寸", grid.gridSize, new Vector2Int(8, 8));
        Check("缩回后左下角角点不变", Node(0, 0) == cornerBefore, true);
    }

    // ── 辅助 ─────────────────────────────────────────────

    private static void Reset()
    {
        grid.gridOrigin = Vector2.zero;
        grid.gridSize = new Vector2Int(8, 8);
        grid.ClearOccupancy();
    }

    /// <summary>
    /// 取「格索引」对应的网格角点世界坐标。
    /// 家具实际落位都在角点上（SnapToGrid 的结果），不用格中心，避免半格取整的歧义。
    /// </summary>
    private static Vector3 Node(int cellX, int cellZ)
    {
        Vector2 corner = new Vector2(
            grid.gridOrigin.x - grid.gridSize.x * grid.cellSize * 0.5f,
            grid.gridOrigin.y - grid.gridSize.y * grid.cellSize * 0.5f);

        return new Vector3(
            corner.x + cellX * grid.cellSize,
            0f,
            corner.y + cellZ * grid.cellSize);
    }

    private static void Report()
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"占用表自检：{passed} 通过，{failures.Count} 失败");

        foreach (string failure in failures)
        {
            sb.AppendLine("  ✗ " + failure);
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

    private static void Check(string name, bool actual, bool expected)
    {
        if (actual == expected)
        {
            passed++;
            return;
        }

        failures.Add($"{name}：期望 {expected}，实际 {actual}");
    }

    private static void Check(string name, int actual, int expected)
    {
        if (actual == expected)
        {
            passed++;
            return;
        }

        failures.Add($"{name}：期望 {expected}，实际 {actual}");
    }

    private static void Check(string name, Vector2Int actual, Vector2Int expected)
    {
        if (actual == expected)
        {
            passed++;
            return;
        }

        failures.Add($"{name}：期望 {expected}，实际 {actual}");
    }
}
