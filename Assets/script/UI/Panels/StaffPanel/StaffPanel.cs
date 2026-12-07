using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 伙计面板（第 15 周，N 键）：**谁在当值 + 学过什么功夫 + 今天有谁可请**。
/// 第 5 步加了第三段「今日应聘」：候选人自带手艺，雇金里折一笔溢价；
/// 按钮上的字就是「为什么现在请不了」，判定全问 director.CanHireCandidate。
///
/// 为什么要单独一个面板：第 15 周把「用人」变成了有成本的事（雇金 + 日薪），
/// 又给每个岗位配了词条（轻功 / 刀法）。再靠 H / C / P 三个键盲按，
/// 玩家永远看不出「这人值不值这个价、再练一级要多少钱」。
///
/// **整个面板是代码搭的**（没有预制体），和 MenuPanel / RoomPanel / LedgerPanel / FactionEventPanel 同一套路。
/// 面板只调 InnDirector 的 TryHire / Fire / TryLearnSkill 三个入口，
/// 门槛判定（够不够钱、人在不在、有没有到顶）全部问 `director.CanLearnSkill` ——
/// 面板自己不写一遍，否则改一次门槛就要改两处。
/// </summary>
public class StaffPanel : UIPanelBase
{
    private static readonly Color WindowColor = new Color(0.11f, 0.11f, 0.13f, 0.98f);
    private static readonly Color TitleColor = new Color(1f, 0.87f, 0.55f);
    private static readonly Color SectionColor = new Color(0.92f, 0.8f, 0.58f);
    private static readonly Color BodyColor = new Color(0.84f, 0.86f, 0.9f);
    private static readonly Color HintColor = new Color(0.6f, 0.63f, 0.68f);
    private static readonly Color OnDutyColor = new Color(0.46f, 0.80f, 0.68f);
    private static readonly Color OffDutyColor = new Color(0.62f, 0.60f, 0.58f);

    private static readonly Color HireColor = new Color(0.28f, 0.36f, 0.30f);
    private static readonly Color FireColor = new Color(0.38f, 0.28f, 0.26f);
    private static readonly Color LearnColor = new Color(0.34f, 0.32f, 0.24f);
    private static readonly Color DisabledColor = new Color(0.22f, 0.22f, 0.24f);
    private static readonly Color WarnColor = new Color(0.95f, 0.72f, 0.42f);

    private const float WindowWidth = 640f;

    /// <summary>候选段要 5 行 ×36 + 两行标题，640 放不下。900 与 LedgerPanel 的 840 同量级
    /// （1080 参考分辨率、按宽缩放，上下各留约 90）。关门按钮贴窗口底，和候选段不打架。</summary>
    private const float WindowHeight = 900f;

    /// <summary>候选段最多几行。和 InnConfig.candidateMaxPoolSize 对齐，改那边要改这里。</summary>
    private const int MaxCandidateRows = 5;

    /// <summary>一行员工占 80：上面 40 是雇人，下面 40 是词条。步进取 84 留 4 像素缝。</summary>
    private const float RoleRowStep = 84f;

    /// <summary>没有词条的岗位只占一行（雇人行），比有词条的少 40。</summary>
    private const float RoleRowStepNoSkill = RoleRowStep - 40f;

    /// <summary>一个岗位的界面组：状态文字 + 雇/解雇按钮 + 词条名 / 效果 / 升级按钮。</summary>
    private sealed class RoleRow
    {
        public Text nameText;
        public Text statusText;
        public Button dutyButton;
        public Text dutyLabel;

        public Text skillNameText;
        public Text skillEffectText;
        public Button learnButton;
        public Text learnLabel;
    }

    /// <summary>一位应聘者的界面组。空行直接整组隐藏，不留空框。</summary>
    private sealed class CandidateRow
    {
        public Text nameText;
        public Text skillText;
        public Button hireButton;
        public Text hireLabel;

        public void SetVisible(bool visible)
        {
            nameText.gameObject.SetActive(visible);
            skillText.gameObject.SetActive(visible);
            hireButton.gameObject.SetActive(visible);
        }
    }

    private readonly RoleRow[] rows = new RoleRow[InnPayroll.RoleCount];
    private readonly CandidateRow[] candidateRows = new CandidateRow[MaxCandidateRows];
    private Text walletText;
    private Text candidateHint;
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

