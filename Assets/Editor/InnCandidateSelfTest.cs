using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 招聘候选人自检（v0.5 第 15 周，第 5 步）。菜单 **Tools/客栈/自检 招聘候选人**。
///
/// 这一层全是纯逻辑：生成是确定性纯函数、溢价只读词条价目表，
/// 所以不需要场景、不需要 InnDirector，Editor 里直接跑。
/// 断言里有三条「对齐守卫」故意钉住别的系统：岗位数、护院无词条、存档版本。
/// 第 5 步不许动存档 —— 谁要是把它改成 v8，这里立刻红。
/// </summary>
public static class InnCandidateSelfTest
{
    private static int passed;
    private static readonly List<string> Failures = new List<string>();

    /// <summary>和 InnConfig.asset 的默认值一致。改那边的数就要改这里。</summary>
    private static readonly InnCandidateRules Rules = new InnCandidateRules(
        basePoolSize: 3, maxPoolSize: 5, premiumRate: 0.8f,
        skill1Reputation: 60f, skill2Reputation: 85f);

    private static readonly InnSkillRates Skills = new InnSkillRates(
        20, 45, 15, 35, 1.3f, 1.6f, 0.4f, 0.8f);

    private static readonly InnPayrollRates Rates = new InnPayrollRates(
        15, 6, 10, 4, 25, 8, 20, 6, 8, 3);

    [MenuItem("Tools/客栈/自检 招聘候选人")]
    public static void Run()
    {
        passed = 0;
        Failures.Clear();

        CheckRules();
        CheckTables();
        CheckPoolSize();
        CheckUnlock();
        CheckPremium();
        CheckGeneration();
        CheckHiring();
        CheckAlignment();
        CheckTradeoff();

        if (Failures.Count == 0)
        {
            Debug.Log($"[自检 招聘候选人] 全部通过：{passed} 条断言");
            return;
        }

        for (int i = 0; i < Failures.Count; i++)
        {
            Debug.LogError($"[自检 招聘候选人] {Failures[i]}");
        }

        Debug.LogError($"[自检 招聘候选人] 通过 {passed} 条，失败 {Failures.Count} 条");
    }

    // ── 构造参数的钳制：Inspector 里手填错数不该造出负人数 ──
    private static void CheckRules()
    {
        InnCandidateRules r = new InnCandidateRules(0, 0, 1.5f, 90f, 60f);
        Check("池下限钳到 1", r.basePoolSize, 1);
        Check("池上限不低于下限", r.maxPoolSize, 1);
        Check("折扣上限钳到 1", r.premiumRate, 1f);
        Check("门槛写反时精通不早于入门", r.skill2Reputation, 90f);

        InnCandidateRules neg = new InnCandidateRules(3, 5, -0.2f, 60f, 85f);
        Check("折扣下限钳到 0", neg.premiumRate, 0f);
    }

    // ── 名字表与权重表：加了岗位却忘了补表，面板会取到空名字 ──
    private static void CheckTables()
    {
        Check("权重表长度 = 岗位数", InnCandidates.WeightCount, InnPayroll.RoleCount);
        for (int i = 0; i < InnPayroll.RoleCount; i++)
        {
            Check($"名字表[{i}] 至少 3 个", InnCandidates.NameCountOf((InnStaffRole)i) >= 3, true);
        }

        List<InnCandidate> list = InnCandidates.Generate(3, 2, 70f, Rules, Skills);
        for (int i = 0; i < list.Count; i++)
        {
            Check($"候选人 {i} 有名字", string.IsNullOrEmpty(list[i].name), false);
        }
    }

    // ── 等级决定「来几位」──
    private static void CheckPoolSize()
    {
        Check("1 级 3 位", InnCandidates.PoolSize(1, Rules), 3);
        Check("2 级 4 位", InnCandidates.PoolSize(2, Rules), 4);
        Check("3 级 5 位", InnCandidates.PoolSize(3, Rules), 5);
        Check("4 级仍是 5 位（封顶）", InnCandidates.PoolSize(4, Rules), 5);
        Check("等级 0 钳到 1 级", InnCandidates.PoolSize(0, Rules), 3);
        Check("等级 99 钳到 4 级", InnCandidates.PoolSize(99, Rules), 5);
    }

    // ── 声望决定「最多带几级」：59/60、84/85 是两侧边界 ──
    private static void CheckUnlock()
    {
        Check("声望 0 只有白身", InnCandidates.MaxSkillLevel(0f, Rules), 0);
        Check("59 仍只有白身", InnCandidates.MaxSkillLevel(59f, Rules), 0);
        Check("60 解锁入门", InnCandidates.MaxSkillLevel(60f, Rules), 1);
        Check("84 仍是入门", InnCandidates.MaxSkillLevel(84f, Rules), 1);
        Check("85 解锁精通", InnCandidates.MaxSkillLevel(85f, Rules), 2);
        Check("100 仍是精通（上限 2）", InnCandidates.MaxSkillLevel(100f, Rules), 2);
    }

