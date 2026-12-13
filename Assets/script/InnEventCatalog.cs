using System;

/// <summary>经营事件的正负倾向：难度只调「负面占比」，不调奖励（见 idear §4.9.6）。</summary>
public enum InnEventKind
{
    Good = 0,
    Bad = 1,
    Choice = 2
}

/// <summary>需要额外判定的事件效果。没有特殊效果的事件都是 None，只走通用后果。</summary>
public enum InnEventEffect
{
    None = 0,

    /// <summary>踢馆：应战这一项要判护院在岗 + 店里有没有兵器架（第 17 周补上护院的后半个岗位）。</summary>
    Challenge = 1
}

/// <summary>
/// 一条经营事件。展示层复用 <see cref="FactionEvent"/>（同一套弹窗、同一套选项按钮），
/// 但**和势力事件是两张表、两套冷却**：第 14 周那八条永远只改四本好感账，
/// 这里这十条改的是银两 / 正邪 / 声誉 / 客源，偶尔还动好感。
/// 一天最多弹一类（见 InnDirector.StartDay 的互斥抽签），不让玩家一开门连点三个弹窗。
/// </summary>
public sealed class InnEvent
{
    public readonly string id;
    public readonly InnEventKind kind;
    public readonly InnEventEffect effect;
    public readonly FactionEvent view;

    /// <summary>踢馆赢了拿多少 / 输了赔多少；只有 <see cref="effect"/> = Challenge 时有意义。</summary>
    public readonly int winSilver;
    public readonly int loseSilver;

    public InnEvent(string id, InnEventKind kind, InnEventEffect effect, FactionEvent view,
        int winSilver = 0, int loseSilver = 0)
    {
        this.id = id;
        this.kind = kind;
        this.effect = effect;
        this.view = view;
        this.winSilver = winSilver;
        this.loseSilver = loseSilver;
    }
}

/// <summary>
/// 十条江湖经营事件（v0.5 第 17 周）。纯静态数据，离线自检与仿真直接读。
///
/// 三条硬规则：
/// 1. **每条至少有一个免费选项**（<see cref="FactionEvent.HasFreeOption"/>）—— 没钱的玩家不能卡在弹窗里。
/// 2. **每个选项都有代价**：要么花钱、要么扣声誉、要么得罪一股势力、要么偏一次正邪。
///    「白捡 50 两」这种选项会诱导玩家闭眼点，选择就退化了。
/// 3. **id 会写进存档**（eventSeen），发布后不要改 —— 改了老档会把这件事再演一遍。
/// </summary>
public static class InnEventCatalog
{
    public const string ChallengeId = "challenge";
    public const string MerchantId = "peddler";
    public const string InspectionId = "inspection";
    public const string RumorId = "rival_rumor";
    public const string FireId = "kitchen_fire";
    public const string DebtId = "debt_collector";
    public const string LostChildId = "lost_child";
    public const string DuelId = "sword_duel";
    public const string FairId = "temple_fair";
    public const string RecipeThiefId = "recipe_thief";
    // 第 20 周：三条竞争事件，与第 19 周夜间行动呼应但独立冷却
    public const string BlackInnOpenId = "black_inn_open";
    public const string StolenDishSightedId = "stolen_dish_sighted";
    public const string NightLanternId = "night_lantern";

