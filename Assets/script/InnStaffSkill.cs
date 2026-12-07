using System.Collections.Generic;

/// <summary>
/// 武功词条（v0.5 第 15 周，第 2 步）。
/// 一个岗位一条主词条，**两条**：店小二 · 轻功、厨子 · 刀法。
/// 掌柜不给词条 —— 他的价值是「按标签分房」，是判断力不是身手，
/// 加一条「眼力」只会让「雇掌柜」这件事变成两条数值的乘积，反而看不清他在干什么。
/// </summary>
public enum StaffSkillId
{
    None = 0,
    Qinggong = 1,
    Daofa = 2
}

/// <summary>
/// 词条数值（纯数据）。从 InnConfig 拷一份进来，让 <see cref="InnStaffSkill"/>
/// 不依赖 ScriptableObject —— 花费、倍率、边界的自检都能在编辑器里纯逻辑跑到。
///
/// 构造参数按词条分组，调用时请用命名参数：八个参数挨着写极易错序。
/// </summary>
public readonly struct InnSkillRates
{
    public readonly int qinggongCost1;
    public readonly int qinggongCost2;
    public readonly int daofaCost1;
    public readonly int daofaCost2;

    /// <summary>轻功各级的移速倍率（1 = 不加速）。</summary>
    public readonly float qinggongMul1;
    public readonly float qinggongMul2;

    /// <summary>刀法各级给厨房的出菜速度加成（直接加在 1.6 的基速上）。</summary>
    public readonly float daofaBonus1;
    public readonly float daofaBonus2;

    public InnSkillRates(
        int qinggongCost1, int qinggongCost2,
        int daofaCost1, int daofaCost2,
        float qinggongMul1, float qinggongMul2,
        float daofaBonus1, float daofaBonus2)
    {
        this.qinggongCost1 = qinggongCost1;
        this.qinggongCost2 = qinggongCost2;
        this.daofaCost1 = daofaCost1;
        this.daofaCost2 = daofaCost2;
        this.qinggongMul1 = qinggongMul1;
        this.qinggongMul2 = qinggongMul2;
        this.daofaBonus1 = daofaBonus1;
        this.daofaBonus2 = daofaBonus2;
    }
}

/// <summary>
/// 武功词条的规则层（v0.5 第 15 周，第 2 步）。
///
/// **为什么要有词条**：第 1 步把「用人」定了价，但当时三个岗位还是「只有强弱没有差别」——
/// 店小二就是店小二，雇谁都一样。词条让同一个岗位有「练过」与「没练过」之分，
/// 也让第 5 步的招聘 UI 有东西可比较（候选人自带不同等级）。
///
/// **每条词条只改一处数值**，这是刻意的：
/// - 轻功 → 跑堂移速（`InnWaiter.Speed`）。**不做**「跨障碍」「同时接单」：
///   跨障碍要改 NavMesh 与家具碰撞语义（玩家摆的家具变成可以翻过去的东西，布置就没有意义了）；
///   同时接单会破坏「跑堂只有一双手」这条既有约束，日结的「小二引路 N 位」也会失去含义。
/// - 刀法 → 厨房出菜速度（`InnDirector.KitchenSpeed`）。**不做**「批量出菜」：
///   厨房是串行队列，一锅两份会让「做不过来要排队」这个第 11 周的核心体验消失。
///
/// 纯 C#，不引用 UnityEngine。
/// </summary>
public static class InnStaffSkill
{
    /// <summary>最高等级。「精通」再往上没有内容，别为了数字做大。</summary>
    public const int MaxLevel = 2;

    /// <summary>这条岗位有没有词条（掌柜没有）。</summary>
    public static StaffSkillId SkillOf(InnStaffRole role)
    {
        switch (role)
        {
            case InnStaffRole.Waiter: return StaffSkillId.Qinggong;
            case InnStaffRole.Cook: return StaffSkillId.Daofa;
            default: return StaffSkillId.None;
        }
    }