    // ── 溢价：只读 InnStaffSkill.CostOf，不另写一份价目表 ──
    private static void CheckPremium()
    {
        Check("无词条岗位溢价 0", InnCandidates.PremiumOf(StaffSkillId.None, 2, Skills, 0.8f), 0);
        Check("白身溢价 0", InnCandidates.PremiumOf(StaffSkillId.Qinggong, 0, Skills, 0.8f), 0);
        Check("折扣 0 溢价 0", InnCandidates.PremiumOf(StaffSkillId.Qinggong, 2, Skills, 0f), 0);
        Check("轻功入门溢价 16", InnCandidates.PremiumOf(StaffSkillId.Qinggong, 1, Skills, 0.8f), 16);
        Check("轻功精通溢价 52", InnCandidates.PremiumOf(StaffSkillId.Qinggong, 2, Skills, 0.8f), 52);
        Check("刀法入门溢价 12", InnCandidates.PremiumOf(StaffSkillId.Daofa, 1, Skills, 0.8f), 12);
        Check("刀法精通溢价 40", InnCandidates.PremiumOf(StaffSkillId.Daofa, 2, Skills, 0.8f), 40);
        Check("折扣 1 = 全额学费", InnCandidates.PremiumOf(StaffSkillId.Qinggong, 2, Skills, 1f), 65);
        Check("折扣 >1 也钳到全额", InnCandidates.PremiumOf(StaffSkillId.Qinggong, 2, Skills, 2f), 65);
    }

    // ── 生成：纯函数、结构合法、当天不重名 ──
    private static void CheckGeneration()
    {
        List<InnCandidate> a = InnCandidates.Generate(7, 2, 70f, Rules, Skills);
        List<InnCandidate> b = InnCandidates.Generate(7, 2, 70f, Rules, Skills);
        Check("同参同果", Signature(a), Signature(b));
        Check("异天换人", Signature(a) == Signature(InnCandidates.Generate(8, 2, 70f, Rules, Skills)), false);
        Check("异等级换人", Signature(a) == Signature(InnCandidates.Generate(7, 4, 70f, Rules, Skills)), false);
        Check("异声望换人", Signature(a) == Signature(InnCandidates.Generate(7, 2, 95f, Rules, Skills)), false);

        Check("池大小 = PoolSize", a.Count, InnCandidates.PoolSize(2, Rules));
        for (int i = 0; i < a.Count; i++)
        {
            Check($"序号 {i} 连续", a[i].index, i);
            Check($"岗位 {i} 合法", (int)a[i].role >= 0 && (int)a[i].role < InnPayroll.RoleCount, true);
            Check($"名字 {i} 非空", string.IsNullOrEmpty(a[i].name), false);
            Check($"初始未被请走 {i}", a[i].taken, false);
        }

        HashSet<string> names = new HashSet<string>();
        bool dup = false;
        for (int i = 0; i < a.Count; i++)
        {
            if (!names.Add(a[i].name))
            {
                dup = true;
            }
        }

        Check("池内不重名", dup, false);

        bool anySkill = false;
        for (int i = 0; i < a.Count; i++)
        {
            if (InnStaffSkill.SkillOf(a[i].role) != StaffSkillId.None)
            {
                anySkill = true;
            }
        }

        Check("至少一位有词条的岗位", anySkill, true);

        // 声望没到门槛时，全池必须都是白身（不能靠随机漏出练家子）
        List<InnCandidate> low = InnCandidates.Generate(2, 4, 50f, Rules, Skills);
        int lowMax = 0;
        for (int i = 0; i < low.Count; i++)
        {
            lowMax = low[i].skillLevel > lowMax ? low[i].skillLevel : lowMax;
        }

        Check("声望 50 时全池 0 级", lowMax, 0);

        // 无词条的岗位不许凭空带手艺，也不许收溢价（第 4.6 节：护院天然最弱）
        bool noSkillClean = true;
        for (int d = 1; d <= 20; d++)
        {
            List<InnCandidate> batch = InnCandidates.Generate(d, 4, 95f, Rules, Skills);
            for (int i = 0; i < batch.Count; i++)
            {
                if (InnStaffSkill.SkillOf(batch[i].role) == StaffSkillId.None &&
                    (batch[i].skillLevel != 0 || batch[i].hirePremium != 0))
                {
                    noSkillClean = false;
                }
            }
        }

        Check("20 批里无词条岗位恒 0 级 / 0 溢价", noSkillClean, true);
        Check("护院无词条", InnStaffSkill.SkillOf(InnStaffRole.Guard), StaffSkillId.None);
    }

