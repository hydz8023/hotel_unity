using System;

/// <summary>
/// 势力好感档位（v0.5 第 14 周）。五档，阈值见 <see cref="InnFavor"/>。
/// </summary>
public enum FavorTier
{
    Hostile = 0,    // 敌对：该势力客人不来
    Cold = 1,       // 冷淡：权重减半
    Neutral = 2,    // 中立
    Friendly = 3,   // 友善：权重 ×1.5
    Respected = 4   // 敬重：权重 ×1.5，解锁该势力独家菜
}

/// <summary>
/// 势力好感（v0.5 第 14 周）。**纯 C#，不依赖 UnityEngine** —— 自检可离线跑。
///
/// 和声誉是**正交**的两条线，一句话分清：
/// <b>声誉管「饼多大」，好感管「饼怎么分」。</b>
/// 声誉（<see cref="InnReputation"/>）决定对街分走几成客流；好感决定来的客人是哪一路。
/// 两者互不读写 —— 动好感不该让声誉曲线变形，动声誉也不该影响势力分布。
///
/// 三条设计取舍（推翻会破坏玩法，改之前先读 doc/faction-favor.md）：
/// 1. **不做自然衰减**：玩家会困惑「我什么都没做怎么掉了」。压制单边上涨靠事件对冲
///    （每个选项 +A −B），不靠时间。
/// 2. **接待封顶 +3/天/势力**：不封顶的话「多接客」会同时推高所有势力，好感退化成
///    「经营时长」；封顶后一次事件（±10）顶三天接待，好感只能靠**选择**改变。
/// 3. **旅人不受影响**：三势力被压低时旅人占比自然上升，这是有意的 —— 四面树敌的
///    代价就是店里只剩过路客。
/// </summary>
public class InnFavor
{
    public const int Min = -50;
    public const int Max = 50;
    public const int Initial = 0;

    /// <summary>
    /// 档位阈值。冷淡 ≤−15、友善 ≥+15、敬重 ≥+35；敌对原为 ≤−35，**第 23 周改成 ≤−20**。
    ///
    /// 依据：仿真里「连压一派 15 天、只挑最伤它的选项」最低只到 −22，
    /// 阈值 −35 等于这条档位在 demo 时长里不存在 —— 负向文案写了却永远不出现。
    /// −20 让持续作恶 12–15 天真的能把一家打成敌对（客人不来），
    /// 同时一次误选（−5 上下）仍然到不了，档位没有被稀释。
    /// </summary>
    public const int HostileAt = -20;
    public const int ColdAt = -15;
    public const int FriendlyAt = 15;
    public const int RespectedAt = 35;

    /// <summary>每接待一位该势力客人涨多少。</summary>
    public const int GainPerServed = 1;

    /// <summary>每个势力每天最多靠接待涨多少（见类注释第 2 条）。</summary>
    public const int ServeCapPerDay = 3;

    /// <summary>有独立好感的四势力（None 不在其中，旅人恒权重 1.0）。</summary>
    public static readonly GuestFaction[] Factions =
    {
        GuestFaction.Orthodox,
        GuestFaction.Evil,
        GuestFaction.Court,
        GuestFaction.Guild
    };

    // 下标就是枚举值，None 那格永远为 0（Get/Add 都会挡掉 None）。
    private readonly int[] values = new int[GuestFactionInfo.Count];
    private readonly int[] servedToday = new int[GuestFactionInfo.Count];

    /// <summary>读当前好感值；None 或越界值一律返回 0（数据脏了也不该崩）。</summary>
    public int Get(GuestFaction faction)
    {
        return GuestFactionInfo.HasFaction(faction) ? values[(int)faction] : 0;
    }

    /// <summary>读档用：直接落值并钳到 −50~+50。None 忽略。</summary>
    public void Set(GuestFaction faction, int value)
    {
        if (!GuestFactionInfo.HasFaction(faction))
        {
            return;
        }

        values[(int)faction] = Clamp(value);
    }

