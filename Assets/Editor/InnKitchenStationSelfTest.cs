using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 后厨设备与菜谱门槛自检（Phase 5）。菜单 **Tools/客栈/自检 后厨设备与菜谱门槛**。
///
/// 钉死五件事：
/// - 12 道菜的工位标注（土灶 3 / 大灶 3 / 蒸笼 2 / 独家 4，炭火烤肉可用烤炉顶替大灶）；
/// - 「设备 → 可做菜谱」的唯一判定 <see cref="KitchenStationRules"/>；
/// - 菜单的三条路径（Toggle / EnsureValid / PickFor）跑同一个设备口径 —— 装大灶解锁硬菜、拆灶自动摘菜并补足下限；
/// - 新局自带后院土灶（开局配置里唯一一件后院家具），土灶只开得了 3 道家常；
/// - 院子夜防（灯笼 +10 / 狗窝 +15，封顶 25 点）走 <see cref="InnNightActionRules.RaidChance"/>，院子空着数值不变。
/// </summary>
public static class InnKitchenStationSelfTest
{
    private static int passed;
    private static readonly List<string> failures = new List<string>();

    [MenuItem("Tools/客栈/自检 后厨设备与菜谱门槛")]
    public static void Run()
    {
        passed = 0;
        failures.Clear();

        CheckCatalogStations();
        CheckStationRules();
        CheckMenuGating();
        CheckPickForAndEnsureValid();
        CheckStarterStove();
        CheckFurnitureAssets();
        CheckNightGuard();

        string summary = $"后厨设备自检：通过 {passed} 项，失败 {failures.Count} 项";
        if (failures.Count == 0)
        {
            Debug.Log(summary);
        }
        else
        {
            Debug.LogError(summary + "\n  ✗ " + string.Join("\n  ✗ ", failures));
        }
    }

    // ── 1. 菜谱工位标注 ─────────────────────────────────

