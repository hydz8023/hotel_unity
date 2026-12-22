using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 建造面板：HUD「建造」按钮 → 二级选择（① 建筑类型 → ② 该类型的具体建筑）→ 点选后进入场景放置。
/// <para>
/// 预制体：Assets/Prefabs/UI/BuildPanel.prefab（两个步骤根节点 + 类型/建筑两个模板行都在预制体里，
/// 本类只克隆模板、填文案、切步骤）。
/// 购买与扣款完全复用商店那条链路：<see cref="InnBuildRules.Check"/> 只做前置校验，
/// 落位成功后才由 PlacementPreview 扣银两；本面板不直接改占用表、不写存档。
/// </para>
/// </summary>
public class BuildPanel : BuildPanelBase
{
    [Header("数据（可留空，运行时回退查找）")]
    [SerializeField] private FurnitureDatabase database;
    [SerializeField] private PlacementPreview placementPreview;

    private static readonly Color RowColor = new Color(0.22f, 0.22f, 0.26f, 1f);
    private static readonly Color LockedRowColor = new Color(0.15f, 0.15f, 0.17f, 1f);
    private static readonly Color FunctionColor = new Color(0.72f, 0.78f, 0.72f, 1f);
    private static readonly Color LockedFunctionColor = new Color(0.78f, 0.6f, 0.42f, 1f);
    private static readonly Color LockedPriceColor = new Color(0.86f, 0.66f, 0.46f, 1f);

    private PlayerWallet wallet;
    private readonly List<GameObject> typeInstances = new List<GameObject>();
    private readonly List<GameObject> itemInstances = new List<GameObject>();
    private readonly List<InnBuildCategory> categories = new List<InnBuildCategory>();
    private FurnitureCategory activeCategory;
    private bool hasCategory;
    private bool bound;

    private void Awake()
    {
        BindButtons();
    }

    public override void OnShow(object param)
    {
        BindButtons();
        ResolveDependencies();
        RefreshMoney();
        OpenTypeStep();
    }

    public override void OnRefresh(object param)
    {
        ResolveDependencies();
        RefreshMoney();
        if (hasCategory)
            RebuildItems();
        else
            OpenTypeStep();
    }

    public override void OnClose()
    {
        UnbindButtons();
        ClearInstances(typeInstances);
        ClearInstances(itemInstances);
        categories.Clear();
        hasCategory = false;
        SetMessage(null);
    }

    // ── 按钮绑定 ────────────────────────────────────────

    private void BindButtons()
    {
        if (bound)
        {
            return;
        }

        // 幂等：Awake 与 OnShow 都会调，直接 Add 会挂两个监听
        if (closeButton != null)
        {
            closeButton.onClick.RemoveAllListeners();
            closeButton.onClick.AddListener(OnCloseClicked);
        }

        if (backButton != null)
        {
            backButton.onClick.RemoveAllListeners();
            backButton.onClick.AddListener(OnBackClicked);
        }

        bound = true;
    }

