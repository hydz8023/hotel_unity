using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 商店面板：按分类页签列出家具商品，点击购买后进入放置预览。
/// 依赖 PlayerWallet 校验余额、PlacementPreview 在落位成功后扣款。
/// </summary>
public class ShopPanel : ShopPanelBase
{
    [Header("数据（可留空，运行时回退查找）")]
    [SerializeField] private FurnitureDatabase database;
    [SerializeField] private PlacementPreview placementPreview;

    /// <summary>页签高度。Viewport 顶部按这个值收进来，列表不会钻到页签底下。</summary>
    private const float TabsHeight = 48f;

    private PlayerWallet wallet;
    private readonly List<GameObject> itemInstances = new List<GameObject>();
    private readonly List<Button> tabButtons = new List<Button>();
    private readonly List<Text> tabTexts = new List<Text>();

    private RectTransform tabsRow;
    private int activeTab;
    private bool viewportShrunk;

    private static readonly Color TabActiveColor = new Color(0.62f, 0.47f, 0.20f, 1f);
    private static readonly Color TabIdleColor = new Color(0.22f, 0.22f, 0.26f, 1f);
    /// <summary>未解锁的行：比正常行暗一档，配合右侧的「需 N 级」才不会被当成可买。</summary>
    private static readonly Color LockedRowColor = new Color(0.15f, 0.15f, 0.17f, 1f);

    private void Awake()
    {
        BindCloseButton();
    }

    public override void OnShow(object param)
    {
        BindCloseButton();
        ResolveDependencies();
        EnsureTabs();
        RefreshWalletDisplay();
        RebuildItems();
    }

    public override void OnRefresh(object param)
    {
        ResolveDependencies();
        EnsureTabs();
        RefreshWalletDisplay();
        RebuildItems();
    }

    public override void OnClose()
    {
        UnbindCloseButton();
        ClearItems();
    }

    private void BindCloseButton()
    {
        if (closeButton == null)
        {
            return;
        }

        // 幂等：Awake 与 OnShow 都会调，直接 Add 会挂两个监听
        closeButton.onClick.RemoveAllListeners();
        closeButton.onClick.AddListener(OnCloseClicked);
    }

    private void UnbindCloseButton()
    {
        if (closeButton != null)
        {
            closeButton.onClick.RemoveAllListeners();
        }
    }

    private void ResolveDependencies()
    {
        if (wallet == null)
            wallet = PlayerWallet.Instance != null ? PlayerWallet.Instance : FindObjectOfType<PlayerWallet>();

        if (placementPreview == null)
            placementPreview = FindObjectOfType<PlacementPreview>();

        if (database == null && UIManager.Instance != null)
            database = UIManager.Instance.furnitureDatabase;
    }

    private void RefreshWalletDisplay()
    {
        if (moneyText == null)
        {
            return;
        }

        // 等级也挂在这一行：玩家看到「需 3 级客栈」时，能立刻知道自己现在几级
        InnDirector director = InnDirector.Instance;
        string rank = director != null ? $"｜{InnRank.Label(director.RankLevel)}" : string.Empty;
        moneyText.text = $"银两：{(wallet != null ? wallet.Silver : 0)}{rank}";
    }

    /// <summary>当前等级。取不到导演时按 1 级（等于「什么都买得到」的旧行为会误导玩家，这里选严格）。</summary>
    private static int CurrentRank()
    {
        InnDirector director = InnDirector.Instance;
        return director != null ? director.RankLevel : InnRank.MinLevel;
    }

    /// <summary>当前正在看的区域（Phase 2：商店只列能摆在本区的家具；没有分区管理器时按大堂）。</summary>
    private static int CurrentZoneIndex()
    {
        InnZoneManager zones = InnZoneManager.Instance;
        return zones != null ? (int)zones.CurrentZoneId : (int)InnZoneId.Hall;
    }

    private RectTransform ResolveContent()
    {
        if (viewScrollRect != null && viewScrollRect.content != null)
            return viewScrollRect.content;

        return (RectTransform)transform;
    }

