using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD 面板 —— 银两、满意度、当前客人需求与耐心、客栈尺寸与扩建入口、事件提示。
/// 生成器模式：字段绑定位于 HUDPanelBase，此处仅承载业务逻辑。
/// 常规数据来自 InnDirector.GetHudState()（限频拉取）；无 InnDirector 时回退到参数刷新。
/// 外部提示走 UIToast（优先于导演提示）；扩建只调 InnExpansion，不直接改网格。
/// </summary>
public class HUDPanel : HUDPanelBase
{
    private const float PollInterval = 0.05f;

    /// <summary>外部（UIToast）提示的默认配色与警告配色。</summary>
    private static readonly Color ToastNormalColor = new Color(0.85f, 0.9f, 1f);
    private static readonly Color ToastWarnColor = new Color(1f, 0.62f, 0.45f);

    private Text dayText;
    private Text guestText;
    private Text toastText;
    private Text gridText;
    private Text expandLabel;
    private InnBusinessBar businessBar;
    private RectTransform patienceFill;
    private Image patienceFillImage;
    private float patienceBarWidth = 440f;
    private float nextPollTime;

    private string externalToast;
    private float externalToastUntil;
    private bool externalToastWarning;
    private bool subscribedToast;
    private string directorToast;

    // 每 0.05s 轮询一次的显示缓存：内容没变就不重建字符串、不重赋 .text。
    private int shownSilver = int.MinValue;
    private int shownSatisfaction = int.MinValue;
    private int shownDay = int.MinValue;
    private int shownDayPhase = -1;
    private bool guestLineValid;
    private bool guestLineHasGuest;
    private string guestLineName;
    private string guestLineNeed;
    private int guestLinePatience = int.MinValue;
    private bool gridLineValid;
    private long gridLineKey;

    private void Awake()
    {
        // Prefab 模式下自动从子对象查找绑定
        if (silverText == null)
            silverText = FindRecursive(transform, "SilverText")?.GetComponent<Text>();
        if (satisfactionText == null)
            satisfactionText = FindRecursive(transform, "SatisfactionText")?.GetComponent<Text>();
        if (saveButton == null)
            saveButton = FindRecursive(transform, "SaveButton")?.GetComponent<Button>();
        if (loadButton == null)
            loadButton = FindRecursive(transform, "LoadButton")?.GetComponent<Button>();
        if (expandButton == null)
            expandButton = FindRecursive(transform, "ExpandButton")?.GetComponent<Button>();
        if (buildButton == null)
            buildButton = FindRecursive(transform, "btn_build")?.GetComponent<Button>();

        dayText = FindRecursive(transform, "DayText")?.GetComponent<Text>();
        guestText = FindRecursive(transform, "GuestText")?.GetComponent<Text>();
        toastText = FindRecursive(transform, "ToastText")?.GetComponent<Text>();
        gridText = FindRecursive(transform, "GridText")?.GetComponent<Text>();
        if (expandButton != null)
            expandLabel = expandButton.GetComponentInChildren<Text>();

        Transform fill = FindRecursive(transform, "PatienceFill");
        if (fill != null)
        {
            patienceFill = fill as RectTransform;
            patienceFillImage = fill.GetComponent<Image>();
            RectTransform bar = fill.parent as RectTransform;
            if (patienceFill != null && bar != null)
            {
                patienceBarWidth = patienceFill.sizeDelta.x > 0f ? patienceFill.sizeDelta.x : bar.rect.width;
            }
        }

        if (saveButton != null)
            saveButton.onClick.AddListener(OnSaveClicked);
        if (loadButton != null)
            loadButton.onClick.AddListener(OnLoadClicked);
        if (expandButton != null)
            expandButton.onClick.AddListener(OnExpandClicked);
        if (buildButton != null)
            buildButton.onClick.AddListener(OnBuildClicked);

        // 区域页签 / 经营条挂在 HUD 层（全屏 RectTransform）而不是 HUD 面板卡片里：
        // 卡片只是左上角 480×240 的小矩形（银两/日阶段/客人/按钮已摆满），挂进卡片必与卡片内容重叠，
        // 确认蒙层也铺不满全屏。面板被实例化到 HUDLayer 下，取父节点即可；无父节点时退回自身。
        Transform hudLayer = transform.parent != null ? transform.parent : transform;

        // 区域页签（大堂 / 二楼 / 后院）：HUD 预制体里没有，代码挂在顶部居中；没有分区管理器就跳过
        InnZoneManager zoneManager = InnZoneManager.Instance != null
            ? InnZoneManager.Instance
            : FindObjectOfType<InnZoneManager>();
        if (zoneManager != null)
            InnZoneTabBar.Attach(hudLayer, zoneManager);

        // Phase 3：右下角经营条（准备行 + 开门营业/打烊大按钮 + 打烊确认弹窗），同样代码搭、后挂保证盖在上面
        businessBar = InnBusinessBar.Attach(hudLayer);
    }

