using UnityEngine;
//放置预览
public class PlacementPreview : MonoBehaviour
{
    public GameObject previewObject;      // 预览用的半透明物体
    public Material validPreviewMat;      // 绿色半透明
    public Material invalidPreviewMat;    // 红色半透明
    
    private FurnitureData pendingFurniture;
    [SerializeField] private GridSystem gridSystem;
    [SerializeField] private FurniturePlacer furniturePlacer;
    private bool isPlacing = false;
    private bool freePlacement = false;   // 委托奖励：免费落位，不扣银两

    /// <summary>落位成功（此时家具已经在场景里、钱也扣完）。委托奖励靠它清掉"待领"状态。</summary>
    public event System.Action<FurnitureData> Placed;

    /// <summary>玩家按 Esc 取消。奖励类家具不能就此丢掉，调用方应把奖励塞回队列。</summary>
    public event System.Action<FurnitureData> Cancelled;

    /// <summary>当前是否正在放置预览（委托板领奖前要检查，避免打断玩家手上的操作）。</summary>
    public bool IsPlacing => isPlacing;

    /// <summary>当前操作的分区（Phase 2：落位前校验家具能不能摆在这里）。</summary>
    private static int CurrentZoneIndex()
    {
        InnZoneManager zones = InnZoneManager.Instance;
        return zones != null ? (int)zones.CurrentZoneId : (int)InnZoneId.Hall;
    }
    
    void Start()
    {
        // 优先使用 Inspector 注入的引用；未分配时回退到场景主网格（大堂），兼容旧场景
        if (gridSystem == null)
        {
            gridSystem = InnZoneManager.ResolveHallGrid();
            if (gridSystem == null)
                Debug.LogWarning("[PlacementPreview] 未分配 GridSystem 引用，且场景中未找到。");
        }
    }

    /// <summary>当前操作分区的网格（切区后跟着换，预览才会落到本区地面高度上）。</summary>
    private GridSystem ResolveGrid()
    {
        if (furniturePlacer == null)
        {
            furniturePlacer = FindObjectOfType<FurniturePlacer>();
        }

        if (furniturePlacer != null)
        {
            GridSystem active = furniturePlacer.ActiveGrid;
            if (active != null)
            {
                return active;
            }
        }

        if (gridSystem == null)
        {
            gridSystem = InnZoneManager.ResolveHallGrid();
        }

        return gridSystem;
    }
    
    void Update()
    {
        if (!isPlacing) return;
        if (!GameInputGate.AllowsWorldInput) return;
        if (Camera.main == null) return;

        Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);

        // 同屏剖层后点哪区摆哪区：大堂 / 后院同屏，鼠标悬到哪一区（且这件家具允许摆那里）
        // 就把当前区静默切过去（不搬相机），预览 / 落位都按那一区的网格算。
        InnZoneManager zones = InnZoneManager.Instance;
        if (zones != null
            && zones.TryPickZoneCell(ray, out InnZoneId hoverZone, out _)
            && hoverZone != zones.CurrentZoneId
            && InnBuildRules.AllowedInZone(pendingFurniture, (int)hoverZone))
        {
            zones.Switch(hoverZone, false);
        }

        // 预览跟随鼠标（地面高度按当前分区，二楼是抬高的）
        GridSystem grid = ResolveGrid();
        if (grid == null)
        {
            return;
        }

