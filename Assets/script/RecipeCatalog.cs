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

    private readonly IngredientType[] ingredientTypes;
    private readonly int[] ingredientCounts;

    public Recipe(string id, string name, int price, float cookSeconds, GuestFaction crowd,
                  IngredientType[] types, int[] counts)
    {
        this.id = id;
        this.name = name;
        this.price = price;
        this.cookSeconds = cookSeconds;
        this.crowd = crowd;
        ingredientTypes = types;
        ingredientCounts = counts;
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
/// 6 道菜覆盖 4 种食材的全部组合方式，价格从 6 到 14：
/// 便宜的只用米/菜，贵的要肉或酒 —— 于是「今天卖哪几道」直接决定要囤什么料。
/// 开局默认在售 3 道最便宜的（<see cref="DefaultServedIds"/>），玩家可以换成贵的，但要先补货。
/// </para>
/// 菜单上限 5 道（<see cref="InnMenu.MaxServed"/>），所以 6 道里永远有一道卖不了 —— 选择才有代价。
/// </summary>
public static class RecipeCatalog
{
    public const string Congee = "congee";
    public const string Noodle = "noodle";
    public const string Greens = "greens";
    public const string Pork = "pork";
    public const string WineChicken = "wine_chicken";
    public const string DrunkenFish = "drunken_fish";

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
            new[] { IngredientType.Meat, IngredientType.Wine }, new[] { 2, 1 })
    };

    /// <summary>开局在售：3 道便宜菜，正好卡在菜单下限（<see cref="InnMenu.MinServed"/>）。</summary>
    private static readonly string[] defaultServed = { Congee, Greens, Noodle };

    public static IReadOnlyList<Recipe> All => recipes;

    public static int Count => recipes.Length;

    public static string[] DefaultServedIds => (string[])defaultServed.Clone();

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

        return null;
    }

    public static Recipe At(int index)
    {
        return index >= 0 && index < recipes.Length ? recipes[index] : null;
    }
}