    /// <summary>
    /// 事件等外部来源加减好感（不受每日封顶限制 —— 封顶只管「接待」这条底流）。
    /// 返回实际变化量：撞到 ±50 时会小于传入值。
    /// </summary>
    public int Add(GuestFaction faction, int delta)
    {
        if (!GuestFactionInfo.HasFaction(faction) || delta == 0)
        {
            return 0;
        }

        int index = (int)faction;
        int before = values[index];
        values[index] = Clamp(before + delta);
        return values[index] - before;
    }

    /// <summary>
    /// 接待一位该势力客人：+1，但每势力每天最多 +<see cref="ServeCapPerDay"/>。
    /// 返回实际涨了多少（已封顶或已到 +50 时返回 0，调用方据此决定要不要提示）。
    /// </summary>
    public int OnServed(GuestFaction faction)
    {
        if (!GuestFactionInfo.HasFaction(faction))
        {
            return 0;
        }

        int index = (int)faction;
        int room = ServeCapPerDay - servedToday[index];
        if (room <= 0)
        {
            return 0;
        }

        int gain = GainPerServed < room ? GainPerServed : room;
        int before = values[index];
        values[index] = Clamp(before + gain);

        // 到 +50 封顶时不该白占当天额度 —— 只记真正生效的那部分。
        int applied = values[index] - before;
        servedToday[index] += applied;
        return applied;
    }

    /// <summary>今天该势力还能靠接待涨多少（面板/日结用）。</summary>
    public int ServeRoomToday(GuestFaction faction)
    {
        if (!GuestFactionInfo.HasFaction(faction))
        {
            return 0;
        }

        int index = (int)faction;
        int room = ServeCapPerDay - servedToday[index];
        return room > 0 ? room : 0;
    }

    /// <summary>开门时清空当天的接待额度。必须每天调一次，否则第二天永远封顶。</summary>
    public void BeginDay()
    {
        Array.Clear(servedToday, 0, servedToday.Length);
    }

    /// <summary>F8 重开一局：好感归零、当日额度清空（好感不跨局）。</summary>
    public void Reset()
    {
        Array.Clear(values, 0, values.Length);
        Array.Clear(servedToday, 0, servedToday.Length);
    }

    // ── 档位与权重（静态：面板、仿真、自检共用同一口径） ─────────────

    /// <summary>数值 → 档位。阈值判定集中在这里，别在别处再写一遍 if。</summary>
    public static FavorTier TierOf(int value)
    {
        if (value <= HostileAt) return FavorTier.Hostile;
        if (value <= ColdAt) return FavorTier.Cold;
        if (value >= RespectedAt) return FavorTier.Respected;
        if (value >= FriendlyAt) return FavorTier.Friendly;
        return FavorTier.Neutral;
    }

    public static string TierName(FavorTier tier)
    {
        switch (tier)
        {
            case FavorTier.Hostile: return "敌对";
            case FavorTier.Cold: return "冷淡";
            case FavorTier.Friendly: return "友善";
            case FavorTier.Respected: return "敬重";
            default: return "中立";
        }
    }

    /// <summary>
    /// 数值 → 抽客权重：敌对 0（不来）、冷淡 0.5、中立 1.0、友善/敬重 1.5。
    /// 敬重与友善同权重 —— 敬重的回报在独家菜，不在客流（否则敬重会滚雪球）。
    /// </summary>
    public static float WeightOf(int value)
    {
        switch (TierOf(value))
        {
            case FavorTier.Hostile: return 0f;
            case FavorTier.Cold: return 0.5f;
            case FavorTier.Friendly:
            case FavorTier.Respected: return 1.5f;
            default: return 1f;
        }
    }

    /// <summary>某势力当前的抽客权重。None（旅人）恒 1.0，不受好感影响。</summary>
    public float WeightOf(GuestFaction faction)
    {
        return GuestFactionInfo.HasFaction(faction) ? WeightOf(Get(faction)) : 1f;
    }

    public bool IsHostile(GuestFaction faction)
    {
        return GuestFactionInfo.HasFaction(faction) && TierOf(Get(faction)) == FavorTier.Hostile;
    }

