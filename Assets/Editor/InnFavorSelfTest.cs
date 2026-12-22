using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 势力好感自检（v0.5 第 14 周）。项目未引入 Unity Test Framework，这里用菜单项跑纯逻辑断言。
/// 菜单：Tools/客栈/自检 势力好感
///
/// 覆盖：初始值、五档阈值（含 ±15/±35 边界两侧）、权重表（含旅人恒 1.0）、
/// 接待 +1 与每日封顶 +3、跨天重置、+50 到顶不白占额度、事件加减与 ±50 钳制、
/// Reset、档位文案、口味称谓、Ratio 中点。
/// </summary>
public static class InnFavorSelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 势力好感")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckInitial();
        CheckTiers();
        CheckWeights();
        CheckServedCap();
        CheckAddAndClamp();
        CheckReset();
        CheckDescribe();
        CheckStandingText();
        CheckPickIndex();
        CheckEventCatalog();
        CheckEventBook();
        CheckEventEffect();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"势力好感自检：通过 {passed} 项，失败 {failures.Count} 项");
        if (failures.Count > 0)
        {
            for (int i = 0; i < failures.Count; i++)
            {
                sb.AppendLine($"  ✗ {failures[i]}");
            }

            Debug.LogError(sb.ToString());
        }
        else
        {
            Debug.Log(sb.ToString());
        }
    }

    // ── 初始值 ─────────────────────────────────────────

    private static void CheckInitial()
    {
        InnFavor favor = new InnFavor();

        for (int i = 0; i < InnFavor.Factions.Length; i++)
        {
            GuestFaction faction = InnFavor.Factions[i];
            Check($"{GuestFactionInfo.DisplayName(faction)} 初始为 0", favor.Get(faction), 0);
        }

        Check("四势力都在表里", InnFavor.Factions.Length, 4);
        Check("旅人不在好感表里", Contains(InnFavor.Factions, GuestFaction.None), false);
        Check("旅人取值为 0", favor.Get(GuestFaction.None), 0);
        Check("中立时细条在中点", favor.Ratio(GuestFaction.Orthodox), 0.5f);
        Check("中立的档位是中立", InnFavor.TierOf(0), FavorTier.Neutral);
    }

    // ── 档位阈值 ───────────────────────────────────────

    private static void CheckTiers()
    {
        // 每一档的边界两侧都要判 —— 阈值写错一位，玩家的体感就是「差一格没到友善」
        Check("−50 敌对", InnFavor.TierOf(-50), FavorTier.Hostile);
        Check("−20 敌对（含等号，第 23 周由 −35 上调）", InnFavor.TierOf(-20), FavorTier.Hostile);
        Check("−19 冷淡", InnFavor.TierOf(-19), FavorTier.Cold);
        Check("−15 冷淡（含等号）", InnFavor.TierOf(-15), FavorTier.Cold);
        Check("−14 中立", InnFavor.TierOf(-14), FavorTier.Neutral);
        Check("0 中立", InnFavor.TierOf(0), FavorTier.Neutral);
        Check("+14 中立", InnFavor.TierOf(14), FavorTier.Neutral);
        Check("+15 友善（含等号）", InnFavor.TierOf(15), FavorTier.Friendly);
        Check("+34 友善", InnFavor.TierOf(34), FavorTier.Friendly);
        Check("+35 敬重（含等号）", InnFavor.TierOf(35), FavorTier.Respected);
        Check("+50 敬重", InnFavor.TierOf(50), FavorTier.Respected);

        Check("敌对档位名", InnFavor.TierName(FavorTier.Hostile), "敌对");
        Check("冷淡档位名", InnFavor.TierName(FavorTier.Cold), "冷淡");
        Check("中立档位名", InnFavor.TierName(FavorTier.Neutral), "中立");
        Check("友善档位名", InnFavor.TierName(FavorTier.Friendly), "友善");
        Check("敬重档位名", InnFavor.TierName(FavorTier.Respected), "敬重");
    }

    // ── 权重 ───────────────────────────────────────────

    private static void CheckWeights()
    {
        CheckNear("敌对权重 0（不来）", InnFavor.WeightOf(-50), 0f);
        CheckNear("−20 权重 0", InnFavor.WeightOf(-20), 0f);
        CheckNear("冷淡权重 0.5", InnFavor.WeightOf(-19), 0.5f);
        CheckNear("−15 权重 0.5", InnFavor.WeightOf(-15), 0.5f);
        CheckNear("中立权重 1.0", InnFavor.WeightOf(0), 1f);
        CheckNear("+14 权重 1.0", InnFavor.WeightOf(14), 1f);
        CheckNear("友善权重 1.5", InnFavor.WeightOf(15), 1.5f);
        CheckNear("敬重权重 1.5", InnFavor.WeightOf(35), 1.5f);

        // 敬重与友善同权重是有意的：敬重的回报在独家菜，客流再抬会滚雪球
        CheckNear("敬重不比友善更容易来客", InnFavor.WeightOf(50), InnFavor.WeightOf(15));

        InnFavor favor = new InnFavor();
        CheckNear("旅人权重恒 1.0", favor.WeightOf(GuestFaction.None), 1f);

        favor.Set(GuestFaction.Evil, -40);
        CheckNear("邪派敌对 → 实例权重 0", favor.WeightOf(GuestFaction.Evil), 0f);
        CheckNear("邪派敌对不影响旅人", favor.WeightOf(GuestFaction.None), 1f);
        CheckNear("邪派敌对不影响正派", favor.WeightOf(GuestFaction.Orthodox), 1f);
        Check("邪派敌对 → IsHostile", favor.IsHostile(GuestFaction.Evil), true);
        Check("正派不敌对", favor.IsHostile(GuestFaction.Orthodox), false);

        // 三势力全敌对时，总权重只剩旅人 —— 抽取不能除零（第 2 步的加权抽取依赖这条）
        favor.Set(GuestFaction.Orthodox, -50);
        favor.Set(GuestFaction.Court, -50);
        favor.Set(GuestFaction.Guild, -50);
        float total = 0f;
        for (int i = 0; i < InnFavor.Factions.Length; i++)
        {
            total += favor.WeightOf(InnFavor.Factions[i]);
        }

        CheckNear("三势力全敌对 → 势力总权重 0", total, 0f);
        CheckNear("三势力全敌对 → 旅人兜底", favor.WeightOf(GuestFaction.None), 1f);
    }

    // ── 接待与每日封顶 ─────────────────────────────────

    private static void CheckServedCap()
    {
        InnFavor favor = new InnFavor();

        Check("新的一天额度 3", favor.ServeRoomToday(GuestFaction.Court), 3);
        Check("接待一位 +1", favor.OnServed(GuestFaction.Court), 1);
        Check("接待后值 1", favor.Get(GuestFaction.Court), 1);
        Check("接待后额度 2", favor.ServeRoomToday(GuestFaction.Court), 2);

        favor.OnServed(GuestFaction.Court);
        favor.OnServed(GuestFaction.Court);
        Check("接待三位到 +3", favor.Get(GuestFaction.Court), 3);
        Check("额度用尽", favor.ServeRoomToday(GuestFaction.Court), 0);

        Check("第四位不再涨", favor.OnServed(GuestFaction.Court), 0);
        Check("封顶后值仍是 3", favor.Get(GuestFaction.Court), 3);

        // 封顶是按势力算的，不是全局
        Check("正派不受朝廷封顶影响", favor.OnServed(GuestFaction.Orthodox), 1);
        Check("正派值 1", favor.Get(GuestFaction.Orthodox), 1);

        // 跨天重置：不重置的话第二天永远封顶，好感就废了
        favor.BeginDay();
        Check("跨天后朝廷额度回 3", favor.ServeRoomToday(GuestFaction.Court), 3);
        Check("跨天后还能涨到 +4", favor.OnServed(GuestFaction.Court), 1);
        Check("跨天后朝廷值 4", favor.Get(GuestFaction.Court), 4);

        // 已到 +50 时接待不该白占当天额度
        InnFavor capped = new InnFavor();
        capped.Set(GuestFaction.Guild, 50);
        Check("满值接待返回 0", capped.OnServed(GuestFaction.Guild), 0);
        Check("满值接待不占额度", capped.ServeRoomToday(GuestFaction.Guild), 3);
        Check("满值接待后仍是 50", capped.Get(GuestFaction.Guild), 50);

        // 旅人没有好感，接待旅人不该涨任何势力
        InnFavor neutral = new InnFavor();
        Check("接待旅人返回 0", neutral.OnServed(GuestFaction.None), 0);
        for (int i = 0; i < InnFavor.Factions.Length; i++)
        {
            Check($"接待旅人不动 {GuestFactionInfo.DisplayName(InnFavor.Factions[i])}",
                neutral.Get(InnFavor.Factions[i]), 0);
        }
    }

    // ── 事件加减与钳制 ─────────────────────────────────

    private static void CheckAddAndClamp()
    {
        InnFavor favor = new InnFavor();

        Check("事件 +10", favor.Add(GuestFaction.Orthodox, 10), 10);
        Check("事件后值 10", favor.Get(GuestFaction.Orthodox), 10);

        // 每个选项必然对冲：一边涨一边跌，两条独立记录
        favor.Add(GuestFaction.Guild, -5);
        Check("对冲的正派", favor.Get(GuestFaction.Orthodox), 10);
        Check("对冲的商帮", favor.Get(GuestFaction.Guild), -5);

        Check("加到 +50 封顶，返回实际增量", favor.Add(GuestFaction.Orthodox, 100), 40);
        Check("封顶后是 50", favor.Get(GuestFaction.Orthodox), 50);

        Check("减到 −50 封顶，返回实际增量", favor.Add(GuestFaction.Guild, -100), -45);
        Check("封顶后是 −50", favor.Get(GuestFaction.Guild), -50);

        Check("加 0 返回 0", favor.Add(GuestFaction.Court, 0), 0);
        Check("加 0 不改值", favor.Get(GuestFaction.Court), 0);
        Check("对旅人加好感无效", favor.Add(GuestFaction.None, 10), 0);

        // Set 是读档入口，脏数据要钳住而不是原样落库
        InnFavor loaded = new InnFavor();
        loaded.Set(GuestFaction.Evil, 999);
        Check("Set 钳到 +50", loaded.Get(GuestFaction.Evil), 50);
        loaded.Set(GuestFaction.Evil, -999);
        Check("Set 钳到 −50", loaded.Get(GuestFaction.Evil), -50);
        loaded.Set(GuestFaction.None, 30);
        Check("Set 旅人无效", loaded.Get(GuestFaction.None), 0);
    }

    // ── 重置 ───────────────────────────────────────────

    private static void CheckReset()
    {
        InnFavor favor = new InnFavor();
        favor.Add(GuestFaction.Orthodox, 20);
        favor.Add(GuestFaction.Evil, -20);
        favor.OnServed(GuestFaction.Court);

        favor.Reset();

        for (int i = 0; i < InnFavor.Factions.Length; i++)
        {
            GuestFaction faction = InnFavor.Factions[i];
            Check($"F8 后 {GuestFactionInfo.DisplayName(faction)} 归零", favor.Get(faction), 0);
        }

        Check("F8 后当日额度也清空", favor.ServeRoomToday(GuestFaction.Court), 3);
        Check("F8 后能重新接待", favor.OnServed(GuestFaction.Court), 1);
    }

    // ── 文案 ───────────────────────────────────────────

    private static void CheckDescribe()
    {
        InnFavor favor = new InnFavor();

        string neutral = favor.Describe(GuestFaction.Orthodox);
        Check("文案带势力名", neutral.Contains("正派"), true);
        Check("文案带档位", neutral.Contains("中立"), true);
        Check("文案带数值", neutral.Contains("0"), true);

        favor.Set(GuestFaction.Orthodox, 18);
        string friendly = favor.Describe(GuestFaction.Orthodox);
        Check("友善文案", friendly.Contains("友善"), true);
        Check("正数带 + 号", friendly.Contains("+18"), true);

        favor.Set(GuestFaction.Court, -19);
        string cold = favor.Describe(GuestFaction.Court);
        Check("冷淡文案", cold.Contains("冷淡"), true);
        Check("负数不带 + 号", cold.Contains("-19"), true);

        Check("旅人没有文案", favor.Describe(GuestFaction.None), string.Empty);
        Check("敬重判定", favor.IsRespected(GuestFaction.Orthodox), false);
        favor.Set(GuestFaction.Orthodox, 35);
        Check("+35 即敬重", favor.IsRespected(GuestFaction.Orthodox), true);
    }

    // ── 口味称谓（账房第三段用）─────────────────────────

    private static void CheckStandingText()
    {
        const int tiers = (int)FavorTier.Respected + 1;

        bool allFilled = true;
        bool perFactionDistinct = true;
        bool crossFactionDistinct = true;
        string[,] words = new string[InnFavor.Factions.Length, tiers];

        for (int f = 0; f < InnFavor.Factions.Length; f++)
        {
            GuestFaction faction = InnFavor.Factions[f];
            for (int t = 0; t < tiers; t++)
            {
                string word = InnFavor.StandingText(faction, (FavorTier)t);
                words[f, t] = word;
                allFilled &= !string.IsNullOrEmpty(word);
            }

            // 同一势力的五档不能写成同一句 —— 否则面板上看不出关系变没变
            for (int a = 0; a < tiers; a++)
            {
                for (int b = a + 1; b < tiers; b++)
                {
                    perFactionDistinct &= words[f, a] != words[f, b];
                }
            }
        }

        // 同一档上四势力的说法也不该撞车（撞了就是抄漏了某一格）
        for (int t = 0; t < tiers; t++)
        {
            for (int a = 0; a < InnFavor.Factions.Length; a++)
            {
                for (int b = a + 1; b < InnFavor.Factions.Length; b++)
                {
                    crossFactionDistinct &= words[a, t] != words[b, t];
                }
            }
        }

        Check("四势力 × 五档都有口味称谓", allFilled, true);
        Check("同一势力的五档称谓互不相同", perFactionDistinct, true);
        Check("同一档上四势力的称谓互不相同", crossFactionDistinct, true);
        Check("旅人没有关系称谓", InnFavor.StandingText(GuestFaction.None, FavorTier.Respected), string.Empty);
        Check("越界势力返回空串", InnFavor.StandingText((GuestFaction)99, FavorTier.Hostile), string.Empty);

        // 面板是按「值 → TierOf → 称谓」的顺序取的，顺手确认这条链路对得上
        Check("+35 取到敬重称谓",
            InnFavor.StandingText(GuestFaction.Court, InnFavor.TierOf(35)), "赐了块匾");
        Check("−35 取到敌对称谓",
            InnFavor.StandingText(GuestFaction.Court, InnFavor.TierOf(-35)), "通缉中");
    }

    // ── 加权抽取 ───────────────────────────────────────

    private static void CheckPickIndex()
    {
        Check("空权重表返回 −1", InnFavor.PickIndex(new float[0], 0f), -1);
        Check("null 权重表返回 −1", InnFavor.PickIndex(null, 0f), -1);
        Check("全零权重返回 −1", InnFavor.PickIndex(new[] { 0f, 0f }, 0f), -1);

        Check("单项永远选中自己", InnFavor.PickIndex(new[] { 1f }, 0f), 0);
        Check("单项 roll 接近总和仍选中", InnFavor.PickIndex(new[] { 1f }, 0.999f), 0);

        float[] two = { 1f, 1f };
        Check("两项 roll=0 落第一项", InnFavor.PickIndex(two, 0f), 0);
        Check("两项 roll=0.99 落第一项", InnFavor.PickIndex(two, 0.99f), 0);
        Check("两项 roll=1.0 落第二项", InnFavor.PickIndex(two, 1f), 1);
        Check("两项 roll=1.99 落第二项", InnFavor.PickIndex(two, 1.99f), 1);

        // 权重 0 必须一次都抽不到 —— 这是「敌对势力不来」的落地保证，
        // 不能靠「roll 刚好没落进去」，所以要专门测 roll=0 这个最容易被浮点坑到的点
        Check("零权重被跳过", InnFavor.PickIndex(new[] { 0f, 1f }, 0f), 1);
        Check("零权重在中间也被跳过", InnFavor.PickIndex(new[] { 1f, 0f, 1f }, 1.5f), 2);

        // 冷淡 0.5 vs 友善 1.5：前 0.5 归冷淡，之后归友善
        float[] coldFriendly = { 0.5f, 1.5f };
        Check("0.4 落冷淡", InnFavor.PickIndex(coldFriendly, 0.4f), 0);
        Check("0.6 落友善", InnFavor.PickIndex(coldFriendly, 0.6f), 1);
        Check("1.99 落友善", InnFavor.PickIndex(coldFriendly, 1.99f), 1);

        // 统计：10000 次里敌对一次都不该出现，友善占比应接近 1.5/(1+1.5)
        float[] mixed = { 0f, 1f, 1.5f };
        int hostile = 0;
        int friendly = 0;
        for (int i = 0; i < 10000; i++)
        {
            int index = InnFavor.PickIndex(mixed, Random.value * 2.5f);
            if (index == 0)
            {
                hostile++;
            }
            else if (index == 2)
            {
                friendly++;
            }
        }

        Check("10000 次里敌对一次都没来", hostile, 0);
        CheckNear("友善占比约 60%", friendly / 10000f, 0.6f, 0.03f);
    }

    // ── 事件表（第 3 步）───────────────────────────────

    private static void CheckEventCatalog()
    {
        Check("事件表 8 条", FactionEventCatalog.Count, 8);

        for (int i = 0; i < FactionEventCatalog.Count; i++)
        {
            FactionEvent ev = FactionEventCatalog.At(i);
            Check($"第 {i} 条事件不为空", ev != null, true);
            if (ev == null)
            {
                continue;
            }

            Check($"{ev.id} 有 id", !string.IsNullOrEmpty(ev.id), true);
            Check($"{ev.id} 有标题", !string.IsNullOrEmpty(ev.title), true);
            Check($"{ev.id} 有说话人", !string.IsNullOrEmpty(ev.speaker), true);
            Check($"{ev.id} 有正文", !string.IsNullOrEmpty(ev.body), true);
            Check($"{ev.id} 至少两个选项", ev.OptionCount >= 2, true);

            // 没钱的玩家也得有路走 —— 不然弹窗会把人卡死（面板不给关）
            Check($"{ev.id} 至少一个免费选项", ev.HasFreeOption, true);

            // 事件级「对冲」：把所有选项的 delta 合起来，必须既有涨也有跌。
            // 单条选项不一定对冲（「收半价」两边都涨），这里只看整场有没有代价。
            bool anyUp = false;
            bool anyDown = false;
            bool[] touched = new bool[GuestFactionInfo.Count];

            for (int j = 0; j < ev.OptionCount; j++)
            {
                FactionEventOption option = ev.OptionAt(j);
                Check($"{ev.id} 选项 {j} 有名字", !string.IsNullOrEmpty(option.label), true);
                Check($"{ev.id} 选项 {j} 有味道句", !string.IsNullOrEmpty(option.hint), true);
                Check($"{ev.id} 选项 {j} 有后果文案", !string.IsNullOrEmpty(option.EffectText()), true);
                Check($"{ev.id} 选项 {j} 后果不是「无影响」", option.EffectText() == "无影响", false);

                for (int k = 0; k < option.DeltaCount; k++)
                {
                    FavorDelta delta = option.DeltaAt(k);
                    touched[(int)delta.faction] = true;

                    if (delta.amount > 0) anyUp = true;
                    if (delta.amount < 0) anyDown = true;
                    // 单条 ±15 是上限：写大了会一跳两档，好感就不是「慢慢选出来的」
                    Check($"{ev.id} 的 {delta.amount} 没超一档", Mathf.Abs(delta.amount) <= 15, true);
                }
            }

            Check($"{ev.id} 有涨有跌（不能全是好事）", anyUp && anyDown, true);

            int touchedCount = 0;
            for (int f = 0; f < touched.Length; f++)
            {
                if (touched[f]) touchedCount++;
            }

            Check($"{ev.id} 牵涉两股以上势力", touchedCount >= 2, true);
        }

        Check("查夜 3 个选项", FactionEventCatalog.Find(FactionEventCatalog.NightSearchId).OptionCount, 3);
        Check("书生 3 个选项", FactionEventCatalog.Find(FactionEventCatalog.ScholarDebtId).OptionCount, 3);
        Check("镖局 2 个选项", FactionEventCatalog.Find(FactionEventCatalog.ConvoyPassId).OptionCount, 2);
        Check("和尚 3 个选项", FactionEventCatalog.Find(FactionEventCatalog.MonkSermonId).OptionCount, 3);
        Check("刀客 3 个选项", FactionEventCatalog.Find(FactionEventCatalog.BladeWoundId).OptionCount, 3);
        Check("税吏 3 个选项", FactionEventCatalog.Find(FactionEventCatalog.TaxLevyId).OptionCount, 3);
        Check("山贼 3 个选项", FactionEventCatalog.Find(FactionEventCatalog.BanditLootId).OptionCount, 3);
        Check("义学 3 个选项", FactionEventCatalog.Find(FactionEventCatalog.CharitySchoolId).OptionCount, 3);

        // 八条不只是凑数：四股势力各要被 4 条事件压得住。
        // 只有 2 条能压某一派时，一局（可重复）也压不到「冷淡」，负向档位等于没上线。
        // 无门无派不参与（它不是势力，事件永远不该碰它）。
        for (int f = 0; f < GuestFactionInfo.Count; f++)
        {
            GuestFaction faction = (GuestFaction)f;
            if (!GuestFactionInfo.HasFaction(faction))
            {
                continue;
            }

            int pressing = 0;

            for (int i = 0; i < FactionEventCatalog.Count; i++)
            {
                FactionEvent ev = FactionEventCatalog.At(i);
                bool hasDown = false;

                for (int j = 0; j < ev.OptionCount; j++)
                {
                    if (ev.OptionAt(j).DeltaFor(faction) < 0)
                    {
                        hasDown = true;
                        break;
                    }
                }

                if (hasDown)
                {
                    pressing++;
                }
            }

            Check($"{GuestFactionInfo.DisplayName(faction)} 有 4 条事件能压", pressing, 4);
        }

        Check("按 id 找得到", FactionEventCatalog.Find(FactionEventCatalog.ConvoyPassId) != null, true);
        Check("未知 id 找不到", FactionEventCatalog.Find("nope"), null);
        Check("空 id 找不到", FactionEventCatalog.Find(string.Empty), null);
        Check("null id 找不到", FactionEventCatalog.Find(null), null);
        Check("越界下标返回 null", FactionEventCatalog.At(99), null);

        // 查夜：配合搜查 = 朝廷 +10 / 邪派 −10；打点 = 花钱不动好感
        FactionEvent night = FactionEventCatalog.Find(FactionEventCatalog.NightSearchId);
        FactionEventOption cooperate = night.OptionAt(0);
        Check("查夜配合：朝廷 +10", cooperate.DeltaFor(GuestFaction.Court), 10);
        Check("查夜配合：邪派 −10", cooperate.DeltaFor(GuestFaction.Evil), -10);
        Check("查夜配合：不动正派", cooperate.DeltaFor(GuestFaction.Orthodox), 0);
        Check("查夜配合不花钱", cooperate.CostsSilver, false);

        FactionEventOption bribe = night.OptionAt(2);
        Check("打点要 30 两", bribe.silverCost, FactionEventCatalog.BribeCost);
        Check("打点声誉 −3", bribe.reputation, -3);
        Check("打点不动朝廷", bribe.DeltaFor(GuestFaction.Court), 0);
        Check("打点后果写清银两", bribe.EffectText().Contains("银两 -30"), true);
        Check("打点后果写清声誉", bribe.EffectText().Contains("声誉 -3"), true);
        Check("打点后果不提势力", bribe.EffectText().Contains("朝廷"), false);

        // 精确比一次：拼接用 += 加 Append 会把前面那截再抄一遍
        // （开工时确实踩过，输出成「朝廷 +10朝廷 +10　邪派 -10」）
        Check("配合的后果文案", cooperate.EffectText(), "朝廷 +10　邪派 -10");
        Check("打点的后果文案", bribe.EffectText(), "声誉 -3　银两 -30");
    }

    // ── 事件的触发与冷却 ───────────────────────────────

    private static void CheckEventBook()
    {
        FactionEventBook book = new FactionEventBook();
        Check("新局今天可演 8 条", book.AvailableCount(1), 8);
        Check("新局见识 0 条", book.SeenCount, 0);
        Check("新局什么都没演过", book.HasSeen(FactionEventCatalog.NightSearchId), false);
        Check("新局不在冷却", book.IsCooling(FactionEventCatalog.NightSearchId, 1), false);

        // 触发率边界：0.4999 该出、0.5 不该出（写成 < 而不是 <=）
        Check("roll 0.49 出事件", book.Pick(0.49f, 0f, 1) != null, true);
        Check("roll 0.5 不出事件", book.Pick(0.5f, 0f, 1), null);
        Check("roll 0.99 不出事件", book.Pick(0.99f, 0f, 1), null);

        // pickRoll 决定是哪一条：0 = 第一条能演的，接近 1 = 最后一条
        FactionEvent first = book.Pick(0f, 0f, 1);
        Check("pickRoll 0 拿第一条", first.id, FactionEventCatalog.At(0).id);
        FactionEvent last = book.Pick(0f, 0.999f, 1);
        Check("pickRoll 接近 1 拿最后一条", last.id, FactionEventCatalog.At(FactionEventCatalog.Count - 1).id);

        // ── 冷却窗口（CooldownDays = 3）──
        Check("记第 1 天", book.MarkSeen(FactionEventCatalog.NightSearchId, 1), true);
        Check("记完见识 1 条", book.SeenCount, 1);
        Check("记完 HasSeen", book.HasSeen(FactionEventCatalog.NightSearchId), true);
        Check("第 2 天还在冷却", book.IsCooling(FactionEventCatalog.NightSearchId, 2), true);
        Check("第 3 天还在冷却", book.IsCooling(FactionEventCatalog.NightSearchId, 3), true);
        Check("第 4 天出冷却", book.IsCooling(FactionEventCatalog.NightSearchId, 4), false);
        Check("冷却里可演数少一条", book.AvailableCount(2), 7);
        Check("出冷却后回到 8 条", book.AvailableCount(4), 8);

        // 冷却期抽不到它：pickRoll 0 应该落到下一条
        Check("冷却期 pickRoll 0 跳过它", book.Pick(0f, 0f, 2).id, FactionEventCatalog.At(1).id);
        Check("冷却期 pickRoll 1 也跳过它",
            book.Pick(0f, 0.999f, 2).id, FactionEventCatalog.At(FactionEventCatalog.Count - 1).id);

        // 冷却过了再演一次：算重复，不增计数 —— 这是「可重复」的核心
        Check("第 5 天再演一次", book.MarkSeen(FactionEventCatalog.NightSearchId, 5), true);
        Check("重复演不增计数", book.SeenCount, 1);
        Check("重复演后冷却重新计时", book.IsCooling(FactionEventCatalog.NightSearchId, 7), true);

        // 天数倒退写不进：读档后手改天数不该把冷却反过来拉长
        Check("天数倒退写不进", book.MarkSeen(FactionEventCatalog.NightSearchId, 3), false);

        // 脏 id（手改存档 / 删过事件）一律挡在入口
        Check("脏 id 记不进", book.MarkSeen("no_such_event", 6), false);
        Check("空 id 记不进", book.MarkSeen(string.Empty, 6), false);
        Check("null id 记不进", book.MarkSeen(null, 6), false);
        Check("脏 id 没污染计数", book.SeenCount, 1);

        // 八条同时进冷却 → 当天抽不出；隔满 3 天全部回来
        for (int i = 0; i < FactionEventCatalog.Count; i++)
        {
            book.MarkSeen(FactionEventCatalog.At(i).id, 10);
        }

        Check("全冷却可演 0 条", book.AvailableCount(11), 0);
        Check("全冷却不再触发", book.Pick(0f, 0f, 11), null);
        Check("第 13 天全部回来", book.AvailableCount(13), 8);

        book.Reset();
        Check("F8 后可演 8 条", book.AvailableCount(1), 8);
        Check("F8 后见识 0 条", book.SeenCount, 0);

        // 存档往返：导出「id:天数」，按 id 排序
        FactionEventBook export = new FactionEventBook();
        export.MarkSeen(FactionEventCatalog.NightSearchId, 7);
        export.MarkSeen(FactionEventCatalog.ConvoyPassId, 3);

        List<string> saved = new List<string>();
        export.Export(saved);
        Check("导出 2 条", saved.Count, 2);
        // 排序是给存档 diff 用的：字典顺序不稳定，不排序每次写盘的顺序都可能不同
        Check("导出带天数并按字典序", string.Join(",", saved),
            $"{FactionEventCatalog.ConvoyPassId}:3,{FactionEventCatalog.NightSearchId}:7");

        FactionEventBook import = new FactionEventBook();
        import.Import(saved);
        Check("导入 2 条", import.SeenCount, 2);
        Check("导入保留了天数（第 9 天仍冷却）", import.IsCooling(FactionEventCatalog.NightSearchId, 9), true);
        Check("导入保留了天数（第 10 天出冷却）", import.IsCooling(FactionEventCatalog.NightSearchId, 10), false);

        // version 5 的旧档只存裸 id：当成「很久以前演过」，升档不该白送三天冷却
        FactionEventBook legacy = new FactionEventBook();
        legacy.Import(new[] { FactionEventCatalog.NightSearchId, "bogus", FactionEventCatalog.NightSearchId });
        Check("旧档裸 id 认得出", legacy.SeenCount, 1);
        Check("旧档裸 id 立即可再演", legacy.IsCooling(FactionEventCatalog.NightSearchId, 1), false);
        Check("旧档脏 id 不占坑", legacy.HasSeen("bogus"), false);

        legacy.Import(null);
        Check("导入 null 等于清空", legacy.SeenCount, 0);
    }

    // ── 事件的数值结算 ─────────────────────────────────

    private static void CheckEventEffect()
    {
        // 模拟 InnDirector.TryResolveFactionEvent 的数值部分：逐条 delta 加进去
        FactionEvent night = FactionEventCatalog.Find(FactionEventCatalog.NightSearchId);

        InnFavor favor = new InnFavor();
        Apply(favor, night.OptionAt(0));
        Check("查夜配合后朝廷 10", favor.Get(GuestFaction.Court), 10);
        Check("查夜配合后邪派 −10", favor.Get(GuestFaction.Evil), -10);
        Check("查夜配合后正派不动", favor.Get(GuestFaction.Orthodox), 0);
        Check("查夜配合后商帮不动", favor.Get(GuestFaction.Guild), 0);

        // 三股势力各走一条，验证事件之间互不串味
        InnFavor other = new InnFavor();
        Apply(other, FactionEventCatalog.Find(FactionEventCatalog.ConvoyPassId).OptionAt(0));
        Check("借道后商帮 12", other.Get(GuestFaction.Guild), 12);
        Check("借道后邪派 −8", other.Get(GuestFaction.Evil), -8);

        Apply(other, FactionEventCatalog.Find(FactionEventCatalog.MonkSermonId).OptionAt(0));
        Check("讲经后正派 12", other.Get(GuestFaction.Orthodox), 12);
        Check("讲经后朝廷 −6", other.Get(GuestFaction.Court), -6);
        Check("讲经不影响商帮", other.Get(GuestFaction.Guild), 12);

        // 同一条事件反复选同一项会一路走到 ±50 封顶 —— 事件不该能突破上限
        InnFavor repeated = new InnFavor();
        for (int i = 0; i < 5; i++)
        {
            Apply(repeated, night.OptionAt(0));
        }

        Check("五次配合后朝廷钳到 50", repeated.Get(GuestFaction.Court), 50);
        Check("五次配合后邪派钳到 −50", repeated.Get(GuestFaction.Evil), -50);
        Check("邪派敌对后不来客", repeated.IsHostile(GuestFaction.Evil), true);

        // 打点：不动好感、只花银两与声誉（结算逻辑在 InnDirector，这里只验数据面）
        InnFavor untouched = new InnFavor();
        Apply(untouched, night.OptionAt(2));
        for (int i = 0; i < InnFavor.Factions.Length; i++)
        {
            Check($"打点不动 {GuestFactionInfo.DisplayName(InnFavor.Factions[i])}",
                untouched.Get(InnFavor.Factions[i]), 0);
        }
    }

    private static void Apply(InnFavor favor, FactionEventOption option)
    {
        for (int i = 0; i < option.DeltaCount; i++)
        {
            FavorDelta delta = option.DeltaAt(i);
            favor.Add(delta.faction, delta.amount);
        }
    }

    // ── 辅助 ───────────────────────────────────────────

    private static bool Contains(GuestFaction[] array, GuestFaction target)
    {
        for (int i = 0; i < array.Length; i++)
        {
            if (array[i] == target)
            {
                return true;
            }
        }

        return false;
    }

    private static void Check(string label, object actual, object expected)
    {
        if (Equals(actual, expected))
        {
            passed++;
            return;
        }

        failures.Add($"{label}：期望 {expected}，实际 {actual}");
    }

    private static void CheckNear(string label, float actual, float expected, float tolerance = 0.0001f)
    {
        if (Mathf.Abs(actual - expected) < tolerance)
        {
            passed++;
            return;
        }

        failures.Add($"{label}：期望 {expected}，实际 {actual}");
    }
}