    private void OnEnable()
    {
        // 先减后加，避免面板反复显示时重复挂载
        UIToast.Requested -= OnToastRequested;
        UIToast.Requested += OnToastRequested;
        subscribedToast = true;
    }

    private void OnDisable()
    {
        if (subscribedToast)
        {
            UIToast.Requested -= OnToastRequested;
            subscribedToast = false;
        }
    }

    public override void OnShow(object param)
    {
        OnRefresh(param);
    }

    public override void OnClose()
    {
        UnsubscribeWallet();
    }

    public override void OnRefresh(object param)
    {
        SubscribeWallet();

        if (param is InnHudState state)
        {
            Apply(state);
            return;
        }

        // 兼容旧调用：ShowPanel<HUDPanel>(silver, satisfaction)
        if (param is object[] args && args.Length > 0)
        {
            if (silverText != null)
            {
                int silver = Arg<int>(args, 0);
                shownSilver = silver;
                silverText.text = $"银两：{silver}";
            }

            if (args.Length > 1 && satisfactionText != null)
            {
                // 这里保留 F1 格式；置无效让下一次 Apply 用 F0 重写一次，避免沿用旧缓存跳过刷新
                shownSatisfaction = int.MinValue;
                satisfactionText.text = $"满意度：{Arg<float>(args, 1):F1}";
            }

            return;
        }

        RefreshSilver();
    }

    private void Update()
    {
        if (Time.time >= nextPollTime)
        {
            nextPollTime = Time.time + PollInterval;
            RefreshGridText();

            InnDirector director = InnDirector.Instance;
            if (director != null)
            {
                Apply(director.GetHudState());
            }
        }

        // 外部提示可能在没有 InnDirector 时也要能淡出
        UpdateToastVisual();
    }

    /// <summary>把当日状态铺到各文本/进度条上（每 0.05s 一次，内容没变就不重建字符串）。</summary>
    private void Apply(InnHudState state)
    {
        if (silverText != null && state.silver != shownSilver)
        {
            shownSilver = state.silver;
            silverText.text = $"银两：{state.silver}";
        }

        int satisfactionShown = (int)System.Math.Round(state.satisfaction, System.MidpointRounding.AwayFromZero);
        if (satisfactionText != null && satisfactionShown != shownSatisfaction)
        {
            shownSatisfaction = satisfactionShown;
            satisfactionText.text = $"满意度：{satisfactionShown}";
        }

        if (dayText != null && (state.day != shownDay || state.phase != shownDayPhase))
        {
            shownDay = state.day;
            shownDayPhase = state.phase;
            string phaseLabel = string.IsNullOrEmpty(state.phaseLabel) ? string.Empty : $" · {state.phaseLabel}";
            dayText.text = $"第 {state.day} 日{phaseLabel}";
        }

        if (guestText != null)
        {
            int patienceShown = Mathf.CeilToInt(state.patienceSeconds);
            bool sameGuestLine = guestLineValid
                && guestLineHasGuest == state.hasGuest
                && guestLinePatience == patienceShown
                && ReferenceEquals(guestLineName, state.guestName)
                && ReferenceEquals(guestLineNeed, state.guestNeed);
            if (!sameGuestLine)
            {
                guestLineValid = true;
                guestLineHasGuest = state.hasGuest;
                guestLinePatience = patienceShown;
                guestLineName = state.guestName;
                guestLineNeed = state.guestNeed;
                guestText.text = state.hasGuest
                    ? $"{state.guestName}｜{state.guestNeed}｜耐心 {patienceShown}s"
                    : state.guestNeed;
            }

            guestText.color = state.hasGuest
                ? new Color(1f, 0.93f, 0.75f)
                : new Color(0.72f, 0.76f, 0.8f);
        }

        if (patienceFill != null)
        {
            float ratio = Mathf.Clamp01(state.patience01);
            patienceFill.sizeDelta = new Vector2(patienceBarWidth * ratio, patienceFill.sizeDelta.y);
        }

        if (patienceFillImage != null)
        {
            patienceFillImage.color = Color.Lerp(
                new Color(0.85f, 0.3f, 0.25f),
                new Color(0.35f, 0.8f, 0.4f),
                Mathf.Clamp01(state.patience01));
        }

        if (toastText != null)
        {
            // 只记录导演的提示，实际显示交给 UpdateToastVisual（外部提示优先）
            directorToast = state.toast;
        }

        if (businessBar != null)
        {
            businessBar.Apply(state);
        }
    }

