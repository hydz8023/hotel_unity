using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;   // OnDrawGizmos 里的 EditorStyles / Handles，仅编辑器编译
#endif

/// <summary>
/// 一条占用登记：某件家具所在的世界坐标与占地 footprint。
/// 占用表由调用方提供完整列表整表重建，不做增量增删，避免「忘记配对释放」导致占用残留。
/// </summary>
public struct GridOccupancy
{
    public Vector3 position;
    public Vector2Int size;

    public GridOccupancy(Vector3 position, Vector2Int size)
    {
        this.position = position;
        this.size = size;
    }
}

//网格吸附系统
public class GridSystem : MonoBehaviour
{
    [Header("网格设置")]
    public float cellSize = 1f;        // 格子大小
    public Vector2 gridOrigin = Vector2.zero;  // 网格原点
    public Vector2Int gridSize = new Vector2Int(20, 20);  // 网格范围
    [Tooltip("入口所在格子（左下角为 0,0），静修需求按到该格的曼哈顿距离判定")]
    public Vector2Int entryCell = Vector2Int.zero;

    [Header("环境占位（由 InnZoneManager / InnEnvironmentManager 同步，一般不用手改）")]
    [Tooltip("分区编号：0 大堂 / 1 二楼 / 2 后院；查固定占位表用")]
    [HideInInspector] public int zoneIndex;
    [Tooltip("环境占位风格：0 清风（无预留）/ 1 同福（按 InnReservedCells 预留格）")]
    [HideInInspector] public int reservedStyle;

    private bool[,] occupiedGrid;  // 占用标记

    /// <summary>
    /// 地面高度（世界 Y）。三区里二楼是抬高的（挂在 y=3.2 的 Zone 根下），
    /// 吸附/入格/世界坐标换算都要带这层高度，否则家具会掉回一楼。默认 0，老场景行为不变。
    /// </summary>
    public float BaseY => transform.position.y;

    /// <summary>
    /// 场地水平范围（世界坐标，含 6 单位高度）。相机遮挡回退用它判断"是否已经出了屋子"（第 23 周）。
    /// 每次取都按当前 gridSize 重算：扩建会改它，缓存住就会用旧尺寸把相机卡在原地。
    /// </summary>
    public Bounds WorldBounds
    {
        get
        {
            Vector2 corner = GetGridCornerOrigin();
            float width = gridSize.x * cellSize;
            float depth = gridSize.y * cellSize;
            Vector3 center = new Vector3(corner.x + width * 0.5f, BaseY + 3f, corner.y + depth * 0.5f);
            return new Bounds(center, new Vector3(width, 6f, depth));
        }
    }

    /// <summary>
    /// 将当前配置的中心点换算成网格左下角起点
    /// </summary>
    private Vector2 GetGridCornerOrigin()
    {
        return new Vector2(
            gridOrigin.x - (gridSize.x * cellSize) * 0.5f,
            gridOrigin.y - (gridSize.y * cellSize) * 0.5f
        );
    }
    
    void Start()
    {
        EnsureGrid();
    }

    /// <summary>
    /// 惰性初始化占用数组：防止在其他脚本 Awake/Start 早于本脚本时调用
    /// IsPositionAvailable/RebuildOccupancy 触发空引用异常（NRE）。
    /// </summary>
    private void EnsureGrid()
    {
        if (occupiedGrid == null)
            occupiedGrid = new bool[gridSize.x, gridSize.y];
    }
    
    /// <summary>
    /// 将世界坐标吸附到网格点
    /// </summary>
    public Vector3 SnapToGrid(Vector3 worldPos)
    {
        Vector2 cornerOrigin = GetGridCornerOrigin();
        float x = Mathf.Round((worldPos.x - cornerOrigin.x) / cellSize) * cellSize + cornerOrigin.x;
        float z = Mathf.Round((worldPos.z - cornerOrigin.y) / cellSize) * cellSize + cornerOrigin.y;
        return new Vector3(x, BaseY, z);
    }
    
