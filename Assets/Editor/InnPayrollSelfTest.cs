using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 雇工成本自检（v0.5 第 15 周，第 1 步）。项目未引入 Unity Test Framework，这里用菜单项跑纯逻辑断言。
/// 菜单：Tools/客栈/自检 雇工成本
///
/// 覆盖：费率读取、合计工钱（8 种在岗组合）、岗位名、日结明细文案，
/// 以及「付不起时砍谁」的全部边界 —— 特别是「手里还有钱却不把人赶光」这一条，
/// 它是最容易写错、写错之后最难在实机上察觉的一处（玩家只会看到伙计莫名其妙全走了）。
/// </summary>
public static class InnPayrollSelfTest
{
    /// <summary>和 InnConfig.asset 的默认值一致。改那边的数就要改这里，两条断言会一起红。</summary>
    private static readonly InnPayrollRates Rates = new InnPayrollRates(
        waiterHire: 15, waiterWage: 6,
        cookHire: 10, cookWage: 4,
        stewardHire: 25, stewardWage: 8,
        storytellerHire: 20, storytellerWage: 6,
        guardHire: 8, guardWage: 3);

    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 雇工成本")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckRates();
        CheckTotalWage();
        CheckRoleName();
        CheckWhoToCut();
        CheckDescribe();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"雇工成本自检：通过 {passed} 项，失败 {failures.Count} 项");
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

    // ── 费率 ───────────────────────────────────────────

    private static void CheckRates()
    {
        Check("店小二雇金 15", InnPayroll.HireCostOf(InnStaffRole.Waiter, Rates), 15);
        Check("店小二日薪 6", InnPayroll.WageOf(InnStaffRole.Waiter, Rates), 6);
        Check("厨子雇金 10", InnPayroll.HireCostOf(InnStaffRole.Cook, Rates), 10);
        Check("厨子日薪 4", InnPayroll.WageOf(InnStaffRole.Cook, Rates), 4);
        Check("掌柜雇金 25", InnPayroll.HireCostOf(InnStaffRole.Steward, Rates), 25);
        Check("掌柜日薪 8", InnPayroll.WageOf(InnStaffRole.Steward, Rates), 8);
        Check("说书人雇金 20", InnPayroll.HireCostOf(InnStaffRole.Storyteller, Rates), 20);
        Check("说书人日薪 6", InnPayroll.WageOf(InnStaffRole.Storyteller, Rates), 6);
        Check("护院雇金 8", InnPayroll.HireCostOf(InnStaffRole.Guard, Rates), 8);
        Check("护院日薪 3", InnPayroll.WageOf(InnStaffRole.Guard, Rates), 3);

        // 岗位数量与枚举连号：PayrollRates 的数组下标靠它，脱节就会静默取错人
        Check("岗位数量 5", InnPayroll.RoleCount, 5);
        Check("跑堂枚举 0", (int)InnStaffRole.Waiter, 0);
        Check("厨子枚举 1", (int)InnStaffRole.Cook, 1);
        Check("掌柜枚举 2", (int)InnStaffRole.Steward, 2);
        Check("说书人枚举 3", (int)InnStaffRole.Storyteller, 3);
        Check("护院枚举 4", (int)InnStaffRole.Guard, 4);

        // 日薪必须低于各自的产出，否则「雇人」在数学上永远是亏的
        Check("店小二日薪低于小费产出", Rates.waiterWage < 2 * 6, true);
        Check("掌柜日薪低于标签溢价产出", Rates.stewardWage < 4 * 6, true);
        // 说书人的产出是「每天多一位文人」，光房费就是 15 × 1.3 = 19.5
        Check("说书人日薪低于一位文人的房费", Rates.storytellerWage < 15f * 1.3f, true);
        // 护院一起闹事省 2 点声誉，实测最值钱的一档（缺兵器房 + 有掌柜）是 +5.8 两/日
        Check("护院日薪低于最好情况产出", Rates.guardWage < 5.8f, true);
        // 全店最便宜的一位：钱紧时他第一个走，工钱也应当是最低的
        Check("护院是最便宜的岗位", Rates.guardWage < Rates.cookWage, true);
    }

    // ── 合计工钱 ───────────────────────────────────────

    private static void CheckTotalWage()
    {
        Check("没人 0", InnPayroll.TotalWage(false, false, false, Rates), 0);
        Check("只有跑堂 6", InnPayroll.TotalWage(true, false, false, Rates), 6);
        Check("只有厨子 4", InnPayroll.TotalWage(false, true, false, Rates), 4);
        Check("只有掌柜 8", InnPayroll.TotalWage(false, false, true, Rates), 8);
        Check("跑堂+厨子 10", InnPayroll.TotalWage(true, true, false, Rates), 10);
        Check("跑堂+掌柜 14", InnPayroll.TotalWage(true, false, true, Rates), 14);
        Check("厨子+掌柜 12", InnPayroll.TotalWage(false, true, true, Rates), 12);
        Check("三个全在 18", InnPayroll.TotalWage(true, true, true, Rates), 18);

        // 第 15 周第 3 步：说书人。四人合计是全店最贵的一天
        Check("四个全在 24", InnPayroll.TotalWage(true, true, true, Rates, true), 24);
        Check("只有说书人 6", InnPayroll.TotalWage(false, false, false, Rates, true), 6);
        Check("跑堂+说书人 12", InnPayroll.TotalWage(true, false, false, Rates, true), 12);
        Check("掌柜+说书人 14", InnPayroll.TotalWage(false, false, true, Rates, true), 14);

        // 第 15 周第 4 步：护院（3 两，全店最便宜）
        Check("只有护院 3", InnPayroll.TotalWage(false, false, false, Rates, false, true), 3);
        Check("跑堂+护院 9", InnPayroll.TotalWage(true, false, false, Rates, false, true), 9);
        Check("说书人+护院 9", InnPayroll.TotalWage(false, false, false, Rates, true, true), 9);
        // 五人全在：27 两/日。这是「全店满编」的极限账，也是「雇得起几个人」的分界线
        Check("五个全在 27", InnPayroll.TotalWage(true, true, true, Rates, true, true), 27);

        // 开工时最常见的一格：开局配置就是「跑堂 + 厨子」，掌柜要玩家自己雇
        Check("开局默认付 10 两", InnPayroll.TotalWage(true, true, false, Rates), 10);
    }

    private static void CheckRoleName()
    {
        Check("跑堂叫店小二", InnPayroll.RoleName(InnStaffRole.Waiter), "店小二");
        Check("厨子", InnPayroll.RoleName(InnStaffRole.Cook), "厨子");
        Check("掌柜", InnPayroll.RoleName(InnStaffRole.Steward), "掌柜");
        Check("说书人", InnPayroll.RoleName(InnStaffRole.Storyteller), "说书人");
        Check("护院", InnPayroll.RoleName(InnStaffRole.Guard), "护院");
    }

    // ── 付不起时砍谁 ───────────────────────────────────

    private static void CheckWhoToCut()
    {
        // 钱够：一个都不走
        CheckCuts("18 两三个都留下", true, true, true, 18);
        CheckCuts("100 两三个都留下", true, true, true, 100);
        CheckCuts("没人可砍", false, false, false, 0);

        // 差一点：先砍厨子（性价比最低）
        CheckCuts("17 两砍厨子", true, true, true, 17, InnStaffRole.Cook);
        CheckCuts("14 两砍厨子", true, true, true, 14, InnStaffRole.Cook);

        // 再往下：跑堂也保不住，但掌柜留得住
        CheckCuts("13 两砍跑堂、留掌柜 + 厨子", true, true, true, 13, InnStaffRole.Waiter);
        CheckCuts("10 两只留掌柜", true, true, true, 10, InnStaffRole.Cook, InnStaffRole.Waiter);

        // 老板最在意的那一格：手里还有 7 两，绝不该把人赶光
        List<InnStaffRole> seven = InnPayroll.WhoToCut(true, true, true, 7, Rates);
        Check("7 两只砍厨子与掌柜", seven.Count, 2);
        Check("7 两砍的是厨子", seven.Contains(InnStaffRole.Cook), true);
        Check("7 两砍的是掌柜", seven.Contains(InnStaffRole.Steward), true);
        Check("7 两不会把跑堂也赶走", seven.Contains(InnStaffRole.Waiter), false);

        // 只剩 5 两：跑堂 6 两付不起，厨子 4 两付得起
        CheckCuts("5 两只留厨子", true, true, true, 5, InnStaffRole.Waiter, InnStaffRole.Steward);

        // 一个铜板都没有：全走
        CheckCuts("0 两全走", true, true, true, 0,
            InnStaffRole.Cook, InnStaffRole.Waiter, InnStaffRole.Steward);

        // 单独在岗的边界
        CheckCuts("只有厨子 4 两够", false, true, false, 4);
        CheckCuts("只有厨子 3 两不够", false, true, false, 3, InnStaffRole.Cook);
        CheckCuts("只有掌柜 8 两够", false, false, true, 8);
        CheckCuts("只有掌柜 7 两不够", false, false, true, 7, InnStaffRole.Steward);
        CheckCuts("只有跑堂 5 两不够", true, false, false, 5, InnStaffRole.Waiter);

        // 负债（负银两）按 0 处理，不该出现「负工资」这种更离谱的结果
        CheckCuts("负银两三人都走", true, true, true, -20,
            InnStaffRole.Cook, InnStaffRole.Waiter, InnStaffRole.Steward);

        // 返回顺序固定：厨子 → 跑堂 → 掌柜（调用方与日志都按这个顺序读）
        List<InnStaffRole> order = InnPayroll.WhoToCut(true, true, true, 0, Rates);
        Check("砍人顺序固定", $"{order[0]},{order[1]},{order[2]}",
            $"{InnStaffRole.Cook},{InnStaffRole.Waiter},{InnStaffRole.Steward}");

        // ── 第 15 周第 3 步：说书人 ──
        // 他是**第一个**被请走的：声望是长期账、文人客要多来几天才看得出差别，
        // 而厨子是当天就少一半餐饮收入。钱紧时先砍「锦上添花」的那位。
        CheckCuts4("24 两四个都留下", true, true, true, true, 24);
        CheckCuts4("23 两只砍说书人", true, true, true, true, 23, InnStaffRole.Storyteller);
        CheckCuts4("18 两砍说书人", true, true, true, true, 18, InnStaffRole.Storyteller);
        // 17 两：掌柜 8 + 跑堂 6 = 14，剩 3 —— 厨子 4 与说书人 6 都付不起
        CheckCuts4("17 两砍说书人与厨子", true, true, true, true, 17,
            InnStaffRole.Storyteller, InnStaffRole.Cook);
        CheckCuts4("只有说书人 5 两不够", false, false, false, true, 5, InnStaffRole.Storyteller);
        CheckCuts4("只有说书人 6 两够", false, false, false, true, 6);
        CheckCuts4("13 两砍说书人与跑堂", true, true, true, true, 13,
            InnStaffRole.Storyteller, InnStaffRole.Waiter);

        // ── 第 15 周第 4 步：护院 ──
        // 他是**第一个**被请走的：3 两最便宜，可他要值钱得靠「店里正在闹事」——
        // 布局配齐之后他天天站一天白拿钱（实测 0 两/日），钱紧时先走的就是这种。
        // 注意「砍在他身上的钱很少」不是理由：走人顺序看的是「留下他值不值」，不是「省多少」。
        CheckCuts5("27 两五个都留下", true, true, true, true, true, 27);
        CheckCuts5("26 两只砍护院", true, true, true, true, true, 26, InnStaffRole.Guard);
        // 20/18 两：掌柜 8 + 跑堂 6 = 14，剩 4~6 —— 厨子 4 付得起，说书人 6 与护院 3 看余数
        CheckCuts5("20 两砍护院与说书人", true, true, true, true, true, 20,
            InnStaffRole.Guard, InnStaffRole.Storyteller);
        // 17 两：掌柜 8 + 跑堂 6 = 14，剩 3 —— 厨子 4 付不起，护院 3 正好付得起
        CheckCuts5("17 两只砍厨子与说书人", true, true, true, true, true, 17,
            InnStaffRole.Storyteller, InnStaffRole.Cook);
        // 13 两：掌柜 8 之后只剩 5，跑堂 6 走、厨子 4 留下、说书人 6 与护院 3 看余数（只剩 1）
        CheckCuts5("13 两砍护院说书人跑堂", true, true, true, true, true, 13,
            InnStaffRole.Guard, InnStaffRole.Storyteller, InnStaffRole.Waiter);
        CheckCuts5("只有护院 3 两够", false, false, false, false, true, 3);
        CheckCuts5("只有护院 2 两不够", false, false, false, false, true, 2, InnStaffRole.Guard);
        // 一个人都没有时不该凭空冒出一个「护院走了」
        CheckCuts5("没雇人不需要砍", false, false, false, false, false, 0);
        // 全走时顺序固定：护院 → 说书人 → 厨子 → 跑堂 → 掌柜
        List<InnStaffRole> all = InnPayroll.WhoToCut(true, true, true, 0, Rates, true, true);
        Check("五人全走顺序", string.Join(",", all),
            $"{InnStaffRole.Guard},{InnStaffRole.Storyteller},{InnStaffRole.Cook}," +
            $"{InnStaffRole.Waiter},{InnStaffRole.Steward}");
    }

    private static void CheckCuts(string label, bool waiter, bool cook, bool steward, int silver,
        params InnStaffRole[] expected)
    {
        List<InnStaffRole> actual = InnPayroll.WhoToCut(waiter, cook, steward, silver, Rates);
        Check(label, string.Join(",", actual), string.Join(",", expected));
    }

    /// <summary>四个岗位的版本（第 15 周第 3 步加说书人）。</summary>
    private static void CheckCuts4(string label, bool waiter, bool cook, bool steward, bool storyteller,
        int silver, params InnStaffRole[] expected)
    {
        List<InnStaffRole> actual =
            InnPayroll.WhoToCut(waiter, cook, steward, silver, Rates, storyteller);
        Check(label, string.Join(",", actual), string.Join(",", expected));
    }

    /// <summary>五个岗位的版本（第 15 周第 4 步加护院）。</summary>
    private static void CheckCuts5(string label, bool waiter, bool cook, bool steward, bool storyteller,
        bool guard, int silver, params InnStaffRole[] expected)
    {
        List<InnStaffRole> actual =
            InnPayroll.WhoToCut(waiter, cook, steward, silver, Rates, storyteller, guard);
        Check(label, string.Join(",", actual), string.Join(",", expected));
    }

    // ── 日结文案 ───────────────────────────────────────

    private static void CheckDescribe()
    {
        Check("无人", InnPayroll.DescribeWages(false, false, false, Rates), "今日无人在岗");
        Check("开局两人", InnPayroll.DescribeWages(true, true, false, Rates), "店小二 6 + 厨子 4");
        Check("三个全在", InnPayroll.DescribeWages(true, true, true, Rates), "店小二 6 + 厨子 4 + 掌柜 8");
        Check("只有掌柜", InnPayroll.DescribeWages(false, false, true, Rates), "掌柜 8");
        Check("四人全在", InnPayroll.DescribeWages(true, true, true, Rates, true),
            "店小二 6 + 厨子 4 + 掌柜 8 + 说书人 6");
        Check("只有说书人", InnPayroll.DescribeWages(false, false, false, Rates, true), "说书人 6");
        Check("只有护院", InnPayroll.DescribeWages(false, false, false, Rates, false, true), "护院 3");
        // 五人满编：明细顺序固定，日结那行才对得上账
        Check("五人满编", InnPayroll.DescribeWages(true, true, true, Rates, true, true),
            "店小二 6 + 厨子 4 + 掌柜 8 + 说书人 6 + 护院 3");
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
}
