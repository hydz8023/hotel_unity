/// <summary>
/// 主线三章的章目（纯数据，不依赖 Unity）。
///
/// 为什么章目单独一个文件、而不是塞进 <see cref="InnQuestCatalog"/>：
/// 委托是「一条目标 + 一份奖励」，章节是「一组委托 + 一段叙事」，两者的生命周期不同 ——
/// 以后加第 4 章只动这里，改某一条的数值只动 catalog。
///
/// 章节**不做独立进度**：一章是否完成，由「这一章的委托是不是全 done」算出来（见
/// <see cref="InnQuestLog.ChapterDone"/>）。这样不存在「章进度与委托进度对不上」的第二种真源。
///
/// 叙事口径：三章分别对应 <see cref="InnRank"/> 的三次升级（小店 / 中级客栈 / 名号客栈），
/// 也就是玩家本来就要走的路 —— 主线不是额外任务，是给这条路配上「为什么」。
/// </summary>
public sealed class InnChapter
{
    public int index;         // 1..3
    public string title;      // 「破店开张」
    public string summary;    // 一句话剧情，面板上显示在章目下面
    public string[] questIds; // 这一章的委托（按显示顺序）

    public int QuestCount => questIds != null ? questIds.Length : 0;
}

public static class InnStory
{
    public const int ChapterCount = 5;

    private static readonly InnChapter[] Chapters =
    {
        new InnChapter
        {
            index = 1,
            title = "第一章 · 破店开张",
            summary = "接手一间漏雨的老店。先把人迎进来，再把招牌挂起来。",
            questIds = new[] { InnQuestCatalog.MainServeId, InnQuestCatalog.MainRank2Id }
        },
        new InnChapter
        {
            index = 2,
            title = "第二章 · 声名初起",
            summary = "镇上传开了：那家破店换了掌柜，菜还像样。对街开始盯你。",
            questIds = new[]
            {
                InnQuestCatalog.MainReputationId,
                InnQuestCatalog.MainExpandId,
                InnQuestCatalog.MainRank3Id
            }
        },
        new InnChapter
        {
            index = 3,
            title = "第三章 · 镇上有名",
            summary = "字号立住了。剩下的只有一件事：让整条街都认这四个字。",
            questIds = new[]
            {
                InnQuestCatalog.MainFameId,
                InnQuestCatalog.MainProfitId,
                InnQuestCatalog.MainRank4Id
            }
        },
        new InnChapter
        {
            index = 4,
            title = "第四章 · 街巷耳目",
            summary = "字号站稳了，该知道街对面在盘算什么。乞儿入了行，夜里的动静就瞒不住你。",
            questIds = new[]
            {
                InnQuestCatalog.MainAnalystId,
                InnQuestCatalog.MainIntelId
            }
        },
        new InnChapter
        {
            index = 5,
            title = "第五章 · 一店之志",
            summary = "声誉传到镇外。是侠义客栈、黑店魁首，还是一方安稳字号——由你这些日子的作为定。",
            questIds = new[]
            {
                InnQuestCatalog.MainEndingRepId,
                InnQuestCatalog.MainEndingId
            }
        }
    };

    public static InnChapter Chapter(int index)
    {
        for (int i = 0; i < Chapters.Length; i++)
        {
            if (Chapters[i].index == index)
            {
                return Chapters[i];
            }
        }

        return null;
    }

    /// <summary>这一章在整条主线里的位置文案：「第 1 / 3 章」。</summary>
    public static string Position(int index)
    {
        return $"第 {index} / {ChapterCount} 章";
    }
}