    private static void CheckCatalogStations()
    {
        Check("静态菜谱 12 道", RecipeCatalog.Count, 12);

        int stove = 0;
        int bigStove = 0;
        int steamer = 0;
        int grill = 0;
        bool exclusivesNoExtraGate = true;
        bool homeNamesOk = true;
        for (int i = 0; i < RecipeCatalog.Count; i++)
        {
            Recipe recipe = RecipeCatalog.At(i);
            switch (recipe.requiredStation)
            {
                case KitchenStation.Stove: stove++; break;
                case KitchenStation.BigStove: bigStove++; break;
                case KitchenStation.Steamer: steamer++; break;
                case KitchenStation.Grill: grill++; break;
            }

            if (recipe.IsExclusive
                && (recipe.requiredStation == KitchenStation.Steamer || recipe.requiredStation == KitchenStation.Grill))
            {
                exclusivesNoExtraGate = false;   // 独家菜只叠「有火 + 敬重」，不叠蒸笼/烤炉
            }

            if (!recipe.IsExclusive && recipe.requiredStation == KitchenStation.None)
            {
                homeNamesOk = false;             // 静态家常菜 / 蒸菜都要有设备门槛
            }
        }

        Check("土灶档 6 道（3 土灶家常 + 3 独家）", stove, 6);
        Check("大灶档 4 道（3 硬菜 + 炭火烤肉）", bigStove, 4);
        Check("蒸笼档 2 道", steamer, 2);
        Check("没有菜把烤炉写成必需工位", grill, 0);
        Check("独家菜不叠蒸笼/烤炉门槛", exclusivesNoExtraGate, true);
        Check("静态家常菜/蒸菜都标了设备", homeNamesOk, true);

        Check("白粥要土灶档", RecipeCatalog.ById(RecipeCatalog.Congee).requiredStation, KitchenStation.Stove);
        Check("阳春面要土灶档", RecipeCatalog.ById(RecipeCatalog.Noodle).requiredStation, KitchenStation.Stove);
        Check("清炒时蔬要土灶档", RecipeCatalog.ById(RecipeCatalog.Greens).requiredStation, KitchenStation.Stove);
        Check("红烧肉要大灶", RecipeCatalog.ById(RecipeCatalog.Pork).requiredStation, KitchenStation.BigStove);
        Check("醉鱼要大灶", RecipeCatalog.ById(RecipeCatalog.DrunkenFish).requiredStation, KitchenStation.BigStove);
        Check("花雕鸡要大灶", RecipeCatalog.ById(RecipeCatalog.WineChicken).requiredStation, KitchenStation.BigStove);
        Check("粉蒸肉要蒸笼", RecipeCatalog.ById(RecipeCatalog.SteamedPork).requiredStation, KitchenStation.Steamer);
        Check("桂花糕要蒸笼", RecipeCatalog.ById(RecipeCatalog.OsmanthusCake).requiredStation, KitchenStation.Steamer);
        Check("粉蒸肉是家常（非独家）", RecipeCatalog.ById(RecipeCatalog.SteamedPork).IsExclusive, false);
        Check("桂花糕是家常（非独家）", RecipeCatalog.ById(RecipeCatalog.OsmanthusCake).IsExclusive, false);
        Check("粉蒸肉售价 18", RecipeCatalog.ById(RecipeCatalog.SteamedPork).price, 18);
        Check("桂花糕售价 15", RecipeCatalog.ById(RecipeCatalog.OsmanthusCake).price, 15);

        // 文案：菜单压暗行与提示复用同一个 Hint
        Check("白粥设备文案", RecipeCatalog.ById(RecipeCatalog.Congee).StationHint(), "需 土灶");
        Check("桂花糕设备文案", RecipeCatalog.ById(RecipeCatalog.OsmanthusCake).StationHint(), "需 蒸笼");
        Check("炭火烤肉设备文案（含替代）", RecipeCatalog.ById(RecipeCatalog.CharcoalRoast).StationHint(), "需 大灶 或 烤炉");
        Check("炭火烤肉替代工位是烤炉", RecipeCatalog.ById(RecipeCatalog.CharcoalRoast).alternateStation, KitchenStation.Grill);

        // 动态菜（招牌 / 副本 / 时令）不设设备门槛 —— 沿用现有机制
        Recipe signature = InnSignatureRecipes.Signature();
        Check("招牌菜不设设备门槛", signature == null || signature.requiredStation == KitchenStation.None, true);
        Recipe plain = new Recipe("t", "测试菜", 10, 5f, GuestFaction.None,
            new[] { IngredientType.Rice }, new[] { 1 });
        Check("动态菜缺省不设设备门槛", plain.requiredStation, KitchenStation.None);
        Check("不需要设备的菜没有设备文案", string.IsNullOrEmpty(plain.StationHint()), true);
    }

    // ── 2. 唯一判定口 KitchenStationRules ───────────────

