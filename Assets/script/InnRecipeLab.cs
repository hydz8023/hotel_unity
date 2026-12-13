using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// 研发/时令菜的动态注册表（v1.0 第 20 周第 2 步）。与第 19 周的副本菜一样，
/// 不进 <see cref="RecipeCatalog"/> 静态 10 道表（那张表被第 11/14 周自检钉死），
/// 只在 ById 多查一层 —— 菜单、厨房、库存自动获得完整链路。
///
/// 与副本菜的差别：副本菜是「这一局的战利品」，本表是「这一局研发/时令的菜」，
/// 两者分开存，F8 一起清，但存档字段不同，旧档读空串就是没研发过。
/// </summary>
public sealed class InnDynamicRecipeBook
{
    private readonly Dictionary<string, Recipe> recipes = new Dictionary<string, Recipe>();

    public int Count => recipes.Count;

    public IReadOnlyCollection<string> Ids => recipes.Keys;

    public bool Add(Recipe recipe)
    {
        if (recipe == null || string.IsNullOrEmpty(recipe.id) || recipes.ContainsKey(recipe.id))
        {
            return false;
        }
        recipes.Add(recipe.id, recipe);
        return true;
    }

    public Recipe Find(string id)
    {
        Recipe recipe;
        return !string.IsNullOrEmpty(id) && recipes.TryGetValue(id, out recipe) ? recipe : null;
    }

    public bool Contains(string id)
    {
        return !string.IsNullOrEmpty(id) && recipes.ContainsKey(id);
    }

    /// <summary>换季时摘掉昨天的时令菜：菜单里还挂着就由 EnsureValid 顺手清掉。</summary>
    public bool Remove(string id)
    {
        return !string.IsNullOrEmpty(id) && recipes.Remove(id);
    }

    public string ExportIds()
    {
        List<string> ids = new List<string>(recipes.Keys);
        ids.Sort(StringComparer.Ordinal);
        return string.Join("|", ids);
    }

    public void ImportIds(string data, Func<string, Recipe> factory)
    {
        recipes.Clear();
        if (string.IsNullOrEmpty(data) || factory == null)
        {
            return;
        }
        string[] ids = data.Split('|');
        for (int i = 0; i < ids.Length; i++)
        {
            if (!string.IsNullOrEmpty(ids[i]))
            {
                Add(factory(ids[i]));
            }
        }
    }

    public void Reset()
    {
        recipes.Clear();
    }
}

/// <summary>
/// 招牌菜与时令菜的唯一真源（纯 C#、纯函数）。
///
/// 招牌菜必须比偷来的菜强，否则第 20 周的研发线没有存在意义：
/// 偷来的花雕鸡售价 ×0.9、被点权重 ×0.8；研发的「秘制花雕鸡」售价 ×1.15、出菜快 10%、权重 ×1.25。
/// 代价是研发要花银两与食材，且一天只有一次机会 —— 偷是省钱，研发是变强，两条路不重叠。
/// </summary>
public static class InnSignatureRecipes
{
    public const string SignatureId = "sig_wine_chicken";
    public const string SignatureName = "秘制花雕鸡";

    public const string SummerId = "season_lotus_congee";
    public const string WinterId = "season_lamb_soup";

    /// <summary>招牌菜售价系数：18 → 21，比副本菜的 16 高一截。</summary>
    public const float SignaturePriceFactor = 1.15f;

    /// <summary>招牌菜出菜时间系数：熟手师傅手快。</summary>
    public const float SignatureCookFactor = 0.9f;

    /// <summary>招牌菜被点权重系数：自家招牌，客人比家常菜更愿意点。</summary>
    public const float SignatureWeightFactor = 1.25f;

    /// <summary>时令菜被点权重系数：应季但不稀奇。</summary>
    public const float SeasonalWeightFactor = 1.1f;

    /// <summary>一轮 6 天：前 3 天暑、后 3 天寒，好了玩家一天一换。</summary>
    public const int SeasonalCycleDays = 6;

