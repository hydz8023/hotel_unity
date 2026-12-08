using System;

/// <summary>
/// 一次好感变更：某个势力 ±N。事件选项用它描述后果。
/// </summary>
public readonly struct FavorDelta
{
    public readonly GuestFaction faction;
    public readonly int amount;

    public FavorDelta(GuestFaction faction, int amount)
    {
        this.faction = faction;
        this.amount = amount;
    }
}

/// <summary>
/// 事件的一个选项。**后果文案由数据自动拼**（<see cref="EffectText"/>），
/// 不要手写 —— 手写的「朝廷 +10」迟早和冷冰冰的数值对不上，而玩家只信屏幕上那行。
///
/// <see cref="hint"/> 只写味道（「官差翻一遍，店里的江湖人藏不住」），不写数字。
/// </summary>
public class FactionEventOption
{
    public readonly string label;
    public readonly string hint;

    /// <summary>要花的银两（0 = 免费）。</summary>
    public readonly int silverCost;

    /// <summary>声誉变化（可负）。</summary>
    public readonly int reputation;

    /// <summary>选项直接给的银两（第 17 周事件框架）。和 <see cref="silverCost"/> 可以同时存在（净额 = gain − cost）。</summary>
    public readonly int silverGain;

    /// <summary>选项对「正邪秤」的影响（第 17 周）。势力事件恒 0，经营事件才会写。</summary>
    public readonly int alignment;

    private readonly FavorDelta[] deltas;

    public FactionEventOption(string label, string hint, int silverCost, int reputation,
                              params FavorDelta[] deltas)
        : this(label, hint, silverCost, reputation, 0, 0, deltas)
    {
    }

    private FactionEventOption(string label, string hint, int silverCost, int reputation,
                               int silverGain, int alignment, FavorDelta[] deltas)
    {
        this.label = label;
        this.hint = hint;
        this.silverCost = silverCost > 0 ? silverCost : 0;
        this.reputation = reputation;
        this.silverGain = silverGain;
        this.alignment = alignment;
        this.deltas = deltas ?? Array.Empty<FavorDelta>();
    }

    /// <summary>
    /// 给选项挂「银两 + 正邪」两种后果，不新增构造重载 ——
    /// <c>params FavorDelta[]</c> 必须留在最后，插参数会让第 14 周那 8 条事件全改一遍。
    /// 返回新对象（字段全是 readonly），原对象不动，数据表可安全复用。
    /// </summary>
    public FactionEventOption WithOutcome(int gainSilver, int alignmentDelta)
    {
        return new FactionEventOption(label, hint, silverCost, reputation,
            gainSilver, alignmentDelta, deltas);
    }

    public int DeltaCount => deltas.Length;

    public FavorDelta DeltaAt(int index) => deltas[index];

    public bool CostsSilver => silverCost > 0;

    /// <summary>同一势力在一条选项里被写多次时合并计数（正常数据不会，防止手滑）。</summary>
    public int DeltaFor(GuestFaction faction)
    {
        int sum = 0;
        for (int i = 0; i < deltas.Length; i++)
        {
            if (deltas[i].faction == faction)
            {
                sum += deltas[i].amount;
            }
        }

        return sum;
    }

    /// <summary>「朝廷 +10　邪派 -10」。数字取 ASCII 正负号，美术字体里不一定有 U+2212。</summary>
    public string EffectText()
    {
        string text = string.Empty;

        for (int i = 0; i < deltas.Length; i++)
        {
            if (deltas[i].amount == 0)
            {
                continue;
            }

            text = Append(text, $"{GuestFactionInfo.DisplayName(deltas[i].faction)} {Signed(deltas[i].amount)}");
        }

        if (reputation != 0)
        {
            text = Append(text, $"声誉 {Signed(reputation)}");
        }

        if (alignment != 0)
        {
            text = Append(text, $"正邪 {InnAlignment.Signed(alignment)}");
        }

        // 花出去的和拿进来的分开写：只写净额会让「花 30 两、赚 50 两」看起来像白捡 20 两，
        // 玩家在账本里核对时会以为 UI 在骗人。
        if (silverGain > 0)
        {
            text = Append(text, $"银两 +{silverGain}");
        }

        if (silverCost > 0)
        {
            text = Append(text, $"银两 {-silverCost}");
        }

        return text.Length > 0 ? text : "无影响";
    }

