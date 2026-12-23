using System;
using System.Collections.Generic;

/// <summary>
/// 今日菜单（第 11 周）。
/// <para>
/// 玩家从 12 道菜里挑 3–5 道在售。菜单决定两件事：
/// ① 客人会点什么（客群匹配的菜权重 ×<see cref="CrowdWeight"/>）；
/// ② 今天要囤什么料 —— 卖花雕鸡就得有肉和酒。
/// </para>
/// 下限 3 道是**硬约束**：否则玩家把菜单清空就能让所有客人不吃饭，绕开餐饮系统。
/// 纯 C#，随机数由调用方注入，自检可复现。
/// </summary>
public class InnMenu
{
    /// <summary>在售下限。低于它就不能再停售 —— 空菜单等于把餐饮玩法关掉。</summary>
    public const int MinServed = 3;

    /// <summary>在售上限。6 道菜里永远卖不全，选择才有代价。</summary>
    public const int MaxServed = 5;

    /// <summary>客群匹配的菜被点中的权重倍数。</summary>
    public const int CrowdWeight = 3;

    private readonly List<string> served = new List<string>();

    /// <summary>
    /// 解锁判定（第 14 周）：由 <see cref="InnDirector"/> 注入「查势力好感」的委托。
    /// 为 null 时全部视为已解锁 —— 自检要能不搭好感单独测菜单边界。
    /// 放在委托里而不是直接引用 InnFavor，是为了这一层仍保持纯 C#、能被离线断言。
    /// </summary>
    private Func<Recipe, bool> unlockCheck;

    /// <summary>
    /// 后厨设备判定（Phase 5）：这道菜按后院现有设备做不做得出来。
    /// 同样由 <see cref="InnDirector"/> 注入，为 null 时全部视为能做 —— 自检要能不搭设备单独测菜单边界。
    /// </summary>
    private Func<Recipe, bool> stationCheck;

    public InnMenu()
    {
        ResetToDefault();
    }

    /// <summary>接上解锁判定。断言里可以传固定函数，跑起来由导演传「好感够不够」。</summary>
    public void SetUnlockCheck(Func<Recipe, bool> check)
    {
        unlockCheck = check;
    }

    /// <summary>接上后厨设备判定（Phase 5）。跑起来由导演传「后院设备够不够做这道菜」。</summary>
    public void SetStationCheck(Func<Recipe, bool> check)
    {
        stationCheck = check;
    }

    /// <summary>这道菜现在能不能上架（独家菜要好感到敬重）。</summary>
    public bool IsUnlocked(Recipe recipe)
    {
        return recipe != null && (unlockCheck == null || unlockCheck(recipe));
    }

    /// <summary>这道菜的后厨设备够不够（Phase 5）。面板据此整行压暗写「需 XX」。</summary>
    public bool IsStationReady(Recipe recipe)
    {
        return recipe != null && (stationCheck == null || stationCheck(recipe));
    }

    public IReadOnlyList<string> ServedIds => served;

    public int ServedCount => served.Count;

    public bool IsServed(string id)
    {
        return !string.IsNullOrEmpty(id) && served.Contains(id);
    }

    /// <summary>回到开局菜单（3 道便宜菜）。重开一局与自检用。</summary>
    public void ResetToDefault()
    {
        served.Clear();
        string[] defaults = RecipeCatalog.DefaultServedIds;
        for (int i = 0; i < defaults.Length && served.Count < MaxServed; i++)
        {
            if (RecipeCatalog.ById(defaults[i]) != null && !served.Contains(defaults[i]))
            {
                served.Add(defaults[i]);
            }
        }

        EnsureValid();
    }

    /// <summary>
    /// 切换一道菜的在售状态。返回是否真的改了；改不了时给出原因（UI 直接显示）。
    /// </summary>
    public bool Toggle(string id, out string message)
    {
        message = null;
        if (RecipeCatalog.ById(id) == null)
        {
            message = "没有这道菜";
            return false;
        }

        if (served.Contains(id))
        {
            if (served.Count <= MinServed)
            {
                message = $"至少要卖 {MinServed} 道菜";
                return false;
            }

            served.Remove(id);
            message = $"已停售 {RecipeCatalog.ById(id).name}";
            return true;
        }

        if (served.Count >= MaxServed)
        {
            message = $"最多只能卖 {MaxServed} 道，先停一道";
            return false;
        }

        Recipe recipe = RecipeCatalog.ById(id);
        if (!IsUnlocked(recipe))
        {
            message = $"{recipe.name}还没解锁（{recipe.UnlockHint()}）";
            return false;
        }

        if (!IsStationReady(recipe))
        {
            message = $"{recipe.name}做不了（{recipe.StationHint()}，去后院落一口设备）";
            return false;
        }

        served.Add(id);
        message = $"已上架 {recipe.name}";
        return true;
    }

