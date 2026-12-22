using System;

/// <summary>
/// 食材库存（第 11 周）。
/// <para>
/// 三件事：每日开门自动到货、玩家手动采买、做菜扣料。上限跟橱柜走
/// （每件 Storage 家具 +<see cref="CapPerCabinet"/>），所以「囤货」也需要先买柜子。
/// </para>
/// 纯 C#（不继承 MonoBehaviour、不碰 UnityEngine），自检能直接构造。
/// </summary>
public class InnInventory
{
    /// <summary>无橱柜时的库存上限（每种食材各自独立算）。</summary>
    public const int BaseCapacity = 24;

    /// <summary>每件橱柜/货架（Storage 标签）加的上限。</summary>
    public const int CapPerCabinet = 8;

    private readonly int[] stock = new int[IngredientInfo.Count];

    /// <summary>每种食材的上限（橱柜数量变化时由 InnDirector 同步）。</summary>
    public int Capacity { get; private set; } = BaseCapacity;

    /// <summary>
    /// 第 16 周：食材单价倍率（涨价日 1.5，平日 1.0）。默认 1 让老自检与仿真不变，
    /// 每天开门前由 InnDirector 按 InnForecast 同步一次 —— 库存自己不看天数。
    /// </summary>
    public float PriceMultiplier { get; set; } = 1f;

    private int Priced(int basePrice)
    {
        return Math.Max(1, (int)(basePrice * PriceMultiplier + 0.5f));
    }

    public int Get(IngredientType type)
    {
        return IngredientInfo.IsDefined(type) ? stock[(int)type] : 0;
    }

    public int TotalStock
    {
        get
        {
            int total = 0;
            for (int i = 0; i < stock.Length; i++)
            {
                total += stock[i];
            }

            return total;
        }
    }

    /// <summary>按橱柜件数设上限；调低时把超出的部分截掉（拆柜子不该凭空多出库存）。</summary>
    public void SetCapacityByCabinets(int cabinets)
    {
        Capacity = BaseCapacity + Math.Max(0, cabinets) * CapPerCabinet;
        for (int i = 0; i < stock.Length; i++)
        {
            if (stock[i] > Capacity)
            {
                stock[i] = Capacity;
            }
        }
    }

    public void Add(IngredientType type, int amount)
    {
        if (!IngredientInfo.IsDefined(type) || amount <= 0)
        {
            return;
        }

        stock[(int)type] = Math.Min(Capacity, stock[(int)type] + amount);
    }

    public void Reset()
    {
        for (int i = 0; i < stock.Length; i++)
        {
            stock[i] = 0;
        }
    }

    /// <summary>
    /// 每日开门自动到货（简化的「进货日」）。返回这一批货花掉的钱 ——
    /// 自动到货也扣钱，否则食材等于免费，「卖贵菜」就没有取舍了。
    /// 已满的食材不再进货、也就不花钱。
    /// </summary>
    public int RestockDaily()
    {
        int cost = 0;
        for (int i = 0; i < IngredientInfo.Count; i++)
        {
            IngredientType type = (IngredientType)i;
            int room = Capacity - stock[i];
            if (room <= 0)
            {
                continue;
            }

            int amount = Math.Min(IngredientInfo.DailyRestock(type), room);
            if (amount <= 0)
            {
                continue;
            }

            stock[i] += amount;
            cost += Priced(IngredientInfo.UnitPrice(type)) * amount;
        }

        return cost;
    }

    /// <summary>
    /// 只算这批自动到货要花多少钱，不动库存。
    /// 开门时先问价再决定进不进货 —— 钱不够却先把货堆进来，等于凭空赊账。
    /// </summary>
    public int RestockCost()
    {
        int cost = 0;
        for (int i = 0; i < IngredientInfo.Count; i++)
        {
            IngredientType type = (IngredientType)i;
            int room = Capacity - stock[i];
            if (room <= 0)
            {
                continue;
            }

            int amount = Math.Min(IngredientInfo.DailyRestock(type), room);
            if (amount > 0)
            {
                cost += Priced(IngredientInfo.UnitPrice(type)) * amount;
            }
        }

        return cost;
    }

    /// <summary>手动采买：买多少算多少（受上限截断），返回实际花费与到手数量。</summary>
    public int Buy(IngredientType type, int amount, out int added)
    {
        added = 0;
        if (!IngredientInfo.IsDefined(type) || amount <= 0)
        {
            return 0;
        }

        int room = Capacity - stock[(int)type];
        added = Math.Min(amount, Math.Max(0, room));
        stock[(int)type] += added;
        return Priced(IngredientInfo.UnitPrice(type)) * added;
    }

    /// <summary>料够不够做这道菜（只看库存，不扣）。</summary>
    public bool CanCook(Recipe recipe)
    {
        if (recipe == null)
        {
            return false;
        }

        for (int i = 0; i < recipe.IngredientKinds; i++)
        {
            if (stock[(int)recipe.IngredientAt(i)] < recipe.CountAt(i))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>扣料。**先整体校验再扣**，避免扣到一半发现缺一样，把料吃掉了却出不了菜。</summary>
    public bool TryConsume(Recipe recipe)
    {
        if (!CanCook(recipe))
        {
            return false;
        }

        for (int i = 0; i < recipe.IngredientKinds; i++)
        {
            stock[(int)recipe.IngredientAt(i)] -= recipe.CountAt(i);
        }

        return true;
    }

    /// <summary>缺哪一样（给玩家看的原因）；料齐时返回 null。</summary>
    public string MissingIngredient(Recipe recipe)
    {
        if (recipe == null)
        {
            return "没有这道菜";
        }

        for (int i = 0; i < recipe.IngredientKinds; i++)
        {
            IngredientType type = recipe.IngredientAt(i);
            int need = recipe.CountAt(i);
            int have = stock[(int)type];
            if (have < need)
            {
                return $"{IngredientInfo.DisplayName(type)}不够（{have}/{need}）";
            }
        }

        return null;
    }

    // HUD 每 0.05s 拉一次库存文案：快照没变就复用上次字符串，避免每次 Describe 都拼 4 段。
    // 不存哈希而是存值快照 —— 食材上限随橱柜可到上百，哈希基数会撞。
    private readonly int[] describedStock = new int[IngredientInfo.Count];
    private int describedCapacity = -1;
    private string describedCache;

    public string Describe()
    {
        if (describedCache != null && describedCapacity == Capacity)
        {
            bool same = true;
            for (int i = 0; i < stock.Length; i++)
            {
                if (describedStock[i] != stock[i])
                {
                    same = false;
                    break;
                }
            }

            if (same)
            {
                return describedCache;
            }
        }

        describedCapacity = Capacity;
        for (int i = 0; i < stock.Length; i++)
        {
            describedStock[i] = stock[i];
        }

        describedCache = $"{IngredientInfo.DescribeStock(Get)}　/ 每种上限 {Capacity}";
        return describedCache;
    }
}
