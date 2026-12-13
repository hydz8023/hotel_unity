using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 设置面板（v1.0 第 22 周）：音量 / 画质 / 键位三段。
/// 代码搭面板，不维护预制体（与账房、伙计、夜间等面板同一条生成器流程）。
/// 音量写 InnAudio，画质写 QualitySettings，键位写 InnSettings —— 本类只做展示与转发。
/// </summary>
public class SettingsPanel : UIPanelBase
{
    private static readonly Color PanelBg = new Color(0.10f, 0.11f, 0.14f, 0.97f);
    private static readonly Color ButtonBg = new Color(0.24f, 0.25f, 0.29f, 0.96f);
    private static readonly Color SelectedBg = new Color(0.42f, 0.34f, 0.18f, 0.98f);
    private static readonly Color RebindBg = new Color(0.36f, 0.24f, 0.24f, 0.98f);
    private static readonly Color TextColor = new Color(0.90f, 0.90f, 0.92f);
    private static readonly Color AccentColor = new Color(0.94f, 0.80f, 0.50f);

    private const int VolumeButtonCount = InnSettings.VolumeSteps + 1;

    private readonly Button[] bgmButtons = new Button[VolumeButtonCount];
    private readonly Button[] sfxButtons = new Button[VolumeButtonCount];
    private readonly Button[] qualityButtons = new Button[InnSettings.QualityCount];
    private readonly Button[] keyButtons = new Button[InnSettings.KeyActionCount];

    /// <summary>垂直同步（第 23 周）：默认开。关掉才测得出真实帧率上限。</summary>
    private Button vsyncButton;

    private InnKeyAction? pending;

    /// <summary>正在等玩家按新键时，其余快捷键必须让开。</summary>
    public bool IsRebinding => pending.HasValue;

    public override void OnShow(object param)
    {
        InnSettingsStore.EnsureLoaded();
        pending = null;
        BuildUi();
        RefreshUi();
    }

    public override void OnClose()
    {
        pending = null;
    }

    private void Update()
    {
        if (!pending.HasValue)
        {
            return;
        }

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            pending = null;
            RefreshUi();
            UIToast.Show("取消改键", 2f);
            return;
        }

