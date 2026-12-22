using UnityEngine;

/// <summary>
/// 扩建：付银两把客栈网格向外扩（X/Z 各 +expandStep 格）。
/// 网格左下角世界坐标保持不变，已放置家具、入口格、客人路径都不需要迁移。
/// 网格尺寸随布局一起存档，重开读档后仍保留。
/// </summary>
public class InnExpansion : MonoBehaviour
{
    public static InnExpansion Instance { get; private set; }

    [Header("场景引用（留空自动查找）")]
    [SerializeField] private GridSystem gridSystem;
    [SerializeField] private FurniturePlacer furniturePlacer;
    [SerializeField] private InnConfig config;

    /// <summary>当前网格尺寸（宽 × 深，单位格）。</summary>
    public Vector2Int CurrentSize =>
        gridSystem != null ? gridSystem.gridSize : (config != null ? config.gridSize : Vector2Int.zero);

    /// <summary>可扩建的总次数（0 表示不再允许扩建）。</summary>
    public int MaxTimes => config != null ? Mathf.Max(0, config.expandMaxTimes) : 0;

    /// <summary>
    /// 已扩建次数：由当前尺寸与基准尺寸反推，不额外存字段。
    /// 这样读档恢复了 gridSize 后，价格会自然接上，不会重置回首扩价。
    /// </summary>
    public int ExpandCount
    {
        get
        {
            if (gridSystem == null || config == null)
            {
                return 0;
            }

            int step = Mathf.Max(1, config.expandStep);
            int dx = (gridSystem.gridSize.x - config.gridSize.x) / step;
            int dz = (gridSystem.gridSize.y - config.gridSize.y) / step;
            return Mathf.Max(0, Mathf.Max(dx, dz));
        }
    }

    public bool IsMaxed => ExpandCount >= MaxTimes;

    /// <summary>下一次扩建的价格（每扩一次涨 expandCostGrowth）。</summary>
    public int NextCost =>
        config == null ? 0 : Mathf.Max(0, config.expandCost + ExpandCount * config.expandCostGrowth);

    public bool CanExpand => gridSystem != null && !IsMaxed;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;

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

    /// <summary>
    /// 尝试扩建一格区域。成功返回 true 并立即存档；失败返回 false 且不扣款。
    /// </summary>
    public bool TryExpand(out string message)
    {
        if (gridSystem == null)
        {
            message = "扩建失败：未找到 GridSystem";
            return false;
        }

        if (config == null)
        {
            message = "扩建失败：未找到 InnConfig";
            return false;
        }

        if (IsMaxed)
        {
            message = $"客栈已到扩建上限（{CurrentSize.x}×{CurrentSize.y}）";
            return false;
        }

        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet == null)
        {
            message = "扩建失败：未找到 PlayerWallet";
            return false;
        }

        int cost = NextCost;
        if (wallet.Silver < cost)
        {
            message = $"银两不足：扩建需 {cost}，现有 {wallet.Silver}";
            return false;
        }

        // 先扣款再扩；TrySpend 已校验余额，这里失败只可能是并发扣款
        if (!wallet.TrySpend(cost))
        {
            message = $"银两不足：扩建需 {cost}";
            return false;
        }

        Vector2Int before = gridSystem.gridSize;
        int step = Mathf.Max(1, config.expandStep);
        gridSystem.Expand(step, step);

        // 网格尺寸属于布局的一部分，立刻落盘，避免下次买家具前的存档把尺寸写回旧值
        if (furniturePlacer != null)
        {
            furniturePlacer.SaveAllFurniture();
        }

        message = $"扩建完成 {before.x}×{before.y} → {gridSystem.gridSize.x}×{gridSystem.gridSize.y}，花费 {cost}";
        return true;
    }
}
