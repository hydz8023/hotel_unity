using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 账房面板（第 13 周，Y 键）。上半是**客栈等级**，下半是**钱庄**。
///
/// 为什么把两件事放一个面板：它们回答的是同一个问题 ——「我现在的钱该往哪放」。
/// 升级要钱、借钱能升级、升级能借更多，拆成两个面板玩家就得来回按两个键对账。
///
/// **整个面板是代码搭的**（没有预制体），和 MenuPanel / RoomPanel 同一套路。
/// 面板只调 InnDirector 的 TryUpgradeRank / TryBorrow / TryRepay 三个入口，
/// 自己不判门槛、不碰钱包 —— 判定逻辑必须只有一份。
/// </summary>
public class LedgerPanel : UIPanelBase
{
    private static readonly Color WindowColor = new Color(0.11f, 0.11f, 0.13f, 0.98f);
    private static readonly Color TitleColor = new Color(1f, 0.87f, 0.55f);
    private static readonly Color SectionColor = new Color(0.92f, 0.8f, 0.58f);
    private static readonly Color BodyColor = new Color(0.84f, 0.86f, 0.9f);
    private static readonly Color HintColor = new Color(0.6f, 0.63f, 0.68f);

    private const float WindowWidth = 780f;
    private const float WindowHeight = 620f;

    private Text rankTitleText;
    private Text rankBonusText;
    private Text rankCondText;
    private Text rankUnlockText;
    private Text upgradeLabel;
    private Button upgradeButton;

    private Text bankLineText;
    private Text bankHintText;
    private Text loanLabel;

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

        RectTransform root = transform as RectTransform;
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

