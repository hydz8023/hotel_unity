using System.Collections;
using UnityEngine;

/// <summary>
/// 环境动态加载器：StartScene 里不再静态摆放客栈外观，进入游戏（HUD 打开）后才按
/// <see cref="InnEnvironmentCatalog"/> 把默认环境实例化出来；之后可用 <see cref="Switch"/> 切换环境。
///
/// 约定：
/// - 环境本体是 `Assets/Prefabs/Environments/` 下的预制体，根节点带 <see cref="InnShell"/>；
/// - 预制体不能持有 StartScene 的 GridSystem 引用，实例化后由本组件把场景里的 GridSystem 注入给每个 InnShell；
/// - 目录或 id 找不到只告警并保留当前环境，不打断玩法。
/// </summary>
public class InnEnvironmentManager : MonoBehaviour
{
    public const string CatalogResourcePath = "InnEnvironmentCatalog";

    public static InnEnvironmentManager Instance { get; private set; }

    [Header("依赖（留空自动查找 / 从 Resources 读）")]
    [SerializeField] private GridSystem gridSystem;
    [SerializeField] private InnEnvironmentCatalog catalog;

    [Header("挂载点（留空则放到场景根节点）")]
    [SerializeField] private Transform environmentRoot;

    private GameObject current;
    private string currentId = string.Empty;
    private InnZoneManager zones;

    private const string HallShellName = "Shell";
    private const string SecondFloorName = "SecondFloor";
    private const string CourtyardName = "Courtyard";

    public GameObject Current => current;
    public string CurrentId => currentId;
    public bool IsLoaded => current != null;
    public InnEnvironmentCatalog Catalog => catalog;

    /// <summary>环境切换/首次加载完成时触发，参数是目录里的环境 id。</summary>
    public event System.Action<string> OnEnvironmentShown;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        EnsureCatalog();

        if (gridSystem == null)
        {
            gridSystem = InnZoneManager.ResolveHallGrid();
        }

        zones = InnZoneManager.Instance;
        if (zones == null)
        {
            zones = FindObjectOfType<InnZoneManager>();
        }
        if (zones != null)
        {
            zones.OnZoneChanged += HandleZoneChanged;
        }
    }

    private IEnumerator Start()
    {
        // 和 InnDirector 同一条口径：主界面还开着不加载，等「开始经营」打开 HUD 后再添加环境
        while (UIManager.Instance == null || !UIManager.Instance.IsOpen<HUDPanel>())
        {
            yield return null;
        }

        if (!IsLoaded && string.IsNullOrEmpty(currentId))
        {
            ShowDefault();
        }
    }

    private void OnDestroy()
    {
        if (zones != null)
        {
            zones.OnZoneChanged -= HandleZoneChanged;
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>切区后刷新剖层显隐（大堂 + 后院始终在场；二楼只在操作二楼时展开）。</summary>
    private void HandleZoneChanged(InnZone zone)
    {
        ApplyZoneVisibility();
    }

    /// <summary>
    /// 同屏剖层显隐：大堂与后院是同一层，永远同时显示且相连（不再按区隐藏）；
    /// 二楼叠在大堂上方（楼板会盖住大堂），只在当前操作二楼时展开，其余时候收掉。
    /// </summary>
    public void ApplyZoneVisibility()
    {
        if (current == null)
        {
            return;
        }

        InnZoneId active = zones != null ? zones.CurrentZoneId : InnZoneId.Hall;
        bool upstairs = InnZones.IsSecondFloorShown((int)active);
        SetShellActive(HallShellName, true);
        SetShellActive(CourtyardName, true);
        SetShellActive(SecondFloorName, upstairs);
    }

    private void SetShellActive(string zoneRootName, bool active)
    {
        Transform root = current.transform.Find(zoneRootName);
        if (root == null)
        {
            return;
        }

        Transform shell = root.name == HallShellName ? root : root.Find(HallShellName);
        if (shell != null)
        {
            shell.gameObject.SetActive(active);
        }
    }

    /// <summary>加载目录里配置的默认环境。</summary>
    public bool ShowDefault()
    {
        if (!EnsureCatalog())
        {
            return false;
        }

        string id = catalog.ResolveDefaultId();
        if (string.IsNullOrEmpty(id))
        {
            Debug.LogWarning("[InnEnvironmentManager] 环境目录为空，未添加任何环境。");
            return false;
        }

        return Show(id);
    }

    /// <summary>
    /// 切到指定环境。已经在场时直接返回 true（不重建整座建筑，避免白销毁 150+ 个对象）；
    /// 要强制重建请直接调 <see cref="Show"/>。
    /// </summary>
    public bool Switch(string id)
    {
        if (current != null && currentId == id)
        {
            return true;
        }

        return Show(id);
    }

    /// <summary>按 id 重新实例化环境（先撤旧再建新）。id 不存在或预制体为空时只告警，原环境保持不动。</summary>
    public bool Show(string id)
    {
        if (!EnsureCatalog())
        {
            return false;
        }

        InnEnvironmentCatalog.Entry entry = catalog.Find(id);
        if (entry == null || entry.prefab == null)
        {
            Debug.LogWarning($"[InnEnvironmentManager] 环境目录里没有可用环境：{id}");
            return false;
        }

        Despawn();

        GameObject instance = environmentRoot != null
            ? Instantiate(entry.prefab, environmentRoot, false)
            : Instantiate(entry.prefab);
        instance.name = entry.prefab.name;

        if (gridSystem == null)
        {
            gridSystem = InnZoneManager.ResolveHallGrid();
        }

        if (zones == null)
        {
            zones = InnZoneManager.Instance;
        }

        InnShell[] shells = instance.GetComponentsInChildren<InnShell>(true);
        for (int i = 0; i < shells.Length; i++)
        {
            shells[i].BindGrid(GridForZone(shells[i].ZoneIndex));
        }

        current = instance;
        currentId = entry.id;

        // 风格 → 三区网格的固定占位表（同福：楼梯 / 井 / 灶棚等预留格不可摆家具）
        if (zones != null)
        {
            zones.SetReservedStyle(entry.style);
        }
        else if (gridSystem != null)
        {
            gridSystem.reservedStyle = entry.style;
        }

        ApplyZoneVisibility();

        if (OnEnvironmentShown != null)
        {
            OnEnvironmentShown(currentId);
        }

        return true;
    }

    private void Despawn()
    {
        if (current != null)
        {
            // 先隐藏再 Destroy：Destroy 延迟到帧末，切换主题时不能新旧两座建筑同屏叠一帧
            current.SetActive(false);
            Destroy(current);
        }

        current = null;
        currentId = string.Empty;
    }

    /// <summary>分区建筑壳用哪份网格：大堂用主网格，二楼/后院用 <see cref="InnZoneManager"/> 建的对应网格；没有管理器时退回主网格。</summary>
    private GridSystem GridForZone(int zoneIndex)
    {
        if (zones == null)
        {
            return gridSystem;
        }

        GridSystem grid = zones.GetGrid(zoneIndex);
        return grid != null ? grid : gridSystem;
    }

    private bool EnsureCatalog()
    {
        if (catalog == null)
        {
            catalog = Resources.Load<InnEnvironmentCatalog>(CatalogResourcePath);
        }

        if (catalog == null)
        {
            Debug.LogWarning($"[InnEnvironmentManager] 未找到 Resources/{CatalogResourcePath}.asset，环境无法加载。");
            return false;
        }

        return true;
    }
}
