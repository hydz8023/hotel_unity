using System.Collections.Generic;

/// <summary>引导步骤的判定口径。只数三件已经存在的事实，不引入新系统。</summary>
public enum InnOnboardingGoal
{
    ServeFirstGuest,    // 接待第一位客人（主线第一章的进度来源）
    BuyFirstFurniture,  // 花钱买下第一件家具
    FinishFirstQuest    // 完成第一条委托
}

/// <summary>一条引导。文案里的按键与风闻 id 都指向真实存在的东西，自检会验。</summary>
public readonly struct InnOnboardingStep
{
    public readonly string id;
    public readonly string title;
    public readonly string hint;
    public readonly string rumorId;
    public readonly string questId;
    public readonly InnOnboardingGoal goal;

    public InnOnboardingStep(string id, string title, string hint, string rumorId,
        string questId, InnOnboardingGoal goal)
    {
        this.id = id;
        this.title = title;
        this.hint = hint;
        this.rumorId = rumorId;
        this.questId = questId;
        this.goal = goal;
    }
}

/// <summary>
/// 前 30 分钟引导脚本（v1.0 第 22 周）。纯静态数据 + 纯函数，不挂 MonoBehaviour。
///
/// 三条口径：
/// 1. **只教已经能做的事**：接客、买家具、领委托，三条都对应第 1–18 周已有的入口；
/// 2. **挂在委托上，不另造进度条**：第一步读主线第一章的接待数，第三步读委托板完成数；
/// 3. **收尾指向第 4 章链**：乞儿入行 → 包打听 → 昨夜动向。引导不追着玩家跑完整条主线。
///
/// 验收看的是「不看文档能不能做完这三件事」，所以每条文案都把按键写全，
/// 并在风闻里指一条对应的说明书（风闻表本身不扩，避免影响已读/成就数量）。
/// </summary>
public static class InnOnboardingCatalog
{
    public const string ServeId = "onboard_serve";
    public const string FurnitureId = "onboard_furniture";
    public const string QuestId = "onboard_quest";

    /// <summary>引导完成后接手的长线委托：乞儿入行第一步（第 18 周建、第 21 周续到包打听）。</summary>
    public const string FollowUpQuestId = InnQuestCatalog.BeggarFeedId;

    private static readonly InnOnboardingStep[] Steps =
    {
        new InnOnboardingStep(
            ServeId,
            "第一步 · 接住第一位客",
            "客人站定后，头顶气泡写着他缺什么：绿=可接，红=缺家具，橙=床满了。\n" +
            "按 N 可雇小二引路，也可以直接点客人。先接待 1 位，主线「开门迎客」就有进度了。",
            "bubble", InnQuestCatalog.MainServeId, InnOnboardingGoal.ServeFirstGuest),

        new InnOnboardingStep(
            FurnitureId,
            "第二步 · 给店里添一件家具",
            "按 B 开家具铺子，挑一张床（或一扇屏风），点购买再落到网格里。\n" +
            "钱当场扣、家具真的摆出来才算数；免费奖励家具不算这一条。",
            "silver", string.Empty, InnOnboardingGoal.BuyFirstFurniture),

        new InnOnboardingStep(
            QuestId,
            "第三步 · 完成并查看第一条委托",
            "按 L 看委托，主线与支线都在这里。完成的那条会标出来，赏的家具按 G 领取。\n" +
            "看不懂术语就回门口问老乞丐，风闻簿里都是规矩。",
            "report", string.Empty, InnOnboardingGoal.FinishFirstQuest)
    };

    /// <summary>三步做完之后的一段话：把玩家交给主线第 4 章，不再弹提示。</summary>
    public const string FollowUpHint =
        "入门三件事做完了。之后照委托面板走「乞儿入行 → 包打听 → 昨夜动向」；\n" +
        "想调音量、画质或快捷键，按 O 打开设置。";

    public static IReadOnlyList<InnOnboardingStep> All => Steps;

    public static int Count => Steps.Length;

    public static InnOnboardingStep Get(int index)
    {
        return index >= 0 && index < Steps.Length
            ? Steps[index]
            : new InnOnboardingStep(string.Empty, "引导已结束", FollowUpHint,
                string.Empty, string.Empty, InnOnboardingGoal.FinishFirstQuest);
    }

    public static int IndexOf(string id)
    {
        for (int i = 0; i < Steps.Length; i++)
        {
            if (Steps[i].id == id)
            {
                return i;
            }
        }

        return -1;
    }
}

/// <summary>三步进度的纯函数判定。Board 只把世界里的数喂进来，不自己解释"完成"。</summary>
public static class InnOnboardingRules
{
    public static bool IsStepDone(int stepIndex, int served, int furnitureBought, int questsDone)
    {
        switch (stepIndex)
        {
            case 0: return served >= 1;
            case 1: return furnitureBought >= 1;
            case 2: return questsDone >= 1;
            default: return false;
        }
    }

    /// <summary>当前步骤下标；三步都完成返回 3（引导结束）。</summary>
    public static int CurrentStep(int served, int furnitureBought, int questsDone)
    {
        for (int i = 0; i < InnOnboardingCatalog.Count; i++)
        {
            if (!IsStepDone(i, served, furnitureBought, questsDone))
            {
                return i;
            }
        }

        return InnOnboardingCatalog.Count;
    }

    /// <summary>给面板/弹窗用的当前提示语。</summary>
    public static string HintFor(int stepIndex)
    {
        return stepIndex >= InnOnboardingCatalog.Count
            ? InnOnboardingCatalog.FollowUpHint
            : InnOnboardingCatalog.Get(stepIndex).hint;
    }
}
