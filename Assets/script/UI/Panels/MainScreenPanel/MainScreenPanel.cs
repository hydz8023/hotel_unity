using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 主界面：启动时展示，点击「开始经营」关闭自身并打开 HUD 进入游戏。
/// 生成器模式：字段绑定位于 MainScreenPanelBase，此处仅承载业务逻辑。
///
/// 第 17 周起多一段**开档难度选择**：三档按钮动态建在根 RectTransform 上，
/// 不碰预制体（改 prefab 会被生成器覆盖）。选择即写 PlayerPrefs + 重算开局银两，
/// 进游戏后难度锁死，只有 F8 重开一局回主界面才能换。
/// </summary>
public class MainScreenPanel : MainScreenPanelBase
{
    private static readonly Color NormalButtonColor = new Color(0.24f, 0.25f, 0.29f, 0.96f);
    private static readonly Color SelectedButtonColor = new Color(0.42f, 0.34f, 0.18f, 0.98f);
    private static readonly Color SelectedTextColor = new Color(1f, 0.88f, 0.58f);
    private static readonly Color NormalTextColor = new Color(0.88f, 0.88f, 0.9f);

    private bool enteringGame;
    private bool difficultyBuilt;
    private readonly Button[] difficultyButtons = new Button[InnDifficultyTable.Count];
    private Text difficultyDesc;

    private bool scenarioBuilt;
    private readonly Button[] scenarioButtons = new Button[InnScenarioTable.Count];
    private Text scenarioDesc;

    private bool settingsBuilt;

    private void Awake()
    {
        // 兜底：prefab 字段未绑定时按节点名查找，避免重新生成 prefab 后丢引用
        if (button == null)
            button = FindRecursive(transform, "btn_Button")?.GetComponent<Button>();
    }

    public override void OnShow(object param)
    {
        enteringGame = false;
        BuildSettingsUi();
        BuildScenarioUi();
        RefreshScenarioUi();
        BuildDifficultyUi();
        RefreshDifficultyUi();

        // 玩家上次选过的剧本要在进游戏前落到钱包，否则 Awake 的 ResetToInitial
        // 用的是 Inspector 基准 150，繁华镇店会白拿 60 两
        if (PlayerWallet.Instance != null)
        {
            PlayerWallet.Instance.ApplyScenario(CurrentScenario());
        }

        if (button != null)
        {
            button.onClick.RemoveListener(OnStartClicked);
            button.onClick.AddListener(OnStartClicked);
        }
    }

    public override void OnClose()
    {
        if (button != null)
            button.onClick.RemoveListener(OnStartClicked);

        enteringGame = false;
    }

    private void OnStartClicked()
    {
        if (enteringGame)
        {
            return;
        }

        enteringGame = true;

        if (UIManager.Instance != null)
        {
            UIManager.Instance.EnterGame();
        }
        else
        {
            RequestClose();
        }
    }

