using System.Collections.Generic;

/// <summary>
/// 一道菜（第 11 周）。
/// <para>
/// **售价是「基础价」**：实际单人餐饮 = 菜价 + 餐位翻台加成 + 备料加成（见
/// <see cref="NeedMatcher.MealValueFor"/>）。这样第 10 周「多摆桌椅多收钱」的结论不会被推翻，
/// 同时「卖贵菜」多出来的一截是玩家自己选的。
/// </para>
/// <para>
/// 定价锚点：**基础价 ≈ 8 + 食材成本 + 溢价**。8 是第 10 周那版的固定餐费，
/// 减掉食材成本后净收益与老版本持平；贵的菜再给 0–2 两溢价，作为「要囤肉囤酒、出菜更慢」的回报。
/// 改价必须同时看 <see cref="IngredientCost"/>，否则会出现「卖一道亏一道」（自检会抓）。
/// </para>
/// </summary>
public class Recipe
{
    public readonly string id;
    public readonly string name;
    public readonly int price;
    public readonly float cookSeconds;

    /// <summary>偏爱这道菜的客群；None 表示谁都可以点（家常菜）。</summary>
    public readonly GuestFaction crowd;

    /// <summary>
    /// 解锁所需势力（第 14 周）；<see cref="GuestFaction.None"/> = 家常菜，开局就能卖。
    /// 独家菜的 crowd 与 requiredFaction 是同一个势力 —— 会做这道的师傅只认这一路客人。
    /// </summary>
    public readonly GuestFaction requiredFaction;

    /// <summary>解锁所需该势力好感；0 = 无门槛。四道独家菜统一取「敬重」（+35）。</summary>
    public readonly int requiredFavor;

    /// <summary>
    /// 后厨工位门槛（Phase 5）：要做这道菜后院里得有哪个设备。
    /// <see cref="KitchenStation.None"/> = 不限设备（副本/招牌/时令等动态菜）。
    /// </summary>
    public readonly KitchenStation requiredStation;

    /// <summary>替代工位（Phase 5）：有它也能做（烤炉顶替大灶做炭火烤肉）。一般 <see cref="KitchenStation.None"/>。</summary>
    public readonly KitchenStation alternateStation;

    private readonly IngredientType[] ingredientTypes;
    private readonly int[] ingredientCounts;

    public Recipe(string id, string name, int price, float cookSeconds, GuestFaction crowd,
                  IngredientType[] types, int[] counts,
                  GuestFaction requiredFaction = GuestFaction.None, int requiredFavor = 0,
                  KitchenStation requiredStation = KitchenStation.None,
                  KitchenStation alternateStation = KitchenStation.None)
    {
        this.id = id;
        this.name = name;
        this.price = price;
        this.cookSeconds = cookSeconds;
        this.crowd = crowd;
        this.requiredFaction = requiredFaction;
        this.requiredFavor = requiredFavor;
        this.requiredStation = requiredStation;
        this.alternateStation = alternateStation;
        ingredientTypes = types;
        ingredientCounts = counts;
    }

    /// <summary>后厨设备文案：「需 大灶」/「需 大灶 或 烤炉」；无需设备返回空串。</summary>
    public string StationHint()
    {
        return KitchenStationRules.Hint(requiredStation, alternateStation);
    }

    /// <summary>是否需要后厨设备（菜单面板据此多写一段设备说明）。</summary>
    public bool NeedsStation => requiredStation != KitchenStation.None;

    /// <summary>是否是势力独家菜（要好感才能上架）。</summary>
    public bool IsExclusive => requiredFaction != GuestFaction.None && requiredFavor > 0;

    /// <summary>给定该势力的好感，这道菜解没解锁。纯函数，自检与面板共用。</summary>
    public bool UnlockMet(int factionFavor)
    {
        return !IsExclusive || factionFavor >= requiredFavor;
    }

    /// <summary>「需正派敬重 +35」；家常菜返回「家常」。</summary>
    public string UnlockHint()
    {
        return IsExclusive
            ? $"需{GuestFactionInfo.DisplayName(requiredFaction)}敬重 +{requiredFavor}"
            : "家常";
    }

    public int IngredientKinds => ingredientTypes != null ? ingredientTypes.Length : 0;

    public IngredientType IngredientAt(int index) => ingredientTypes[index];

    public int CountAt(int index) => ingredientCounts[index];

    /// <summary>「米×2 · 肉×1」。</summary>
    public string DescribeIngredients()
    {
        if (ingredientTypes == null || ingredientTypes.Length == 0)
        {
            return "无需食材";
        }

        string text = string.Empty;
        for (int i = 0; i < ingredientTypes.Length; i++)
        {
            if (i > 0)
            {
                text += " · ";
            }

            text += $"{IngredientInfo.DisplayName(ingredientTypes[i])}×{ingredientCounts[i]}";
        }

        return text;
    }

