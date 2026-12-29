using UnityEngine;
using UnityEngine.EventSystems;
using System.Collections.Generic;
//家具放置核心
public class FurniturePlacer : MonoBehaviour
{
    [Header("组件引用")]
    public GridSystem gridSystem;
    public LayerMask furnitureLayer;
    
    [Header("视觉反馈")]
    public Material validMaterial;   // 绿色（可放置）
    public Material invalidMaterial; // 红色（不可放置）
    public Material normalMaterial;  // 正常材质

    [Header("存档")]
    [Tooltip("布局变更后延迟多久落盘（秒）。连续拖放会合并成一次写入，0 表示每次变更立即写。")]
    public float saveDebounceSeconds = 0.5f;

    [Tooltip("用于校验存档里的网格尺寸是否合理；留空则从 Resources/InnConfig 读取")]
    public InnConfig config;
    
    private GameObject currentDraggingFurniture;
    private FurnitureData currentFurnitureData;
    private Vector3 originalPosition;
    private Quaternion originalRotation;
    private Vector2Int originalFootprint;   // 抬起时的原 footprint，拖动期校验收作「自己那块」
    private bool isDragging = false;
    private List<GameObject> placedFurnitures = new List<GameObject>();
    private GridSystem dragGrid;            // 当前拖动家具所在分区的网格（大堂以外区域不共用主网格）
    private int dragZone = 0;
    private InnZoneManager zoneManager;     // 切区时刷新家具显隐（同屏剖层：二楼家具随二楼一起收放）

    // 撤销/重做：只认布局快照，见 InnLayoutHistory 的说明
    private readonly LayoutHistory history = new LayoutHistory();
    private List<PlacedFurniture> dragStartLayout;   // 本次拖拽开始前的快照，松手时配对成一条记录
    private FurnitureDatabase database;

    /// <summary>撤销栈（只读视图）。自检与调试菜单用它看步数。</summary>
    public LayoutHistory History => history;

    // 重建占用表时的复用缓冲，避免每帧拖动都 new List
    private readonly List<GridOccupancy> occupancyBuffer = new List<GridOccupancy>();

    // 拖拽染色用的逐渲染器覆盖（见 SetMaterial 的说明）：复用同一个 block，别每帧 new
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private MaterialPropertyBlock tintBlock;

    // 布局自身重叠的告警只报一次，避免每次落位刷屏
    private bool conflictReported;

    private bool layoutDirty;
    private float layoutDirtyAt;
    
    // 事件：当家具放置/移动时触发
    public System.Action OnFurniturePlaced;

    /// <summary>
    /// 当前已放置的家具对象（只读视图，调用方不要修改集合）。
    /// 供经营系统查询布置状态，如 InnDirector 组装需求判定快照。
    /// 包含所有分区；需要分区的调用方自己读 FurnitureItem.zone。
    /// </summary>
    public IReadOnlyList<GameObject> PlacedObjects => placedFurnitures;

    /// <summary>是否正拖着家具（切区前用它决定要不要先把家具放回原位）。</summary>
    public bool IsDragging => isDragging;

    /// <summary>当前正在操作的分区索引（InnZoneId 整数值；没有分区管理器时就是 0 = 大堂）。</summary>
    public int CurrentZoneIndex
    {
        get
        {
            InnZoneManager zones = InnZoneManager.Instance;
            return zones != null ? (int)zones.CurrentZoneId : 0;
        }
    }

    /// <summary>当前正在操作分区的网格；没有分区管理器时退回序列化的主网格（大堂）。</summary>
    public GridSystem ActiveGrid
    {
        get
        {
            InnZoneManager zones = InnZoneManager.Instance;
            if (zones != null && zones.CurrentGrid != null)
            {
                return zones.CurrentGrid;
            }

            if (gridSystem == null)
            {
                gridSystem = InnZoneManager.ResolveHallGrid();
            }

            return gridSystem;
        }
    }

    /// <summary>某个分区的网格（0 大堂 / 1 二楼 / 2 后院）。</summary>
    public static GridSystem GridForZone(int zone)
    {
        InnZoneManager zones = InnZoneManager.Instance;
        if (zones != null)
        {
            return zones.GetGrid(zone);
        }

        return InnZoneManager.ResolveHallGrid();
    }

    private static int NormalizeZone(int zone)
    {
        return zone >= 0 && zone <= (int)InnZoneId.Courtyard ? zone : 0;
    }

    /// <summary>这件家具是不是住宿类（床）。v13 读档迁移用它挑出要搬上二楼的旧床。</summary>
    private static bool IsLodging(FurnitureData data)
    {
        if (data == null || data.providesTags == null)
        {
            return false;
        }

        for (int i = 0; i < data.providesTags.Count; i++)
        {
            if (data.providesTags[i] == FurnitureTag.Lodging)
            {
                return true;
            }
        }

        return false;
    }
    
    void Start()
    {
        zoneManager = InnZoneManager.Instance != null ? InnZoneManager.Instance : FindObjectOfType<InnZoneManager>();
        if (zoneManager != null)
        {
            zoneManager.OnZoneChanged -= HandleZoneChanged;
            zoneManager.OnZoneChanged += HandleZoneChanged;
        }

        RefreshZoneVisibility();
    }

    void HandleZoneChanged(InnZone zone)
    {
        RefreshZoneVisibility();
    }

    /// <summary>
    /// 同屏剖层：大堂与后院的家具永远显示（同层、同屏）；二楼家具随二楼一起展开/收掉
    /// （二楼叠在大堂正上方，不隐藏会看见家具悬在大堂半空）。
    /// 隐藏只关对象显隐，家具仍在 placedFurnitures 里，占用表 / 存档 / 经营快照照常读得到。
    /// </summary>
    public void RefreshZoneVisibility()
    {
        bool upstairs = InnZones.IsSecondFloorShown(CurrentZoneIndex);
        for (int i = 0; i < placedFurnitures.Count; i++)
        {
            GameObject furniture = placedFurnitures[i];
            if (furniture == null)
            {
                continue;
            }

            FurnitureItem item = furniture.GetComponent<FurnitureItem>();
            int zone = item != null ? NormalizeZone(item.zone) : 0;
            bool show = zone != (int)InnZoneId.SecondFloor || upstairs;
            if (furniture.activeSelf != show)
            {
                furniture.SetActive(show);
            }
        }
    }

