using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 势力事件弹窗（v0.5 第 14 周）。**项目里第 4 个代码搭的面板**
/// （前三个是 MenuPanel / RoomPanel / LedgerPanel）。
///
/// 三条和别的面板不同的规矩：
/// 1. **没有关闭按钮、Esc 也关不掉**（UIManager 里配 closeOnEscape=false）——
///    事件必须选一项，否则「今天出事」就成了白送一条说明。
/// 2. **选项按钮是动态建的**：每个事件 2–3 个选项，数量不定，不像菜单面板能预先摆好。
/// 3. **付不起的选项置灰但不隐藏**：玩家得看见「这里有条花钱的路，我现在走不了」，
///    这比凭空少一个按钮更让人记住钱紧。
///
/// 第 17 周起这同一个面板也给经营事件用（十条江湖事），两类事件共用选项按钮。
/// 面板只调 InnDirector 的 CanAffordFactionEventOption / TryResolveEventOption，
/// 「这选项属于哪一类事件」由导演判 —— 自己不判数值、不碰钱包，和 LedgerPanel 同一套边界。
/// </summary>
public class FactionEventPanel : UIPanelBase
{
    private static readonly Color WindowColor = new Color(0.10f, 0.10f, 0.12f, 0.98f);
    private static readonly Color TitleColor = new Color(1f, 0.87f, 0.55f);
    private static readonly Color SpeakerColor = new Color(0.78f, 0.68f, 0.48f);
    private static readonly Color BodyColor = new Color(0.84f, 0.86f, 0.9f);
    private static readonly Color HintColor = new Color(0.60f, 0.63f, 0.68f);
    private static readonly Color OptionColor = new Color(0.20f, 0.21f, 0.25f);
    private static readonly Color OptionLockedColor = new Color(0.15f, 0.15f, 0.16f);

    private const float WindowWidth = 780f;
    private const float WindowHeight = 520f;
    private const float OptionHeight = 84f;
    private const float OptionGap = 10f;
    private const float OptionTop = 160f;

    private Text titleText;
    private Text speakerText;
    private Text bodyText;
    private Text footerText;
    private RectTransform optionRoot;

    private readonly List<GameObject> optionObjects = new List<GameObject>();
    private readonly List<Button> optionButtons = new List<Button>();
    private readonly List<Text> optionLabels = new List<Text>();

    private FactionEvent current;
    private bool built;

    public override void OnShow(object param)
    {
        EnsureBuilt();
        current = Unwrap(param);
        BuildOptions();
        Refresh();
    }

    public override void OnRefresh(object param)
    {
        Refresh();
    }

    // ── 搭界面（只搭一次；选项按钮每次重建）──────────────

