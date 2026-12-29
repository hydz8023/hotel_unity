using UnityEngine;

/// <summary>
/// 扩建（Phase 6 起按区）：付银两把**当前分区**的网格向外扩（X/Z 各 +expandStep 格）。
///
/// - 每区各有基准尺寸与次数上限：大堂 9×9→11×11、二楼 9×9→11×11、后院 5×5→7×7，各 2 次（<see cref="InnConfig.expandMaxTimes"/>）；
/// - 价格按**三区累计**扩建次数递增（expandCost + 次数 × expandCostGrowth），越往后每扩一格越贵；
/// - 网格左下角世界坐标保持不变，已放置家具、入口格、客人路径都不需要迁移；
/// - 网格尺寸随布局一起存档（三区各自一份，见 <see cref="InnLayoutData"/>），重开读档后仍保留；
/// - 每次扩建给当日客流加成（<see cref="InnConfig.expandGuestBonus"/>），所以扩地不只为放家具。
///
/// 数量口径：<see cref="ExpandCount"/> 是**三区累计**（升级门槛 / 委托 / 成就按它算），
/// <see cref="ZoneExpandCount"/> 是某一区自己的次数，HUD 的按钮与「已满」看当前区。
/// </summary>
public class InnExpansion : MonoBehaviour
{
    public static InnExpansion Instance { get; private set; }

    [Header("场景引用（留空自动查找）")]
    [SerializeField] private GridSystem gridSystem;
    [SerializeField] private FurniturePlacer furniturePlacer;
    [SerializeField] private InnConfig config;
    [Tooltip("分区管理器（留空取 InnZoneManager.Instance）；显式引用留给编辑器自检注入")]
    [SerializeField] private InnZoneManager zoneManager;
    [Tooltip("钱包（留空取 PlayerWallet.Instance）；显式引用留给编辑器自检注入")]
    [SerializeField] private PlayerWallet wallet;

    private static readonly Vector2Int FallbackHallSize = new Vector2Int(9, 9);
    private static readonly Vector2Int FallbackSideSize = new Vector2Int(5, 5);
    private static readonly Vector2Int FallbackSecondSize = new Vector2Int(9, 9);

    /// <summary>当前操作分区（没有分区管理器时按大堂算）。HUD 等外部调用用这个静态入口。</summary>
    public static InnZoneId CurrentZone
    {
        get
        {
            InnZoneManager zones = InnZoneManager.Instance;
            return zones != null ? zones.CurrentZoneId : InnZoneId.Hall;
        }
    }

    /// <summary>本实例看到的当前分区（优先用注入的分区管理器，编辑器自检里 Instance 为空也能测）。</summary>
    public InnZoneId CurrentZoneId
    {
        get
        {
            InnZoneManager zones = ResolveZones();
            return zones != null ? zones.CurrentZoneId : InnZoneId.Hall;
        }
    }

    private InnZoneManager ResolveZones()
    {
        return zoneManager != null ? zoneManager : InnZoneManager.Instance;
    }

    private PlayerWallet ResolveWallet()
    {
        return wallet != null ? wallet : PlayerWallet.Instance;
    }

    /// <summary>当前操作分区的网格尺寸（宽 × 深，单位格）。</summary>
    public Vector2Int CurrentSize
    {
        get
        {
            GridSystem grid = FindZoneGrid(CurrentZoneId);
            return grid != null ? grid.gridSize : BaseSize(CurrentZoneId);
        }
    }

    /// <summary>该区基准尺寸（未扩建时的初建尺寸）：大堂 9×9、二楼 9×9、后院 5×5。</summary>
    public Vector2Int BaseSize(InnZoneId zone)
    {
        InnConfig cfg = EnsureConfig();
        if (cfg == null)
        {
            if (zone == InnZoneId.Hall) return FallbackHallSize;
            return zone == InnZoneId.SecondFloor ? FallbackSecondSize : FallbackSideSize;
        }

        switch (zone)
        {
            case InnZoneId.SecondFloor: return cfg.secondFloorGridSize;
            case InnZoneId.Courtyard: return cfg.courtyardGridSize;
            default: return cfg.gridSize;
        }
    }

    /// <summary>每个区各自可扩建的总次数（0 表示不再允许扩建）。</summary>
    public int MaxTimes
    {
        get
        {
            InnConfig cfg = EnsureConfig();
            return cfg != null ? Mathf.Max(0, cfg.expandMaxTimes) : 0;
        }
    }

    /// <summary>某一区已经扩建了几次：由当前尺寸与基准尺寸反推，不额外存字段。</summary>
    public int ZoneExpandCount(InnZoneId zone)
    {
        GridSystem grid = FindZoneGrid(zone);
        InnConfig cfg = EnsureConfig();
        if (grid == null || cfg == null)
        {
            return 0;
        }

        Vector2Int baseSize = BaseSize(zone);
        int step = Mathf.Max(1, cfg.expandStep);
        int dx = (grid.gridSize.x - baseSize.x) / step;
        int dz = (grid.gridSize.y - baseSize.y) / step;
        return Mathf.Max(0, Mathf.Max(dx, dz));
    }