    private static void CheckStationRules()
    {
        Check("土灶掩码", KitchenStationRules.MaskOf(KitchenStation.Stove), KitchenStationRules.MaskStove);
        Check("大灶掩码", KitchenStationRules.MaskOf(KitchenStation.BigStove), KitchenStationRules.MaskBigStove);
        Check("蒸笼掩码", KitchenStationRules.MaskOf(KitchenStation.Steamer), KitchenStationRules.MaskSteamer);
        Check("烤炉掩码", KitchenStationRules.MaskOf(KitchenStation.Grill), KitchenStationRules.MaskGrill);
        Check("无设备掩码 0", KitchenStationRules.MaskOf(KitchenStation.None), 0);

        // 土灶档 = 任意明火（土灶 / 大灶 / 烤炉）
        Check("土灶能做：只有土灶", KitchenStationRules.Satisfied(KitchenStation.Stove, KitchenStation.None, KitchenStationRules.MaskStove), true);
        Check("土灶能做：只有大灶", KitchenStationRules.Satisfied(KitchenStation.Stove, KitchenStation.None, KitchenStationRules.MaskBigStove), true);
        Check("土灶能做：只有烤炉", KitchenStationRules.Satisfied(KitchenStation.Stove, KitchenStation.None, KitchenStationRules.MaskGrill), true);
        Check("土灶不能做：只有蒸笼", KitchenStationRules.Satisfied(KitchenStation.Stove, KitchenStation.None, KitchenStationRules.MaskSteamer), false);
        Check("土灶不能做：没有设备", KitchenStationRules.Satisfied(KitchenStation.Stove, KitchenStation.None, 0), false);

        // 大灶只认大灶（除非菜写了替代工位）
        Check("大灶能做：有大灶", KitchenStationRules.Satisfied(KitchenStation.BigStove, KitchenStation.None, KitchenStationRules.MaskBigStove), true);
        Check("大灶不能做：只有土灶", KitchenStationRules.Satisfied(KitchenStation.BigStove, KitchenStation.None, KitchenStationRules.MaskStove), false);
        Check("大灶不能做：只有烤炉（无替代）", KitchenStationRules.Satisfied(KitchenStation.BigStove, KitchenStation.None, KitchenStationRules.MaskGrill), false);
        Check("大灶能做：土灶+大灶", KitchenStationRules.Satisfied(KitchenStation.BigStove, KitchenStation.None,
            KitchenStationRules.MaskStove | KitchenStationRules.MaskBigStove), true);

        // 蒸笼只认蒸笼
        Check("蒸笼能做：有蒸笼", KitchenStationRules.Satisfied(KitchenStation.Steamer, KitchenStation.None, KitchenStationRules.MaskSteamer), true);
        Check("蒸笼不能做：大灶+土灶", KitchenStationRules.Satisfied(KitchenStation.Steamer, KitchenStation.None,
            KitchenStationRules.MaskStove | KitchenStationRules.MaskBigStove), false);

        // 无门槛
        Check("无设备要求的菜永远能做", KitchenStationRules.Satisfied(KitchenStation.None, KitchenStation.None, 0), true);

        // 炭火烤肉：大灶或烤炉
        Recipe roast = RecipeCatalog.ById(RecipeCatalog.CharcoalRoast);
        Check("炭火烤肉：大灶能做", KitchenStationRules.Satisfied(roast, KitchenStationRules.MaskBigStove), true);
        Check("炭火烤肉：烤炉能顶替", KitchenStationRules.Satisfied(roast, KitchenStationRules.MaskGrill), true);
        Check("炭火烤肉：只有土灶不行", KitchenStationRules.Satisfied(roast, KitchenStationRules.MaskStove), false);
        Check("炭火烤肉：蒸笼不行", KitchenStationRules.Satisfied(roast, KitchenStationRules.MaskSteamer), false);

        Check("设备摘要：空", KitchenStationRules.Describe(0), "没有后厨设备");
        Check("设备摘要：土灶+蒸笼", KitchenStationRules.Describe(
            KitchenStationRules.MaskStove | KitchenStationRules.MaskSteamer), "土灶 · 蒸笼");

        // 新局口径：只有土灶能做的「家常」菜正好 3 道（独家菜另有敬重锁，不在新局菜单里）
        int homeCookableWithStove = 0;
        int allCookableWithStove = 0;
        for (int i = 0; i < RecipeCatalog.Count; i++)
        {
            Recipe recipe = RecipeCatalog.At(i);
            if (!KitchenStationRules.Satisfied(recipe, KitchenStationRules.MaskStove))
            {
                continue;
            }

            allCookableWithStove++;
            if (!recipe.IsExclusive)
            {
                homeCookableWithStove++;
            }
        }
        Check("新局只有土灶：能做的家常菜 = 3", homeCookableWithStove, 3);
        Check("新局只有土灶：含独家共 6 道（独家仍被敬重锁挡着）", allCookableWithStove, 6);
    }

    // ── 3. 菜单：装设备解锁、拆设备自动摘菜 ─────────────

