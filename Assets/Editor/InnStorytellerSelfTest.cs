using UnityEditor;
using UnityEngine;

/// <summary>
/// 说书人自检（v0.5 第 15 周，第 3 步）。
/// 菜单：Tools/客栈/自检 说书人
///
/// 覆盖：茶座门槛（含「在岗但闲着」这个最容易漏的状态）、三个效果的数值、
/// 声望加成的唯一入口、与客池资产的 id 对齐、以及「雇了却没有效果」的文案。
///
/// 为什么单独一份而不是塞进「雇工成本」：那 48 条只关心钱怎么收、砍谁；
/// 说书人的坑在**效果**上 —— 一个 bool 判错，就是「每天付 6 两、什么都不发生」，
/// 而这种错在实机上要盯三天日结才看得出来。
/// </summary>
public static class InnStorytellerSelfTest
{
    private static readonly System.Collections.Generic.List<string> failures =
        new System.Collections.Generic.List<string>();

    private static int passed;

    [MenuItem("Tools/客栈/自检 说书人")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckTeaSeat();
        CheckPerforming();
        CheckEffects();
        CheckRumorChance();
        CheckText();
        CheckRoster();
        CheckReputationEntry();
        CheckScholarAsset();

        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.AppendLine($"说书人自检：通过 {passed} 项，失败 {failures.Count} 项");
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

    // ── 茶座门槛 ───────────────────────────────────────

    private static void CheckTeaSeat()
    {
        Check("茶座要 2 个餐位", InnStoryteller.TeaSeatsRequired, 2);
        Check("0 个餐位没有茶座", InnStoryteller.HasTeaSeat(0), false);
        Check("1 个餐位不够", InnStoryteller.HasTeaSeat(1), false);
        Check("正好 2 个够", InnStoryteller.HasTeaSeat(2), true);
        Check("3 个也够", InnStoryteller.HasTeaSeat(3), true);
        Check("负数按没有算", InnStoryteller.HasTeaSeat(-5), false);

        Check("差 2 个餐位", InnStoryteller.MissingSeats(0), 2);
        Check("差 1 个餐位", InnStoryteller.MissingSeats(1), 1);
        Check("够了不差", InnStoryteller.MissingSeats(2), 0);
        Check("多出来的不算负", InnStoryteller.MissingSeats(9), 0);
    }

    // ── 在岗 ≠ 开讲 ────────────────────────────────────

    private static void CheckPerforming()
    {
        // 四种组合全覆盖：这个 bool 判反了，说书人就成了「白拿工钱的闲人」
        Check("没雇也没茶座", InnStoryteller.CanPerform(false, 0), false);
        Check("没雇但有茶座", InnStoryteller.CanPerform(false, 4), false);
        Check("雇了没茶座（空转）", InnStoryteller.CanPerform(true, 1), false);
        Check("雇了有茶座", InnStoryteller.CanPerform(true, 2), true);
        Check("雇了茶座富余", InnStoryteller.CanPerform(true, 10), true);

        Check("未雇的状态字", InnStoryteller.StatusText(false, 4), "未雇");
        Check("在岗缺茶座的状态字", InnStoryteller.StatusText(true, 0), "缺茶座");
        Check("开讲中的状态字", InnStoryteller.StatusText(true, 2), "开讲中");
    }

    // ── 三个效果 ───────────────────────────────────────

    private static void CheckEffects()
    {
        Check("开讲招 1 位文人", InnStoryteller.ScholarGuests(true), 1);
        Check("没开讲不招", InnStoryteller.ScholarGuests(false), 0);
        Check("每天只招 1 位", InnStoryteller.ScholarGuestsPerDay, 1);

        CheckNear("开讲每位多攒 0.5 声望", InnStoryteller.ReputationBonus(true), 0.5f);
        // 没开讲必须是**正好** 0：差一点点就会让没雇人的店和旧版本表现不一致
        Check("没开讲一分不多", InnStoryteller.ReputationBonus(false), 0f);
    }

    // ── 江湖传闻概率 ───────────────────────────────────

    private static void CheckRumorChance()
    {
        const float Base = 0.5f;
        Check("基础触发率不传人", InnStoryteller.RumorChance(Base, false), 0.5f);
        // 0.5 + 0.15 在 float 里不是精确的 0.65，必须走容差比较
        CheckNear("开讲 +15 个点", InnStoryteller.RumorChance(Base, true), 0.65f);
        Check("已有的高概率照样加", Near(InnStoryteller.RumorChance(0.8f, true), 0.95f), true);
        Check("超过 1 封顶", InnStoryteller.RumorChance(0.95f, true), 1f);
        Check("正好加满也封在 1", Near(InnStoryteller.RumorChance(0.85f, true), 1f), true);
        Check("负数夹到 0", InnStoryteller.RumorChance(-0.2f, false), 0f);
        Check("开讲也不会为负", InnStoryteller.RumorChance(-0.2f, true), 0f);
        CheckNear("加成是 15 个百分点", InnStoryteller.RumorChanceBonus, 0.15f);
    }

    // ── 文案 ───────────────────────────────────────────

    private static void CheckText()
    {
        string effect = InnStoryteller.EffectText();
        Check("效果文案写了声望", effect.Contains("0.5 声望"), true);
        Check("效果文案写了文人", effect.Contains("文人"), true);
        Check("效果文案写了茶座门槛", effect.Contains("2 个餐位"), true);
        Check("效果文案写了传闻加成", effect.Contains("15%"), true);
    }

    // ── 编制与工钱 ─────────────────────────────────────

    private static void CheckRoster()
    {
        // 说书人是第四个岗位，但没有词条（他的本事是嘴，不是身手）
        Check("说书人是第 4 个岗位", (int)InnStaffRole.Storyteller, 3);
        Check("岗位数量 5", InnPayroll.RoleCount, 5);
        Check("说书人没有词条", InnStaffSkill.SkillOf(InnStaffRole.Storyteller), StaffSkillId.None);
        Check("说书人在词条簿里写不进", BookCannotLearn(), true);

        InnPayrollRates rates = new InnPayrollRates(
            waiterHire: 15, waiterWage: 6,
            cookHire: 10, cookWage: 4,
            stewardHire: 25, stewardWage: 8,
            storytellerHire: 20, storytellerWage: 6);

        Check("说书人雇金 20", InnPayroll.HireCostOf(InnStaffRole.Storyteller, rates), 20);
        Check("说书人日薪 6", InnPayroll.WageOf(InnStaffRole.Storyteller, rates), 6);
        Check("岗位名叫说书人", InnPayroll.RoleName(InnStaffRole.Storyteller), "说书人");
        Check("四个全在 24 两", InnPayroll.TotalWage(true, true, true, rates, true), 24);
        Check("三个人 18 两不变", InnPayroll.TotalWage(true, true, true, rates), 18);
        Check("只有说书人 6 两", InnPayroll.TotalWage(false, false, false, rates, true), 6);

        // 他带来的是「每天一位文人」的增量客流。日薪必须低于**这一位文人的房费本身**
        // （15 × 1.3 = 19.5），否则连房费都收不回，更别说餐饮 —— 雇他在数学上永远亏
        Check("日薪低于一位文人的房费", rates.storytellerWage < 15f * 1.3f, true);

        // 钱不够时他第一个走：声望是长期账，当天看不见
        System.Collections.Generic.List<InnStaffRole> cuts =
            InnPayroll.WhoToCut(true, true, true, 0, rates, true);
        Check("四个人全走时砍 4 个", cuts.Count, 4);
        Check("第一个砍说书人", cuts[0], InnStaffRole.Storyteller);
        Check("第二个砍厨子", cuts[1], InnStaffRole.Cook);
        Check("最后才砍掌柜", cuts[3], InnStaffRole.Steward);

        System.Collections.Generic.List<InnStaffRole> rich =
            InnPayroll.WhoToCut(true, true, true, 24, rates, true);
        Check("24 两四个都留得住", rich.Count, 0);

        Check("日结明细带说书人",
            InnPayroll.DescribeWages(true, true, true, rates, true),
            "店小二 6 + 厨子 4 + 掌柜 8 + 说书人 6");
    }

    private static bool BookCannotLearn()
    {
        InnStaffSkillBook book = new InnStaffSkillBook();
        book.SetLevel(InnStaffRole.Storyteller, 2);
        return book.LevelOf(InnStaffRole.Storyteller) == 0;
    }

    // ── 声望入口 ───────────────────────────────────────

    private static void CheckReputationEntry()
    {
        // 声望只走 InnReputation.OnServed 一个口子，说书人的加成是它的参数
        // 第 23 周起带递减收益：taper = 1 − 0.7×Value/120
        InnReputation rep = new InnReputation(50f);
        CheckNear("接待一位涨 1.06（递减）", rep.OnServed(), 1.0625f);
        CheckNear("接待后到 51.06", rep.Value, 51.0625f);
        CheckNear("开讲接待涨 1.40", rep.OnServed(0.5f), 1.4043f);
        CheckNear("两次之后到 52.47", rep.Value, 52.4668f);

        // 顶到 120 时多出来的那份吃不到：返回值必须是**实际**涨了多少，
        // 否则日结会写一个没到账的数字
        InnReputation capped = new InnReputation(119.5f);
        CheckNear("快满时只吃到 0.5", capped.OnServed(0.5f), 0.5f);
        CheckNear("满了以后涨 0", capped.OnServed(0.5f), 0f);
        CheckNear("声望着顶不越界", capped.Value, InnReputation.Max);
    }

    // ── 与客池资产对齐 ─────────────────────────────────

    private static void CheckScholarAsset()
    {
        // 说书人靠字符串 id 在客池里找文人。资产改名而代码没改，
        // 表现是「每天白加一位客流却没人来」—— 这一条把它钉住
        GuestData scholar = AssetDatabase.LoadAssetAtPath<GuestData>(
            "Assets/Resources/Guests/guest_scholar.asset");
        Check("找得到文人资产", scholar != null, true);
        if (scholar == null)
        {
            return;
        }

        Check("文人 id 与常量一致", scholar.guestTypeId, InnStoryteller.ScholarGuestId);
        Check("文人是正派（敌对时招不来）", scholar.faction, GuestFaction.Orthodox);
        Check("文人房费高于普通旅人", scholar.roomFeeMultiplier > 1f, true);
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
