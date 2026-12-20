using System;
using System.Collections.Generic;

/// <summary>
/// 偷来的副本菜（v1.0 第 19 周第 3 步）。纯 C#，运行时动态注册，不进 <see cref="RecipeCatalog"/> 的静态 10 道表
/// —— 那张表被第 11/14 周的自检钉死，而且它是「所有玩家开局都有的菜」，副本菜是**这一局的战利品**，性质不同。
///
/// 副本菜的口径（doc/v1.0-plan.md 第四节）：
/// - 可上架、与自家菜共占「在售 3–5 道」的名额，走同一个 <see cref="InnMenu.Toggle"/> 判定；
/// - 客人点单权重 ×<see cref="InnNightActionCatalog.StolenRecipeWeightFactor"/>（来源可疑，点得少）；
/// - 售价 ×<see cref="InnNightActionCatalog.StolenRecipePriceFactor"/>（偷来的不比自家的贵）；
/// - **不进独家菜体系**：requiredFaction = None，不因好感解锁，也不被好感掉回去摘掉。
/// </summary>
public sealed class InnStolenRecipeBook
{
    /// <summary>副本菜 id 前缀。id 发布后不改 —— 存档里存的是它。</summary>
    public const string IdPrefix = "stolen_";

    private readonly Dictionary<string, Recipe> stolen = new Dictionary<string, Recipe>();

    /// <summary>按对手序号生成稳定的副本菜 id，如 stolen_0。</summary>
    public static string IdFor(int rivalIndex)
    {
        return IdPrefix + Math.Max(0, rivalIndex).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 从对手的一道菜造副本：新 id、改名加「（抄来）」、售价 ×0.9、客群沿用。
    /// 食材与出菜时间逐项复制（Recipe 的 readonly 数组由 RecipeCatalog 持有，这里只读不写）。
    /// 同一 id 重复偷不叠加，返回 false。
    /// </summary>
    public bool Add(int rivalIndex, Recipe source)
    {
        if (source == null)
        {
            return false;
        }

        string id = IdFor(rivalIndex);
        if (stolen.ContainsKey(id))
        {
            return false;
        }

        IngredientType[] types = new IngredientType[source.IngredientKinds];
        int[] counts = new int[source.IngredientKinds];
        for (int i = 0; i < source.IngredientKinds; i++)
        {
            types[i] = source.IngredientAt(i);
            counts[i] = source.CountAt(i);
        }

        int price = Math.Max(1, (int)Math.Round(
            source.price * InnNightActionCatalog.StolenRecipePriceFactor, MidpointRounding.AwayFromZero));
        Recipe copy = new Recipe(
            id, source.name + "（抄来）", price, source.cookSeconds, source.crowd,
            types, counts);   // requiredFaction 默认 None：不进独家菜体系

        stolen.Add(id, copy);
        return true;
    }

    public Recipe Find(string id)
    {
        Recipe recipe;
        return !string.IsNullOrEmpty(id) && stolen.TryGetValue(id, out recipe) ? recipe : null;
    }

    public int Count => stolen.Count;

    public IReadOnlyCollection<string> Ids => stolen.Keys;

    /// <summary>F8 重开：副本菜属于这一局，全清。图鉴/成就跨局保留，不在这里。</summary>
    public void Reset()
    {
        stolen.Clear();
    }
}

/// <summary>
/// 夜间结算的纯函数集合（第 3、4 步）：掷骰、声誉变化、对手警觉都在这里算完，
/// 导演只负责把结果落到钱包/声誉/菜单 —— 面板不自己判成败，也不自己算数值。
///
/// 随机数由调用方注入（roll ∈ [0,1)），自检可喂固定值复现。
/// </summary>
public static class InnNightSettlement
{
    /// <summary>一次夜间行动的结算结果。纯数据，UI 与导演共用。</summary>
    public readonly struct Result
    {
        public readonly bool success;
        public readonly float chance;
        public readonly float roll;
        public readonly int selfRepDelta;   // 负数为掉声誉
        public readonly int rivalRepDelta;  // 负数为压对手声誉
        public readonly string stolenRecipeId;

        public Result(bool success, float chance, float roll,
                      int selfRepDelta, int rivalRepDelta, string stolenRecipeId)
        {
            this.success = success;
            this.chance = chance;
            this.roll = roll;
            this.selfRepDelta = selfRepDelta;
            this.rivalRepDelta = rivalRepDelta;
            this.stolenRecipeId = stolenRecipeId;
        }
    }

