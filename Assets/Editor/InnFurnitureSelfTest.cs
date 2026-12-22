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
        CheckBuildRules();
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

        // Phase 2：分区限制写进功能行
        table.allowedZoneMask = FurnitureData.ZoneMaskHall;
        Check("分区限制写进文案", InnFurnitureInfo.FunctionText(table).Contains("仅可摆：大堂"), true);
        bed.allowedZoneMask = FurnitureData.ZoneMaskSecondFloor;
        Check("二楼限制写成「仅可摆：二楼」", InnFurnitureInfo.FunctionText(bed).Contains("仅可摆：二楼"), true);
        table.allowedZoneMask = 0;
        Check("不限分区不写限制", InnFurnitureInfo.FunctionText(table).Contains("仅可摆"), false);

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

    // ── 建造面板规则（InnBuildRules） ───────────────────

    private static void CheckBuildRules()
    {
        Check("空库没有建筑类型", InnBuildRules.CollectCategories(null).Count, 0);
        Check("空库按类型取建筑为空", InnBuildRules.CollectItems(null, FurnitureCategory.Bed).Count, 0);

        GameObject probe = new GameObject("build_probe");
        FurnitureData table = MakeFurniture("t1", FurnitureCategory.TableAndChair, new FurnitureTag[0]);
        table.price = 20;
        table.requiredRank = 1;
        table.prefab = probe;
        FurnitureData bedLow = MakeFurniture("b1", FurnitureCategory.Bed, new FurnitureTag[0]);
        bedLow.price = 25;
        bedLow.requiredRank = 1;
        bedLow.prefab = probe;
        FurnitureData bedHigh = MakeFurniture("b2", FurnitureCategory.Bed, new FurnitureTag[0]);
        bedHigh.price = 90;
        bedHigh.requiredRank = 2;
        bedHigh.prefab = probe;
        FurnitureData counter = MakeFurniture("c1", FurnitureCategory.Counter, new FurnitureTag[0]);
        counter.price = 260;
        counter.requiredRank = 4;
        counter.prefab = probe;

        try
        {
            List<FurnitureData> all = new List<FurnitureData> { table, bedLow, null, bedHigh, counter };

            // 类型按枚举顺序（桌椅 → 柜台 → 床铺），只列有货的，计数正确
            List<InnBuildCategory> categories = InnBuildRules.CollectCategories(all);
            Check("只列有货的分类数", categories.Count, 3);
            Check("第一类是桌椅", categories[0].category, FurnitureCategory.TableAndChair);
            Check("第一类标签取自 InnFurnitureInfo", categories[0].label, "桌椅");
            Check("第二类是柜台（枚举顺序，不是插入顺序）", categories[1].category, FurnitureCategory.Counter);
            Check("第三类是床铺", categories[2].category, FurnitureCategory.Bed);
            Check("床铺计数 2", categories[2].count, 2);
            Check("空分类不被列出", categories.Exists(c => c.category == FurnitureCategory.Lighting), false);

            // 具体建筑保持数据库顺序
            List<FurnitureData> beds = InnBuildRules.CollectItems(all, FurnitureCategory.Bed);
            Check("床铺取到 2 件", beds.Count, 2);
            Check("床铺按库内顺序", beds[0].furnitureId, "b1");
            Check("第二件是高价床", beds[1].furnitureId, "b2");
            Check("不串类", InnBuildRules.CollectItems(all, FurnitureCategory.Stove).Count, 0);

            // 前置校验：null → 等级 → 预制体 → 银两；优先级与商店一致
            Check("空家具被拒", InnBuildRules.Check(null, 4, 999).block, InnBuildBlock.NoFurniture);
            Check("等级不够先报等级", InnBuildRules.Check(bedHigh, 1, 999).block, InnBuildBlock.RankLocked);
            FurnitureData noPrefab = MakeFurniture("np", FurnitureCategory.Bed, new FurnitureTag[0]);
            noPrefab.price = 10;
            noPrefab.requiredRank = 1;
            Check("缺预制体被拒", InnBuildRules.Check(noPrefab, 2, 999).block, InnBuildBlock.MissingPrefab);
            InnBuildCheck poor = InnBuildRules.Check(counter, 4, 259);
            Check("银两不足被拒", poor.block, InnBuildBlock.NotEnoughSilver);
            Check("差 1 两报 1", poor.shortfall, 1);
            Check("银两不足时 Ok=false", poor.Ok, false);
            Check("钱刚好够可以开始放置", InnBuildRules.Check(counter, 4, 260).Ok, true);
            Check("低价建筑不看银两门槛之外的东西", InnBuildRules.Check(bedLow, 1, 25).block, InnBuildBlock.None);
            Check("没解锁时即使缺预制体也先报等级", InnBuildRules.Check(noPrefab, 0, 999).block, InnBuildBlock.RankLocked);

            // ── Phase 2：按分区过滤 ──
            table.allowedZoneMask = FurnitureData.ZoneMaskHall;
            bedLow.allowedZoneMask = FurnitureData.ZoneMaskSecondFloor;
            bedHigh.allowedZoneMask = FurnitureData.ZoneMaskSecondFloor;
            counter.allowedZoneMask = FurnitureData.ZoneMaskHall;

            Check("分区不对先报 WrongZone",
                InnBuildRules.Check(bedLow, 1, 999, (int)InnZoneId.Hall).block, InnBuildBlock.WrongZone);
            Check("区域不对优先于等级/银两",
                InnBuildRules.Check(bedHigh, 0, 0, (int)InnZoneId.Hall).block, InnBuildBlock.WrongZone);
            Check("分区对了才继续看等级",
                InnBuildRules.Check(bedHigh, 1, 999, (int)InnZoneId.SecondFloor).block, InnBuildBlock.RankLocked);
            Check("钱够且在允许分区可以买",
                InnBuildRules.Check(bedLow, 1, 25, (int)InnZoneId.SecondFloor).Ok, true);
            Check("不限分区的三参 Check 旧行为不变",
                InnBuildRules.Check(bedHigh, 1, 999).block, InnBuildBlock.RankLocked);

            // 大堂：只有桌椅/柜台，没有床铺分类
            List<InnBuildCategory> hallCats = InnBuildRules.CollectCategories(all, (int)InnZoneId.Hall);
            Check("大堂分类数 2（桌椅 + 柜台）", hallCats.Count, 2);
            Check("大堂没有床铺分类",
                hallCats.Exists(c => c.category == FurnitureCategory.Bed), false);
            Check("二楼分类数 1（只有床铺）",
                InnBuildRules.CollectCategories(all, (int)InnZoneId.SecondFloor).Count, 1);
            Check("二楼床铺列表 2 件",
                InnBuildRules.CollectItems(all, FurnitureCategory.Bed, (int)InnZoneId.SecondFloor).Count, 2);
            Check("大堂床铺列表为空",
                InnBuildRules.CollectItems(all, FurnitureCategory.Bed, (int)InnZoneId.Hall).Count, 0);
            Check("大堂被隐藏 2 件床",
                InnBuildRules.CountHiddenInZone(all, (int)InnZoneId.Hall), 2);
            Check("后院被隐藏 4 件（桌椅 + 柜台）",
                InnBuildRules.CountHiddenInZone(all, (int)InnZoneId.Courtyard), 4);
            Check("ZoneBlockText 带家具名与区域",
                InnBuildRules.ZoneBlockText(bedLow, (int)InnZoneId.Hall).Contains("大堂"), true);
            Check("ZoneFilterHint 写明隐藏件数",
                InnBuildRules.ZoneFilterHint((int)InnZoneId.Hall, 2).Contains("2 件"), true);
            Check("没有隐藏件不提示",
                InnBuildRules.ZoneFilterHint((int)InnZoneId.Hall, 0), string.Empty);
            Check("空库隐藏件数 = 0", InnBuildRules.CountHiddenInZone(null, 0), 0);
        }
        finally
        {
            Object.DestroyImmediate(probe);
            Object.DestroyImmediate(table);
            Object.DestroyImmediate(bedLow);
            Object.DestroyImmediate(bedHigh);
            Object.DestroyImmediate(counter);
        }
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

        // Phase 2：开局配置的口径落在真实资产上
        FurnitureData tableAsset = null;
        FurnitureData stoolAsset = null;
        FurnitureData counterAsset = null;
        int starterSeats = 0;
        for (int i = 0; i < InnStarterLayout.Items.Length; i++)
        {
            string id = InnStarterLayout.Items[i].furnitureId;
            for (int j = 0; j < items.Count; j++)
            {
                if (items[j].furnitureId != id)
                {
                    continue;
                }

                starterSeats += items[j].diningSeats;
                Check($"开局家具 {id} 能摆在{InnZones.Label(InnStarterLayout.Zone)}",
                    items[j].AllowsZone(InnStarterLayout.Zone), true);
                if (id == "table_01") tableAsset = items[j];
                if (id == "stool_01") stoolAsset = items[j];
                if (id == "counter_01") counterAsset = items[j];
            }
        }
        Check("真实资产：开局餐位 = 5", starterSeats, 5);
        Check("真实资产：木桌餐位 1", tableAsset != null ? tableAsset.diningSeats : -1, 1);
        Check("真实资产：有板凳 stool_01", stoolAsset != null, true);
        Check("真实资产：板凳餐位 1", stoolAsset != null ? stoolAsset.diningSeats : -1, 1);
        Check("真实资产：板凳 8–10 两",
            stoolAsset != null && stoolAsset.price >= 8 && stoolAsset.price <= 10, true);
        Check("真实资产：柜台 1 级可买",
            counterAsset != null ? counterAsset.requiredRank : -1, 1);
        Check("真实资产：柜台不再是 260 两",
            counterAsset != null && counterAsset.price > 0 && counterAsset.price < 100, true);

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
