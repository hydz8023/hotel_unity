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

    /// <summary>这道菜正常速度下要几秒。<see cref="DoneRatio"/> 的基数。</summary>
    public readonly float cookSeconds;

    public float remaining;

    /// <summary>
    /// 已经做掉的秒数（按速度倍率累计，2 倍速 1 秒记 2）。第 15 周末加：
    /// 打烊清算时靠它区分「差一点就好了」和「刚下锅」—— 前者客人肯等，后者这顿白做。
    /// </summary>
    public float cooked;

    public bool ready;

    /// <summary>v1.1 方向七：这道菜合这位客人的口味（Recipe.crowd == 客人势力）。上桌才兑现。</summary>
    public readonly bool tasteMatch;

    /// <summary>v1.1 方向七：合口味时上桌多给的赏钱（已按规则折算，不合口味为 0）。</summary>
    public readonly int tasteTip;

    public KitchenOrder(string recipeId, string recipeName, string guestName, int income, float cookSeconds,
                        bool tasteMatch = false, int tasteTip = 0)
    {
        this.recipeId = recipeId;
        this.recipeName = recipeName;
        this.guestName = guestName;
        this.income = income;
        this.cookSeconds = cookSeconds;
        remaining = cookSeconds;
        cooked = 0f;
        ready = false;
        this.tasteMatch = tasteMatch;
        this.tasteTip = tasteTip < 0 ? 0 : tasteTip;
    }

    /// <summary>这一单上桌时实际能收多少：菜钱 + 合口味赏钱。</summary>
    public int Payout => income + tasteTip;

    /// <summary>做完了几成（0–1）。配方没写时长时按「已做好」算，免得变成除零。</summary>
    public float DoneRatio
    {
        get
        {
            if (cookSeconds <= 0f)
            {
                return 1f;
            }

            float ratio = cooked / cookSeconds;
            return ratio <= 0f ? 0f : (ratio >= 1f ? 1f : ratio);
        }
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

    /// <summary>
    /// 同时能排几单（第 15 周）。排满了 <see cref="Enqueue"/> 直接拒单 ——
    /// 这是「出菜慢」唯一的真实代价。不设上限的话，做不完的单只会堆到打烊，
    /// 于是厨子快慢、刀法几级都只影响面板上那个数字，一分钱不差。
    /// 默认 int.MaxValue 是为了让不设上限的调用方（自检里的纯队列测试）行为不变。
    /// </summary>
    public int Capacity { get; set; } = int.MaxValue;

    /// <summary>厨房排满了，新单接不了。</summary>
    public bool IsFull => queue.Count >= Capacity;

    public int PendingCount => queue.Count;

    public bool IsEmpty => queue.Count == 0;

    /// <summary>队首那一单（可能还没做完）；空队列返回 null。</summary>
    public KitchenOrder Front => queue.Count > 0 ? queue[0] : null;

    public IReadOnlyList<KitchenOrder> Orders => queue;

    /// <summary>下单。配方为空或**厨房排满**时返回 null（调用方据此判断这顿没接）。</summary>
    public KitchenOrder Enqueue(Recipe recipe, string guestName, int income,
                                bool tasteMatch = false, int tasteTip = 0)
    {
        if (recipe == null || IsFull)
        {
            return null;
        }

        KitchenOrder order = new KitchenOrder(
            recipe.id, recipe.name, guestName, income, recipe.cookSeconds, tasteMatch, tasteTip);
        queue.Add(order);
        return order;
    }

    /// <summary>队首菜 id（第 20 周熟练度：出菜速度按这道菜的火候加成）。</summary>
    public string FrontRecipeId => queue.Count > 0 ? queue[0].recipeId : null;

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
        front.cooked += deltaSeconds * (Speed > 0f ? Speed : 1f);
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
        order.cooked = order.cookSeconds;
        queue.RemoveAt(0);
        return order;
    }

    /// <summary>
    /// 打烊清算：把队列里**还没做完**的单原样交出来（返回订单列表，由调用方按 <see cref="KitchenOrder.DoneRatio"/> 决定收不收钱）。
    /// <para>
    /// 第 15 周末改：这里以前叫 `DrainAll`，会把剩余单统统标成「已出锅」、全额入账 ——
    /// 等于「打烊压着的菜白送钱」，厨子快慢、刀法几级在账面上只差个数字。
    /// 现在交出来的单保持原状（`ready` 不变、`remaining` 不变），没做够的不再算钱。
    /// </para>
    /// </summary>
    public List<KitchenOrder> TakeRemaining()
    {
        List<KitchenOrder> rest = new List<KitchenOrder>(queue);
        queue.Clear();
        return rest;
    }

    public void Clear()
    {
        queue.Clear();
    }

    // HUD 每 0.05s 拉一次厨房文案：按「单数 / 队首菜 / 整数秒 / 是否排满」做缓存。
    // 秒数取整与显示共用同一个值，避免缓存键和实际显示用了两套舍入规则。
    private int describedCount = -1;
    private string describedFrontName;
    private int describedSeconds = -1;
    private bool describedFull;
    private string describedCache;

    /// <summary>「厨房 2 单（红烧肉 8s）」，HUD 一行用。排满时补一个「·满」—— 玩家才知道下一位客人吃不上。</summary>
    public string Describe()
    {
        int count = queue.Count;
        if (count == 0)
        {
            return "厨房空闲";
        }

        KitchenOrder front = queue[0];
        int seconds = (int)System.Math.Round(front.remaining, System.MidpointRounding.AwayFromZero);
        bool full = IsFull;
        if (describedCache != null
            && describedCount == count
            && describedSeconds == seconds
            && describedFull == full
            && string.Equals(describedFrontName, front.recipeName, System.StringComparison.Ordinal))
        {
            return describedCache;
        }

        describedCount = count;
        describedFrontName = front.recipeName;
        describedSeconds = seconds;
        describedFull = full;
        string fullSuffix = full ? "·满" : string.Empty;
        describedCache = count == 1
            ? $"厨房 {front.recipeName} {seconds}s{fullSuffix}"
            : $"厨房 {count} 单（{front.recipeName} {seconds}s）{fullSuffix}";
        return describedCache;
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

/// <summary>
/// 打烊清算的判定（第 15 周末）。
/// <para>
/// 判定只做一处：`InnDirector.FlushKitchenBeforeReport` 用它分流「赶上 / 没赶上」，
/// 自检直接测它 —— 不然这条规则会散在导演和自检两边，改一边就静默不一致。
/// </para>
/// </summary>
public static class InnKitchenClose
{
    /// <summary>配置缺省时的门槛：做到六成算赶上。</summary>
    public const float DefaultDoneRatio = 0.6f;

    /// <summary>
    /// 打烊时这一单做够了没有。<paramref name="doneRatio"/> 是配置里的门槛（0.6 = 六成）。
    /// 门槛 ≤0 一律算赶上（配置误填时不至于把菜全扔了），空单永远算没赶上。
    /// </summary>
    public static bool Caught(KitchenOrder order, float doneRatio)
    {
        if (order == null)
        {
            return false;
        }

        float need = doneRatio <= 0f ? 0f : (doneRatio >= 1f ? 1f : doneRatio);
        return order.DoneRatio >= need;
    }
}
