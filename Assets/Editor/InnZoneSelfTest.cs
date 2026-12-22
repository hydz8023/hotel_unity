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
/// 5) HUD 区域页签：三个按钮、点了能切区；
/// 6) 环境预制体里 SecondFloor / Courtyard 子根的位置与 InnShell 分区号。
/// </summary>
public static class InnZoneSelfTest
{
    private const string PrefabPath = "Assets/Prefabs/Environments/InnEnvironment_Default.prefab";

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
        Check("存档版本 = 12", InnLayoutData.CurrentVersion == 12);

        InnLayoutData data = new InnLayoutData();
        data.furnitures.Add(new PlacedFurniture("bed_single", new Vector3(1.5f, 3.2f, -0.5f), 90f, 1));
        data.furnitures.Add(new PlacedFurniture("table_wood", new Vector3(-1f, 0f, 2f), 0f));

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
            Check("后院中心 (0, 0, 8)",
                (yard.CenterWorld - new Vector3(0f, 0f, 8f)).sqrMagnitude < 1e-6f);
            Check("三区网格互相独立",
                hall.grid != null && second.grid != null && yard.grid != null
                && hall.grid != second.grid && second.grid != yard.grid && hall.grid != yard.grid);
            Check("分区网格尺寸 5×5、格子 1 米",
                second.grid.gridSize == new Vector2Int(5, 5) && yard.grid.gridSize == new Vector2Int(5, 5)
                && Mathf.Approximately(second.grid.cellSize, 1f) && Mathf.Approximately(yard.grid.cellSize, 1f));
            Check("后院网格原点世界 XZ = (0, 8)",
                second.grid.gridOrigin == Vector2.zero && yard.grid.gridOrigin == new Vector2(0f, 8f));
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

            // HUD 区域页签（代码搭建，无预制体）
            InnZoneTabBar bar = InnZoneTabBar.Attach(hudGo.transform, manager);
            Check("区域页签挂到 HUD 下", bar != null && hudGo.transform.Find("ZoneTabBar") != null);
            Button[] buttons = hudGo.GetComponentsInChildren<Button>(true);
            Check("页签按钮 3 个（大堂 / 二楼 / 后院）", buttons.Length == 3);
            if (buttons.Length == 3)
            {
                buttons[1].onClick.Invoke();
                Check("点二楼页签切到二楼", manager.CurrentZoneId == InnZoneId.SecondFloor);
                buttons[2].onClick.Invoke();
                Check("点后院页签切到后院", manager.CurrentZoneId == InnZoneId.Courtyard);
                buttons[0].onClick.Invoke();
                Check("点大堂页签切回大堂", manager.CurrentZoneId == InnZoneId.Hall);
            }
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
        Check("Courtyard 局部位置 (0, 0, 8)",
            (yard.localPosition - InnZoneManager.DefaultCourtyardOrigin).sqrMagnitude < 1e-6f);

        InnShell secondShell = second.GetComponent<InnShell>();
        InnShell yardShell = yard.GetComponent<InnShell>();
        Check("SecondFloor 挂 InnShell(zone=1)", secondShell != null && secondShell.ZoneIndex == 1);
        Check("Courtyard 挂 InnShell(zone=2)", yardShell != null && yardShell.ZoneIndex == 2);
        Check("两区都烘了 Shell 子节点",
            second.Find("Shell") != null && yard.Find("Shell") != null);
        Check("三区烘焙尺寸都是 5×5",
            prefab.GetComponent<InnShell>().BakedSize == new Vector2Int(5, 5)
            && (secondShell == null || secondShell.BakedSize == new Vector2Int(5, 5))
            && (yardShell == null || yardShell.BakedSize == new Vector2Int(5, 5)));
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