    private void UnbindButtons()
    {
        if (closeButton != null)
        {
            closeButton.onClick.RemoveAllListeners();
        }

        if (backButton != null)
        {
            backButton.onClick.RemoveAllListeners();
        }

        bound = false;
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

    private void RefreshMoney()
    {
        if (moneyText == null)
        {
            return;
        }

        InnDirector director = InnDirector.Instance;
        string rank = director != null ? $"｜{InnRank.Label(director.RankLevel)}" : string.Empty;
        moneyText.text = $"银两：{(wallet != null ? wallet.Silver : 0)}{rank}";
    }

    /// <summary>当前等级。取不到导演时按 1 级（与商店同口径）。</summary>
    private static int CurrentRank()
    {
        InnDirector director = InnDirector.Instance;
        return director != null ? director.RankLevel : InnRank.MinLevel;
    }

    /// <summary>当前区域（Phase 2：建造列表按区过滤，与商店同一规则）。</summary>
    private static int CurrentZoneIndex()
    {
        InnZoneManager zones = InnZoneManager.Instance;
        return zones != null ? (int)zones.CurrentZoneId : (int)InnZoneId.Hall;
    }

    // ── 第一级：建筑类型 ────────────────────────────────

    private void OpenTypeStep()
    {
        hasCategory = false;
        SetMessage(null);

        if (typeStepRectTransform != null)
            typeStepRectTransform.gameObject.SetActive(true);
        if (itemStepRectTransform != null)
            itemStepRectTransform.gameObject.SetActive(false);

        BuildTypeButtons();
    }

    private void BuildTypeButtons()
    {
        ClearInstances(typeInstances);
        categories.Clear();

        if (database == null)
        {
            SetMessage("未配置家具数据库");
            return;
        }

        if (typeButton == null || typeGridRectTransform == null)
        {
            SetMessage("建造面板缺少类型模板");
            return;
        }

        int zone = CurrentZoneIndex();
        categories.AddRange(InnBuildRules.CollectCategories(database.allFurniture, zone));
        if (categories.Count == 0)
        {
            SetMessage("当前区域暂无可建造的建筑");
            return;
        }

        string typeHint = InnBuildRules.ZoneFilterHint(zone,
            InnBuildRules.CountHiddenInZone(database.allFurniture, zone));
        SetMessage(string.IsNullOrEmpty(typeHint) ? null : typeHint);

        for (int i = 0; i < categories.Count; i++)
        {
            int index = i;
            InnBuildCategory entry = categories[i];

            GameObject row = Instantiate(typeButton.gameObject, typeGridRectTransform);
            row.name = "Type_" + entry.category;
            row.SetActive(true);

            Button button = row.GetComponent<Button>();
            if (button != null)
            {
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(() => OnTypeClicked(index));
            }

            Text label = row.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.text = $"{entry.label}\n<size=15><color=#9A9A9A>{entry.count} 种</color></size>";
            }

            typeInstances.Add(row);
        }
    }

    private void OnTypeClicked(int index)
    {
        if (index < 0 || index >= categories.Count)
        {
            return;
        }

        OpenItemStep(categories[index]);
    }

    // ── 第二级：具体建筑 ────────────────────────────────

    private void OpenItemStep(InnBuildCategory entry)
    {
        hasCategory = true;
        activeCategory = entry.category;
        SetMessage(null);

        if (typeStepRectTransform != null)
            typeStepRectTransform.gameObject.SetActive(false);
        if (itemStepRectTransform != null)
            itemStepRectTransform.gameObject.SetActive(true);
        if (itemTitleText != null)
            itemTitleText.text = $"{entry.label}（{entry.count} 种）";

        RebuildItems();
    }

    private void RebuildItems()
    {
        ClearInstances(itemInstances);

        if (database == null)
        {
            SetMessage("未配置家具数据库");
            return;
        }

        RectTransform content = itemsScrollRect != null ? itemsScrollRect.content : null;
        if (itemButton == null || content == null)
        {
            SetMessage("建造面板缺少建筑列表");
            return;
        }

        int zone = CurrentZoneIndex();
        List<FurnitureData> items = InnBuildRules.CollectItems(database.allFurniture, activeCategory, zone);
        for (int i = 0; i < items.Count; i++)
        {
            FurnitureData furniture = items[i];

            GameObject row = Instantiate(itemButton.gameObject, content);
            row.name = "Item_" + furniture.furnitureId;
            row.SetActive(true);

            Button button = row.GetComponent<Button>();
            if (button != null)
            {
                button.onClick.RemoveAllListeners();
                FurnitureData captured = furniture;
                button.onClick.AddListener(() => OnItemClicked(captured));
            }

            FillItemRow(row, furniture);
            itemInstances.Add(row);
        }

        if (items.Count == 0)
        {
            SetMessage("本类在当前区域暂无建筑");
        }
        else
        {
            int hiddenInCategory = 0;
            List<FurnitureData> allInCategory = InnBuildRules.CollectItems(database.allFurniture, activeCategory);
            for (int i = 0; i < allInCategory.Count; i++)
            {
                if (!InnBuildRules.AllowedInZone(allInCategory[i], zone))
                {
                    hiddenInCategory++;
                }
            }

            string hint = hiddenInCategory > 0
                ? $"本类另有 {hiddenInCategory} 件不能摆在{InnZones.Label(zone)}，请切区购买"
                : null;
            SetMessage(hint);
        }

        // 换类型后列表回到顶部，否则会停在上一类滚到的位置
        if (itemsScrollRect != null)
        {
            itemsScrollRect.verticalNormalizedPosition = 1f;
        }
    }

