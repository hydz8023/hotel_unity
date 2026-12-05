using System.Collections.Generic;
using System.Text;

/// <summary>一张待做的菜（第 11 周）。金额在**下单时**就定了，出菜时才入账。</summary>
public class KitchenOrder
{
    public readonly string recipeId;
    public readonly string recipeName;
    public readonly string guestName;

    /// <summary>这一单能收多少钱（菜价 + 餐位翻台 + 备料，已含封顶）。</summary>
    public readonly int income;

    public float remaining;
    public bool ready;

    public KitchenOrder(string recipeId, string recipeName, string guestName, int income, float cookSeconds)
    {
        this.recipeId = recipeId;
        this.recipeName = recipeName;
        this.guestName = guestName;
        this.income = income;
        remaining = cookSeconds;
        ready = false;
    }
}

/// <summary>
/// 厨房订单队列（第 11 周）。
/// <para>
/// **串行**：一次只做一道菜。不做并行灶台 —— 并行会让「出菜慢」这个瓶颈消失，
/// 而瓶颈正是这一周要玩家感觉到的东西（客人多了、菜贵了，厨房就跟不上）。
/// 灶台数量与有没有厨子只改 <see cref="Speed"/>。
/// </para>
/// 纯 C#：时间由外部喂进来（<see cref="Tick"/>），自检可以一帧一帧推。
/// </summary>
public class InnKitchen
{
    private readonly List<KitchenOrder> queue = new List<KitchenOrder>();

    /// <summary>出菜速度倍率：1 = 一个厨子一口灶的正常速度。</summary>
    public float Speed { get; set; } = 1f;

    public int PendingCount => queue.Count;

    public bool IsEmpty => queue.Count == 0;

    /// <summary>队首那一单（可能还没做完）；空队列返回 null。</summary>
    public KitchenOrder Front => queue.Count > 0 ? queue[0] : null;

    public IReadOnlyList<KitchenOrder> Orders => queue;

    public KitchenOrder Enqueue(Recipe recipe, string guestName, int income)
    {
        if (recipe == null)
        {
            return null;
        }

        KitchenOrder order = new KitchenOrder(recipe.id, recipe.name, guestName, income, recipe.cookSeconds);
        queue.Add(order);
        return order;
    }

    /// <summary>推进队首。只做一道 —— 队列的意义就是「做不过来要排队」。</summary>
    public void Tick(float deltaSeconds)
    {
        if (queue.Count == 0 || deltaSeconds <= 0f)
        {
            return;
        }

        KitchenOrder front = queue[0];
        if (front.ready)
        {
            return;
        }

        front.remaining -= deltaSeconds * (Speed > 0f ? Speed : 1f);
        if (front.remaining <= 0f)
        {
            front.remaining = 0f;
            front.ready = true;
        }
    }

    /// <summary>取出已经做好的队首；还没好就返回 null。</summary>
    public KitchenOrder TakeReady()
    {
        if (queue.Count == 0 || !queue[0].ready)
        {
            return null;
        }

        KitchenOrder order = queue[0];
        queue.RemoveAt(0);
        return order;
    }

    /// <summary>
    /// 玩家亲自下厨：队首立刻做好。没有厨子时靠这个出菜，
    /// 代价是玩家得盯着 —— 客流一多就忙不过来，这就是雇厨子的理由。
    /// </summary>
    public KitchenOrder CompleteFront()
    {
        if (queue.Count == 0)
        {
            return null;
        }

        KitchenOrder order = queue[0];
        order.ready = true;
        order.remaining = 0f;
        queue.RemoveAt(0);
        return order;
    }

    /// <summary>
    /// 打烊清算：剩下的单全部交出（返回订单列表，由调用方入账）。
    /// 不做这一步，日结会漏掉已经入住客人的餐饮收入 —— 玩家看到的是「明明住满了却没收到饭钱」。
    /// </summary>
    public List<KitchenOrder> DrainAll()
    {
        List<KitchenOrder> rest = new List<KitchenOrder>(queue);
        queue.Clear();
        for (int i = 0; i < rest.Count; i++)
        {
            rest[i].ready = true;
            rest[i].remaining = 0f;
        }

        return rest;
    }

    public void Clear()
    {
        queue.Clear();
    }

    /// <summary>「厨房 2 单（红烧肉 8s）」，HUD 一行用。</summary>
    public string Describe()
    {
        if (queue.Count == 0)
        {
            return "厨房空闲";
        }

        KitchenOrder front = queue[0];
        return queue.Count == 1
            ? $"厨房 {front.recipeName} {front.remaining:F0}s"
            : $"厨房 {queue.Count} 单（{front.recipeName} {front.remaining:F0}s）";
    }

    /// <summary>完整队列，菜单面板/日结用。</summary>
    public string DescribeQueue()
    {
        if (queue.Count == 0)
        {
            return "没有待做的菜";
        }

        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < queue.Count; i++)
        {
            KitchenOrder order = queue[i];
            sb.Append(i == 0 ? string.Empty : "\n");
            sb.Append(i + 1).Append(". ").Append(order.recipeName);
            sb.Append("（").Append(order.guestName).Append("，+").Append(order.income).Append(" 两，");
            sb.Append(order.ready ? "已出锅" : $"还需 {order.remaining:F0}s").Append("）");
        }

        return sb.ToString();
    }
}
