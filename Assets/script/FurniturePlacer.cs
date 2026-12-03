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

    // 重建占用表时的复用缓冲，避免每帧拖动都 new List
    private readonly List<GridOccupancy> occupancyBuffer = new List<GridOccupancy>();

    // 布局自身重叠的告警只报一次，避免每次落位刷屏
    private bool conflictReported;

    private bool layoutDirty;
    private float layoutDirtyAt;
    
    // 事件：当家具放置/移动时触发
    public System.Action OnFurniturePlaced;

    /// <summary>
    /// 当前已放置的家具对象（只读视图，调用方不要修改集合）。
    /// 供经营系统查询布置状态，如 InnDirector 组装需求判定快照。
    /// </summary>
    public IReadOnlyList<GameObject> PlacedObjects => placedFurnitures;
    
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
            TrySelectFurniture();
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
    }
    
    /// <summary>
    /// 选中家具
    /// </summary>
    void TrySelectFurniture()
    {
        Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
        RaycastHit hit;
        
        if (Physics.Raycast(ray, out hit, 100, furnitureLayer))
        {
            // Collider 位于子物体（如 Mesh）上，而 FurnitureItem 由运行时 AddComponent 挂在根物体上。
            // 用 GetComponentInParent 从命中点向上找到根物体上的家具组件。
            FurnitureItem furnitureItem = hit.collider.GetComponentInParent<FurnitureItem>();
            if (furnitureItem != null)
            {
                currentDraggingFurniture = furnitureItem.gameObject;
                currentFurnitureData = furnitureItem.furnitureData;
                originalPosition = currentDraggingFurniture.transform.position;
                originalRotation = currentDraggingFurniture.transform.rotation;
                originalFootprint = GridSystem.GetFootprint(currentFurnitureData.GridSizeInt, originalRotation.eulerAngles.y);

                // 占用表保持「抬起前」的状态不动。拖动期间的校验把原位置这块当成空闲（见 DragFurniture），
                // 因此取消/落位失败都不需要回写占用，也就没有「忘记配对释放」这类问题。
                isDragging = true;
                SetMaterial(currentDraggingFurniture, validMaterial);

                // 家具动起来的那一刻就把它的 NavMesh 洞关掉：carveOnlyStationary 在物体移动期间
                // 不会更新洞的位置，不关的话客人/跑堂会从家具"将要"占的地方穿过去
                InnObstacle.SetCarving(currentDraggingFurniture, false);
            }
        }
    }
    
    /// <summary>
    /// 拖拽家具
    /// </summary>
    void DragFurniture()
    {
        Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
        Plane groundPlane = new Plane(Vector3.up, Vector3.zero);
        
        if (groundPlane.Raycast(ray, out float enter))
        {
            Vector3 targetPos = ray.GetPoint(enter);
            Vector3 snappedPos = gridSystem.SnapToGrid(targetPos);
            
            // 检查位置是否可用（按当前旋转计算 footprint，自己抬起的原格子视为空闲）
            bool isValid = gridSystem.IsPositionAvailable(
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
        if (gridSystem.IsPositionAvailable(finalPos, gridSize, originalPosition, originalFootprint))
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

            Debug.Log("放置位置无效！");
        }

        isDragging = false;
        currentDraggingFurniture = null;
        currentFurnitureData = null;
    }
    
    /// <summary>
    /// 旋转家具
    /// </summary>
    void RotateFurniture()
    {
        // 每次旋转90度
        currentDraggingFurniture.transform.Rotate(0, 90, 0);
        
        // 旋转后重新计算占用 footprint（非正方形家具需交换长宽）并检测碰撞
        Vector3 currentPos = currentDraggingFurniture.transform.position;
        float rotationY = currentDraggingFurniture.transform.eulerAngles.y;
        bool isValid = gridSystem.IsPositionAvailable(
            currentPos,
            GridSystem.GetFootprint(currentFurnitureData.GridSizeInt, rotationY),
            originalPosition,
            originalFootprint);
        SetMaterial(currentDraggingFurniture, isValid ? validMaterial : invalidMaterial);
    }
    
    /// <summary>
    /// 取消拖拽
    /// </summary>
    void CancelDragging()
    {
        currentDraggingFurniture.transform.position = originalPosition;
        currentDraggingFurniture.transform.rotation = originalRotation;
        // 占用表在整段拖动里没被改动过，直接退出即可
        SetMaterial(currentDraggingFurniture, normalMaterial);
        InnObstacle.SetCarving(currentDraggingFurniture, true);
        
        isDragging = false;
        currentDraggingFurniture = null;
        currentFurnitureData = null;
    }
    
    /// <summary>
    /// 删除当前拖拽中的家具（Delete/Backspace）
    /// </summary>
    private void DeleteDraggingFurniture()
    {
        GameObject target = currentDraggingFurniture;
        if (target == null)
        {
            isDragging = false;
            currentDraggingFurniture = null;
            currentFurnitureData = null;
            return;
        }

        // RemoveFurniture 会把它移出已放置列表、销毁对象、整表重建占用并保存布局。
        // 拖动期间占用表没被改动过，所以这里不需要再补一次释放。
        RemoveFurniture(target);

        isDragging = false;
        currentDraggingFurniture = null;
        currentFurnitureData = null;
    }
    
    /// <summary>
    /// 新增家具（从商店购买）。返回是否成功落位，供调用方决定扣款时机。
    /// </summary>
    public bool AddFurniture(FurnitureData furniture, Vector3 position, float rotationY = 0f)
    {
        Vector3 snappedPos = gridSystem.SnapToGrid(position);
        Vector2Int gridSize = GridSystem.GetFootprint(furniture.GridSizeInt, rotationY);
        
        if (gridSystem.IsPositionAvailable(snappedPos, gridSize))
        {
            GameObject newFurniture = Instantiate(furniture.prefab, snappedPos, Quaternion.Euler(0, rotationY, 0));
            FurnitureItem item = newFurniture.AddComponent<FurnitureItem>();
            item.Initialize(furniture);
            AttachObstacle(newFurniture, furniture);

            placedFurnitures.Add(newFurniture);
            RebuildGridOccupancy();
            
            // 保存数据（防抖）
            MarkLayoutDirty();
            return true;
        }
        else
        {
            Debug.Log("无法放置家具：位置被占用");
            return false;
        }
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

        // 取消挂起的写盘，否则刚删完档又被延迟保存写回一个空档
        layoutDirty = false;
        LayoutSaver.DeleteSave("inn_01");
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

        float cell = gridSystem != null ? gridSystem.cellSize : 1f;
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
            placedFurnitures.Remove(furniture);
            Destroy(furniture);
            RebuildGridOccupancy();
            MarkLayoutDirty();
        }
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

        // 网格尺寸随布局存档，扩建后重开仍保留
        if (gridSystem != null)
        {
            layout.gridWidth = gridSystem.gridSize.x;
            layout.gridHeight = gridSystem.gridSize.y;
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
                    furniture.transform.eulerAngles.y
                ));
            }
        }
        
        LayoutSaver.SaveLayout(layout);
    }
    
    /// <summary>
    /// 加载所有家具布局
    /// </summary>
    public void LoadAllFurniture(FurnitureDatabase database)
    {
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

        // 加载布局
        InnLayoutData layout = LayoutSaver.LoadLayout("inn_01");
        if (layout == null) return;

        // 先按存档恢复网格尺寸（旧存档没有该字段，保持场景当前尺寸），再逐件放家具
        if (gridSystem != null && layout.gridWidth > 0 && layout.gridHeight > 0)
        {
            if (IsPlausibleGridSize(layout.gridWidth, layout.gridHeight))
            {
                gridSystem.Expand(
                    layout.gridWidth - gridSystem.gridSize.x,
                    layout.gridHeight - gridSystem.gridSize.y);
            }
            else
            {
                // 尺寸只能是「基准 + n × 步长」，否则必然是改过基准尺寸/步长后的旧档。
                // 不拦的话会恢复出一个越界的尺寸，且 ExpandCount 反推错误会让每日客流凭空变多。
                Debug.LogWarning(
                    $"[FurniturePlacer] 存档网格 {layout.gridWidth}×{layout.gridHeight} 超出配置允许范围" +
                    $"（基准 {(config != null ? config.gridSize.x : 0)}×{(config != null ? config.gridSize.y : 0)}，" +
                    $"每次 +{(config != null ? config.expandStep : 0)}，" +
                    $"最多 {(config != null ? config.expandMaxTimes : 0)} 次），已忽略该字段。" +
                    "多半是调整过基准尺寸或扩建步长后的旧档，跑 F8 重开一局即可。");
            }
        }

        foreach (PlacedFurniture data in layout.furnitures)
        {
            FurnitureData furnitureData = database.GetFurnitureById(data.furnitureId);
            if (furnitureData != null)
            {
                GameObject newFurniture = Instantiate(furnitureData.prefab, data.GetPosition(), Quaternion.Euler(0, data.rotationY, 0));
                FurnitureItem item = newFurniture.AddComponent<FurnitureItem>();
                item.Initialize(furnitureData);
                AttachObstacle(newFurniture, furnitureData);

                placedFurnitures.Add(newFurniture);
            }
        }

        // 全部放完再一次性重建，避免逐件 OccupyCells 与列表不同步
        RebuildGridOccupancy();
    }

    /// <summary>
    /// 存档里的网格尺寸是否落在「基准 + n × 步长」的合法集合内（0 ≤ n ≤ expandMaxTimes）。
    /// 用于拦住调过基准尺寸/步长之后的旧档，避免恢复出越界尺寸、或让扩建次数反推偏大。
    /// </summary>
    private bool IsPlausibleGridSize(int width, int height)
    {
        if (config == null)
        {
            config = Resources.Load<InnConfig>("InnConfig");
        }

        if (config == null)
        {
            return true;   // 没有配置就不做判断，保持原行为
        }

        int step = Mathf.Max(1, config.expandStep);
        int maxTimes = Mathf.Max(0, config.expandMaxTimes);
        int dw = width - config.gridSize.x;
        int dh = height - config.gridSize.y;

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
        if (gridSystem == null)
        {
            return;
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

            occupancyBuffer.Add(new GridOccupancy(
                furniture.transform.position,
                GridSystem.GetFootprint(item.furnitureData.GridSizeInt, furniture.transform.eulerAngles.y)));
        }

        int conflicts = gridSystem.RebuildOccupancy(occupancyBuffer);

        // 重建是「按列表重算」，列表自身若已重叠（坏存档/手工改档）这里会如实暴露一次
        if (conflicts > 0 && !conflictReported)
        {
            conflictReported = true;
            Debug.LogWarning($"[FurniturePlacer] 重建占用表时发现 {conflicts} 个格子被多件家具同时占用，布局数据自身不一致（多来自坏存档或手工改档）。");
        }
    }
    
    private void SetMaterial(GameObject obj, Material mat)
    {
        if (obj == null || mat == null)
            return;

        // Renderer 位于子物体（如 Mesh）上，根物体本身无 Renderer。
        Renderer renderer = obj.GetComponentInChildren<Renderer>();
        if (renderer != null)
        {
            renderer.material = mat;
        }
    }
}