    /// <summary>右上角「设置」：开档前就能调音量/画质/键位，不与下方的剧本/难度区重叠。</summary>
    private void BuildSettingsUi()
    {
        if (settingsBuilt)
        {
            return;
        }

        settingsBuilt = true;
        Button btn = CreateButton(transform, "SettingsButton", "设置", NormalButtonColor);
        Place(btn.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-210f, -100f), new Vector2(-40f, -55f));
        btn.onClick.AddListener(() =>
        {
            InnAudio.Play(InnSfx.Click);
            UIManager.ShowPanel<SettingsPanel>();
        });
    }

    // ── 开局剧本（第 21 周）────────────────────────────────────

    private void BuildScenarioUi()
    {
        if (scenarioBuilt)
        {
            return;
        }

        scenarioBuilt = true;

        Text label = CreateText(transform, "ScenarioLabel", "开局剧本（决定家底与名声）",
            TextAnchor.MiddleCenter, 17);
        label.color = new Color(0.82f, 0.76f, 0.62f);
        Place(label.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(-330f, 280f), new Vector2(330f, 320f));

        for (int i = 0; i < InnScenarioTable.Count; i++)
        {
            int captured = i;
            InnScenarioInfo info = InnScenarioTable.At(i);
            Button btn = CreateButton(transform, "Scenario" + i, info.name, NormalButtonColor);
            Place(btn.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(-330f + i * 220f, 210f), new Vector2(-120f + i * 220f, 270f));
            btn.onClick.AddListener(() => SelectScenario(captured));
            scenarioButtons[i] = btn;
        }

        scenarioDesc = CreateText(transform, "ScenarioDesc", string.Empty, TextAnchor.MiddleCenter, 15);
        scenarioDesc.color = new Color(0.74f, 0.75f, 0.78f);
        Place(scenarioDesc.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(-380f, 160f), new Vector2(380f, 202f));
    }

    private void RefreshScenarioUi()
    {
        int current = InnScenarioTable.ToValue(CurrentScenario());
        for (int i = 0; i < scenarioButtons.Length; i++)
        {
            if (scenarioButtons[i] == null)
            {
                continue;
            }

            bool selected = i == current;
            scenarioButtons[i].GetComponent<Image>().color =
                selected ? SelectedButtonColor : NormalButtonColor;
            Text text = scenarioButtons[i].GetComponentInChildren<Text>(true);
            if (text != null)
            {
                text.color = selected ? SelectedTextColor : NormalTextColor;
            }
        }

        if (scenarioDesc != null)
        {
            InnScenarioInfo info = InnScenarioTable.At(current);
            scenarioDesc.text = $"{info.summary}　开局 {info.silver} 两、声誉 {info.reputation:0}";
        }
    }

    private static InnScenario CurrentScenario()
    {
        return InnScenarioTable.FromValue(PlayerPrefs.GetInt(InnScenarioTable.PrefsKey, 0));
    }

    private void SelectScenario(int index)
    {
        InnScenario scenario = InnScenarioTable.At(index).scenario;
        PlayerPrefs.SetInt(InnScenarioTable.PrefsKey, InnScenarioTable.ToValue(scenario));
        PlayerPrefs.Save();

        // 银两基准来自剧本，难度倍率在其上；钱包还没开工，直接重算
        if (PlayerWallet.Instance != null)
        {
            PlayerWallet.Instance.ApplyScenario(scenario);
        }

        RefreshScenarioUi();
        RefreshDifficultyUi();   // 难度描述里的「开局 N 两」也跟着剧本变
    }

    // ── 开档难度 ────────────────────────────────────────────

    private void BuildDifficultyUi()
    {
        if (difficultyBuilt)
        {
            return;
        }

        difficultyBuilt = true;

        Text label = CreateText(transform, "DifficultyLabel", "开档难度（开局后不可改）",
            TextAnchor.MiddleCenter, 17);
        label.color = new Color(0.82f, 0.76f, 0.62f);
        Place(label.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(-330f, 108f), new Vector2(330f, 150f));

        for (int i = 0; i < InnDifficultyTable.Count; i++)
        {
            int captured = i;
            InnDifficultyTier tier = InnDifficultyTable.At(i);
            Button btn = CreateButton(transform, "Difficulty" + tier.level, tier.name, NormalButtonColor);
            Place(btn.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(-330f + i * 220f, 20f), new Vector2(-120f + i * 220f, 96f));
            btn.onClick.AddListener(() => SelectDifficulty(captured));
            difficultyButtons[i] = btn;
        }

        difficultyDesc = CreateText(transform, "DifficultyDesc", string.Empty,
            TextAnchor.MiddleCenter, 15);
        difficultyDesc.color = new Color(0.74f, 0.75f, 0.78f);
        Place(difficultyDesc.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(-380f, -32f), new Vector2(380f, 12f));
    }

    private void RefreshDifficultyUi()
    {
        int current = InnDifficultyTable.ToValue(CurrentDifficulty());
        for (int i = 0; i < difficultyButtons.Length; i++)
        {
            if (difficultyButtons[i] == null)
            {
                continue;
            }

            bool selected = i == current;
            difficultyButtons[i].GetComponent<Image>().color =
                selected ? SelectedButtonColor : NormalButtonColor;
            Text text = difficultyButtons[i].GetComponentInChildren<Text>(true);
            if (text != null)
            {
                text.color = selected ? SelectedTextColor : NormalTextColor;
            }
        }

        if (difficultyDesc != null)
        {
            InnDifficultyTier tier = InnDifficultyTable.At(current);
            int baseSilver = PlayerWallet.Instance != null
                ? PlayerWallet.Instance.BaseInitialSilver
                : InnDifficultyTable.NormalStartingSilver;
            int silver = InnDifficultyTable.StartingSilver(baseSilver, tier);
            difficultyDesc.text = $"{tier.name}：{tier.summary}　开局 {silver} 两";
        }
    }

    private static InnDifficultyLevel CurrentDifficulty()
    {
        return InnDifficultyTable.FromValue(PlayerPrefs.GetInt(InnDifficultyTable.PrefsKey, 1));
    }

    private void SelectDifficulty(int index)
    {
        InnDifficultyLevel level = InnDifficultyTable.At(index).level;
        PlayerPrefs.SetInt(InnDifficultyTable.PrefsKey, InnDifficultyTable.ToValue(level));
        PlayerPrefs.Save();

        // 钱包还没开始营业，直接重算开局银两。HUD 若已订阅 OnSilverChanged 会同步刷新。
        if (PlayerWallet.Instance != null)
        {
            PlayerWallet.Instance.ApplyDifficulty(level);
        }

        RefreshDifficultyUi();
    }

    // ── 造控件（与代码搭面板同一套）────────────────────────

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

    private static Button CreateButton(Transform parent, string name, string label, Color color)
    {
        GameObject obj = new GameObject(name,
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        obj.layer = LayerMask.NameToLayer("UI");
        obj.transform.SetParent(parent, false);

        Image bg = obj.GetComponent<Image>();
        bg.color = color;
        Button btn = obj.GetComponent<Button>();
        btn.targetGraphic = bg;
        btn.transition = Selectable.Transition.None;

        Text text = CreateText(obj.transform, "Label", label, TextAnchor.MiddleCenter, 18);
        RectTransform rect = text.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return btn;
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
            return root;

        foreach (Transform child in root)
        {
            Transform found = FindRecursive(child, name);
            if (found != null)
                return found;
        }

        return null;
    }
}
