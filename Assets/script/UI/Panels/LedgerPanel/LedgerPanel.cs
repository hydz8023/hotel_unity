using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 账房面板（第 13 周，Y 键）。三段：**客栈等级** / **钱庄** / **江湖关系**（第 14 周加）。
///
/// 为什么把三件事放一个面板：它们回答的是同一个问题 ——「我现在的处境如何、钱该往哪放」。
/// 升级要钱、借钱能升级、升级能借更多；而四势力的态度决定来的客人是哪一路，
/// 反过来影响该不该扩建客房、上哪道菜。拆成几个面板玩家就得来回按几个键对账。
///
/// **整个面板是代码搭的**（没有预制体），和 MenuPanel / RoomPanel / FactionEventPanel 同一套路。
/// 面板只调 InnDirector 的 TryUpgradeRank / TryBorrow / TryRepay 三个入口，
/// 读好感也只读 `director.Favor` —— 自己不判门槛、不碰钱包、不算档位。
/// </summary>
public class LedgerPanel : UIPanelBase
{
    private static readonly Color WindowColor = new Color(0.11f, 0.11f, 0.13f, 0.98f);
    private static readonly Color TitleColor = new Color(1f, 0.87f, 0.55f);
    private static readonly Color SectionColor = new Color(0.92f, 0.8f, 0.58f);
    private static readonly Color BodyColor = new Color(0.84f, 0.86f, 0.9f);
    private static readonly Color HintColor = new Color(0.6f, 0.63f, 0.68f);

    private static readonly Color BarBackColor = new Color(0.19f, 0.20f, 0.23f, 1f);
    private static readonly Color BarMidColor = new Color(0.42f, 0.43f, 0.47f, 1f);

    private const float WindowWidth = 780f;
    private const float WindowHeight = 920f;

    // 好感条：一行 36 高，条本身 12 高、垂直居中
    private const float FavorRowHeight = 36f;
    private const float FavorBarHeight = 12f;

    /// <summary>好感一行的控件组（四个势力各一份，搭一次、刷新只改内容与条长）。</summary>
    private sealed class FavorRow
    {
        public Text relationText;
        public Image fill;
        public Text valueText;
    }

    private Text rankTitleText;
    private Text rankBonusText;
    private Text rankCondText;
    private Text rankUnlockText;
    private Text upgradeLabel;
    private Button upgradeButton;

    private Text bankLineText;
    private Text bankHintText;
    private Text alignmentText;
    private Text loanLabel;
    private Text analystText;
    private Button analystButton;

    // 江湖关系：按 InnFavor.Factions 的顺序（正 / 邪 / 朝廷 / 商帮）固定四行
    private FavorRow[] favorRows;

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