    private static string Append(string current, string part)
    {
        return current.Length > 0 ? $"{current}　{part}" : part;
    }

    private static string Signed(int value)
    {
        return value > 0 ? "+" + value : value.ToString();
    }
}

/// <summary>
/// 一个势力事件：谁上门、说什么、能怎么回。
/// id 会写进布局存档（已触发记录），**发布后不要改** —— 改了老存档会把同一件事再演一遍。
/// </summary>
public class FactionEvent
{
    public readonly string id;
    public readonly string title;

    /// <summary>上门的人（「官差」「文人」…），面板顶部的说话人。</summary>
    public readonly string speaker;

    public readonly string body;

    private readonly FactionEventOption[] options;

    public FactionEvent(string id, string title, string speaker, string body,
                        params FactionEventOption[] options)
    {
        this.id = id;
        this.title = title;
        this.speaker = speaker;
        this.body = body;
        this.options = options ?? Array.Empty<FactionEventOption>();
    }

    public int OptionCount => options.Length;

    public FactionEventOption OptionAt(int index)
    {
        return index >= 0 && index < options.Length ? options[index] : null;
    }

    /// <summary>
    /// 至少有一个不花钱的选项 —— 面板据此保证「钱不够也有路可走」。
    /// 自检会断言这一条：只留付费选项会让没钱的玩家卡在弹窗里。
    /// </summary>
    public bool HasFreeOption
    {
        get
        {
            for (int i = 0; i < options.Length; i++)
            {
                if (!options[i].CostsSilver)
                {
                    return true;
                }
            }

            return false;
        }
    }
}

/// <summary>
/// 势力事件表（v0.5 第 14 周）。**八条**，一局内可重复（同一条至少隔
/// <see cref="FactionEventBook.CooldownDays"/> 天）。
/// 纯静态数据，不依赖 Unity —— 自检与仿真都能直接读。
///
/// 设计口径（改之前先读 doc/faction-favor.md 第 5 节）：
/// 每个选项**必然对冲两股势力**，没有「全都涨」的好事。玩家选的是「讨好谁」，
/// 不是「要不要讨好事」—— 所以八个事件凑起来是一张零和的势力账。
/// 唯一的例外是「收半价」「给钱不给地方」这类小幅两全项，数值故意压得很低（+2/+4），
/// 给不想站队的玩家一个「都不吃亏但也不占便宜」的出口。
///
/// **八条是「可重复」的前提**：池子只有四条时，重复一次就等于隔天再听一遍同一句话，
/// 玩家会当噪音点掉。扩到八条以后，四股势力各能被压 4 条事件
/// （正派：赊账 / 化缘 / 求医 / 义学；邪派：查夜 / 借道 / 求医 / 寄赃；
/// 朝廷：查夜 / 化缘 / 加征 / 义学；商帮：赊账 / 借道 / 加征 / 寄赃），
/// 专压一派才有可能真正跌进「冷淡 / 敌对」。
/// 「朝廷 ↔ 商帮」和「正派 ↔ 邪派」这两对以前一条都没有，是八条里补上的。
/// </summary>
public static class FactionEventCatalog
{
    public const string NightSearchId = "night_search";
    public const string ScholarDebtId = "scholar_debt";
    public const string ConvoyPassId = "convoy_pass";
    public const string MonkSermonId = "monk_sermon";
    public const string BladeWoundId = "blade_wound";
    public const string TaxLevyId = "tax_levy";
    public const string BanditLootId = "bandit_loot";
    public const string CharitySchoolId = "charity_school";

    /// <summary>打点官差的价钱（与设计文档一致）。</summary>
    public const int BribeCost = 30;