    private static readonly InnEvent[] Entries =
    {
        // ── 1. 踢馆：护院后半个岗位的价值载体 ──
        new InnEvent(ChallengeId, InnEventKind.Bad, InnEventEffect.Challenge,
            new FactionEvent(
                ChallengeId, "有人踢馆", "门口的刀客",
                "一个抱刀的汉子进店，把刀往桌上一搁：听说这店的掌柜有点本事？\n" +
                "大堂里的客人都不吃了，齐刷刷看着你。",
                new FactionEventOption(
                    "让他进来比划",
                    "护院在岗、店里有兵器架才拦得住；输了要赔桌椅钱",
                    0, 3).WithOutcome(0, 5),
                new FactionEventOption(
                    "赔个礼，酒钱我出",
                    "破财免灾，江湖上传出去却不好听",
                    15, -2).WithOutcome(0, -3),
                new FactionEventOption(
                    "请官差来弹压",
                    "官家的人出面，江湖人自然会算账",
                    0, 1,
                    new FavorDelta(GuestFaction.Court, 8),
                    new FavorDelta(GuestFaction.Evil, -6)).WithOutcome(0, 3)),
            30, 25),

        // ── 2. 行脚商人：拿现钱换库存 / 声望 ──
        new InnEvent(MerchantId, InnEventKind.Good, InnEventEffect.None,
            new FactionEvent(
                MerchantId, "行脚商人", "货郎",
                "货郎挑着两只箱子进门，说有批南边来的香料，急着出手。\n" +
                "箱盖掀开一角，香味飘了半条街。",
                new FactionEventOption(
                    "整批买下",
                    "钱花出去，明日开门存货就足",
                    25, 0,
                    new FavorDelta(GuestFaction.Guild, 6)).WithOutcome(0, 0),
                new FactionEventOption(
                    "只挑几样",
                    "花钱不多，人情也薄",
                    8, 0,
                    new FavorDelta(GuestFaction.Guild, 2)).WithOutcome(0, 0),
                new FactionEventOption(
                    "不买，留他喝碗水",
                    "一文没花，商人记了这份客气",
                    0, 0).WithOutcome(0, 1))),

        // ── 3. 官府查案 ──
        new InnEvent(InspectionId, InnEventKind.Bad, InnEventEffect.None,
            new FactionEvent(
                InspectionId, "官府查案", "捕头",
                "捕头拿着一张画像挨桌看，说昨夜城西丢了货，有人见车马进了这条街。\n" +
                "他没说搜，也没说不搜。",
                new FactionEventOption(
                    "把后院翻给他看",
                    "清白是清白，营生耽搁半天",
                    0, 1,
                    new FavorDelta(GuestFaction.Court, 8),
                    new FavorDelta(GuestFaction.Evil, -6)).WithOutcome(0, 4),
                new FactionEventOption(
                    "塞银子请他走",
                    "官差收了钱，江湖人却记着你卖人",
                    30, -2,
                    new FavorDelta(GuestFaction.Evil, 6),
                    new FavorDelta(GuestFaction.Court, -8)).WithOutcome(0, -5),
                new FactionEventOption(
                    "只把画像上的人指出来",
                    "两头都不得罪，两头都不领情",
                    0, 0,
                    new FavorDelta(GuestFaction.Court, 2),
                    new FavorDelta(GuestFaction.Evil, -2)).WithOutcome(0, 0))),

        // ── 4. 对街造谣 ──
        new InnEvent(RumorId, InnEventKind.Bad, InnEventEffect.None,
            new FactionEvent(
                RumorId, "对街放了话", "常来的老客",
                "老客压低声音：对街说你这灶上的肉来路不正，已经传了半条街。\n" +
                "他问你打算怎么办。",
                new FactionEventOption(
                    "当众开灶给他们看",
                    "花点料钱，谣言不攻自破",
                    12, 2,
                    new FavorDelta(GuestFaction.Guild, 4)).WithOutcome(0, 2),
                new FactionEventOption(
                    "回敬一句对街的旧账",
                    "嘴上赢了，行家听了直摇头",
                    0, -3,
                    new FavorDelta(GuestFaction.Guild, -5)).WithOutcome(0, -3),
                new FactionEventOption(
                    "不理会，菜照做",
                    "省了钱，口碑慢慢自己回来",
                    0, -1).WithOutcome(0, 0))),

        // ── 5. 灶房走水 ──
        new InnEvent(FireId, InnEventKind.Bad, InnEventEffect.None,
            new FactionEvent(
                FireId, "灶房走水", "厨子",
                "灶膛里窜出火苗，燎了半面墙。厨子拿盆泼灭了，人没伤着，灶还得修。\n" +
                "他等着你拿主意。",
                new FactionEventOption(
                    "请匠人连夜修",
                    "钱疼，但明天照常开火",
                    28, 1).WithOutcome(0, 0),
                new FactionEventOption(
                    "自己糊弄一下",
                    "省钱，明天出菜怕是要慢",
                    0, -3).WithOutcome(0, 0),
                new FactionEventOption(
                    "关门歇一天",
                    "客人白跑，街坊倒记着你实在",
                    0, -2).WithOutcome(0, 2))),

        // ── 6. 讨债的 ──
        new InnEvent(DebtId, InnEventKind.Bad, InnEventEffect.None,
            new FactionEvent(
                DebtId, "讨债上门", "钱庄伙计",
                "钱庄伙计摊开账本，说这月的利钱该结了。\n" +
                "他坐在大堂不走，客人进门的脚步都慢了半拍。",
                new FactionEventOption(
                    "当场结清",
                    "账清了，脸面也在",
                    20, 1,
                    new FavorDelta(GuestFaction.Guild, 4)).WithOutcome(0, 0),
                new FactionEventOption(
                    "好说歹说拖几天",
                    "省下现钱，账上多一笔",
                    0, -2,
                    new FavorDelta(GuestFaction.Guild, -4)).WithOutcome(0, -1),
                new FactionEventOption(
                    "请他改日到柜上取",
                    "不得罪人，也不当场掏钱",
                    0, 0,
                    new FavorDelta(GuestFaction.Guild, 1)).WithOutcome(0, 0))),

        // ── 7. 走失孩童 ──
        new InnEvent(LostChildId, InnEventKind.Good, InnEventEffect.None,
            new FactionEvent(
                LostChildId, "走丢的孩子", "小乞丐",
                "小乞丐领来一个哭得直打嗝的孩子，说在街口转了半天找不着娘。\n" +
                "孩子死死攥着他的衣角。",
                new FactionEventOption(
                    "收留一夜，明日帮着找",
                    "管一顿饭，街坊都看在眼里",
                    5, 3).WithOutcome(0, 6),
                new FactionEventOption(
                    "送到官署",
                    "稳妥，官家记你一功",
                    0, 1,
                    new FavorDelta(GuestFaction.Court, 6)).WithOutcome(0, 3),
                new FactionEventOption(
                    "让他自己回去",
                    "省事，只是门口那双眼一直看着你",
                    0, -3).WithOutcome(0, -5))),

        // ── 8. 侠客切磋 ──
        new InnEvent(DuelId, InnEventKind.Choice, InnEventEffect.None,
            new FactionEvent(
                DuelId, "院里比划", "两名侠客",
                "两位侠客喝到半酣，要在院子里比划几招。\n" +
                "围观的人已经围了一圈，桌椅挪开了一半。",
                new FactionEventOption(
                    "腾出场子，收茶钱",
                    "进账，但江湖人越聚越多",
                    0, 0,
                    new FavorDelta(GuestFaction.Evil, 6),
                    new FavorDelta(GuestFaction.Orthodox, -4)).WithOutcome(12, 3),
                new FactionEventOption(
                    "劝他们收手",
                    "清净，江湖人觉得扫兴",
                    0, 2,
                    new FavorDelta(GuestFaction.Orthodox, 5),
                    new FavorDelta(GuestFaction.Evil, -5)).WithOutcome(0, 3),
                new FactionEventOption(
                    "把场子挪到对街",
                    "自己清净了，对街可不谢你",
                    0, -2,
                    new FavorDelta(GuestFaction.Guild, -3)).WithOutcome(0, -2))),

        // ── 9. 庙会包席 ──
        new InnEvent(FairId, InnEventKind.Good, InnEventEffect.None,
            new FactionEvent(
                FairId, "庙会包席", "庙里的知客",
                "知客来订后日的席面，出手阔绰，只要店里出人出料。\n" +
                "他把定金拍在柜上，等你点头。",
                new FactionEventOption(
                    "接下来",
                    "定金先收，后日得备足料",
                    0, 1,
                    new FavorDelta(GuestFaction.Orthodox, 5)).WithOutcome(35, 2),
                new FactionEventOption(
                    "只接茶水",
                    "少赚，但不误自己的客",
                    0, 0,
                    new FavorDelta(GuestFaction.Orthodox, 2)).WithOutcome(12, 0),
                new FactionEventOption(
                    "不接",
                    "落个清静，知客脸色不太好",
                    0, -1,
                    new FavorDelta(GuestFaction.Orthodox, -4)).WithOutcome(0, 0))),

        // ── 10. 菜谱失窃 ──
        new InnEvent(RecipeThiefId, InnEventKind.Bad, InnEventEffect.None,
            new FactionEvent(
                RecipeThiefId, "菜谱不见了", "洗碗的伙计",
                "那本记着招牌菜的册子不见了。伙计说晌午有个陌生人在灶边转过。\n" +
                "对街这几天的菜，倒有几分眼熟。",
                new FactionEventOption(
                    "自己去找",
                    "花时间，未必找得回",
                    8, 1,
                    new FavorDelta(GuestFaction.Guild, -3)).WithOutcome(15, 0),
                new FactionEventOption(
                    "报官",
                    "官府插手，生意先停半天",
                    0, 1,
                    new FavorDelta(GuestFaction.Court, 7),
                    new FavorDelta(GuestFaction.Guild, -5)).WithOutcome(0, 2),
                new FactionEventOption(
                    "算了，改几道新菜",
                    "不追了，老配方就此作废",
                    0, -2).WithOutcome(0, -1))),

        // ── 11. 第 20 周：黑店开张。免费选项要有代价（得罪江湖客），不能白捡声望 ──
        new InnEvent(BlackInnOpenId, InnEventKind.Choice, InnEventEffect.None,
            new FactionEvent(
                BlackInnOpenId, "街尾亮起新灯", "茶客",
                "街尾那间空了半年的铺子重新开了张，门口挂着黑布帘。\n" +
                "茶客压低声音：那家夜里也做买卖，专抄别家的菜谱。",
                new FactionEventOption(
                    "送两坛酒过去",
                    "低头认这个邻居，破财换一夜安稳",
                    12, 0,
                    new FavorDelta(GuestFaction.Evil, 4)).WithOutcome(2, 0),
                new FactionEventOption(
                    "贴榜揭它的底",
                    "不花钱，但江湖客嫌你多事",
                    0, 2,
                    new FavorDelta(GuestFaction.Evil, -6)).WithOutcome(-2, 0),
                new FactionEventOption(
                    "装没看见",
                    "省心一时，夜里该来的照样来",
                    0, -2).WithOutcome(0, 0))),

        // ── 12. 第 20 周：抄菜被撞见。与第 19 周风闻预警呼应，但两处独立触发 ──
        new InnEvent(StolenDishSightedId, InnEventKind.Bad, InnEventEffect.None,
            new FactionEvent(
                StolenDishSightedId, "对街端出了你的菜", "熟客",
                "熟客吃完对街一盘菜，回来指着你的菜单笑：这味道，跟你家一模一样。\n" +
                "后厨那本旧菜谱，看来是被人翻过了。",
                new FactionEventOption(
                    "降价抢回头客",
                    "花银子把人请回来，菜谱的事暂时按下不表",
                    10, 1).WithOutcome(0, 0),
                new FactionEventOption(
                    "请说书人把事讲明白",
                    "不花钱，但得罪爱占便宜的那路人",
                    0, 2,
                    new FavorDelta(GuestFaction.Guild, -4)).WithOutcome(1, 0),
                new FactionEventOption(
                    "照旧开门做菜",
                    "不追究，客人自然有比较",
                    0, -2).WithOutcome(0, 0))),

        // ── 13. 第 20 周：夜里有动静。守夜是不是值得，在这里给一个白日答案 ──
        new InnEvent(NightLanternId, InnEventKind.Choice, InnEventEffect.None,
            new FactionEvent(
                NightLanternId, "夜里有灯笼晃过", "更夫",
                "更夫说后半夜有人贴着墙根走，灯笼灭了一下又亮。\n" +
                "不一定是偷菜的，但你的后厨确实靠着那条墙。",
                new FactionEventOption(
                    "今晚亲自守",
                    "不花钱，熬一宿，白天精神差些",
                    0, 1).WithOutcome(0, 0),
                new FactionEventOption(
                    "请护院巡街",
                    "花钱买安稳，江湖上也记住你有靠山",
                    14, 2,
                    new FavorDelta(GuestFaction.Evil, -2)).WithOutcome(1, 0),
                new FactionEventOption(
                    "不当回事",
                    "省了钱，掉的是声誉",
                    0, -2).WithOutcome(0, 0))),
    };

    public static int Count => Entries.Length;

    public static InnEvent At(int index)
    {
        return index >= 0 && index < Entries.Length ? Entries[index] : null;
    }

    public static InnEvent Find(string id)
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
