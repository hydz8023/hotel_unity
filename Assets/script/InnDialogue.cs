using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 台词库（v0.3 第 8 周的语气整合）。
///
/// 为什么要单独一张表：v0.3 前半程每个人物只会说一句台词，玩两局就背下来了 ——
/// 「客人走时会骂一句」这条风闻反而变成了噪音，玩家扫一眼就知道是哪句，不再读了。
/// 拆成「客型 × 是否没床位」之后，同一处失败也有四五种说法，抱怨才重新变成信息。
///
/// 与 <see cref="RumorCatalog"/> 的分工：
/// - 风闻是**规则说明**（讲清了怎么摆、为什么亏），文案必须准确、不能有歧义；
/// - 台词是**情绪表达**（客人骂什么、乞丐怎么招呼），可以只讲感觉不讲数字。
///
/// 纯静态数据，不依赖场景：自检直接数每个客型有几句话。
/// </summary>
public static class InnDialogue
{
    /// <summary>与 GuestData.guestTypeId 对齐。新增客型时在这里补一组，不补也会落到通用池。</summary>
    public const string ScholarId = "scholar";
    public const string SwordsmanId = "swordsman";
    public const string TravelerId = "traveler";
    public const string OfficialId = "official";

    // 站定后先冒一句招呼，再切成需求判定：一上来就写「缺少屏风」太像调试输出
    private static readonly string[] ScholarGreetings =
    {
        "店家，可有静室？",
        "借住一宿，须得清静。",
        "此处能读书么？"
    };

    private static readonly string[] SwordsmanGreetings =
    {
        "可有空房？",
        "来间房，要放得下家伙的。",
        "镖走完了，找个地方歇脚。"
    };

    private static readonly string[] TravelerGreetings =
    {
        "还有铺位么？",
        "掌柜的，住一晚。",
        "走了三十里地，腿都直了。"
    };

    private static readonly string[] OfficialGreetings =
    {
        "奉旨出差，借宿一宿。",
        "官差过境，可有干净屋子？",
        "公文要写，寻个安静处。"
    };

    private static readonly string[] GenericGreetings =
    {
        "店家？",
        "可有空房？"
    };

    // 缺家具时说的话。第一句是原来写在 GuestData 里的那句，保留下来当"这个客型的招牌台词"
    private static readonly string[] ScholarComplaints =
    {
        "无屏风遮蔽，如何静得下心读书？",
        "这满堂人声，教人怎生落笔。",
        "我付的是清净钱，不是热闹钱。",
        "笔砚都摆不开，罢了。"
    };

    private static readonly string[] SwordsmanComplaints =
    {
        "连个兵器架都没有，也敢留我这样的江湖人？",
        "我这把刀放哪儿，搁你柜台上？",
        "没兵器架，夜里刀被人顺了，你赔？",
        "走江湖的，家伙什总得有个落脚处。"
    };

    private static readonly string[] TravelerComplaints =
    {
        "连张床都没有，难道睡街上去？",
        "走了三十里地，就想找张床躺躺。",
        "通铺也无妨，有个躺处就成。",
        "天色不早了，总不能露宿。"
    };

    private static readonly string[] OfficialComplaints =
    {
        "连间空房都腾不出，本官如何交差？",
        "这地方，也配叫客栈？",
        "住不得，我另寻驿站。",
        "公差在身，总不能露宿街头。"
    };

    private static readonly string[] GenericComplaints =
    {
        "这地方住不得。",
        "罢了，另寻别家。",
        "空有其表。"
    };

    // 床位满了说的话单独一组：这时候玩家缺的是床，不是家具，语气也不该一样
    private static readonly string[] ScholarBedFull =
    {
        "客房满了？那便去对街问问。"
    };

    private static readonly string[] SwordsmanBedFull =
    {
        "没房了？我去悦来挤一挤。"
    };

    private static readonly string[] TravelerBedFull =
    {
        "满客了？那我再往前赶赶。"
    };