    private static void CheckMenuGating()
    {
        int mask = KitchenStationRules.MaskStove;   // 新局：后院一口土灶
        InnMenu menu = new InnMenu();
        menu.SetStationCheck(recipe => KitchenStationRules.Satisfied(recipe, mask));

        Check("新局土灶：默认在售 3 道", menu.ServedCount, InnMenu.MinServed);
        Check("新局土灶：白粥在售", menu.IsServed(RecipeCatalog.Congee), true);
        Check("新局土灶：清炒时蔬在售", menu.IsServed(RecipeCatalog.Greens), true);
        Check("新局土灶：阳春面在售", menu.IsServed(RecipeCatalog.Noodle), true);

        Check("土灶上架红烧肉被拒", menu.Toggle(RecipeCatalog.Pork, out string porkDenied), false);
        Check("拒绝原因写「大灶」", !string.IsNullOrEmpty(porkDenied) && porkDenied.Contains("大灶"), true);
        Check("土灶上架粉蒸肉被拒", menu.Toggle(RecipeCatalog.SteamedPork, out string steamedDenied), false);
        Check("拒绝原因写「蒸笼」", !string.IsNullOrEmpty(steamedDenied) && steamedDenied.Contains("蒸笼"), true);
        Check("拒绝后菜单还是 3 道", menu.ServedCount, 3);
        Check("设备不够时 IsStationReady 为 false",
            menu.IsStationReady(RecipeCatalog.ById(RecipeCatalog.Pork)), false);
        Check("土灶档菜 IsStationReady 为 true",
            menu.IsStationReady(RecipeCatalog.ById(RecipeCatalog.Congee)), true);

        // 买了大灶：硬菜解锁
        mask = KitchenStationRules.MaskStove | KitchenStationRules.MaskBigStove;
        Check("买大灶后能上架红烧肉", menu.Toggle(RecipeCatalog.Pork, out _), true);
        Check("大灶也能上架醉鱼", menu.Toggle(RecipeCatalog.DrunkenFish, out _), true);
        Check("菜单加到上限 5 道", menu.ServedCount, InnMenu.MaxServed);
        Check("满 5 道后花雕鸡被拒", menu.Toggle(RecipeCatalog.WineChicken, out _), false);
        Check("停掉清炒时蔬", menu.Toggle(RecipeCatalog.Greens, out _), true);
        Check("空出位子后能上架花雕鸡", menu.Toggle(RecipeCatalog.WineChicken, out _), true);
        Check("此时在售 5 道", menu.ServedCount, 5);

        // 装了蒸笼：蒸菜解锁（先空位）
        mask |= KitchenStationRules.MaskSteamer;
        Check("停掉白粥", menu.Toggle(RecipeCatalog.Congee, out _), true);
        Check("装蒸笼后能上架粉蒸肉", menu.Toggle(RecipeCatalog.SteamedPork, out _), true);
        Check("蒸笼也能上架桂花糕（先停醉鱼）", menu.Toggle(RecipeCatalog.DrunkenFish, out _)
            && menu.Toggle(RecipeCatalog.OsmanthusCake, out _), true);

        // 拆大灶：硬菜自动摘掉，补足到下限（按目录顺序补的是土灶档）
        mask = KitchenStationRules.MaskStove | KitchenStationRules.MaskSteamer;
        menu.EnsureValid();
        Check("拆大灶后红烧肉被摘", menu.IsServed(RecipeCatalog.Pork), false);
        Check("拆大灶后花雕鸡被摘", menu.IsServed(RecipeCatalog.WineChicken), false);
        Check("拆大灶后醉鱼被摘", menu.IsServed(RecipeCatalog.DrunkenFish), false);
        Check("拆大灶后仍在售 ≥ 3 道", menu.ServedCount >= InnMenu.MinServed, true);
        bool leftOk = true;
        for (int i = 0; i < menu.ServedIds.Count; i++)
        {
            leftOk &= KitchenStationRules.Satisfied(RecipeCatalog.ById(menu.ServedIds[i]), mask);
        }
        Check("拆大灶后剩下的菜设备都够", leftOk, true);
        Check("拆大灶后蒸菜还在（有蒸笼）", menu.IsServed(RecipeCatalog.SteamedPork), true);

        // 拆蒸笼：蒸菜也摘掉
        mask = KitchenStationRules.MaskStove;
        menu.EnsureValid();
        Check("拆蒸笼后粉蒸肉被摘", menu.IsServed(RecipeCatalog.SteamedPork), false);
        Check("拆蒸笼后桂花糕被摘", menu.IsServed(RecipeCatalog.OsmanthusCake), false);
        Check("拆完蒸笼后还有 3 道土灶家常", menu.ServedCount, InnMenu.MinServed);

        // 一口灶都没有：做不了任何菜，菜单清空；补回土灶后恢复 3 道
        mask = 0;
        menu.EnsureValid();
        Check("没有设备时菜单清空", menu.ServedCount, 0);
        mask = KitchenStationRules.MaskStove;
        menu.EnsureValid();
        Check("补回土灶后菜单恢复 3 道", menu.ServedCount, InnMenu.MinServed);

        // 解锁与设备是两道独立的门：独家菜仍要好感敬重
        InnFavor favor = new InnFavor();
        int altMask = KitchenStationRules.MaskStove;
        InnMenu exclusiveMenu = new InnMenu();
        exclusiveMenu.SetUnlockCheck(r => r.UnlockMet(favor.Get(r.requiredFaction)));
        exclusiveMenu.SetStationCheck(r => KitchenStationRules.Satisfied(r, altMask));
        Check("势力中立时素斋上不了架（设备够也不行）", exclusiveMenu.Toggle(RecipeCatalog.VegetarianFeast, out _), false);

        favor.Set(GuestFaction.Orthodox, RecipeCatalog.ExclusiveFavor);
        Check("正派敬重 + 土灶：素斋能上架", exclusiveMenu.Toggle(RecipeCatalog.VegetarianFeast, out _), true);

        favor.Set(GuestFaction.Evil, RecipeCatalog.ExclusiveFavor);
        Check("邪派敬重 + 只有土灶：炭火烤肉被拒", exclusiveMenu.Toggle(RecipeCatalog.CharcoalRoast, out string roastDenied), false);
        Check("炭火烤肉拒绝原因写「大灶 或 烤炉」",
            !string.IsNullOrEmpty(roastDenied) && roastDenied.Contains("大灶") && roastDenied.Contains("烤炉"), true);
        altMask = KitchenStationRules.MaskGrill;
        Check("邪派敬重 + 有烤炉：炭火烤肉能上架", exclusiveMenu.Toggle(RecipeCatalog.CharcoalRoast, out _), true);
    }