    /// <summary>网格尺寸与扩建按钮可用性（每 0.05s 一次，不依赖 InnDirector；输入没变就整块跳过）。</summary>
    private void RefreshGridText()
    {
        InnExpansion expansion = InnExpansion.Instance;
        if (expansion == null)
        {
            gridLineValid = false;
            if (gridText != null)
            {
                gridText.text = string.Empty;
            }

            if (expandButton != null)
            {
                expandButton.interactable = false;
            }

            if (expandLabel != null)
            {
                expandLabel.text = "扩建";
            }

            return;
        }

        InnDirector director = InnDirector.Instance;
        long key = GridTextKey(expansion, director);
        if (gridLineValid && gridLineKey == key)
        {
            return;
        }

        gridLineValid = true;
        gridLineKey = key;

        Vector2Int size = expansion.CurrentSize;
        InnZoneId zone = InnExpansion.CurrentZone;
        string zoneName = InnZones.Label(zone);
        if (gridText != null)
        {
            // 第 13 周：等级放到最前面。玩家点「扩建」前应该先知道自己是几级店
            // Phase 6：扩建按区算 —— 尺寸跟当前区走，带上区名才知道扩的是哪一块地
            string rank = director != null ? InnRank.Label(director.RankLevel) + "｜" : string.Empty;
            string sizeText = expansion.IsMaxed
                ? $"{rank}{zoneName} {size.x}×{size.y}｜该区已满"
                : $"{rank}{zoneName} {size.x}×{size.y}";
            gridText.text = sizeText + StatSuffix();
        }

        if (expandButton != null)
        {
            expandButton.interactable = expansion.CanExpand;
        }

        if (expandLabel != null)
        {
            expandLabel.text = expansion.IsMaxed ? $"{zoneName}已满" : $"扩建{zoneName} {expansion.NextCost} 两";
        }
    }

    /// <summary>
    /// 网格行文案的输入签名：全是不分配的整数/布尔，和 RefreshGridText 拼出的文案一一对应。
    /// 漏一个输入就会让那一项在 HUD 上卡住不刷新，加显示项时记得同步加进来。
    /// </summary>
    private static long GridTextKey(InnExpansion expansion, InnDirector director)
    {
        Vector2Int size = expansion.CurrentSize;
        long key = (int)InnExpansion.CurrentZone;
        key = key * 53 + size.x;
        key = key * 53 + size.y;
        key = key * 53 + (expansion.IsMaxed ? 1 : 0);
        key = key * 53 + (expansion.CanExpand ? 1 : 0);
        key = key * 53 + expansion.NextCost;

        key = key * 53 + (director != null ? 1 : 0);
        if (director != null)
        {
            key = key * 53 + director.RankLevel;
            key = key * 53 + director.BedsUsed;
            key = key * 53 + director.BedsTotal;
            key = key * 53 + director.TaggedRooms;
            key = key * 53 + director.ReputationRounded;
            key = key * 53 + director.LoanPrincipal;
            key = key * 53 + (director.CookOnDuty ? 1 : 0);
            key = key * 53 + director.Kitchen.PendingCount;
            key = key * 53 + (director.OutOfStockToday > 0 ? 1 : 0);
        }

        key = key * 53 + (InnSteward.HasSteward ? 1 : 0);
        key = key * 53 + InnWaiter.StatusKey;
        return key;
    }

    /// <summary>
    /// 「｜客房 2/5（挂 1）｜声誉 56」：接客上限摆出来，玩家才知道房间满了该买床（或扩地放床）；
    /// 挂牌数摆出来，玩家才知道标签房有没有真的挂上；声誉摆出来，才有"为什么今天又少来一位客人"的解释。
    /// </summary>
    private static string StatSuffix()
    {
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return string.Empty;
        }

