/// <summary>
/// 护院（v0.5 第 15 周，第 4 步）。
///
/// ⚠️ **这一步只做了半个岗位**：护院真正的价值载体是「踢馆」，排在 v0.6 第 17 周
/// （有人上门踢馆、护院拦得住 / 拦不住），那时才补「控场」。
/// 现在能接的只有「闹事」这半个 —— 侠客饿着走人时声誉扣 5 点（差评只扣 3 点），
/// 护院在岗就把这 5 点压回 3 点：**店的名声护住了，客人的脾气照样砸**（满意度照扣）。
///
/// **为什么他没有前置条件**（不像说书人要「大堂茶座」）：
/// 说书人要一块讲台，摆不出茶座就开不了口；护院站在门口本身就是他的岗位，
/// 玩家不该为「他到底有没有在干活」再摆一件家具 —— 那正是第 17 周踢馆要解决的问题
/// （那时候才需要判「他拦不拦得住」）。所以现在：**在岗 = 干活**，一个 bool 就够。
///
/// **为什么他值不了几个钱**（实测见 doc/staff-skill.md 第 4 节）：
/// 闹事只在两种情况下发生 —— ① 有掌柜却没挂兵器房（侠客嫌粗陋，扭头就走）；
/// ② 床位满了。第二种谁的店都会遇到，但一天顶多一两位。
/// 布局配齐（有兵器房）之后闹事几乎清零，他在岗一分钱也多不出来。
/// 所以定价按「布局缺一件、正好需要他」那一档定，**不按「每天挡下几起」定**。
///
/// 纯 C#，不引用 UnityEngine。
/// </summary>
public static class InnGuard
{
    /// <summary>
    /// 闹事的声誉扣分，护院在岗时压回「差评」那一档。
    /// 判定只写这一处：<see cref="InnReputation.OnLost"/> 拿到的是一个已经算好的数，
    /// 它不关心护院是谁 —— 多一个入口就多一处会走偏的扣分。
    /// </summary>
    public static float TroubleLoss(float baseLoss, bool onDuty)
    {
        if (!onDuty)
        {
            return baseLoss;
        }

        // 只压「闹事比差评多出来的那一截」，不改变差评本身的 3 点。
        // 用 LossPerBadReview 而不是写死 3：以后调差评档，闹事档跟着走，不会两头对不上。
        return baseLoss > InnReputation.LossPerBadReview ? InnReputation.LossPerBadReview : baseLoss;
    }

    /// <summary>一起闹事他替店里挡下多少声誉（日报那一行用：5 − 3 = 2 点）。</summary>
    public static float SavedPerTrouble()
    {
        return InnReputation.LossPerTrouble - InnReputation.LossPerBadReview;
    }

    /// <summary>
    /// 踢馆拦不拦得住（第 17 周第 3 步，补上护院的后半个岗位）。
    /// 在岗**且**店里有兵器架才算拦得住：空手挡刀不合江湖逻辑，
    /// 也让「先花 25 两买兵器架」仍然是正解 —— 护院是止血贴，不是替代布局。
    /// 判定只写这一处，踢馆结算与伙计面板的状态列都读它。
    /// </summary>
    public static bool CanIntercept(bool onDuty, int armories)
    {
        return onDuty && armories > 0;
    }

    /// <summary>面板状态列：把「在岗但没兵器」和「在岗」分开写，免得玩家以为雇了就万事大吉。</summary>
    public static string StatusText(bool onDuty, int armories)
    {
        if (!onDuty)
        {
            return "未雇";
        }

        return armories > 0 ? "在岗 · 能拦踢馆" : "在岗 · 缺兵器架";
    }

    /// <summary>面板状态列 / 日结一行的短句。</summary>
    public static string StatusText(bool onDuty)
    {
        return onDuty ? "在岗" : "未雇";
    }

    /// <summary>雇人 toast 上那句「他来了之后会干什么」。</summary>
    public static string EffectText()
    {
        return $"侠客闹事时护住名声：声誉 −{InnReputation.LossPerTrouble:0} 压回 −{InnReputation.LossPerBadReview:0}（满意度照扣）";
    }
}