        for (char c = 'A'; c <= 'Z'; c++)
        {
            if (!Input.GetKeyDown((KeyCode)c))
            {
                continue;
            }

            InnKeyAction action = pending.Value;
            pending = null;
            string key = c.ToString();
            if (InnSettings.TrySetKey(action, key, out string reason))
            {
                InnSettingsStore.SaveKeys();
                UIToast.Show($"{InnSettings.NameOf(action)} → {key}", 3f);
                InnAudio.Play(InnSfx.Click);
            }
            else
            {
                UIToast.ShowWarning($"改键失败：{reason}");
            }
            RefreshUi();
            return;
        }
    }

    // ── 交互 ─────────────────────────────────────────────

    private void OnVolume(bool bgm, int step)
    {
        InnAudio.SetVolumes(
            bgm ? InnSettings.VolumeAt(step) : InnAudio.BgmVolume,
            bgm ? InnAudio.SfxVolume : InnSettings.VolumeAt(step));
        InnAudio.Play(InnSfx.Click);
        RefreshUi();
    }

    private void OnQuality(int level)
    {
        InnSettingsStore.SetQuality(level);
        InnAudio.Play(InnSfx.Click);
        RefreshUi();
        UIToast.Show($"画质：{InnSettings.QualityAt(level).name}", 2f);
    }

    private void OnRebind(InnKeyAction action)
    {
        pending = action;
        RefreshUi();
        UIToast.Show($"为「{InnSettings.NameOf(action)}」按一个新字母键（Esc 取消）", 4f);
    }

    private void OnResetKeys()
    {
        InnSettingsStore.ResetKeys();
        pending = null;
        RefreshUi();
        UIToast.Show("快捷键已恢复默认", 2f);
    }

    /// <summary>关 vsync 只为测真实帧率：桌面端关着跑会白白空烧显卡，所以默认开。</summary>
    private void OnToggleVSync()
    {
        InnSettingsStore.SetVSync(!InnSettingsStore.VSyncEnabled);
        InnAudio.Play(InnSfx.Click);
        RefreshUi();
        UIToast.Show(InnSettingsStore.VSyncEnabled
            ? "垂直同步：开（锁刷新率，省电）"
            : "垂直同步：关（测帧率用，上限 120）", 3f);
    }

    // ── 刷新 ─────────────────────────────────────────────

    private void RefreshUi()
    {
        int bgmStep = InnSettings.VolumeStep(InnAudio.BgmVolume);
        int sfxStep = InnSettings.VolumeStep(InnAudio.SfxVolume);
        for (int i = 0; i < VolumeButtonCount; i++)
        {
            SetSelected(bgmButtons[i], i == bgmStep);
            SetSelected(sfxButtons[i], i == sfxStep);
        }

        int quality = InnSettingsStore.CurrentQuality;
        for (int i = 0; i < qualityButtons.Length; i++)
        {
            SetSelected(qualityButtons[i], i == quality);
        }

        for (int i = 0; i < keyButtons.Length; i++)
        {
            InnKeyAction action = (InnKeyAction)i;
            bool waiting = pending.HasValue && pending.Value == action;
            SetSelected(keyButtons[i], waiting);
            SetLabel(keyButtons[i], waiting ? "按键…" : InnSettings.GetKey(action));
        }

        SetLabel(vsyncButton, InnSettingsStore.VSyncEnabled ? "垂直同步：开" : "垂直同步：关");
    }

    private static void SetSelected(Button button, bool selected)
    {
        if (button == null)
        {
            return;
        }

        Image image = button.GetComponent<Image>();
        if (image != null)
        {
            image.color = selected ? SelectedBg : ButtonBg;
        }
    }

    private static void SetLabel(Button button, string text)
    {
        Text label = button != null ? button.GetComponentInChildren<Text>(true) : null;
        if (label != null)
        {
            label.text = text;
        }
    }

    // ── 搭控件 ───────────────────────────────────────────

    private void BuildUi()
    {
        if (keyButtons[0] != null)
        {
            return;   // 面板缓存复用，只搭一次
        }

        Image bg = gameObject.GetComponent<Image>();
        if (bg == null)
        {
            bg = gameObject.AddComponent<Image>();
        }
        bg.color = PanelBg;
        bg.raycastTarget = true;
        RectTransform root = GetComponent<RectTransform>();
        root.anchorMin = new Vector2(0.5f, 0.5f);
        root.anchorMax = new Vector2(0.5f, 0.5f);
        root.sizeDelta = new Vector2(1020f, 1010f);
        root.anchoredPosition = Vector2.zero;

        CreateText(transform, "Title", "客栈设置", 430f, 30, AccentColor, 26);

        // 标题行右侧的空位放垂直同步：画质那一行已经被三档按钮和长标签占满，
        // 塞进去会压到「画质（即时生效…）」这行说明文字
        vsyncButton = CreateButton(transform, "VSync", "垂直同步：开", 360f, 430f, 210f, 44f);
        vsyncButton.onClick.AddListener(OnToggleVSync);

        CreateText(transform, "BgmLabel", "背景乐音量（M 键仍可一键静音）", 300f, 30, TextColor, 17);
        for (int i = 0; i < VolumeButtonCount; i++)
        {
            int captured = i;
            bgmButtons[i] = CreateButton(transform, "Bgm" + i,
                (i * 25).ToString() + "%", -270f + i * 135f, 240f, 120f, 48f);
            bgmButtons[i].onClick.AddListener(() => OnVolume(true, captured));
        }

        CreateText(transform, "SfxLabel", "音效音量（银两 / 脚步 / 吃饭 / 按钮）", 170f, 30, TextColor, 17);
        for (int i = 0; i < VolumeButtonCount; i++)
        {
            int captured = i;
            sfxButtons[i] = CreateButton(transform, "Sfx" + i,
                (i * 25).ToString() + "%", -270f + i * 135f, 110f, 120f, 48f);
            sfxButtons[i].onClick.AddListener(() => OnVolume(false, captured));
        }

        CreateText(transform, "QualityLabel", "画质（即时生效，不影响经营数值）", 30f, 30, TextColor, 17);
        for (int i = 0; i < qualityButtons.Length; i++)
        {
            int captured = i;
            qualityButtons[i] = CreateButton(transform, "Quality" + i,
                InnSettings.QualityAt(i).name, -270f + captured * 150f, 0f, 130f, 48f);
            qualityButtons[i].onClick.AddListener(() => OnQuality(captured));
        }

        CreateText(transform, "KeysLabel", "快捷键（点按钮后按新字母键；WASD / 相机 / 玩法键保留）",
            -80f, 30, TextColor, 17);
        Button reset = CreateButton(transform, "ResetKeys", "恢复默认", 390f, -80f, 130f, 44f);
        reset.onClick.AddListener(OnResetKeys);

        for (int i = 0; i < keyButtons.Length; i++)
        {
            InnKeyAction action = (InnKeyAction)i;
            float y = -130f - i * 46f;
            CreateText(transform, "KeyLabel" + i, InnSettings.NameOf(action), y + 22f, 40f,
                TextColor, 16, TextAnchor.MiddleLeft, 280f, -300f);
            keyButtons[i] = CreateButton(transform, "Key" + i, InnSettings.GetKey(action),
                y + 22f, 90f, 120f, 40f);
            InnKeyAction captured = action;
            keyButtons[i].onClick.AddListener(() => OnRebind(captured));
        }

        CreateText(transform, "Hint", "设置跨局保留；改键冲突会被拒绝，不会顶掉已有功能。Esc 关闭本面板。",
            -500f, 30, AccentColor, 15);
    }

    private static Text CreateText(Transform parent, string name, string content, float y,
        float height, Color color, int size, TextAnchor anchor = TextAnchor.MiddleCenter,
        float width = 900f, float x = 0f)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        obj.layer = LayerMask.NameToLayer("UI");
        obj.transform.SetParent(parent, false);

        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(x, y);

        Text text = obj.GetComponent<Text>();
        text.font = UIFontFallback.Resolve();
        if (text.font == null)
        {
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        text.fontSize = size;
        text.alignment = anchor;
        text.color = color;
        text.text = content;
        text.raycastTarget = false;
        return text;
    }

    private static Button CreateButton(Transform parent, string name, string label,
        float y, float x, float width, float height)
    {
        GameObject obj = new GameObject(name,
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        obj.layer = LayerMask.NameToLayer("UI");
        obj.transform.SetParent(parent, false);

        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(x, y);

        Image bg = obj.GetComponent<Image>();
        bg.color = ButtonBg;
        Button button = obj.GetComponent<Button>();
        button.targetGraphic = bg;
        // 与商店/账房同一处坑：ColorTint 会把选中态的颜色刷回白色
        button.transition = Selectable.Transition.None;

        Text text = CreateText(obj.transform, "Label", label, 0f, height, TextColor, 16);
        RectTransform textRect = text.rectTransform;
        textRect.sizeDelta = Vector2.zero;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.anchoredPosition = Vector2.zero;
        return button;
    }
}