        // 当前区不能摆这件家具：取消预览，委托奖励会由 Cancelled 回调塞回待领队列，不会丢
        int zone = CurrentZoneIndex();
        if (!InnBuildRules.AllowedInZone(pendingFurniture, zone))
        {
            FurnitureData blocked = pendingFurniture;
            CancelPlacement();
            UIToast.ShowWarning($"{blocked.furnitureName}不能摆在{InnZones.Label(zone)}，已放回");
            return;
        }

        Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, grid.BaseY, 0f));
        
        if (groundPlane.Raycast(ray, out float enter))
        {
            Vector3 targetPos = ray.GetPoint(enter);
            Vector3 snappedPos = grid.SnapToGrid(targetPos);
            previewObject.transform.position = snappedPos;
            
            // 获取家具占用的网格尺寸（考虑旋转后交换长宽，与落位 footprint 一致）
            Vector2Int gridSize = GridSystem.GetFootprint(pendingFurniture.GridSizeInt, previewObject.transform.eulerAngles.y);
            
            // 检查是否可放置
            bool isValid = grid.IsPositionAvailable(snappedPos, gridSize);
            SetPreviewMaterial(isValid);
            
            // 点击放置
            if (Input.GetMouseButtonDown(0) && isValid)
            {
                PlaceFurniture();
            }
            
            // 按Esc取消。Popup 的 Esc 关闭由 UIManager 自行处理；
            // 暂停类 Popup 打开时 AllowsWorldInput=false，本分支不会进入，Esc 优先级天然成立。
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                CancelPlacement();
            }
            
            // 按R旋转
            if (Input.GetKeyDown(KeyCode.R))
            {
                previewObject.transform.Rotate(0, 90, 0);
            }
        }
    }
    
    public void StartPlacement(FurnitureData furniture)
    {
        StartPlacement(furniture, false);
    }

    /// <summary>
    /// 开始放置。free = true 时落位不扣银两（委托奖励的免费家具）。
    /// 已经在放置中就先取消手上的，避免预览物体泄漏、pendingFurniture 被覆盖。
    /// </summary>
    public void StartPlacement(FurnitureData furniture, bool free)
    {
        if (furniture == null || furniture.prefab == null)
        {
            Debug.LogWarning("[PlacementPreview] 家具数据或预制体为空，无法进入放置");
            return;
        }

        if (isPlacing)
        {
            CancelPlacement();
        }

        // Phase 2：区域不对时先自动切到允许摆的分区（委托奖励可能给床/灶台，玩家这时可能在大堂）；
        // 没有分区管理器或切不过去就拒绝开始，不让玩家进入「怎么放都红」的预览
        // （同屏后页签/数字键已删：家具只许摆某一区时换区靠这里自动切 + 楼梯点击）
        int zone = CurrentZoneIndex();
        if (!InnBuildRules.AllowedInZone(furniture, zone))
        {
            int target = furniture.FirstAllowedZone();
            InnZoneManager zones = InnZoneManager.Instance;
            if (zones != null && target >= 0 && zones.Switch(target))
            {
                UIToast.Show($"「{furniture.furnitureName}」只能摆在{InnZones.Label(target)}，已切到{InnZones.Label(target)}", 3f);
            }
            else
            {
                string reason = $"「{furniture.furnitureName}」只能摆在 {furniture.AllowedZoneText()}";
                Debug.LogWarning("[PlacementPreview] " + reason);
                UIToast.ShowWarning(reason);
                return;
            }
        }

        pendingFurniture = furniture;
        freePlacement = free;
        previewObject = Instantiate(furniture.prefab);
        
        // 设置半透明材质
        Renderer[] renderers = previewObject.GetComponentsInChildren<Renderer>();
        foreach (Renderer renderer in renderers)
        {
            // 保存原始材质，以便之后恢复（可选）
            Material previewMat = new Material(validPreviewMat);
            renderer.material = previewMat;
        }
        
        isPlacing = true;
    }
    
    void PlaceFurniture()
    {
        if (pendingFurniture == null)
        {
            CancelPlacement();
            return;
        }

        if (furniturePlacer == null)
        {
            furniturePlacer = FindObjectOfType<FurniturePlacer>();
        }
        if (furniturePlacer == null)
        {
            Debug.LogError("找不到 FurniturePlacer 组件！");
            return;
        }

        int price = freePlacement ? 0 : pendingFurniture.price;
        PlayerWallet wallet = PlayerWallet.Instance;

        // 银两只在落位成功后扣：Esc 取消或落位失败都不产生支出。
        if (price > 0 && (wallet == null || wallet.Silver < price))
        {
            Debug.Log("银两不足，无法放置");
            return;
        }

        // 传入预览当前旋转，确保落位 footprint 与预览校验一致。
        // price 一并带进历史记录：撤销这次购买要把钱退回来
        if (!furniturePlacer.AddFurniture(pendingFurniture, previewObject.transform.position, previewObject.transform.eulerAngles.y, price))
        {
            return; // 位置被占用：保留预览，不扣款
        }

        if (price > 0)
        {
            wallet.TrySpend(price);
        }

        FurnitureData placed = pendingFurniture;
        bool wasFree = freePlacement;

        Destroy(previewObject);
        previewObject = null;
        isPlacing = false;
        freePlacement = false;
        pendingFurniture = null;

        if (wasFree)
        {
            Debug.Log($"[PlacementPreview] 委托奖励已落位（未扣款）：{placed.furnitureId}");
        }

        Placed?.Invoke(placed);
    }
    
    void CancelPlacement()
    {
        FurnitureData cancelled = pendingFurniture;
        if (previewObject != null)
        {
            Destroy(previewObject);
        }
        previewObject = null;
        isPlacing = false;
        freePlacement = false;
        pendingFurniture = null;

        if (cancelled != null)
        {
            Cancelled?.Invoke(cancelled);
        }
    }
    
    void SetPreviewMaterial(bool isValid)
    {
        Material targetMat = isValid ? validPreviewMat : invalidPreviewMat;
        Renderer[] renderers = previewObject.GetComponentsInChildren<Renderer>();
        foreach (Renderer renderer in renderers)
        {
            renderer.material = targetMat;
        }
    }
}