    /// <summary>
    /// 获取家具占用的所有格子坐标
    /// </summary>
    public Vector2Int[] GetOccupiedCells(Vector3 position, Vector2Int size)
    {
        Vector2 cornerOrigin = GetGridCornerOrigin();
        int startX = Mathf.RoundToInt((position.x - cornerOrigin.x) / cellSize);
        int startZ = Mathf.RoundToInt((position.z - cornerOrigin.y) / cellSize);
        
        // 处理家具尺寸为奇数的情况（中心对齐）
        startX -= (size.x - 1) / 2;
        startZ -= (size.y - 1) / 2;
        
        Vector2Int[] cells = new Vector2Int[size.x * size.y];
        int index = 0;
        
        for (int x = 0; x < size.x; x++)
        {
            for (int z = 0; z < size.y; z++)
            {
                cells[index++] = new Vector2Int(startX + x, startZ + z);
            }
        }
        
        return cells;
    }
    
    /// <summary>
    /// 从家具的基础尺寸与当前朝向算出实际 footprint。
    /// 旋转 90°/270°（奇数个 90°）时交换长宽，这是全项目唯一的朝向换算口径。
    /// </summary>
    public static Vector2Int GetFootprint(Vector2Int baseSize, float rotationY)
    {
        int quarterTurns = Mathf.RoundToInt(Mathf.Repeat(rotationY, 360f) / 90f) % 2;
        return quarterTurns == 1 ? new Vector2Int(baseSize.y, baseSize.x) : baseSize;
    }

    /// <summary>
    /// 检查位置是否可用
    /// </summary>
    public bool IsPositionAvailable(Vector3 position, Vector2Int size)
    {
        return IsPositionAvailable(position, size, false, Vector3.zero, Vector2Int.zero);
    }

    /// <summary>
    /// 检查位置是否可用，并把 <paramref name="ignorePosition"/>/<paramref name="ignoreSize"/> 覆盖的格子视为空闲。
    /// 拖动家具时传入它的「原位置 + 原 footprint」：占用表里仍是它抬起前的格子，
    /// 这块本来就该算给自己，不上抬也能得到正确结果，取消拖动时无需任何回写。
    /// </summary>
    public bool IsPositionAvailable(Vector3 position, Vector2Int size, Vector3 ignorePosition, Vector2Int ignoreSize)
    {
        return IsPositionAvailable(position, size, true, ignorePosition, ignoreSize);
    }

    private bool IsPositionAvailable(Vector3 position, Vector2Int size, bool hasIgnore, Vector3 ignorePosition, Vector2Int ignoreSize)
    {
        EnsureGrid();
        Vector2Int[] cells = GetOccupiedCells(position, size);
        Vector2Int[] ignoreCells = hasIgnore ? GetOccupiedCells(ignorePosition, ignoreSize) : null;

        foreach (Vector2Int cell in cells)
        {
            if (cell.x < 0 || cell.x >= gridSize.x || cell.y < 0 || cell.y >= gridSize.y)
                return false;  // 超出边界

            if (InnReservedCells.IsReserved(reservedStyle, zoneIndex, cell.x, cell.y))
                return false;  // 固定布景占位（同福环境的楼梯 / 井 / 灶棚等）

            if (occupiedGrid[cell.x, cell.y] && !ContainsCell(ignoreCells, cell))
                return false;  // 被占用
        }

        return true;
    }

