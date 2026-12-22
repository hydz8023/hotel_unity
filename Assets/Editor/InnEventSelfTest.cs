using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 经营事件与正邪秤自检（第 17 周第 3/4 步）。菜单 Tools/客栈/自检 江湖事件。
/// 钉死三条：每条事件都有免费出口、每条选项都有代价、冷却与难度偏好都能纯函数复现。
/// </summary>
public static class InnEventSelfTest
{
    [MenuItem("Tools/客栈/自检 江湖事件")]
    public static void Run()
    {
        int passed = 0;
        List<string> failures = new List<string>();

        void Check(string label, object actual, object expected)
        {
            if (Equals(actual, expected)) { passed++; return; }
            failures.Add($"{label}：期望 {expected}，实际 {actual}");
        }

        void CheckNear(string label, float actual, float expected)
        {
            if (Mathf.Abs(actual - expected) < 0.005f) { passed++; return; }
            failures.Add($"{label}：期望 {expected:0.###}，实际 {actual:0.###}");
        }

        // ── 1. 十三条事件（第 20 周补三条竞争事件），id 不重 ──
        Check("事件总数", InnEventCatalog.Count, 13);
        Check("黑店事件在表里", InnEventCatalog.Exists(InnEventCatalog.BlackInnOpenId), true);
        Check("撞见抄菜事件在表里", InnEventCatalog.Exists(InnEventCatalog.StolenDishSightedId), true);
        Check("夜间动静事件在表里", InnEventCatalog.Exists(InnEventCatalog.NightLanternId), true);
        HashSet<string> ids = new HashSet<string>();
        for (int i = 0; i < InnEventCatalog.Count; i++)
        {
            InnEvent ev = InnEventCatalog.At(i);
            Check($"第 {i} 条非空", ev != null, true);
            if (ev == null) continue;
            Check($"id 不重 {ev.id}", ids.Add(ev.id), true);
            Check($"展示层非空 {ev.id}", ev.view != null, true);
            Check($"免费出口 {ev.id}", ev.view.HasFreeOption, true);
            Check($"至少有 2 个选项 {ev.id}", ev.view.OptionCount >= 2, true);

            // 每个选项都得有代价或收获：全 0 的选项点了等于没选，纯浪费一次弹窗
            for (int o = 0; o < ev.view.OptionCount; o++)
            {
                FactionEventOption option = ev.view.OptionAt(o);
                bool meaningful = option.silverCost > 0 || option.silverGain > 0
                    || option.reputation != 0 || option.alignment != 0
                    || option.DeltaCount > 0;
                Check($"{ev.id} 选项 {o} 有后果", meaningful, true);
            }
        }

        // ── 2. 踢馆是唯一带特殊判定的事件 ──
        InnEvent challenge = InnEventCatalog.Find(InnEventCatalog.ChallengeId);
        Check("踢馆存在", challenge != null, true);
        Check("踢馆效果", challenge.effect, InnEventEffect.Challenge);
        Check("赢钱 > 0", challenge.winSilver > 0, true);
        Check("输钱 > 0", challenge.loseSilver > 0, true);
        int special = 0;
        for (int i = 0; i < InnEventCatalog.Count; i++)
        {
            if (InnEventCatalog.At(i).effect != InnEventEffect.None) special++;
        }
        Check("只有一条特殊事件", special, 1);
        Check("护院空手拦不住", InnGuard.CanIntercept(true, 0), false);
        Check("护院有兵器拦得住", InnGuard.CanIntercept(true, 1), true);
        Check("没护院拦不住", InnGuard.CanIntercept(false, 3), false);
        Check("在岗缺兵器状态写明", InnGuard.StatusText(true, 0).Contains("缺兵器"), true);

        // ── 3. 后果文案把「花」和「赚」分开写 ──
        FactionEventOption both = new FactionEventOption("试", "试", 30, -2)
            .WithOutcome(50, -5);
        Check("显示赚的钱", both.EffectText().Contains("银两 +50"), true);
        Check("显示花的钱", both.EffectText().Contains("银两 -30"), true);
        Check("显示正邪", both.EffectText().Contains("正邪 -5"), true);
        Check("WithOutcome 不改原对象", new FactionEventOption("试", "试", 30, -2).silverGain, 0);

        // ── 4. 冷却：同一条至少隔 4 天 ──
        InnEventBook book = new InnEventBook();
        Check("开局都能演", book.IsCooling(InnEventCatalog.ChallengeId, 1), false);
        Check("记一次", book.MarkSeen(InnEventCatalog.ChallengeId, 1), true);
        Check("第 2 天冷却", book.IsCooling(InnEventCatalog.ChallengeId, 2), true);
        Check("第 4 天冷却", book.IsCooling(InnEventCatalog.ChallengeId, 4), true);
        Check("第 5 天可再演", book.IsCooling(InnEventCatalog.ChallengeId, 5), false);
        Check("脏 id 不入库", book.MarkSeen("not_an_event", 1), false);

        List<string> exported = new List<string>();
        book.Export(exported);
        Check("导出一条", exported.Count, 1);
        Check("导出格式", exported[0], "challenge:1");
        InnEventBook restored = new InnEventBook();
        restored.Import(exported);
        Check("导入后仍冷却", restored.IsCooling(InnEventCatalog.ChallengeId, 3), true);
        // Import 是整表替换：脏条目被丢弃，不影响同一批里的合法条目
        restored.Import(new[] { InnEventCatalog.ChallengeId + ":1", "unknown:1", "not_an_event" });
        Check("坏数据不污染", restored.IsCooling(InnEventCatalog.ChallengeId, 2), true);

        // ── 5. 难度：事件率与负面占比 ──
        InnDifficultyTier easy = InnDifficultyTable.Get(InnDifficultyLevel.Leisure);
        InnDifficultyTier hard = InnDifficultyTable.Get(InnDifficultyLevel.Hard);
        CheckNear("闲云事件率", InnDifficultyTable.Chance(InnEventBook.TriggerChance, easy), 0.315f);
        CheckNear("龙门事件率", InnDifficultyTable.Chance(InnEventBook.TriggerChance, hard), 0.585f);

        // 用 2000 次固定 roll 统计「抽到的是不是负面事件」：龙门应明显更多
        CountKinds(InnDifficultyLevel.Leisure, out int easyBad, out int easyGood);
        CountKinds(InnDifficultyLevel.Hard, out int hardBad, out int hardGood);
        Check("龙门负面明显更多", hardBad > easyBad, true);
        Check("闲云奖励明显更多", easyGood > hardGood, true);

        // ── 6. 正邪秤 ──
        InnAlignment a = new InnAlignment();
        Check("开局不站队", a.Tier, InnAlignmentTier.Neutral);
        Check("加 40 成侠义", a.Add(40), 40);
        Check("侠义档", a.Tier, InnAlignmentTier.Just);
        // Add 返回的是「实际改动量」，不是新值 —— 顶到边界时两者不一样，别混。
        Check("改回邪道", a.Add(-80), -80);
        Check("邪道档", a.Tier, InnAlignmentTier.Wicked);
        // Add 返回实际改动量：从 −40 加 500 只到 +100，实际改动 +140
        Check("上限夹住", a.Add(500), 140);
        Check("上限值", a.Value, 100);
        Check("下限夹住", a.Add(-500), -200);
        Check("下限值", a.Value, -100);
        CheckNear("侠义偏正派", InnAlignment.WeightMultiplier(GuestFaction.Orthodox, InnAlignmentTier.Just), 1.2f);
        CheckNear("侠义远邪派", InnAlignment.WeightMultiplier(GuestFaction.Evil, InnAlignmentTier.Just), 0.8f);
        CheckNear("朝廷不受正邪影响", InnAlignment.WeightMultiplier(GuestFaction.Court, InnAlignmentTier.Wicked), 1f);
        CheckNear("商帮不受正邪影响", InnAlignment.WeightMultiplier(GuestFaction.Guild, InnAlignmentTier.Just), 1f);
        CheckNear("无门无派不受影响", InnAlignment.WeightMultiplier(GuestFaction.None, InnAlignmentTier.Wicked), 1f);
        a.Set(999);
        Check("读档脏值夹住", a.Value, InnAlignment.Max);
        a.Reset();
        Check("F8 归零", a.Value, 0);

        if (failures.Count > 0)
        {
            Debug.LogError($"[自检 江湖事件] {passed} 通过，{failures.Count} 失败：\n" + string.Join("\n", failures));
        }
        else
        {
            Debug.Log($"[自检 江湖事件] {passed} 条断言全部通过");
        }
    }

    private static void CountKinds(InnDifficultyLevel level, out int bad, out int good)
    {
        bad = 0;
        good = 0;
        InnEventBook book = new InnEventBook();
        InnDifficultyTier tier = InnDifficultyTable.Get(level);
        for (int i = 0; i < 2000; i++)
        {
            // 触发 roll 固定 0（一定出事），抽取 roll 用确定的等距点覆盖整个区间
            InnEvent ev = book.Pick(0f, (i + 0.5f) / 2000f, 1, tier);
            if (ev == null) continue;
            if (ev.kind == InnEventKind.Bad) bad++;
            if (ev.kind == InnEventKind.Good) good++;
        }
    }
}
