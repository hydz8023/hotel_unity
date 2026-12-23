using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 夜间行动自检（第 19 周第 1 步）。菜单 Tools/客栈/自检 夜间行动。
/// 钉死三件事：三条行动的边界；成功率硬上下限；失败只扣声誉、不罚银两。
/// </summary>
public static class InnNightSelfTest
{
    [MenuItem("Tools/客栈/自检 夜间行动")]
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
            if (Math.Abs(actual - expected) < 0.0005f) { passed++; return; }
            failures.Add($"{label}：期望 {expected:0.000}，实际 {actual:0.000}");
        }

        // ── 1. 表结构 ──
        Check("行动数", InnNightActionCatalog.Count, 4);
        Check("第 0 条是偷菜", InnNightActionCatalog.At(0).type, InnNightActionType.StealRecipe);
        Check("第 1 条是造谣", InnNightActionCatalog.At(1).type, InnNightActionType.SpreadRumor);
        Check("第 2 条是守夜", InnNightActionCatalog.At(2).type, InnNightActionType.GuardNight);
        Check("第 3 条是收买", InnNightActionCatalog.At(3).type, InnNightActionType.Bribe);
        Check("越界索引兜底", InnNightActionCatalog.At(99).type, InnNightActionType.StealRecipe);
        HashSet<string> ids = new HashSet<string>();
        for (int i = 0; i < InnNightActionCatalog.Count; i++)
        {
            InnNightActionInfo info = InnNightActionCatalog.At(i);
            Check($"第 {i} 条有 id", string.IsNullOrEmpty(info.id), false);
            Check($"第 {i} 条 id 唯一", ids.Add(info.id), true);
            Check($"第 {i} 条有名字", string.IsNullOrEmpty(info.name), false);
            Check($"第 {i} 条成本 1 点", info.pointCost, 1);
            // 守夜 / 收买是「必成」行动：min=max=1，不受 75% 硬上限约束；其余行动必须落在硬上下限内
            bool certain = info.type == InnNightActionType.GuardNight || info.type == InnNightActionType.Bribe;
            if (certain)
            {
                Check($"第 {i} 条必成上限 1", info.maxChance, 1f);
                Check($"第 {i} 条必成下限 1", info.minChance, 1f);
            }
            else
            {
                Check($"第 {i} 条概率下限合规", info.minChance >= InnNightActionCatalog.HardMinChance, true);
                Check($"第 {i} 条概率上限合规", info.maxChance <= InnNightActionCatalog.HardMaxChance, true);
            }
            Check($"第 {i} 条声誉损失区间正序", info.selfRepLossMin <= info.selfRepLossMax, true);
        }

        // ── 2. 执行人枚举与 InnStaffRole 数值对齐（第 3 步接员工时的转换前提）──
        Check("跑堂对齐", (int)InnNightActor.Waiter, (int)InnStaffRole.Waiter);
        Check("说书对齐", (int)InnNightActor.Storyteller, (int)InnStaffRole.Storyteller);
        Check("护院对齐", (int)InnNightActor.Guard, (int)InnStaffRole.Guard);
        Check("造谣需说书人", InnNightActionCatalog.Get(InnNightActionType.SpreadRumor).actor, InnNightActor.Storyteller);

        // ── 3. 偷菜成功率：基础 / 声誉差 / 技能 / 警觉 ──
        CheckNear("偷菜 同声誉基础", InnNightActionRules.Chance(InnNightActionType.StealRecipe, 0, 50f, 50f, false), 0.35f);
        CheckNear("偷菜 对手高 20 点", InnNightActionRules.Chance(InnNightActionType.StealRecipe, 0, 50f, 70f, false), 0.23f);
        CheckNear("偷菜 对手低 20 点", InnNightActionRules.Chance(InnNightActionType.StealRecipe, 0, 50f, 30f, false), 0.47f);
        CheckNear("偷菜 轻功入门", InnNightActionRules.Chance(InnNightActionType.StealRecipe, 1, 50f, 50f, false), 0.45f);
        CheckNear("偷菜 轻功精熟", InnNightActionRules.Chance(InnNightActionType.StealRecipe, 2, 50f, 50f, false), 0.55f);
        CheckNear("偷菜 警觉减半", InnNightActionRules.Chance(InnNightActionType.StealRecipe, 0, 50f, 50f, true), 0.175f);
        CheckNear("偷菜 技能溢出不叠加", InnNightActionRules.Chance(InnNightActionType.StealRecipe, 99, 50f, 50f, false), 0.55f);
        CheckNear("偷菜 负技能不倒扣", InnNightActionRules.Chance(InnNightActionType.StealRecipe, -3, 50f, 50f, false), 0.35f);

        // ── 4. 硬上下限：任何参数都偷不到 100%，也永不归零 ──
        CheckNear("上限锁 75%", InnNightActionRules.Chance(InnNightActionType.StealRecipe, 2, 100f, 0f, false), 0.75f);
        CheckNear("下限锁 5%", InnNightActionRules.Chance(InnNightActionType.StealRecipe, 0, 0f, 1000f, true), 0.05f);
        CheckNear("造谣满技能不触上限", InnNightActionRules.Chance(InnNightActionType.SpreadRumor, 2, 0f, 0f, false), 0.61f);

        // ── 5. 造谣：声誉差不介入、警觉不介入 ──
        CheckNear("造谣基础", InnNightActionRules.Chance(InnNightActionType.SpreadRumor, 0, 50f, 50f, false), 0.45f);
        CheckNear("造谣 对手高 20 点不受影响", InnNightActionRules.Chance(InnNightActionType.SpreadRumor, 0, 50f, 70f, false), 0.45f);
        CheckNear("造谣 警觉不受影响", InnNightActionRules.Chance(InnNightActionType.SpreadRumor, 0, 50f, 50f, true), 0.45f);
        CheckNear("造谣 说书人每级 +8%", InnNightActionRules.Chance(InnNightActionType.SpreadRumor, 1, 50f, 50f, false), 0.53f);

        // ── 6. 守夜：恒定成功 ──
        CheckNear("守夜必成", InnNightActionRules.Chance(InnNightActionType.GuardNight, 0, 0f, 100f, true), 1f);

        // ── 6b. 收买（v1.1 方向二）：必成、不反噬、不惹警觉、吃现钱 ──
        CheckNear("收买必成不看声誉差", InnNightActionRules.Chance(InnNightActionType.Bribe, 0, 0f, 100f, true), 1f);
        Check("收买成本", InnNightActionCatalog.BribeCost, 12);
        Check("收买成功压对手 6 点", InnNightActionRules.RivalReputationLoss(InnNightActionType.Bribe), 6);
        Check("收买不反噬", InnNightActionRules.SelfReputationLoss(InnNightActionType.Bribe, 1f), 0);
        Check("收买结算必成", InnNightSettlement.Bribe(0.99f).success, true);
        Check("收买结算对手 -6", InnNightSettlement.Bribe(0.99f).rivalRepDelta, -6);
        Check("收买结算不扣自己", InnNightSettlement.Bribe(0.99f).selfRepDelta, 0);
        Check("收买读值", InnNightActionCatalog.FromValue(3), InnNightActionType.Bribe);

        // ── 6c. 对手关门（v1.1 方向二）：声誉 ≤10 退场、不涨、不分客 ──
        Check("11 声誉未关门", new InnRival("测试栈", 11f, 2f, 0.06f, 0.004f).IsRetired, false);
        Check("10 声誉关门", new InnRival("测试栈", 10f, 2f, 0.06f, 0.004f).IsRetired, true);
        InnRival closing = new InnRival("测试栈", 30f, 2f, 0.06f, 0.004f);
        closing.AddReputation(-20f);
        closing.AdvanceDay();
        CheckNear("关门后不涨声誉", closing.Reputation, 10f);
        Check("关门后不分客", new InnRivals(new InnRival("关门栈", 10f, 2f, 0.09f, 0.005f)).TakeGuests(10, 50f), 0);
        Check("未关门还分客", new InnRivals(new InnRival("开门栈", 70f, 2f, 0.06f, 0.004f)).TakeGuests(10, 50f) > 0, true);

        // ── 7. 声誉损益：失败不罚银两（结构上就没有银两字段），只掉声誉 ──
        Check("偷菜失败的声誉下限", InnNightActionRules.SelfReputationLoss(InnNightActionType.StealRecipe, 0f), 2);
        Check("偷菜失败的声誉上限", InnNightActionRules.SelfReputationLoss(InnNightActionType.StealRecipe, 1f), 3);
        Check("造谣反噬下限", InnNightActionRules.SelfReputationLoss(InnNightActionType.SpreadRumor, 0f), 3);
        Check("造谣反噬上限", InnNightActionRules.SelfReputationLoss(InnNightActionType.SpreadRumor, 1f), 5);
        Check("守夜无损失", InnNightActionRules.SelfReputationLoss(InnNightActionType.GuardNight, 1f), 0);
        Check("声誉损失越界钳制", InnNightActionRules.SelfReputationLoss(InnNightActionType.StealRecipe, 5f), 3);
        Check("造谣成功掉对手 5 点", InnNightActionRules.RivalReputationLoss(InnNightActionType.SpreadRumor), 5);
        Check("偷菜成功不动对手声誉", InnNightActionRules.RivalReputationLoss(InnNightActionType.StealRecipe), 0);

        // ── 8. 文本与存档兜底 ──
        Check("百分比文案", InnNightActionRules.ChanceText(0.355f), "36%");
        Check("越界百分比", InnNightActionRules.ChanceText(2f), "100%");
        Check("脏值兜底 0", InnNightActionCatalog.FromValue(0), InnNightActionType.StealRecipe);
        Check("脏值兜底 99", InnNightActionCatalog.FromValue(99), InnNightActionType.StealRecipe);
        Check("造谣读值", InnNightActionCatalog.FromValue(1), InnNightActionType.SpreadRumor);
        Check("守夜读值", InnNightActionCatalog.FromValue(2), InnNightActionType.GuardNight);

        // ── 9. 行动点：说书或中级取「或」，不叠加到 3 点 ──
        Check("裸店 1 点", InnNightPlan.PointsFor(1, false), 1);
        Check("说书在岗 2 点", InnNightPlan.PointsFor(1, true), 2);
        Check("中级 2 点", InnNightPlan.PointsFor(3, false), 2);
        Check("说书+中级仍 2 点", InnNightPlan.PointsFor(3, true), 2);
        Check("脏等级不加点", InnNightPlan.PointsFor(0, false), 1);

        InnNightPlan plan = new InnNightPlan();
        plan.BeginNight(5, 1, false);
        Check("开局 1 点", plan.Remaining, 1);
        Check("开局未结束", plan.IsDone, false);
        Check("花一点", plan.TrySpend(), true);
        Check("花完即结束", plan.IsDone, true);
        Check("花完再花被拒", plan.TrySpend(), false);
        plan.BeginNight(6, 3, true);
        Check("次日重置 2 点", plan.Remaining, 2);
        Check("不跨夜累积", plan.Spent, 0);
        plan.EndNight();
        Check("睡觉后 IsDone", plan.IsDone, true);
        Check("睡觉后不再行动", plan.TrySpend(), false);
        plan.Reset();
        Check("F8 回到未开局", plan.Began, false);
        Check("未开局不能花点", plan.TrySpend(), false);

        // ── 10. 夜间账本：警觉只次日一夜，旧档空串 ──
        InnNightBook book = new InnNightBook();
        Check("空账本无警觉", book.IsAlerted(0, 8), false);
        book.MarkCaught(0, 5);
        Check("当夜不警觉", book.IsAlerted(0, 5), false);
        Check("次日警觉", book.IsAlerted(0, 6), true);
        Check("隔日恢复", book.IsAlerted(0, 7), false);
        Check("别家不受牵连", book.IsAlerted(1, 6), false);
        Check("偷菜去重", book.AddStolenRecipe("recipe_a"), true);
        Check("同一道不重复", book.AddStolenRecipe("recipe_a"), false);
        Check("空id拒收", book.AddStolenRecipe(""), false);
        book.Note("昨夜去了对街");
        Check("昨夜动向记一行", book.LastNightReport.Count, 1);
        book.BeginNight();
        Check("新夜清空昨夜动向", book.LastNightReport.Count, 0);

        string exportedAlert = book.ExportAlert();
        string exportedRecipes = book.ExportRecipes();
        Check("警觉导出格式", exportedAlert, "0:5");
        Check("菜谱导出格式", exportedRecipes, "recipe_a");
        InnNightBook restored = new InnNightBook();
        restored.Import(exportedAlert, exportedRecipes);
        Check("读档后仍警觉", restored.IsAlerted(0, 6), true);
        Check("读档后菜谱在", restored.StolenRecipes.Count, 1);
        restored.Import("", "");
        Check("旧档空串", restored.IsAlerted(0, 6), false);
        Check("旧档无菜谱", restored.StolenRecipes.Count, 0);
        restored.Reset();
        Check("F8 清账本", restored.StolenRecipes.Count, 0);

        // ── 11. 偷菜/造谣结算：失败只扣声誉（结构上没有银两字段），成功兑现后果 ──
        InnNightSettlement.Result stealOk = InnNightSettlement.Steal(1, 50f, 50f, 0, false, 0.1f, 0f);
        Check("偷菜成功", stealOk.success, true);
        Check("偷菜成功得副本id", stealOk.stolenRecipeId, "stolen_1");
        Check("偷菜成功不扣声誉", stealOk.selfRepDelta, 0);
        InnNightSettlement.Result stealFail = InnNightSettlement.Steal(1, 50f, 50f, 0, false, 0.9f, 0.5f);
        Check("偷菜失败", stealFail.success, false);
        Check("偷菜失败声誉-3", stealFail.selfRepDelta, -3);
        Check("偷菜失败无菜", stealFail.stolenRecipeId, null);
        Check("失败不罚银两", typeof(InnNightSettlement.Result).GetField("silverDelta") == null, true);
        InnNightSettlement.Result alerted = InnNightSettlement.Steal(1, 50f, 50f, 0, true, 0.2f, 0f);
        Check("警觉时 0.2 掷骰失败", alerted.success, false);
        Check("警觉成功率减半", alerted.chance, 0.175f);

        InnNightSettlement.Result rumorOk = InnNightSettlement.Rumor(50f, 50f, 1, 0.1f, 0f);
        Check("造谣成功", rumorOk.success, true);
        Check("造谣成功压对手5", rumorOk.rivalRepDelta, -5);
        Check("造谣成功自己不掉", rumorOk.selfRepDelta, 0);
        InnNightSettlement.Result rumorFail = InnNightSettlement.Rumor(50f, 50f, 1, 0.9f, 1f);
        Check("造谣失败反噬", rumorFail.success, false);
        Check("造谣反噬-5", rumorFail.selfRepDelta, -5);
        Check("造谣失败不动对手", rumorFail.rivalRepDelta, 0);
        Check("守夜必成", InnNightSettlement.Guard(0.99f).success, true);

        // ── 12. 副本菜：不进静态 10 道表，但 ById 查得到、能上架、权重被压 ──
        Check("静态表仍12道", RecipeCatalog.Count, 12);
        InnStolenRecipeBook stolen = new InnStolenRecipeBook();
        Recipe source = RecipeCatalog.ById(RecipeCatalog.WineChicken);
        Check("副本菜首次加入", stolen.Add(0, source), true);
        Check("副本菜不重复", stolen.Add(0, source), false);
        Recipe copy = stolen.Find(InnStolenRecipeBook.IdFor(0));
        Check("副本菜建出来", copy != null, true);
        Check("副本菜售价×0.9", copy.price, 16);   // 18 × 0.9 = 16.2 → 16
        Check("副本菜不进独家体系", copy.IsExclusive, false);
        Check("副本菜有食材", copy.IngredientKinds, 2);
        Check("副本菜id稳定", InnStolenRecipeBook.IdFor(0), "stolen_0");
        Check("副本菜id随对手", InnStolenRecipeBook.IdFor(3), "stolen_3");
        RecipeCatalog.SetStolenBook(stolen);
        Check("ById 查到副本菜", RecipeCatalog.ById("stolen_0") != null, true);
        Check("ById 查不到未偷的", RecipeCatalog.ById("stolen_1"), null);

        InnMenu stolenMenu = new InnMenu();
        string toggleMsg;
        Check("副本菜能上架", stolenMenu.Toggle("stolen_0", out toggleMsg), true);
        Check("副本菜占在售名额", stolenMenu.IsServed("stolen_0"), true);
        Check("副本菜在售5道内", stolenMenu.ServedCount <= InnMenu.MaxServed, true);
        RecipeCatalog.SetStolenBook(null);
        Check("F8 清注册表后查不到", RecipeCatalog.ById("stolen_0"), null);

        // ── 13. 存档 v9：新字段旧档空串 ──
        // 第 20 周升到 v10：这里只钉「至少 v9」，版本号本身由 InnRecipeLabSelfTest 钉死。
        Check("存档至少 v9", InnLayoutData.CurrentVersion >= 9, true);
        InnLayoutData fresh = new InnLayoutData();
        Check("新档警觉空串", fresh.nightAlert, string.Empty);
        Check("新档菜谱空串", fresh.nightStolenRecipes, string.Empty);
        Check("新档非独占字段", fresh.nightAlert == null, false);

        // ── 14. 第 20 周：黑店反击与记仇 ──
        Check("黑店记仇 1.5", InnRivals.CreateDefault().All[2].Grudge, 1.5f);
        Check("没来不预警", InnCounterRaid.Resolve(2, 0.35f, false, 0.9f, 0f).NeedsWarning, false);
        Check("守夜挡下", InnCounterRaid.Resolve(2, 0.35f, true, 0.1f, 0f).outcome, InnRaidOutcome.Blocked);
        Check("挡下不扣声誉", InnCounterRaid.Resolve(2, 0.35f, true, 0.1f, 0f).selfRepDelta, 0);
        Check("被偷掉声誉", InnCounterRaid.Resolve(2, 0.35f, false, 0.1f, 1f).selfRepDelta, -3);
        Check("被偷次日必预警", InnCounterRaid.Resolve(2, 0.35f, false, 0.1f, 0f).NeedsWarning, true);
        Check("黑店反噬加重", InnNightSettlement.BackfireWithGrudge(1f, 1.5f), 8);
        Check("寻常脾气不放大", InnNightSettlement.BackfireWithGrudge(1f, 1f), 5);
        Check("预警在风闻目录里", RumorCatalog.IndexOf(InnCounterRaid.TheftWarningRumorId) >= 0, true);

        string report = $"夜间行动自检：{passed} 条通过，{failures.Count} 条失败";
        if (failures.Count > 0)
        {
            report += "\n" + string.Join("\n", failures);
            Debug.LogError(report);
        }
        else
        {
            Debug.Log(report);
        }
    }
}