    void Update()
    {
        // 落盘不依赖输入门禁：弹窗暂停时也应把挂起的变更写完
        FlushLayoutIfDirty();

        if (!GameInputGate.AllowsWorldInput)
        {
            return;
        }

        HandleMouseInput();
    }

    void OnDisable()
    {
        FlushLayoutIfDirty(true);

        if (zoneManager != null)
        {
            zoneManager.OnZoneChanged -= HandleZoneChanged;
            zoneManager = null;
        }
    }

    void OnEnable()
    {
        if (zoneManager == null)
        {
            zoneManager = InnZoneManager.Instance != null ? InnZoneManager.Instance : FindObjectOfType<InnZoneManager>();
            if (zoneManager != null)
            {
                zoneManager.OnZoneChanged -= HandleZoneChanged;
                zoneManager.OnZoneChanged += HandleZoneChanged;
            }
        }
    }

    void OnApplicationQuit()
    {
        FlushLayoutIfDirty(true);
    }
    
    void HandleMouseInput()
    {
        // HUD 常驻在屏幕上且不是暂停面板，点在 UI 上时不能穿透去选中/拖动世界里的家具
        if (Input.GetMouseButtonDown(0)
            && EventSystem.current != null
            && EventSystem.current.IsPointerOverGameObject())
        {
            return;
        }

        if (Input.GetMouseButtonDown(0))
        {
            // 点中家具就拖它（跨区会自动切过去）；点空地则按落点自动切当前区 / 点楼梯上下楼
            if (!TrySelectFurniture())
            {
                HandleGroundClick();
            }
        }
        else if (Input.GetMouseButton(0) && isDragging)
        {
            DragFurniture();
        }
        else if (Input.GetMouseButtonUp(0) && isDragging)
        {
            StopDragging();
        }
        
        // 旋转家具（拖拽时按R键）
        if (isDragging && Input.GetKeyDown(KeyCode.R))
        {
            RotateFurniture();
        }
        
        // 取消放置（按Esc）。Popup 的 Esc 关闭由 UIManager 自行处理；
        // 暂停类 Popup 打开时 AllowsWorldInput=false，本分支不会进入，Esc 优先级天然成立。
        if (isDragging && Input.GetKeyDown(KeyCode.Escape))
        {
            CancelDragging();
        }
        
        // 删除家具（拖拽时按 Delete/Backspace）
        if (isDragging && (Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace)))
        {
            DeleteDraggingFurniture();
        }