    /// <summary>词条名（面板与 toast 用）。</summary>
    public static string SkillName(StaffSkillId id)
    {
        switch (id)
        {
            case StaffSkillId.Qinggong: return "轻功";
            case StaffSkillId.Daofa: return "刀法";
            default: return "无";
        }
    }

    /// <summary>「店小二 · 轻功」。拼在一起比分成两栏读着顺。</summary>
    public static string FullName(InnStaffRole role)
    {
        StaffSkillId id = SkillOf(role);
        return id == StaffSkillId.None
            ? InnPayroll.RoleName(role)
            : $"{InnPayroll.RoleName(role)} · {SkillName(id)}";
    }

    /// <summary>等级名。0 级不叫「零级」，叫「未学」—— 玩家看到的是「还没教」。 </summary>
    public static string LevelName(int level)
    {
        switch (level)
        {
            case 1: return "入门";
            case 2: return "精通";
            default: return "未学";
        }
    }

    /// <summary>学到第 targetLevel 级要多少两。超过上限或没有词条返回 0。</summary>
    public static int CostOf(StaffSkillId id, int targetLevel, InnSkillRates rates)
    {
        if (targetLevel <= 0 || targetLevel > MaxLevel)
        {
            return 0;
        }

        switch (id)
        {
            case StaffSkillId.Qinggong:
                return targetLevel == 1 ? rates.qinggongCost1 : rates.qinggongCost2;
            case StaffSkillId.Daofa:
                return targetLevel == 1 ? rates.daofaCost1 : rates.daofaCost2;
            default:
                return 0;
        }
    }

    /// <summary>
    /// 轻功的移速倍率。未学时必须是**正好 1**（不是 0.99 也不是 1.01）——
    /// 乘在基础速度上，差一点点就会让「没学词条」的跑堂和旧版本行为不一致。
    /// </summary>
    public static float MoveSpeedMultiplier(int level, InnSkillRates rates)
    {
        switch (level)
        {
            case 1: return rates.qinggongMul1 > 0f ? rates.qinggongMul1 : 1f;
            case 2: return rates.qinggongMul2 > 0f ? rates.qinggongMul2 : 1f;
            default: return 1f;
        }
    }

    /// <summary>刀法给厨房的加成。未学 / 负数一律 0，加在基速上是「不变」。</summary>
    public static float KitchenBonus(int level, InnSkillRates rates)
    {
        switch (level)
        {
            case 1: return rates.daofaBonus1 > 0f ? rates.daofaBonus1 : 0f;
            case 2: return rates.daofaBonus2 > 0f ? rates.daofaBonus2 : 0f;
            default: return 0f;
        }
    }

    /// <summary>
    /// 一句效果描述，如「移速 2.2 → 2.9」「出菜 1.6 → 2.0 倍」。
    /// 传 0 级时描述的是**学了会怎样**（面板要告诉玩家买菜之前能得到什么）。
    /// </summary>
    public static string EffectText(StaffSkillId id, int level, InnSkillRates rates,
                                    float waiterBaseSpeed, float kitchenBaseSpeed)
    {
        int shown = level > 0 ? level : 1;   // 0 级也按 1 级展示效果
        switch (id)
        {
            case StaffSkillId.Qinggong:
            {
                float mul = MoveSpeedMultiplier(shown, rates);
                return $"移速 {waiterBaseSpeed:0.0} → {waiterBaseSpeed * mul:0.0}";
            }

            case StaffSkillId.Daofa:
            {
                float bonus = KitchenBonus(shown, rates);
                return $"出菜 {kitchenBaseSpeed:0.0} → {kitchenBaseSpeed + bonus:0.0} 倍速";
            }

            default:
                return "无";
        }
    }