        // ── 第三段：江湖关系（第 14 周）──
        Text favorSection = CreateText(window, "FavorSection", "江湖关系", TextAnchor.MiddleLeft, 19);
        favorSection.color = SectionColor;
        Place(favorSection.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -536f), new Vector2(-28f, -504f));

        favorRows = new FavorRow[InnFavor.Factions.Length];
        float rowTop = 546f;
        for (int i = 0; i < InnFavor.Factions.Length; i++)
        {
            favorRows[i] = BuildFavorRow(window, InnFavor.Factions[i], rowTop);
            rowTop += FavorRowHeight;
        }

        // 第 17 周：正邪秤单列一行，不加进四行好感 —— 那是四本账，这是全店一杆秤。
        alignmentText = CreateText(window, "Alignment", string.Empty, TextAnchor.MiddleLeft, 18);
        alignmentText.color = SectionColor;
        Place(alignmentText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -736f), new Vector2(-28f, -698f));

        Text favorHintText = CreateText(window, "FavorHint",
            "每接待该势力一位客人 +1（每家每天最多 +3）；敌对（≤ −35）该势力客人就不来了。\n" +
            "摸到「敬重 +35」解锁该势力独家菜（标 ★）。正邪只由江湖事件的选择改动：\n" +
            "侠义 / 邪道让对应客人多两成、对头少两成；侠义 + 正派敬重时，踢馆有人帮腔。",
            TextAnchor.UpperLeft, 14);
        favorHintText.color = HintColor;

        // 三行 14 号字约 54 高；正邪行底部在 −736
        Place(favorHintText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -806f), new Vector2(-28f, -740f));

        // ── 第四段：包打听（第 21 周）──
        analystText = CreateText(window, "AnalystLine", string.Empty, TextAnchor.MiddleLeft, 16);
        analystText.color = BodyColor;
        Place(analystText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -866f), new Vector2(-28f, -818f));

        analystButton = CreateButton(window, "AnalystButton", "请乞儿入行", new Color(0.3f, 0.33f, 0.27f));
        Place(analystButton.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(540f, -864f), new Vector2(752f, -820f));
        analystButton.onClick.AddListener(OnAnalystClicked);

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

        RefreshFavor(director);

        if (alignmentText != null)
        {
            InnAlignment alignment = director.Alignment;
            alignmentText.text = $"正邪　{alignment.Describe()}";
            Color c = alignment.Tier == InnAlignmentTier.Just ? new Color(0.62f, 0.86f, 0.68f)
                : alignment.Tier == InnAlignmentTier.Wicked ? new Color(0.88f, 0.55f, 0.52f)
                : new Color(0.82f, 0.82f, 0.85f);
            alignmentText.color = c;
        }

        RefreshAnalyst(director);
    }

    /// <summary>包打听：入职后显示今晨情报；没入职写清门槛，避免玩家不知道去哪解锁。</summary>
    private void RefreshAnalyst(InnDirector director)
    {
        if (analystText == null || analystButton == null)
        {
            return;
        }

        if (director.AnalystHired)
        {
            analystText.text = "<color=#9FC49A>包打听在岗</color>　" +
                (string.IsNullOrEmpty(director.MorningIntel) ? "明早送出第一份情报" : director.MorningIntel);
            analystButton.interactable = false;
            SetButtonLabel("AnalystButton", "已在岗");
            return;
        }

        analystText.text = director.BeggarChainDone
            ? "<color=#D8C49A>乞儿链已走完，可请他入行</color>　不花银两、不领工钱"
            : "<color=#8A8F96>请先走完「乞儿入行」三步</color>　赠食 → 听风闻 → 击退混混";
        analystButton.interactable = director.BeggarChainDone;
        SetButtonLabel("AnalystButton", "请乞儿入行");
    }

    private void OnAnalystClicked()
    {
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return;
        }

        if (director.TryHireAnalyst(out string message))
        {
            UIToast.Show(message, 5f);
        }
        else
        {
            UIToast.ShowWarning(message);
        }

        Refresh();
    }

    /// <summary>
    /// 江湖关系四行：值、档位、口味称谓、条长。
    /// 档位与权重全部问 <see cref="InnFavor"/>，面板不自己写阈值 —— 否则改阈值就得改两处。
    /// </summary>
    private void RefreshFavor(InnDirector director)
    {
        InnFavor favor = director != null ? director.Favor : null;
        if (favor == null || favorRows == null)
        {
            return;
        }

        for (int i = 0; i < favorRows.Length; i++)
        {
            GuestFaction faction = InnFavor.Factions[i];
            int value = favor.Get(faction);
            FavorTier tier = InnFavor.TierOf(value);
            Color tierColor = FavorColor(tier);
            string hex = ColorUtility.ToHtmlStringRGB(tierColor);
            string sign = value > 0 ? "+" + value : value.ToString();

            // 口味称谓只是展示，真正的判定在 InnFavor.TierOf
            favorRows[i].relationText.text =
                $"<color=#{hex}>{InnFavor.TierName(tier)}</color>" +
                $"<color=#6E6E74> · </color>" +
                $"<color=#9A9A9A>{InnFavor.StandingText(faction, tier)}</color>";

            // ★ = 该势力独家菜已解锁（敬重）。玩家看到星就知道「该去菜单上那道菜了」
            favorRows[i].valueText.text = tier == FavorTier.Respected ? sign + "　★" : sign;
            favorRows[i].valueText.color = tierColor;

            SetFavorBar(favorRows[i].fill, value, tierColor);
        }
    }

    /// <summary>条从中点向两侧长：正数往右，负数往左。整条 = ±50，中点 = 0。</summary>
    private static void SetFavorBar(Image fill, int value, Color color)
    {
        if (fill == null)
        {
            return;
        }

        float ratio = Mathf.Clamp01(Mathf.Abs(value) / (float)InnFavor.Max);
        RectTransform rect = fill.rectTransform;

        if (value >= 0)
        {
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f + 0.5f * ratio, 1f);
        }
        else
        {
            rect.anchorMin = new Vector2(0.5f - 0.5f * ratio, 0f);
            rect.anchorMax = new Vector2(0.5f, 1f);
        }

        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        fill.color = color;
    }

    private static Color FavorColor(FavorTier tier)
    {
        switch (tier)
        {
            case FavorTier.Hostile: return new Color(0.88f, 0.40f, 0.36f);
            case FavorTier.Cold: return new Color(0.80f, 0.60f, 0.36f);
            case FavorTier.Friendly: return new Color(0.46f, 0.80f, 0.68f);
            case FavorTier.Respected: return new Color(0.98f, 0.82f, 0.42f);
            default: return new Color(0.66f, 0.69f, 0.74f);
        }
    }

    /// <summary>搭一行：势力名 / 档位·口味 / 条 / 数值。</summary>
    private static FavorRow BuildFavorRow(RectTransform window, GuestFaction faction, float rowTop)
    {
        FavorRow row = new FavorRow();
        float bottom = -(rowTop - FavorRowHeight);

        Text name = CreateText(window, "FavorName_" + faction,
            GuestFactionInfo.DisplayName(faction), TextAnchor.MiddleLeft, 18);

        float r, g, b;
        GuestFactionInfo.ColorOf(faction, out r, out g, out b);
        name.color = new Color(r, g, b);
        Place(name.rectTransform, new Vector2(0f, 1f), new Vector2(0.16f, 1f),
            new Vector2(28f, -rowTop), new Vector2(0f, bottom));

        row.relationText = CreateText(window, "FavorRelation_" + faction, string.Empty,
            TextAnchor.MiddleLeft, 16);
        row.relationText.supportRichText = true;
        Place(row.relationText.rectTransform, new Vector2(0.16f, 1f), new Vector2(0.47f, 1f),
            new Vector2(0f, -rowTop), new Vector2(0f, bottom));

        // 条：背景 + 填充 + 中线（中线后建，才盖在填充上面）
        Image bar = CreateImage(window, "FavorBar_" + faction, BarBackColor);
        float barCenter = rowTop - FavorRowHeight * 0.5f;
        Place(bar.rectTransform, new Vector2(0.48f, 1f), new Vector2(0.82f, 1f),
            new Vector2(0f, -(barCenter + FavorBarHeight * 0.5f)),
            new Vector2(0f, -(barCenter - FavorBarHeight * 0.5f)));

        row.fill = CreateImage(bar.transform, "Fill", BodyColor);
        Place(row.fill.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f),
            Vector2.zero, Vector2.zero);

        Image mid = CreateImage(bar.transform, "Mid", BarMidColor);
        Place(mid.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f),
            new Vector2(-1f, 0f), new Vector2(1f, 0f));

        row.valueText = CreateText(window, "FavorValue_" + faction, string.Empty,
            TextAnchor.MiddleRight, 17);
        Place(row.valueText.rectTransform, new Vector2(0.84f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -rowTop), new Vector2(-28f, bottom));

        return row;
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