    private static void FillItemRow(GameObject row, FurnitureData furniture)
    {
        bool locked = furniture.requiredRank > CurrentRank();

        Image bg = row.GetComponent<Image>();
        if (bg != null)
        {
            bg.color = locked ? LockedRowColor : RowColor;
        }

        Button button = row.GetComponent<Button>();
        if (button != null)
        {
            // 颜色由本类按解锁状态刷；Button 的 ColorTint 会把暗色刷回白色
            button.transition = Selectable.Transition.None;
        }

        Text name = FindChildText(row.transform, "Name");
        if (name != null)
        {
            name.supportRichText = true;
            name.text = $"{furniture.furnitureName}　<size=15><color=#9A9A9A>{InnFurnitureInfo.CategoryName(furniture.category)}</color></size>";
        }

        Text function = FindChildText(row.transform, "Function");
        if (function != null)
        {
            function.supportRichText = true;
            function.color = locked ? LockedFunctionColor : FunctionColor;
            function.text = locked ? InnFurnitureInfo.LockText(furniture) : InnFurnitureInfo.FunctionText(furniture);
        }

        Text price = FindChildText(row.transform, "Price");
        if (price != null)
        {
            price.color = locked ? LockedPriceColor : Color.white;
            price.text = locked ? $"需 {furniture.requiredRank} 级" : $"{furniture.price} 两";
        }
    }

    private static Text FindChildText(Transform row, string childName)
    {
        Transform child = row.Find(childName);
        return child != null ? child.GetComponent<Text>() : null;
    }

    private void OnItemClicked(FurnitureData furniture)
    {
        ResolveDependencies();

        if (wallet == null)
        {
            SetMessage("未找到 PlayerWallet 组件");
            return;
        }

        if (placementPreview == null)
        {
            SetMessage("未找到 PlacementPreview 组件");
            return;
        }

        int rank = CurrentRank();
        int zone = CurrentZoneIndex();
        InnBuildCheck check = InnBuildRules.Check(furniture, rank, wallet.Silver, zone);
        switch (check.block)
        {
            case InnBuildBlock.None:
                break;

            case InnBuildBlock.WrongZone:
                string wrongZone = InnBuildRules.ZoneBlockText(furniture, zone);
                SetMessage(wrongZone);
                UIToast.ShowWarning(wrongZone);
                return;

            case InnBuildBlock.RankLocked:
                string lockedMessage = $"{furniture.furnitureName} 需 {furniture.requiredRank} 级客栈（现在 {InnRank.Label(rank)}）";
                SetMessage(lockedMessage);
                UIToast.ShowWarning(lockedMessage + "｜按 Y 开账房升级");
                return;

            case InnBuildBlock.MissingPrefab:
                SetMessage($"建筑缺少 Prefab：{furniture.furnitureName}");
                return;

            case InnBuildBlock.NotEnoughSilver:
                SetMessage($"银两不足，还差 {check.shortfall}");
                UIToast.ShowWarning($"银两不足：{furniture.furnitureName} 需 {furniture.price}，现有 {wallet.Silver}");
                return;

            default:
                SetMessage("未选择建筑");
                return;
        }

        // 关闭面板（恢复 World 输入）后进入放置预览；银两由 PlacementPreview 在落位成功后扣
        RequestClose();
        placementPreview.StartPlacement(furniture);
        UIToast.Show($"放置 {furniture.furnitureName}：左键落位｜R 旋转｜Esc 取消", 3.5f);
    }

    // ── 通用 ────────────────────────────────────────────

    private static void ClearInstances(List<GameObject> instances)
    {
        for (int i = 0; i < instances.Count; i++)
        {
            if (instances[i] != null)
            {
                Destroy(instances[i]);
            }
        }

        instances.Clear();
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

    private void OnBackClicked()
    {
        OpenTypeStep();
    }

    private void OnCloseClicked()
    {
        RequestClose();
    }
}
