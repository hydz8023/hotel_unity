using UnityEngine;

/// <summary>
/// 员工场景实体：一个岗位一个对象（根 = 站位与朝向，子物体 Model = 人物 FBX）。
/// 只做「看得见」这一层：在岗显示、离岗隐藏、站位由 <see cref="InnStaffStations"/> 按家具位置算。
/// 在岗判定只读 InnDirector.IsStaffOnDuty —— 不在这里改任何雇佣/工资状态。
/// </summary>
public class InnStaffActor : MonoBehaviour
{
    public InnStaffRole role;

    /// <summary>挂上的人物模型根（FBX 实例；缺模型时是胶囊占位）。</summary>
    public Transform Model { get; private set; }

    /// <summary>该员工身上的全部渲染器（含模型多材质网格）。</summary>
    public Renderer[] Renderers { get; private set; }

    private Vector3 modelRestLocal;
    private CharacterAnim characterAnim;
    private CharacterAction action = CharacterAction.Idle;

    /// <summary>按岗位挂模型（重复调用会换模型）。层统一设为 Ignore Raycast（2），不挡家具/客人射线。</summary>
    public void Configure(InnStaffRole staffRole)
    {
        role = staffRole;
        gameObject.layer = 2;
        if (Model != null)
        {
            if (Application.isPlaying)
            {
                Destroy(Model.gameObject);
            }
            else
            {
                DestroyImmediate(Model.gameObject);
            }

            Model = null;
        }

        GameObject visual = CharacterVisuals.Attach(transform, CharacterVisuals.StaffModelId(staffRole), "Model");
        Model = visual != null ? visual.transform : null;
        characterAnim = visual != null ? visual.GetComponent<CharacterAnim>() : null;
        if (characterAnim != null)
        {
            characterAnim.SetAction(action);
        }

        modelRestLocal = Vector3.zero;
        if (Model != null)
        {
            Model.localPosition = modelRestLocal;
            Model.localRotation = Quaternion.identity;
        }

        Renderers = GetComponentsInChildren<Renderer>(true);
    }

    public void SetStation(Vector3 worldPosition, Quaternion worldRotation)
    {
        transform.SetPositionAndRotation(worldPosition, worldRotation);
    }

    /// <summary>
    /// 站姿微动：轻微上下起伏（幅度按米算），不碰根节点位置。
    /// 带骨骼动画的员工（厨子忙时颠勺 / 说书人开讲）由 Idle 动画的呼吸承担，整件不再额外起伏；只有胶囊占位才用。
    /// </summary>
    public void Animate(float time, float frequency, float amplitude)
    {
        if (Model == null)
        {
            return;
        }

        if (characterAnim != null && characterAnim.HasSkeleton)
        {
            return;
        }

        Vector3 p = modelRestLocal;
        p.y += Mathf.Abs(Mathf.Sin(time * frequency)) * amplitude;
        Model.localPosition = p;
    }

    /// <summary>
    /// 岗位动作：厨子忙时播颠勺（CharacterAction.Cook），其余默认 Idle。
    /// 由 InnStaffPresence 按在岗 / 忙闲每帧调；换岗换模型后沿用同一个动作。
    /// </summary>
    public void SetAction(CharacterAction value)
    {
        if (action == value)
        {
            return;
        }

        action = value;
        if (characterAnim != null)
        {
            characterAnim.SetAction(value);
        }
    }

    public void SetVisible(bool visible)
    {
        if (gameObject.activeSelf != visible)
        {
            gameObject.SetActive(visible);
        }
    }
}

/// <summary>
/// 员工站位解析（纯逻辑 + 读场景家具，不依赖运行帧）：
/// - 厨子：后院 → 站在灶台/蒸笼/烤炉右侧（+X 局部），面向设备；
/// - 掌柜：大堂 → 站在柜台后侧（+Z 局部，靠背墙一侧），面向大厅；
/// - 说书人：大堂 → 站在茶桌斜后方，面向茶桌；
/// - 护院：大堂 → 站在入口内侧，面向门口。
/// 房间里的家具还没摆好（开局场景加载顺序 / 自检环境）时退回开局家具的默认格位（同一套摆法）。
/// </summary>
public static class InnStaffStations
{
    /// <summary>大厅岗位面向客人/相机的大致朝向（和客人等待时一致）。</summary>
    public static readonly Vector3 CameraFacing = new Vector3(-0.64f, 0f, -0.77f).normalized;

