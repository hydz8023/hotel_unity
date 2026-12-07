using UnityEditor;
using UnityEngine;

/// <summary>
/// 护院自检（v0.5 第 15 周，第 4 步）。
/// 菜单：Tools/客栈/自检 护院
///
/// 覆盖：5 点 → 3 点的换算（含「不能把差评也压下去」「不能把扣分压成负数」两类边界）、
/// 声誉入口 <see cref="InnReputation.OnLost"/> 的实际扣分、封底时的行为、
/// 护院没有词条、以及日结 / 面板文案。
///
/// 为什么单独一份而不是塞进「雇工成本」：那 65 条只关心钱怎么收、砍谁。
/// 护院的坑在**扣分口径**上 —— 一个 bool 判反，就是「雇了人以后闹事扣得更多」，
/// 而这种错在实机上要等侠客饿走好几次才看得出来，看日结也只会看到声誉莫名掉得快。
/// </summary>
public static class InnGuardSelfTest
{
    private static readonly System.Collections.Generic.List<string> failures =
        new System.Collections.Generic.List<string>();

    private static int passed;

    [MenuItem("Tools/客栈/自检 护院")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckTroubleLoss();
        CheckSaved();
        CheckOnLost();
        CheckFloor();
        CheckText();
        CheckRoster();

        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.AppendLine($"护院自检：通过 {passed} 项，失败 {failures.Count} 项");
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

    // ── 5 点 → 3 点 ────────────────────────────────────

    private static void CheckTroubleLoss()
    {
        float trouble = InnReputation.LossPerTrouble;
        float bad = InnReputation.LossPerBadReview;

        CheckNear("不在岗：闹事照扣 5", InnGuard.TroubleLoss(trouble, false), trouble);
        CheckNear("在岗：闹事压回 3", InnGuard.TroubleLoss(trouble, true), bad);
        CheckNear("在岗压掉的正是 2 点", InnGuard.TroubleLoss(trouble, true), trouble - 2f);

        // 差评档进这个函数不该被动到 —— 他是压「闹事」，不是「打折所有扣分」
        CheckNear("差评档不受影响", InnGuard.TroubleLoss(bad, true), bad);
        // 传一个比差评还小的数：不能反过来「加」上去（压下来只会变小，不会变大）
        CheckNear("更小的基数原样返回", InnGuard.TroubleLoss(1.5f, true), 1.5f);
        CheckNear("0 不会被加成负数", InnGuard.TroubleLoss(0f, true), 0f);
        CheckNear("负数原样返回", InnGuard.TroubleLoss(-2f, true), -2f);
    }

    private static void CheckSaved()
    {
        CheckNear("一起闹事省 2 点", InnGuard.SavedPerTrouble(),
            InnReputation.LossPerTrouble - InnReputation.LossPerBadReview);
        Check("省下的严格小于原扣分", InnGuard.SavedPerTrouble() < InnReputation.LossPerTrouble, true);
    }

    // ── 声誉入口 ───────────────────────────────────────

    private static void CheckOnLost()
    {
        InnReputation rep = new InnReputation();

        float before = rep.Value;
        float nominal = rep.OnLost(GuestFailBehavior.CauseTrouble);
        CheckNear("闹事名义扣 5", nominal, InnReputation.LossPerTrouble);
        CheckNear("闹事实际扣 5", before - rep.Value, InnReputation.LossPerTrouble);
        CheckNear("声誉 50 → 45", rep.Value, 45f);

        // 护院在场：同一次闹事只扣 3
        rep = new InnReputation();
        before = rep.Value;
        nominal = rep.OnLost(GuestFailBehavior.CauseTrouble, true);
        CheckNear("护院在岗名义扣 3", nominal, InnReputation.LossPerBadReview);
        CheckNear("护院在岗实际扣 3", before - rep.Value, InnReputation.LossPerBadReview);
        CheckNear("声誉 50 → 47", rep.Value, 47f);

        // 差评两档必须一模一样（护院是「压闹事」，不是「所有流失都变轻」）
        InnReputation plain = new InnReputation();
        plain.OnLost(GuestFailBehavior.BadReview);
        CheckNear("差评扣 3（无护院）", plain.Value, 47f);

        InnReputation guarded = new InnReputation();
        guarded.OnLost(GuestFailBehavior.BadReview, true);
        CheckNear("差评扣 3（有护院）", guarded.Value, 47f);

        // 罚款型流失（文人赊账那类）也不该被护院影响
        InnReputation penalty = new InnReputation();
        penalty.OnLost(GuestFailBehavior.LeaveWithPenalty, true);
        CheckNear("罚款型按差评扣 3", penalty.Value, 47f);

        // 同一次闹事，两边的差正好是他替店里挡下的那 2 点
        InnReputation noGuard = new InnReputation();
        noGuard.OnLost(GuestFailBehavior.CauseTrouble);
        InnReputation withGuard = new InnReputation();
        withGuard.OnLost(GuestFailBehavior.CauseTrouble, true);
        CheckNear("同一次闹事差 2 点", withGuard.Value - noGuard.Value, InnGuard.SavedPerTrouble());
    }

    // ── 封底 ───────────────────────────────────────────

    private static void CheckFloor()
    {
        // 声誉只剩 3：不带护院照扣 5，值封在 0（不越界）
        InnReputation rep = new InnReputation(3f);
        float nominal = rep.OnLost(GuestFailBehavior.CauseTrouble);
        CheckNear("封底不回退：名义仍记 5", nominal, InnReputation.LossPerTrouble);
        CheckNear("封底到 0", rep.Value, 0f);

        // 带护院：3 点刚好扣到 0
        rep = new InnReputation(3f);
        nominal = rep.OnLost(GuestFailBehavior.CauseTrouble, true);
        CheckNear("护院时名义 3", nominal, InnReputation.LossPerBadReview);
        CheckNear("护院时也到 0", rep.Value, 0f);

        // 0 是不会变成负数的（封底在 Add 里，两档都测一遍）
        rep = new InnReputation(0f);
        rep.OnLost(GuestFailBehavior.CauseTrouble);
        CheckNear("0 不会扣成负数", rep.Value, 0f);
        rep.OnLost(GuestFailBehavior.CauseTrouble, true);
        CheckNear("0 带护院也不变负", rep.Value, 0f);
    }

    // ── 文案 ───────────────────────────────────────────

    private static void CheckText()
    {
        Check("在岗状态字", InnGuard.StatusText(true), "在岗");
        Check("未雇状态字", InnGuard.StatusText(false), "未雇");

        string effect = InnGuard.EffectText();
        Check("效果文案提到 −5", effect.Contains("5"), true);
        Check("效果文案提到 −3", effect.Contains("3"), true);
        Check("效果文案说明满意度照扣", effect.Contains("满意度"), true);
        Check("效果文案写的是侠客", effect.Contains("侠客"), true);
        Check("效果文案不为空", string.IsNullOrEmpty(effect), false);
    }

    // ── 岗位簿 ─────────────────────────────────────────

    private static void CheckRoster()
    {
        Check("护院没有词条", InnStaffSkill.SkillOf(InnStaffRole.Guard), StaffSkillId.None);
        Check("护院叫护院", InnPayroll.RoleName(InnStaffRole.Guard), "护院");
        Check("护院是第五个岗位", (int)InnStaffRole.Guard, 4);
        Check("岗位数量 5", InnPayroll.RoleCount, 5);

        // 词条簿写不进护院：他靠身板，不靠师傅（和掌柜、说书人同一条理由）
        InnStaffSkillBook book = new InnStaffSkillBook();
        book.SetLevel(InnStaffRole.Guard, 2);
        Check("词条簿拒收护院", book.LevelOf(InnStaffRole.Guard), 0);
        Check("词条簿不会因此多出一条", book.Describe(), "尚未教过功夫");
    }

    // ── 断言工具 ───────────────────────────────────────

    private static void Check(string label, object actual, object expected)
    {
        if (Equals(actual, expected))
        {
            passed++;
            return;
        }

        failures.Add($"{label}：期望 {expected}，实际 {actual}");
    }

    private static void CheckNear(string label, float actual, float expected)
    {
        if (Near(actual, expected))
        {
            passed++;
            return;
        }

        failures.Add($"{label}：期望 {expected:0.###}，实际 {actual:0.###}");
    }

    private static bool Near(float a, float b)
    {
        return Mathf.Abs(a - b) <= 0.005f;
    }
}