        Text title = CreateText(window, "Title", "伙计", TextAnchor.MiddleLeft, 30);
        title.color = TitleColor;
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(24f, -62f), new Vector2(-24f, -12f));

        // 右上角：手上多少银两。雇人 / 学艺都要现钱，别让玩家一边看价格一边猜余额
        walletText = CreateText(window, "Wallet", string.Empty, TextAnchor.MiddleRight, 17);
        walletText.color = BodyColor;
        Place(walletText.rectTransform, new Vector2(0.5f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -62f), new Vector2(-24f, -12f));

        // ── 段一：当值 ──
        Text dutySection = CreateText(window, "DutySection", "当值", TextAnchor.MiddleLeft, 19);
        dutySection.color = SectionColor;
        Place(dutySection.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(24f, -96f), new Vector2(-24f, -66f));

        float rowTop = 102f;
        for (int i = 0; i < InnPayroll.RoleCount; i++)
        {
            InnStaffRole role = (InnStaffRole)i;
            rows[i] = BuildRow(window, role, rowTop);
            // 有词条的岗位占两行（雇人 + 词条），没有的只占一行。
            // 说书人没有词条 —— 他的本事是嘴，不是身手（和掌柜同一条理由）
            rowTop += InnStaffSkill.SkillOf(role) == StaffSkillId.None
                ? RoleRowStepNoSkill
                : RoleRowStep;
        }

        // ── 段二：功夫 ──
        // 五个岗位的雇人行占到 402（店小二 / 厨子各带一行词条），所以这一段从 406 起
        Text skillSection = CreateText(window, "SkillSection", "功夫", TextAnchor.MiddleLeft, 19);
        skillSection.color = SectionColor;
        Place(skillSection.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(24f, -436f), new Vector2(-24f, -406f));

        Text skillHint = CreateText(window, "SkillHint",
            "请师傅是一次性花费，不随雇人重置：换人不退钱，手艺也不丢。",
            TextAnchor.MiddleLeft, 15);
        skillHint.color = HintColor;
        Place(skillHint.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(24f, -462f), new Vector2(-24f, -438f));

        Text footer = CreateText(window, "Footer",
            "掌柜、说书人、护院不配词条：掌柜靠判断（分房），说书人靠嘴（招客），护院靠身板（压闹事）。\n" +
            "说书人要大堂摆够 2 个餐位（一桌两椅）才开得了讲，否则只有工钱、没有效果。\n" +
            "护院只在侠客饿着走人时有用：声誉 −5 压回 −3，布局配齐之后他多半站一天白拿工钱。\n" +
            "刀法让厨房少拒单（排满 3 单就不再接），轻功让跑堂少让人等。",
            TextAnchor.UpperLeft, 15);
        footer.color = HintColor;
        // 四行 15 号字约 88 高
        Place(footer.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(24f, -558f), new Vector2(-24f, -470f));

        // ── 段三：今日应聘（第 15 周第 5 步）──
        // 5 行从 -640 排到 -820；关门按钮贴窗口底（-840 起），两不打架。
        Text candidateSection = CreateText(window, "CandidateSection", "今日应聘", TextAnchor.MiddleLeft, 19);
        candidateSection.color = SectionColor;
        Place(candidateSection.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(24f, -610f), new Vector2(-24f, -580f));

        candidateHint = CreateText(window, "CandidateHint", string.Empty, TextAnchor.MiddleLeft, 15);
        candidateHint.color = HintColor;
        Place(candidateHint.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(24f, -636f), new Vector2(-24f, -612f));

        for (int i = 0; i < MaxCandidateRows; i++)
        {
            candidateRows[i] = BuildCandidateRow(window, i, 640f + i * 36f);
        }

        Button closeButton = CreateButton(window, "CloseButton", "关门", new Color(0.34f, 0.28f, 0.22f));
        Place(closeButton.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(-184f, 16f), new Vector2(-24f, 60f));
        closeButton.onClick.AddListener(RequestClose);
    }

    /// <summary>
    /// 一个岗位占两行：上一行雇人（名字 / 状态 / 雇-解雇），下一行词条（名字 / 效果 / 请师傅）。
    /// 掌柜没有词条，第二行留空但**不留白框** —— 空框会让人以为那里坏了。
    ///
    /// 坐标约定同 LedgerPanel：anchor 全是 (x,1)，offsetMin.y 是**下边**、offsetMax.y 是**上边**，
    /// 两者都是负值（距窗口顶部的距离）。所以「上边更靠近 0、下边更负」，
    /// 写反了会得到负高度 —— 控件不显示，但也不报错。
    /// </summary>
    private RoleRow BuildRow(RectTransform window, InnStaffRole role, float rowTop)
    {
        RoleRow row = new RoleRow();
        float dutyBottom = -(rowTop + 40f);

        row.nameText = CreateText(window, "Name_" + role, InnStaffRoleText(role), TextAnchor.MiddleLeft, 19);
        row.nameText.color = BodyColor;
        Place(row.nameText.rectTransform, new Vector2(0f, 1f), new Vector2(0.40f, 1f),
            new Vector2(24f, dutyBottom), new Vector2(0f, -rowTop));

        row.statusText = CreateText(window, "Status_" + role, string.Empty, TextAnchor.MiddleLeft, 16);
        row.statusText.supportRichText = true;
        Place(row.statusText.rectTransform, new Vector2(0.40f, 1f), new Vector2(0.66f, 1f),
            new Vector2(0f, dutyBottom), new Vector2(0f, -rowTop));

        row.dutyButton = CreateButton(window, "Duty_" + role, "雇", HireColor);
        Place(row.dutyButton.GetComponent<RectTransform>(), new Vector2(0.66f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, dutyBottom + 4f), new Vector2(-24f, -(rowTop + 4f)));
        row.dutyButton.onClick.AddListener(() => OnDutyClicked(role));
        row.dutyLabel = row.dutyButton.GetComponentInChildren<Text>();

        if (InnStaffSkill.SkillOf(role) == StaffSkillId.None)
        {
            return row;
        }

        // 词条行紧贴雇人行下面，高 36、与下一行留 8 像素缝
        float skillTop = rowTop + 40f;
        float skillBottom = -(skillTop + 36f);

        row.skillNameText = CreateText(window, "SkillName_" + role, string.Empty,
            TextAnchor.MiddleLeft, 17);
        row.skillNameText.color = new Color(0.86f, 0.80f, 0.64f);
        Place(row.skillNameText.rectTransform, new Vector2(0f, 1f), new Vector2(0.40f, 1f),
            new Vector2(40f, skillBottom), new Vector2(0f, -skillTop));

        row.skillEffectText = CreateText(window, "SkillEffect_" + role, string.Empty,
            TextAnchor.MiddleLeft, 15);
        row.skillEffectText.color = HintColor;
        Place(row.skillEffectText.rectTransform, new Vector2(0.40f, 1f), new Vector2(0.66f, 1f),
            new Vector2(0f, skillBottom), new Vector2(0f, -skillTop));

        row.learnButton = CreateButton(window, "Learn_" + role, "请师傅", LearnColor);
        Place(row.learnButton.GetComponent<RectTransform>(), new Vector2(0.66f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, skillBottom + 3f), new Vector2(-24f, -(skillTop + 3f)));
        row.learnButton.onClick.AddListener(() => OnLearnClicked(role));
        row.learnLabel = row.learnButton.GetComponentInChildren<Text>();

        return row;
    }

    private static string InnStaffRoleText(InnStaffRole role)
    {
        switch (role)
        {
            case InnStaffRole.Waiter: return "店小二";
            case InnStaffRole.Cook: return "厨子";
            case InnStaffRole.Steward: return "掌柜";
            case InnStaffRole.Storyteller: return "说书人";
            case InnStaffRole.Guard: return "护院";
            default: return "伙计";
        }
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
            if (walletText != null)
            {
                walletText.text = "没有 InnDirector";
            }

            return;
        }

        int silver = PlayerWallet.Instance != null ? PlayerWallet.Instance.Silver : 0;
        walletText.text = $"手上 {silver} 两";

        InnPayrollRates pay = director.PayrollRates;
        InnSkillRates skills = director.SkillRates;

        for (int i = 0; i < rows.Length; i++)
        {
            InnStaffRole role = (InnStaffRole)i;
            RoleRow row = rows[i];
            if (row == null)
            {
                continue;
            }

            bool onDuty = director.IsStaffOnDuty(role);
            row.statusText.text = role == InnStaffRole.Storyteller
                ? StorytellerStatus(director, onDuty, InnPayroll.WageOf(role, pay))
                : onDuty
                    ? $"<color=#{ColorUtility.ToHtmlStringRGB(OnDutyColor)}>在岗</color>" +
                      $"<color=#6E6E74>　日薪 {InnPayroll.WageOf(role, pay)}</color>"
                    : $"<color=#{ColorUtility.ToHtmlStringRGB(OffDutyColor)}>未雇</color>";

            // 雇人一次要收「雇金 + 当天工钱」，所以按钮显示的是实际扣款额，
            // 不是雇金本身 —— 玩家照着这个数按下去，不会出现「说的 15 扣了 21」
            int quote = director.HireQuote(role);
            row.dutyLabel.text = onDuty ? "解雇" : $"雇 {quote} 两";
            SetButtonColor(row.dutyButton, onDuty ? FireColor : HireColor);

            if (row.learnButton == null)
            {
                continue;
            }

            StaffSkillId id = InnStaffSkill.SkillOf(role);
            int level = director.Skills.LevelOf(role);
            row.skillNameText.text = $"{InnStaffSkill.SkillName(id)}　{InnStaffSkill.LevelName(level)}";

            // 未学时显示「学一级能得到什么」—— 面板是购买决策的地方，
            // 只写「未学」等于让玩家盲买
            row.skillEffectText.text = level >= InnStaffSkill.MaxLevel
                ? $"{InnStaffSkill.Describe(id, level, skills)}（已到顶）"
                : InLevelEffectText(id, level, skills);

            if (level >= InnStaffSkill.MaxLevel)
            {
                row.learnLabel.text = "已精通";
                row.learnButton.interactable = false;
                SetButtonColor(row.learnButton, DisabledColor);
                continue;
            }

            bool can = director.CanLearnSkill(role, out int cost, out string reason);
            row.learnLabel.text = LearnLabel(onDuty, cost, silver, reason);
            row.learnButton.interactable = can;
            SetButtonColor(row.learnButton, can ? LearnColor : DisabledColor);
        }

        RefreshCandidates(director);
    }

    /// <summary>
    /// 说书人的状态列：别的岗位只要在岗就算数，他不一定 —— 大堂没茶座就开不了讲，
    /// 工钱照付、效果为零。这是全店最容易让玩家觉得「钱凭空少了」的一处，
    /// 所以必须在状态列当场写出来，而不是等他翻日结时才发现。
    /// </summary>
    private static string StorytellerStatus(InnDirector director, bool onDuty, int wage)
    {
        if (!onDuty)
        {
            return $"<color=#{ColorUtility.ToHtmlStringRGB(OffDutyColor)}>未雇</color>";
        }

        bool working = director.StorytellerPerforming;
        string state = working ? "开讲中" : "缺茶座";
        Color stateColor = working ? OnDutyColor : WarnColor;
        return $"<color=#{ColorUtility.ToHtmlStringRGB(stateColor)}>{state}</color>" +
               $"<color=#6E6E74>　日薪 {wage}</color>";
    }

    /// <summary>学下一级的效果。「×1.30 → ×1.60」这种写法玩家才看得出升级有没有用。</summary>
    private static string InLevelEffectText(StaffSkillId id, int level, InnSkillRates rates)    {
        int next = level + 1;
        switch (id)
        {
            case StaffSkillId.Qinggong:
            {
                float now = InnStaffSkill.MoveSpeedMultiplier(level, rates);
                float then = InnStaffSkill.MoveSpeedMultiplier(next, rates);
                return $"移速 ×{now:0.00} → ×{then:0.00}";
            }

            case StaffSkillId.Daofa:
            {
                float now = InnStaffSkill.KitchenBonus(level, rates);
                float then = InnStaffSkill.KitchenBonus(next, rates);
                return $"出菜 +{now:0.0} → +{then:0.0}";
            }

            default:
                return string.Empty;
        }
    }

    /// <summary>
    /// 按钮上那句话就是「为什么现在按不了」。比灰按钮 + 底部一行提示有用得多。
    /// 文案刻意短：这一列只有 200 像素。
    /// </summary>
    private static string LearnLabel(bool onDuty, int cost, int silver, string reason)
    {
        if (!onDuty)
        {
            return "先雇人";
        }

        if (silver < cost)
        {
            return $"差 {cost - silver} 两";
        }

        return string.IsNullOrEmpty(reason) ? $"请师傅 {cost} 两" : "请师傅";
    }

    private static void SetButtonColor(Button button, Color color)
    {
        if (button == null)
        {
            return;
        }

        Image bg = button.targetGraphic as Image;
        if (bg != null)
        {
            bg.color = color;
        }
    }

    // ── 交互 ───────────────────────────────────────────

    private void OnDutyClicked(InnStaffRole role)
    {
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return;
        }

        if (director.IsStaffOnDuty(role))
        {
            director.Fire(role);
            UIToast.Show($"{InnStaffRoleText(role)}走了", 3f);
        }
        else if (director.TryHire(role))
        {
            // 雇人的成败提示在 TryHire 里已经写过一次（含「雇不起」的原因），
            // 这里只补一句「他来了之后会干什么」
            UIToast.Show($"{InnStaffRoleText(role)}上工了：{RoleEffectText(role)}", 4f);
            InnAudio.Play(InnSfx.Coin);
        }

        Refresh();
    }

    private void OnLearnClicked(InnStaffRole role)
    {
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return;
        }

        if (director.TryLearnSkill(role, out string message))
        {
            UIToast.Show(message, 5f);
            InnAudio.Play(InnSfx.Coin);
        }
        else
        {
            UIToast.ShowWarning(message);
        }

        Refresh();
    }

    /// <summary>候选行：名字·岗位 / 手艺预览 / 「请 N 两」按钮。</summary>
    private CandidateRow BuildCandidateRow(RectTransform window, int index, float rowTop)
    {
        CandidateRow row = new CandidateRow();
        float bottom = -(rowTop + 32f);

        row.nameText = CreateText(window, "CandName_" + index, string.Empty, TextAnchor.MiddleLeft, 16);
        row.nameText.color = BodyColor;
        Place(row.nameText.rectTransform, new Vector2(0f, 1f), new Vector2(0.28f, 1f),
            new Vector2(24f, bottom), new Vector2(0f, -rowTop));

        row.skillText = CreateText(window, "CandSkill_" + index, string.Empty, TextAnchor.MiddleLeft, 15);
        row.skillText.color = HintColor;
        Place(row.skillText.rectTransform, new Vector2(0.28f, 1f), new Vector2(0.72f, 1f),
            new Vector2(0f, bottom), new Vector2(0f, -rowTop));

        // 闭包捕局部变量，别捕循环变量（不然五个按钮全指向最后一个 index）
        int idx = index;
        row.hireButton = CreateButton(window, "CandHire_" + index, "请", HireColor);
        Place(row.hireButton.GetComponent<RectTransform>(), new Vector2(0.72f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, bottom + 3f), new Vector2(-24f, -(rowTop + 3f)));
        row.hireButton.onClick.AddListener(() => OnCandidateClicked(idx));
        row.hireLabel = row.hireButton.GetComponentInChildren<Text>();

        return row;
    }

    private void RefreshCandidates(InnDirector director)
    {
        candidateHint.text = InnCandidates.HintText(
            director.RankLevel, director.ReputationValue, director.CandidateRules);

        IReadOnlyList<InnCandidate> pool = director.CandidatesToday;
        for (int i = 0; i < candidateRows.Length; i++)
        {
            CandidateRow row = candidateRows[i];
            if (row == null)
            {
                continue;
            }

            bool show = i < pool.Count;
            row.SetVisible(show);
            if (!show)
            {
                continue;
            }

            InnCandidate c = pool[i];
            row.nameText.text = $"{c.name} · {InnStaffRoleText(c.role)}";
            row.skillText.text = InnCandidates.SkillText(c, director.SkillRates);

            bool can = director.CanHireCandidate(i, out string reason);
            row.hireLabel.text = c.taken
                ? "已请走"
                : can ? $"请 {director.CandidateHireQuote(i)} 两" : reason;
            row.hireButton.interactable = can;
            SetButtonColor(row.hireButton, can ? HireColor : DisabledColor);
        }
    }

    private void OnCandidateClicked(int index)
    {
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return;
        }

        if (director.TryHireCandidate(index, out string message))
        {
            UIToast.Show(message, 4f);
            InnAudio.Play(InnSfx.Coin);
        }
        else
        {
            UIToast.ShowWarning(message);
        }

        Refresh();
    }

    private static string RoleEffectText(InnStaffRole role)
    {
        switch (role)
        {
            case InnStaffRole.Waiter: return "客人不用自己进屋，每引一位多收小费";
            case InnStaffRole.Cook: return "厨房自动出菜，不用一直按 K";
            case InnStaffRole.Steward: return "按房间标签分房，标签房能收溢价";
            case InnStaffRole.Storyteller: return InnStoryteller.EffectText();
            case InnStaffRole.Guard: return InnGuard.EffectText();
            default: return string.Empty;
        }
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
        // 把「不可点」与「可点」的底色差异一起刷掉（和 LedgerPanel 同一处理）
        button.transition = Selectable.Transition.None;

        Text text = CreateText(obj.transform, "Label", label, TextAnchor.MiddleCenter, 17);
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
