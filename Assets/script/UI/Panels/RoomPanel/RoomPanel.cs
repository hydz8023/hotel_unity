using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 客房挂牌面板（第 12 周，T 键）。
///
/// 一间房能挂什么牌，是**家具组合**说了算（见 InnRoomLayout.Build）；
/// 玩家在这里做的决定是：这间房到底对外卖哪个标签。
/// 一间房可能同时满足静修和兵器（屏风 + 兵器架 + 地毯），但只能挂一个 ——
/// 「同尺寸房间的差异化布置」就是从这一下点击开始的。
///
/// **整个面板是代码搭的**（没有预制体），和 MenuPanel 同一套路：
/// 一周改三次版式的面板不值得维护一份 YAML。
/// </summary>
public class RoomPanel : UIPanelBase
{
    private static readonly Color WindowColor = new Color(0.11f, 0.11f, 0.13f, 0.98f);
    private static readonly Color RowFreeColor = new Color(0.17f, 0.18f, 0.20f, 1f);
    private static readonly Color RowTaggedColor = new Color(0.22f, 0.26f, 0.20f, 1f);
    private static readonly Color RowBusyColor = new Color(0.13f, 0.13f, 0.15f, 1f);
    private static readonly Color TextOnColor = new Color(0.98f, 0.93f, 0.76f);
    private static readonly Color TextOffColor = new Color(0.66f, 0.68f, 0.72f);

    private const float WindowWidth = 820f;
    private const float WindowHeight = 700f;
    private const float RowHeight = 46f;
    private const int MaxRows = 10;

    private RectTransform root;
    private Text titleText;
    private Text statusText;
    private Text hintText;
    private readonly List<Text> rowTexts = new List<Text>();
    private readonly List<Image> rowBackgrounds = new List<Image>();
    private readonly List<GameObject> rowObjects = new List<GameObject>();
    private bool built;

    public override void OnShow(object param)
    {
        EnsureBuilt();
        Refresh();
    }

    public override void OnRefresh(object param)
    {
        Refresh();
    }

    // ── 搭界面（只搭一次）────────────────────────────────

    private void EnsureBuilt()
    {
        if (built)
        {
            return;
        }

        built = true;
        root = transform as RectTransform;
        if (root != null)
        {
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;
        }

        Image dim = CreateImage(transform, "Dim", new Color(0f, 0f, 0f, 0.62f));
        Stretch(dim.rectTransform);

        RectTransform window = CreatePanel(transform, "Window", WindowWidth, WindowHeight, WindowColor);
        window.anchorMin = new Vector2(0.5f, 0.5f);
        window.anchorMax = new Vector2(0.5f, 0.5f);
        window.pivot = new Vector2(0.5f, 0.5f);
        window.anchoredPosition = Vector2.zero;

        titleText = CreateText(window, "Title", "客房挂牌", TextAnchor.MiddleLeft, 30);
        titleText.color = new Color(1f, 0.87f, 0.55f);
        Place(titleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -64f), new Vector2(-28f, -12f));

