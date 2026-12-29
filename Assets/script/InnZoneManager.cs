using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 分区管理器：把客栈拆成 大堂 / 二楼 / 后院 三块各带一份 <see cref="GridSystem"/> 的空间，
/// 记住「当前正在操作哪一区」，并负责切区（相机、显隐、交互取消都从这里发出去）。
///
/// 布局约定（场景不需要手动摆三份网格，Awake 里按下面参数建；环境预制体里的
/// `SecondFloor` / `Courtyard` 根节点偏移必须与这里一致）：
/// - 大堂 = 场景里原有的 GridSystem（Plane），BaseY=0、中心 (0,0)；
/// - 二楼 = 建在大堂正上方（BaseY=3.2，水平中心同为 (0,0)）；
/// - 后院 = 紧贴大堂后墙（BaseY=0、中心 (-2, 0, 7.87)）：前墙外沿与大堂背墙外沿齐平（z=4.93），
///   院门 (1,0) 与大堂后门 (1,8) 在世界 x 上对齐（都在 -3.5 ~ -2.5），同屏看成一座连着的客栈。
/// 三区同屏、不按区隐藏（见 InnZones.IsSecondFloorShown：二楼只在操作二楼时展开）。
/// 点选切区走 <see cref="TryPickZoneCell"/>：点哪块地 / 哪件家具就切哪一区做当前可摆区。
///
/// 只有大堂的网格参与老系统（客人寻路 / 导演 / 扩建）：那些地方仍拿 `InnZoneManager.HallGrid`。
/// </summary>
public class InnZoneManager : MonoBehaviour
{
    /// <summary>二楼根节点相对大堂中心的偏移。环境预制体里 SecondFloor 子根同此值。</summary>
    public static readonly Vector3 DefaultSecondFloorOrigin = new Vector3(0f, 3.2f, 0f);

    /// <summary>
    /// 后院根节点相对大堂中心的偏移。环境预制体里 Courtyard 子根同此值。
    /// 2026-12 合体：不再留墙缝——后院前墙外沿贴住大堂背墙外沿（4.93），x 左移 2 m 让院门 (1,0)
    /// 与大堂后门 (1,8) 世界对齐（都在 x -3.5 ~ -2.5）。z = 4.93 + (2.5 + 0.30 + 0.14) ≈ 7.87。
    /// </summary>
    public static readonly Vector3 DefaultCourtyardOrigin = new Vector3(-2f, 0f, 7.87f);

    /// <summary>大堂初建尺寸（9×9；场景里 GridSystem.gridSize 应与之一致，环境预制体按它烘焙）。</summary>
    public static readonly Vector2Int DefaultHallGridSize = new Vector2Int(9, 9);

    /// <summary>二楼初建尺寸（9×9，V2 扩成 5 间房位 + 走廊）。</summary>
    public static readonly Vector2Int DefaultSecondFloorSize = new Vector2Int(9, 9);

    /// <summary>后院初建尺寸（5×5，保持不变）。</summary>
    public static readonly Vector2Int DefaultCourtyardSize = new Vector2Int(5, 5);

    public static InnZoneManager Instance { get; private set; }

    [Header("场景引用（留空自动找场景里的主网格）")]
    [SerializeField] private GridSystem hallGrid;

    [Header("分区位置与尺寸（运行时按此建立二/三区网格；大堂用场景原有 GridSystem）")]
    [SerializeField] private Vector3 secondFloorOrigin = new Vector3(0f, 3.2f, 0f);
    [SerializeField] private Vector3 courtyardOrigin = new Vector3(-2f, 0f, 7.87f);
    [SerializeField] private Vector2Int secondFloorSize = new Vector2Int(9, 9);
    [SerializeField] private Vector2Int courtyardSize = new Vector2Int(5, 5);

    private readonly List<InnZone> zones = new List<InnZone>();
    private InnZone current;
    private bool built;

    /// <summary>按 sortOrder 排好的三区（大堂 / 二楼 / 后院）。</summary>
    public IReadOnlyList<InnZone> Zones => zones;

