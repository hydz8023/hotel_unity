using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD 底部的经营条（Phase 3）：准备行（预估来客 / 固定支出 / 时令菜 / 昨夜情报）+
/// 大按钮「开门营业」（营业态变「打烊」）+ 打烊确认弹窗。
/// HUD 预制体里没有这些节点，由 <see cref="HUDPanel"/> 在 Awake 时用代码挂在 HUD 层（全屏，非 HUD 面板卡片）下，同 InnZoneTabBar 的做法；
/// 挂全屏层才能用右下角锚定避开左上角的 HUD 卡片，确认蒙层也才盖得住整屏。
/// 这里只做表现与确认交互：真正开门 / 打烊一律调 <see cref="InnDirector.ToggleBusiness"/>，
/// 按钮文案与可点状态全部读 <see cref="InnHudState"/>（判定真源在 InnDayFlow）。
/// </summary>
public class InnBusinessBar : MonoBehaviour
{
    private static readonly Color PrepButtonColor = new Color(0.72f, 0.52f, 0.24f, 0.95f);
    private static readonly Color OpenButtonColor = new Color(0.62f, 0.28f, 0.22f, 0.95f);
    private static readonly Color ButtonTextColor = new Color(1f, 0.95f, 0.78f);
    private static readonly Color InfoTextColor = new Color(0.9f, 0.85f, 0.74f);
    private static readonly Color OverlayColor = new Color(0f, 0f, 0f, 0.55f);
    private static readonly Color BoxColor = new Color(0.14f, 0.12f, 0.1f, 0.98f);
    private static readonly Color ConfirmButtonColor = new Color(0.62f, 0.28f, 0.22f, 0.98f);
    private static readonly Color CancelButtonColor = new Color(0.3f, 0.28f, 0.26f, 0.98f);

    private Text infoText;
    private Button actionButton;
    private Image actionBackground;
    private Text actionLabel;

    private GameObject confirmOverlay;
    private Text confirmMessage;
    private Action pendingConfirm;

    private string shownInfo;
    private string shownAction;
    private bool shownVisible;
    private int shownPhase = -1;

    /// <summary>当前场景里的经营条（可能不存在，比如没 HUD 的纯逻辑场景）。</summary>
    public static InnBusinessBar Instance { get; private set; }

    /// <summary>在 HUD 根节点下搭出经营条；重复调用复用已有节点。</summary>
    public static InnBusinessBar Attach(Transform hudRoot)
    {
        if (hudRoot == null)
        {
            return null;
        }

        Transform existing = hudRoot.Find("BusinessBar");
        if (existing != null)
        {
            return existing.GetComponent<InnBusinessBar>();
        }

        GameObject root = new GameObject("BusinessBar", typeof(RectTransform), typeof(InnBusinessBar));
        root.layer = LayerMask.NameToLayer("UI");
        root.transform.SetParent(hudRoot, false);

        // 根节点铺满 HUD 层（全屏），子节点再各自锚定（确认蒙层要盖住整屏，不能只盖住按钮那一小块）
        RectTransform rect = (RectTransform)root.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        InnBusinessBar bar = root.GetComponent<InnBusinessBar>();
        bar.Build(rect);
        return bar;
    }