    /// <summary>
    /// 三区累计扩建次数（升级门槛 / 委托 / 成就 / 客流加成都按这个数）。
    /// 读档恢复了各区的 gridSize 后，次数与价格会自然接上，不会重置回首扩价。
    /// </summary>
    public int ExpandCount
    {
        get
        {
            int total = 0;
            for (int z = 0; z < InnZones.Count; z++)
            {
                total += ZoneExpandCount((InnZoneId)z);
            }

            return total;
        }
    }

    /// <summary>当前区是否已到该区上限。</summary>
    public bool IsMaxed => ZoneExpandCount(CurrentZoneId) >= MaxTimes;

    /// <summary>某一区是否已到上限。</summary>
    public bool IsZoneMaxed(InnZoneId zone)
    {
        return ZoneExpandCount(zone) >= MaxTimes;
    }

    /// <summary>下一次扩建的价格（三区累计每扩一次涨 expandCostGrowth）。</summary>
    public int NextCost
    {
        get
        {
            InnConfig cfg = EnsureConfig();
            return cfg == null ? 0 : Mathf.Max(0, cfg.expandCost + ExpandCount * cfg.expandCostGrowth);
        }
    }

    public bool CanExpand => FindZoneGrid(CurrentZoneId) != null && !IsMaxed;

    /// <summary>某个分区的网格：优先用 <see cref="InnZoneManager"/> 建的对应分区；没有分区管理器时只有大堂能退回主网格。</summary>
    public GridSystem FindZoneGrid(InnZoneId zone)
    {
        InnZoneManager zones = ResolveZones();
        if (zones != null)
        {
            GridSystem grid = zones.GetGrid(zone);
            if (grid != null)
            {
                return grid;
            }
        }

        if (zone != InnZoneId.Hall)
        {
            return null;
        }

        if (gridSystem == null)
        {
            gridSystem = InnZoneManager.ResolveHallGrid();
        }

        return gridSystem;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        EnsureConfig();
    }

    private void Start()
    {
        if (furniturePlacer == null)
        {
            furniturePlacer = FindObjectOfType<FurniturePlacer>();
        }

        if (gridSystem == null && furniturePlacer != null)
        {
            gridSystem = furniturePlacer.gridSystem;
        }

        if (gridSystem == null)
        {
            gridSystem = InnZoneManager.ResolveHallGrid();
        }

        if (gridSystem == null)
        {
            Debug.LogWarning("[InnExpansion] 场景缺少 GridSystem，扩建将不可用。");
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private InnConfig EnsureConfig()
    {
        if (config == null)
        {
            config = Resources.Load<InnConfig>("InnConfig");
        }

        if (config == null)
        {
            // 没跑过「客栈/生成客人数据」菜单时的兜底，数值与 doc/demo_tuning.csv 一致
            config = ScriptableObject.CreateInstance<InnConfig>();
            config.name = "InnConfig(内置默认)";
        }

        return config;
    }

    /// <summary>扩建**当前分区**一格区域。成功返回 true 并立即存档；失败返回 false 且不扣款。</summary>
    public bool TryExpand(out string message)
    {
        return TryExpand(CurrentZoneId, out message);
    }

    /// <summary>
    /// 尝试扩建指定分区。成功返回 true 并立即存档；失败返回 false 且不扣款。
    /// </summary>
    public bool TryExpand(InnZoneId zone, out string message)
    {
        GridSystem grid = FindZoneGrid(zone);
        if (grid == null)
        {
            message = $"扩建失败：未找到{InnZones.Label(zone)}的 GridSystem";
            return false;
        }

        InnConfig cfg = EnsureConfig();
        if (cfg == null)
        {
            message = "扩建失败：未找到 InnConfig";
            return false;
        }

        string label = InnZones.Label(zone);
        if (IsZoneMaxed(zone))
        {
            message = $"{label}已到扩建上限（{grid.gridSize.x}×{grid.gridSize.y}）";
            return false;
        }

        PlayerWallet payer = ResolveWallet();
        if (payer == null)
        {
            message = "扩建失败：未找到 PlayerWallet";
            return false;
        }

        int cost = NextCost;
        if (payer.Silver < cost)
        {
            message = $"银两不足：扩建需 {cost}，现有 {payer.Silver}";
            return false;
        }

        // 先扣款再扩；TrySpend 已校验余额，这里失败只可能是并发扣款
        if (!payer.TrySpend(cost))
        {
            message = $"银两不足：扩建需 {cost}";
            return false;
        }

        Vector2Int before = grid.gridSize;
        int step = Mathf.Max(1, cfg.expandStep);
        grid.Expand(step, step);

        // 网格尺寸属于布局的一部分，立刻落盘，避免下次买家具前的存档把尺寸写回旧值
        if (furniturePlacer != null)
        {
            furniturePlacer.SaveAllFurniture();
        }

        message = $"{label}扩建完成 {before.x}×{before.y} → {grid.gridSize.x}×{grid.gridSize.y}，花费 {cost}";
        return true;
    }
}
