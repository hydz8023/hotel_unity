using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 武功词条自检（v0.5 第 15 周，第 2 步）。项目未引入 Unity Test Framework，用菜单项跑纯逻辑断言。
/// 菜单：Tools/客栈/自检 武功词条
///
/// 覆盖：词条归属（哪个岗位有哪条）、花费表、移速倍率与刀法加成（含非法等级）、
/// 等级名、等级簿的夹取与存档往返，以及**「未学时必须正好是 1 / 0」**这一条 ——
/// 它决定了「没请过师傅」的跑堂和厨子跟旧版本表现完全一致。
/// </summary>
public static class InnStaffSkillSelfTest
{
    /// <summary>和 InnConfig.asset 的默认值一致。改那边的数就要改这里，断言会一起红。</summary>
    private static readonly InnSkillRates Rates = new InnSkillRates(
        qinggongCost1: 20, qinggongCost2: 45,
        daofaCost1: 15, daofaCost2: 35,
        qinggongMul1: 1.3f, qinggongMul2: 1.6f,
        daofaBonus1: 0.4f, daofaBonus2: 0.8f);

    private static readonly System.Collections.Generic.List<string> failures =
        new System.Collections.Generic.List<string>();

    private static int passed;

    [MenuItem("Tools/客栈/自检 武功词条")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckOwnership();
        CheckCosts();
        CheckSpeedMultiplier();
        CheckKitchenBonus();
        CheckLevelName();
        CheckEffectText();
        CheckBook();
        CheckSaveRoundTrip();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"武功词条自检：通过 {passed} 项，失败 {failures.Count} 项");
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

    // ── 归属 ───────────────────────────────────────────

    private static void CheckOwnership()
    {
        Check("跑堂学轻功", InnStaffSkill.SkillOf(InnStaffRole.Waiter), StaffSkillId.Qinggong);
        Check("厨子学刀法", InnStaffSkill.SkillOf(InnStaffRole.Cook), StaffSkillId.Daofa);
        Check("掌柜没有词条", InnStaffSkill.SkillOf(InnStaffRole.Steward), StaffSkillId.None);

        Check("轻功归跑堂", InnStaffSkillBook.RoleOf(StaffSkillId.Qinggong), InnStaffRole.Waiter);
        Check("刀法归厨子", InnStaffSkillBook.RoleOf(StaffSkillId.Daofa), InnStaffRole.Cook);
        Check("None 没有归属", (int)InnStaffSkillBook.RoleOf(StaffSkillId.None), -1);

        Check("词条名 轻功", InnStaffSkill.SkillName(StaffSkillId.Qinggong), "轻功");
        Check("词条名 刀法", InnStaffSkill.SkillName(StaffSkillId.Daofa), "刀法");
        Check("词条名 None 不写空串", InnStaffSkill.SkillName(StaffSkillId.None), "无");

        Check("全名 店小二·轻功", InnStaffSkill.FullName(InnStaffRole.Waiter), "店小二 · 轻功");
        Check("全名 厨子·刀法", InnStaffSkill.FullName(InnStaffRole.Cook), "厨子 · 刀法");
        // 掌柜没有词条，名字不该拖一个「· 无」的尾巴
        Check("全名 掌柜不带词条", InnStaffSkill.FullName(InnStaffRole.Steward), "掌柜");
    }

    // ── 花费 ───────────────────────────────────────────

    private static void CheckCosts()
    {
        Check("轻功入门 20", InnStaffSkill.CostOf(StaffSkillId.Qinggong, 1, Rates), 20);
        Check("轻功精通 45", InnStaffSkill.CostOf(StaffSkillId.Qinggong, 2, Rates), 45);
        Check("刀法入门 15", InnStaffSkill.CostOf(StaffSkillId.Daofa, 1, Rates), 15);
        Check("刀法精通 35", InnStaffSkill.CostOf(StaffSkillId.Daofa, 2, Rates), 35);

        // 越界一律 0：0 级没有「学 0 级」这回事，3 级不存在
        Check("0 级不收费", InnStaffSkill.CostOf(StaffSkillId.Qinggong, 0, Rates), 0);
        Check("3 级不存在", InnStaffSkill.CostOf(StaffSkillId.Qinggong, 3, Rates), 0);
        Check("None 不收费", InnStaffSkill.CostOf(StaffSkillId.None, 1, Rates), 0);

        // 二级必须比一级贵，否则「攒一攒直接学满」永远是最优解，一级形同虚设
        Check("轻功二级更贵", Rates.qinggongCost2 > Rates.qinggongCost1, true);
        Check("刀法二级更贵", Rates.daofaCost2 > Rates.daofaCost1, true);
    }