    private static readonly string[] OfficialBedFull =
    {
        "满了？那便去驿站。"
    };

    private static readonly string[] GenericBedFull =
    {
        "没床位了？那算了。"
    };

    /// <summary>客人刚站定时说的话。未知客型给通用池，绝不返回空串。</summary>
    public static string Greeting(string guestTypeId)
    {
        return Pick(GreetingsOf(guestTypeId));
    }

    /// <summary>
    /// 离场抱怨。bedFull 为 true 时走「床位满」那一组（原因不同，说法也该不同）。
    /// fallback 是调用方兜底（原来是 GuestData.complaintLine），池子取不到时才用。
    /// </summary>
    public static string Complaint(string guestTypeId, bool bedFull, string fallback)
    {
        string[] pool = ComplaintsOf(guestTypeId, bedFull);
        if (pool != null && pool.Length > 0)
        {
            return Pick(pool);
        }

        return string.IsNullOrEmpty(fallback) ? "这地方住不得。" : fallback;
    }

    /// <summary>门口老乞丐的招呼。未读条数必须出现在文案里 —— 那是玩家"该去看一眼"的唯一提示。</summary>
    public static string BeggarLine(int unread)
    {
        if (unread > 0)
        {
            switch (Random.Range(0, 3))
            {
                case 1: return $"{unread} 条新的，听听？";
                case 2: return $"又有 {unread} 条闲话了";
                default: return $"新到 {unread} 条闲话";
            }
        }

        switch (Random.Range(0, 3))
        {
            case 1: return "肚子空着，说不动";
            case 2: return "明儿再来吧";
            default: return "该说的都说尽了";
        }
    }

    /// <summary>某客型某场景下共有几句话（自检用，避免测试里写死 4 这个数）。</summary>
    public static int ComplaintCount(string guestTypeId, bool bedFull)
    {
        string[] pool = ComplaintsOf(guestTypeId, bedFull);
        return pool != null ? pool.Length : 0;
    }

    /// <summary>按下标取，越界返回空串（自检遍历时不会炸）。</summary>
    public static string ComplaintAt(string guestTypeId, bool bedFull, int index)
    {
        string[] pool = ComplaintsOf(guestTypeId, bedFull);
        if (pool == null || index < 0 || index >= pool.Length)
        {
            return string.Empty;
        }

        return pool[index];
    }

    public static int GreetingCount(string guestTypeId)
    {
        string[] pool = GreetingsOf(guestTypeId);
        return pool != null ? pool.Length : 0;
    }

    public static string GreetingAt(string guestTypeId, int index)
    {
        string[] pool = GreetingsOf(guestTypeId);
        if (pool == null || index < 0 || index >= pool.Length)
        {
            return string.Empty;
        }

        return pool[index];
    }

    private static string[] GreetingsOf(string guestTypeId)
    {
        switch (guestTypeId)
        {
            case ScholarId: return ScholarGreetings;
            case SwordsmanId: return SwordsmanGreetings;
            case TravelerId: return TravelerGreetings;
            case OfficialId: return OfficialGreetings;
            default: return GenericGreetings;
        }
    }

    private static string[] ComplaintsOf(string guestTypeId, bool bedFull)
    {
        if (bedFull)
        {
            switch (guestTypeId)
            {
                case ScholarId: return ScholarBedFull;
                case SwordsmanId: return SwordsmanBedFull;
                case TravelerId: return TravelerBedFull;
                case OfficialId: return OfficialBedFull;
                default: return GenericBedFull;
            }
        }

        switch (guestTypeId)
        {
            case ScholarId: return ScholarComplaints;
            case SwordsmanId: return SwordsmanComplaints;
            case TravelerId: return TravelerComplaints;
            case OfficialId: return OfficialComplaints;
            default: return GenericComplaints;
        }
    }

    private static string Pick(IReadOnlyList<string> pool)
    {
        if (pool == null || pool.Count == 0)
        {
            return string.Empty;
        }

        return pool[Random.Range(0, pool.Count)];
    }
}