    // ── 4. PickFor / EnsureValid 同一口径 ──────────────

    private static void CheckPickForAndEnsureValid()
    {
        int mask = KitchenStationRules.MaskStove | KitchenStationRules.MaskBigStove;
        InnMenu menu = new InnMenu();
        menu.SetStationCheck(recipe => KitchenStationRules.Satisfied(recipe, mask));

        // 配齐料，让「料够」不再是拒绝点单的原因
        InnInventory inventory = new InnInventory();
        inventory.Buy(IngredientType.Rice, 40, out _);
        inventory.Buy(IngredientType.Vegetable, 40, out _);
        inventory.Buy(IngredientType.Meat, 40, out _);
        inventory.Buy(IngredientType.Wine, 40, out _);

        Check("上架红烧肉", menu.Toggle(RecipeCatalog.Pork, out _), true);
        Check("上架醉鱼", menu.Toggle(RecipeCatalog.DrunkenFish, out _), true);

        // 不调 EnsureValid，直接把大灶拆掉：菜单里还挂着硬菜，但 PickFor 不能点到它们
        mask = KitchenStationRules.MaskStove;
        var rng = new System.Random(12345);
        bool pickedBigStoveDish = false;
        bool pickedNothing = false;
        for (int i = 0; i < 400; i++)
        {
            Recipe picked = menu.PickFor(GuestFaction.Evil, inventory.CanCook, rng);
            if (picked == null)
            {
                pickedNothing = true;
                continue;
            }

            if (picked.id == RecipeCatalog.Pork || picked.id == RecipeCatalog.DrunkenFish)
            {
                pickedBigStoveDish = true;
            }
        }

        Check("拆灶后 PickFor 点不到硬菜", pickedBigStoveDish, false);
        Check("拆灶后仍有土灶家常可点", pickedNothing, false);

        // EnsureValid 把硬菜从菜单摘掉（面板/存档不再留着它）
        menu.EnsureValid();
        Check("EnsureValid 摘掉红烧肉", menu.IsServed(RecipeCatalog.Pork), false);
        Check("EnsureValid 摘掉醉鱼", menu.IsServed(RecipeCatalog.DrunkenFish), false);
        Check("摘完补足到 3 道", menu.ServedCount, InnMenu.MinServed);
    }