        string steward = InnSteward.HasSteward ? "｜掌柜 在" : string.Empty;
        // 有欠款才显示（不欠钱时不占地方）：欠款是每天要付利息的，HUD 里必须看得见
        string debt = director.LoanPrincipal > 0 ? $"｜欠 {director.LoanPrincipal}" : string.Empty;
        return $"｜客房 {director.BedsUsed}/{director.BedsTotal}（挂 {director.TaggedRooms}）" +
               $"｜声誉 {director.ReputationRounded}" +
               $"｜小二 {InnWaiter.StatusText}" +
               steward +
               debt +
               KitchenSuffix(director);
    }

    /// <summary>
    /// 「｜厨 2单」/「｜厨 未雇」/「｜缺料!」。
    /// 库存和菜单放不进这一行（会溢出），所以 HUD 只报两个玩家必须立刻知道的状态：
    /// 厨房有没有积压、今天有没有客人因为缺料没吃上饭。
    /// </summary>
    private static string KitchenSuffix(InnDirector director)
    {
        string cook = director.CookOnDuty ? $"｜厨 {director.Kitchen.PendingCount}单" : "｜厨 未雇";
        return director.OutOfStockToday > 0 ? cook + "｜缺料!" : cook;
    }

    /// <summary>外部提示（UIToast）优先于导演提示，互不覆盖。</summary>
    private void UpdateToastVisual()
    {
        if (toastText == null)
        {
            return;
        }

        bool hasExternal = Time.time < externalToastUntil && !string.IsNullOrEmpty(externalToast);
        string shown = hasExternal ? externalToast : directorToast;

        if (!string.IsNullOrEmpty(shown))
        {
            if (toastText.text != shown)
            {
                toastText.text = shown;
            }

            Color baseColor = hasExternal && externalToastWarning ? ToastWarnColor : ToastNormalColor;
            toastText.color = new Color(baseColor.r, baseColor.g, baseColor.b, 1f);
            return;
        }

        Color color = toastText.color;
        color.a = Mathf.MoveTowards(color.a, 0f, Time.deltaTime * 4f);
        toastText.color = color;
    }

    private void OnToastRequested(string message, float seconds, bool isWarning)
    {
        externalToast = message;
        externalToastUntil = Time.time + seconds;
        externalToastWarning = isWarning;
        UpdateToastVisual();
    }

    /// <summary>订阅钱包变化；先减后加，避免面板反复显示时重复挂载。</summary>
    private void SubscribeWallet()
    {
        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet == null)
        {
            return;
        }

        wallet.OnSilverChanged -= RefreshSilver;
        wallet.OnSilverChanged += RefreshSilver;
    }

    private void UnsubscribeWallet()
    {
        PlayerWallet wallet = PlayerWallet.Instance;
        if (wallet != null)
        {
            wallet.OnSilverChanged -= RefreshSilver;
        }
    }

    private void RefreshSilver(int value = -1)
    {
        if (silverText == null)
        {
            return;
        }

        int shown = value >= 0
            ? value
            : (PlayerWallet.Instance != null ? PlayerWallet.Instance.Silver : 0);
        shownSilver = shown;
        silverText.text = $"银两：{shown}";
    }

    private void OnSaveClicked()
    {
        UIManager manager = UIManager.Instance;
        if (manager == null || manager.furniturePlacer == null)
        {
            Debug.LogWarning("无法保存布局：UIManager 未配置 furniturePlacer 引用。");
            return;
        }

        manager.furniturePlacer.SaveAllFurniture();
    }

    private void OnLoadClicked()
    {
        UIManager manager = UIManager.Instance;
        if (manager == null || manager.furniturePlacer == null || manager.furnitureDatabase == null)
        {
            Debug.LogWarning("无法读取布局：UIManager 未配置 furniturePlacer/furnitureDatabase 引用。");
            UIToast.ShowWarning("读档失败：缺少布局依赖");
            return;
        }

        // 没有存档就别动眼前布置：读档会先清空已放置家具，这里不拦会把开局家具一起抹掉
        if (!LayoutSaver.HasSaveFile("inn_01"))
        {
            UIToast.ShowWarning("还没有存档，摆好家具后先点保存");
            return;
        }

        manager.furniturePlacer.LoadAllFurniture(manager.furnitureDatabase);
        UIToast.Show("已读取上次布局");
    }

    /// <summary>打开建造面板（类型 → 具体建筑 → 场景放置）。面板是暂停类 Popup，关闭后自动恢复摆放输入。</summary>
    private void OnBuildClicked()
    {
        UIManager.ShowPanel<BuildPanel>();
    }

    private void OnExpandClicked()
    {
        InnExpansion expansion = InnExpansion.Instance;
        if (expansion == null)
        {
            UIToast.ShowWarning("未找到扩建系统（场景缺少 InnExpansion）");
            return;
        }

        if (expansion.TryExpand(out string message))
        {
            UIToast.Show(message, 3.5f);
        }
        else
        {
            UIToast.ShowWarning(message);
        }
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