    /// <summary>从一道家常菜造招牌菜。食材沿用原菜，只改 id / 名字 / 售价 / 时长。</summary>
    public static Recipe SignatureFrom(Recipe source)
    {
        if (source == null)
        {
            return null;
        }

        IngredientType[] types = new IngredientType[source.IngredientKinds];
        int[] counts = new int[source.IngredientKinds];
        for (int i = 0; i < source.IngredientKinds; i++)
        {
            types[i] = source.IngredientAt(i);
            counts[i] = source.CountAt(i);
        }

        int price = Math.Max(1, (int)Math.Round(
            source.price * SignaturePriceFactor, MidpointRounding.AwayFromZero));
        float seconds = (float)Math.Round(source.cookSeconds * SignatureCookFactor, 1);
        return new Recipe(SignatureId, SignatureName, price, seconds, source.crowd, types, counts);
    }

    public static Recipe Signature()
    {
        return SignatureFrom(RecipeCatalog.ById(RecipeCatalog.WineChicken));
    }

    /// <summary>第 day 天的时令菜。day ≤0 按第 1 天处理（旧档/脏值兜底）。</summary>
    public static Recipe SeasonalForDay(int day)
    {
        int cycle = day <= 0 ? 1 : day;
        bool summer = ((cycle - 1) % SeasonalCycleDays) < SeasonalCycleDays / 2;
        return summer ? Summer() : Winter();
    }

    public static bool IsSeasonalId(string id)
    {
        return id == SummerId || id == WinterId;
    }

    public static Recipe Summer()
    {
        return new Recipe(SummerId, "荷叶粥", 12, 8f, GuestFaction.None,
            new[] { IngredientType.Rice, IngredientType.Vegetable }, new[] { 2, 1 });
    }

    public static Recipe Winter()
    {
        return new Recipe(WinterId, "羊肉汤", 19, 14f, GuestFaction.None,
            new[] { IngredientType.Meat, IngredientType.Vegetable }, new[] { 2, 1 });
    }

    /// <summary>读档时按 id 重建；不属于本模块的 id 直接忽略，不让脏存档炸掉。</summary>
    public static Recipe Rebuild(string id)
    {
        if (id == SignatureId)
        {
            return Signature();
        }
        return IsSeasonalId(id) ? SeasonalForId(id) : null;
    }

    private static Recipe SeasonalForId(string id)
    {
        return id == SummerId ? Summer() : Winter();
    }
}

/// <summary>
/// 菜谱熟练度：同一道菜出锅 N 次升 1 级（上限 3 级），每级出菜快 8%。
/// 只记次数、不记银两；次数存在布局档里，F8 清零。
/// </summary>
public sealed class InnRecipeMastery
{
    public const int CooksPerLevel = 4;
    public const int MaxLevel = 3;

    private readonly Dictionary<string, int> cooked = new Dictionary<string, int>();

    public IReadOnlyDictionary<string, int> Counters => cooked;

    /// <summary>记一次出锅；返回是否刚好升了一级（面板/提示据此说话）。</summary>
    public bool AddCook(string recipeId)
    {
        if (string.IsNullOrEmpty(recipeId))
        {
            return false;
        }
        int before = LevelOf(recipeId);
        int count;
        cooked.TryGetValue(recipeId, out count);
        cooked[recipeId] = count + 1;
        return LevelOf(recipeId) > before;
    }

    public int LevelOf(string recipeId)
    {
        int count;
        if (string.IsNullOrEmpty(recipeId) || !cooked.TryGetValue(recipeId, out count))
        {
            return 0;
        }
        int level = count / CooksPerLevel;
        return level > MaxLevel ? MaxLevel : level;
    }

    /// <summary>出菜速度倍率：0 级 1.0，3 级 0.76。厨房 Tick 乘它。</summary>
    public float CookSpeedFactor(string recipeId)
    {
        return 1f - 0.08f * LevelOf(recipeId);
    }

    public string Describe(string recipeId)
    {
        int level = LevelOf(recipeId);
        int count;
        cooked.TryGetValue(recipeId, out count);
        return level >= MaxLevel
            ? $"火候 {level} 级（已练满）"
            : $"火候 {level} 级（再做 {CooksPerLevel - count % CooksPerLevel} 道升级）";
    }