    public InnZone CurrentZone => current;

    public InnZoneId CurrentZoneId => current != null ? current.zoneId : InnZoneId.Hall;

    /// <summary>场景主网格（大堂）。老系统（导演 / 寻路 / 扩建）只认它。</summary>
    public GridSystem HallGrid => hallGrid;

    /// <summary>当前操作区的网格；还没建好时退回主网格。</summary>
    public GridSystem CurrentGrid => current != null && current.grid != null ? current.grid : hallGrid;

    /// <summary>切区完成时触发，参数是新区域。</summary>
    public event Action<InnZone> OnZoneChanged;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        BuildZones();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    // 页签与数字键 1/2/3 已删：切区只走「点哪块地 / 哪件家具就切哪一区」（FurniturePlacer.HandleGroundClick /
    // TrySelectFurniture、PlacementPreview 悬停自动切区），以及点楼梯上下楼。

    /// <summary>
    /// 建立三区（幂等）。Awake 自动调用；自检在编辑器非 Play 下也可以直接调。
    /// 二楼 / 后院网格建成本组件下的子对象，随本对象一起销毁。
    /// </summary>
    public void BuildZones()
    {
        if (built)
        {
            return;
        }

        built = true;

        if (hallGrid == null)
        {
            hallGrid = FindObjectOfType<GridSystem>();
        }

        if (hallGrid == null)
        {
            Debug.LogWarning("[InnZoneManager] 场景缺少主 GridSystem，分区只建出空壳。");
            return;
        }

        InnZone hall = hallGrid.GetComponent<InnZone>();
        if (hall == null)
        {
            hall = hallGrid.gameObject.AddComponent<InnZone>();
        }
        hall.zoneId = InnZoneId.Hall;
        hall.displayName = "大堂";
        hall.grid = hallGrid;
        hall.cameraOffset = CameraController.DefaultOffset;
        hallGrid.zoneIndex = (int)InnZoneId.Hall;
        zones.Add(hall);
        current = hall;

        zones.Add(CreateZone(InnZoneId.SecondFloor, "二楼", secondFloorOrigin, secondFloorSize, hall));
        zones.Add(CreateZone(InnZoneId.Courtyard, "后院", courtyardOrigin, courtyardSize, hall));
    }

    private InnZone CreateZone(InnZoneId id, string displayName, Vector3 worldPos, Vector2Int size, InnZone hall)
    {
        GameObject go = new GameObject("Zone_" + id);
        go.transform.SetParent(transform, false);
        go.transform.position = worldPos;

        GridSystem grid = go.AddComponent<GridSystem>();
        grid.cellSize = hall.grid.cellSize;
        grid.gridSize = new Vector2Int(Mathf.Max(1, size.x), Mathf.Max(1, size.y));
        // gridOrigin 是世界中心（XZ）；高度由根节点 Y 给（BaseY）
        grid.gridOrigin = new Vector2(worldPos.x, worldPos.z);
        grid.entryCell = Vector2Int.zero;
        grid.zoneIndex = (int)id;

        InnZone zone = go.AddComponent<InnZone>();
        zone.zoneId = id;
        zone.displayName = displayName;
        zone.grid = grid;
        zone.cameraOffset = CameraController.DefaultOffset;
        return zone;
    }

    public InnZone Find(InnZoneId id)
    {
        for (int i = 0; i < zones.Count; i++)
        {
            if (zones[i] != null && zones[i].zoneId == id)
            {
                return zones[i];
            }
        }

        return null;
    }

    public GridSystem GetGrid(InnZoneId id)
    {
        InnZone zone = Find(id);
        return zone != null && zone.grid != null ? zone.grid : hallGrid;
    }

    public GridSystem GetGrid(int zoneIndex)
    {
        return GetGrid((InnZoneId)zoneIndex);
    }