    /// <summary>地板面抬高一点，脚底不埋进地板。</summary>
    public const float FloorLift = 0.02f;

    public struct Station
    {
        public InnZoneId zone;
        public Vector3 position;
        public Quaternion rotation;
    }

    public static Station Resolve(InnStaffRole role, GridSystem hallGrid, GridSystem courtyardGrid, FurniturePlacer placer)
    {
        switch (role)
        {
            case InnStaffRole.Cook:
                return ResolveCook(courtyardGrid, placer);
            case InnStaffRole.Steward:
                return ResolveSteward(hallGrid, placer);
            case InnStaffRole.Storyteller:
                return ResolveStoryteller(hallGrid, placer);
            case InnStaffRole.Guard:
                return ResolveGuard(hallGrid);
            default:
                return Fallback(hallGrid, InnZoneId.Hall, new Vector3(0f, 0f, -2f));
        }
    }

    private static Station ResolveCook(GridSystem grid, FurniturePlacer placer)
    {
        if (grid == null)
        {
            return new Station
            {
                zone = InnZoneId.Courtyard,
                position = Vector3.zero,
                rotation = Quaternion.LookRotation(CameraFacing, Vector3.up),
            };
        }

        GameObject station = FindKitchenStation(placer, (int)InnZoneId.Courtyard);
        Vector3 basePos;
        Quaternion baseRot = Quaternion.identity;
        if (station != null)
        {
            basePos = station.transform.position;
            baseRot = station.transform.rotation;
        }
        else if (!TryStarterPoint(grid, InnStarterLayout.StoveId, (int)InnZoneId.Courtyard, out basePos))
        {
            basePos = Vector3.zero;
        }

        Vector3 pos = basePos + baseRot * new Vector3(0.95f, 0f, 0.35f);
        pos.y = grid.BaseY + FloorLift;
        Quaternion rot = Quaternion.LookRotation(baseRot * Vector3.left, Vector3.up);
        return new Station { zone = InnZoneId.Courtyard, position = pos, rotation = rot };
    }

    private static Station ResolveSteward(GridSystem grid, FurniturePlacer placer)
    {
        GameObject counter = FindFurniture(placer, (int)InnZoneId.Hall, InnStarterLayout.CounterId);
        Vector3 basePos;
        Quaternion baseRot = Quaternion.identity;
        if (counter != null)
        {
            basePos = counter.transform.position;
            baseRot = counter.transform.rotation;
        }
        else if (!TryStarterPoint(grid, InnStarterLayout.CounterId, (int)InnZoneId.Hall, out basePos))
        {
            basePos = Vector3.zero;
        }

        // 柜台模型正面朝 -Z（朝向大厅），掌柜站柜台后侧 (+Z) 面向大厅
        Vector3 pos = basePos + baseRot * new Vector3(0f, 0f, 0.95f);
        pos.y = grid != null ? grid.BaseY + FloorLift : pos.y;
        Quaternion rot = Quaternion.LookRotation(baseRot * Vector3.back, Vector3.up);
        return new Station { zone = InnZoneId.Hall, position = pos, rotation = rot };
    }

    private static Station ResolveStoryteller(GridSystem grid, FurniturePlacer placer)
    {
        GameObject table = FindFurniture(placer, (int)InnZoneId.Hall, InnStarterLayout.TableId);
        Vector3 tablePos;
        Quaternion tableRot = Quaternion.identity;
        if (table != null)
        {
            tablePos = table.transform.position;
            tableRot = table.transform.rotation;
        }
        else if (!TryStarterPoint(grid, InnStarterLayout.TableId, (int)InnZoneId.Hall, out tablePos))
        {
            tablePos = Vector3.zero;
        }

        Vector3 pos = tablePos + tableRot * new Vector3(0.95f, 0f, 0.95f);
        pos.y = grid != null ? grid.BaseY + FloorLift : pos.y;
        Vector3 toTable = tablePos - pos;
        toTable.y = 0f;
        Quaternion rot = toTable.sqrMagnitude > 0.0004f
            ? Quaternion.LookRotation(toTable.normalized, Vector3.up)
            : Quaternion.LookRotation(CameraFacing, Vector3.up);
        return new Station { zone = InnZoneId.Hall, position = pos, rotation = rot };
    }

