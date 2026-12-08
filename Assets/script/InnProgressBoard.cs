using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 图鉴与成就的推进器（第 18 周）。自举、无场景依赖，和 <see cref="InnQuestBoard"/> 同一套路。
///
/// 两件事：
/// 1. **记图鉴** —— 客人出现在店里（<see cref="Guest.Initialize"/> 调 <see cref="InnCodexBook.MarkGuestMet"/>）、
///    家具摆到地上（这里每 0.5 秒扫一遍已放置列表）；
/// 2. **评成就** —— 每 0.5 秒拼一份 <see cref="InnProgressSnapshot"/> 交给
///    <see cref="InnAchievementBook.Evaluate"/>，新解锁的发奖（银两走钱包、家具走委托板的待领队列）。
///
/// 为什么用轮询而不是事件：成就条件里一半是「当前值」（等级 / 扩建 / 声誉 / 正邪 / 在岗），
/// 这些东西改动的入口散在账房、HUD、事件结算、雇人面板四处。逐个挂回调，漏一处就永远不动；
/// 0.5 秒对一次快照，12 条断言的开销可以忽略，而且加新成就不用改任何调用点。
/// </summary>
public class InnProgressBoard : MonoBehaviour
{
    private const float PollInterval = 0.5f;

    public static InnProgressBoard Instance { get; private set; }

    private InnDirector director;
    private FurniturePlacer placer;
    private float nextPollTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        GameObject go = new GameObject("[InnProgressBoard]");
        DontDestroyOnLoad(go);
        go.AddComponent<InnProgressBoard>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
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

        if (Time.time < nextPollTime)
        {
            return;
        }

        nextPollTime = Time.time + PollInterval;
        ScanFurniture();
        Evaluate();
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
    }

    private void Unsubscribe()
    {
        director = null;
        placer = null;   // 重开场景后旧引用会变成空壳，下次扫描重新找
    }

    /// <summary>把「摆到地上的家具」记进图鉴。只扫一遍已放置列表，不碰购买流程。</summary>
    private void ScanFurniture()
    {
        if (placer == null)
        {
            placer = FindObjectOfType<FurniturePlacer>();
        }

        if (placer == null)
        {
            return;
        }

        IReadOnlyList<GameObject> placed = placer.PlacedObjects;
        for (int i = 0; i < placed.Count; i++)
        {
            GameObject obj = placed[i];
            if (obj == null)
            {
                continue;
            }

            FurnitureItem item = obj.GetComponent<FurnitureItem>();
            if (item != null && item.furnitureData != null)
            {
                InnCodexBook.MarkFurnitureOwned(item.furnitureData.furnitureId);
            }
        }
    }

    /// <summary>拼快照 → 评成就 → 发奖。重复调用安全（已解锁的不再返回）。</summary>
    public void Evaluate()
    {
        if (director == null)
        {
            return;
        }

        List<InnAchievement> fresh = InnAchievementBook.Evaluate(BuildSnapshot());
        if (fresh.Count == 0)
        {
            return;
        }

        Grant(fresh);
    }

    private InnProgressSnapshot BuildSnapshot()
    {
        InnProgressSnapshot snapshot = new InnProgressSnapshot
        {
            servedTotal = director.ServedTotal,
            maxDayProfit = director.MaxDayProfit,
            reputation = director.ReputationRounded,
            rank = director.RankLevel,
            expansions = director.ExpandCount,
            guestsMet = InnCodexBook.MetGuestCount,
            guestsTotal = director.GuestTypeCount,
            furnitureOwned = InnCodexBook.OwnedFurnitureCount,
            furnitureTotal = FurnitureTotal(),
            rumorsRead = RumorBook.ReadCount,
            rumorsTotal = RumorCatalog.Count,
            alignmentAbs = Mathf.Abs(director.Alignment.Value),
            challengeWins = director.ChallengeWins,
            staffOnDuty = StaffMask(),
            friendlyFactions = FriendlyFactions()
        };

        return snapshot;
    }

    private int StaffMask()
    {
        int mask = 0;
        if (director.IsStaffOnDuty(InnStaffRole.Waiter)) mask |= 1;
        if (director.IsStaffOnDuty(InnStaffRole.Cook)) mask |= 2;
        if (director.IsStaffOnDuty(InnStaffRole.Steward)) mask |= 4;
        if (director.IsStaffOnDuty(InnStaffRole.Storyteller)) mask |= 8;
        if (director.IsStaffOnDuty(InnStaffRole.Guard)) mask |= 16;
        return mask;
    }

    private int FriendlyFactions()
    {
        int n = 0;
        GuestFaction[] factions = InnFavor.Factions;
        for (int i = 0; i < factions.Length; i++)
        {
            if (director.Favor.Get(factions[i]) >= InnFavor.FriendlyAt)
            {
                n++;
            }
        }

        return n;
    }

    private static int FurnitureTotal()
    {
        UIManager ui = UIManager.Instance;
        FurnitureDatabase db = ui != null ? ui.furnitureDatabase : null;
        if (db == null)
        {
            FurnitureDatabase[] found = Resources.FindObjectsOfTypeAll<FurnitureDatabase>();
            db = found != null && found.Length > 0 ? found[0] : null;
        }

        return db != null && db.allFurniture != null ? db.allFurniture.Count : 0;
    }

    /// <summary>发奖：银两进钱包（唯一真源），家具进委托板的待领队列（同一条 G 键领取链路）。</summary>
    private void Grant(List<InnAchievement> fresh)
    {
        PlayerWallet wallet = PlayerWallet.Instance;
        InnQuestBoard questBoard = InnQuestBoard.Instance;

        for (int i = 0; i < fresh.Count; i++)
        {
            InnAchievement achievement = fresh[i];

            if (achievement.rewardSilver > 0 && wallet != null)
            {
                wallet.Add(achievement.rewardSilver);
            }

            if (achievement.GrantsFurniture && questBoard != null)
            {
                questBoard.EnqueueFurnitureReward(achievement.rewardFurnitureId,
                    achievement.rewardFurnitureName, "成就：" + achievement.title);
            }

            UIToast.Show($"成就解锁：{achievement.title}　奖 {achievement.RewardText}", 7f);
            Debug.Log($"[InnProgressBoard] 成就解锁 {achievement.id}「{achievement.title}」奖励 {achievement.RewardText}");
        }

        InnAudio.Play(InnSfx.Chime);
    }
}
