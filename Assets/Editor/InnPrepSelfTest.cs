using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 准备 / 开门 / 打烊自检（Phase 3）。菜单 Tools/客栈/自检 准备与开门。
/// 钉死四件事：
/// 1) 阶段流转规则（Prep→Open→Settle→Night→Prep）与「Prep 不放客 / 不抽事件」；
/// 2) 营业中主动打烊不额外罚声誉（EarlyCloseRepPenalty = 0）与确认文案；
/// 3) 准备行预估（InnDayForecast）与 OpenDay 结算同一套公式（本镇客流、对街分流、工钱、备料）；
/// 4) 预估函数是只读纯函数：反复调用不改对手 carry 池、同参同果。
/// </summary>
public static class InnPrepSelfTest
{
    [MenuItem("Tools/客栈/自检 准备与开门")]
    public static void Run()
    {
        int passed = 0;
        List<string> failures = new List<string>();

        void Check(string label, object actual, object expected)
        {
            if (Equals(actual, expected)) { passed++; return; }
            failures.Add($"{label}：期望 {expected}，实际 {actual}");
        }

        // ── 1. 阶段枚举与流转规则 ──
        Check("初始阶段是 Prep", InnDayFlow.InitialPhase, InnDayPhase.Prep);
        Check("阶段总数 4", InnDayFlow.PhaseCount, 4);
        Check("Prep 的下一站是 Open", InnDayFlow.Next(InnDayPhase.Prep), InnDayPhase.Open);
        Check("Open 的下一站是 Settle", InnDayFlow.Next(InnDayPhase.Open), InnDayPhase.Settle);
        Check("Settle 的下一站是 Night", InnDayFlow.Next(InnDayPhase.Settle), InnDayPhase.Night);
        Check("Night 的下一站回到 Prep", InnDayFlow.Next(InnDayPhase.Night), InnDayPhase.Prep);

        InnDayPhase loopPhase = InnDayFlow.InitialPhase;
        for (int i = 0; i < InnDayFlow.PhaseCount; i++)
        {
            loopPhase = InnDayFlow.Next(loopPhase);
        }
        Check("走 4 步回到 Prep（新的一天）", loopPhase, InnDayPhase.Prep);

        // Prep 不放客、不抽事件、能开门不能打烊
        Check("Prep 不放客", InnDayFlow.CanSpawnGuests(InnDayPhase.Prep), false);
        Check("Open 才放客", InnDayFlow.CanSpawnGuests(InnDayPhase.Open), true);
        Check("Settle 不放客", InnDayFlow.CanSpawnGuests(InnDayPhase.Settle), false);
        Check("Night 不放客", InnDayFlow.CanSpawnGuests(InnDayPhase.Night), false);

        Check("Prep 不抽事件", InnDayFlow.CanRaiseEvent(InnDayPhase.Prep), false);
        Check("Open 才抽事件", InnDayFlow.CanRaiseEvent(InnDayPhase.Open), true);
        Check("Settle 不抽事件", InnDayFlow.CanRaiseEvent(InnDayPhase.Settle), false);
        Check("Night 不抽事件", InnDayFlow.CanRaiseEvent(InnDayPhase.Night), false);

        Check("Prep 能开门", InnDayFlow.CanOpen(InnDayPhase.Prep), true);
        Check("Open 不能再开一次", InnDayFlow.CanOpen(InnDayPhase.Open), false);
        Check("Settle 不能开门", InnDayFlow.CanOpen(InnDayPhase.Settle), false);
        Check("Night 不能开门", InnDayFlow.CanOpen(InnDayPhase.Night), false);

        Check("Prep 不能打烊", InnDayFlow.CanCloseEarly(InnDayPhase.Prep), false);
        Check("Open 能主动打烊", InnDayFlow.CanCloseEarly(InnDayPhase.Open), true);
        Check("Settle 不能再打烊", InnDayFlow.CanCloseEarly(InnDayPhase.Settle), false);
        Check("Night 不能打烊", InnDayFlow.CanCloseEarly(InnDayPhase.Night), false);

        Check("只有 Night 能做夜间行动", InnDayFlow.CanUseNightActions(InnDayPhase.Night), true);
        Check("Prep 不能做夜间行动", InnDayFlow.CanUseNightActions(InnDayPhase.Prep), false);
        Check("Open 不能做夜间行动", InnDayFlow.CanUseNightActions(InnDayPhase.Open), false);
        Check("Settle 不能做夜间行动", InnDayFlow.CanUseNightActions(InnDayPhase.Settle), false);

        // HUD 大按钮：Prep/Open 可点，Settle/Night 不可点
        Check("Prep 大按钮可点", InnDayFlow.CanToggleBusiness(InnDayPhase.Prep), true);
        Check("Open 大按钮可点", InnDayFlow.CanToggleBusiness(InnDayPhase.Open), true);
        Check("Settle 大按钮不可点", InnDayFlow.CanToggleBusiness(InnDayPhase.Settle), false);
        Check("Night 大按钮不可点", InnDayFlow.CanToggleBusiness(InnDayPhase.Night), false);

        // 文案
        Check("Prep 按钮文案", InnDayFlow.ActionLabel(InnDayPhase.Prep), "开门营业");
        Check("Open 按钮文案", InnDayFlow.ActionLabel(InnDayPhase.Open), "打烊");
        Check("Settle 没有按钮文案", InnDayFlow.ActionLabel(InnDayPhase.Settle), string.Empty);
        Check("Night 没有按钮文案", InnDayFlow.ActionLabel(InnDayPhase.Night), string.Empty);

        HashSet<string> labels = new HashSet<string>();
        for (int i = 0; i < InnDayFlow.PhaseCount; i++)
        {
            string label = InnDayFlow.Label((InnDayPhase)i);
            Check($"阶段 {(InnDayPhase)i} 有阶段名", string.IsNullOrEmpty(label), false);
            labels.Add(label);
        }
        Check("四个阶段名互不相同", labels.Count, 4);
        Check("Prep 阶段名是准备中", InnDayFlow.Label(InnDayPhase.Prep), "准备中");
        Check("Open 阶段名是营业中", InnDayFlow.Label(InnDayPhase.Open), "营业中");

        // ── 2. 主动打烊：不罚声誉 + 确认文案 ──
        Check("主动打烊不额外扣声誉", InnDayFlow.EarlyCloseRepPenalty, 0);

        string both = InnDayFlow.CloseConfirmText(2, 1);
        Check("确认文案写在店人数", both.Contains("2 位"), true);
        Check("确认文案写厨房压单", both.Contains("1 单"), true);
        Check("确认文案说明不额外扣声誉", both.Contains("不额外扣声誉"), true);
        Check("确认文案以确认收尾", both.EndsWith("确认？"), true);

        string guestsOnly = InnDayFlow.CloseConfirmText(3, 0);
        Check("只有客人时写 3 位", guestsOnly.Contains("3 位"), true);
        Check("只有客人时不提厨房", guestsOnly.Contains("厨房"), false);

        string kitchenOnly = InnDayFlow.CloseConfirmText(0, 4);
        Check("只有压单时写 4 单", kitchenOnly.Contains("4 单"), true);
        Check("只有压单时不提在店客人", kitchenOnly.Contains("客人在店"), false);

        Check("都在忙也照样问一句", InnDayFlow.CloseConfirmText(0, 0), "现在打烊？");
        Check("负数按 0 处理", InnDayFlow.CloseConfirmText(-3, -1), "现在打烊？");

        // ── 3. 对街分流预估：与 InnRivals.TakeGuests 同口径、只读不改 carry ──
        List<InnRival> none = new List<InnRival>();
        Check("没有对手时不分流", InnDayForecast.EstimateRivalsTake(8, 50f, none), 0);
        Check("对手列表为空时不分流", InnDayForecast.EstimateRivalsTake(8, 50f, null), 0);
        Check("客流 0 时不分流", InnDayForecast.EstimateRivalsTake(0, 50f, InnRivals.CreateDefault().All), 0);
        Check("客流 1 时至少留 1 位", InnDayForecast.EstimateRivalsTake(1, 0f, InnRivals.CreateDefault().All), 0);

        // 默认三家 vs 玩家声誉 50、本镇 8 位：
        // 悦来 14% → 1；醉仙楼 6% → 0；黑风 4% → 0
        InnRivals rivals = InnRivals.CreateDefault();
        Check("默认三家声誉 50 / 8 位：预计分走 1 位",
            InnDayForecast.EstimateRivalsTake(8, 50f, rivals.All), 1);

        // 只读：反复调用不改对手的 carry 池
        float carry0 = rivals.All[0].Carry;
        float carry1 = rivals.All[1].Carry;
        float carry2 = rivals.All[2].Carry;
        for (int i = 0; i < 5; i++)
        {
            InnDayForecast.EstimateRivalsTake(8, 50f, rivals.All);
        }
        Check("预估不动悦来 carry", rivals.All[0].Carry, carry0);
        Check("预估不动醉仙楼 carry", rivals.All[1].Carry, carry1);
        Check("预估不动黑风栈 carry", rivals.All[2].Carry, carry2);
        Check("预估结果稳定（同参同果）", InnDayForecast.EstimateRivalsTake(8, 50f, rivals.All), 1);

        // 声誉越高被抢越少；声誉崩盘时最多只留 1 位给玩家
        int takeHigh = InnDayForecast.EstimateRivalsTake(8, 90f, rivals.All);
        int takeLow = InnDayForecast.EstimateRivalsTake(8, 0f, rivals.All);
        Check("声誉 90 时一位抢不走", takeHigh, 0);
        Check("声誉 0 时抢得更凶", takeLow > takeHigh, true);
        Check("最多分走 townFlow-1 位（至少留 1 位）", takeLow <= 7, true);

        // 已关门的对手不分客
        InnRivals retiredRivals = new InnRivals(new InnRival("关门栈", 5f, 1f, 0.5f, 0.01f));
        Check("已关门对手不分客", InnDayForecast.EstimateRivalsTake(20, 50f, retiredRivals.All), 0);

        // ── 4. 预估函数 Compute：客流区间 / 工钱 / 备料 / 确定性 ──
        InnDayForecastInput input = new InnDayForecastInput
        {
            day = 1,
            guestsPerDayMin = 6,
            guestsPerDayMax = 8,
            expandBonus = 0,
            rankBonus = 0,
            dishFlowBonus = 0,
            forecastGuestDelta = 0,
            storytellerScholars = 0,
            playerReputation = 50f,
            rivals = rivals.All,
            waiter = false,
            cook = false,
            steward = false,
            storyteller = false,
            guard = false,
            payrollRates = new InnPayrollRates(10, 3, 12, 4, 15, 5, 18, 3, 14, 2),
            restockCost = 12
        };

        InnDayForecastResult r = InnDayForecast.Compute(input);
        Check("默认：本镇下限 6", r.townMin, 6);
        Check("默认：本镇上限 8", r.townMax, 8);
        Check("默认：对街最多分 1", r.rivalTakeMax, 1);
        Check("默认：对街最少分 0", r.rivalTakeMin, 0);
        Check("默认：能接的下限 = 6 − 1 = 5", r.guestsMin, 5);
        Check("默认：能接的上限 = 8 − 0 = 8", r.guestsMax, 8);
        Check("没人干活时工钱 0", r.wageCost, 0);
        Check("备料预估原样带出", r.restockCost, 12);
        Check("固定支出 = 工钱 + 备料", r.FixedCost, 12);

        InnDayForecastResult rAgain = InnDayForecast.Compute(input);
        Check("同参同果：townMin 一致", rAgain.townMin, r.townMin);
        Check("同参同果：guestsMax 一致", rAgain.guestsMax, r.guestsMax);
        Check("同参同果：固定支出一致", rAgain.FixedCost, r.FixedCost);

        // 加成叠进本镇客流：扩建 + 等级 + 排行并列相加
        input.expandBonus = 2;
        input.rankBonus = 1;
        input.dishFlowBonus = 1;
        InnDayForecastResult rBonus = InnDayForecast.Compute(input);
        Check("三项加成加在下限上（6+2+1+1=10）", rBonus.townMin, 10);
        Check("三项加成加在上限上（8+2+1+1=12）", rBonus.townMax, 12);
        Check("加成后能接的下限也上移（10 − 1 = 9）", rBonus.guestsMin, 9);
        Check("加成后能接的上限也上移（12 − 1 = 11）", rBonus.guestsMax, 11);

        // 今日变数（节日 +2 / 淡日 −2）直接改本镇客流，下限仍保 1 位
        input.expandBonus = 0;
        input.rankBonus = 0;
        input.dishFlowBonus = 0;
        input.forecastGuestDelta = 2;
        InnDayForecastResult rFestival = InnDayForecast.Compute(input);
        Check("节日客流 +2（下限 8）", rFestival.townMin, 8);
        Check("节日客流 +2（上限 10）", rFestival.townMax, 10);

        input.forecastGuestDelta = -2;
        InnDayForecastResult rQuiet = InnDayForecast.Compute(input);
        Check("淡日客流 −2（下限 4）", rQuiet.townMin, 4);
        Check("淡日客流 −2（上限 6）", rQuiet.townMax, 6);

        InnDayForecastInput tiny = input;
        tiny.guestsPerDayMin = 1;
        tiny.guestsPerDayMax = 1;
        tiny.forecastGuestDelta = -2;
        tiny.rivals = null;
        InnDayForecastResult rTiny = InnDayForecast.Compute(tiny);
        Check("客流下限保底 1 位", rTiny.townMin, 1);
        Check("保底时玩家也至少能接 1 位", rTiny.guestsMin, 1);
        Check("保底时上限也不低于下限", rTiny.guestsMax >= rTiny.guestsMin, true);

        // 说书人增量：接在分流之后加到区间两端
        input.forecastGuestDelta = 0;
        input.storytellerScholars = 2;
        InnDayForecastResult rScholar = InnDayForecast.Compute(input);
        Check("说书人 +2 加到下限（5+2=7）", rScholar.guestsMin, 7);
        Check("说书人 +2 加到上限（8+2=10）", rScholar.guestsMax, 10);
        input.storytellerScholars = 0;

        // 工钱：在岗岗位 × 费率
        input.waiter = true;
        input.cook = true;
        input.steward = false;
        input.storyteller = false;
        input.guard = false;
        InnDayForecastResult rWage = InnDayForecast.Compute(input);
        Check("跑堂 + 厨子工钱 = 3 + 4 = 7", rWage.wageCost, 7);
        Check("固定支出含工钱 7 + 备料 12 = 19", rWage.FixedCost, 19);

        input.steward = true;
        input.storyteller = true;
        input.guard = true;
        InnDayForecastResult rWageAll = InnDayForecast.Compute(input);
        Check("五岗全雇工钱 = 3+4+5+3+2 = 17", rWageAll.wageCost, 17);

        // 难度倍率：用同一个 WithWageMultiplier 放大后的费率，预估随之变大
        input.waiter = true;
        input.cook = false;
        input.steward = false;
        input.storyteller = false;
        input.guard = false;
        int baseWaiterWage = InnPayroll.TotalWage(true, false, false, input.payrollRates);
        InnPayrollRates hardRates = InnPayroll.WithWageMultiplier(input.payrollRates, 2f);
        input.payrollRates = hardRates;
        InnDayForecastResult rHard = InnDayForecast.Compute(input);
        Check("工钱随费率倍率放大（3 × 2 = 6）", rHard.wageCost, InnPayroll.TotalWage(true, false, false, hardRates));
        Check("同岗位下高难度工钱 > 基准工钱", rHard.wageCost > baseWaiterWage, true);

        // 备料为负时按 0 处理
        input.restockCost = -5;
        InnDayForecastResult rNoStock = InnDayForecast.Compute(input);
        Check("备料负数按 0 处理", rNoStock.restockCost, 0);
        input.restockCost = 12;

        // 备料预估与库存同口径：新库存的 RestockCost 直接喂进 Compute
        InnInventory inventory = new InnInventory();
        int restock = inventory.RestockCost();
        Check("新库存备料成本 > 0", restock > 0, true);
        input.restockCost = restock;
        Check("备料额与库存口径一致", InnDayForecast.Compute(input).restockCost, restock);

        // ── 5. 文案 ──
        string desc = InnDayForecast.Describe(r, "桂花糕");
        Check("预估行写预计来客", desc.Contains("今日预计来客"), true);
        Check("预估行写本镇客流", desc.Contains("本镇 6–8"), true);
        Check("预估行写对街约分", desc.Contains("对街约分 0–1"), true);
        Check("预估行写工钱", desc.Contains("工钱 0"), true);
        Check("预估行写备料约", desc.Contains("备料约 12"), true);
        Check("预估行写时令菜", desc.Contains("时令菜：桂花糕"), true);

        string descNoSeason = InnDayForecast.Describe(r, string.Empty);
        Check("没时令菜时不写时令菜", descNoSeason.Contains("时令菜"), false);
        Check("没有对手分流时不写对街约分",
            InnDayForecast.Describe(rTiny, null).Contains("对街约分"), false);

        string openLine = InnDayForecast.DescribeOpen(3, 7, 2, 1);
        Check("营业进度行写已到/目标", openLine.Contains("已到 3/7"), true);
        Check("营业进度行写在店", openLine.Contains("在店 2"), true);
        Check("营业进度行写厨房压单", openLine.Contains("厨房压着 1 单"), true);

        string openPlain = InnDayForecast.DescribeOpen(0, 5, 0, 0);
        Check("刚开门时只写已到/目标", openPlain.Contains("已到 0/5"), true);
        Check("没人没单时不写在店", openPlain.Contains("在店"), false);
        Check("没人没单时不写厨房", openPlain.Contains("厨房"), false);

        if (failures.Count > 0)
        {
            Debug.LogError($"[自检 准备与开门] {passed} 通过，{failures.Count} 失败：\n" + string.Join("\n", failures));
        }
        else
        {
            Debug.Log($"[自检 准备与开门] {passed} 条断言全部通过");
        }
    }
}