    /// <summary>
    /// 修数据：丢掉目录里不存在的 id、去重、补到下限、截到上限。
    /// 存档/改表之后调一次，避免菜单里留着幽灵菜。
    /// </summary>
    public void EnsureValid()
    {
        for (int i = served.Count - 1; i >= 0; i--)
        {
            Recipe recipe = RecipeCatalog.ById(served[i]);
            // 好感掉回中立时，已经在菜单里的独家菜也要摘掉 —— 留着它只会「上架却没人点」
            // Phase 5：后院设备不够做的菜同样摘掉（拆灶/拆蒸笼后自动下架）
            if (recipe == null || served.IndexOf(served[i]) != i || !IsUnlocked(recipe) || !IsStationReady(recipe))
            {
                served.RemoveAt(i);
            }
        }

        if (served.Count > MaxServed)
        {
            served.RemoveRange(MaxServed, served.Count - MaxServed);
        }

        // 补足到下限：按目录顺序挑还没在售的（目录里家常菜在前，补出来的一定是家常菜）
        for (int i = 0; i < RecipeCatalog.Count && served.Count < MinServed; i++)
        {
            Recipe recipe = RecipeCatalog.At(i);
            if (recipe != null && !served.Contains(recipe.id) && IsUnlocked(recipe) && IsStationReady(recipe))
            {
                served.Add(recipe.id);
            }
        }
    }

    /// <summary>
    /// 给这位客人挑一道菜：只在「在售 **且** 料够」的菜里挑，
    /// 客群匹配的菜权重 ×<see cref="CrowdWeight"/>。
    /// 返回 null 表示今天做不出任何一道 —— 客人吃不上饭，由调用方按缺料处理。
    /// 参数收 <see cref="GuestFaction"/> 而不是 GuestData：这一层不需要 Unity 类型，自检能离线跑。
    /// </summary>
    public Recipe PickFor(GuestFaction faction, Func<Recipe, bool> canCook, Random rng)
    {
        if (canCook == null || served.Count == 0)
        {
            return null;
        }

        int totalWeight = 0;
        for (int i = 0; i < served.Count; i++)
        {
            Recipe recipe = RecipeCatalog.ById(served[i]);
            if (recipe == null || !IsUnlocked(recipe) || !IsStationReady(recipe) || !canCook(recipe))
            {
                continue;
            }

            totalWeight += WeightOf(recipe, faction);
        }

        if (totalWeight <= 0)
        {
            return null;
        }

        int roll = (rng ?? SharedRandom).Next(0, totalWeight);
        for (int i = 0; i < served.Count; i++)
        {
            Recipe recipe = RecipeCatalog.ById(served[i]);
            if (recipe == null || !IsUnlocked(recipe) || !IsStationReady(recipe) || !canCook(recipe))
            {
                continue;
            }

            roll -= WeightOf(recipe, faction);
            if (roll < 0)
            {
                return recipe;
            }
        }

        return null;
    }

    private static int WeightOf(Recipe recipe, GuestFaction faction)
    {
        // 副本菜（偷来的）来源可疑，客人点得少两成：权重按 catalog 系数折算。
        // 用 id 前缀识别而不是加字段，是为了不改 Recipe 的构造签名（10 道静态菜全部不动）。
        float factor = 1f;
        if (recipe.id != null)
        {
            if (recipe.id.StartsWith(InnStolenRecipeBook.IdPrefix, StringComparison.Ordinal))
            {
                factor = InnNightActionCatalog.StolenRecipeWeightFactor;
            }
            else if (recipe.id == InnSignatureRecipes.SignatureId)
            {
                factor = InnSignatureRecipes.SignatureWeightFactor;   // 自家招牌，客人更愿意点
            }
            else if (InnSignatureRecipes.IsSeasonalId(recipe.id))
            {
                factor = InnSignatureRecipes.SeasonalWeightFactor;    // 应季菜
            }
        }

        int weight = 1;
        if (recipe.crowd != GuestFaction.None && recipe.crowd == faction)
        {
            weight = CrowdWeight;
        }

        // 加权后至少 1：整道菜被压成 0 权重等于「上了架却永远没人点」，和没上架一样，玩家看不懂。
        return Math.Max(1, (int)Math.Round(weight * factor, MidpointRounding.AwayFromZero));
    }

    private static readonly Random SharedRandom = new Random();

    // HUD 每 0.05s 拉一次菜单文案：记录上次生成文案时的在售清单，没变就复用字符串。
    private readonly List<string> describedServed = new List<string>();
    private string describedServedCache;
    private string describedTodayCache;

    private bool ServedUnchanged()
    {
        if (describedServedCache == null || describedServed.Count != served.Count)
        {
            return false;
        }

        for (int i = 0; i < served.Count; i++)
        {
            if (!string.Equals(describedServed[i], served[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private void RefreshDescription()
    {
        if (ServedUnchanged())
        {
            return;
        }

        describedServed.Clear();
        for (int i = 0; i < served.Count; i++)
        {
            describedServed.Add(served[i]);
        }

        string servedText;
        if (served.Count == 0)
        {
            servedText = "（无）";
        }
        else
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < served.Count; i++)
            {
                Recipe recipe = RecipeCatalog.ById(served[i]);
                if (i > 0)
                {
                    sb.Append('、');
                }

                sb.Append(recipe != null ? recipe.name : served[i]);
            }

            servedText = sb.ToString();
        }

        describedServedCache = servedText;
        describedTodayCache = $"今日 {served.Count} 道：{servedText}";
    }

    /// <summary>「白粥、清炒时蔬、阳春面」。</summary>
    public string DescribeServed()
    {
        RefreshDescription();
        return describedServedCache;
    }

    /// <summary>「今日 3 道：白粥、清炒时蔬、阳春面」——HUD 一行用，只拼接一次。</summary>
    public string DescribeToday()
    {
        RefreshDescription();
        return describedTodayCache;
    }
}
