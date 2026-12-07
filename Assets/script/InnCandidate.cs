using System;
using System.Collections.Generic;

/// <summary>
/// 招聘候选人（v0.5 第 15 周，第 5 步）。
///
/// ⚠️ **口径：手艺买断进店，不跟人走。**
/// 第 2 步把词条定成「按岗位存、请师傅是一次性花费、换人不退钱也不丢手艺」，
/// 存档里是 skillWaiter / skillCook 两个 int。这一步**不改这套语义**：
/// 候选人自带的等级在雇下时一次性写进店里的词条簿，和「请师傅」买的是同一种资产。
/// 所以「这个人有入门刀法」= 「花一次钱把入门刀法买进店」，解雇他手艺还在。
///
/// 为什么不改成「候选人 → 等级」的映射（第 2 步的注释留过这个口子）：
/// 那样要推翻面板 hint、存档 v7→v8、词条自检与两条词条的回本结论；
/// 而 demo 只有 10 天，玩家一天换一次人根本看不出「跟人走」的好处，
/// 先得到的是「钱花了、人走了、手艺没了」的挫败。取舍留在第 17 周踢馆之后再说。
///
/// **只浮动雇金，不浮动日薪**：日薪进了 PayDailyWages / WhoToCut / TotalWage /
/// DescribeWages / 仿真五处，改它会到处分叉；雇金只在 HireQuote / TryHire 一处。
///
/// **候选池不落盘**：每天早上按「天数 + 客栈等级 + 声望」确定性重刷，
/// 旧档不用兼容分支，F8 重开自然回到第一批。存档仍是 v7。
///
/// 纯 C#，不引用 UnityEngine。
/// </summary>
public sealed class InnCandidate
{
    /// <summary>池内序号（面板按钮按下时传回 TryHireCandidate）。</summary>
    public readonly int index;

    public readonly InnStaffRole role;

    public readonly string name;

    /// <summary>自带等级。无词条的岗位（掌柜 / 说书人 / 护院）恒为 0。</summary>
    public readonly int skillLevel;

    /// <summary>雇金溢价（两）：自带手艺折进雇金的那一截。</summary>
    public readonly int hirePremium;

    /// <summary>当天已被请走。请走后这一行变灰，不再出现在可雇列表里。</summary>
    public bool taken;

    public InnCandidate(int index, InnStaffRole role, string name, int skillLevel, int hirePremium)
    {
        this.index = index;
        this.role = role;
        this.name = name;
        this.skillLevel = skillLevel;
        this.hirePremium = hirePremium;
        this.taken = false;
    }
}

/// <summary>
/// 候选池数值（纯数据）。从 InnConfig 拷一份，让 <see cref="InnCandidates"/>
/// 不依赖 ScriptableObject —— 解锁边界与溢价的断言都能离线跑。
/// 构造请用命名参数：五个参数挨着写极易错序。
/// </summary>
public readonly struct InnCandidateRules
{
    public readonly int basePoolSize;
    public readonly int maxPoolSize;

    /// <summary>自带等级折算成雇金溢价的折扣。0.8 = 比「先雇白身再请师傅」便宜两成。</summary>
    public readonly float premiumRate;

    /// <summary>声望到这条线才可能刷出「入门」候选人。</summary>
    public readonly float skill1Reputation;

    /// <summary>声望到这条线才可能刷出「精通」候选人。</summary>
    public readonly float skill2Reputation;

    public InnCandidateRules(int basePoolSize, int maxPoolSize, float premiumRate,
        float skill1Reputation, float skill2Reputation)
    {
        this.basePoolSize = basePoolSize < 1 ? 1 : basePoolSize;
        this.maxPoolSize = maxPoolSize < this.basePoolSize ? this.basePoolSize : maxPoolSize;
        this.premiumRate = premiumRate < 0f ? 0f : (premiumRate > 1f ? 1f : premiumRate);
        this.skill1Reputation = skill1Reputation;
        // 门槛写反时把第二档抬到第一档之上，别让「精通」比「入门」更早出现
        this.skill2Reputation = skill2Reputation < this.skill1Reputation
            ? this.skill1Reputation
            : skill2Reputation;
    }
}