    /// <summary>食材按市价的成本，日结与 UI 用来说明「这道菜赚多少」。</summary>
    public int IngredientCost()
    {
        if (ingredientTypes == null)
        {
            return 0;
        }

        int cost = 0;
        for (int i = 0; i < ingredientTypes.Length; i++)
        {
            cost += IngredientInfo.UnitPrice(ingredientTypes[i]) * ingredientCounts[i];
        }

        return cost;
    }

    public string CrowdHint => crowd == GuestFaction.None
        ? "家常"
        : $"{GuestFactionInfo.DisplayName(crowd)}偏爱";
}

/// <summary>
/// 菜谱目录：**唯一真源**（纯静态，无 Unity 依赖）。
/// <para>
/// 12 道菜分三层：**6 道家常菜**（走 4 种食材的全部组合，价格 10–18，开局就能卖）、
/// **2 道蒸菜**（Phase 5：粉蒸肉 / 桂花糕，要蒸笼才做，售价 15–18）
/// 与**4 道势力独家菜**（第 14 周，各要对应势力好感摸到「敬重 +35」才解锁，价格 16–24）。
/// 便宜的只用米/菜，贵的要肉或酒 —— 于是「今天卖哪几道」直接决定要囤什么料。
/// 开局默认在售 3 道最便宜的（<see cref="DefaultServedIds"/>），玩家可以换成贵的，但要先补货。
/// </para>
/// <para>
/// **设备决定可做集合（Phase 5）**：白粥/阳春面/清炒时蔬要「有火」（土灶即可）；
/// 红烧肉/醉鱼/花雕鸡要**大灶**；粉蒸肉/桂花糕要**蒸笼**；炭火烤肉可以用烤炉顶替大灶。
/// 判定只在 <see cref="KitchenStationRules"/> 一处；只有后院里的设备算数。
/// </para>
/// <para>
/// 菜单上限 5 道（<see cref="InnMenu.MaxServed"/>），所以 12 道里永远卖不全 —— 选择才有代价。
/// **解锁 ≠ 要上架**：全解锁也塞不进 5 个位置。
/// </para>
/// <para>
/// 独家菜的毛利（12–15）比家常菜（8–10）高一截，这就是「敬重」的实际回报 ——
/// 好感本身只改抽客权重，光靠它玩家感受不到回报。代价是料钱贵、出菜慢（12–22s），
/// 客流高峰时排不进厨房。
/// </para>
/// </summary>
public static class RecipeCatalog
{
    public const string Congee = "congee";
    public const string Noodle = "noodle";
    public const string Greens = "greens";
    public const string Pork = "pork";
    public const string WineChicken = "wine_chicken";
    public const string DrunkenFish = "drunken_fish";

    // ── 蒸菜（Phase 5）：要蒸笼才做得了；排在家常菜末尾、独家菜之前 ──
    public const string SteamedPork = "steamed_pork";        // 粉蒸肉
    public const string OsmanthusCake = "osmanthus_cake";    // 桂花糕

    // ── 势力独家菜（第 14 周）：id 一旦发布就不要改，好感存档里存的是菜单 id ──
    public const string VegetarianFeast = "vegetarian_feast";   // 正派 · 素斋
    public const string CharcoalRoast = "charcoal_roast";       // 邪派 · 炭火烤肉
    public const string ImperialPot = "imperial_pot";           // 朝廷 · 一品锅
    public const string EightTreasureDuck = "eight_treasure_duck"; // 商帮 · 八宝鸭

    /// <summary>独家菜的解锁门槛：该势力摸到「敬重」。</summary>
    public const int ExclusiveFavor = 35;

