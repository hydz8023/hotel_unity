using System;

/// <summary>
/// 钱庄（第 13 周，基础版）。**纯 C#，不碰 UnityEngine、不碰钱包** ——
/// 这里只记「欠多少、每天利息多少、还能借多少」，进出银两由 <see cref="InnDirector"/> 负责。
///
/// 为什么要有贷款：v0.4 的瓶颈是「想扩建 + 想买床 + 想换菜单，钱只够做一件」。
/// 贷款把「先熬过去」变成一种可选的赌注 —— 借 200 两今天就能多开两间房，
/// 但每天日息会从日结里扣，生意没起色就是慢性失血。
///
/// 刻意**不做**的东西：还款期限、催收、抵押、信用分。demo 里只需要一个
/// 「借了要还、不还会滚利息」的闭环，加期限只会让玩家在结算日突然崩盘。
/// </summary>
public class InnBank
{
    /// <summary>当前欠款本金（两）。利息滚存也会加到这里。</summary>
    public int Principal { get; private set; }

    /// <summary>日息（0.02 = 每天 2%）。由 InnConfig.loanDailyRate 注入。</summary>
    public float DailyRate { get; set; }

    /// <summary>今天该付的利息（向上取整：欠 1 两也要付 1 两，免得出现永远还不完的碎利息）。</summary>
    public int InterestDue
    {
        get
        {
            if (Principal <= 0 || DailyRate <= 0f)
            {
                return 0;
            }

            int due = (int)Math.Ceiling(Principal * DailyRate);
            return due < 1 ? 1 : due;
        }
    }

    public bool HasDebt => Principal > 0;

    /// <summary>按给定额度还能借多少。</summary>
    public int Available(int loanLimit)
    {
        int room = loanLimit - Principal;
        return room > 0 ? room : 0;
    }

    /// <summary>
    /// 借一笔。**只改账本**，钱包由调用方加钱。
    /// 返回 false 表示超额（额度不够 / 金额非法），此时账本不变。
    /// </summary>
    public bool TryBorrow(int amount, int loanLimit)
    {
        if (amount <= 0)
        {
            return false;
        }

        if (amount > Available(loanLimit))
        {
            return false;
        }

        Principal += amount;
        return true;
    }

    /// <summary>还一笔。超过欠款时按欠款封顶（多还的部分不该凭空消失，所以调用方要按返回值扣钱）。</summary>
    public int Repay(int amount)
    {
        if (amount <= 0 || Principal <= 0)
        {
            return 0;
        }

        int paid = amount < Principal ? amount : Principal;
        Principal -= paid;
        return paid;
    }

    /// <summary>钱不够付利息时把利息滚进本金（复利）。</summary>
    public void RollInterest(int amount)
    {
        if (amount > 0)
        {
            Principal += amount;
        }
    }

    /// <summary>F8 重开一局：债务清零（银两本来就不跨局，债也不该跨局）。</summary>
    public void Reset()
    {
        Principal = 0;
    }

    /// <summary>面板与日结共用的一句话。</summary>
    public string Describe(int loanLimit)
    {
        if (Principal <= 0)
        {
            return $"无欠款｜可借 {Available(loanLimit)} 两（额度 {loanLimit}）";
        }

        return $"欠 {Principal} 两｜日息 {InterestDue} 两｜可借 {Available(loanLimit)} 两（额度 {loanLimit}）";
    }
}
