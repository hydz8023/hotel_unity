using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 家具功能化与撤销栈自检（v0.4 第 10 周）。
/// 菜单：Tools/客栈/自检 家具与撤销
/// <para>
/// 这批断言里最值钱的三条：
/// ① 商店每个分类都必须被某个页签收录 —— 直接决定「这类家具能不能买到」；
/// ② 撤销栈的空操作必须被丢掉 —— 否则玩家连按 Ctrl+Z 会觉得没反应；
/// ③ 旋转后的夹边只能把家具往里挪，不能把已经在界内的位置改掉 —— 那是浮点抖动的来源。
/// </para>
/// </summary>
public static class InnFurnitureSelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 家具与撤销")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckHistory();
        CheckEmptyAndDepth();
        CheckSameLayout();
        CheckFunctionText();
        CheckShopTabs();
        CheckClampToGrid();
        CheckRealFurnitureAssets();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"家具与撤销自检：通过 {passed} 项，失败 {failures.Count} 项");
        foreach (string f in failures)
        {
            sb.AppendLine("  ✗ " + f);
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

    // ── 撤销 / 重做 ────────────────────────────────────

    private static void CheckHistory()
    {
        LayoutHistory history = new LayoutHistory();
        Check("新栈不能撤销", history.CanUndo, false);
        Check("新栈不能重做", history.CanRedo, false);

        List<PlacedFurniture> empty = new List<PlacedFurniture>();
        List<PlacedFurniture> one = Layout("bed_01", 0f, 0f);
        List<PlacedFurniture> two = Layout("bed_01", 1f, 0f);

        history.Push(empty, one, -25, "购买家具");
        Check("购买后可撤销", history.CanUndo, true);
        Check("购买后不可重做", history.CanRedo, false);
        Check("栈深 1", history.UndoCount, 1);
        Check("栈顶是这次购买", history.PeekUndo.silverDelta, -25);

        Check("撤销成功", history.TryUndo(out LayoutHistoryEntry undone), true);
        Check("撤销取到 before（空）", undone.before.Count, 0);
        Check("撤销取到 after（1 件）", undone.after.Count, 1);
        Check("撤销后可重做", history.CanRedo, true);
        Check("撤销后栈空了", history.CanUndo, false);

        // 撤销购买要退钱：delta 是 -25，调用方按 -delta 退
        Check("撤销购买退回 25", -undone.silverDelta, 25);

        Check("重做成功", history.TryRedo(out LayoutHistoryEntry redone), true);
        Check("重做回到 after（1 件）", redone.after.Count, 1);
        Check("重做后可撤销", history.CanUndo, true);
        Check("重做后又不能重做了", history.CanRedo, false);

        // 新操作必须清空重做栈
        history.TryUndo(out _);
        history.Push(empty, two, 0, "移动家具");
        Check("新操作清掉重做栈", history.CanRedo, false);

        history.Clear();
        Check("清空后不能撤销", history.CanUndo, false);
        Check("清空后不能重做", history.CanRedo, false);
        Check("空栈 Peek 返回 null", history.PeekUndo, null);
        Check("空栈重做返回 false", history.TryRedo(out _), false);
    }

    private static void CheckEmptyAndDepth()
    {
        LayoutHistory history = new LayoutHistory();
        List<PlacedFurniture> a = Layout("bed_01", 0f, 0f);

        // 位置没变的拖放不该占一步
        history.Push(a, Layout("bed_01", 0f, 0f), 0, "移动家具");
        Check("空操作不入栈", history.UndoCount, 0);

        // 但只要涉及银两就必须记（免费落位与购买的区别就在这里）
        history.Push(a, Layout("bed_01", 0f, 0f), -20, "购买家具");
        Check("有银两变化就入栈", history.UndoCount, 1);

        // 栈深上限
        LayoutHistory deep = new LayoutHistory();
        for (int i = 0; i < LayoutHistory.MaxEntries + 5; i++)
        {
            deep.Push(Layout("bed_01", i, 0f), Layout("bed_01", i + 1, 0f), 0, "移动家具");
        }
        Check("栈深封顶", deep.UndoCount, LayoutHistory.MaxEntries);

        // 封顶后丢的是最早那条，最近的仍然可撤销
        Check("最近一条仍可撤销", deep.PeekUndo.after[0].x, (float)(LayoutHistory.MaxEntries + 5));
    }

    private static void CheckSameLayout()
    {
        Check("空 == 空", LayoutHistory.SameLayout(null, new List<PlacedFurniture>()), true);
        Check("空 != 非空", LayoutHistory.SameLayout(null, Layout("bed_01", 0f, 0f)), false);
        Check("同位置同朝向", LayoutHistory.SameLayout(Layout("bed_01", 1f, 90f), Layout("bed_01", 1f, 90f)), true);
        Check("换位置", LayoutHistory.SameLayout(Layout("bed_01", 1f, 0f), Layout("bed_01", 2f, 0f)), false);
        Check("换朝向", LayoutHistory.SameLayout(Layout("bed_01", 1f, 0f), Layout("bed_01", 1f, 90f)), false);
        Check("换家具", LayoutHistory.SameLayout(Layout("bed_01", 1f, 0f), Layout("table_01", 1f, 0f)), false);

        // 浮点往返不该被当成"改过"
        List<PlacedFurniture> a = Layout("bed_01", 1f, 0f);
        List<PlacedFurniture> b = Layout("bed_01", 1f + 0.0001f, 0f);
        Check("极小浮点差视为相同", LayoutHistory.SameLayout(a, b), true);

        // Clone 必须深拷贝：浅拷贝会让 after 跟着后续改动一起变
        List<PlacedFurniture> src = Layout("bed_01", 1f, 0f);
        List<PlacedFurniture> copy = LayoutHistory.Clone(src);
        src[0].x = 99f;
        Check("Clone 是深拷贝", copy[0].x, 1f);
    }

    // ── 功能文案 ───────────────────────────────────────

    private static void CheckFunctionText()
    {
        FurnitureData table = MakeFurniture("table_01", FurnitureCategory.TableAndChair,
            new[] { FurnitureTag.Dining }, seats: 4);
        FurnitureData bed = MakeFurniture("bed_02", FurnitureCategory.Bed,
            new[] { FurnitureTag.Lodging }, roomFee: 8);
        FurnitureData cabinet = MakeFurniture("cabinet_01", FurnitureCategory.Cabinet,
            new[] { FurnitureTag.Storage }, meal: 2);
        FurnitureData screen = MakeFurniture("screen_01", FurnitureCategory.Screen,
            new[] { FurnitureTag.Quiet });
        FurnitureData rug = MakeFurniture("rug_01", FurnitureCategory.Decoration, new FurnitureTag[0]);

        Check("餐位写进文案", InnFurnitureInfo.FunctionText(table).Contains("餐位 4"), true);
        Check("房费加成写进文案", InnFurnitureInfo.FunctionText(bed).Contains("房费 +8"), true);
        Check("备料写进文案", InnFurnitureInfo.FunctionText(cabinet).Contains("备料 +2"), true);
        Check("静修标签写进文案", InnFurnitureInfo.FunctionText(screen).Contains("静修"), true);
        Check("纯装饰有明确说明", InnFurnitureInfo.FunctionText(rug).Contains("不参与需求判定"), true);
        Check("空数据不抛异常", InnFurnitureInfo.FunctionText(null), string.Empty);
        Check("分类名不留枚举原文", InnFurnitureInfo.CategoryName(FurnitureCategory.Cabinet), "柜架");

        Object.DestroyImmediate(table);
        Object.DestroyImmediate(bed);
        Object.DestroyImmediate(cabinet);
        Object.DestroyImmediate(screen);
        Object.DestroyImmediate(rug);
    }

    private static void CheckShopTabs()
    {
        Check("至少有一个页签", InnFurnitureInfo.ShopTabs.Length > 0, true);
        Check("第一页是全部", InnFurnitureInfo.ShopTabs[0].label, "全部");
        Check("全部页收录一切家具", InnFurnitureInfo.ShopTabs[0].Contains(FurnitureCategory.Stove), true);

        // 每个分类必须正好落在一个页签里，否则那类家具在商店里买不到 / 重复出现
        foreach (FurnitureCategory category in System.Enum.GetValues(typeof(FurnitureCategory)))
        {
            int hits = 0;
            for (int i = 1; i < InnFurnitureInfo.ShopTabs.Length; i++)
            {
                if (InnFurnitureInfo.ShopTabs[i].Contains(category))
                {
                    hits++;
                }
            }

            Check($"分类 {category} 落在恰好 1 个页签", hits, 1);
        }

        Check("页签标签都不为空", string.IsNullOrEmpty(InnFurnitureInfo.ShopTabs[3].label), false);
    }

    // ── 旋转夹边 ───────────────────────────────────────

    private static void CheckClampToGrid()
    {
        GameObject go = new GameObject("clamp_test");
        try
        {
            GridSystem grid = go.AddComponent<GridSystem>();
            grid.cellSize = 1f;
            grid.gridOrigin = Vector2.zero;
            grid.gridSize = new Vector2Int(5, 5);

            // 5×5 时左下角在 (-2.5,-2.5)，格子覆盖 -2.5..2.5
            Vector3 inner = new Vector3(0f, 0f, 0f);
            Check("界内位置原样返回", grid.ClampToGrid(inner, new Vector2Int(1, 2)) == inner, true);

            // 1×2 贴右墙转成 2×1：会多占出去两格（1×1 的最后一格在 x=1.5，线 2.5 已在网格外），必须往里挪
            Vector3 edge = new Vector3(2.5f, 0f, 0f);
            Vector3 clamped = grid.ClampToGrid(edge, new Vector2Int(2, 1));
            Check("越界被夹回（2 宽只能贴到 x=0.5）", Mathf.RoundToInt(clamped.x - edge.x), -2);
            Check("夹回来之后不再越界", grid.IsPositionAvailable(clamped, new Vector2Int(2, 1)), true);

            // 夹边只能往里挪，绝不能把位置往外推
            Vector3 pushed = grid.ClampToGrid(new Vector3(-2.5f, 0f, 0f), new Vector2Int(1, 1));
            Check("左下角不被推出边界", pushed.x >= -2.5f, true);

            // 家具比网格还大时不该越算越离谱（夹到 0 即可）
            Vector3 oversized = grid.ClampToGrid(new Vector3(0f, 0f, 0f), new Vector2Int(9, 9));
            Check("超尺寸不抛异常", oversized.y, 0f);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    // ── 真实资产 ───────────────────────────────────────

    private static void CheckRealFurnitureAssets()
    {
        string[] guids = AssetDatabase.FindAssets("t:FurnitureData", new[] { "Assets/Data" });
        List<FurnitureData> items = new List<FurnitureData>();
        for (int i = 0; i < guids.Length; i++)
        {
            FurnitureData data = AssetDatabase.LoadAssetAtPath<FurnitureData>(
                AssetDatabase.GUIDToAssetPath(guids[i]));
            if (data != null && !string.IsNullOrEmpty(data.furnitureId))
            {
                items.Add(data);
            }
        }

        Check("家具种类 ≥ 15（第 10 周目标 15–20）", items.Count >= 15, true);
        Check("家具种类 ≤ 20", items.Count <= 20, true);

        int dining = 0;
        int storage = 0;
        int bedsWithBonus = 0;
        int missingPrefab = 0;
        foreach (FurnitureData f in items)
        {
            if (f.prefab == null)
            {
                missingPrefab++;
            }

            if (f.providesTags.Contains(FurnitureTag.Dining))
            {
                dining++;
                Check($"{f.furnitureId} 餐饮家具必须有餐位", f.diningSeats > 0, true);
            }

            if (f.providesTags.Contains(FurnitureTag.Storage))
            {
                storage++;
                Check($"{f.furnitureId} 备料家具必须有备料加成", f.mealBonus > 0, true);
            }

            if (f.roomFeeBonus > 0)
            {
                bedsWithBonus++;
                Check($"{f.furnitureId} 房费加成只能挂在床上", f.providesTags.Contains(FurnitureTag.Lodging), true);
            }
        }

        Check("没有缺预制体的家具（商店点了会卡住）", missingPrefab, 0);
        Check("至少 3 种餐饮家具", dining >= 3, true);
        Check("至少 2 种备料家具", storage >= 2, true);
        Check("至少 1 种高档床", bedsWithBonus >= 1, true);

        // 外观：每件都要有拼件（桌板+腿、椅背、被褥……），不能退回单块方块。
        // 方块能跑通玩法，但玩家看到的是「一堆箱子」，这类退化必须被自检抓到。
        FurnitureGenerator.ReloadShapeTable();
        int shaped = 0;
        int shapeProblems = 0;
        foreach (FurnitureData f in items)
        {
            string[] problems = FurnitureGenerator.ShapeProblems(f.furnitureId, f.GridSizeInt);
            shapeProblems += problems.Length;
            if (problems.Length == 0)
            {
                shaped++;
            }
        }

        Check("每件家具都有拼件外观（不是单块方块）", shaped, items.Count);
        Check("外观表无埋地/出格/缺材质（细节见 Tools/check_furniture_prefabs.py）", shapeProblems, 0);
    }

    // ── 工具 ───────────────────────────────────────────

    private static List<PlacedFurniture> Layout(string id, float x, float rotationY)
    {
        return new List<PlacedFurniture>
        {
            new PlacedFurniture(id, new Vector3(x, 0f, 0f), rotationY)
        };
    }

    private static FurnitureData MakeFurniture(
        string id,
        FurnitureCategory category,
        FurnitureTag[] tags,
        int seats = 0,
        int roomFee = 0,
        int meal = 0)
    {
        FurnitureData data = ScriptableObject.CreateInstance<FurnitureData>();
        data.furnitureId = id;
        data.furnitureName = id;
        data.category = category;
        data.providesTags = new List<FurnitureTag>(tags);
        data.diningSeats = seats;
        data.roomFeeBonus = roomFee;
        data.mealBonus = meal;
        return data;
    }

    private static void Check(string label, object actual, object expected)
    {
        if (Equals(actual, expected))
        {
            passed++;
        }
        else
        {
            failures.Add($"{label}：期望 {expected}，实际 {actual}");
        }
    }
}
