using System;

/// <summary>
/// 菜谱与客人关联规则（v1.1 方向七）。
///
/// 口径：**每道菜有偏爱客群（Recipe.crowd），合口味的菜上桌才兑现**。
/// 点菜权重已经在 InnMenu.WeightOf 里给了 ×3 的「更愿意点」；这里补的是
/// 「真吃到嘴里的回报」：上桌时多给一份赏钱、加一点当日满意度（接方向一的满意度口碑）。
/// - crowd == None 的家常菜谁都能吃，但不算任何人的「合口味」；
/// - 只有 crowd 与客人势力相同才算合口味；没吃到只是没奖，不设惩罚；
/// - 赏钱与菜钱同一刻入账（SettleKitchenOrder）；打烊没赶上的单没端上桌，自然也没有。
///
/// 设计约束：
/// - 阈值与数值全部从 <see cref="InnConfig"/> 传入，本类不读配置、不持状态；
/// - 判定只在这一处（InnDirector 与仿真都调这里），不要在两处各写一套比较；
/// - 纯 C#，无 UnityEngine 依赖，可进离线断言。
/// </summary>
public static class InnTasteRules
{
    /// <summary>这道菜是不是这位客人的「合口味」菜。</summary>
    public static bool Matches(Recipe recipe, GuestFaction faction)
    {
        return recipe != null
            && recipe.crowd != GuestFaction.None
            && recipe.crowd == faction;
    }

    /// <summary>合口味时上桌多给的赏钱；不合口味或配置为 0 时为 0。</summary>
    public static int Tip(Recipe recipe, GuestFaction faction, int tip)
    {
        return Matches(recipe, faction) ? Math.Max(0, tip) : 0;
    }

    /// <summary>合口味时上桌加的满意度；不合口味为 0，负配置按 0 处理（奖励不反噬）。</summary>
    public static float SatisfactionGain(Recipe recipe, GuestFaction faction, float gain)
    {
        return Matches(recipe, faction) ? Math.Max(0f, gain) : 0f;
    }
}
