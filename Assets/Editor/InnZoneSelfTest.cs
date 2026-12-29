using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 三区自检（Phase 1：大堂 / 二楼 / 后院）。菜单：Tools/客栈/自检 三区。
///
/// 只查「改了不报错但会坏」的东西：
/// 1) InnZoneId 枚举值（写进存档，发布后不许改）；
/// 2) 存档 v12 的 zone / y 往返，撤销栈克隆与判等要把 zone/y 一起比；
/// 3) GridSystem.BaseY：抬高后的网格吸附、取格、入口、占用校验都得落在分区地面；
/// 4) InnZoneManager.BuildZones：三区位置 / 尺寸 / 网格独立，Switch 的返回值与事件；
/// 5) 合体（A 方案）后页签已删：点选网格单元 / 楼梯格能切区，二楼未展开时不参与点选；
/// 6) 环境预制体里 SecondFloor / Courtyard 子根的位置与 InnShell 分区号；
/// 7) Phase 2：家具 allowedZoneMask（区域过滤）、开局配置 1 桌 4 凳 1 柜台 = 5 餐位、starter 不可拆。
/// </summary>
public static class InnZoneSelfTest
{
    private const string PrefabPath = "Assets/Prefabs/Environments/InnEnvironment_Default.prefab";
    private const string TongfuPrefabPath = "Assets/Prefabs/Environments/InnEnvironment_Tongfu.prefab";

    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 三区")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckEnum();
        CheckSaveRoundTrip();
        CheckHistory();
        CheckGridBaseY();
        CheckZoneManager();
        CheckPrefabZoneRoots();
        CheckAllowedZones();
        CheckStarterLayout();
        CheckStarterCannotBeRemoved();
        CheckZoneExpansionDefaults();
        CheckTongfuEnvironment();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== 三区自检 ===");
        sb.AppendLine($"通过 {passed} 项，失败 {failures.Count} 项");
        for (int i = 0; i < failures.Count; i++)
        {
            sb.AppendLine("  ✗ " + failures[i]);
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

    // ── 枚举值写入存档，不能变 ─────────────────────
    private static void CheckEnum()
    {
        Check("InnZoneId.Hall = 0", (int)InnZoneId.Hall == 0);
        Check("InnZoneId.SecondFloor = 1", (int)InnZoneId.SecondFloor == 1);
        Check("InnZoneId.Courtyard = 2", (int)InnZoneId.Courtyard == 2);
    }

    // ── 存档 v12：zone / y 往返 ───────────────────
    private static void CheckSaveRoundTrip()
    {
        Check("存档版本 = 14（Phase 6 按区扩建：二/后院网格尺寸）", InnLayoutData.CurrentVersion == 14);

        InnLayoutData data = new InnLayoutData();
        data.furnitures.Add(new PlacedFurniture("bed_single", new Vector3(1.5f, 3.2f, -0.5f), 90f, 1));
        data.furnitures.Add(new PlacedFurniture("table_wood", new Vector3(-1f, 0f, 2f), 0f));
        data.gridWidth = 9;
        data.gridHeight = 9;
        data.secondFloorGridWidth = 7;
        data.secondFloorGridHeight = 7;
        data.courtyardGridWidth = 6;
        data.courtyardGridHeight = 6;

        string json = JsonUtility.ToJson(data);
        InnLayoutData back = JsonUtility.FromJson<InnLayoutData>(json);

        Check("存档往返保留家具数量", back.furnitures.Count == 2);
        if (back.furnitures.Count != 2)
        {
            return;
        }

        PlacedFurniture bed = back.furnitures[0];
        Check("存档往返保留 zone", bed.zone == 1);
        Check("存档往返保留 y", Mathf.Abs(bed.y - 3.2f) < 0.001f);
        Check("GetPosition 还原三维坐标",
            (bed.GetPosition() - new Vector3(1.5f, 3.2f, -0.5f)).sqrMagnitude < 1e-6f);
        Check("3 参构造默认 zone=0", back.furnitures[1].zone == 0);
        Check("3 参构造 y 取 pos.y", Mathf.Abs(back.furnitures[1].y) < 0.001f);
        Check("存档往返保留大堂网格尺寸（v14）", back.gridWidth == 9 && back.gridHeight == 9);
        Check("存档往返保留二/后院网格尺寸（v14）",
            back.secondFloorGridWidth == 7 && back.secondFloorGridHeight == 7
            && back.courtyardGridWidth == 6 && back.courtyardGridHeight == 6);
    }

    // ── 撤销栈：克隆与判等都要带 zone/y ─────────────
    private static void CheckHistory()
    {
        List<PlacedFurniture> a = new List<PlacedFurniture>
        {
            new PlacedFurniture("bed_single", new Vector3(0f, 3.2f, 0f), 0f, 1),
        };
        List<PlacedFurniture> b = LayoutHistory.Clone(a);

        Check("Clone 保留 zone", b.Count == 1 && b[0].zone == 1);
        Check("Clone 保留 y", b.Count == 1 && Mathf.Abs(b[0].y - 3.2f) < 0.001f);
        Check("同一份布局判等", LayoutHistory.SameLayout(a, b));

        b[0].zone = 0;
        Check("zone 变化能判出布局不同", !LayoutHistory.SameLayout(a, b));
        b[0].zone = 1;
        b[0].y = 0f;
        Check("y 变化能判出布局不同", !LayoutHistory.SameLayout(a, b));
    }

    // ── GridSystem.BaseY：抬高后的网格 ─────────────
    private static void CheckGridBaseY()
    {
        GameObject go = new GameObject("ZoneSelfTest_Grid");
        try
        {
            go.transform.position = new Vector3(0f, 3.2f, 0f);
            GridSystem grid = go.AddComponent<GridSystem>();
            grid.cellSize = 1f;
            grid.gridSize = new Vector2Int(5, 5);
            grid.gridOrigin = Vector2.zero;
            grid.entryCell = Vector2Int.zero;

            Check("BaseY = transform.position.y", Mathf.Approximately(grid.BaseY, 3.2f));
            Check("SnapToGrid 落在分区地面",
                Mathf.Approximately(grid.SnapToGrid(new Vector3(0.4f, 9f, -0.6f)).y, 3.2f));

            Vector3 center = grid.CellToWorld(new Vector2Int(2, 2));
            Check("5×5 中心格在分区中心 (0, 3.2, 0)",
                (center - new Vector3(0f, 3.2f, 0f)).sqrMagnitude < 1e-6f);
            Check("入口格高度 = BaseY", Mathf.Approximately(grid.EntryWorldPosition.y, 3.2f));
            Check("CellRectCenter 高度 = BaseY",
                Mathf.Approximately(grid.CellRectCenter(1, 1, 2, 2).y, 3.2f));
            Check("WorldBounds 中心随 BaseY 抬高",
                Mathf.Approximately(grid.WorldBounds.center.y, 3.2f + 3f));
            Check("占用表按分区地面校验位置",
                grid.IsPositionAvailable(grid.CellToWorld(new Vector2Int(2, 2)), Vector2Int.one));
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    // ── InnZoneManager：建三区 + 切区 ──────────────
    private static void CheckZoneManager()
    {
        GameObject hallGo = new GameObject("ZoneSelfTest_Hall");
        GameObject managerGo = new GameObject("ZoneSelfTest_Manager");
        GameObject hudGo = new GameObject("ZoneSelfTest_Hud", typeof(RectTransform));
        try
        {
            GridSystem hallGrid = hallGo.AddComponent<GridSystem>();
            hallGrid.cellSize = 1f;
            hallGrid.gridSize = new Vector2Int(5, 5);
            hallGrid.gridOrigin = Vector2.zero;
            hallGrid.entryCell = Vector2Int.zero;

            InnZoneManager manager = managerGo.AddComponent<InnZoneManager>();
            SerializedObject so = new SerializedObject(manager);
            so.FindProperty("hallGrid").objectReferenceValue = hallGrid;
            so.ApplyModifiedPropertiesWithoutUndo();

            manager.BuildZones();
            Check("三区建成", manager.Zones.Count == 3);
            Check("初始在大堂", manager.CurrentZoneId == InnZoneId.Hall);

            InnZone hall = manager.Find(InnZoneId.Hall);
            InnZone second = manager.Find(InnZoneId.SecondFloor);
            InnZone yard = manager.Find(InnZoneId.Courtyard);
            Check("三区都能找到", hall != null && second != null && yard != null);
            if (hall == null || second == null || yard == null)
            {
                return;
            }

            Check("区域名：大堂 / 二楼 / 后院",
                hall.displayName == "大堂" && second.displayName == "二楼" && yard.displayName == "后院");
            Check("大堂地面 y = 0", Mathf.Approximately(hall.FloorY, 0f));
            Check("二楼地面 y = 3.2", Mathf.Approximately(second.FloorY, 3.2f));
            Check("后院地面 y = 0", Mathf.Approximately(yard.FloorY, 0f));
            Check("二楼中心 (0, 3.2, 0)",
                (second.CenterWorld - new Vector3(0f, 3.2f, 0f)).sqrMagnitude < 1e-6f);
            Check("后院中心 (-2, 0, 7.87)",
                (yard.CenterWorld - new Vector3(-2f, 0f, 7.87f)).sqrMagnitude < 1e-6f);
            Check("三区网格互相独立",
                hall.grid != null && second.grid != null && yard.grid != null
                && hall.grid != second.grid && second.grid != yard.grid && hall.grid != yard.grid);
            Check("分区网格尺寸：二楼 9×9 / 后院 5×5、格子 1 米",
                second.grid.gridSize == new Vector2Int(9, 9) && yard.grid.gridSize == new Vector2Int(5, 5)
                && Mathf.Approximately(second.grid.cellSize, 1f) && Mathf.Approximately(yard.grid.cellSize, 1f));
            Check("分区网格原点世界 XZ：二楼 (0, 0) / 后院 (-2, 7.87)",
                second.grid.gridOrigin == Vector2.zero && yard.grid.gridOrigin == new Vector2(-2f, 7.87f));
            Check("二楼与后院网格挂在管理器下",
                second.grid.transform.parent == managerGo.transform
                && yard.grid.transform.parent == managerGo.transform);

            int events = 0;
            InnZone lastZone = null;
            manager.OnZoneChanged += z => { events++; lastZone = z; };

            Check("重复切到当前区返回 false", !manager.Switch(InnZoneId.Hall) && events == 0);
            Check("切到二楼返回 true", manager.Switch(InnZoneId.SecondFloor) && manager.CurrentZoneId == InnZoneId.SecondFloor);
            Check("切区触发一次事件且参数是二楼", events == 1 && lastZone == second);
            Check("二楼是当前区时再切二楼不重复触发", !manager.Switch(InnZoneId.SecondFloor) && events == 1);
            Check("切到后院", manager.Switch(InnZoneId.Courtyard) && manager.CurrentZoneId == InnZoneId.Courtyard && events == 2);
            Check("非法分区号不改当前区", !manager.Switch(99) && manager.CurrentZoneId == InnZoneId.Courtyard);
            Check("切回大堂", manager.Switch(InnZoneId.Hall) && manager.CurrentZoneId == InnZoneId.Hall && events == 3);

            // 合体后页签/数字键已删：切区靠点选网格 / 楼梯格 / 放置预览悬停
            Check("HUD 下没有区域页签", hudGo.transform.Find("ZoneTabBar") == null
                && GameObject.Find("ZoneTabBar") == null);

            Ray Down(Vector3 world)
            {
                return new Ray(world + Vector3.up * 8f, Vector3.down);
            }

            Check("大堂状态：点大堂格命中大堂 (2, 2)",
                manager.TryPickZoneCell(Down(hall.grid.CellToWorld(new Vector2Int(2, 2))),
                    out InnZoneId pickZone, out Vector2Int pickCell)
                && pickZone == InnZoneId.Hall && pickCell == new Vector2Int(2, 2));
            Check("大堂状态：点后院格命中后院 (1, 1)",
                manager.TryPickZoneCell(Down(yard.grid.CellToWorld(new Vector2Int(1, 1))),
                    out pickZone, out pickCell)
                && pickZone == InnZoneId.Courtyard && pickCell == new Vector2Int(1, 1));

            manager.Switch(InnZoneId.SecondFloor);
            Check("二楼展开状态：点二楼格命中二楼 (2, 2)",
                manager.TryPickZoneCell(Down(second.grid.CellToWorld(new Vector2Int(2, 2))),
                    out pickZone, out pickCell)
                && pickZone == InnZoneId.SecondFloor && pickCell == new Vector2Int(2, 2));
            manager.Switch(InnZoneId.Hall);

            Check("楼梯格：大堂 (7,1)/(7,2) 是楼梯，(1,8) 不是",
                InnStairs.IsStairCell(InnZoneId.Hall, 7, 1)
                && InnStairs.IsStairCell(InnZoneId.Hall, 7, 2)
                && !InnStairs.IsStairCell(InnZoneId.Hall, 1, 8));
            Check("楼梯格：后院没有楼梯格",
                !InnStairs.IsStairCell(InnZoneId.Courtyard, 7, 1)
                && !InnStairs.IsStairCell(InnZoneId.Courtyard, 7, 2));
        }
        finally
        {
            Object.DestroyImmediate(hudGo);
            Object.DestroyImmediate(managerGo);
            Object.DestroyImmediate(hallGo);
        }
    }

    // ── 环境预制体：三区子根与 InnShell 分区号 ────────
    private static void CheckPrefabZoneRoots()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        Check("默认环境预制体存在", prefab != null);
        if (prefab == null)
        {
            return;
        }

        Check("预制体根上有 InnShell 且分区号 0",
            prefab.GetComponent<InnShell>() != null && prefab.GetComponent<InnShell>().ZoneIndex == 0);

        Transform second = prefab.transform.Find("SecondFloor");
        Transform yard = prefab.transform.Find("Courtyard");
        Check("预制体有 SecondFloor 子根", second != null);
        Check("预制体有 Courtyard 子根", yard != null);
        if (second == null || yard == null)
        {
            return;
        }

        Check("SecondFloor 局部位置 (0, 3.2, 0)",
            (second.localPosition - InnZoneManager.DefaultSecondFloorOrigin).sqrMagnitude < 1e-6f);
        Check("Courtyard 局部位置 (-2, 0, 7.87)",
            (yard.localPosition - InnZoneManager.DefaultCourtyardOrigin).sqrMagnitude < 1e-6f);

        InnShell secondShell = second.GetComponent<InnShell>();
        InnShell yardShell = yard.GetComponent<InnShell>();
        Check("SecondFloor 挂 InnShell(zone=1)", secondShell != null && secondShell.ZoneIndex == 1);
        Check("Courtyard 挂 InnShell(zone=2)", yardShell != null && yardShell.ZoneIndex == 2);
        Check("两区都烘了 Shell 子节点",
            second.Find("Shell") != null && yard.Find("Shell") != null);
        Check("大堂烘焙尺寸 = 9×9",
            prefab.GetComponent<InnShell>().BakedSize == InnZoneManager.DefaultHallGridSize);
        Check("二楼烘焙尺寸 = 9×9 / 后院烘焙尺寸 = 5×5",
            (secondShell == null || secondShell.BakedSize == InnZoneManager.DefaultSecondFloorSize)
            && (yardShell == null || yardShell.BakedSize == InnZoneManager.DefaultCourtyardSize));
    }


    // ── Phase 2：分区过滤（allowedZoneMask） ──────────
    private static void CheckAllowedZones()
    {
        Check("分区标签：大堂 / 二楼 / 后院",
            InnZones.Label(0) == "大堂" && InnZones.Label(1) == "二楼" && InnZones.Label(2) == "后院");
        Check("分区数量 = 3", InnZones.Count == 3);

        Dictionary<string, FurnitureData> assets = LoadFurnitureAssets();
        Check("家具库有 21 件（17 + 板凳 + 蒸笼/烤炉/狗窝）", assets.Count == 21);

        // 每个资产的掩码只能落在三区内（或不限 = 0）
        bool maskValid = true;
        foreach (KeyValuePair<string, FurnitureData> pair in assets)
        {
            if ((pair.Value.allowedZoneMask & ~FurnitureData.ZoneMaskAll) != 0)
            {
                maskValid = false;
                failures.Add($"allowedZoneMask 有非法位：{pair.Key} = {pair.Value.allowedZoneMask}");
            }
        }
        Check("所有家具 allowedZoneMask 只含 1/2/4 位", maskValid);

        CheckZone(assets, "table_01", InnZoneId.Hall, true, "木桌只能在大堂");
        CheckZone(assets, "stool_01", InnZoneId.Hall, true, "板凳只能在大堂");
        CheckZone(assets, "chair_01", InnZoneId.Hall, true, "木椅只能在大堂");
        CheckZone(assets, "table_02", InnZoneId.Hall, true, "方桌只能在大堂");
        CheckZone(assets, "bench_01", InnZoneId.Hall, true, "长凳只能在大堂");
        CheckZone(assets, "counter_01", InnZoneId.Hall, true, "柜台只能在大堂");
        CheckZone(assets, "bed_01", InnZoneId.SecondFloor, true, "木床能在二楼");
        CheckZone(assets, "bed_02", InnZoneId.SecondFloor, true, "雕花床能在二楼");
        CheckZone(assets, "screen_01", InnZoneId.SecondFloor, true, "屏风能在二楼");
        CheckZone(assets, "weapon_rack_01", InnZoneId.SecondFloor, true, "兵器架能在二楼");
        CheckZone(assets, "weapon_rack_02", InnZoneId.SecondFloor, true, "刀枪架能在二楼");
        CheckZone(assets, "stove_01", InnZoneId.Courtyard, true, "灶台能在后院");
        CheckZone(assets, "stove_02", InnZoneId.Courtyard, true, "大灶能在后院");
        CheckZone(assets, "cabinet_01", InnZoneId.Courtyard, true, "橱柜能在后院");
        CheckZone(assets, "shelf_01", InnZoneId.Courtyard, true, "货架能在后院");
        CheckZone(assets, "rug_01", InnZoneId.Hall, true, "地毯能在大堂");
        CheckZone(assets, "rug_01", InnZoneId.SecondFloor, true, "地毯能在二楼");
        CheckZone(assets, "lantern_01", InnZoneId.Courtyard, true, "灯笼通用");
        CheckZone(assets, "vase_01", InnZoneId.Courtyard, true, "花瓶通用");

        // 反向：住宿件不进大堂、厨房设备不进大堂与二楼、桌椅不进二楼
        CheckZone(assets, "bed_01", InnZoneId.Hall, false, "木床不能摆大堂");
        CheckZone(assets, "bed_02", InnZoneId.Courtyard, false, "雕花床不能摆后院");
        CheckZone(assets, "stove_01", InnZoneId.Hall, false, "灶台不能摆大堂");
        CheckZone(assets, "stove_02", InnZoneId.SecondFloor, false, "大灶不能摆二楼");
        CheckZone(assets, "cabinet_01", InnZoneId.Hall, false, "橱柜不能摆大堂");
        CheckZone(assets, "shelf_01", InnZoneId.SecondFloor, false, "货架不能摆二楼");
        CheckZone(assets, "table_01", InnZoneId.SecondFloor, false, "木桌不能摆二楼");
        CheckZone(assets, "counter_01", InnZoneId.Courtyard, false, "柜台不能摆后院");

        // 文案与过滤：被限制的家具要写出「仅可摆：…」，BuildRules 按区过滤掉
        FurnitureData bed = Get(assets, "bed_01");
        if (bed != null)
        {
            string text = InnFurnitureInfo.FunctionText(bed);
            Check("床的功能行写「仅可摆：二楼」", text.Contains("仅可摆：二楼"));
            Check("床的 AllowedZoneText = 二楼", bed.AllowedZoneText() == "二楼");
            Check("床的 FirstAllowedZone = 1", bed.FirstAllowedZone() == 1);
            Check("床在大堂被 BuildRules 拦下",
                InnBuildRules.Check(bed, 99, 999, (int)InnZoneId.Hall).block == InnBuildBlock.WrongZone);
            Check("床在二楼通过区域校验",
                InnBuildRules.Check(bed, 99, 999, (int)InnZoneId.SecondFloor).block != InnBuildBlock.WrongZone);
            Check("区域提示带家具名与目标区",
                InnBuildRules.ZoneBlockText(bed, (int)InnZoneId.Hall).Contains("二楼"));
            Check("BuildRules 三参 Check 不限区（旧行为）",
                InnBuildRules.Check(bed, 99, 999).block == InnBuildBlock.None);
        }

        List<FurnitureData> all = new List<FurnitureData>(assets.Values);
        List<InnBuildCategory> hallCategories = InnBuildRules.CollectCategories(all, (int)InnZoneId.Hall);
        bool hallHasBed = false, hallHasStove = false;
        for (int i = 0; i < hallCategories.Count; i++)
        {
            if (hallCategories[i].category == FurnitureCategory.Bed) hallHasBed = true;
            if (hallCategories[i].category == FurnitureCategory.Stove) hallHasStove = true;
        }
        Check("大堂的建造分类里没有床铺", !hallHasBed);
        Check("大堂的建造分类里没有灶台", !hallHasStove);
        Check("大堂的建造分类里仍有桌椅",
            hallCategories.Exists(c => c.category == FurnitureCategory.TableAndChair));

        List<FurnitureData> hallStoves = InnBuildRules.CollectItems(all, FurnitureCategory.Stove, (int)InnZoneId.Hall);
        Check("大堂的灶台列表为空", hallStoves.Count == 0);
        List<FurnitureData> yardStoves = InnBuildRules.CollectItems(all, FurnitureCategory.Stove, (int)InnZoneId.Courtyard);
        Check("后院能列出台灶/大灶", yardStoves.Count == 2);
        Check("大堂被过滤掉的家具件数 > 0",
            InnBuildRules.CountHiddenInZone(all, (int)InnZoneId.Hall) > 0);
        Check("提示文案写明切区", InnBuildRules.ZoneFilterHint((int)InnZoneId.Hall, 5).Contains("切区"));
        Check("没有隐藏件时不提示", InnBuildRules.ZoneFilterHint((int)InnZoneId.Hall, 0) == string.Empty);
    }

    private static void CheckZone(Dictionary<string, FurnitureData> assets, string id, InnZoneId zone,
        bool expected, string label)
    {
        FurnitureData data = Get(assets, id);
        bool actual = data != null && data.AllowsZone((int)zone);
        Check(label, actual == expected);
    }

    private static FurnitureData Get(Dictionary<string, FurnitureData> assets, string id)
    {
        assets.TryGetValue(id, out FurnitureData data);
        return data;
    }

    private static Dictionary<string, FurnitureData> LoadFurnitureAssets()
    {
        Dictionary<string, FurnitureData> map = new Dictionary<string, FurnitureData>();
        string[] guids = AssetDatabase.FindAssets("t:FurnitureData", new[] { "Assets/Data" });
        for (int i = 0; i < guids.Length; i++)
        {
            FurnitureData data = AssetDatabase.LoadAssetAtPath<FurnitureData>(
                AssetDatabase.GUIDToAssetPath(guids[i]));
            if (data != null && !string.IsNullOrEmpty(data.furnitureId))
            {
                map[data.furnitureId] = data;
            }
        }

        return map;
    }

    // ── Phase 2：开局配置（1 桌 4 凳 1 柜台，5 餐位） ──
    private static void CheckStarterLayout()
    {
        Check("初始配置共 7 件（大堂 6 + 后院土灶 1）", InnStarterLayout.Items.Length == 7);
        Check("初始配置：木桌 ×1", InnStarterLayout.CountOf(InnStarterLayout.TableId) == 1);
        Check("初始配置：板凳 ×4", InnStarterLayout.CountOf(InnStarterLayout.StoolId) == 4);
        Check("初始配置：柜台 ×1", InnStarterLayout.CountOf(InnStarterLayout.CounterId) == 1);
        Check("初始配置：土灶 ×1（Phase 5）", InnStarterLayout.CountOf(InnStarterLayout.StoveId) == 1);
        Check("默认分区常量仍是 Hall", InnStarterLayout.Zone == (int)InnZoneId.Hall);

        Check("木桌是 starter", InnStarterLayout.IsStarterFurniture("table_01"));
        Check("板凳是 starter", InnStarterLayout.IsStarterFurniture("stool_01"));
        Check("柜台是 starter", InnStarterLayout.IsStarterFurniture("counter_01"));
        Check("土灶是 starter", InnStarterLayout.IsStarterFurniture("stove_01"));
        Check("床不是 starter", !InnStarterLayout.IsStarterFurniture("bed_01"));
        Check("空 id 不是 starter", !InnStarterLayout.IsStarterFurniture(null));

        Dictionary<string, FurnitureData> assets = LoadFurnitureAssets();

        FurnitureData table = Get(assets, "table_01");
        FurnitureData stool = Get(assets, "stool_01");
        FurnitureData counter = Get(assets, "counter_01");
        Check("木桌资产存在且餐位 = 1", table != null && table.diningSeats == 1);
        Check("板凳资产存在且餐位 = 1", stool != null && stool.diningSeats == 1);
        Check("板凳单价 8–10 两", stool != null && stool.price >= 8 && stool.price <= 10);
        Check("凳子带 Dining 标签", stool != null && stool.providesTags.Contains(FurnitureTag.Dining));
        Check("柜台降级为 1 级可买（掌柜工位）", counter != null && counter.requiredRank == 1);
        Check("柜台价格降到 100 两以内", counter != null && counter.price > 0 && counter.price < 100);

        // 餐位口径：木桌 1 + 4 张板凳 = 5 餐位（对齐 EconomyCheck 的 startSeats = 5）
        // Phase 5：土灶在后院，不占餐位；每件 starter 必须能摆在自己分区
        int seats = 0;
        bool allAllowedInOwnZone = true;
        int hallCount = 0;
        int courtyardCount = 0;
        for (int i = 0; i < InnStarterLayout.Items.Length; i++)
        {
            StarterPlacement placement = InnStarterLayout.Items[i];
            FurnitureData data = Get(assets, placement.furnitureId);
            if (data == null)
            {
                allAllowedInOwnZone = false;
                continue;
            }

            if (placement.zone == (int)InnZoneId.Hall)
            {
                seats += data.diningSeats;
                hallCount++;
            }
            else if (placement.zone == (int)InnZoneId.Courtyard)
            {
                courtyardCount++;
            }

            if (!data.AllowsZone(placement.zone))
            {
                allAllowedInOwnZone = false;
            }
        }
        Check("开局餐位 = 木桌 1 + 板凳 4 = 5", seats == 5);
        Check("初始配置：大堂 6 件 + 后院 1 件", hallCount == 6 && courtyardCount == 1);
        Check("初始家具都能摆在自己分区", allAllowedInOwnZone);

        FurnitureData stove = Get(assets, InnStarterLayout.StoveId);
        Check("土灶是土灶工位（Phase 5）", stove != null && stove.kitchenStation == KitchenStation.Stove);
        Check("土灶带 Kitchen 标签", stove != null && stove.providesTags.Contains(FurnitureTag.Kitchen));
        Check("土灶只许摆后院", stove != null && stove.allowedZoneMask == FurnitureData.ZoneMaskCourtyard);

        // 落位：9×9 大堂 + 5×5 后院各自互不重叠、不出界、带对分区（V2 大堂 9×9）
        GameObject hallGo = new GameObject("StarterLayoutTest_HallGrid");
        GameObject yardGo = new GameObject("StarterLayoutTest_YardGrid");
        try
        {
            GridSystem hall = hallGo.AddComponent<GridSystem>();
            hall.cellSize = 1f;
            hall.gridOrigin = Vector2.zero;
            hall.gridSize = InnZoneManager.DefaultHallGridSize;
            hall.entryCell = Vector2Int.zero;

            GridSystem yard = yardGo.AddComponent<GridSystem>();
            yard.cellSize = 1f;
            yard.gridOrigin = new Vector2(InnZoneManager.DefaultCourtyardOrigin.x, InnZoneManager.DefaultCourtyardOrigin.z);
            yard.gridSize = InnZoneManager.DefaultCourtyardSize;
            yard.entryCell = Vector2Int.zero;

            List<PlacedFurniture> layout = InnStarterLayout.BuildLayout(hall, yard);
            Check("BuildLayout 产出 7 件", layout.Count == 7);

            List<GridOccupancy> hallOcc = new List<GridOccupancy>();
            List<GridOccupancy> yardOcc = new List<GridOccupancy>();
            bool inBounds = true;
            bool zoneOk = true;
            for (int i = 0; i < layout.Count; i++)
            {
                PlacedFurniture p = layout[i];
                FurnitureData data = Get(assets, p.furnitureId);
                if (data == null)
                {
                    inBounds = false;
                    continue;
                }

                bool isYard = p.zone == (int)InnZoneId.Courtyard;
                if (p.zone != (int)InnZoneId.Hall && !isYard)
                {
                    zoneOk = false;
                }

                GridSystem grid = isYard ? yard : hall;
                Vector2Int footprint = GridSystem.GetFootprint(data.GridSizeInt, p.rotationY);
                Vector3 pos = p.GetPosition();
                Check($"{p.furnitureId} #{i} 落在自己分区地面", Mathf.Approximately(pos.y, grid.BaseY));

                Vector2Int[] cells = grid.GetOccupiedCells(pos, footprint);
                for (int c = 0; c < cells.Length; c++)
                {
                    if (cells[c].x < 0 || cells[c].x >= grid.gridSize.x
                        || cells[c].y < 0 || cells[c].y >= grid.gridSize.y)
                    {
                        inBounds = false;
                    }
                }

                (isYard ? yardOcc : hallOcc).Add(new GridOccupancy(pos, footprint));
            }

            Check("初始家具带对分区（大堂/后院）", zoneOk);
            Check("初始家具全部落在各自网格内（大堂 9×9 / 后院 5×5）", inBounds);
            Check("大堂初始家具互不重叠（占用表冲突 = 0）", hall.RebuildOccupancy(hallOcc) == 0);
            Check("后院初始家具互不重叠（占用表冲突 = 0）", yard.RebuildOccupancy(yardOcc) == 0);
            Check("只传大堂网格时跳过后院件（返回 6 件）", InnStarterLayout.BuildLayout(hall, null).Count == 6);
        }
        finally
        {
            Object.DestroyImmediate(hallGo);
            Object.DestroyImmediate(yardGo);
        }
    }

    // ── Phase 6：三区基准尺寸与按区扩建默认值 ──────────
    private static void CheckZoneExpansionDefaults()
    {
        InnConfig config = AssetDatabase.LoadAssetAtPath<InnConfig>("Assets/Resources/InnConfig.asset");
        Check("InnConfig 资产存在", config != null);
        if (config == null)
        {
            return;
        }

        Check("大堂基准尺寸 9×9", config.gridSize == InnZoneManager.DefaultHallGridSize);
        Check("二楼基准尺寸 9×9", config.secondFloorGridSize == InnZoneManager.DefaultSecondFloorSize);
        Check("后院基准尺寸 5×5", config.courtyardGridSize == InnZoneManager.DefaultCourtyardSize);
        Check("每区最多扩建 2 次（大堂 9→11 / 二楼 9→11 / 后院 5→7）", config.expandMaxTimes == 2);
        Check("每次扩建 +1 格", config.expandStep == 1);

        GridSystem hall = InnZoneManager.ResolveHallGrid();
        Check("场景大堂网格 = 9×9", hall != null && hall.gridSize == InnZoneManager.DefaultHallGridSize);

        // 楼梯：V2 两区同一格 (7,1)，世界 XZ 对齐在 (3, -3)
        GameObject hallGo = new GameObject("ZoneExpansionTest_HallGrid");
        GameObject secondGo = new GameObject("ZoneExpansionTest_SecondGrid");
        try
        {
            GridSystem hallGrid = hallGo.AddComponent<GridSystem>();
            hallGrid.cellSize = 1f;
            hallGrid.gridOrigin = Vector2.zero;
            hallGrid.gridSize = InnZoneManager.DefaultHallGridSize;

            GridSystem secondGrid = secondGo.AddComponent<GridSystem>();
            secondGrid.cellSize = 1f;
            secondGrid.gridOrigin = Vector2.zero;
            secondGrid.gridSize = InnZoneManager.DefaultSecondFloorSize;

            Vector3 hallStair = hallGrid.CellToWorld(InnStairs.CellFor(InnZoneId.Hall));
            Vector3 secondStair = secondGrid.CellToWorld(InnStairs.CellFor(InnZoneId.SecondFloor));
            Check("大堂楼梯格 (7,1)", InnStairs.CellFor(InnZoneId.Hall) == new Vector2Int(7, 1));
            Check("二楼楼梯格 (7,1)", InnStairs.CellFor(InnZoneId.SecondFloor) == new Vector2Int(7, 1));
            Check("两区楼梯口世界 XZ 对齐 (3, -3)",
                Mathf.Abs(hallStair.x - secondStair.x) < 1e-4f
                && Mathf.Abs(hallStair.z - secondStair.z) < 1e-4f
                && Mathf.Abs(hallStair.x - 3f) < 1e-4f
                && Mathf.Abs(hallStair.z + 3f) < 1e-4f);
            Check("二楼楼梯格在 9×9 内", InnStairs.InBounds(InnZoneId.SecondFloor, 9, 9));
            Check("大堂楼梯格不在 7×7 内（9×9 才放得下 (7,1)）",
                !InnStairs.InBounds(InnZoneId.Hall, 7, 7) && InnStairs.InBounds(InnZoneId.Hall, 9, 9));
        }
        finally
        {
            Object.DestroyImmediate(hallGo);
            Object.DestroyImmediate(secondGo);
        }
    }

    // ── Phase 2：starter 不可卖 / 不可拆 ────────────────
    private static void CheckStarterCannotBeRemoved()
    {
        GameObject host = new GameObject("StarterRemoveTest_Placer");
        GameObject itemGo = new GameObject("StarterRemoveTest_Item");
        try
        {
            FurniturePlacer placer = host.AddComponent<FurniturePlacer>();
            Dictionary<string, FurnitureData> assets = LoadFurnitureAssets();
            FurnitureData table = Get(assets, "table_01");
            Check("starter 移除测试能取到木桌资产", table != null);
            if (table == null)
            {
                return;
            }

            FurnitureItem item = itemGo.AddComponent<FurnitureItem>();
            item.Initialize(table);
            item.zone = (int)InnZoneId.Hall;

            placer.RemoveFurniture(itemGo);
            Check("RemoveFurniture 拒绝删除开局自带家具", itemGo != null && itemGo.GetComponent<FurnitureItem>() != null);
        }
        finally
        {
            Object.DestroyImmediate(itemGo);
            Object.DestroyImmediate(host);
        }
    }

    // ── V2：同福客栈环境 + 固定占位表 ────────────────
    private static void CheckTongfuEnvironment()
    {
        InnEnvironmentCatalog catalog = Resources.Load<InnEnvironmentCatalog>(InnEnvironmentManager.CatalogResourcePath);
        Check("环境目录存在", catalog != null);
        if (catalog == null)
        {
            return;
        }

        InnEnvironmentCatalog.Entry tongfu = catalog.Find("Tongfu");
        Check("环境目录有 Tongfu 条目", tongfu != null && tongfu.prefab != null);
        Check("Tongfu 风格号 = 1", tongfu != null && tongfu.style == InnReservedCells.StyleTongfu);
        InnEnvironmentCatalog.Entry def = catalog.Find("Default");
        Check("Default 风格号 = 0（defaultId 仍是 Default）", def != null && def.style == 0 && catalog.defaultId == "Default");

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TongfuPrefabPath);
        Check("同福预制体存在", prefab != null);
        if (prefab != null)
        {
            InnShell root = prefab.GetComponent<InnShell>();
            Check("同福预制体根 InnShell 风格 = 1 且分区 0", root != null && root.LayoutStyle == 1 && root.ZoneIndex == 0);
            Check("同福大堂烘了 Shell 且尺寸 9×9",
                prefab.transform.Find("Shell") != null && root != null && root.BakedSize == InnZoneManager.DefaultHallGridSize);
            Transform secondRoot = prefab.transform.Find("SecondFloor");
            Transform yard = prefab.transform.Find("Courtyard");
            InnShell secondShell = secondRoot != null ? secondRoot.GetComponent<InnShell>() : null;
            InnShell yardShell = yard != null ? yard.GetComponent<InnShell>() : null;
            Check("同福二楼子根（zone=1 / style=1 / 9×9）",
                secondShell != null && secondShell.ZoneIndex == 1 && secondShell.LayoutStyle == 1
                && secondShell.BakedSize == InnZoneManager.DefaultSecondFloorSize);
            Check("同福后院子根（zone=2 / style=1 / 5×5）",
                yardShell != null && yardShell.ZoneIndex == 2 && yardShell.LayoutStyle == 1
                && yardShell.BakedSize == InnZoneManager.DefaultCourtyardSize);
        }

        Check("同福大堂预留楼梯两格 (7,1)(7,2)",
            InnReservedCells.IsReserved(1, InnZoneId.Hall, 7, 1) && InnReservedCells.IsReserved(1, InnZoneId.Hall, 7, 2)
            && !InnReservedCells.IsReserved(1, InnZoneId.Hall, 6, 1));
        Check("清风无预留格", !InnReservedCells.IsReserved(0, InnZoneId.Hall, 7, 1));
        Check("同福后院预留灶棚/井/磨/院门 7 格",
            InnReservedCells.TongfuCourtyard.Length == 7
            && InnReservedCells.IsReserved(1, InnZoneId.Courtyard, 3, 3)
            && InnReservedCells.IsReserved(1, InnZoneId.Courtyard, 4, 4)
            && InnReservedCells.IsReserved(1, InnZoneId.Courtyard, 4, 2)
            && InnReservedCells.IsReserved(1, InnZoneId.Courtyard, 0, 4)
            && InnReservedCells.IsReserved(1, InnZoneId.Courtyard, 1, 0));

        GameObject go = new GameObject("TongfuReservedTest_Grid");
        try
        {
            GridSystem grid = go.AddComponent<GridSystem>();
            grid.cellSize = 1f;
            grid.gridOrigin = Vector2.zero;
            grid.gridSize = InnZoneManager.DefaultHallGridSize;
            grid.entryCell = Vector2Int.zero;
            grid.zoneIndex = (int)InnZoneId.Hall;

            // IsPositionAvailable 吃的是格角吸附点（SnapToGrid），不是格心 CellToWorld
            System.Func<int, int, Vector3> corner = (cx, cz) => grid.SnapToGrid(
                new Vector3(-grid.gridSize.x * 0.5f + cx, 0f, -grid.gridSize.y * 0.5f + cz));

            grid.reservedStyle = 0;
            Check("清风：楼梯格可摆家具", grid.IsPositionAvailable(corner(7, 1), Vector2Int.one));
            grid.reservedStyle = InnReservedCells.StyleTongfu;
            Check("同福：大堂楼梯格 (7,1)(7,2) 不可摆",
                !grid.IsPositionAvailable(corner(7, 1), Vector2Int.one)
                && !grid.IsPositionAvailable(corner(7, 2), Vector2Int.one));
            Check("同福：楼梯邻格 (6,1)/(7,0) 仍可摆",
                grid.IsPositionAvailable(corner(6, 1), Vector2Int.one)
                && grid.IsPositionAvailable(corner(7, 0), Vector2Int.one));
            Check("同福：大厅其它格 (2,2) 可摆", grid.IsPositionAvailable(corner(2, 2), Vector2Int.one));
        }
        finally
        {
            Object.DestroyImmediate(go);
        }

        string[] labels = { "同福大堂", "同福二楼", "同福后院" };
        int[] zoneIdx = { 0, 1, 2 };
        Vector2Int[] sizes =
        {
            InnZoneManager.DefaultHallGridSize,
            InnZoneManager.DefaultSecondFloorSize,
            InnZoneManager.DefaultCourtyardSize,
        };
        HashSet<string> palette = new HashSet<string>(InnShell.PaletteKeys);
        for (int z = 0; z < 3; z++)
        {
            List<ShellPart> parts = InnShellLayout.BuildFor(InnShellLayout.StyleTongfu, zoneIdx[z], sizes[z].x, sizes[z].y, 1f);
            HashSet<string> names = new HashSet<string>();
            bool unique = true, colorOk = true, aboveGround = true;
            string plaque = null;
            for (int i = 0; i < parts.Count; i++)
            {
                ShellPart p = parts[i];
                if (!names.Add(p.name)) unique = false;
                if (p.color == "text") plaque = p.text;
                else if (!palette.Contains(p.color)) colorOk = false;
                if (!p.name.StartsWith("floor_") && p.y - p.sy * 0.5f < -0.012f) aboveGround = false;
            }

            Check($"{labels[z]}零件名唯一", unique);
            Check($"{labels[z]}配色都在 PaletteKeys 里", colorOk);
            Check($"{labels[z]}除地板外不埋地", aboveGround);
            if (zoneIdx[z] == 0)
            {
                Check("同福匾额写「同福客栈」", plaque == "同福客栈");
            }
        }

        List<ShellPart> hall = InnShellLayout.BuildFor(InnShellLayout.StyleTongfu, 0, 9, 9, 1f);
        bool hasStairs = false, hasCurtain = false, hasMenu = false, hasShrine = false;
        for (int i = 0; i < hall.Count; i++)
        {
            string n = hall[i].name;
            if (n.StartsWith("stairs_")) hasStairs = true;
            if (n == "backdoor_curtain") hasCurtain = true;
            if (n == "menu_board") hasMenu = true;
            if (n == "shrine_robe") hasShrine = true;
        }
        Check("同福大堂有楼梯", hasStairs);
        Check("同福大堂有后门帘", hasCurtain);
        Check("同福大堂有菜单牌", hasMenu);
        Check("同福大堂有关公像", hasShrine);

        List<ShellPart> second = InnShellLayout.BuildFor(InnShellLayout.StyleTongfu, 1, 9, 9, 1f);
        bool hasHole = false, hasPartition = false;
        for (int i = 0; i < second.Count; i++)
        {
            if (second[i].name == "stairwell_hole") hasHole = true;
            if (second[i].name.StartsWith("part2_")) hasPartition = true;
        }
        Check("同福二楼有楼梯口", hasHole);
        Check("同福二楼有客房隔断", hasPartition);
    }

    private static void Check(string label, bool ok)
    {
        if (ok)
        {
            passed++;
        }
        else
        {
            failures.Add(label);
        }
    }
}