    private static bool ContainsCell(Vector2Int[] cells, Vector2Int target)
    {
        if (cells == null)
        {
            return false;
        }

        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i] == target)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 用完整家具列表整表重建占用表。这是修改占用的唯一入口（ClearOccupancy 除外）。
    /// 调用方（FurniturePlacer）只需保证自己的已放置列表正确，占用表是派生结果。
    /// 返回被两件家具同时占用的格子数：>0 表示传入的列表自身已经不一致（坏存档/手工改档）。
    /// </summary>
    public int RebuildOccupancy(IList<GridOccupancy> items)
    {
        EnsureGrid();
        ClearOccupancy();

        int conflicts = 0;

        if (items == null)
        {
            return conflicts;
        }

        for (int i = 0; i < items.Count; i++)
        {
            Vector2Int[] cells = GetOccupiedCells(items[i].position, items[i].size);

            foreach (Vector2Int cell in cells)
            {
                if (cell.x < 0 || cell.x >= gridSize.x || cell.y < 0 || cell.y >= gridSize.y)
                {
                    continue;
                }

                if (occupiedGrid[cell.x, cell.y])
                {
                    conflicts++;
                }

                occupiedGrid[cell.x, cell.y] = true;
            }
        }

        return conflicts;
    }
    
    /// <summary>
    /// 清空全部占用标记。仅供 RebuildOccupancy 与会话重置使用；
    /// 常规增删家具不要直接调用，走 RebuildOccupancy 才不会被后续家具漏填。
    /// </summary>
    public void ClearOccupancy()
    {
        EnsureGrid();
        for (int x = 0; x < gridSize.x; x++)
        {
            for (int z = 0; z < gridSize.y; z++)
            {
                occupiedGrid[x, z] = false;
            }
        }
    }

    /// <summary>
    /// 世界坐标 → 所在格子坐标（左下角为原点）
    /// </summary>
    public Vector2Int WorldToCell(Vector3 worldPos)
    {
        Vector2 cornerOrigin = GetGridCornerOrigin();
        return new Vector2Int(
            Mathf.FloorToInt((worldPos.x - cornerOrigin.x) / cellSize),
            Mathf.FloorToInt((worldPos.z - cornerOrigin.y) / cellSize));
    }

    /// <summary>
    /// 把吸附点夹到「footprint 完全落在网格内」的最接近位置。
    /// <para>
    /// 旋转后专用的修正：1×2 的床贴着右墙转成 2×1 会多占出去一格，
    /// 不夹回来玩家只会看到凭空变红，完全读不出是"越界"。
    /// 已经在界内时原样返回，避免无谓的浮点抖动。
    /// </para>
    /// </summary>
    public Vector3 ClampToGrid(Vector3 worldPos, Vector2Int size)
    {
        Vector2 cornerOrigin = GetGridCornerOrigin();
        int halfX = (size.x - 1) / 2;
        int halfZ = (size.y - 1) / 2;

        int startX = Mathf.RoundToInt((worldPos.x - cornerOrigin.x) / cellSize) - halfX;
        int startZ = Mathf.RoundToInt((worldPos.z - cornerOrigin.y) / cellSize) - halfZ;

        int clampedX = Mathf.Clamp(startX, 0, Mathf.Max(0, gridSize.x - size.x));
        int clampedZ = Mathf.Clamp(startZ, 0, Mathf.Max(0, gridSize.y - size.y));

        if (clampedX == startX && clampedZ == startZ)
        {
            return worldPos;
        }

        return new Vector3(
            cornerOrigin.x + (clampedX + halfX) * cellSize,
            BaseY,
            cornerOrigin.y + (clampedZ + halfZ) * cellSize);
    }


    /// <summary>
    /// 格子中心的世界坐标（网格数学按世界 XZ 计算，y 恒为 0）。
    /// </summary>
    public Vector3 CellToWorld(Vector2Int cell)
    {
        Vector2 cornerOrigin = GetGridCornerOrigin();
        return new Vector3(
            cornerOrigin.x + (cell.x + 0.5f) * cellSize,
            BaseY,
            cornerOrigin.y + (cell.y + 0.5f) * cellSize);
    }

    /// <summary>入口格中心的世界坐标（客人从这里进场）。</summary>
    public Vector3 EntryWorldPosition => CellToWorld(entryCell);

    /// <summary>
    /// 占格矩形（左下角格坐标 + 占地格数）中心的世界坐标。
    /// v1.1 方向九：客人回房时用它算床中心，再取四周相邻格当落脚点。
    /// </summary>
    public Vector3 CellRectCenter(int gridX, int gridZ, int sizeX, int sizeZ)
    {
        Vector2 cornerOrigin = GetGridCornerOrigin();
        float halfX = Mathf.Max(1, sizeX) * 0.5f;
        float halfZ = Mathf.Max(1, sizeZ) * 0.5f;
        return new Vector3(
            cornerOrigin.x + (gridX + halfX) * cellSize,
            BaseY,
            cornerOrigin.y + (gridZ + halfZ) * cellSize);
    }

    /// <summary>
    /// 格子到入口的曼哈顿距离（格）
    /// </summary>
    public int GetCellDistanceToEntry(Vector2Int cell)
    {
        return Mathf.Abs(cell.x - entryCell.x) + Mathf.Abs(cell.y - entryCell.y);
    }

    /// <summary>
    /// 世界坐标到入口的曼哈顿距离（格）
    /// </summary>
    public int GetDistanceToEntry(Vector3 worldPos)
    {
        return GetCellDistanceToEntry(WorldToCell(worldPos));
    }

    /// <summary>
    /// 扩建网格并保留已有占用。
    /// 同时调整 gridOrigin 使左下角世界位置不变，已放置家具无需移动、格索引也不变。
    /// </summary>
    public void Expand(int deltaX, int deltaZ)
    {
        int newX = Mathf.Max(1, gridSize.x + deltaX);
        int newZ = Mathf.Max(1, gridSize.y + deltaZ);
        if (newX == gridSize.x && newZ == gridSize.y)
        {
            return;
        }

        EnsureGrid();

        bool[,] newGrid = new bool[newX, newZ];
        for (int x = 0; x < gridSize.x && x < newX; x++)
        {
            for (int z = 0; z < gridSize.y && z < newZ; z++)
            {
                newGrid[x, z] = occupiedGrid[x, z];
            }
        }

        gridOrigin.x += (newX - gridSize.x) * cellSize * 0.5f;
        gridOrigin.y += (newZ - gridSize.y) * cellSize * 0.5f;

        occupiedGrid = newGrid;
        gridSize = new Vector2Int(newX, newZ);
    }

    /// <summary>
    /// 绘制网格（用于调试）
    /// </summary>
    void OnDrawGizmos()
    {
        Vector2 cornerOrigin = GetGridCornerOrigin();
        Gizmos.color = Color.gray;
        for (int x = 0; x <= gridSize.x; x++)
        {
            Vector3 start = new Vector3(cornerOrigin.x + x * cellSize, BaseY, cornerOrigin.y);
            Vector3 end = new Vector3(cornerOrigin.x + x * cellSize, BaseY, cornerOrigin.y + gridSize.y * cellSize);
            Gizmos.DrawLine(start, end);
        }

        for (int z = 0; z <= gridSize.y; z++)
        {
            Vector3 start = new Vector3(cornerOrigin.x, BaseY, cornerOrigin.y + z * cellSize);
            Vector3 end = new Vector3(cornerOrigin.x + gridSize.x * cellSize, BaseY, cornerOrigin.y + z * cellSize);
            Gizmos.DrawLine(start, end);
        }

        // 标出入口格，便于对齐静修距离
        Gizmos.color = Color.yellow;
        Vector2 entryOrigin = GetGridCornerOrigin();
        Vector3 entryCenter = new Vector3(
            entryOrigin.x + (entryCell.x + 0.5f) * cellSize,
            BaseY + 0.05f,
            entryOrigin.y + (entryCell.y + 0.5f) * cellSize);
        Gizmos.DrawWireCube(entryCenter, new Vector3(cellSize, 0.02f, cellSize));

#if UNITY_EDITOR
        // 在每个格子中心显示坐标，左下角为(0,0)
        GUIStyle labelStyle = new GUIStyle(EditorStyles.miniLabel)
        {
            normal = { textColor = Color.white },
            alignment = TextAnchor.MiddleCenter
        };

        for (int x = 0; x < gridSize.x; x++)
        {
            for (int z = 0; z < gridSize.y; z++)
            {
                Vector3 cellCenter = new Vector3(
                    cornerOrigin.x + (x + 0.5f) * cellSize,
                    BaseY + 0.02f,
                    cornerOrigin.y + (z + 0.5f) * cellSize
                );
                Handles.Label(cellCenter, $"({x},{z})", labelStyle);
            }
        }
#endif
    }
}