    private static Station ResolveGuard(GridSystem grid)
    {
        if (grid == null)
        {
            return new Station
            {
                zone = InnZoneId.Hall,
                position = Vector3.zero,
                rotation = Quaternion.LookRotation(CameraFacing, Vector3.up),
            };
        }

        // 入口格内侧半步：不挡客人进门的排队线，又能守住门口
        Vector3 entry = grid.EntryWorldPosition;
        Vector3 pos = entry + new Vector3(0.9f, 0f, 0.6f);
        pos.y = grid.BaseY + FloorLift;
        Vector3 look = entry - pos;
        look.y = 0f;
        Quaternion rot = look.sqrMagnitude > 0.0004f
            ? Quaternion.LookRotation(look.normalized, Vector3.up)
            : Quaternion.LookRotation(CameraFacing, Vector3.up);
        return new Station { zone = InnZoneId.Hall, position = pos, rotation = rot };
    }

    private static Station Fallback(GridSystem grid, InnZoneId zone, Vector3 offset)
    {
        Vector3 pos = grid != null ? grid.EntryWorldPosition + offset : offset;
        if (grid != null)
        {
            pos.y = grid.BaseY + FloorLift;
        }

        return new Station
        {
            zone = zone,
            position = pos,
            rotation = Quaternion.LookRotation(CameraFacing, Vector3.up),
        };
    }

    private static GameObject FindFurniture(FurniturePlacer placer, int zone, string furnitureId)
    {
        if (placer == null || placer.PlacedObjects == null)
        {
            return null;
        }

        System.Collections.Generic.IReadOnlyList<GameObject> placed = placer.PlacedObjects;
        for (int i = 0; i < placed.Count; i++)
        {
            GameObject go = placed[i];
            if (go == null)
            {
                continue;
            }

            FurnitureItem item = go.GetComponent<FurnitureItem>();
            if (item == null || item.furnitureData == null || item.zone != zone)
            {
                continue;
            }

            if (item.furnitureData.furnitureId == furnitureId)
            {
                return go;
            }
        }

        return null;
    }

    private static GameObject FindKitchenStation(FurniturePlacer placer, int zone)
    {
        if (placer == null || placer.PlacedObjects == null)
        {
            return null;
        }

        System.Collections.Generic.IReadOnlyList<GameObject> placed = placer.PlacedObjects;
        for (int i = 0; i < placed.Count; i++)
        {
            GameObject go = placed[i];
            if (go == null)
            {
                continue;
            }

            FurnitureItem item = go.GetComponent<FurnitureItem>();
            if (item == null || item.furnitureData == null || item.zone != zone)
            {
                continue;
            }

            if (item.furnitureData.kitchenStation != KitchenStation.None)
            {
                return go;
            }
        }

        return null;
    }

    /// <summary>开局家具落位（与 InnStarterLayout.BuildLayout 同一套公式）：按格子索引算世界坐标。</summary>
    private static bool TryStarterPoint(GridSystem grid, string furnitureId, int zone, out Vector3 position)
    {
        position = Vector3.zero;
        if (grid == null)
        {
            return false;
        }

        for (int i = 0; i < InnStarterLayout.Items.Length; i++)
        {
            StarterPlacement item = InnStarterLayout.Items[i];
            if (item.furnitureId != furnitureId || item.zone != zone)
            {
                continue;
            }

            Vector2 corner = new Vector2(
                grid.gridOrigin.x - grid.gridSize.x * grid.cellSize * 0.5f,
                grid.gridOrigin.y - grid.gridSize.y * grid.cellSize * 0.5f);
            position = new Vector3(
                corner.x + item.cellX * grid.cellSize,
                grid.BaseY,
                corner.y + item.cellZ * grid.cellSize);
            return true;
        }

        return false;
    }
}