    /// <summary>
    /// 把环境风格同步给三区网格（决定 <see cref="InnReservedCells"/> 的固定占位表是否生效）。
    /// 由 <see cref="InnEnvironmentManager"/> 在实例化环境后调用：0 = 清风（无预留）/ 1 = 同福。
    /// </summary>
    public void SetReservedStyle(int style)
    {
        if (hallGrid != null)
        {
            hallGrid.reservedStyle = style;
        }

        for (int i = 0; i < zones.Count; i++)
        {
            if (zones[i] != null && zones[i].grid != null)
            {
                zones[i].grid.reservedStyle = style;
            }
        }
    }

    /// <summary>
    /// 切到指定区。已经在当前区时返回 false（不重复发事件、不重置相机）。
    /// focusCamera=false：只改当前可摆区（放置预览在 大堂/后院 之间静默切换用，不搬相机）。
    /// </summary>
    public bool Switch(InnZoneId id, bool focusCamera = true)
    {
        if (!built)
        {
            BuildZones();
        }

        InnZone target = Find(id);
        if (target == null || target == current)
        {
            return false;
        }

        current = target;

        // 切区前把手上正在拖的家具放回原位：拖拽中的网格是旧区的，跨区对不上
        FurniturePlacer placer = FindObjectOfType<FurniturePlacer>();
        if (placer != null)
        {
            placer.CancelActiveDrag();
        }

        // 只在运行中动场景相机：编辑器自检也会调 Switch，不能把开发中的场景机位改掉
        if (focusCamera && Application.isPlaying && Camera.main != null)
        {
            CameraController camera = Camera.main.GetComponent<CameraController>();
            if (camera != null)
            {
                camera.FocusZone(target);
            }
        }

        if (OnZoneChanged != null)
        {
            OnZoneChanged(target);
        }

        return true;
    }

    public bool Switch(int zoneIndex)
    {
        return Switch((InnZoneId)zoneIndex);
    }

    /// <summary>
    /// 屏幕射线落在哪一区哪一格（点选切区 / 放置预览共用）。
    /// 大堂与后院永远在场景里可点；二楼只在当前正在操作二楼时（已展开）可点，剖掉时不挡着点楼下。
    /// 返回 false 表示射线没落到任何一区的格子里（比如点到墙外）。
    /// </summary>
    public bool TryPickZoneCell(Ray ray, out InnZoneId zoneId, out Vector2Int cell)
    {
        zoneId = CurrentZoneId;
        cell = default;
        bool found = false;
        float best = float.MaxValue;
        bool upstairs = InnZones.IsSecondFloorShown((int)CurrentZoneId);

        for (int i = 0; i < zones.Count; i++)
        {
            InnZone zone = zones[i];
            if (zone == null || zone.grid == null)
            {
                continue;
            }

            if (zone.zoneId == InnZoneId.SecondFloor && !upstairs)
            {
                continue;
            }

            Plane plane = new Plane(Vector3.up, new Vector3(0f, zone.grid.BaseY, 0f));
            if (!plane.Raycast(ray, out float enter))
            {
                continue;
            }

            Vector3 point = ray.GetPoint(enter);
            Vector2Int picked = zone.grid.WorldToCell(point);
            if (picked.x < 0 || picked.x >= zone.grid.gridSize.x
                || picked.y < 0 || picked.y >= zone.grid.gridSize.y)
            {
                continue;
            }

            if (enter < best)
            {
                best = enter;
                found = true;
                zoneId = zone.zoneId;
                cell = picked;
            }
        }

        return found;
    }

    /// <summary>
    /// 解析场景主网格：有分区管理器时拿它的大堂网格，否则退回场景里唯一的 GridSystem。
    /// 老代码的 FindObjectOfType&lt;GridSystem&gt;() 在运行时可能摸到二楼/后院的网格，统一改走这里。
    /// </summary>
    public static GridSystem ResolveHallGrid()
    {
        if (Instance != null && Instance.HallGrid != null)
        {
            return Instance.HallGrid;
        }

        return FindObjectOfType<GridSystem>();
    }
}