    // ── 分类页签 ────────────────────────────────────────

    /// <summary>
    /// 在 ScrollRect 顶部搭一行分类页签，并把 Viewport 的顶边收进来。
    /// 页签**不能**放进 Content：那是滚动区，往下翻两行页签就跟着滚走了，
    /// 玩家再想换分类只能先滚回顶部。
    /// </summary>
    private void EnsureTabs()
    {
        Transform parent = viewScrollRect != null ? viewScrollRect.transform : transform;

        if (tabsRow == null)
        {
            GameObject row = new GameObject("tabs",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(HorizontalLayoutGroup));
            row.layer = LayerMask.NameToLayer("UI");
            row.transform.SetParent(parent, false);

            tabsRow = row.GetComponent<RectTransform>();
            tabsRow.anchorMin = new Vector2(0f, 1f);
            tabsRow.anchorMax = new Vector2(1f, 1f);
            tabsRow.pivot = new Vector2(0.5f, 1f);
            tabsRow.sizeDelta = new Vector2(0f, TabsHeight);
            tabsRow.anchoredPosition = Vector2.zero;

            HorizontalLayoutGroup layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 6f;
            layout.padding = new RectOffset(2, 2, 4, 4);
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
        }

        // Viewport 只在第一次收：重复设置会让顶边一直往上缩
        if (!viewportShrunk && viewScrollRect != null && viewScrollRect.viewport != null)
        {
            RectTransform viewport = viewScrollRect.viewport;
            viewport.offsetMax = new Vector2(viewport.offsetMax.x, -TabsHeight - 4f);
            viewportShrunk = true;
        }

        if (tabButtons.Count == InnFurnitureInfo.ShopTabs.Length)
        {
            RefreshTabVisuals();
            return;
        }

        tabButtons.Clear();
        tabTexts.Clear();

        for (int i = 0; i < InnFurnitureInfo.ShopTabs.Length; i++)
        {
            int index = i;
            ShopCategoryTab tab = InnFurnitureInfo.ShopTabs[i];

            GameObject buttonObj = new GameObject("tab_" + tab.label,
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            buttonObj.layer = LayerMask.NameToLayer("UI");
            buttonObj.transform.SetParent(tabsRow, false);

            Image bg = buttonObj.GetComponent<Image>();
            bg.color = TabIdleColor;

            Button button = buttonObj.GetComponent<Button>();
            button.targetGraphic = bg;
            button.onClick.AddListener(() => OnTabClicked(index));

            Text label = CreateText(buttonObj.transform, "Label", tab.label, TextAnchor.MiddleCenter, 18);
            RectTransform labelRect = label.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;

            tabButtons.Add(button);
            tabTexts.Add(label);
        }

        RefreshTabVisuals();
    }

    private void RefreshTabVisuals()
    {
        for (int i = 0; i < tabButtons.Count; i++)
        {
            Image bg = tabButtons[i].targetGraphic as Image;
            if (bg != null)
            {
                bg.color = i == activeTab ? TabActiveColor : TabIdleColor;
            }

            if (i < tabTexts.Count && tabTexts[i] != null)
            {
                tabTexts[i].color = i == activeTab ? Color.white : new Color(0.78f, 0.78f, 0.78f);
            }
        }
    }

    private void OnTabClicked(int index)
    {
        if (index == activeTab)
        {
            return;
        }

        activeTab = index;
        RefreshTabVisuals();
        RebuildItems();

        // 换页签后列表要回到顶部，否则会停在上一页滚到的位置，看着像"空了"
        if (viewScrollRect != null)
        {
            viewScrollRect.verticalNormalizedPosition = 1f;
        }
    }

    // ── 商品列表 ────────────────────────────────────────

    private void RebuildItems()
    {
        ClearItems();

        if (database == null)
        {
            SetMessage("未配置家具数据库");
            return;
        }

        if (database.allFurniture == null || database.allFurniture.Count == 0)
        {
            SetMessage("暂无家具商品");
            return;
        }

        ShopCategoryTab tab = activeTab >= 0 && activeTab < InnFurnitureInfo.ShopTabs.Length
            ? InnFurnitureInfo.ShopTabs[activeTab]
            : InnFurnitureInfo.ShopTabs[0];

        int zone = CurrentZoneIndex();
        int shown = 0;
        int hiddenByZone = 0;
        for (int i = 0; i < database.allFurniture.Count; i++)
        {
            FurnitureData furniture = database.allFurniture[i];
            if (furniture == null || !tab.Contains(furniture.category))
            {
                continue;
            }

            // Phase 2：按当前分区过滤（床/屏风只在二楼，灶台/橱柜只在后院，桌椅/柜台只在大堂）
            if (!InnBuildRules.AllowedInZone(furniture, zone))
            {
                hiddenByZone++;
                continue;
            }

            CreateItem(furniture);
            shown++;
        }

        if (shown == 0)
        {
            SetMessage("本页暂无家具");
        }
        else
        {
            string hint = InnBuildRules.ZoneFilterHint(zone, hiddenByZone);
            SetMessage(string.IsNullOrEmpty(hint) ? null : hint);
        }
    }

    private void CreateItem(FurnitureData furniture)
    {
        RectTransform content = ResolveContent();

        GameObject item = new GameObject("Item_" + furniture.furnitureId,
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        item.layer = LayerMask.NameToLayer("UI");
        item.transform.SetParent(content, false);

        RectTransform rect = item.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.sizeDelta = new Vector2(0f, 80f);

        Image bg = item.GetComponent<Image>();
        bool locked = furniture.requiredRank > CurrentRank();
        bg.color = locked ? LockedRowColor : new Color(0.22f, 0.22f, 0.26f, 1f);

        Button button = item.GetComponent<Button>();
        button.targetGraphic = bg;
        // 关掉颜色过渡：Button 的 ColorTint 会接管 targetGraphic 的颜色，
        // 把「未解锁」的暗色刷回白色，玩家就分不出哪几行买不了。
        button.transition = Selectable.Transition.None;
        FurnitureData captured = furniture;
        button.onClick.AddListener(() => OnBuyClicked(captured));

        // 图标（无图标则跳过）
        if (furniture.icon != null)
        {
            GameObject iconObj = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            iconObj.layer = LayerMask.NameToLayer("UI");
            iconObj.transform.SetParent(item.transform, false);

            RectTransform iconRect = iconObj.GetComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0f, 0.5f);
            iconRect.anchorMax = new Vector2(0f, 0.5f);
            iconRect.pivot = new Vector2(0f, 0.5f);
            iconRect.anchoredPosition = new Vector2(16f, 0f);
            iconRect.sizeDelta = new Vector2(56f, 56f);

            Image iconImage = iconObj.GetComponent<Image>();
            iconImage.sprite = furniture.icon;
            iconImage.raycastTarget = false;
        }

        // 第一行：名字 + 分类
        Text nameText = CreateText(item.transform, "Name",
            $"{furniture.furnitureName}　<size=15><color=#9A9A9A>{InnFurnitureInfo.CategoryName(furniture.category)}</color></size>",
            TextAnchor.LowerLeft, 21);
        nameText.supportRichText = true;
        RectTransform nameRect = nameText.GetComponent<RectTransform>();
        nameRect.anchorMin = new Vector2(0f, 0.5f);
        nameRect.anchorMax = new Vector2(0.62f, 1f);
        nameRect.offsetMin = new Vector2(88f, -2f);
        nameRect.offsetMax = new Vector2(0f, -6f);

        // 第二行：这件家具到底干什么用的（数值优先）；未解锁时改成「怎么解锁」
        Text functionText = CreateText(item.transform, "Function",
            locked ? InnFurnitureInfo.LockText(furniture) : InnFurnitureInfo.FunctionText(furniture), TextAnchor.UpperLeft, 15);
        functionText.color = locked ? new Color(0.78f, 0.6f, 0.42f) : new Color(0.72f, 0.78f, 0.72f);
        functionText.supportRichText = true;
        RectTransform functionRect = functionText.GetComponent<RectTransform>();
        functionRect.anchorMin = new Vector2(0f, 0f);
        functionRect.anchorMax = new Vector2(0.62f, 0.5f);
        functionRect.offsetMin = new Vector2(88f, 6f);
        functionRect.offsetMax = new Vector2(0f, 2f);

        // 价格
        Text priceText = CreateText(item.transform, "Price",
            locked ? $"需 {furniture.requiredRank} 级" : $"{furniture.price} 两", TextAnchor.MiddleRight, 21);
        priceText.color = locked ? new Color(0.86f, 0.66f, 0.46f) : Color.white;
        RectTransform priceRect = priceText.GetComponent<RectTransform>();
        priceRect.anchorMin = new Vector2(0.62f, 0f);
        priceRect.anchorMax = Vector2.one;
        priceRect.offsetMin = Vector2.zero;
        priceRect.offsetMax = new Vector2(-16f, 0f);

        itemInstances.Add(item);
    }

    private Text CreateText(Transform parent, string name, string content, TextAnchor alignment, int fontSize)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        obj.layer = LayerMask.NameToLayer("UI");
        obj.transform.SetParent(parent, false);

        Text text = obj.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.color = Color.white;
        text.alignment = alignment;
        text.text = content;
        text.raycastTarget = false;
        return text;
    }

