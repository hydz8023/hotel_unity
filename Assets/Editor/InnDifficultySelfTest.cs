using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 三档难度自检（第 17 周第 1 步）。菜单 Tools/客栈/自检 难度系数。
/// 钉死两件事：基准档与 v0.1–v0.4 的数值完全一致；敌对势力的 0 权重不因难度被救活。
/// </summary>
public static class InnDifficultySelfTest
{
    [MenuItem("Tools/客栈/自检 难度系数")]
    public static void Run()
    {
        int passed = 0;
        System.Collections.Generic.List<string> failures = new System.Collections.Generic.List<string>();

        void Check(string label, object actual, object expected)
        {
            if (Equals(actual, expected)) { passed++; return; }
            failures.Add($"{label}：期望 {expected}，实际 {actual}");
        }

        void CheckNear(string label, float actual, float expected)
        {
            if (Math.Abs(actual - expected) < 0.005f) { passed++; return; }
            failures.Add($"{label}：期望 {expected:0.###}，实际 {actual:0.###}");
        }

        InnDifficultyTier easy = InnDifficultyTable.Get(InnDifficultyLevel.Leisure);
        InnDifficultyTier normal = InnDifficultyTable.Get(InnDifficultyLevel.Normal);
        InnDifficultyTier hard = InnDifficultyTable.Get(InnDifficultyLevel.Hard);

        // ── 1. 基准档必须是全 1：旧仿真表全靠这一点 ──
        CheckNear("基准 初始银两", normal.startingSilverMul, 1f);
        CheckNear("基准 工资", normal.wageMul, 1f);
        CheckNear("基准 耐心", normal.patienceMul, 1f);
        CheckNear("基准 挑剔权重", normal.pickyWeightBonus, 0f);
        CheckNear("基准 事件率", normal.eventChanceMul, 1f);
        CheckNear("基准 事件后果", normal.eventSeverityMul, 1f);

        // ── 2. 三档起始银两：150 → 225 / 150 / 105 ──
        Check("闲云开局银两", InnDifficultyTable.StartingSilver(150, easy), 225);
        Check("掌柜开局银两", InnDifficultyTable.StartingSilver(150, normal), 150);
        Check("龙门开局银两", InnDifficultyTable.StartingSilver(150, hard), 105);
        Check("闲云目标银两", InnDifficultyTable.StartingSilver(150, easy), 225);

        // ── 3. 工资向上取整：6 → 5 / 6 / 8（宁可多付 1 两，也不出现 0 工资岗位）──
        Check("闲云日薪", InnDifficultyTable.Wage(6, easy), 5);
        Check("掌柜日薪", InnDifficultyTable.Wage(6, normal), 6);
        Check("龙门日薪", InnDifficultyTable.Wage(6, hard), 8);
        Check("最低日薪仍 ≥1", InnDifficultyTable.Wage(1, easy) >= 1, true);

        // ── 4. 耐心：30 → 39 / 30 / 27；下限 1 秒 ──
        CheckNear("闲云耐心", InnDifficultyTable.Patience(30f, easy), 39f);
        CheckNear("掌柜耐心", InnDifficultyTable.Patience(30f, normal), 30f);
        CheckNear("龙门耐心", InnDifficultyTable.Patience(30f, hard), 27f);
        CheckNear("耐心下限", InnDifficultyTable.Patience(0f, hard), 1f);

        // ── 5. 挑剔客只加在想要标签房的客人上；敌对势力恒 0 ──
        CheckNear("中立普通客 基准", InnDifficultyTable.GuestWeight(1f, false, normal), 1f);
        CheckNear("中立挑剔客 基准", InnDifficultyTable.GuestWeight(1f, true, normal), 1f);
        CheckNear("中立挑剔客 龙门", InnDifficultyTable.GuestWeight(1f, true, hard), 1.5f);
        CheckNear("中立普通客 龙门", InnDifficultyTable.GuestWeight(1f, false, hard), 1f);
        CheckNear("敌对挑剔客 龙门仍是 0", InnDifficultyTable.GuestWeight(0f, true, hard), 0f);
        CheckNear("冷淡挑剔客 龙门", InnDifficultyTable.GuestWeight(0.5f, true, hard), 0.75f);

        // ── 6. 事件频率：0.5 → 0.35 / 0.5 / 0.65；永不越界 ──
        CheckNear("闲云事件率", InnDifficultyTable.Chance(0.5f, easy), 0.35f);
        CheckNear("掌柜事件率", InnDifficultyTable.Chance(0.5f, normal), 0.5f);
        CheckNear("龙门事件率", InnDifficultyTable.Chance(0.5f, hard), 0.65f);
        CheckNear("事件率上限", InnDifficultyTable.Chance(1f, hard), 1f);
        CheckNear("事件率下限", InnDifficultyTable.Chance(0f, hard), 0f);

        // ── 7. 事件后果只放大负数：−10 → −6 / −10 / −14；+10 不变 ──
        Check("闲云罚钱", InnDifficultyTable.Severity(-10, easy), -6);
        Check("掌柜罚钱", InnDifficultyTable.Severity(-10, normal), -10);
        Check("龙门罚钱", InnDifficultyTable.Severity(-10, hard), -14);
        Check("龙门奖励不放大", InnDifficultyTable.Severity(10, hard), 10);
        Check("罚钱不为 0", InnDifficultyTable.Severity(-1, easy) < 0, true);
        CheckNear("浮点声誉惩罚", InnDifficultyTable.Severity(-3f, hard), -4.2f);

        // ── 8. 脏值兜底 ──
        Check("−1 兜到基准", InnDifficultyTable.FromValue(-1), InnDifficultyLevel.Normal);
        Check("99 兜到基准", InnDifficultyTable.FromValue(99), InnDifficultyLevel.Normal);
        Check("0 = 闲云", InnDifficultyTable.FromValue(0), InnDifficultyLevel.Leisure);
        Check("2 = 龙门", InnDifficultyTable.FromValue(2), InnDifficultyLevel.Hard);
        Check("越界档兜底", InnDifficultyTable.Get((InnDifficultyLevel)7).level, InnDifficultyLevel.Normal);

        // ── 9. 工资倍率不改雇金 ──
        InnPayrollRates raw = new InnPayrollRates(15, 6, 10, 4, 25, 8, 20, 6, 8, 3);
        InnPayrollRates scaled = InnPayroll.WithWageMultiplier(raw, hard.wageMul);
        Check("雇金不变", scaled.waiterHire, 15);
        Check("跑堂日薪放大", scaled.waiterWage, 8);
        Check("厨子日薪放大", scaled.cookWage, 5);
        Check("掌柜日薪放大", scaled.stewardWage, 10);
        Check("护院日薪放大", scaled.guardWage, 4);
        Check("基准倍率不改费率", InnPayroll.WithWageMultiplier(raw, 1f).stewardWage, 8);

        if (failures.Count > 0)
        {
            Debug.LogError($"[自检 难度系数] {passed} 通过，{failures.Count} 失败：\n" + string.Join("\n", failures));
        }
        else
        {
            Debug.Log($"[自检 难度系数] {passed} 条断言全部通过");
        }
    }
}
