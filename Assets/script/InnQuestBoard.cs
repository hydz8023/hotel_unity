using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// 委托板：把 <see cref="InnQuestLog"/> 的完成事件换成实际奖励（银两 / 声誉 / 单件家具），
/// 并给 <see cref="QuestPanel"/> 拼展示文本。
///
/// 为什么不挂在场景里：沿用 <see cref="InnPlaytestLog"/> 的自举方式（AfterSceneLoad 自建对象并轮询
/// <see cref="InnDirector.Instance"/>），这样加这套系统不需要动场景 YAML，也不会因为场景里忘了挂而静默失效。
///
/// 家具奖励刻意**不自动摆放**：玩家很可能正拖着另一件家具，突然手里多出一个半透明物件会打断操作。
/// 完成时进待领队列，按 <c>G</c> 才进入放置预览；按 Esc 取消不会丢，会重新回到队列里。
/// </summary>
public class InnQuestBoard : MonoBehaviour
{
    private class FurnitureReward
    {
        public string id;
        public string displayName;
        public string questTitle;
    }

    private const float AnnounceCooldown = 0.2f;

    public static InnQuestBoard Instance { get; private set; }

    private readonly List<FurnitureReward> pending = new List<FurnitureReward>();

    private InnQuestLog log;
    private InnDirector director;
    private PlacementPreview preview;
    private FurnitureReward inFlight;
    private int sessionId = int.MinValue;
    private int announcedChapters;
    private float nextAnnounceTime;

    /// <summary>待领取的家具件数。</summary>
    public int PendingCount => pending.Count;