    public string Export()
    {
        List<string> parts = new List<string>();
        foreach (KeyValuePair<string, int> pair in cooked)
        {
            parts.Add(pair.Key + ":" + pair.Value.ToString(CultureInfo.InvariantCulture));
        }
        parts.Sort(StringComparer.Ordinal);
        return string.Join("|", parts);
    }

    /// <summary>旧档空串 = 没做过菜；计数值脏了按 0 处理，不让负数造出负等级。</summary>
    public void Import(string data)
    {
        cooked.Clear();
        if (string.IsNullOrEmpty(data))
        {
            return;
        }
        string[] parts = data.Split('|');
        for (int i = 0; i < parts.Length; i++)
        {
            string[] kv = parts[i].Split(':');
            int count;
            if (kv.Length == 2 && !string.IsNullOrEmpty(kv[0])
                && int.TryParse(kv[1], out count) && count > 0)
            {
                cooked[kv[0]] = count;
            }
        }
    }

    public void Reset()
    {
        cooked.Clear();
    }
}

/// <summary>
/// 菜品排行 → 客流加成（第 20 周第 3 步的唯一真源）。
/// 分数只由「在售菜是什么」和「练到几级」决定，不读随机、不读钱包 —— 面板与 StartDay 同一口径。
/// </summary>
public static class InnDishRanking
{
    /// <summary>平均分到这两个线就给 +1 / +2 位客流。开局三道家常均分 3，不给加成。</summary>
    public const float FlowThreshold1 = 4.5f;
    public const float FlowThreshold2 = 7f;
    public const int MaxFlowBonus = 2;

    public static int Score(string recipeId, int masteryLevel)
    {
        Recipe recipe = RecipeCatalog.ById(recipeId);
        if (recipe == null)
        {
            return 0;
        }

        // 用 price/4 四舍五入：10 两的家常菜 = 3 分，18 两的贵菜 = 5 分。
        // 不用整除 /6 —— 便宜菜会被压成 1 分，招牌菜再强也抬不动三道菜的平均。
        int score = (int)Math.Round(recipe.price / 4f, MidpointRounding.AwayFromZero);
        if (recipe.IsExclusive)
        {
            score += 1;                                     // 势力独家菜：有点名气
        }
        if (recipe.id == InnSignatureRecipes.SignatureId)
        {
            score += 3;                                     // 招牌菜才是排行的主角
        }
        if (InnSignatureRecipes.IsSeasonalId(recipe.id))
        {
            score += 2;                                     // 应季菜，客人专程来尝
        }
        if (recipe.id != null && recipe.id.StartsWith(InnStolenRecipeBook.IdPrefix, StringComparison.Ordinal))
        {
            score -= 2;                                     // 抄来的菜撑不起招牌
        }

        int level = masteryLevel < 0 ? 0 : (masteryLevel > InnRecipeMastery.MaxLevel ? InnRecipeMastery.MaxLevel : masteryLevel);
        return score + level;
    }

    /// <summary>在售菜的平均分决定客流加成。空菜单 0 分；越卖越差不会倒扣已有客流。</summary>
    public static int FlowBonus(IReadOnlyList<string> servedIds, InnRecipeMastery mastery)
    {
        if (servedIds == null || servedIds.Count == 0)
        {
            return 0;
        }

        float total = 0f;
        for (int i = 0; i < servedIds.Count; i++)
        {
            total += Score(servedIds[i], mastery != null ? mastery.LevelOf(servedIds[i]) : 0);
        }
        float average = total / servedIds.Count;
        int bonus = average >= FlowThreshold2 ? 2 : (average >= FlowThreshold1 ? 1 : 0);
        return Math.Max(0, Math.Min(MaxFlowBonus, bonus));
    }

    /// <summary>日结归因用的一行，和 FlowBonus 同一口径。</summary>
    public static string Describe(int bonus)
    {
        return bonus <= 0 ? string.Empty : $"菜品排行招来 {bonus} 位客";
    }
}
