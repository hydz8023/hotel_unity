using System.Collections.Generic;

/// <summary>
/// 一条风闻：给玩家看的固定文案。
/// id 只用于持久化已读状态，**一旦发布不要再改**（改了老玩家的已读记录就对不上，会重新变未读）。
/// </summary>
public readonly struct RumorEntry
{
    public readonly string id;
    public readonly string title;
    public readonly string body;

    public RumorEntry(string id, string title, string body)
    {
        this.id = id;
        this.title = title;
        this.body = body;
    }
}

/// <summary>
/// 风闻文案表（v0.3 第 6 周的「指南类风闻」）。
/// 纯静态数据，不依赖 Unity 与场景 —— 自检和仿真都能直接读。
///
/// 写作口径：每条只讲**当前已经实现**的一条规则，且说清「所以该怎么摆/怎么花」。
/// 不要写还没做的系统（风闻前瞻、势力、对手），那会让玩家找不到对应操作。
/// </summary>
public static class RumorCatalog
{
    private static readonly RumorEntry[] Entries =
    {
        new RumorEntry(
            "beds",
            "一间房，一日一客",
            "床铺便是接客的数目。一间房只接一位客，一日之内不再换人。\n客房少时，任你菜香十里，也留不住多出来的客人。银两宽裕，先添床。"),

        new RumorEntry(
            "expand",
            "扩地也招客",
            "扩建一回，多一格地，也多两位过路客。\n只是扩地要银子，占了买床的钱，头两日反倒不如不扩。等床铺齐了再扩，才划得来。"),

        new RumorEntry(
            "tags",
            "什么客认什么家具",
            "文人是正派读书人，要屏风隔出静处；侠客是江湖游侠，认兵器架。\n灶台配桌椅，客人才肯点菜，多收一份饭钱。"),

        new RumorEntry(
            "quiet",
            "静修要离门远",
            "文人的屏风须摆在离大门四格开外，摆在门口不算清静。\n摆错了地方，他宁愿走，还要扣你十两。"),

        new RumorEntry(
            "bubble",
            "客人头上的字",
            "客人站定，头顶会写他要什么。\n绿的可住，红的缺物件，橙的是床铺满了 —— 见橙别急着再买屏风，该添床。"),

        new RumorEntry(
            "report",
            "每日打烊看账",
            "打烊后有日结：到店几位、入住几位、走了几位、为何而走，都写在上面。\n缺屏风还是缺床，一眼看得出。\n底下还写着对街悦来客栈分走几位——你声誉低了，他分得更多。"),

        new RumorEntry(
            "silver",
            "银两要花在刀刃上",
            "开局一百五十两。三张床七十五两，一张屏风四十两，剩下的不够两样都买。\n先做哪条客人的生意，是自己的事。"),

        new RumorEntry(
            "complaint",
            "客人走时会骂一句",
            "客人等急了，会丢下一句话再走。\n那句话不是白写的：缺什么、差几格，照着他说的补就是。"),

        new RumorEntry(
            "keys",
            "试手用的按键",
            "F6 调快时辰，F8 重开一局，B 打开家具铺子，F3 开门 / 打烊。\nL 看委托（主线也在这），G 领委托赏的家具，I 看图鉴与成就。都是给试玩用的，不必当真。"),

        new RumorEntry(
            "beggar",
            "老乞丐的话",
            "门口那老乞丐，问一次多一条风闻。听过的不再算新。\n风闻簿只记规矩，不替你拿主意。"),

        // 第 20 周：被抄菜谱后的次日预警。id 固定，被偷时重新变未读（见 RumorBook.MarkUnread）。
        // 文案不写对手名 —— 风闻是「镇上传的话」，具体是谁由日结与昨夜账本说。
        new RumorEntry(
            "night_theft",
            "后厨少了东西",
            "镇上有人传，昨夜对街摸进了你家后厨，抄走一道菜。\n夜里点「守夜」能挡下这种事；白日声誉低了，也更容易被人惦记。")
    };

    public static IReadOnlyList<RumorEntry> All => Entries;

    public static int Count => Entries.Length;

    /// <summary>按下标取，越界返回空条目（面板翻页时不会因为越界炸掉）。</summary>
    public static RumorEntry Get(int index)
    {
        if (index < 0 || index >= Entries.Length)
        {
            return new RumorEntry(string.Empty, "风闻已尽", "再没有别的可说了。");
        }

        return Entries[index];
    }

    /// <summary>按 id 找下标，找不到返回 -1（持久化里残留旧 id 时不至于崩）。</summary>
    public static int IndexOf(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return -1;
        }

        for (int i = 0; i < Entries.Length; i++)
        {
            if (Entries[i].id == id)
            {
                return i;
            }
        }

        return -1;
    }
}
