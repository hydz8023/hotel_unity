/// <summary>
/// 说书人（v0.5 第 15 周，第 3 步）。
///
/// **他解决的问题不一样**：前两步给「用人」定了价、给岗位配了词条，但店小二 / 厨子 / 掌柜
/// 都只回答「店里的事做得快不快」。说书人回答的是另一件事 —— **名声**。
/// 他每天在大堂开讲，客人听完了会传出去，于是有三件事：
///   ① 每接待一位客人多攒一点声望（走 <see cref="InnReputation"/>，影响对街分走几成客流）；
///   ② 每天招来一位听书的文人（房费 1.3 倍、要静修房，是纯增量客流）；
///   ③ 江湖传闻更容易找上门（<see cref="FactionEventBook"/> 的触发率上浮）。
///
/// **前置是大堂茶座**：没有桌椅，他连站的地方都没有，雇了也是空转。
/// 这条刻意做成硬门槛而不是软加成 —— 「雇了一个白拿工钱的闲人」比「雇不起」难自查得多，
/// 玩家只会觉得钱莫名其妙少了。
///
/// **茶座不新增家具种类**，直接用现有桌椅的餐位（<see cref="NeedMatcher.TotalDiningSeats"/>）。
/// 新家具要跑 `FurnitureGenerator` 重建预制体，那条路会把 `Assets/Data` 里手工调过的
/// 价格与标签一起写回 `GetSpec` 的默认值（AGENTS.md 有记录）。茶座本质就是「一桌两椅」，
/// 用现成餐位判定零成本、也不会多一种需要玩家理解的家具。
///
/// **判定只写在这里**：<see cref="CanPerform"/> 是「在岗 + 有茶座」的唯一出口，
/// `InnDirector` 只负责把 `onDuty` 与 `diningSeats` 递进来，不自己再判一遍。
/// 纯 C#，不引用 UnityEngine。
/// </summary>
public static class InnStoryteller
{
    /// <summary>开讲需要的餐位数：一张茶桌 + 两把椅子。低于这个数就是没地方坐。</summary>
    public const int TeaSeatsRequired = 2;

    /// <summary>开讲时每天多招几位文人。只招文人，不涨总客流 —— 「招来的都是听书的」。</summary>
    public const int ScholarGuestsPerDay = 1;

    /// <summary>文人客的客型 id（与 `Assets/Resources/Guests/guest_scholar.asset` 对齐，自检钉住）。</summary>
    public const string ScholarGuestId = "scholar";

    /// <summary>开讲时每接待一位客人额外攒的声望。基础是 1.5（<see cref="InnReputation.GainPerServed"/>）。</summary>
    public const float ExtraReputationPerServe = 0.5f;

    /// <summary>开讲时江湖传闻触发率的加成（绝对值，0.15 = +15 个百分点）。</summary>
    public const float RumorChanceBonus = 0.15f;

    /// <summary>餐位够不够摆下场子。</summary>
    public static bool HasTeaSeat(int diningSeats)
    {
        return diningSeats >= TeaSeatsRequired;
    }

    /// <summary>
    /// **判定只在这一处**：在岗 ≠ 开讲。
    /// 雇了人但大堂没有一桌两椅，他就是坐在后厨剥蒜 —— 工钱照付，效果为零。
    /// </summary>
    public static bool CanPerform(bool onDuty, int diningSeats)
    {
        return onDuty && HasTeaSeat(diningSeats);
    }

    /// <summary>今天多招几位文人（没开讲就是 0）。</summary>
    public static int ScholarGuests(bool performing)
    {
        return performing ? ScholarGuestsPerDay : 0;
    }

    /// <summary>每位客人额外攒的声望（没开讲就是 0，**不能是 0.0001**，否则旧档行为会漂）。</summary>
    public static float ReputationBonus(bool performing)
    {
        return performing ? ExtraReputationPerServe : 0f;
    }

    /// <summary>叠加后的江湖传闻触发率，钳在 0–1。</summary>
    public static float RumorChance(float baseChance, bool performing)
    {
        float chance = performing ? baseChance + RumorChanceBonus : baseChance;
        if (chance < 0f)
        {
            return 0f;
        }

        return chance > 1f ? 1f : chance;
    }

    /// <summary>面板状态列那一小段字（列宽只有 200 像素，越短越好）。</summary>
    public static string StatusText(bool onDuty, int diningSeats)
    {
        if (!onDuty)
        {
            return "未雇";
        }

        return CanPerform(onDuty, diningSeats) ? "开讲中" : "缺茶座";
    }

    /// <summary>缺茶座时还差几个餐位（0 = 不差）。</summary>
    public static int MissingSeats(int diningSeats)
    {
        if (HasTeaSeat(diningSeats))
        {
            return 0;
        }

        int missing = TeaSeatsRequired - (diningSeats > 0 ? diningSeats : 0);
        return missing > 0 ? missing : 0;
    }

    /// <summary>他到底在干什么 —— 雇人 toast 与面板底部共用一句，别写两遍。</summary>
    public static string EffectText()
    {
        return $"每接待一位客人多攒 {ExtraReputationPerServe:0.#} 声望、每天多招一位文人；" +
               $"江湖传闻更容易上门（+{RumorChanceBonus * 100f:0}%）。" +
               $"前提是大堂至少有 {TeaSeatsRequired} 个餐位（一桌两椅）";
    }
}