    /// <summary>这个词条在这个等级下的效果说明（面板刷新用，别让 UI 自己算）。</summary>
    public static string Describe(StaffSkillId id, int level, InnSkillRates rates)
    {
        int shown = level > 0 ? level : 1;
        switch (id)
        {
            case StaffSkillId.Qinggong:
                return $"移速 ×{MoveSpeedMultiplier(shown, rates):0.00}";
            case StaffSkillId.Daofa:
                return $"出菜速度 +{KitchenBonus(shown, rates):0.0}";
            default:
                return "无";
        }
    }
}

/// <summary>
/// 词条等级簿（跟着存档走）。
///
/// 按**岗位**存而不是按「某个具体的人」存：现在雇人就是换一个岗位的状态，
/// 没有「张师傅 / 李师傅」这种个体。等第 5 步招聘 UI 出来、候选人自带等级时，
/// 这里会变成「候选人 → 等级」的映射，但**当前这一层不用提前抽象**。
///
/// 纯 C#，不引用 UnityEngine。
/// </summary>
public class InnStaffSkillBook
{
    private readonly int[] levels = new int[InnPayroll.RoleCount];

    public int LevelOf(InnStaffRole role)
    {
        int index = (int)role;
        return index >= 0 && index < levels.Length ? levels[index] : 0;
    }

    /// <summary>直接写等级（读档用）。超出 0–2 一律夹住，别让手改存档造出 9 级。</summary>
    public void SetLevel(InnStaffRole role, int level)
    {
        int index = (int)role;
        if (index < 0 || index >= levels.Length || InnStaffSkill.SkillOf(role) == StaffSkillId.None)
        {
            return;
        }

        levels[index] = level < 0 ? 0 : (level > InnStaffSkill.MaxLevel ? InnStaffSkill.MaxLevel : level);
    }

    /// <summary>词条 → 岗位。没有对应岗位（None / 脏 id）返回 −1。</summary>
    public static InnStaffRole RoleOf(StaffSkillId id)
    {
        switch (id)
        {
            case StaffSkillId.Qinggong: return InnStaffRole.Waiter;
            case StaffSkillId.Daofa: return InnStaffRole.Cook;
            default: return (InnStaffRole)(-1);
        }
    }

    /// <summary>新开一局：词条全部归零。</summary>
    public void Reset()
    {
        for (int i = 0; i < levels.Length; i++)
        {
            levels[i] = 0;
        }
    }

    /// <summary>写进存档（只写有词条的两个岗位）。</summary>
    public void Export(InnLayoutData layout)
    {
        if (layout == null)
        {
            return;
        }

        layout.skillWaiter = LevelOf(InnStaffRole.Waiter);
        layout.skillCook = LevelOf(InnStaffRole.Cook);
    }

    /// <summary>
    /// 读档。旧档没有这两个字段 → 读出 0 = 「都还没教」，正是新开一局的状态，
    /// 和势力好感的处理一样，不需要额外的版本分支。
    /// </summary>
    public void Import(InnLayoutData layout)
    {
        if (layout == null)
        {
            Reset();
            return;
        }

        SetLevel(InnStaffRole.Waiter, layout.skillWaiter);
        SetLevel(InnStaffRole.Cook, layout.skillCook);
    }

    /// <summary>「轻功 入门 / 刀法 未学」，日结或面板一行用。</summary>
    public string Describe()
    {
        List<string> parts = new List<string>();
        for (int i = 0; i < InnPayroll.RoleCount; i++)
        {
            InnStaffRole role = (InnStaffRole)i;
            StaffSkillId id = InnStaffSkill.SkillOf(role);
            if (id == StaffSkillId.None)
            {
                continue;
            }

            int level = LevelOf(role);
            if (level <= 0)
            {
                continue;
            }

            parts.Add($"{InnStaffSkill.SkillName(id)} {InnStaffSkill.LevelName(level)}");
        }

        return parts.Count == 0 ? "尚未教过功夫" : string.Join(" / ", parts);
    }
}