    /// <summary>
    /// 偷菜谱结算。失败只扣声誉（2–3，由 repRoll 决定）并让对手警觉；**没有银两字段**，罚钱这条路不存在。
    /// 成功得到副本菜 id（调用方再去 InnStolenRecipeBook.Add 落实体）。
    /// </summary>
    public static Result Steal(
        int rivalIndex, float playerReputation, float rivalReputation,
        int skillLevel, bool rivalAlerted, float roll, float repRoll)
    {
        float chance = InnNightActionRules.Chance(
            InnNightActionType.StealRecipe, skillLevel, playerReputation, rivalReputation, rivalAlerted);
        bool success = roll < chance;
        if (success)
        {
            return new Result(true, chance, roll, 0, 0, InnStolenRecipeBook.IdFor(rivalIndex));
        }

        int loss = InnNightActionRules.SelfReputationLoss(InnNightActionType.StealRecipe, repRoll);
        return new Result(false, chance, roll, -loss, 0, null);
    }

    /// <summary>
    /// 说书造谣结算。成功压对手声誉 5 点、自己不掉；失败是反噬，自己掉 3–5 点、对手不动。
    /// 「反噬概率随对手性格」留到第 20 周第 3 家对手（黑店型）接入，这里先用同一套掷骰。
    /// </summary>
    public static Result Rumor(
        float playerReputation, float rivalReputation, int storytellerSkill,
        float roll, float repRoll, float grudge = 1f)
    {
        float chance = InnNightActionRules.Chance(
            InnNightActionType.SpreadRumor, storytellerSkill, playerReputation, rivalReputation, false);
        bool success = roll < chance;
        if (success)
        {
            int loss = InnNightActionRules.RivalReputationLoss(InnNightActionType.SpreadRumor);
            return new Result(true, chance, roll, 0, -loss, null);
        }

        // 第 20 周：黑店「最记仇」落在反噬上（系数从对手性格读，不写死在面板）。
        int backfire = BackfireWithGrudge(repRoll, grudge);
        return new Result(false, chance, roll, -backfire, 0, null);
    }

    /// <summary>反噬声誉 = 基础反噬 × 对手记仇系数，四舍五入；系数 ≤0 按 1 处理。</summary>
    public static int BackfireWithGrudge(float repRoll, float grudge)
    {
        int baseLoss = InnNightActionRules.SelfReputationLoss(InnNightActionType.SpreadRumor, repRoll);
        float factor = grudge <= 0f ? 1f : grudge;
        return Math.Max(1, (int)Math.Round(baseLoss * factor, MidpointRounding.AwayFromZero));
    }

    /// <summary>守夜：不掷骰、不结算，留给第 5 步的防御流程兑现。</summary>
    public static Result Guard(float roll)
    {
        return new Result(true, 1f, roll, 0, 0, null);
    }

    /// <summary>
    /// 收买（v1.1 方向二）：花银两打点，必成、不反噬、不惹警觉，对手声誉按表压。
    /// 银两在导演层扣（本纯函数不碰钱包），这里只算声誉结果。
    /// </summary>
    public static Result Bribe(float roll)
    {
        int loss = InnNightActionRules.RivalReputationLoss(InnNightActionType.Bribe);
        return new Result(true, 1f, roll, 0, -loss, null);
    }
}
