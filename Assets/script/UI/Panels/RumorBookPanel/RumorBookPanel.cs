using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 风闻簿面板：一条一条翻阅，打开即算读过。
/// 挂在门口的 `RumorBeggar` 点击后由 `UIManager.ShowPanel&lt;RumorBookPanel&gt;()` 打开（Popup 层，暂停玩法）。
///
/// 为什么不做列表：v0.3 的风闻是"一次读一条、读完就忘"的说明书，10 条做成一屏列表反而没人看。
/// 翻页 + 单条大字更符合"老乞丐说书"的调子，也省掉 ScrollRect 的动态条目。
/// </summary>
public class RumorBookPanel : RumorBookPanelBase
{
    /// <summary>未读标题用金色，读过的用灰白：一眼分出「哪条是新的」。</summary>
    private static readonly Color UnreadTitleColor = new Color(1f, 0.84f, 0.45f);
    private static readonly Color ReadTitleColor = new Color(0.72f, 0.75f, 0.80f);

    private int index;

    /// <summary>最后一页留给「明日风闻」：它不是固定文案，不进目录、不计已读，每天现算。</summary>
    private bool HasForecastPage => !string.IsNullOrEmpty(
        InnDirector.Instance != null ? InnForecast.Hint(InnDirector.Instance.Day) : string.Empty);

    private int PageCount => RumorCatalog.Count + (HasForecastPage ? 1 : 0);

    private void Awake()
    {
        if (prevButton != null)
        {
            prevButton.onClick.AddListener(OnPrevClicked);
        }

        if (nextButton != null)
        {
            nextButton.onClick.AddListener(OnNextClicked);
        }

        if (closeButton != null)
        {
            closeButton.onClick.AddListener(OnCloseClicked);
        }
    }

    public override void OnShow(object param)
    {
        // 直接打开第一条未读，玩家不用自己翻找上次读到哪
        int firstUnread = RumorBook.FirstUnreadIndex();
        index = firstUnread >= 0 ? firstUnread : 0;
        ShowCurrent();
    }

    public override void OnRefresh(object param)
    {
        ShowCurrent();
    }

    private void ShowCurrent()
    {
        bool isForecast = HasForecastPage && index == RumorCatalog.Count;
        RumorEntry entry = isForecast ? default : RumorCatalog.Get(index);

        bool wasUnread = !isForecast && !RumorBook.IsRead(entry.id);
        if (!isForecast)
        {
            RumorBook.MarkRead(entry.id);
        }

        if (titleText != null)
        {
            titleText.text = isForecast ? "明日风闻" : entry.title;
            titleText.color = isForecast || wasUnread ? UnreadTitleColor : ReadTitleColor;
        }

        if (bodyText != null)
        {
            bodyText.text = isForecast
                ? InnForecast.Hint(InnDirector.Instance.Day)
                : entry.body;
        }

        if (pageText != null)
        {
            pageText.text = $"{index + 1} / {PageCount}";
        }

        if (unreadText != null)
        {
            int unread = RumorBook.UnreadCount;
            unreadText.text = unread > 0 ? $"还有 {unread} 条未读" : "风闻已尽";
            unreadText.color = unread > 0
                ? new Color(1f, 0.72f, 0.40f)
                : new Color(0.62f, 0.66f, 0.70f);
        }

        // 首尾不循环：翻到头就置灰，玩家不会莫名其妙绕回第一条
        if (prevButton != null)
        {
            prevButton.interactable = index > 0;
        }

        if (nextButton != null)
        {
            nextButton.interactable = index < PageCount - 1;
        }
    }

    private void OnPrevClicked()
    {
        if (index <= 0)
        {
            return;
        }

        index--;
        ShowCurrent();
    }

    private void OnNextClicked()
    {
        if (index >= PageCount - 1)
        {
            return;
        }

        index++;
        ShowCurrent();
    }

    private void OnCloseClicked()
    {
        RequestClose();
    }
}