    // ── 报价与「买不到提升」的判定 ──
    private static void CheckHiring()
    {
        Check("空候选人报价 0", InnCandidates.HireCost(null, Rates), 0);

        InnCandidate plain = new InnCandidate(0, InnStaffRole.Waiter, "阿福", 0, 0);
        InnCandidate q1 = new InnCandidate(1, InnStaffRole.Waiter, "小顺", 1, 16);
        InnCandidate d2 = new InnCandidate(2, InnStaffRole.Cook, "灶生", 2, 40);

        Check("白身店小二 = 基础雇金", InnCandidates.HireCost(plain, Rates), 15);
        Check("入门轻功 = 15 + 16", InnCandidates.HireCost(q1, Rates), 31);
        Check("精通刀法 = 10 + 40", InnCandidates.HireCost(d2, Rates), 50);

        Check("空候选人无提升", InnCandidates.UpgradeGain(null, 0), 0);
        Check("0 级升 0 级无提升", InnCandidates.UpgradeGain(plain, 0), 0);
        Check("1 级对 0 级涨 1", InnCandidates.UpgradeGain(q1, 0), 1);
        Check("1 级对 1 级无提升", InnCandidates.UpgradeGain(q1, 1), 0);
        Check("1 级对 2 级无提升", InnCandidates.UpgradeGain(q1, 2), 0);
        Check("2 级对 0 级涨 2", InnCandidates.UpgradeGain(d2, 0), 2);

        Check("白身预览写白身", InnCandidates.SkillText(plain, Skills).Contains("白身"), true);
        Check("带级预览写词条名", InnCandidates.SkillText(q1, Skills).Contains("轻功"), true);
        Check("带级预览写效果", InnCandidates.SkillText(q1, Skills).Contains("×1.30"), true);
        InnCandidate guard = new InnCandidate(0, InnStaffRole.Guard, "铁牛", 0, 0);
        Check("无词条岗位预览写本分", InnCandidates.SkillText(guard, Skills).Contains("本分"), true);
        Check("提示写等级名", InnCandidates.HintText(3, 90f, Rules).Contains("中级客栈"), true);
        Check("提示写人数", InnCandidates.HintText(3, 90f, Rules).Contains("5 位"), true);
    }

    // ── 对齐守卫：这一步不许悄悄改别的系统 ──
    private static void CheckAlignment()
    {
        Check("岗位数仍是 5", InnPayroll.RoleCount, 5);
        Check("词条上限仍是 2", InnStaffSkill.MaxLevel, 2);
        Check("等级钳到 1", InnRank.Clamp(0), 1);
        Check("等级钳到 4", InnRank.Clamp(99), 4);
        Check("存档版本 ≥8（候选池不落盘，第 17 周起带正邪秤）", InnLayoutData.CurrentVersion >= 8, true);
    }

    // ── 取舍本身：一次付清比「先雇白身再请师傅」便宜，但不是白送 ──
    private static void CheckTradeoff()
    {
        int q1Premium = InnCandidates.PremiumOf(StaffSkillId.Qinggong, 1, Skills, 0.8f);
        int d2Premium = InnCandidates.PremiumOf(StaffSkillId.Daofa, 2, Skills, 0.8f);
        Check("入门溢价低于单独请师傅", q1Premium < InnStaffSkill.CostOf(StaffSkillId.Qinggong, 1, Skills), true);
        Check("精通溢价低于两级学费", d2Premium < 15 + 35, true);
        Check("溢价不是白送", q1Premium > 0 && d2Premium > 0, true);
    }

    private static string Signature(List<InnCandidate> list)
    {
        List<string> parts = new List<string>();
        for (int i = 0; i < list.Count; i++)
        {
            InnCandidate c = list[i];
            parts.Add($"{c.index}/{c.role}/{c.name}/{c.skillLevel}/{c.hirePremium}");
        }

        return string.Join("|", parts);
    }

    private static void Check(string label, int actual, int expected)
    {
        if (actual == expected)
        {
            passed++;
            return;
        }

        Failures.Add($"{label}：期望 {expected}，实际 {actual}");
    }

    private static void Check(string label, bool actual, bool expected)
    {
        Check(label, actual ? 1 : 0, expected ? 1 : 0);
    }

    private static void Check(string label, string actual, string expected)
    {
        if (string.Equals(actual, expected))
        {
            passed++;
            return;
        }

        Failures.Add($"{label}：期望「{expected}」，实际「{actual}」");
    }

    private static void Check(string label, StaffSkillId actual, StaffSkillId expected)
    {
        Check(label, (int)actual, (int)expected);
    }

    private static void Check(string label, float actual, float expected)
    {
        if (actual > expected - 0.005f && actual < expected + 0.005f)
        {
            passed++;
            return;
        }

        Failures.Add($"{label}：期望 {expected:0.###}，实际 {actual:0.###}");
    }
}