        statusText = CreateText(window, "Status", string.Empty, TextAnchor.MiddleLeft, 18);
        statusText.color = new Color(0.78f, 0.86f, 0.78f);
        Place(statusText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -96f), new Vector2(-28f, -64f));

        hintText = CreateText(window, "Hint",
            "点一行循环切换挂牌（摘牌 → 可挂的标签）· 标签由家具组合决定 · 掌柜在岗才会按标签精挑客人并收溢价",
            TextAnchor.MiddleLeft, 15);
        hintText.color = new Color(0.6f, 0.63f, 0.68f);
        Place(hintText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -122f), new Vector2(-28f, -96f));

        float top = -132f;
        for (int i = 0; i < MaxRows; i++)
        {
            GameObject row = new GameObject("Row_" + i,
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            row.layer = LayerMask.NameToLayer("UI");
            row.transform.SetParent(window, false);

            RectTransform rect = row.GetComponent<RectTransform>();
            Place(rect, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(24f, top - RowHeight), new Vector2(-24f, top));

            Image bg = row.GetComponent<Image>();
            bg.color = RowFreeColor;

            Button button = row.GetComponent<Button>();
            button.targetGraphic = bg;
            // 关掉颜色过渡：ColorTint 会接管 targetGraphic 的颜色，
            // 把「已挂牌 / 入住中」的行色刷回白色，房间状态就看不出来了
            button.transition = Selectable.Transition.None;

            int captured = i;
            button.onClick.AddListener(() => OnRowClicked(captured));

            Text label = CreateText(row.transform, "Label", string.Empty, TextAnchor.MiddleLeft, 18);
            label.supportRichText = true;
            Stretch(label.rectTransform, 16f, 16f);

            rowObjects.Add(row);
            rowTexts.Add(label);
            rowBackgrounds.Add(bg);
            top -= RowHeight + 4f;
        }

        Button stewardButton = CreateButton(window, "StewardButton", "雇掌柜", new Color(0.30f, 0.36f, 0.28f));
        Place(stewardButton.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0f, 0f),
            new Vector2(28f, 20f), new Vector2(228f, 68f));
        stewardButton.onClick.AddListener(OnStewardClicked);

        Button closeButton = CreateButton(window, "CloseButton", "关门歇息", new Color(0.34f, 0.28f, 0.22f));
        Place(closeButton.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(-208f, 20f), new Vector2(-28f, 68f));
        closeButton.onClick.AddListener(RequestClose);
    }

    // ── 刷新 ───────────────────────────────────────────

    private void Refresh()
    {
        if (!built)
        {
            return;
        }

        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            if (statusText != null)
            {
                statusText.text = "没有 InnDirector（场景未就绪）";
            }

            return;
        }

        IReadOnlyList<RoomInfo> rooms = director.Rooms;
        InnRoomLedger ledger = director.RoomLedger;

        int silver = PlayerWallet.Instance != null ? PlayerWallet.Instance.Silver : 0;
        statusText.text =
            $"掌柜 {InnSteward.StatusText}｜客房 {rooms.Count} 间（挂牌 {InnRoomLayout.CountTagged(rooms)}）" +
            $"｜银两 {silver}";

        for (int i = 0; i < MaxRows; i++)
        {
            bool visible = i < rooms.Count;
            rowObjects[i].SetActive(visible);
            if (!visible)
            {
                continue;
            }

            RoomInfo room = rooms[i];
            bool busy = ledger != null && ledger.IsOccupied(room.key);
            bool tagged = room.effective != RoomTag.None;

            string state = busy ? "入住中" : "空房";
            string hang = room.hangInvalid
                ? "<color=#E07A6A>挂牌失效（家具已变）</color>"
                : room.hanged != RoomTag.None
                    ? $"挂牌 <color=#F2D27A>{RoomTagInfo.DisplayName(room.hanged)}</color>"
                    : "<color=#8A8A90>未挂牌</color>";

            string detected = room.detected != RoomTag.None
                ? $"可挂 {RoomTagInfo.Describe(room.detected)}"
                : $"<color=#8A8A90>无（{MissingHint(room)}）</color>";

            string sale = room.effective != RoomTag.None
                ? $"在售 <color=#F2D27A>{RoomTagInfo.DisplayName(room.effective)}</color>"
                : "在售 <color=#8A8A90>通衢</color>";

            rowTexts[i].text =
                $"{i + 1} 号　{RoomTagInfo.DisplayName(room.type)}　{detected}　{hang}　{sale}　{state}";
            rowTexts[i].color = tagged ? TextOnColor : TextOffColor;
            rowBackgrounds[i].color = busy ? RowBusyColor : tagged ? RowTaggedColor : RowFreeColor;
        }

        if (hintText != null)
        {
            string steward = InnSteward.HasSteward
                ? "掌柜在岗：只把标签房分给识货的客人，其余客人照样住普通房"
                : "没掌柜：客人先到先住，想要标签房的只能将就（满意度会掉）";
            hintText.text = rooms.Count == 0
                ? "还没有客房 —— 先摆一张床（B 商店 → 床）"
                : $"{steward} · 按 T 关闭";
        }
    }

    /// <summary>这间房缺什么才能挂上牌（面板里的短提示，和 RoomTagInfo.Requirement 同源）。</summary>
    private static string MissingHint(RoomInfo room)
    {
        if (room.furnitureCount == 0)
        {
            return "床周围 2 格内没有家具";
        }

        return "屏风/兵器架+地毯/花瓶+雕花床";
    }

    // ── 交互 ───────────────────────────────────────────

    private void OnRowClicked(int index)
    {
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return;
        }

        IReadOnlyList<RoomInfo> rooms = director.Rooms;
        if (index < 0 || index >= rooms.Count)
        {
            return;
        }

        RoomInfo room = rooms[index];

        // 可选项 = 摘牌 + 检测出来的标签。检测不到就没什么可挂的
        List<RoomTag> options = new List<RoomTag> { RoomTag.None };
        for (int i = 0; i < RoomTagInfo.Count; i++)
        {
            RoomTag tag = RoomTagInfo.At(i);
            if ((room.detected & tag) != 0)
            {
                options.Add(tag);
            }
        }

        if (options.Count == 1)
        {
            UIToast.ShowWarning(
                $"这间房挂不上牌：{RoomTagInfo.Requirement(RoomTag.Quiet)} / " +
                $"{RoomTagInfo.Requirement(RoomTag.Weapon)} / {RoomTagInfo.Requirement(RoomTag.Elegant)}");
            return;
        }

        int current = options.IndexOf(room.hanged);
        RoomTag next = options[(current + 1) % options.Count];
        InnRoomBook.Set(room.key, next);
        director.InvalidateSnapshot();

        UIToast.Show(next == RoomTag.None
            ? $"{index + 1} 号房摘牌，按通衢出售"
            : $"{index + 1} 号房挂了「{RoomTagInfo.DisplayName(next)}」牌", 3f);

        Refresh();
    }

    private void OnStewardClicked()
    {
        InnSteward.ToggleDuty();
        Refresh();
    }

    // ── 造控件 ─────────────────────────────────────────

    private static Text CreateText(Transform parent, string name, string content, TextAnchor anchor, int size)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        obj.layer = LayerMask.NameToLayer("UI");
        obj.transform.SetParent(parent, false);

        Text text = obj.GetComponent<Text>();
        Font font = UIFontFallback.Resolve();
        text.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        text.fontSize = size;
        text.alignment = anchor;
        text.color = Color.white;
        text.text = content;
        text.raycastTarget = false;
        return text;
    }

    private static Image CreateImage(Transform parent, string name, Color color)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        obj.layer = LayerMask.NameToLayer("UI");
        obj.transform.SetParent(parent, false);

        Image image = obj.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = true;
        return image;
    }

    private static RectTransform CreatePanel(Transform parent, string name, float width, float height, Color color)
    {
        Image image = CreateImage(parent, name, color);
        RectTransform rect = image.rectTransform;
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    private static Button CreateButton(Transform parent, string name, string label, Color color)
    {
        GameObject obj = new GameObject(name,
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        obj.layer = LayerMask.NameToLayer("UI");
        obj.transform.SetParent(parent, false);

        Image bg = obj.GetComponent<Image>();
        bg.color = color;

        Button button = obj.GetComponent<Button>();
        button.targetGraphic = bg;

        Text text = CreateText(obj.transform, "Label", label, TextAnchor.MiddleCenter, 19);
        Stretch(text.rectTransform);
        return button;
    }

    private static void Stretch(RectTransform rect, float padX = 0f, float padY = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(padX, padY);
        rect.offsetMax = new Vector2(-padX, -padY);
    }

    private static void Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax,
                              Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }
}