    private static readonly FactionEvent[] Entries =
    {
        // ── 5.1 官府查夜（朝廷 ↔ 邪派）──
        new FactionEvent(
            NightSearchId,
            "官府查夜",
            "官差",
            "夜里巡街的官差敲门，说有人递了帖子，讲你店里藏着江湖人。\n" +
            "他站在门口不走，等你回话。",
            new FactionEventOption(
                "配合搜查",
                "让他们翻一遍，店里的江湖人藏不住",
                0, 0,
                new FavorDelta(GuestFaction.Court, 10),
                new FavorDelta(GuestFaction.Evil, -10)),
            new FactionEventOption(
                "递话让客人走后门",
                "人走了，官差脸上挂不住",
                0, 0,
                new FavorDelta(GuestFaction.Evil, 10),
                new FavorDelta(GuestFaction.Court, -10)),
            new FactionEventOption(
                "花银子打点",
                "银子递过去，帖子就当没递过",
                BribeCost, -3)),

        // ── 5.2 书生赊账（正派 ↔ 商帮）──
        new FactionEvent(
            ScholarDebtId,
            "书生赊账",
            "文人",
            "一位文人说盘缠在城外被扒了，想赊一晚房钱，明日托同乡送来。\n" +
            "他捧着一卷书，站在账台前不肯走。",
            new FactionEventOption(
                "免单",
                "读书人记你这份情",
                0, 0,
                new FavorDelta(GuestFaction.Orthodox, 10),
                new FavorDelta(GuestFaction.Guild, -5)),
            new FactionEventOption(
                "照价收",
                "账目清楚，行商最认这个",
                0, 0,
                new FavorDelta(GuestFaction.Guild, 8),
                new FavorDelta(GuestFaction.Orthodox, -8)),
            new FactionEventOption(
                "收半价",
                "两头都留了余地",
                0, 0,
                new FavorDelta(GuestFaction.Orthodox, 2),
                new FavorDelta(GuestFaction.Guild, 2))),

        // ── 5.3 镖局借道（商帮 ↔ 邪派）──
        new FactionEvent(
            ConvoyPassId,
            "镖局借道",
            "镖师",
            "一支镖队要在后院过夜看货，说只借块空地，银子照付。\n" +
            "可镖旗一亮，江湖上难免有人跟来。",
            new FactionEventOption(
                "借",
                "商帮记你一个人情",
                0, 0,
                new FavorDelta(GuestFaction.Guild, 12),
                new FavorDelta(GuestFaction.Evil, -8)),
            new FactionEventOption(
                "不借",
                "自家的院子，不惹是非",
                0, 0,
                new FavorDelta(GuestFaction.Evil, 8),
                new FavorDelta(GuestFaction.Guild, -10))),

        // ── 5.4 和尚化缘（正派 ↔ 朝廷）──
        new FactionEvent(
            MonkSermonId,
            "和尚化缘",
            "云游僧",
            "云游僧要在大堂讲一夜经，说听众随缘，不取分文。\n" +
            "只是聚众讲经，官府那边未必高兴。",
            new FactionEventOption(
                "应允",
                "一堂经声，读书人最听得进去",
                0, 0,
                new FavorDelta(GuestFaction.Orthodox, 12),
                new FavorDelta(GuestFaction.Court, -6)),
            new FactionEventOption(
                "婉拒",
                "官府不喜人多，规矩要紧",
                0, 0,
                new FavorDelta(GuestFaction.Court, 6),
                new FavorDelta(GuestFaction.Orthodox, -6)),
            new FactionEventOption(
                "给钱不给地方",
                "钱给了，地方留着做生意",
                0, 0,
                new FavorDelta(GuestFaction.Orthodox, 4))),

        // ── 5.5 刀客求医（正派 ↔ 邪派）──
        new FactionEvent(
            BladeWoundId,
            "刀客求医",
            "刀客",
            "一个带伤的刀客拍门求宿，说只躺一晚，天亮就走。\n" +
            "他身上那股血腥味，大堂里几位读书人已经坐不住了。",
            new FactionEventOption(
                "留下治伤",
                "江湖人讲究这个，读书人却不这么想",
                0, 0,
                new FavorDelta(GuestFaction.Evil, 10),
                new FavorDelta(GuestFaction.Orthodox, -8)),
            new FactionEventOption(
                "请他另寻别处",
                "书香门第，担不起这个干系",
                0, 0,
                new FavorDelta(GuestFaction.Orthodox, 8),
                new FavorDelta(GuestFaction.Evil, -10)),
            new FactionEventOption(
                "给些伤药钱",
                "人走了，药钱留下，谁也说不出什么",
                15, 0,
                new FavorDelta(GuestFaction.Evil, 2))),

        // ── 5.6 税吏加征（朝廷 ↔ 商帮）──
        new FactionEvent(
            TaxLevyId,
            "税吏加征",
            "税吏",
            "税吏带着新榜文上门，说今岁加征两成，先从客栈这行起。\n" +
            "门口几个行商正支着耳朵听。",
            new FactionEventOption(
                "照榜文报数",
                "官家的账，一分不能少",
                0, 0,
                new FavorDelta(GuestFaction.Court, 10),
                new FavorDelta(GuestFaction.Guild, -8)),
            new FactionEventOption(
                "少报两成",
                "同行都这么干，官差心里也清楚",
                0, 0,
                new FavorDelta(GuestFaction.Guild, 10),
                new FavorDelta(GuestFaction.Court, -10)),
            new FactionEventOption(
                "自掏腰包垫上",
                "账面照报，差额自己补",
                20, 0,
                new FavorDelta(GuestFaction.Guild, 4))),

        // ── 5.7 山贼寄赃（邪派 ↔ 商帮）──
        new FactionEvent(
            BanditLootId,
            "山贼寄赃",
            "山贼",
            "一伙山贼扛着两只箱子上门，说在后院寄放几日，抽你两成。\n" +
            "巷口收货的行商看见了，脸色不太好看。",
            new FactionEventOption(
                "收下寄放",
                "两成是白捡的，只是这箱子来路不明",
                0, 0,
                new FavorDelta(GuestFaction.Evil, 10),
                new FavorDelta(GuestFaction.Guild, -8)),
            new FactionEventOption(
                "原样退回",
                "正经铺子，不沾这个",
                0, 0,
                new FavorDelta(GuestFaction.Guild, 10),
                new FavorDelta(GuestFaction.Evil, -10)),
            new FactionEventOption(
                "折价买下",
                "价钱压到三成，两边都不算吃亏",
                15, 0,
                new FavorDelta(GuestFaction.Guild, 4),
                new FavorDelta(GuestFaction.Evil, -4))),

        // ── 5.8 义学立碑（正派 ↔ 朝廷）──
        new FactionEvent(
            CharitySchoolId,
            "义学立碑",
            "乡绅",
            "几位乡绅要在街口立义学，请你领头捐资，说日后碑上留名。\n" +
            "聚众办学，官府那边向来要问一句。",
            new FactionEventOption(
                "领头捐资",
                "碑上有名，读书人记你这份情",
                20, 1,
                new FavorDelta(GuestFaction.Orthodox, 10),
                new FavorDelta(GuestFaction.Court, -6)),
            new FactionEventOption(
                "劝他们缓一缓",
                "官差那边还没点头，别惹事",
                0, 0,
                new FavorDelta(GuestFaction.Court, 6),
                new FavorDelta(GuestFaction.Orthodox, -8)),
            new FactionEventOption(
                "只出地方不出钱",
                "院子借出去，银子一文没有",
                0, 0,
                new FavorDelta(GuestFaction.Orthodox, 4)))
    };

    public static int Count => Entries.Length;

    /// <summary>按下标取（不要外部拿整张表去改）。</summary>
    public static FactionEvent At(int index)
    {
        return index >= 0 && index < Entries.Length ? Entries[index] : null;
    }

    /// <summary>按 id 找；找不到返回 null（存档里的脏 id 靠这个过滤）。</summary>
    public static FactionEvent Find(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        for (int i = 0; i < Entries.Length; i++)
        {
            if (Entries[i].id == id)
            {
                return Entries[i];
            }
        }

        return null;
    }

    public static bool Exists(string id) => Find(id) != null;
}