/// <summary>
/// 候选池的规则层（v0.5 第 15 周，第 5 步）。
///
/// **解锁分两条线**：客栈等级决定「每天来几位」（等级越高越有得挑），
/// 声望决定「来的人最多带几级功夫」（名声在外才有练家子肯来）。
/// 两条都不是数值放大器 —— 它们只改「选项的宽度」，不改日循环任何一笔钱。
///
/// **生成是纯函数**：同一种子（天 + 等级 + 声望）结果逐字一致，
/// 不碰 UnityEngine.Random，自检能离线断言「同参同果、异天异果」。
/// </summary>
public static class InnCandidates
{
    /// <summary>每个岗位一组名字。下标即 <see cref="InnStaffRole"/>，长度必须等于 RoleCount。</summary>
    private static readonly string[][] Names =
    {
        new[] { "阿福", "小顺", "三儿", "石头" },              // 店小二
        new[] { "灶生", "老丁", "阿肥", "勺子" },              // 厨子
        new[] { "钱先生", "周掌柜", "账房陈", "沈先生" },      // 掌柜
        new[] { "柳先生", "说书张", "苏秀才", "白先生" },      // 说书人
        new[] { "铁牛", "赵大", "石敢当", "刀疤李" }           // 护院
    };

    /// <summary>
    /// 抽岗位的权重：有词条的两个岗位更常出现，否则「技能预览」大半行都是空的。
    /// 顺序对应 Waiter / Cook / Steward / Storyteller / Guard。
    /// </summary>
    private static readonly int[] RoleWeights = { 3, 3, 2, 1, 1 };

    /// <summary>自检用：权重表长度必须和岗位数一致，否则加了岗位会静默漏掉。</summary>
    public static int WeightCount => RoleWeights.Length;

    public static int NameCountOf(InnStaffRole role)
    {
        int i = (int)role;
        return i >= 0 && i < Names.Length ? Names[i].Length : 0;
    }

    /// <summary>1 级 3 位、2 级 4 位、3 级起 5 位（封顶，别把面板撑爆）。</summary>
    public static int PoolSize(int rank, InnCandidateRules rules)
    {
        int size = rules.basePoolSize + InnRank.Clamp(rank) - InnRank.MinLevel;
        return size > rules.maxPoolSize ? rules.maxPoolSize : size;
    }

    /// <summary>声望能解锁的最高自带等级：0 / 1 / 2。</summary>
    public static int MaxSkillLevel(float reputation, InnCandidateRules rules)
    {
        if (reputation >= rules.skill2Reputation)
        {
            return InnStaffSkill.MaxLevel;
        }

        return reputation >= rules.skill1Reputation ? 1 : 0;
    }

    /// <summary>
    /// 自带 level 级手艺要加多少雇金。按「从 0 升到 level 的学费总和 × 折扣」算，
    /// 用 <see cref="InnStaffSkill.CostOf"/> 同一份价目表 —— 以后调学费，溢价跟着走。
    /// </summary>
    public static int PremiumOf(StaffSkillId id, int level, InnSkillRates rates, float rate)
    {
        if (id == StaffSkillId.None || level <= 0 || rate <= 0f)
        {
            return 0;
        }

        int cap = level > InnStaffSkill.MaxLevel ? InnStaffSkill.MaxLevel : level;
        int tuition = 0;
        for (int i = 1; i <= cap; i++)
        {
            tuition += InnStaffSkill.CostOf(id, i, rates);
        }

        return (int)Math.Floor(tuition * (rate > 1f ? 1f : rate));
    }

    /// <summary>这位候选人的雇金（不含当天工钱，工钱由 HireQuote 补）。</summary>
    public static int HireCost(InnCandidate candidate, InnPayrollRates rates)
    {
        return candidate == null
            ? 0
            : InnPayroll.HireCostOf(candidate.role, rates) + candidate.hirePremium;
    }

    /// <summary>
    /// 雇下他能给店里的词条簿涨几级。0 表示「花了溢价却买不到提升」——
    /// 面板要据此把按钮写死成「手艺已到顶」，不许玩家白花钱。
    /// </summary>
    public static int UpgradeGain(InnCandidate candidate, int currentLevel)
    {
        if (candidate == null)
        {
            return 0;
        }

        return candidate.skillLevel > currentLevel ? candidate.skillLevel - currentLevel : 0;
    }

    /// <summary>技能预览：面板第二列那句话。</summary>
    public static string SkillText(InnCandidate candidate, InnSkillRates rates)
    {
        if (candidate == null)
        {
            return string.Empty;
        }

        StaffSkillId id = InnStaffSkill.SkillOf(candidate.role);
        if (id == StaffSkillId.None)
        {
            return "本分活儿（这个岗位不带功夫）";
        }

        if (candidate.skillLevel <= 0)
        {
            return "白身 · 无手艺，雇金最低";
        }

        return $"{InnStaffSkill.SkillName(id)} {InnStaffSkill.LevelName(candidate.skillLevel)}　" +
               InnStaffSkill.Describe(id, candidate.skillLevel, rates);
    }