    private static readonly Recipe[] recipes =
    {
        // 土灶档：任何明火设备都能做（新局自带土灶 = 这 3 道）
        new Recipe(Congee, "白粥", 10, 6f, GuestFaction.None,
            new[] { IngredientType.Rice }, new[] { 2 }, GuestFaction.None, 0,
            KitchenStation.Stove),
        new Recipe(Noodle, "阳春面", 11, 8f, GuestFaction.Court,
            new[] { IngredientType.Rice, IngredientType.Vegetable }, new[] { 2, 1 }, GuestFaction.None, 0,
            KitchenStation.Stove),
        new Recipe(Greens, "清炒时蔬", 10, 7f, GuestFaction.Orthodox,
            new[] { IngredientType.Vegetable }, new[] { 2 }, GuestFaction.None, 0,
            KitchenStation.Stove),
        // 大灶档：买了大灶才解锁的硬菜
        new Recipe(Pork, "红烧肉", 17, 14f, GuestFaction.Evil,
            new[] { IngredientType.Meat, IngredientType.Vegetable }, new[] { 2, 1 }, GuestFaction.None, 0,
            KitchenStation.BigStove),
        new Recipe(DrunkenFish, "醉鱼", 14, 15f, GuestFaction.Orthodox,
            new[] { IngredientType.Vegetable, IngredientType.Wine }, new[] { 1, 2 }, GuestFaction.None, 0,
            KitchenStation.BigStove),
        new Recipe(WineChicken, "花雕鸡", 18, 16f, GuestFaction.Guild,
            new[] { IngredientType.Meat, IngredientType.Wine }, new[] { 2, 1 }, GuestFaction.None, 0,
            KitchenStation.BigStove),

        // 蒸笼档（Phase 5）：毛利 11，仍压在独家菜（≥12）之下
        new Recipe(SteamedPork, "粉蒸肉", 18, 15f, GuestFaction.None,
            new[] { IngredientType.Meat, IngredientType.Rice }, new[] { 2, 1 }, GuestFaction.None, 0,
            KitchenStation.Steamer),
        new Recipe(OsmanthusCake, "桂花糕", 15, 10f, GuestFaction.None,
            new[] { IngredientType.Rice, IngredientType.Wine }, new[] { 2, 1 }, GuestFaction.None, 0,
            KitchenStation.Steamer),

        // 独家菜一律排在后面：EnsureValid 补菜按目录顺序走，先补家常的，不会莫名其妙补上独家菜。
        // 独家菜只叠「至少一口能开火的灶」（Stove 档）+ 势力敬重，不再叠大灶/蒸笼门槛。
        new Recipe(VegetarianFeast, "素斋", 16, 12f, GuestFaction.Orthodox,
            new[] { IngredientType.Vegetable, IngredientType.Rice }, new[] { 3, 1 },
            GuestFaction.Orthodox, ExclusiveFavor, KitchenStation.Stove),
        // 炭火烤肉：大灶能做，有烤炉也能做（仍守邪派敬重锁）
        new Recipe(CharcoalRoast, "炭火烤肉", 22, 18f, GuestFaction.Evil,
            new[] { IngredientType.Meat }, new[] { 3 },
            GuestFaction.Evil, ExclusiveFavor, KitchenStation.BigStove, KitchenStation.Grill),
        new Recipe(ImperialPot, "一品锅", 24, 22f, GuestFaction.Court,
            new[] { IngredientType.Meat, IngredientType.Vegetable, IngredientType.Rice }, new[] { 2, 2, 1 },
            GuestFaction.Court, ExclusiveFavor, KitchenStation.Stove),
        new Recipe(EightTreasureDuck, "八宝鸭", 23, 20f, GuestFaction.Guild,
            new[] { IngredientType.Meat, IngredientType.Wine, IngredientType.Rice }, new[] { 2, 2, 1 },
            GuestFaction.Guild, ExclusiveFavor, KitchenStation.Stove)
    };

    /// <summary>开局在售：3 道便宜菜，正好卡在菜单下限（<see cref="InnMenu.MinServed"/>）。</summary>
    private static readonly string[] defaultServed = { Congee, Greens, Noodle };

    public static IReadOnlyList<Recipe> All => recipes;

    public static int Count => recipes.Length;

    public static string[] DefaultServedIds => (string[])defaultServed.Clone();

    /// <summary>
    /// 运行时副本菜注册表（第 19 周偷菜谱）。**不进静态 All/Count** —— 那张表是「所有玩家开局都有的菜」，
    /// 被第 11/14 周自检钉死在 10 道；副本菜是这一局的战利品，F8 重开清空，性质不同。
    /// 只让 ById 多查一层：菜单、厨房、库存都走 ById，副本菜因此自动获得完整的做菜链路。
    /// </summary>
    private static InnStolenRecipeBook stolenBook;
    private static InnDynamicRecipeBook dynamicBook;   // 第 20 周：研发招牌菜 / 时令菜

    public static void SetStolenBook(InnStolenRecipeBook book)
    {
        stolenBook = book;
    }

    public static void SetDynamicBook(InnDynamicRecipeBook book)
    {
        dynamicBook = book;
    }

    public static Recipe ById(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        for (int i = 0; i < recipes.Length; i++)
        {
            if (recipes[i].id == id)
            {
                return recipes[i];
            }
        }

        Recipe found = stolenBook != null ? stolenBook.Find(id) : null;
        return found != null ? found : (dynamicBook != null ? dynamicBook.Find(id) : null);
    }

    public static Recipe At(int index)
    {
        return index >= 0 && index < recipes.Length ? recipes[index] : null;
    }
}