    private void OnBuyClicked(FurnitureData furniture)
    {
        ResolveDependencies();

        int rank = CurrentRank();
        int zone = CurrentZoneIndex();
        int silver = wallet != null ? wallet.Silver : 0;
        InnBuildCheck check = InnBuildRules.Check(furniture, rank, silver, zone);

        // 分区不对（Phase 2）：面板已过滤掉，这里兜底给原因，不让玩家以为是点了没反应
        if (check.block == InnBuildBlock.WrongZone)
        {
            string reason = InnBuildRules.ZoneBlockText(furniture, zone);
            SetMessage(reason);
            UIToast.ShowWarning(reason);
            return;
        }

        // 等级不够（第 13 周）：先拦在这里，给一句「怎么才能买」，而不是让玩家点半天没反应
        if (check.block == InnBuildBlock.RankLocked)
        {
            SetMessage($"{furniture.furnitureName} 要 {furniture.requiredRank} 级客栈才进得到货（现在 {InnRank.Label(rank)}）");
            UIToast.ShowWarning(
                $"{furniture.furnitureName} 需 {furniture.requiredRank} 级客栈｜按 Y 开账房升级");
            return;
        }

        if (wallet == null)
        {
            SetMessage("未找到 PlayerWallet 组件");
            return;
        }

        if (check.block == InnBuildBlock.MissingPrefab)
        {
            SetMessage($"商品缺少 Prefab：{furniture.furnitureName}");
            return;
        }

        if (placementPreview == null)
        {
            SetMessage("未找到 PlacementPreview 组件");
            return;
        }

        // 只校验余额，不在此扣款；银两由 PlacementPreview 在落位成功后扣除
        if (check.block == InnBuildBlock.NotEnoughSilver)
        {
            SetMessage($"银两不足，还差 {check.shortfall}");
            UIToast.ShowWarning($"银两不足：{furniture.furnitureName} 需 {furniture.price}，现有 {wallet.Silver}");
            return;
        }

        if (check.block == InnBuildBlock.NoFurniture)
        {
            return;
        }

        // 关闭商店（恢复 World 输入）后进入放置预览
        RequestClose();
        placementPreview.StartPlacement(furniture);
    }

    private void ClearItems()
    {
        foreach (GameObject item in itemInstances)
        {
            if (item != null)
                Destroy(item);
        }
        itemInstances.Clear();
    }

    private void SetMessage(string message)
    {
        if (messageText == null)
        {
            return;
        }

        bool hasMessage = !string.IsNullOrEmpty(message);
        messageText.text = hasMessage ? message : string.Empty;
        messageText.gameObject.SetActive(hasMessage);
    }

    private void OnCloseClicked()
    {
        RequestClose();
    }
}