    /// <summary>面板候选段顶上那行小字：把「为什么今天只有这几位」说清楚。</summary>
    public static string HintText(int rank, float reputation, InnCandidateRules rules)
    {
        string tier = reputation >= rules.skill2Reputation
            ? "可能带精通"
            : reputation >= rules.skill1Reputation ? "可能带入门" : "只有白身";
        return $"{InnRank.Label(rank)} · 声望 {reputation:0}（{tier}）：每天来 " +
               $"{PoolSize(rank, rules)} 位，天亮换一批。";
    }

    /// <summary>
    /// 刷一批候选人。同参同果；异天、异等级、异声望都会换人。
    /// 池里**保证至少一位是有词条的岗位**，否则这一屏「技能预览」全成了「本分活儿」。
    /// </summary>
    public static List<InnCandidate> Generate(int day, int rank, float reputation,
        InnCandidateRules rules, InnSkillRates rates)
    {
        List<InnCandidate> list = new List<InnCandidate>();
        int size = PoolSize(rank, rules);
        int maxLevel = MaxSkillLevel(reputation, rules);
        HashSet<string> used = new HashSet<string>();

        Rng rng = new Rng { state = Seed(day, rank, reputation) };
        for (int i = 0; i < size; i++)
        {
            list.Add(MakeOne(i, ref rng, used, maxLevel, rules, rates));
        }

        bool anySkill = false;
        for (int i = 0; i < list.Count; i++)
        {
            if (InnStaffSkill.SkillOf(list[i].role) != StaffSkillId.None)
            {
                anySkill = true;
                break;
            }
        }

        if (!anySkill && list.Count > 0)
        {
            // 强制第一位是店小二：最便宜、有轻功，玩家第一天就能看懂「自带等级」是什么
            used.Remove(list[0].name);
            list[0] = MakeOne(0, ref rng, used, maxLevel, rules, rates, InnStaffRole.Waiter);
        }

        return list;
    }

    private static InnCandidate MakeOne(int index, ref Rng rng, HashSet<string> used,
        int maxLevel, InnCandidateRules rules, InnSkillRates rates,
        InnStaffRole forceRole = (InnStaffRole)(-1))
    {
        InnStaffRole role = forceRole != (InnStaffRole)(-1)
            ? forceRole
            : PickRole(ref rng);

        string[] names = Names[(int)role];
        string name = string.Empty;
        for (int attempt = 0; attempt < names.Length * 3; attempt++)
        {
            string pick = names[rng.Next() % names.Length];
            if (used.Add(pick))
            {
                name = pick;
                break;
            }
        }

        if (string.IsNullOrEmpty(name))
        {
            // 同岗位名字被抽干（高等级池 + 极端随机）：补一个不重复的序号名，不死循环
            name = "路人" + (index + 1);
            used.Add(name);
        }

        StaffSkillId id = InnStaffSkill.SkillOf(role);
        int level = 0;
        if (id != StaffSkillId.None && maxLevel > 0)
        {
            int roll = rng.Next() % 100;
            // 入门常见、精通稀有：40% 出 1 级、15% 出 2 级（门槛够时）
            if (roll >= 40 && maxLevel >= 1)
            {
                level = 1;
            }

            if (roll >= 85 && maxLevel >= 2)
            {
                level = 2;
            }
        }

        int premium = PremiumOf(id, level, rates, rules.premiumRate);
        return new InnCandidate(index, role, name, level, premium);
    }

    private static InnStaffRole PickRole(ref Rng rng)
    {
        int total = 0;
        for (int i = 0; i < RoleWeights.Length; i++)
        {
            total += RoleWeights[i];
        }

        int roll = rng.Next() % total;
        for (int i = 0; i < RoleWeights.Length; i++)
        {
            if (roll < RoleWeights[i])
            {
                return (InnStaffRole)i;
            }

            roll -= RoleWeights[i];
        }

        return InnStaffRole.Waiter;
    }

    private static uint Seed(int day, int rank, float reputation)
    {
        long raw = (long)day * 7919L + InnRank.Clamp(rank) * 131L
                   + (long)Math.Round(reputation * 10f) * 17L;
        return unchecked((uint)raw);
    }

    /// <summary>线性同余。不用 UnityEngine.Random，自检才能离线复现同一批人。</summary>
    private struct Rng
    {
        public uint state;

        public int Next()
        {
            state = unchecked(state * 1103515245u + 12345u);
            return (int)((state >> 16) & 0x7fff);
        }
    }
}