    private void EnsureBuilt()
    {
        if (built)
        {
            return;
        }

        built = true;

        RectTransform root = transform as RectTransform;
        if (root != null)
        {
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;
        }

        // 遮罩：吃掉点击，别让玩家隔着弹窗点家具
        Image dim = CreateImage(transform, "Dim", new Color(0f, 0f, 0f, 0.66f));
        Stretch(dim.rectTransform);

        RectTransform window = CreatePanel(transform, "Window", WindowWidth, WindowHeight, WindowColor);
        window.anchorMin = new Vector2(0.5f, 0.5f);
        window.anchorMax = new Vector2(0.5f, 0.5f);
        window.pivot = new Vector2(0.5f, 0.5f);
        window.anchoredPosition = Vector2.zero;

        speakerText = CreateText(window, "Speaker", string.Empty, TextAnchor.MiddleLeft, 16);
        speakerText.color = SpeakerColor;
        Place(speakerText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(30f, -54f), new Vector2(-30f, -24f));

        titleText = CreateText(window, "Title", string.Empty, TextAnchor.MiddleLeft, 28);
        titleText.color = TitleColor;
        Place(titleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(30f, -96f), new Vector2(-30f, -56f));

        bodyText = CreateText(window, "Body", string.Empty, TextAnchor.UpperLeft, 17);
        bodyText.color = BodyColor;
        bodyText.lineSpacing = 1.15f;
        Place(bodyText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(30f, -152f), new Vector2(-30f, -102f));

        optionRoot = CreatePanel(window, "Options", 1f, 1f, new Color(0f, 0f, 0f, 0f));
        Place(optionRoot, Vector2.zero, Vector2.one, new Vector2(30f, 60f), new Vector2(-30f, -OptionTop));

        footerText = CreateText(window, "Footer", string.Empty, TextAnchor.MiddleLeft, 14);
        footerText.color = HintColor;
        Place(footerText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f),
            new Vector2(30f, 18f), new Vector2(-30f, 52f));
    }

    /// <summary>按当前事件的选项数重建按钮（事件换了、选项数变了都得重来）。</summary>
    private void BuildOptions()
    {
        for (int i = 0; i < optionObjects.Count; i++)
        {
            if (optionObjects[i] != null)
            {
                Destroy(optionObjects[i]);
            }
        }

        optionObjects.Clear();
        optionButtons.Clear();
        optionLabels.Clear();

        if (current == null || optionRoot == null)
        {
            return;
        }

        for (int i = 0; i < current.OptionCount; i++)
        {
            int index = i;   // 闭包捕获：别把最后一个下标发给所有按钮
            Button button = CreateButton(optionRoot, $"Option{i}", string.Empty, OptionColor);
            RectTransform rect = button.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(0f, OptionHeight);   // 宽度随父拉伸，高度固定
            rect.anchoredPosition = new Vector2(0f, -i * (OptionHeight + OptionGap));

            Text label = button.GetComponentInChildren<Text>();
            label.alignment = TextAnchor.MiddleLeft;
            label.supportRichText = true;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.rectTransform.offsetMin = new Vector2(18f, 6f);
            label.rectTransform.offsetMax = new Vector2(-18f, -6f);

            button.onClick.AddListener(() => OnOptionClicked(index));

            optionObjects.Add(button.gameObject);
            optionButtons.Add(button);
            optionLabels.Add(label);
        }
    }

    // ── 刷新 ───────────────────────────────────────────

    private void Refresh()
    {
        if (!built)
        {
            return;
        }

        if (current == null)
        {
            titleText.text = "（此事已了）";
            speakerText.text = string.Empty;
            bodyText.text = string.Empty;
            footerText.text = string.Empty;
            return;
        }

        titleText.text = current.title;
        speakerText.text = $"{current.speaker}上门";
        bodyText.text = current.body;
        footerText.text = current.HasFreeOption
            ? "此事今日须有个回话 —— 选了就不能回头。"
            : "此事今日须有个回话 —— 得先掂量掂量银子。";

        InnDirector director = InnDirector.Instance;

        for (int i = 0; i < optionButtons.Count; i++)
        {
            FactionEventOption option = current.OptionAt(i);
            if (option == null)
            {
                continue;
            }

            bool affordable = director == null || director.CanAffordFactionEventOption(option);
            optionButtons[i].interactable = affordable;

            Image bg = optionButtons[i].targetGraphic as Image;
            if (bg != null)
            {
                bg.color = affordable ? OptionColor : OptionLockedColor;
            }

            // 第一行：选项名 + 后果；第二行：味道。付不起时把事实写在最显眼处。
            string effect = option.EffectText();
            string effectColor = affordable ? "#D8B878" : "#C05A4A";
            string lockNote = affordable ? string.Empty : "　（银两不足）";

            optionLabels[i].text =
                $"<size=20><color=#F2E2B8>{option.label}</color></size>" +
                $"　<size=15><color={effectColor}>{effect}</color>{lockNote}</size>\n" +
                $"<size=14><color=#9AA0A8>{option.hint}</color></size>";
            optionLabels[i].color = affordable ? Color.white : new Color(0.62f, 0.62f, 0.66f);
        }
    }

    // ── 交互 ───────────────────────────────────────────

    private void OnOptionClicked(int index)
    {
        InnDirector director = InnDirector.Instance;
        if (director == null || current == null)
        {
            return;
        }

        if (!director.TryResolveEventOption(current, index, out string message))
        {
            if (!string.IsNullOrEmpty(message))
            {
                UIToast.ShowWarning(message);
            }

            Refresh();
            return;
        }

        // 结算成功：InnDirector 已经把面板关了，这里只清引用
        current = null;
    }

    private static FactionEvent Unwrap(object param)
    {
        if (param is FactionEvent direct)
        {
            return direct;
        }

        if (param is object[] args && args.Length > 0 && args[0] is FactionEvent fromArgs)
        {
            return fromArgs;
        }

        return null;
    }

    // ── 造控件（与 LedgerPanel 同一套）──────────────────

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
        // 关掉颜色过渡：ColorTint 会接管 targetGraphic 的颜色，
        // 把「付不起」的暗色和「付得起」的亮色一起刷平（第 13 周踩过这个坑）
        button.transition = Selectable.Transition.None;

        Text text = CreateText(obj.transform, "Label", label, TextAnchor.MiddleCenter, 18);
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