    // ── 5. 新局配置：后院土灶 ───────────────────────────

    private static void CheckStarterStove()
    {
        Check("初始配置含土灶 ×1", InnStarterLayout.CountOf(InnStarterLayout.StoveId), 1);
        Check("土灶是 starter（不可卖/不可拆）", InnStarterLayout.IsStarterFurniture(InnStarterLayout.StoveId), true);

        bool stoveInCourtyard = false;
        bool stoveInHall = false;
        for (int i = 0; i < InnStarterLayout.Items.Length; i++)
        {
            StarterPlacement p = InnStarterLayout.Items[i];
            if (p.furnitureId != InnStarterLayout.StoveId)
            {
                continue;
            }

            stoveInCourtyard |= p.zone == (int)InnZoneId.Courtyard;
            stoveInHall |= p.zone == (int)InnZoneId.Hall;
        }

        Check("土灶摆在后院", stoveInCourtyard, true);
        Check("土灶不在大堂", stoveInHall, false);

        // 新局菜单（土灶一口）的 3 道默认菜都能做
        int stoveMask = KitchenStationRules.MaskStove;
        bool defaultsCookable = true;
        string[] defaults = RecipeCatalog.DefaultServedIds;
        for (int i = 0; i < defaults.Length; i++)
        {
            defaultsCookable &= KitchenStationRules.Satisfied(RecipeCatalog.ById(defaults[i]), stoveMask);
        }

        Check("新局默认 3 道菜土灶都做得出来", defaultsCookable, true);
        Check("新局菜单里做不出红烧肉", KitchenStationRules.Satisfied(RecipeCatalog.ById(RecipeCatalog.Pork), stoveMask), false);
    }

    // ── 6. 真实资产：新设备与夜防家具 ──────────────────

