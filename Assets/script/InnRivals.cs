using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// 镇上的对手客栈群（v0.5 第 16 周：从一家扩到两家）。
/// 纯 C#，不碰 UnityEngine —— 分流算法在自检与仿真里都能直接跑。
///
/// **口径：并行算份额、串行分额度。**
/// 每家都按「本镇总客流 × 自己的声誉份额」独立算想抢几位（和单家时的 <see cref="InnRival.TakeGuests"/> 完全同口径），
/// 但真正到手的额度按顺序发：悦来（老店）先拿，醉仙楼只能拿剩下的。
/// 两家合计最多分走 townFlow − 1 位 —— 至少留 1 位给玩家，和单家时一样。
///
/// 为什么不让第二家从「悦来挑剩的」里按自己的份额再算一遍：那样第二家永远只能抢到零头
/// （8 位客 → 悦来拿 1 位 → 剩 7 位 × 6% = 0 位），面板上写着「醉仙楼」却一辈子不分客，
/// 玩家根本看不出第二家存在。并行算份额让它俩在同一把尺子上竞争，串行分额度只用来
/// 保证「先来后到」和不把玩家挤没。
///
/// 两家性格差异走数值：悦来是老店，基准份额高、声誉高、成长慢；醉仙楼菜品出名，
/// 起点低但成长快、对声誉差更敏感 —— 开局悦来占大头，放着不管会被醉仙楼反超。
/// </summary>
public class InnRivals
{
    private readonly List<InnRival> rivals = new List<InnRival>();
    private readonly List<int> takenToday = new List<int>();

    public InnRivals(params InnRival[] entries)
    {
        if (entries != null)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i] != null)
                {
                    rivals.Add(entries[i]);
                    takenToday.Add(0);
                }
            }
        }
    }

    /// <summary>
    /// 按默认配置建三家（config 缺失时的兜底，数值与 InnConfig.asset 一致）。
    /// 第 3 家黑店型（第 20 周）：声誉低但抢得凶、涨得快、造谣反噬重、夜里会来摸店 ——
    /// 它的威胁不在白日分流那一栏，而在「不管它，夜里就别想安稳」。
    /// </summary>
    public static InnRivals CreateDefault()
    {
        return new InnRivals(
            new InnRival("悦来客栈", 70f, 1.2f, 0.06f, 0.004f, 1f, 0.12f),
            new InnRival("醉仙楼", 55f, 1.8f, 0.03f, 0.006f, 1f, 0.18f),
            new InnRival("黑风栈", 40f, 2.4f, 0.09f, 0.005f, 1.5f, 0.35f));
    }

    public IReadOnlyList<InnRival> All => rivals;

    public int Count => rivals.Count;

    /// <summary>
    /// 各家后厨的招牌：偷菜成功时按目标抄对应的那道（第 20 周）。
    /// 三家三道，不再所有对手都掉同一道菜；索引越界兜回老店那道，不让读档脏值炸掉。
    /// </summary>
    public static string SignatureRecipeId(int rivalIndex)
    {
        switch (rivalIndex)
        {
            case 1: return RecipeCatalog.DrunkenFish;
            case 2: return RecipeCatalog.Pork;
            default: return RecipeCatalog.WineChicken;
        }
    }

    /// <summary>第一家（老店）。日结/HUD 的旧字段仍指它，兼容第 7 周以来的口径。</summary>
    public InnRival Primary => rivals.Count > 0 ? rivals[0] : null;

    /// <summary>今天共被分走几位（= InnDirector.stolenToday）。</summary>
    public int TotalStolen { get; private set; }

    /// <summary>第 index 家今天实际分走几位。越界返回 0。</summary>
    public int TakenBy(int index)
    {
        return index >= 0 && index < takenToday.Count ? takenToday[index] : 0;
    }

    /// <summary>
    /// 本镇客流分账。每家按原 townFlow 算 want，按先后顺序发放剩余额度。
    /// 返回总分流数；至少给玩家留 1 位。
    /// </summary>
    public int TakeGuests(int townFlow, float playerReputation)
    {
        TotalStolen = 0;
        for (int i = 0; i < takenToday.Count; i++)
        {
            takenToday[i] = 0;
        }

        if (townFlow <= 0)
        {
            return 0;
        }

        int roomForRivals = Math.Max(0, townFlow - 1);
        for (int i = 0; i < rivals.Count; i++)
        {
            // v1.1 方向二：已关门（声誉见底）的对手不再分客，也不占额度
            if (rivals[i].IsRetired)
            {
                takenToday[i] = 0;
                continue;
            }

            // 额度剩多少就最多给这家多少；想抢的份额仍按「本镇总客流」算，不按剩余人数
            int quota = Math.Max(0, roomForRivals - TotalStolen);
            int taken = rivals[i].TakeGuests(townFlow, playerReputation, quota);
            takenToday[i] = taken;
            TotalStolen += taken;
        }

        return TotalStolen;
    }

    /// <summary>跨日：每家按自己的性格成长。醉仙楼涨得更快，放着不管会被反超；已关门的对手不涨。</summary>
    public void AdvanceDay()
    {
        for (int i = 0; i < rivals.Count; i++)
        {
            rivals[i].AdvanceDay();
        }
    }

    /// <summary>
    /// 日结/面板用的一行：各家的实际分流占比（不是名义份额 —— 额度被前一家占了时，
    /// 名义份额会大于实际到手数，写进面板会让玩家以为算错了）。
    /// </summary>
    public string DescribeAll(int townFlow, float playerReputation)
    {
        if (rivals.Count == 0)
        {
            return string.Empty;
        }

        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < rivals.Count; i++)
        {
            if (i > 0)
            {
                sb.Append("；");
            }

            if (rivals[i].IsRetired)
            {
                sb.Append($"{rivals[i].Name} 已关门");
                continue;
            }

            int percent = townFlow > 0 ? (int)(takenToday[i] * 100f / townFlow + 0.5f) : 0;
            sb.Append($"{rivals[i].Name} {takenToday[i]} 位（{percent}%）");
        }

        return sb.ToString();
    }
}