        // 撤销 / 重做（Ctrl+Z / Ctrl+Y）。拖动过程中不响应：手上正拿着一件家具时
        // 整盘替换布局会把 currentDraggingFurniture 变成已销毁对象，直接炸。
        if (!isDragging)
        {
            HandleHistoryKeys();
        }
    }

    private void HandleHistoryKeys()
    {
        bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        if (!ctrl)
        {
            return;
        }

        if (Input.GetKeyDown(KeyCode.Z))
        {
            UndoLayout();
        }
        else if (Input.GetKeyDown(KeyCode.Y))
        {
            RedoLayout();
        }
    }
    
    /// <summary>
    /// 点空地：按落点自动切当前可摆区（大堂 / 后院同屏，点哪区就是哪区）；
    /// 点楼梯格 = 上二楼 / 从二楼楼梯口回大堂。放置预览进行中交给 PlacementPreview 处理，不在这里切。
    /// </summary>
    void HandleGroundClick()
    {
        if (Camera.main == null)
        {
            return;
        }

        PlacementPreview preview = FindObjectOfType<PlacementPreview>();
        if (preview != null && preview.IsPlacing)
        {
            return;
        }

        InnZoneManager zones = InnZoneManager.Instance;
        if (zones == null || !zones.TryPickZoneCell(Camera.main.ScreenPointToRay(Input.mousePosition),
                out InnZoneId zoneId, out Vector2Int cell))
        {
            return;
        }

        if (InnStairs.IsStairCell(zoneId, cell))
        {
            InnZoneId dest = zoneId == InnZoneId.SecondFloor ? InnZoneId.Hall : InnZoneId.SecondFloor;
            if (zones.Switch(dest))
            {
                UIToast.Show(dest == InnZoneId.SecondFloor ? "上二楼" : "回大堂", 1.5f);
            }
            return;
        }

        if (zoneId != zones.CurrentZoneId)
        {
            zones.Switch(zoneId);
        }
    }

    /// <summary>
    /// 选中家具；返回 true 表示点中了家具（已进入拖拽/选中）。
    /// 跨区（大堂 ↔ 后院同屏）点中家具会自动把当前区切过去，不再拦着不让点。
    /// </summary>
    bool TrySelectFurniture()
    {
        if (Camera.main == null)
        {
            return false;
        }

        Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
        RaycastHit hit;
        
        if (Physics.Raycast(ray, out hit, 100, furnitureLayer, QueryTriggerInteraction.Ignore))
        {
            // Collider 位于子物体（如 Mesh）上，而 FurnitureItem 由运行时 AddComponent 挂在根物体上。
            // 用 GetComponentInParent 从命中点向上找到根物体上的家具组件。
            FurnitureItem furnitureItem = hit.collider.GetComponentInParent<FurnitureItem>();
            if (furnitureItem != null)
            {
                dragZone = NormalizeZone(furnitureItem.zone);
                InnZoneManager zones = InnZoneManager.Instance;
                if (zones != null && dragZone != (int)zones.CurrentZoneId)
                {
                    zones.Switch((InnZoneId)dragZone);
                }

                dragGrid = GridForZone(dragZone);
                if (dragGrid == null)
                {
                    return false;
                }

                currentDraggingFurniture = furnitureItem.gameObject;
                currentFurnitureData = furnitureItem.furnitureData;
                originalPosition = currentDraggingFurniture.transform.position;
                originalRotation = currentDraggingFurniture.transform.rotation;
                originalFootprint = GridSystem.GetFootprint(currentFurnitureData.GridSizeInt, originalRotation.eulerAngles.y);

                // 抬起前拍一份快照：这次拖动最后可能变成一条撤销记录，
                // 也可能被 Esc / 非法落位取消 —— 取消时直接丢弃即可，不产生空记录
                dragStartLayout = CaptureLayout();

                // 占用表保持「抬起前」的状态不动。拖动期间的校验把原位置这块当成空闲（见 DragFurniture），
                // 因此取消/落位失败都不需要回写占用，也就没有「忘记配对释放」这类问题。
                isDragging = true;
                SetMaterial(currentDraggingFurniture, validMaterial);

                // 家具动起来的那一刻就把它的 NavMesh 洞关掉：carveOnlyStationary 在物体移动期间
                // 不会更新洞的位置，不关的话客人/跑堂会从家具"将要"占的地方穿过去
                InnObstacle.SetCarving(currentDraggingFurniture, false);
                return true;
            }
        }

        return false;
    }
    
    /// <summary>
    /// 拖拽家具
    /// </summary>
    void DragFurniture()
    {
        if (dragGrid == null)
        {
            dragGrid = GridForZone(dragZone);
            if (dragGrid == null)
            {
                return;
            }
        }

        Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
        Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, dragGrid.BaseY, 0f));
        
        if (groundPlane.Raycast(ray, out float enter))
        {
            Vector3 targetPos = ray.GetPoint(enter);
            Vector3 snappedPos = dragGrid.SnapToGrid(targetPos);
            
            // 检查位置是否可用（按当前旋转计算 footprint，自己抬起的原格子视为空闲）
            bool isValid = dragGrid.IsPositionAvailable(
                snappedPos,
                GridSystem.GetFootprint(currentFurnitureData.GridSizeInt, currentDraggingFurniture.transform.eulerAngles.y),
                originalPosition,
                originalFootprint);
            
            // 更新视觉反馈
            SetMaterial(currentDraggingFurniture, isValid ? validMaterial : invalidMaterial);
            
            // 移动家具
            currentDraggingFurniture.transform.position = snappedPos;
        }
    }
    
    /// <summary>
    /// 停止拖拽（放置）
    /// </summary>
    void StopDragging()
    {
        Vector3 finalPos = currentDraggingFurniture.transform.position;
        Vector2Int gridSize = GridSystem.GetFootprint(currentFurnitureData.GridSizeInt, currentDraggingFurniture.transform.eulerAngles.y);

        // 检查最终位置是否合法（忽略自己抬起前占的格子）
        bool valid = dragGrid != null && dragGrid.IsPositionAvailable(finalPos, gridSize, originalPosition, originalFootprint);
        if (valid)
        {
            // 更新数据
            FurnitureItem item = currentDraggingFurniture.GetComponent<FurnitureItem>();
            if (item != null)
            {
                item.SavePosition(finalPos, currentDraggingFurniture.transform.rotation);
            }

            // 唯一写占用点：位置/朝向都可能变了，直接从已放置列表整表重建
            RebuildGridOccupancy();

            SetMaterial(currentDraggingFurniture, normalMaterial);
            // 落位后重新开洞：位置/朝向都定了，carve 会在这一格重算一次
            InnObstacle.SetCarving(currentDraggingFurniture, true);
            OnFurniturePlaced?.Invoke();

            // 位置或朝向真的变了才记一步（LayoutHistory 内部会丢掉空操作）。
            // dragStartLayout 只在 TrySelectFurniture 里赋值，为 null 说明这条路径没经过选中，
            // 宁可不记也不要记一条 before 为空的假记录（那会把整盘家具算成"新增"）
            if (dragStartLayout != null)
            {
                history.Push(dragStartLayout, CaptureLayout(), 0, "移动家具");
            }

            dragStartLayout = null;

            // 保存布局（防抖，合并连续操作）
            MarkLayoutDirty();
        }
        else
        {
            // 非法：回退到原位置。占用表从未被改动，无需回写。
            currentDraggingFurniture.transform.position = originalPosition;
            currentDraggingFurniture.transform.rotation = originalRotation;
            SetMaterial(currentDraggingFurniture, normalMaterial);
            InnObstacle.SetCarving(currentDraggingFurniture, true);
            dragStartLayout = null;

            Debug.Log("放置位置无效！");
        }

        isDragging = false;
        currentDraggingFurniture = null;
        currentFurnitureData = null;
        dragGrid = null;
        dragZone = 0;
    }
    
    /// <summary>
    /// 旋转家具
    /// </summary>
    void RotateFurniture()
    {
        // 每次旋转90度
        currentDraggingFurniture.transform.Rotate(0, 90, 0);

        // 旋转后重新计算占用 footprint（非正方形家具需交换长宽）并检测碰撞
        Vector2Int footprint = GridSystem.GetFootprint(
            currentFurnitureData.GridSizeInt,
            currentDraggingFurniture.transform.eulerAngles.y);

        // 贴着墙的长条家具转过来会多占出去一格：先夹回网格内，玩家才看得出"是越界了"，
        // 否则家具停在原地变红，位置本身明明在屋里，读不出原因
        if (dragGrid == null)
        {
            dragGrid = GridForZone(dragZone);
        }
        if (dragGrid == null)
        {
            return;
        }

        Vector3 clamped = dragGrid.ClampToGrid(currentDraggingFurniture.transform.position, footprint);
        currentDraggingFurniture.transform.position = clamped;

        bool isValid = dragGrid.IsPositionAvailable(
            clamped,
            footprint,
            originalPosition,
            originalFootprint);
        SetMaterial(currentDraggingFurniture, isValid ? validMaterial : invalidMaterial);
    }
    
    /// <summary>
    /// 取消拖拽
    /// </summary>
    void CancelDragging()
    {
        if (currentDraggingFurniture != null)
        {
            currentDraggingFurniture.transform.position = originalPosition;
            currentDraggingFurniture.transform.rotation = originalRotation;
            // 占用表在整段拖动里没被改动过，直接退出即可
            SetMaterial(currentDraggingFurniture, normalMaterial);
            InnObstacle.SetCarving(currentDraggingFurniture, true);
        }

        dragStartLayout = null;
        isDragging = false;
        currentDraggingFurniture = null;
        currentFurnitureData = null;
        dragGrid = null;
        dragZone = 0;
    }

    /// <summary>切区 / 重开时取消手上拖拽：家具回原位，占用表本就未动，无需回写。</summary>
    public void CancelActiveDrag()
    {
        if (isDragging)
        {
            CancelDragging();
        }
    }
    
    /// <summary>
    /// 删除当前拖拽中的家具（Delete/Backspace）
    /// </summary>
    private void DeleteDraggingFurniture()
    {
        GameObject target = currentDraggingFurniture;
        if (target == null)
        {
            dragStartLayout = null;
            isDragging = false;
            currentDraggingFurniture = null;
            currentFurnitureData = null;
            return;
        }

        // Phase 2：开局自带家具不能卖/不能拆，只允许移动旋转（按 Esc 回原位）
        if (currentFurnitureData != null && InnStarterLayout.IsStarterFurniture(currentFurnitureData.furnitureId))
        {
            UIToast.ShowWarning($"{currentFurnitureData.furnitureName}是开店自带家具，只能移动或旋转，不能卖掉");
            CancelDragging();
            return;
        }

        // RemoveFurniture 会把它移出已放置列表、销毁对象、整表重建占用并保存布局。
        // 拖动期间占用表没被改动过，所以这里不需要再补一次释放。
        RemoveFurniture(target);

        dragStartLayout = null;
        isDragging = false;
        currentDraggingFurniture = null;
        currentFurnitureData = null;
        dragGrid = null;
        dragZone = 0;
    }
    
    /// <summary>
    /// 新增家具（从商店购买）。返回是否成功落位，供调用方决定扣款时机。
    /// <paramref name="paidSilver"/> 只用于撤销栈：撤销这次购买要把钱退回来的数额，
    /// 委托奖励的免费家具传 0。
    /// </summary>
    public bool AddFurniture(FurnitureData furniture, Vector3 position, float rotationY = 0f, int paidSilver = 0)
    {
        GridSystem grid = ActiveGrid;
        if (grid == null)
        {
            Debug.LogWarning("[FurniturePlacer] 找不到当前分区的网格，无法放置家具");
            return false;
        }

        int zone = NormalizeZone(CurrentZoneIndex);
        if (!furniture.AllowsZone(zone))
        {
            Debug.LogWarning($"[FurniturePlacer] {furniture.furnitureName} 不能摆在{InnZones.Label(zone)}（仅可摆：{furniture.AllowedZoneText()}）");
            return false;
        }

        Vector3 snappedPos = grid.SnapToGrid(position);
        Vector2Int gridSize = GridSystem.GetFootprint(furniture.GridSizeInt, rotationY);
        
        if (grid.IsPositionAvailable(snappedPos, gridSize))
        {
            List<PlacedFurniture> before = CaptureLayout();

            GameObject newFurniture = Instantiate(furniture.prefab, snappedPos, Quaternion.Euler(0, rotationY, 0));
            FurnitureItem item = newFurniture.AddComponent<FurnitureItem>();
            item.Initialize(furniture);
            item.zone = zone;
            AttachObstacle(newFurniture, furniture);

            placedFurnitures.Add(newFurniture);
            RebuildGridOccupancy();
            RefreshZoneVisibility();

            // 购买是一条带银两的操作：delta 记负数，撤销时按 -delta 退还
            history.Push(before, CaptureLayout(), -Mathf.Max(0, paidSilver), "购买家具");
            
            // 保存数据（防抖）
            MarkLayoutDirty();
            OnFurniturePlaced?.Invoke();   // Phase 5：加/拆设备后菜单要立刻摘掉做不了的菜

            // 第 22 周：只有真花钱的购买才响，委托奖励/读档落位不响
            if (paidSilver > 0)
            {
                InnAudio.Play(InnSfx.Buy);
            }
            return true;
        }
        else
        {
            Debug.Log("无法放置家具：位置被占用");
            return false;
        }
    }
    
    /// <summary>
    /// 开局布置（Phase 2）：有布局存档就恢复，没有存档就摆开局自带的 1 桌 4 凳 1 柜台。
    /// 由 <see cref="InnDirector"/> 在 HUD 打开、进入第 1 天之前调一次；只认大堂。
    /// </summary>
    public void EnsureInitialLayout(FurnitureDatabase explicitDatabase = null)
    {
        FurnitureDatabase db = explicitDatabase != null ? explicitDatabase : ResolveDatabase();

        if (LayoutSaver.HasSaveFile("inn_01"))
        {
            if (db != null)
            {
                LoadAllFurniture(db);
                return;
            }

            Debug.LogWarning("[FurniturePlacer] 有存档但找不到家具数据库，改为按新局摆放初始家具。");
        }

        PlaceStarterLayout(db);
    }

    /// <summary>
    /// 摆出开局自带的家具（大堂 1 木桌 + 4 板凳 + 1 柜台，后院 1 土灶，见 <see cref="InnStarterLayout"/>）。
    /// 免费、不进撤销栈、不响购买音；可移动旋转，不可卖/不可拆（见 <see cref="RemoveFurniture"/>）。
    /// 返回实际落位数（家具数据库缺件、网格放不下时少于 7）。
    /// </summary>
    public int PlaceStarterLayout(FurnitureDatabase explicitDatabase = null)
    {
        FurnitureDatabase db = explicitDatabase != null ? explicitDatabase : ResolveDatabase();
        if (db == null)
        {
            Debug.LogWarning("[FurniturePlacer] 找不到家具数据库，无法摆放初始家具；请检查 UIManager.furnitureDatabase。");
            return 0;
        }

        GridSystem hall = GridForZone((int)InnZoneId.Hall);
        if (hall == null)
        {
            Debug.LogWarning("[FurniturePlacer] 找不到大堂网格，无法摆放初始家具。");
            return 0;
        }

        GridSystem courtyard = GridForZone((int)InnZoneId.Courtyard);
        List<PlacedFurniture> layout = InnStarterLayout.BuildLayout(hall, courtyard);
        int placed = 0;
        for (int i = 0; i < layout.Count; i++)
        {
            PlacedFurniture entry = layout[i];
            int zone = NormalizeZone(entry.zone);
            GridSystem grid = GridForZone(zone);
            if (grid == null)
            {
                Debug.LogWarning($"[FurniturePlacer] 初始家具 {entry.furnitureId} 所在分区没有网格，已跳过。");
                continue;
            }

            FurnitureData data = db.GetFurnitureById(entry.furnitureId);
            if (data == null || data.prefab == null)
            {
                Debug.LogWarning($"[FurniturePlacer] 初始家具 {entry.furnitureId} 缺少数据或预制体，已跳过。");
                continue;
            }

            Vector3 snapped = grid.SnapToGrid(entry.GetPosition());
            Vector2Int footprint = GridSystem.GetFootprint(data.GridSizeInt, entry.rotationY);
            if (!grid.IsPositionAvailable(snapped, footprint))
            {
                Debug.LogWarning($"[FurniturePlacer] 初始家具 {entry.furnitureId} 在 {snapped} 放不下（越界或与其他家具重叠），已跳过。");
                continue;
            }

            GameObject instance = Instantiate(data.prefab, snapped, Quaternion.Euler(0f, entry.rotationY, 0f));
            FurnitureItem item = instance.AddComponent<FurnitureItem>();
            item.Initialize(data);
            item.zone = zone;
            AttachObstacle(instance, data);

            placedFurnitures.Add(instance);
            RebuildGridOccupancy();
            placed++;
        }

        if (placed > 0)
        {
            RefreshZoneVisibility();
            MarkLayoutDirty();
        }

        return placed;
    }

    /// <summary>
    /// 清空全部已放置家具、释放网格占用并删除布局存档。
    /// 供 playtest 重开一局使用；不退还银两（重开由调用方整体重置钱包）。
    /// </summary>
    public void ClearAll()
    {
        for (int i = placedFurnitures.Count - 1; i >= 0; i--)
        {
            if (placedFurnitures[i] != null)
            {
                Destroy(placedFurnitures[i]);
            }
        }

        placedFurnitures.Clear();
        RebuildGridOccupancy();

        currentDraggingFurniture = null;
        currentFurnitureData = null;
        isDragging = false;
        dragGrid = null;
        dragZone = 0;

        // 取消挂起的写盘，否则刚删完档又被延迟保存写回一个空档
        layoutDirty = false;
        LayoutSaver.DeleteSave("inn_01");

        // 重开一局：撤销栈也跟着清空，避免 Ctrl+Z 把上一局的家具变出来
        history.Clear();
    }

    /// <summary>
    /// 给新家具挂 NavMesh 阻挡体。size 用**未旋转**的格数，方向由家具自身的 Y 旋转决定 ——
    /// 拿旋转后的 footprint 会再转一次，长方形的柜台/屏风会斜着挡路。
    /// </summary>
    private void AttachObstacle(GameObject instance, FurnitureData data)
    {
        if (instance == null)
        {
            return;
        }

        float cell = gridSystem != null ? gridSystem.cellSize : (ActiveGrid != null ? ActiveGrid.cellSize : 1f);
        Vector2Int footprint = data != null ? data.GridSizeInt : Vector2Int.one;
        InnObstacle.Attach(instance, footprint, cell);
    }

    /// <summary>
    /// 删除家具
    /// </summary>
    public void RemoveFurniture(GameObject furniture)
    {
        FurnitureItem item = furniture.GetComponent<FurnitureItem>();
        if (item != null)
        {
            // Phase 2：开局自带的家具不可卖/不可拆（只能移动或旋转）。
            // 放在这里兜底：Delete 键与任何未来的「出售」入口都绕不过去。
            if (item.furnitureData != null && InnStarterLayout.IsStarterFurniture(item.furnitureData.furnitureId))
            {
                Debug.LogWarning($"[FurniturePlacer] {item.furnitureData.furnitureName}是开局自带家具，不能删除。");
                return;
            }

            // 删除不退款，所以 delta 为 0；撤销会把家具原样放回来，同样不涉及银两
            List<PlacedFurniture> before = CaptureLayout();

            placedFurnitures.Remove(furniture);
            Destroy(furniture);
            RebuildGridOccupancy();

            history.Push(before, CaptureLayout(), 0, "删除家具");
            MarkLayoutDirty();
            OnFurniturePlaced?.Invoke();   // Phase 5：拆设备（灶/蒸笼/烤炉）后菜单要立刻摘菜
        }
    }

    // ── 撤销 / 重做 ─────────────────────────────────────

    /// <summary>当前布置的快照。撤销栈、重做与"这次拖动有没有改东西"都靠它。</summary>
    public List<PlacedFurniture> CaptureLayout()
    {
        List<PlacedFurniture> snapshot = new List<PlacedFurniture>(placedFurnitures.Count);

        for (int i = 0; i < placedFurnitures.Count; i++)
        {
            GameObject furniture = placedFurnitures[i];
            if (furniture == null)
            {
                continue;   // 已 Destroy 但还没移出列表的假 null
            }

            FurnitureItem item = furniture.GetComponent<FurnitureItem>();
            if (item == null || item.furnitureData == null)
            {
                continue;
            }

            snapshot.Add(new PlacedFurniture(
                item.furnitureData.furnitureId,
                furniture.transform.position,
                furniture.transform.eulerAngles.y,
                NormalizeZone(item.zone)));
        }

        return snapshot;
    }

    /// <summary>
    /// 用一份快照整盘替换当前布置。只动家具，不动网格尺寸 ——
    /// 扩建是不可撤销的（钱已经花了、格子已经开出来了），撤销某次摆放时把地缩回去会很莫名其妙。
    /// </summary>
    public void ApplyLayout(List<PlacedFurniture> layout)
    {
        if (layout == null)
        {
            return;
        }

        FurnitureDatabase db = ResolveDatabase();
        if (db == null)
        {
            UIToast.ShowWarning("找不到家具数据库，无法撤销");
            return;
        }

        for (int i = 0; i < placedFurnitures.Count; i++)
        {
            if (placedFurnitures[i] != null)
            {
                Destroy(placedFurnitures[i]);
            }
        }
        placedFurnitures.Clear();

        for (int i = 0; i < layout.Count; i++)
        {
            PlacedFurniture data = layout[i];
            FurnitureData furnitureData = db.GetFurnitureById(data.furnitureId);
            if (furnitureData == null || furnitureData.prefab == null)
            {
                Debug.LogWarning($"[FurniturePlacer] 撤销时找不到家具 {data.furnitureId}，已跳过");
                continue;
            }

            int zone = NormalizeZone(data.zone);
            Vector3 pos = data.GetPosition();
            GridSystem grid = GridForZone(zone);
            if (grid != null && Mathf.Abs(pos.y - grid.BaseY) > 0.01f)
            {
                pos.y = grid.BaseY;   // 旧快照缺 y 时按分区地面补齐
            }

            GameObject instance = Instantiate(
                furnitureData.prefab,
                pos,
                Quaternion.Euler(0, data.rotationY, 0));
            FurnitureItem item = instance.AddComponent<FurnitureItem>();
            item.Initialize(furnitureData);
            item.zone = zone;
            AttachObstacle(instance, furnitureData);

            placedFurnitures.Add(instance);
        }

        RebuildGridOccupancy();
        RefreshZoneVisibility();
        OnFurniturePlaced?.Invoke();
        MarkLayoutDirty();
    }

    private FurnitureDatabase ResolveDatabase()
    {
        if (database == null && UIManager.Instance != null)
        {
            database = UIManager.Instance.furnitureDatabase;
        }

        return database;
    }

    private void UndoLayout()
    {
        LayoutHistoryEntry entry = history.PeekUndo;
        if (entry == null)
        {
            UIToast.Show("没有可撤销的操作", 2f);
            return;
        }

        if (!history.TryUndo(out entry))
        {
            return;
        }

        ApplyLayout(entry.before);

        // 撤销购买要把钱退回来：delta 是「应用 after 时的变化」，撤销就是它的相反数
        if (entry.silverDelta != 0)
        {
            PlayerWallet wallet = PlayerWallet.Instance;
            if (wallet != null)
            {
                if (entry.silverDelta < 0)
                {
                    wallet.Add(-entry.silverDelta);
                }
                else if (!wallet.TrySpend(entry.silverDelta))
                {
                    // 钱已经花掉了，退不回去。布局本身仍然撤销了，只是这笔差额留个提示
                    UIToast.ShowWarning($"撤销时银两不足以退回 {entry.silverDelta} 两");
                }
            }
        }

        UIToast.Show($"撤销：{entry.label}", 2f);
    }

    private void RedoLayout()
    {
        LayoutHistoryEntry entry = history.PeekRedo;
        if (entry == null)
        {
            UIToast.Show("没有可重做的操作", 2f);
            return;
        }

        // 重做购买要再扣一次钱：钱不够就整条不执行，别把布局改了却扣不出款
        if (entry.silverDelta < 0)
        {
            int cost = -entry.silverDelta;
            PlayerWallet wallet = PlayerWallet.Instance;
            if (wallet == null || wallet.Silver < cost)
            {
                UIToast.ShowWarning($"银两不足，无法重做（需 {cost} 两）");
                return;
            }

            wallet.TrySpend(cost);
        }
        else if (entry.silverDelta > 0)
        {
            PlayerWallet wallet = PlayerWallet.Instance;
            if (wallet != null)
            {
                wallet.Add(entry.silverDelta);
            }
        }

        if (!history.TryRedo(out entry))
        {
            return;
        }

        ApplyLayout(entry.after);
        UIToast.Show($"重做：{entry.label}", 2f);
    }
    
    /// <summary>
    /// 立即保存所有家具布局。
    /// 供扩建、手动存档等「必须马上落盘」的场景调用；常规拖放/删除走 <see cref="MarkLayoutDirty"/> 防抖合并。
    /// </summary>
    public void SaveAllFurniture()
    {
        layoutDirty = false;
        WriteLayoutToDisk();
    }

    /// <summary>标记布局已变更，延迟 <see cref="saveDebounceSeconds"/> 后合并写盘。</summary>
    private void MarkLayoutDirty()
    {
        layoutDirty = true;
        layoutDirtyAt = Time.unscaledTime;
    }

    /// <summary>到点就把挂起的变更写盘；force=true 时立即写（禁用/退出时用）。</summary>
    private void FlushLayoutIfDirty(bool force = false)
    {
        if (!layoutDirty)
        {
            return;
        }

        if (!force && Time.unscaledTime - layoutDirtyAt < Mathf.Max(0f, saveDebounceSeconds))
        {
            return;
        }

        layoutDirty = false;
        WriteLayoutToDisk();
    }

    /// <summary>把当前布置序列化落盘。调用前应确保 layoutDirty 已处理，避免重复写。</summary>
    private void WriteLayoutToDisk()
    {
        InnLayoutData layout = new InnLayoutData();
        layout.innId = "inn_01";

        // 网格尺寸随布局存档，扩建后重开仍保留（Phase 6：三区各自一份，大堂用 gridWidth/Height 老字段）
        if (gridSystem != null)
        {
            layout.gridWidth = gridSystem.gridSize.x;
            layout.gridHeight = gridSystem.gridSize.y;
        }

        InnZoneManager zones = InnZoneManager.Instance;
        if (zones != null)
        {
            GridSystem second = zones.GetGrid((int)InnZoneId.SecondFloor);
            if (second != null)
            {
                layout.secondFloorGridWidth = second.gridSize.x;
                layout.secondFloorGridHeight = second.gridSize.y;
            }

            GridSystem courtyard = zones.GetGrid((int)InnZoneId.Courtyard);
            if (courtyard != null)
            {
                layout.courtyardGridWidth = courtyard.gridSize.x;
                layout.courtyardGridHeight = courtyard.gridSize.y;
            }
        }

        foreach (GameObject furniture in placedFurnitures)
        {
            // 已 Destroy 但尚未从列表移除的引用会变成 Unity 假 null
            if (furniture == null)
            {
                continue;
            }

            FurnitureItem item = furniture.GetComponent<FurnitureItem>();
            if (item != null && item.furnitureData != null)
            {
                layout.furnitures.Add(new PlacedFurniture(
                    item.furnitureData.furnitureId,
                    furniture.transform.position,
                    furniture.transform.eulerAngles.y,
                    NormalizeZone(item.zone)
                ));
            }
        }
        
        // 客房挂牌跟着布局一起落盘（第 12 周）：房间 key 是床的占地格，
        // 所以必须先按最新布置重建一次房间，否则会导出上一帧的旧格子。
        InnDirector director = InnDirector.Instance;
        if (director != null)
        {
            layout.rooms = InnRoomBook.Export(director.RebuildRooms());
            layout.innRank = director.RankLevel;   // 等级随布局落盘（第 13 周）
            director.ExportFavorTo(layout);        // 四势力好感 + 已演过的事件（第 14 周）
            director.ExportSkillsTo(layout);       // 武功词条等级（第 15 周）
            director.ExportNightTo(layout);        // 夜间警觉 + 偷到的菜谱（第 19 周）
            director.ExportKitchenLabTo(layout);   // 研发招牌菜 + 每道菜的火候（第 20 周）
        }

        LayoutSaver.SaveLayout(layout);
    }
    
    /// <summary>
    /// 加载所有家具布局
    /// </summary>
    public void LoadAllFurniture(FurnitureDatabase database)
    {
        // 先读档再清场：没有存档时不能把眼前布置清空（否则点一次「读取」就把开局家具抹了）
        InnLayoutData layout = LayoutSaver.LoadLayout("inn_01");
        if (layout == null)
        {
            return;
        }

        // 读档过程本身不应触发写盘
        layoutDirty = false;

        // 清除现有家具
        foreach (GameObject furniture in placedFurnitures)
        {
            Destroy(furniture);
        }
        placedFurnitures.Clear();

        // 先清占用：旧存档可能为空/损坏，提前返回时网格也必须是干净的
        RebuildGridOccupancy();

        // 先按存档恢复三区各自的网格尺寸（旧档没有二/后院字段、或尺寸对不上新基准时保持场景当前尺寸），再逐件放家具
        RestoreZoneGrid(InnZoneId.Hall, layout.gridWidth, layout.gridHeight);
        RestoreZoneGrid(InnZoneId.SecondFloor, layout.secondFloorGridWidth, layout.secondFloorGridHeight);
        RestoreZoneGrid(InnZoneId.Courtyard, layout.courtyardGridWidth, layout.courtyardGridHeight);

        foreach (PlacedFurniture data in layout.furnitures)
        {
            FurnitureData furnitureData = database.GetFurnitureById(data.furnitureId);
            if (furnitureData != null)
            {
                int zone = NormalizeZone(data.zone);
                // v13 迁移（Phase 4）：旧档的床摆在一楼大堂，现在房间只认二楼床 ——
                // 把老档里的床搬上二楼（同格坐标，y 换成二楼地面），挂牌随后一起迁
                if (layout.version < 13 && zone == (int)InnZoneId.Hall && IsLodging(furnitureData))
                {
                    zone = (int)InnZoneId.SecondFloor;
                }

                Vector3 pos = data.GetPosition();
                GridSystem grid = GridForZone(zone);
                if (grid != null && data.y == 0f && zone != 0)
                {
                    pos.y = grid.BaseY;
                }

                GameObject newFurniture = Instantiate(furnitureData.prefab, pos, Quaternion.Euler(0, data.rotationY, 0));
                FurnitureItem item = newFurniture.AddComponent<FurnitureItem>();
                item.Initialize(furnitureData);
                item.zone = zone;
                AttachObstacle(newFurniture, furnitureData);

                placedFurnitures.Add(newFurniture);
            }
        }

        // 全部放完再一次性重建，避免逐件 OccupyCells 与列表不同步
        RebuildGridOccupancy();
        RefreshZoneVisibility();

        // 旧档（version < 13）的挂牌没有分区字段：旧版房间都来自大堂里的床，随床一起迁到二楼
        if (layout.version < 13 && layout.rooms != null)
        {
            for (int i = 0; i < layout.rooms.Count; i++)
            {
                RoomRecord record = layout.rooms[i];
                if (record != null && record.zone == (int)InnZoneId.Hall)
                {
                    record.zone = (int)InnZoneId.SecondFloor;
                }
            }
        }

        // 客房挂牌（第 12 周）：旧存档没有 rooms 字段 → 空表，等于没挂牌
        InnRoomBook.Import(layout.rooms);
        InnDirector director = InnDirector.Instance;
        if (director != null)
        {
            // 等级（第 13 周）：旧档没有该字段 → 0，SetRankFromSave 会钳到 1 级
            director.SetRankFromSave(layout.innRank);
            // 好感与已触发事件（第 14 周）：旧档没有这些字段 → 四面中立、一件没演过
            director.SetFavorFromSave(layout);
            // 武功词条（第 15 周）：旧档没有这两个字段 → 都还没教过
            director.SetSkillsFromSave(layout);
            // 夜间记录（第 19 周）：旧档空串 → 没干过夜活，副本菜表也为空
            director.SetNightFromSave(layout);
            director.SetKitchenLabFromSave(layout);
            director.InvalidateSnapshot();
        }

        // 读档是一次「整盘替换」，之前的撤销记录对不上现在的布局，直接丢掉
        history.Clear();
    }

    /// <summary>某分区的基准网格尺寸（V2：大堂 9×9、二楼 9×9、后院 5×5；配置缺失时兜底）。</summary>
    private Vector2Int ZoneBaseSize(InnZoneId zone)
    {
        if (config == null)
        {
            config = Resources.Load<InnConfig>("InnConfig");
        }

        if (config == null)
        {
            if (zone == InnZoneId.Hall) return InnZoneManager.DefaultHallGridSize;
            return zone == InnZoneId.SecondFloor ? InnZoneManager.DefaultSecondFloorSize : InnZoneManager.DefaultCourtyardSize;
        }

        switch (zone)
        {
            case InnZoneId.SecondFloor: return config.secondFloorGridSize;
            case InnZoneId.Courtyard: return config.courtyardGridSize;
            default: return config.gridSize;
        }
    }

    /// <summary>
    /// 按存档恢复某个分区的网格尺寸（Phase 6 按区扩建）。
    /// 存档没有该字段（宽度/高度为 0）时保持场景当前尺寸；尺寸不合理时告警并忽略。
    /// </summary>
    private void RestoreZoneGrid(InnZoneId zone, int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return;
        }

        GridSystem grid = GridForZone((int)zone);
        if (grid == null)
        {
            return;
        }

        if (IsPlausibleGridSize(zone, width, height))
        {
            grid.Expand(width - grid.gridSize.x, height - grid.gridSize.y);
            return;
        }

        // 尺寸只能是「基准 + n × 步长」，否则必然是改过基准尺寸/步长后的旧档。
        // 不拦的话会恢复出一个越界的尺寸，且 ExpandCount 反推错误会让每日客流凭空变多。
        Vector2Int baseSize = ZoneBaseSize(zone);
        Debug.LogWarning(
            $"[FurniturePlacer] 存档里{InnZones.Label(zone)}网格 {width}×{height} 超出配置允许范围" +
            $"（基准 {baseSize.x}×{baseSize.y}，" +
            $"每次 +{(config != null ? config.expandStep : 0)}，" +
            $"每区最多 {(config != null ? config.expandMaxTimes : 0)} 次），已忽略该字段。" +
            "多半是调整过基准尺寸或扩建步长后的旧档，跑 F8 重开一局即可。");
    }

    /// <summary>
    /// 存档里的网格尺寸是否落在该区「基准 + n × 步长」的合法集合内（0 ≤ n ≤ expandMaxTimes）。
    /// 用于拦住调过基准尺寸/步长之后的旧档，避免恢复出越界尺寸、或让扩建次数反推偏大。
    /// </summary>
    private bool IsPlausibleGridSize(InnZoneId zone, int width, int height)
    {
        if (config == null)
        {
            config = Resources.Load<InnConfig>("InnConfig");
        }

        if (config == null)
        {
            return true;   // 没有配置就不做判断，保持原行为
        }

        Vector2Int baseSize = ZoneBaseSize(zone);
        int step = Mathf.Max(1, config.expandStep);
        int maxTimes = Mathf.Max(0, config.expandMaxTimes);
        int dw = width - baseSize.x;
        int dh = height - baseSize.y;

        if (dw < 0 || dh < 0 || dw % step != 0 || dh % step != 0)
        {
            return false;
        }

        return Mathf.Max(dw / step, dh / step) <= maxTimes;
    }

    /// <summary>
    /// 用 <see cref="placedFurnitures"/> 整表重建占用表。
    /// 已放置列表是唯一真源，占用表只是派生物 —— 增删改后调这个，不要再手工增删格子。
    /// </summary>
    private void RebuildGridOccupancy()
    {
        InnZoneManager zones = InnZoneManager.Instance;
        int zoneCount = zones != null ? 3 : 1;
        int conflicts = 0;

        for (int zone = 0; zone < zoneCount; zone++)
        {
            GridSystem grid = GridForZone(zone);
            if (grid == null)
            {
                continue;
            }

            occupancyBuffer.Clear();

            for (int i = 0; i < placedFurnitures.Count; i++)
            {
                GameObject furniture = placedFurnitures[i];

                // 已 Destroy 但尚未移除的引用会变成 Unity 假 null
                if (furniture == null)
                {
                    continue;
                }

                FurnitureItem item = furniture.GetComponent<FurnitureItem>();
                if (item == null || item.furnitureData == null)
                {
                    continue;
                }

                if (zoneCount > 1 && NormalizeZone(item.zone) != zone)
                {
                    continue;
                }

                occupancyBuffer.Add(new GridOccupancy(
                    furniture.transform.position,
                    GridSystem.GetFootprint(item.furnitureData.GridSizeInt, furniture.transform.eulerAngles.y)));
            }

            conflicts += grid.RebuildOccupancy(occupancyBuffer);
        }

        // 重建是「按列表重算」，列表自身若已重叠（坏存档/手工改档）这里会如实暴露一次
        if (conflicts > 0 && !conflictReported)
        {
            conflictReported = true;
            Debug.LogWarning($"[FurniturePlacer] 重建占用表时发现 {conflicts} 个格子被多件家具同时占用，布局数据自身不一致（多来自坏存档或手工改档）。");
        }
    }
    
    /// <summary>
    /// 给家具整棵子树染色（可放置=绿 / 不可=红），传 normalMaterial 表示还原。
    ///
    /// 两处必须注意：
    /// 1) 家具是拼件（桌板 + 四条腿 + 牙板 + 椅背……），只染第一个 Renderer 会变成
    ///    「一条腿变绿、桌子还是木色」，看着像模型缺了一块，所以遍历全部子渲染器。
    /// 2) 用 MaterialPropertyBlock 覆盖 _Color 而不是换 material。换材质会把拼件各自的
    ///    木色/布色/金属色一起抹平，松手后再设回 normalMaterial 就永远回不到原色了
    ///    （材质是共享资产，改了会污染所有同类家具）。PropertyBlock 是逐渲染器的
    ///    临时覆盖，清掉即还原。
    /// </summary>
    private void SetMaterial(GameObject obj, Material mat)
    {
        if (obj == null)
            return;

        Renderer[] renderers = obj.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return;

        // normalMaterial（或未配置）表示"恢复到家具原本的配色"
        bool restore = mat == null || mat == normalMaterial;

        for (int i = 0; i < renderers.Length; i++)
        {
            if (restore)
            {
                renderers[i].SetPropertyBlock(null);
                continue;
            }

            if (tintBlock == null)
            {
                tintBlock = new MaterialPropertyBlock();
            }
            renderers[i].GetPropertyBlock(tintBlock);
            tintBlock.SetColor(ColorId, mat.color);
            renderers[i].SetPropertyBlock(tintBlock);
        }
    }
}