    // ── 轻功：移速倍率 ─────────────────────────────────

    private static void CheckSpeedMultiplier()
    {
        // 这一条最关键：没学轻功的跑堂必须和旧版本一模一样
        Check("未学 = 1 倍", InnStaffSkill.MoveSpeedMultiplier(0, Rates), 1f);
        Check("入门 = 1.3 倍", InnStaffSkill.MoveSpeedMultiplier(1, Rates), 1.3f);
        Check("精通 = 1.6 倍", InnStaffSkill.MoveSpeedMultiplier(2, Rates), 1.6f);

        // 脏等级（手改存档 / 以后加了新档位）一律退回 1，不能让人凭空变慢或变快
        Check("负等级 = 1 倍", InnStaffSkill.MoveSpeedMultiplier(-3, Rates), 1f);
        Check("超上限 = 1 倍", InnStaffSkill.MoveSpeedMultiplier(9, Rates), 1f);

        Check("精通比入门快", Rates.qinggongMul2 > Rates.qinggongMul1, true);
        Check("入门就是加速", Rates.qinggongMul1 > 1f, true);

        // 具体到默认配置：2.2 → 2.86 → 3.52（面板上显示的就是这两个数）
        CheckNear("2.2 学入门 = 2.86", 2.2f * InnStaffSkill.MoveSpeedMultiplier(1, Rates), 2.86f);
        CheckNear("2.2 学精通 = 3.52", 2.2f * InnStaffSkill.MoveSpeedMultiplier(2, Rates), 3.52f);
    }

    // ── 刀法：出菜加成 ─────────────────────────────────

    private static void CheckKitchenBonus()
    {
        Check("未学 = 0 加成", InnStaffSkill.KitchenBonus(0, Rates), 0f);
        Check("入门 = +0.4", InnStaffSkill.KitchenBonus(1, Rates), 0.4f);
        Check("精通 = +0.8", InnStaffSkill.KitchenBonus(2, Rates), 0.8f);
        Check("负等级 = 0", InnStaffSkill.KitchenBonus(-1, Rates), 0f);
        Check("超上限 = 0", InnStaffSkill.KitchenBonus(5, Rates), 0f);

        // 基速 1.6：入门 2.0、精通 2.4 —— 出菜时间 6 秒会缩到 3 秒
        Check("1 灶 + 刀法入门 = 2.0", 1.6f + InnStaffSkill.KitchenBonus(1, Rates), 2.0f);
        Check("1 灶 + 刀法精通 = 2.4", 1.6f + InnStaffSkill.KitchenBonus(2, Rates), 2.4f);

        // 加成不能大到让「摆满灶台」失去意义：满灶 1.6 + 0.15×6 = 2.5，
        // 刀法精通 2.4 略低于它，说明「买灶台」和「请师傅」是两条并行的路
        Check("刀法精通不超过满灶台", 1.6f + InnStaffSkill.KitchenBonus(2, Rates) <= 2.5f, true);
    }

    private static void CheckLevelName()
    {
        Check("0 级叫未学", InnStaffSkill.LevelName(0), "未学");
        Check("1 级叫入门", InnStaffSkill.LevelName(1), "入门");
        Check("2 级叫精通", InnStaffSkill.LevelName(2), "精通");
        Check("越界当未学", InnStaffSkill.LevelName(7), "未学");
    }

    /// <summary>面板与 toast 里的效果文案要精确对，串错一个字玩家就会以为升错了东西。</summary>
    private static void CheckEffectText()
    {
        Check("轻功描述 入门", InnStaffSkill.Describe(StaffSkillId.Qinggong, 1, Rates), "移速 ×1.30");
        Check("轻功描述 精通", InnStaffSkill.Describe(StaffSkillId.Qinggong, 2, Rates), "移速 ×1.60");
        Check("刀法描述 入门", InnStaffSkill.Describe(StaffSkillId.Daofa, 1, Rates), "出菜速度 +0.4");
        Check("刀法描述 精通", InnStaffSkill.Describe(StaffSkillId.Daofa, 2, Rates), "出菜速度 +0.8");

        // 0 级按「学了会怎样」展示：面板要在付钱之前告诉玩家能买到什么
        Check("0 级展示一级效果", InnStaffSkill.Describe(StaffSkillId.Qinggong, 0, Rates), "移速 ×1.30");
    }