    private static void CheckFurnitureAssets()
    {
        Dictionary<string, FurnitureData> assets = LoadFurnitureAssets();

        FurnitureData stove = Get(assets, "stove_01");
        FurnitureData bigStove = Get(assets, "stove_02");
        FurnitureData steamer = Get(assets, "steamer_01");
        FurnitureData grill = Get(assets, "grill_01");
        FurnitureData lantern = Get(assets, "lantern_01");
        FurnitureData doghouse = Get(assets, "doghouse_01");

        Check("灶台 stove_01 是土灶工位", stove != null && stove.kitchenStation == KitchenStation.Stove, true);
        Check("大灶 stove_02 是大灶工位", bigStove != null && bigStove.kitchenStation == KitchenStation.BigStove, true);
        Check("灶台/大灶仍带 Kitchen 标签", stove != null && stove.providesTags.Contains(FurnitureTag.Kitchen)
            && bigStove != null && bigStove.providesTags.Contains(FurnitureTag.Kitchen), true);

        Check("蒸笼 steamer_01 资产存在", steamer != null, true);
        if (steamer != null)
        {
            Check("蒸笼是蒸笼工位", steamer.kitchenStation, KitchenStation.Steamer);
            Check("蒸笼 70 两", steamer.price, 70);
            Check("蒸笼 1×1", steamer.gridSize, new Vector2(1, 1));
            Check("蒸笼只许摆后院", steamer.allowedZoneMask, FurnitureData.ZoneMaskCourtyard);
            Check("蒸笼是厨具分类", steamer.category, FurnitureCategory.KitchenGear);
            Check("蒸笼不挂 Kitchen 标签（不参与出菜提速）", steamer.providesTags.Contains(FurnitureTag.Kitchen), false);
            Check("蒸笼 2 级可买", steamer.requiredRank, 2);
            Check("蒸笼功能文案写后厨设备", InnFurnitureInfo.FunctionText(steamer).Contains("蒸笼"), true);
        }

        Check("烤炉 grill_01 资产存在", grill != null, true);
        if (grill != null)
        {
            Check("烤炉是烤炉工位", grill.kitchenStation, KitchenStation.Grill);
            Check("烤炉 100 两", grill.price, 100);
            Check("烤炉 1×2", grill.gridSize, new Vector2(1, 2));
            Check("烤炉只许摆后院", grill.allowedZoneMask, FurnitureData.ZoneMaskCourtyard);
            Check("烤炉是厨具分类", grill.category, FurnitureCategory.KitchenGear);
            Check("烤炉不挂 Kitchen 标签", grill.providesTags.Contains(FurnitureTag.Kitchen), false);
            Check("烤炉 3 级可买", grill.requiredRank, 3);
        }

        Check("灯笼资产存在", lantern != null, true);
        if (lantern != null)
        {
            Check("灯笼院子夜防 +10%", lantern.nightGuardBonus, 10);
            Check("灯笼不是后厨设备", lantern.kitchenStation, KitchenStation.None);
        }

        Check("狗窝 doghouse_01 资产存在", doghouse != null, true);
        if (doghouse != null)
        {
            Check("狗窝院子夜防 +15%", doghouse.nightGuardBonus, 15);
            Check("狗窝 45 两", doghouse.price, 45);
            Check("狗窝 1×1", doghouse.gridSize, new Vector2(1, 1));
            Check("狗窝只许摆后院", doghouse.allowedZoneMask, FurnitureData.ZoneMaskCourtyard);
            Check("狗窝不是后厨设备", doghouse.kitchenStation, KitchenStation.None);
            Check("狗窝功能文案写院子夜防", InnFurnitureInfo.FunctionText(doghouse).Contains("摸店 −15%"), true);
        }

        // 新三件：预制体不缺、外形表有拼件（不是单块方块）、分类都落在商店页签里
        FurnitureGenerator.ReloadShapeTable();
        string[] newIds = { "steamer_01", "grill_01", "doghouse_01" };
        bool prefabOk = true;
        int shapeProblems = 0;
        for (int i = 0; i < newIds.Length; i++)
        {
            FurnitureData data = Get(assets, newIds[i]);
            if (data == null || data.prefab == null)
            {
                prefabOk = false;
                continue;
            }

            shapeProblems += FurnitureGenerator.ShapeProblems(data.furnitureId, data.GridSizeInt).Length;
        }

        Check("新家具都有预制体", prefabOk, true);
        Check("新家具都有拼件外观且不越界埋地", shapeProblems, 0);

        bool kitchenGearInTab = false;
        for (int i = 0; i < InnFurnitureInfo.ShopTabs.Length; i++)
        {
            ShopCategoryTab tab = InnFurnitureInfo.ShopTabs[i];
            if (tab.categories == null)
            {
                continue;
            }

            for (int c = 0; c < tab.categories.Length; c++)
            {
                if (tab.categories[c] == FurnitureCategory.KitchenGear)
                {
                    kitchenGearInTab = true;
                }
            }
        }

        Check("厨具分类落在商店页签里", kitchenGearInTab, true);
    }