    /// <summary>委托进度账本（只读；QuestPanel 与自检用）。</summary>
    public InnQuestLog Log => log;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        GameObject go = new GameObject("[InnQuestBoard]");
        DontDestroyOnLoad(go);
        go.AddComponent<InnQuestBoard>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        log = new InnQuestLog(InnQuestCatalog.BuildAll());
    }

    private void OnDestroy()
    {
        Unsubscribe();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        SyncDirector();

        if (director != null && director.SessionId != sessionId)
        {
            sessionId = director.SessionId;
            ResetForNewSession();
        }

        // 快照类目标（等级 / 扩建 / 风闻）不是事件驱动的：等级在账房面板里改、扩建在 HUD 按钮上改、
        // 风闻随时可能读一条。0.5 秒对一次当前值，比在三个地方各挂一次回调稳 —— 漏挂一处就永远不动。
        if (Time.frameCount % 30 == 0)
        {
            EvaluateMilestones();
        }

        if (pending.Count > 0 && Input.GetKeyDown(KeyCode.G) && CanClaim())
        {
            ClaimPending();
        }
    }

    /// <summary>把「当前值」喂给委托账本（重复调用安全，进度是覆盖不是累加）。</summary>
    public void EvaluateMilestones()
    {
        if (log == null || director == null)
        {
            return;
        }

        Grant(log.RegisterMilestone(director.RankLevel, director.ExpandCount, RumorBook.ReadCount,
            director.AnalystHired, director.NightIntelCount));
    }

    /// <summary>某件事做成了（第 18 周只有踢馆赢）：推进「完成过指定事件」类委托。</summary>
    public void NotifyEventCleared(string eventId)
    {
        if (log == null)
        {
            return;
        }

        Grant(log.RegisterEvent(eventId));
    }

    /// <summary>成就奖励的家具也走这条队列（同一条领取链路，不另开一套）。</summary>
    public void EnqueueFurnitureReward(string furnitureId, string displayName, string sourceLabel)
    {
        if (string.IsNullOrEmpty(furnitureId))
        {
            return;
        }

        pending.Add(new FurnitureReward
        {
            id = furnitureId,
            displayName = displayName,
            questTitle = sourceLabel
        });

        AnnouncePending();
    }

    /// <summary>场景里的 InnDirector 可能被替换（重开场景），惰性重新订阅。</summary>
    private void SyncDirector()
    {
        InnDirector current = InnDirector.Instance;
        if (current == director)
        {
            return;
        }

        Unsubscribe();
        director = current;
        if (director == null)
        {
            return;
        }

        director.GuestServed += HandleGuestServed;
    }

    private void Unsubscribe()
    {
        if (director == null)
        {
            return;
        }

        director.GuestServed -= HandleGuestServed;
        director = null;
    }

    private void ResetForNewSession()
    {
        if (log != null)
        {
            log.Reset();
        }

        pending.Clear();
        inFlight = null;
        announcedChapters = 0;
    }

    // ── 进度推进 ────────────────────────────────────────

    private void HandleGuestServed(GuestData data)
    {
        if (log == null || data == null)
        {
            return;
        }

        Grant(log.RegisterServe(data.guestTypeId));
    }

    /// <summary>
    /// 日结推进：由 <see cref="InnDirector"/> 在落定报告**之前**调用，
    /// 这样报告里的「委托已完成数」和奖励后的声誉都是最终值（不会慢一天）。
    /// </summary>
    public void ProcessDaySettled(int profit, int reputation)
    {
        if (log == null)
        {
            return;
        }

        Grant(log.RegisterDay(profit, reputation));
    }

    /// <summary>给本次新完成的委托发奖。银两走 PlayerWallet（唯一真源），声誉走 InnDirector。</summary>
    private void Grant(List<InnQuest> completed)
    {
        if (completed == null || completed.Count == 0)
        {
            return;
        }

        PlayerWallet wallet = PlayerWallet.Instance;
        for (int i = 0; i < completed.Count; i++)
        {
            InnQuest quest = completed[i];
            if (quest.rewardSilver > 0 && wallet != null)
            {
                wallet.Add(quest.rewardSilver);
            }

            if (quest.rewardReputation > 0f && director != null)
            {
                director.AddReputation(quest.rewardReputation);
            }

            if (quest.GrantsFurniture)
            {
                pending.Add(new FurnitureReward
                {
                    id = quest.rewardFurnitureId,
                    displayName = quest.rewardFurnitureName,
                    questTitle = quest.title
                });
            }

            string keyHint = quest.GrantsFurniture ? "（按 G 领取家具）" : string.Empty;
            UIToast.Show($"委托完成：{quest.title}　奖 {quest.RewardText}{keyHint}", 7f);
            Debug.Log($"[InnQuestBoard] 委托完成 {quest.id}「{quest.title}」奖励 {quest.RewardText}");

            if (quest.id == InnQuestCatalog.MainEndingId && director != null)
            {
                director.NotifyMainEnding();
            }
        }

        // 报喜声放最后：一次落定可能同时完成两条，响一次就够，别叠成一串
        InnAudio.Play(InnSfx.Chime);

        AnnounceChapterProgress();
        AnnouncePending();
    }

    /// <summary>一章的委托全做完时喊一声 —— 否则玩家只看到「某条委托完成」，不知道主线推进了。</summary>
    private void AnnounceChapterProgress()
    {
        if (log == null)
        {
            return;
        }

        int done = log.ChapterDoneCount;
        if (done <= announcedChapters)
        {
            return;
        }

        announcedChapters = done;
        InnChapter chapter = InnStory.Chapter(done);
        if (chapter != null)
        {
            UIToast.Show($"主线推进：{chapter.title} 完成", 7f);
            Debug.Log($"[InnQuestBoard] 主线章节完成：{chapter.title}");
        }
    }

    private void AnnouncePending()
    {
        if (pending.Count == 0 || Time.time < nextAnnounceTime)
        {
            return;
        }

        nextAnnounceTime = Time.time + AnnounceCooldown;
        UIToast.Show($"委托奖励待领取：{PendingNames()} · 按 G 入手里", 6f);
    }

    // ── 领奖 ────────────────────────────────────────────

    /// <summary>
    /// 能否领奖：正常情况下看 `GameInputGate`（有弹窗时世界输入被挡），
    /// 但委托面板本身就是弹窗，且上面写着「按 G 摆放」—— 所以它开着时也算能领，
    /// 领之前先把面板合上，否则放置预览会被挡住。
    /// </summary>
    private bool CanClaim()
    {
        if (GameInputGate.AllowsWorldInput)
        {
            return true;
        }

        UIManager ui = UIManager.Instance;
        return ui != null && ui.IsOpen<QuestPanel>();
    }

    /// <summary>把队首的家具奖励交给放置预览（免费，不扣银两）。</summary>
    private void ClaimPending()
    {
        if (pending.Count == 0)
        {
            return;
        }

        UIManager ui = UIManager.Instance;
        if (ui != null && ui.IsOpen<QuestPanel>())
        {
            ui.Close("Quest");
        }

        if (preview == null)
        {
            preview = FindObjectOfType<PlacementPreview>();
        }

        if (preview == null)
        {
            UIToast.ShowWarning("领取失败：场景里没有放置预览组件");
            return;
        }

        if (preview.IsPlacing)
        {
            UIToast.ShowWarning("先把手里这件放下（或按 Esc 取消）再来领");
            return;
        }

        FurnitureReward reward = pending[0];
        FurnitureData data = FindFurniture(reward.id);
        if (data == null)
        {
            pending.RemoveAt(0);
            UIToast.ShowWarning($"找不到家具 {reward.id}，这件奖励作废（请检查家具数据库）");
            return;
        }

        pending.RemoveAt(0);
        inFlight = reward;
        SubscribePreview();
        preview.StartPlacement(data, true);
        UIToast.Show($"领取 {reward.displayName} ×1：找块空地放下（Esc 取消不会丢）", 5f);
    }

    private void SubscribePreview()
    {
        if (preview == null)
        {
            return;
        }

        preview.Placed -= HandlePlaced;
        preview.Placed += HandlePlaced;
        preview.Cancelled -= HandleCancelled;
        preview.Cancelled += HandleCancelled;
    }

    private void HandlePlaced(FurnitureData data)
    {
        if (inFlight != null)
        {
            Debug.Log($"[InnQuestBoard] 委托奖励已落位：{inFlight.displayName}");
            inFlight = null;
        }

        if (pending.Count > 0)
        {
            AnnouncePending();
        }
    }

    /// <summary>玩家按 Esc 取消：奖励不能凭空消失，塞回队首。</summary>
    private void HandleCancelled(FurnitureData data)
    {
        if (inFlight == null)
        {
            return;
        }

        pending.Insert(0, inFlight);
        string name = inFlight.displayName;
        inFlight = null;
        UIToast.Show($"奖励还存着：{name} ×1 · 按 G 再领", 5f);
    }

    private static FurnitureData FindFurniture(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        UIManager ui = UIManager.Instance;
        FurnitureDatabase db = ui != null ? ui.furnitureDatabase : null;
        if (db == null)
        {
            FurnitureDatabase[] found = Resources.FindObjectsOfTypeAll<FurnitureDatabase>();
            db = found != null && found.Length > 0 ? found[0] : null;
        }

        return db != null ? db.GetFurnitureById(id) : null;
    }

    private string PendingNames()
    {
        StringBuilder sb = new StringBuilder();
        Dictionary<string, int> counts = new Dictionary<string, int>();
        for (int i = 0; i < pending.Count; i++)
        {
            counts.TryGetValue(pending[i].displayName, out int n);
            counts[pending[i].displayName] = n + 1;
        }

        foreach (KeyValuePair<string, int> pair in counts)
        {
            if (sb.Length > 0) sb.Append("、");
            sb.Append(pair.Key);
            if (pair.Value > 1) sb.Append("×").Append(pair.Value);
        }

        return sb.ToString();
    }

    // ── 面板文本 ────────────────────────────────────────

    /// <summary>
    /// QuestPanel 的正文：顶部是声誉/对街形势，下面是**主线（按章）→ 支线 → 已完成**。
    ///
    /// 主线按章分段，是因为 16 条委托平铺一屏就没人看得出「下一步该干什么」；
    /// 已完成章节整章收起，只留一行章名 —— 否则通关后面板会越来越长。
    /// </summary>
    public string BuildPanelText()
    {
        StringBuilder sb = new StringBuilder();

        if (director != null)
        {
            sb.Append($"声誉 {director.ReputationRounded}（{director.ReputationTier}）");
            if (!string.IsNullOrEmpty(director.RivalName))
            {
                sb.Append($"　对街{director.RivalName} {Mathf.RoundToInt(director.RivalReputation)}");
            }

            sb.Append('\n');
            if (director.StolenToday > 0)
            {
                sb.Append($"<color=#E8A860>今日本镇 {director.TownFlowToday} 位客，被对街分走 {director.StolenToday} 位</color>");
            }
            else
            {
                sb.Append($"<color=#8FB894>今日本镇 {director.TownFlowToday} 位客，对街一位没抢走</color>");
            }

            sb.Append('\n');
        }

        AppendMainLine(sb);

        sb.Append('\n');
        sb.Append("<color=#D8C49A>—— 支线 ——</color>\n");
        StringBuilder side = CollectSide();
        sb.Append(side.Length > 0 ? side.ToString() : "（支线都做完了）\n");

        StringBuilder finished = CollectFinished();
        if (finished.Length > 0)
        {
            sb.Append('\n').Append("<color=#8A8F96>—— 已完成 ——</color>\n").Append(finished);
        }

        if (pending.Count > 0)
        {
            sb.Append('\n').Append($"<color=#F0B860>待领取：{PendingNames()}　按 G 摆放</color>");
        }

        return sb.ToString();
    }

    /// <summary>主线三章：未完的章节展开，已完的收成一行。</summary>
    private void AppendMainLine(StringBuilder sb)
    {
        if (log == null)
        {
            return;
        }

        int done = log.ChapterDoneCount;
        sb.Append('\n').Append($"<color=#D8C49A>—— 主线 · 已完成 {done}/{InnStory.ChapterCount} 章 ——</color>\n");

        for (int c = 1; c <= InnStory.ChapterCount; c++)
        {
            InnChapter chapter = InnStory.Chapter(c);
            if (chapter == null)
            {
                continue;
            }

            if (log.ChapterDone(c))
            {
                sb.Append($"<color=#8A8F96>· {chapter.title}　✔</color>\n");
                continue;
            }

            bool current = c == log.CurrentChapter;
            sb.Append(current
                ? $"<color=#E8C070>{chapter.title}</color>　<color=#8A8F96>{InnStory.Position(c)}</color>\n"
                : $"<color=#7A7F86>{chapter.title}（未开启）</color>\n");

            if (current)
            {
                sb.Append($"<color=#7A7F86>　{chapter.summary}</color>\n");
                AppendChapterQuests(sb, c);
            }
        }
    }

    /// <summary>一章里的委托：锁着的写前置名字，不写「0/N」骗人。</summary>
    private void AppendChapterQuests(StringBuilder sb, int chapter)
    {
        IReadOnlyList<InnQuestState> states = log.States;
        for (int i = 0; i < states.Count; i++)
        {
            InnQuestState state = states[i];
            if (state.quest == null || state.quest.chapter != chapter || state.done)
            {
                continue;
            }

            AppendQuestLine(sb, state, "　");
        }
    }

    private StringBuilder CollectSide()
    {
        StringBuilder sb = new StringBuilder();
        if (log == null)
        {
            return sb;
        }

        IReadOnlyList<InnQuestState> states = log.States;
        for (int i = 0; i < states.Count; i++)
        {
            InnQuestState state = states[i];
            if (state.quest == null || state.quest.IsMain || state.done)
            {
                continue;
            }

            AppendQuestLine(sb, state, string.Empty);
        }

        return sb;
    }

    private void AppendQuestLine(StringBuilder sb, InnQuestState state, string indent)
    {
        InnQuest quest = state.quest;
        if (state.locked)
        {
            InnQuestState required = quest.HasRequirement ? log.Find(quest.requiresId) : null;
            string need = required != null ? required.Title : "前置委托";
            sb.Append($"{indent}<color=#6E737A>· {quest.title}　未解锁（先完成「{need}」）</color>\n");
            return;
        }

        sb.Append($"{indent}· <color=#E8C070>{quest.title}</color>　{quest.ProgressText(state.progress)}");
        sb.Append($"　<color=#A9B0B8>奖 {quest.RewardText}</color>\n");
    }

    private StringBuilder CollectFinished()
    {
        StringBuilder sb = new StringBuilder();
        if (log == null)
        {
            return sb;
        }

        IReadOnlyList<InnQuestState> states = log.States;
        for (int i = 0; i < states.Count; i++)
        {
            InnQuestState state = states[i];
            if (!state.done || state.quest == null || state.quest.IsMain)
            {
                continue;
            }

            sb.Append($"<color=#8A8F96>· {state.quest.title}　{state.quest.description}　✔</color>\n");
        }

        return sb;
    }
}
