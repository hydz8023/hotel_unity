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

    private readonly IngredientType[] ingredientTypes;
    private readonly int[] ingredientCounts;

    public Recipe(string id, string name, int price, float cookSeconds, GuestFaction crowd,
                  IngredientType[] types, int[] counts,
                  GuestFaction requiredFaction = GuestFaction.None, int requiredFavor = 0)
    {
        this.id = id;
        this.name = name;
        this.price = price;
        this.cookSeconds = cookSeconds;
        this.crowd = crowd;
        this.requiredFaction = requiredFaction;
        this.requiredFavor = requiredFavor;
        ingredientTypes = types;
        ingredientCounts = counts;
    }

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
/// 10 道菜分两层：**6 道家常菜**（走 4 种食材的全部组合，价格 10–18，开局就能卖）
/// 与**4 道势力独家菜**（第 14 周，各要对应势力好感摸到「敬重 +35」才解锁，价格 16–24）。
/// 便宜的只用米/菜，贵的要肉或酒 —— 于是「今天卖哪几道」直接决定要囤什么料。
/// 开局默认在售 3 道最便宜的（<see cref="DefaultServedIds"/>），玩家可以换成贵的，但要先补货。
/// </para>
/// <para>
/// 菜单上限 5 道（<see cref="InnMenu.MaxServed"/>），所以 10 道里永远卖不全 —— 选择才有代价。
/// **解锁 ≠ 要上架**：四道全解锁也塞不进 5 个位置。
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

    // ── 势力独家菜（第 14 周）：id 一旦发布就不要改，好感存档里存的是菜单 id ──
    public const string VegetarianFeast = "vegetarian_feast";   // 正派 · 素斋
    public const string CharcoalRoast = "charcoal_roast";       // 邪派 · 炭火烤肉
    public const string ImperialPot = "imperial_pot";           // 朝廷 · 一品锅
    public const string EightTreasureDuck = "eight_treasure_duck"; // 商帮 · 八宝鸭

    /// <summary>独家菜的解锁门槛：该势力摸到「敬重」。</summary>
    public const int ExclusiveFavor = 35;

    private static readonly Recipe[] recipes =
    {
        new Recipe(Congee, "白粥", 10, 6f, GuestFaction.None,
            new[] { IngredientType.Rice }, new[] { 2 }),
        new Recipe(Noodle, "阳春面", 11, 8f, GuestFaction.Court,
            new[] { IngredientType.Rice, IngredientType.Vegetable }, new[] { 2, 1 }),
        new Recipe(Greens, "清炒时蔬", 10, 7f, GuestFaction.Orthodox,
            new[] { IngredientType.Vegetable }, new[] { 2 }),
        new Recipe(Pork, "红烧肉", 17, 14f, GuestFaction.Evil,
            new[] { IngredientType.Meat, IngredientType.Vegetable }, new[] { 2, 1 }),
        new Recipe(DrunkenFish, "醉鱼", 14, 15f, GuestFaction.Orthodox,
            new[] { IngredientType.Vegetable, IngredientType.Wine }, new[] { 1, 2 }),
        new Recipe(WineChicken, "花雕鸡", 18, 16f, GuestFaction.Guild,
            new[] { IngredientType.Meat, IngredientType.Wine }, new[] { 2, 1 }),

        // 独家菜一律排在后面：EnsureValid 补菜按目录顺序走，先补家常的，不会莫名其妙补上独家菜
        new Recipe(VegetarianFeast, "素斋", 16, 12f, GuestFaction.Orthodox,
            new[] { IngredientType.Vegetable, IngredientType.Rice }, new[] { 3, 1 },
            GuestFaction.Orthodox, ExclusiveFavor),
        new Recipe(CharcoalRoast, "炭火烤肉", 22, 18f, GuestFaction.Evil,
            new[] { IngredientType.Meat }, new[] { 3 },
            GuestFaction.Evil, ExclusiveFavor),
        new Recipe(ImperialPot, "一品锅", 24, 22f, GuestFaction.Court,
            new[] { IngredientType.Meat, IngredientType.Vegetable, IngredientType.Rice }, new[] { 2, 2, 1 },
            GuestFaction.Court, ExclusiveFavor),
        new Recipe(EightTreasureDuck, "八宝鸭", 23, 20f, GuestFaction.Guild,
            new[] { IngredientType.Meat, IngredientType.Wine, IngredientType.Rice }, new[] { 2, 2, 1 },
            GuestFaction.Guild, ExclusiveFavor)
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