    // ── 7. 院子夜防：RaidChance 唯一判定口 ─────────────

    private static void CheckNightGuard()
    {
        // 院子空着（加成 0）= 现状数值，一点都不变
        CheckNear("无院子家具：35% 摸店不变", InnNightActionRules.RaidChance(0.35f, 0f), 0.35f);
        CheckNear("无院子家具：70% 摸店不变", InnNightActionRules.RaidChance(0.70f, 0f), 0.70f);
        CheckNear("无院子家具：18% 摸店不变", InnNightActionRules.RaidChance(0.18f, 0f), 0.18f);

        CheckNear("灯笼 −10 点", InnNightActionRules.RaidChance(0.35f, 0.10f), 0.25f);
        CheckNear("狗窝 −15 点", InnNightActionRules.RaidChance(0.35f, 0.15f), 0.20f);
        CheckNear("灯笼+狗窝 −25 点", InnNightActionRules.RaidChance(0.35f, 0.25f), 0.10f);

        // 封顶 25 点：再多也不超过
        CheckNear("院子加成封顶 25 点", InnNightActionRules.RaidChance(0.35f, 0.60f), 0.10f);
        // 硬下限 5%：加成再大也留一点风险
        CheckNear("摸店概率下限 5%", InnNightActionRules.RaidChance(0.10f, 0.25f), 0.05f);
        // 硬上限 75%：拼命档 100% 也压到 75%
        CheckNear("摸店概率上限 75%", InnNightActionRules.RaidChance(1f, 0f), 0.75f);
        // 本来就不来的对手，给多少加成都还是 0
        CheckNear("不来夜里的对手仍是 0", InnNightActionRules.RaidChance(0f, 0.25f), 0f);
        // 负加成当 0
        CheckNear("负加成忽略", InnNightActionRules.RaidChance(0.35f, -0.5f), 0.35f);

        // 结算：35% 摸店的对手在家里有狗窝+灯笼（25 点）时，掷 0.09 就不来了；掷 0.05 才会被摸
        float adjusted = InnNightActionRules.RaidChance(0.35f, 0.25f);
        Check("25 点夜防后：掷 0.10（刚够线）没来",
            InnCounterRaid.Resolve(2, adjusted, false, 0.10f, 0.5f).outcome, InnRaidOutcome.None);
        Check("25 点夜防后：掷 0.05 被摸",
            InnCounterRaid.Resolve(2, adjusted, false, 0.05f, 0.5f).outcome, InnRaidOutcome.Stolen);
        Check("无夜防时：掷 0.30 被摸",
            InnCounterRaid.Resolve(2, InnNightActionRules.RaidChance(0.35f, 0f), false, 0.30f, 0.5f).outcome,
            InnRaidOutcome.Stolen);

        // 守夜行动本身仍是「必成」，院子加成不改它（只在没守夜时压对手摸店率）
        CheckNear("守夜必成不受夜防影响", InnNightActionRules.Chance(InnNightActionType.GuardNight, 0, 0f, 100f, true), 1f);
        Check("夜防封顶常量 0.25", InnNightActionRules.YardGuardMaxBonus, 0.25f);
    }

    // ── 工具 ───────────────────────────────────────────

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

    private static FurnitureData Get(Dictionary<string, FurnitureData> assets, string id)
    {
        FurnitureData data;
        return assets != null && assets.TryGetValue(id, out data) ? data : null;
    }

    private static void CheckNear(string label, float actual, float expected)
    {
        if (Math.Abs(actual - expected) < 0.0005f)
        {
            passed++;
            return;
        }

        failures.Add($"{label}：期望 {expected:0.000}，实际 {actual:0.000}");
    }

    private static void Check(string label, object actual, object expected)
    {
        if (Equals(actual, expected))
        {
            passed++;
            return;
        }

        failures.Add($"{label}：期望 {expected}，实际 {actual}");
    }
}
