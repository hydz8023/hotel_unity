using System.Collections.Generic;

/// <summary>一条委托的进度状态。</summary>
public class InnQuestState
{
    public InnQuest quest;
    public int progress;
    public bool done;

    public string Title => quest != null ? quest.title : string.Empty;

    public int Percent
    {
        get
        {
            if (quest == null || quest.target <= 0)
            {
                return 0;
            }

            int p = progress * 100 / quest.target;
            return p > 100 ? 100 : (p < 0 ? 0 : p);
        }
    }
}

/// <summary>
/// 委托进度账本：只做「喂事件 → 推进度 → 报完成」，不碰银两也不碰面板。
/// 发奖交给 <see cref="InnQuestBoard"/>，因此这里可以在 Editor 自检里纯逻辑跑通。
///
/// 进度不跨局：每次 <c>RestartSession</c> 都用 <see cref="InnQuestCatalog.BuildAll"/> 重开一份。
/// </summary>
public class InnQuestLog
{
    private readonly List<InnQuestState> states = new List<InnQuestState>();

    public InnQuestLog(IEnumerable<InnQuest> quests)
    {
        if (quests == null)
        {
            return;
        }

        foreach (InnQuest quest in quests)
        {
            if (quest == null)
            {
                continue;
            }

            states.Add(new InnQuestState { quest = quest });
        }
    }

    public IReadOnlyList<InnQuestState> States => states;

    public int TotalCount => states.Count;

    public int CompletedCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < states.Count; i++)
            {
                if (states[i].done)
                {
                    n++;
                }
            }

            return n;
        }
    }

    public InnQuestState Find(string id)
    {
        for (int i = 0; i < states.Count; i++)
        {
            if (states[i].quest != null && states[i].quest.id == id)
            {
                return states[i];
            }
        }

        return null;
    }

    /// <summary>
    /// 一位客人入住：推进「累计接待」与「指定类型」两类委托。
    /// 返回**本次刚完成**的委托（可能为空），由调用方发奖。
    /// </summary>
    public List<InnQuest> RegisterServe(string guestTypeId)
    {
        List<InnQuest> completed = new List<InnQuest>();
        for (int i = 0; i < states.Count; i++)
        {
            InnQuestState state = states[i];
            if (state.done || state.quest == null)
            {
                continue;
            }

            switch (state.quest.goal)
            {
                case InnQuestGoal.ServeTotal:
                    state.progress++;
                    break;
                case InnQuestGoal.ServeGuestType:
                    if (!string.IsNullOrEmpty(state.quest.guestTypeId) &&
                        state.quest.guestTypeId == guestTypeId)
                    {
                        state.progress++;
                    }

                    break;
                default:
                    continue;   // 日盈利/声誉类不靠接待推进
            }

            TryComplete(state, completed);
        }

        return completed;
    }

    /// <summary>一天结束：推进「单日盈利」与「声誉」两类委托（都取历史最好值）。</summary>
    public List<InnQuest> RegisterDay(int profit, int reputation)
    {
        List<InnQuest> completed = new List<InnQuest>();
        for (int i = 0; i < states.Count; i++)
        {
            InnQuestState state = states[i];
            if (state.done || state.quest == null)
            {
                continue;
            }

            switch (state.quest.goal)
            {
                case InnQuestGoal.DayProfit:
                    if (profit > state.progress)
                    {
                        state.progress = profit;
                    }

                    break;
                case InnQuestGoal.Reputation:
                    if (reputation > state.progress)
                    {
                        state.progress = reputation;
                    }

                    break;
                default:
                    continue;
            }

            TryComplete(state, completed);
        }

        return completed;
    }

    /// <summary>重开一局：清空全部进度。</summary>
    public void Reset()
    {
        for (int i = 0; i < states.Count; i++)
        {
            states[i].progress = 0;
            states[i].done = false;
        }
    }

    private static void TryComplete(InnQuestState state, List<InnQuest> completed)
    {
        if (state.done || state.quest == null || state.progress < state.quest.target)
        {
            return;
        }

        state.progress = state.quest.target;
        state.done = true;
        completed.Add(state.quest);
    }
}