    private void Build(RectTransform root)
    {
        Font font = UIFontFallback.Resolve();
        if (font == null)
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        // ── 预估 / 进度行 ──
        infoText = CreateText(root, "InfoText", font, 15, InfoTextColor);
        RectTransform infoRect = (RectTransform)infoText.transform;
        // 预估行与大按钮都靠右下：原先挂在 HUD 面板卡片（左上 480×240）里底部居中，会压住卡片里同一行的 存储/读档/扩建/建造 按钮
        infoRect.anchorMin = new Vector2(1f, 0f);
        infoRect.anchorMax = new Vector2(1f, 0f);
        infoRect.pivot = new Vector2(1f, 0f);
        infoRect.anchoredPosition = new Vector2(-20f, 96f);
        infoRect.sizeDelta = new Vector2(980f, 60f);
        infoText.alignment = TextAnchor.LowerRight;
        infoText.horizontalOverflow = HorizontalWrapMode.Wrap;
        infoText.verticalOverflow = VerticalWrapMode.Overflow;
        infoText.lineSpacing = 1.1f;
        infoText.text = string.Empty;

        // ── 大按钮：开门营业 / 打烊 ──
        GameObject buttonGo = new GameObject("ActionButton",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonGo.layer = LayerMask.NameToLayer("UI");
        buttonGo.transform.SetParent(root, false);

        RectTransform buttonRect = (RectTransform)buttonGo.transform;
        buttonRect.anchorMin = new Vector2(1f, 0f);
        buttonRect.anchorMax = new Vector2(1f, 0f);
        buttonRect.pivot = new Vector2(1f, 0f);
        buttonRect.anchoredPosition = new Vector2(-20f, 26f);
        buttonRect.sizeDelta = new Vector2(210f, 56f);

        actionBackground = buttonGo.GetComponent<Image>();
        actionBackground.color = PrepButtonColor;
        actionButton = buttonGo.GetComponent<Button>();
        actionButton.targetGraphic = actionBackground;
        actionButton.transition = Selectable.Transition.None;
        actionButton.onClick.AddListener(OnActionClicked);

        actionLabel = CreateText(buttonRect, "Label", font, 22, ButtonTextColor);
        RectTransform labelRect = (RectTransform)actionLabel.transform;
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = Vector2.zero;
        labelRect.offsetMax = Vector2.zero;
        actionLabel.alignment = TextAnchor.MiddleCenter;
        actionLabel.text = "开门营业";

        BuildConfirmOverlay(root, font);
    }

    private void BuildConfirmOverlay(RectTransform root, Font font)
    {
        GameObject overlay = new GameObject("CloseConfirm",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        overlay.layer = LayerMask.NameToLayer("UI");
        overlay.transform.SetParent(root, false);

        RectTransform overlayRect = (RectTransform)overlay.transform;
        overlayRect.anchorMin = Vector2.zero;
        overlayRect.anchorMax = Vector2.one;
        overlayRect.offsetMin = Vector2.zero;
        overlayRect.offsetMax = Vector2.zero;

        Image mask = overlay.GetComponent<Image>();
        mask.color = OverlayColor;
        mask.raycastTarget = true;   // 挡住下面所有点击，避免玩家确认前误操作

        GameObject box = new GameObject("Box",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        box.layer = LayerMask.NameToLayer("UI");
        box.transform.SetParent(overlay.transform, false);

        RectTransform boxRect = (RectTransform)box.transform;
        boxRect.anchorMin = new Vector2(0.5f, 0.5f);
        boxRect.anchorMax = new Vector2(0.5f, 0.5f);
        boxRect.pivot = new Vector2(0.5f, 0.5f);
        boxRect.anchoredPosition = Vector2.zero;
        boxRect.sizeDelta = new Vector2(520f, 220f);

        Image boxImage = box.GetComponent<Image>();
        boxImage.color = BoxColor;

        confirmMessage = CreateText(boxRect, "Message", font, 18, InfoTextColor);
        RectTransform msgRect = (RectTransform)confirmMessage.transform;
        msgRect.anchorMin = new Vector2(0.5f, 0.5f);
        msgRect.anchorMax = new Vector2(0.5f, 0.5f);
        msgRect.pivot = new Vector2(0.5f, 0.5f);
        msgRect.anchoredPosition = new Vector2(0f, 28f);
        msgRect.sizeDelta = new Vector2(470f, 120f);
        confirmMessage.alignment = TextAnchor.MiddleCenter;
        confirmMessage.horizontalOverflow = HorizontalWrapMode.Wrap;
        confirmMessage.verticalOverflow = VerticalWrapMode.Overflow;
        confirmMessage.lineSpacing = 1.15f;

        CreateConfirmButton(boxRect, font, "ConfirmButton", "确认打烊", new Vector2(-110f, -66f), ConfirmButtonColor, OnConfirmClicked);
        CreateConfirmButton(boxRect, font, "CancelButton", "再等等", new Vector2(110f, -66f), CancelButtonColor, OnCancelClicked);

        confirmOverlay = overlay;
        overlay.SetActive(false);
    }

    private Button CreateConfirmButton(RectTransform parent, Font font, string name, string label,
        Vector2 position, Color color, UnityEngine.Events.UnityAction onClick)
    {
        GameObject go = new GameObject(name,
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);

        RectTransform rect = (RectTransform)go.transform;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(150f, 42f);

        Image bg = go.GetComponent<Image>();
        bg.color = color;
        Button button = go.GetComponent<Button>();
        button.targetGraphic = bg;
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(onClick);

        Text text = CreateText(rect, "Label", font, 18, ButtonTextColor);
        RectTransform labelRect = (RectTransform)text.transform;
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = Vector2.zero;
        labelRect.offsetMax = Vector2.zero;
        text.alignment = TextAnchor.MiddleCenter;
        text.text = label;
        return button;
    }

    private static Text CreateText(Transform parent, string name, Font font, int fontSize, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);

        Text text = go.GetComponent<Text>();
        text.font = font;
        text.fontSize = fontSize;
        text.color = color;
        text.raycastTarget = false;
        text.supportRichText = false;
        return text;
    }

    private void OnEnable()
    {
        Instance = this;
    }

    private void OnDisable()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        HideConfirm();
    }

    private void Update()
    {
        // Esc 关掉确认框 = 再等等（不打断其他 Esc 逻辑：只有框开着时才消费）
        if (confirmOverlay != null && confirmOverlay.activeSelf && Input.GetKeyDown(KeyCode.Escape))
        {
            HideConfirm();
        }
    }

    /// <summary>HUD 每 0.05s 调一次：按快照刷新经营条（内容没变就不重写文本）。</summary>
    public void Apply(InnHudState state)
    {
        bool visible = state.canToggleBusiness && !string.IsNullOrEmpty(state.businessLabel);
        if (visible != shownVisible)
        {
            shownVisible = visible;
            if (actionButton != null) actionButton.gameObject.SetActive(visible);
            if (infoText != null) infoText.gameObject.SetActive(visible);
            if (!visible)
            {
                HideConfirm();
            }
        }

        if (!visible)
        {
            return;
        }

        if (state.phase != shownPhase)
        {
            shownPhase = state.phase;
            if (actionBackground != null)
            {
                actionBackground.color = state.phase == (int)InnDayPhase.Open ? OpenButtonColor : PrepButtonColor;
            }
        }

        if (actionLabel != null && state.businessLabel != shownAction)
        {
            shownAction = state.businessLabel;
            actionLabel.text = state.businessLabel;
        }

        if (actionButton != null)
        {
            actionButton.interactable = state.canToggleBusiness;
        }

        string info = state.forecastText ?? string.Empty;
        if (infoText != null && info != shownInfo)
        {
            shownInfo = info;
            infoText.text = info;
        }
    }

    /// <summary>
    /// 弹出打烊确认（<see cref="InnDirector.RequestCloseEarly"/> 调）。找不到经营条时返回 false，
    /// 由调用方决定直接打烊，不把玩家卡在营业态。
    /// </summary>
    public static bool ShowCloseConfirm(string message, Action onConfirm)
    {
        InnBusinessBar bar = Instance != null ? Instance : FindObjectOfType<InnBusinessBar>();
        if (bar == null)
        {
            return false;
        }

        bar.ShowConfirm(message, onConfirm);
        return true;
    }

    private void ShowConfirm(string message, Action onConfirm)
    {
        if (confirmOverlay == null)
        {
            onConfirm?.Invoke();
            return;
        }

        pendingConfirm = onConfirm;
        if (confirmMessage != null)
        {
            confirmMessage.text = message ?? string.Empty;
        }

        confirmOverlay.SetActive(true);
        confirmOverlay.transform.SetAsLastSibling();
    }

    private void HideConfirm()
    {
        pendingConfirm = null;
        if (confirmOverlay != null && confirmOverlay.activeSelf)
        {
            confirmOverlay.SetActive(false);
        }
    }

    private void OnActionClicked()
    {
        InnDirector director = InnDirector.Instance;
        if (director != null)
        {
            director.ToggleBusiness();
        }
    }

    private void OnConfirmClicked()
    {
        Action callback = pendingConfirm;
        HideConfirm();
        callback?.Invoke();
    }

    private void OnCancelClicked()
    {
        HideConfirm();
    }
}