        Text title = CreateText(window, "Title", "账房", TextAnchor.MiddleLeft, 30);
        title.color = TitleColor;
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -64f), new Vector2(-28f, -12f));

        // ── 上半：客栈等级 ──
        Text rankSection = CreateText(window, "RankSection", "客栈名号", TextAnchor.MiddleLeft, 19);
        rankSection.color = SectionColor;
        Place(rankSection.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -100f), new Vector2(-28f, -68f));

        rankTitleText = CreateText(window, "RankTitle", string.Empty, TextAnchor.MiddleLeft, 22);
        rankTitleText.supportRichText = true;
        Place(rankTitleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -140f), new Vector2(-28f, -102f));

        rankBonusText = CreateText(window, "RankBonus", string.Empty, TextAnchor.MiddleLeft, 16);
        rankBonusText.color = BodyColor;
        Place(rankBonusText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -168f), new Vector2(-28f, -142f));

        rankCondText = CreateText(window, "RankCond", string.Empty, TextAnchor.MiddleLeft, 16);
        rankCondText.color = HintColor;
        Place(rankCondText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -196f), new Vector2(-28f, -170f));

        upgradeButton = CreateButton(window, "UpgradeButton", "升级", new Color(0.32f, 0.36f, 0.26f));
        Place(upgradeButton.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(28f, -248f), new Vector2(348f, -202f));
        upgradeButton.onClick.AddListener(OnUpgradeClicked);
        upgradeLabel = upgradeButton.GetComponentInChildren<Text>();

        rankUnlockText = CreateText(window, "RankUnlock", string.Empty, TextAnchor.UpperLeft, 15);
        rankUnlockText.color = HintColor;
        rankUnlockText.supportRichText = true;
        Place(rankUnlockText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -296f), new Vector2(-28f, -254f));

        // ── 下半：钱庄 ──
        Text bankSection = CreateText(window, "BankSection", "钱庄", TextAnchor.MiddleLeft, 19);
        bankSection.color = SectionColor;
        Place(bankSection.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -340f), new Vector2(-28f, -308f));

        bankLineText = CreateText(window, "BankLine", string.Empty, TextAnchor.MiddleLeft, 18);
        bankLineText.supportRichText = true;
        Place(bankLineText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -376f), new Vector2(-28f, -342f));

        Button borrowButton = CreateButton(window, "BorrowButton", "借 100 两", new Color(0.28f, 0.30f, 0.38f));
        Place(borrowButton.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(28f, -428f), new Vector2(228f, -382f));
        borrowButton.onClick.AddListener(OnBorrowClicked);

        Button repayButton = CreateButton(window, "RepayButton", "还 100 两", new Color(0.34f, 0.30f, 0.24f));
        Place(repayButton.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(240f, -428f), new Vector2(440f, -382f));
        repayButton.onClick.AddListener(OnRepayClicked);

        bankHintText = CreateText(window, "BankHint", string.Empty, TextAnchor.UpperLeft, 15);
        bankHintText.color = HintColor;
        Place(bankHintText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -496f), new Vector2(-28f, -434f));

        // 右下角「共欠 N 两」：从 62% 处起，避开左边的两个按钮
        loanLabel = CreateText(window, "LoanLabel", string.Empty, TextAnchor.MiddleRight, 16);
        loanLabel.color = BodyColor;
        Place(loanLabel.rectTransform, new Vector2(0.62f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -428f), new Vector2(-28f, -382f));

        Button closeButton = CreateButton(window, "CloseButton", "合上账本", new Color(0.34f, 0.28f, 0.22f));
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
            if (rankTitleText != null)
            {
                rankTitleText.text = "没有 InnDirector（场景未就绪）";
            }

            return;
        }

        int silver = PlayerWallet.Instance != null ? PlayerWallet.Instance.Silver : 0;
        int rank = director.RankLevel;
        InnRankInfo info = director.Rank;

        // ── 等级 ──
        rankTitleText.text = $"<color=#F2D27A>{InnRank.Label(rank)}</color>" +
                             $"　<size=16><color=#9A9A9A>（{rank}/{InnRank.MaxLevel} 级）</color></size>";

        rankBonusText.text =
            $"客流 +{info.guestBonus}/日　房费 +{info.roomFeeBonus} 两/位　钱庄额度 {info.loanLimit} 两";

        rankCondText.text = InnRank.RequirementText(rank, director.ExpandCount, director.Rooms.Count, silver);

        if (InnRank.IsMax(rank))
        {
            upgradeLabel.text = "已到顶";
            upgradeButton.interactable = false;
            rankUnlockText.text = "名号客栈：再往上没有路了，剩下的是把生意做稳。";
        }
        else
        {
            InnRankInfo next = InnRank.Next(rank);
            bool can = director.CanUpgradeRank(out string reason);
            upgradeLabel.text = $"升级到「{next.name}」（{next.upgradeCost} 两）";
            upgradeButton.interactable = can;
            rankUnlockText.text = can
                ? $"升上去：客流 +{next.guestBonus}/日、房费 +{next.roomFeeBonus} 两、额度 {next.loanLimit} 两，" +
                  $"解锁 {next.unlockText}"
                : $"<color=#C8A06A>还差：{reason}</color>\n<size=14>解锁 {next.unlockText}</size>";
        }

        // ── 钱庄 ──
        InnBank bank = director.Bank;
        int limit = info.loanLimit;
        int step = Step();

        string debt = bank.HasDebt
            ? $"<color=#E09A82>欠 {bank.Principal} 两</color>"
            : "<color=#8FA88F>无欠款</color>";
        bankLineText.text = $"{debt}　日息 {bank.InterestDue} 两/天（{RatePercent()}%/天）" +
                            $"　可借 {bank.Available(limit)} / {limit} 两";

        loanLabel.text = bank.HasDebt ? $"共欠 {bank.Principal} 两" : string.Empty;

        bankHintText.text = bank.HasDebt
            ? $"每天打烊自动扣 {bank.InterestDue} 两利息；付不出会滚进本金。\n" +
              "额度跟着客栈等级走 —— 升一级，能借的更多。"
            : "借来的钱当天就能用（买床、扩建、升级）。\n" +
              "不还会一直生利息，日结里会单独写一行。";

        // 按钮文案跟着步长与额度走，别让玩家以为「借 100」能借出 200
        SetButtonLabel("BorrowButton", bank.Available(limit) > 0
            ? $"借 {Mathf.Min(step, bank.Available(limit))} 两"
            : "额度已满");
        SetButtonLabel("RepayButton", bank.HasDebt ? $"还 {Mathf.Min(step, bank.Principal)} 两" : "无债可还");
    }

    private static int Step()
    {
        InnDirector director = InnDirector.Instance;
        int step = director != null && director.Config != null ? director.Config.loanStep : 100;
        return Mathf.Max(1, step);
    }

    private static string RatePercent()
    {
        InnDirector director = InnDirector.Instance;
        float rate = director != null && director.Config != null ? director.Config.loanDailyRate : 0f;
        return (rate * 100f).ToString("0.#");
    }

    /// <summary>按名字找按钮并改文案（按钮是代码搭的，没存字段的就用这一手）。</summary>
    private void SetButtonLabel(string buttonName, string label)
    {
        Transform found = FindRecursive(transform, buttonName);
        if (found == null)
        {
            return;
        }

        Text text = found.GetComponentInChildren<Text>();
        if (text != null && text.text != label)
        {
            text.text = label;
        }
    }

    // ── 交互 ───────────────────────────────────────────

    private void OnUpgradeClicked()
    {
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return;
        }

        if (director.TryUpgradeRank(out string message))
        {
            UIToast.Show(message, 5f);
        }
        else
        {
            UIToast.ShowWarning(message);
        }

        Refresh();
    }

    private void OnBorrowClicked()
    {
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return;
        }

        if (director.TryBorrow(Step(), out string message))
        {
            UIToast.Show(message, 4f);
        }
        else
        {
            UIToast.ShowWarning(message);
        }

        Refresh();
    }

    private void OnRepayClicked()
    {
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return;
        }

        if (director.TryRepay(Step(), out string message))
        {
            UIToast.Show(message, 4f);
        }
        else
        {
            UIToast.ShowWarning(message);
        }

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
        // 关掉颜色过渡：ColorTint 会接管 targetGraphic 的颜色，
        // 把「不可点」与「可点」的底色差异一起刷掉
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

    private static Transform FindRecursive(Transform root, string name)
    {
        if (root.name == name)
        {
            return root;
        }

        foreach (Transform child in root)
        {
            Transform found = FindRecursive(child, name);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }
}