    // ── 等级簿 ─────────────────────────────────────────

    private static void CheckBook()
    {
        InnStaffSkillBook book = new InnStaffSkillBook();
        Check("新簿跑堂 0 级", book.LevelOf(InnStaffRole.Waiter), 0);
        Check("新簿厨子 0 级", book.LevelOf(InnStaffRole.Cook), 0);
        Check("新簿描述为空", book.Describe(), "尚未教过功夫");

        book.SetLevel(InnStaffRole.Waiter, 1);
        Check("写好一级", book.LevelOf(InnStaffRole.Waiter), 1);

        // 夹取：手改存档不该造出 9 级或者负级
        book.SetLevel(InnStaffRole.Cook, 9);
        Check("超上限夹到 2", book.LevelOf(InnStaffRole.Cook), 2);
        book.SetLevel(InnStaffRole.Cook, -4);
        Check("负级夹到 0", book.LevelOf(InnStaffRole.Cook), 0);

        // 掌柜没有词条，写它不该留下任何痕迹（否则面板会多出一行空词条）
        book.SetLevel(InnStaffRole.Steward, 2);
        Check("掌柜写不进", book.LevelOf(InnStaffRole.Steward), 0);

        book.SetLevel(InnStaffRole.Cook, 2);
        Check("描述两条都学了", book.Describe(), "轻功 入门 / 刀法 精通");

        book.Reset();
        Check("重置后跑堂 0", book.LevelOf(InnStaffRole.Waiter), 0);
        Check("重置后厨子 0", book.LevelOf(InnStaffRole.Cook), 0);
        Check("重置后描述为空", book.Describe(), "尚未教过功夫");
    }

    // ── 存档往返 ───────────────────────────────────────

    private static void CheckSaveRoundTrip()
    {
        InnStaffSkillBook book = new InnStaffSkillBook();
        book.SetLevel(InnStaffRole.Waiter, 2);
        book.SetLevel(InnStaffRole.Cook, 1);

        InnLayoutData layout = new InnLayoutData();
        book.Export(layout);
        Check("存档写跑堂 2", layout.skillWaiter, 2);
        Check("存档写厨子 1", layout.skillCook, 1);

        InnStaffSkillBook loaded = new InnStaffSkillBook();
        loaded.Import(layout);
        Check("读档跑堂 2", loaded.LevelOf(InnStaffRole.Waiter), 2);
        Check("读档厨子 1", loaded.LevelOf(InnStaffRole.Cook), 1);

        // 旧档（version 6 及更早）没有这两个字段 → 读出来是 0，正是新开一局的状态
        InnStaffSkillBook legacy = new InnStaffSkillBook();
        legacy.SetLevel(InnStaffRole.Waiter, 2);
        legacy.Import(new InnLayoutData());
        Check("旧档读出未学", legacy.LevelOf(InnStaffRole.Waiter), 0);

        // 导入 null 等于清空，不能保留上一次的状态（面板会显示上一局的手艺）
        InnStaffSkillBook cleared = new InnStaffSkillBook();
        cleared.SetLevel(InnStaffRole.Cook, 2);
        cleared.Import(null);
        Check("导入 null 清空", cleared.LevelOf(InnStaffRole.Cook), 0);

        // 存档里手改出一个 7 级：导入必须夹住，否则移速会按 1 倍处理（读的是非法等级）
        InnLayoutData dirty = new InnLayoutData { skillWaiter = 7, skillCook = -2 };
        InnStaffSkillBook sanitized = new InnStaffSkillBook();
        sanitized.Import(dirty);
        Check("脏档跑堂夹到 2", sanitized.LevelOf(InnStaffRole.Waiter), 2);
        Check("脏档厨子夹到 0", sanitized.LevelOf(InnStaffRole.Cook), 0);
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

    /// <summary>浮点比较用容差：1.3 × 2.2 这类乘法结果不会正好等于字面量。</summary>
    private static void CheckNear(string label, float actual, float expected)
    {
        if (Mathf.Abs(actual - expected) <= 0.005f)
        {
            passed++;
            return;
        }

        failures.Add($"{label}：期望 {expected}，实际 {actual}");
    }
}