    /// <summary>敬重 → 该势力独家菜解锁。</summary>
    public bool IsRespected(GuestFaction faction)
    {
        return GuestFactionInfo.HasFaction(faction) && TierOf(Get(faction)) == FavorTier.Respected;
    }

    /// <summary>好感在 −50~+50 上的位置（0.5 = 中立），面板画细条用。</summary>
    public float Ratio(GuestFaction faction)
    {
        return (Get(faction) - Min) / (float)(Max - Min);
    }

    /// <summary>
    /// 加权抽取（纯函数，可离线断言）：在 <paramref name="weights"/> 里按权重挑一个下标。
    /// <paramref name="roll"/> 取 [0, 总和) 的随机数，由调用方给 —— 传固定值就能测出确定结果。
    ///
    /// 约定：
    /// - 权重 ≤ 0 的项**永不返回**（敌对势力「不来」靠这条落地，不能靠浮点误差碰运气）。
    /// - 全零返回 −1，由调用方决定怎么兜底（InnDirector 退化为等概率，不让整局没客人）。
    /// - roll 因浮点累减略微超出总和时落回最后一个非零项，不返回 −1。
    /// </summary>
    public static int PickIndex(float[] weights, float roll)
    {
        if (weights == null || weights.Length == 0)
        {
            return -1;
        }

        int last = -1;
        for (int i = 0; i < weights.Length; i++)
        {
            float weight = weights[i];
            if (weight <= 0f)
            {
                continue;
            }

            if (roll < weight)
            {
                return i;
            }

            roll -= weight;
            last = i;
        }

        return last;
    }

    /// <summary>
    /// 势力 × 档位的**口味称谓**（纯展示，账房第三段用）：
    /// 同样是「敌对」，朝廷说「通缉中」、商帮说「断了你的货」——
    /// 一句势力口吻的短话比「敌对（−40）」更容易让玩家记住「我在跟谁结仇」。
    ///
    /// 只做展示，不参与任何判定；判定仍只有 <see cref="TierOf"/> 一处。
    /// </summary>
    public static string StandingText(GuestFaction faction, FavorTier tier)
    {
        switch (faction)
        {
            case GuestFaction.Orthodox:
                switch (tier)
                {
                    case FavorTier.Hostile: return "视你为仇";
                    case FavorTier.Cold: return "心存芥蒂";
                    case FavorTier.Friendly: return "引为知己";
                    case FavorTier.Respected: return "奉为同道";
                    default: return "点头之交";
                }

            case GuestFaction.Evil:
                switch (tier)
                {
                    case FavorTier.Hostile: return "寻你晦气";
                    case FavorTier.Cold: return "记你一笔";
                    case FavorTier.Friendly: return "讲个义气";
                    case FavorTier.Respected: return "尊你一声爷";
                    default: return "井水不犯河水";
                }

            case GuestFaction.Court:
                switch (tier)
                {
                    case FavorTier.Hostile: return "通缉中";
                    case FavorTier.Cold: return "记在档上";
                    case FavorTier.Friendly: return "有个照应";
                    case FavorTier.Respected: return "赐了块匾";
                    default: return "按律办事";
                }

            case GuestFaction.Guild:
                switch (tier)
                {
                    case FavorTier.Hostile: return "断了你的货";
                    case FavorTier.Cold: return "坐地起价";
                    case FavorTier.Friendly: return "生意往来";
                    case FavorTier.Respected: return "坐地分账";
                    default: return "一手交钱";
                }

            default:
                return string.Empty;   // 旅人不站队，没有「关系」可言
        }
    }

    /// <summary>面板一行：「正派：友善（+18）」。没势力时返回空串，调用方直接跳过。</summary>
    public string Describe(GuestFaction faction)
    {
        if (!GuestFactionInfo.HasFaction(faction))
        {
            return string.Empty;
        }

        int value = Get(faction);
        string sign = value > 0 ? "+" + value : value.ToString();
        return $"{GuestFactionInfo.DisplayName(faction)}：{TierName(TierOf(value))}（{sign}）";
    }

    private static int Clamp(int value)
    {
        if (value < Min) return Min;
        if (value > Max) return Max;
        return value;
    }
}
