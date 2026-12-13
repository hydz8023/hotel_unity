using System.Collections.Generic;

/// <summary>一条委托的进度状态。</summary>
public class InnQuestState
{
    public InnQuest quest;
    public int progress;
    public bool done;

    /// <summary>前置委托没完成：锁着。锁着的委托不推进度，面板写「未解锁」。</summary>
    public bool locked;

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
/// 委托进度账本：只做「喂事实 → 推进度 → 报完成」，不碰银两也不碰面板。
/// 发奖交给 <see cref="InnQuestBoard"/>，因此这里可以在 Editor 自检里纯逻辑跑通。
///
/// 第 18 周加了两件东西，都只影响这里：
/// - **前置链**（`InnQuest.requiresId`）：前一条没完成，后一条锁着、不推进度；
/// - **快照类目标**（等级 / 扩建 / 风闻 / 事件）：不是累加，而是「当前值够不够」，
///   所以单独走 <see cref="RegisterMilestone"/> 与 <see cref="RegisterEvent"/>。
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

        RefreshLocks();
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

    /// <summary>这一章是不是全完成了（一章没有委托时算未完成，免得空章节自动通关）。</summary>
    public bool ChapterDone(int chapter)
    {
        bool any = false;
        for (int i = 0; i < states.Count; i++)
        {
            InnQuestState state = states[i];
            if (state.quest == null || state.quest.chapter != chapter)
            {
                continue;
            }

            any = true;
            if (!state.done)
            {
                return false;
            }
        }

        return any;
    }

    /// <summary>已完成章节数（主线进度看这个）。</summary>
    public int ChapterDoneCount
    {
        get
        {
            int n = 0;
            for (int c = 1; c <= InnStory.ChapterCount; c++)
            {
                if (ChapterDone(c))
                {
                    n++;
                }
            }

            return n;
        }
    }

    /// <summary>当前该做的主线章节：第一章没完成就是 1，全完成则返回 0。</summary>
    public int CurrentChapter
    {
        get
        {
            for (int c = 1; c <= InnStory.ChapterCount; c++)
            {
                if (!ChapterDone(c))
                {
                    return c;
                }
            }

            return 0;
        }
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
            if (state.done || state.locked || state.quest == null)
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
                    continue;   // 日盈利/声誉/快照类不靠接待推进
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
            if (state.done || state.locked || state.quest == null)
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

    /// <summary>
    /// 快照类目标：等级 / 扩建次数 / 风闻已读 / 包打听入职 / 昨夜动向份数。
    /// 这些都是「当前值」而不是「增量」，所以直接覆盖进度，重复调用不会虚增。
    /// 后两个参数给默认值，旧调用点与旧自检不用改。
    /// </summary>
    public List<InnQuest> RegisterMilestone(int rank, int expandCount, int rumorRead,
        bool analystHired = false, int nightIntelRead = 0)
    {
        List<InnQuest> completed = new List<InnQuest>();
        for (int i = 0; i < states.Count; i++)
        {
            InnQuestState state = states[i];
            if (state.done || state.locked || state.quest == null)
            {
                continue;
            }

            switch (state.quest.goal)
            {
                case InnQuestGoal.Rank:
                    state.progress = rank;
                    break;
                case InnQuestGoal.ExpandCount:
                    state.progress = expandCount;
                    break;
                case InnQuestGoal.RumorRead:
                    state.progress = rumorRead;
                    break;
                case InnQuestGoal.AnalystHired:
                    state.progress = analystHired ? 1 : 0;
                    break;
                case InnQuestGoal.NightIntelRead:
                    state.progress = nightIntelRead;
                    break;
                default:
                    continue;
            }

            TryComplete(state, completed);
        }

        return completed;
    }

    /// <summary>完成过一次指定事件（第 18 周只有踢馆用到）。</summary>
    public List<InnQuest> RegisterEvent(string eventId)
    {
        List<InnQuest> completed = new List<InnQuest>();
        if (string.IsNullOrEmpty(eventId))
        {
            return completed;
        }

        for (int i = 0; i < states.Count; i++)
        {
            InnQuestState state = states[i];
            if (state.done || state.locked || state.quest == null)
            {
                continue;
            }

            if (state.quest.goal != InnQuestGoal.EventCleared ||
                state.quest.eventId != eventId)
            {
                continue;
            }

            state.progress++;
            TryComplete(state, completed);
        }

        return completed;
    }

    /// <summary>重开一局：清空全部进度与解锁状态。</summary>
    public void Reset()
    {
        for (int i = 0; i < states.Count; i++)
        {
            states[i].progress = 0;
            states[i].done = false;
        }

        RefreshLocks();
    }

    /// <summary>按「前置是否完成」重算锁定状态。每次有委托完成都要重算一次。</summary>
    private void RefreshLocks()
    {
        for (int i = 0; i < states.Count; i++)
        {
            InnQuestState state = states[i];
            if (state.quest == null)
            {
                state.locked = false;
                continue;
            }

            // 章节门：第 N 章要等第 N-1 章全完成才开。
            // 面板只渲染「当前章」，所以不锁的话，玩家会看不见却照拿奖励（声誉 70 这类
            // 快照目标第一天就可能满足）—— 那是白送钱，不是主线。
            if (state.quest.chapter > 1 && !ChapterDone(state.quest.chapter - 1))
            {
                state.locked = true;
                continue;
            }

            if (!state.quest.HasRequirement)
            {
                state.locked = false;
                continue;
            }

            InnQuestState required = Find(state.quest.requiresId);
            state.locked = required == null || !required.done;
        }
    }

    private void TryComplete(InnQuestState state, List<InnQuest> completed)
    {
        if (state.done || state.locked || state.quest == null || state.progress < state.quest.target)
        {
            return;
        }

        state.progress = state.quest.target;
        state.done = true;
        completed.Add(state.quest);

        // 完成可能解开后面那一条，立刻重算，别等下一次 tick
        RefreshLocks();
    }
}
