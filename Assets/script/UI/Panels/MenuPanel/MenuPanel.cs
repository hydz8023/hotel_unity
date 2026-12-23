using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 今日菜单面板（第 11 周，J 键）。
///
/// 这一屏是「今天卖哪几道菜」的唯一入口：点一行切换在售（3–5 道），
/// 底部「采买」按配置批量进货。库存、每道菜的食材/售价/耗时/客群都在行里写清楚，
/// 因为「卖贵菜要不要先囤肉」这个判断只能靠这几个数。
///
/// **整个面板是代码搭的**（没有预制体）：UIManager 在 prefab 为空时构造根节点再挂本组件。
/// 理由见 UIManager.InstantiatePanel —— 一周里改三次版式的面板不值得维护一份 YAML。
/// </summary>
public class MenuPanel : UIPanelBase
{
    private static readonly Color WindowColor = new Color(0.11f, 0.11f, 0.13f, 0.98f);
    private static readonly Color RowOnColor = new Color(0.20f, 0.26f, 0.22f, 1f);
    private static readonly Color RowOffColor = new Color(0.17f, 0.17f, 0.19f, 1f);
    private static readonly Color RowLockedColor = new Color(0.13f, 0.12f, 0.13f, 1f);
    private static readonly Color TextOnColor = new Color(0.98f, 0.93f, 0.76f);
    private static readonly Color TextOffColor = new Color(0.62f, 0.62f, 0.66f);
    private static readonly Color TextLockedColor = new Color(0.44f, 0.40f, 0.38f);

    private const float WindowWidth = 820f;
    private const float WindowHeight = 620f;
    private const float RowHeight = 62f;
    private const float RowGap = 6f;
    private const float RowStep = RowHeight + RowGap;

    /// <summary>菜谱区上沿（相对窗口顶）与下沿 —— 下沿要给底部按钮留出位置。</summary>
    private const float ListTop = 132f;
    private const float ListBottom = 540f;

    private RectTransform root;
    private RectTransform contentRect;
    private ScrollRect scroll;
    private Text titleText;
    private Text stockText;
    private Text hintText;
    private Text researchText;
    private readonly List<Text> rowTexts = new List<Text>();
    private readonly List<Image> rowBackgrounds = new List<Image>();
    private readonly List<string> rowRecipeIds = new List<string>();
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
        root = transform as RectTransform;
        if (root != null)
        {
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;
        }

        // 遮罩：点不到背后的世界，也让面板有「浮在上面」的实感
        Image dim = CreateImage(transform, "Dim", new Color(0f, 0f, 0f, 0.62f));
        Stretch(dim.rectTransform);

        RectTransform window = CreatePanel(transform, "Window", WindowWidth, WindowHeight, WindowColor);
        window.anchorMin = new Vector2(0.5f, 0.5f);
        window.anchorMax = new Vector2(0.5f, 0.5f);
        window.pivot = new Vector2(0.5f, 0.5f);
        window.anchoredPosition = Vector2.zero;

        titleText = CreateText(window, "Title", "今日菜单", TextAnchor.MiddleLeft, 30);
        titleText.color = new Color(1f, 0.87f, 0.55f);
        Place(titleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -64f), new Vector2(-28f, -12f));

        stockText = CreateText(window, "Stock", string.Empty, TextAnchor.MiddleLeft, 18);
        stockText.color = new Color(0.78f, 0.86f, 0.78f);
        Place(stockText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -96f), new Vector2(-28f, -64f));

        hintText = CreateText(window, "Hint",
            "点一行上架 / 下架（3–5 道）· ★ 独家菜要好感敬重 · 后厨设备决定能上哪些菜 · 客人只点有料上架的菜 · 合口味上桌有赏",
            TextAnchor.MiddleLeft, 15);
        hintText.color = new Color(0.6f, 0.63f, 0.68f);
        Place(hintText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -122f), new Vector2(-28f, -96f));

        // 菜谱区：12 道菜塞不进一屏（620 高的窗口里只有 408 可用），改成可滚动的列表。
        // ScrollRect 挂在 RecipeList 上，真正裁剪的是 Viewport 的 RectMask2D。
        GameObject listObj = new GameObject("RecipeList", typeof(RectTransform), typeof(ScrollRect));
        listObj.layer = LayerMask.NameToLayer("UI");
        listObj.transform.SetParent(window, false);

        RectTransform listRect = listObj.GetComponent<RectTransform>();
        Place(listRect, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(24f, -ListBottom), new Vector2(-24f, -ListTop));

        // viewport 挂一张全透明 Image：ScrollRect 要有个能命中射线的 Graphic 才收得到滚轮与拖拽，
        // 行与行之间 6px 的缝是空的，没有它那几处滚不动
        Image viewportHit = CreateImage(listObj.transform, "Viewport", new Color(0f, 0f, 0f, 0f));
        RectTransform viewportRect = viewportHit.rectTransform;
        Stretch(viewportRect);
        viewportHit.gameObject.AddComponent<RectMask2D>();

        GameObject contentObj = new GameObject("Content", typeof(RectTransform));
        contentObj.layer = LayerMask.NameToLayer("UI");
        contentObj.transform.SetParent(viewportRect, false);

        contentRect = contentObj.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;

        scroll = listObj.GetComponent<ScrollRect>();
        scroll.viewport = viewportRect;
        scroll.content = contentRect;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;

        RebuildRows(InnDirector.Instance);

        // 底部：采买 + 研发招牌菜 + 关闭
        Button researchButton = CreateButton(window, "ResearchButton", "研发招牌菜", new Color(0.34f, 0.30f, 0.40f));
        Place(researchButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(-110f, 20f), new Vector2(110f, 68f));
        researchButton.onClick.AddListener(OnResearchClicked);
        researchText = researchButton.GetComponentInChildren<Text>();
        Button buyButton = CreateButton(window, "BuyButton", "采买一批", new Color(0.30f, 0.40f, 0.30f));
        Place(buyButton.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0f, 0f),
            new Vector2(28f, 20f), new Vector2(208f, 68f));
        buyButton.onClick.AddListener(OnBuyClicked);

        Button closeButton = CreateButton(window, "CloseButton", "关门配菜", new Color(0.34f, 0.28f, 0.22f));
        Place(closeButton.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(-208f, 20f), new Vector2(-28f, 68f));
        closeButton.onClick.AddListener(RequestClose);
    }

    /// <summary>
    /// 按当前已知菜谱重建列表。第 19 周的副本菜、第 20 周的招牌/时令菜都是运行时才出现的，
    /// 静态表 12 道 —— 不重建的话玩家偷到、研出了菜也点不到「上架」。
    /// </summary>
    private void RebuildRows(InnDirector director)
    {
        rowRecipeIds.Clear();
        rowTexts.Clear();
        rowBackgrounds.Clear();
        for (int i = contentRect.childCount - 1; i >= 0; i--)
        {
            Destroy(contentRect.GetChild(i).gameObject);
        }

        IReadOnlyList<string> ids = director != null
            ? director.KnownRecipeIds()
            : new List<string>();
        float top = 0f;
        for (int i = 0; i < ids.Count; i++)
        {
            Recipe recipe = RecipeCatalog.ById(ids[i]);
            if (recipe == null)
            {
                continue;
            }

            GameObject row = new GameObject("Row_" + recipe.id,
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            row.layer = LayerMask.NameToLayer("UI");
            row.transform.SetParent(contentRect, false);

            RectTransform rect = row.GetComponent<RectTransform>();
            Place(rect, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, top - RowHeight), new Vector2(0f, top));

            Image bg = row.GetComponent<Image>();
            bg.color = RowOffColor;

            Button button = row.GetComponent<Button>();
            button.targetGraphic = bg;

            string captured = recipe.id;
            button.onClick.AddListener(() => OnRowClicked(captured));

            Text label = CreateText(row.transform, "Label", string.Empty, TextAnchor.MiddleLeft, 19);
            label.supportRichText = true;
            Stretch(label.rectTransform, 16f, 16f);

            rowRecipeIds.Add(recipe.id);
            rowTexts.Add(label);
            rowBackgrounds.Add(bg);
            top -= RowStep;
        }

        contentRect.sizeDelta = new Vector2(0f, Mathf.Max(1f, -top));
        if (scroll != null)
        {
            scroll.verticalNormalizedPosition = 1f;
        }
    }

    private static bool SameIds(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        if (a == null || b == null || a.Count != b.Count)
        {
            return false;
        }
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }
        return true;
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
            if (stockText != null)
            {
                stockText.text = "没有 InnDirector（场景未就绪）";
            }

            return;
        }

        // 偷到/研出/换季菜会改变可上架列表；不重建就点不到新菜
        IReadOnlyList<string> currentIds = director.KnownRecipeIds();
        if (!SameIds(currentIds, rowRecipeIds))
        {
            RebuildRows(director);
        }
        if (researchText != null)
        {
            researchText.text = director.HasResearchedSignature
                ? "招牌已研出"
                : $"研发招牌菜（{director.SignatureResearchSilver} 两）";
        }

        InnInventory inventory = director.Inventory;
        InnMenu menu = director.Menu;

        // 营业中买了柜子，上限要立刻反映到面板上（否则玩家会以为柜子没用）
        director.SyncInventoryCapacity();

        stockText.text = $"库存　{inventory.Describe()}　｜　银两 {(PlayerWallet.Instance != null ? PlayerWallet.Instance.Silver : 0)}";

        for (int i = 0; i < rowRecipeIds.Count; i++)
        {
            Recipe recipe = RecipeCatalog.ById(rowRecipeIds[i]);
            if (recipe == null)
            {
                continue;
            }

            // 好感掉了 / 拆了灶之后菜单里可能还留着对应菜，这里按「现在解没解锁、设备够不够」算，
            // 和 Toggle / PickFor / EnsureValid 同一口径
            bool unlocked = menu.IsUnlocked(recipe);
            bool stationReady = menu.IsStationReady(recipe);
            bool usable = unlocked && stationReady;
            bool served = usable && menu.IsServed(recipe.id);
            bool cookable = inventory.CanCook(recipe);

            string state;
            if (!unlocked)
            {
                state = "<color=#B08268>敬重解锁</color>";
            }
            else if (!stationReady)
            {
                state = $"<color=#B08268>{recipe.StationHint()}</color>";
            }
            else if (!served)
            {
                state = "<color=#8A8A90>停售</color>";
            }
            else
            {
                state = cookable ? "<color=#F2D27A>在售</color>" : "<color=#E07A6A>在售·缺料</color>";
            }

            // 独家菜：解锁前写门槛（需某势力敬重），解锁后写客群；带设备的菜在可做时补一段工位名
            string tag = !recipe.IsExclusive
                ? recipe.CrowdHint
                : unlocked
                    ? recipe.CrowdHint + "·独家"
                    : recipe.UnlockHint();
            if (recipe.NeedsStation && unlocked && stationReady)
            {
                tag += "·" + KitchenStationRules.Name(recipe.requiredStation);
            }

            string dishName = recipe.IsExclusive ? recipe.name + "★" : recipe.name;

            rowTexts[i].text =
                $"{dishName}　<size=16><color=#9AA39A>{recipe.DescribeIngredients()}</color></size>" +
                $"　　基础 {recipe.price} 两　{recipe.cookSeconds:F0}s　{tag}　{state}";
            rowTexts[i].color = !usable ? TextLockedColor : (served ? TextOnColor : TextOffColor);
            rowBackgrounds[i].color = !usable ? RowLockedColor : (served ? RowOnColor : RowOffColor);
        }

        if (hintText != null)
        {
            string kitchen = director.CookOnDuty
                ? "厨子在岗，菜会自己做"
                : "没雇厨子：按 K 自己做菜";
            hintText.text =
                $"在售 {menu.ServedCount}/{InnMenu.MaxServed} 道（至少 {InnMenu.MinServed} 道）" +
                $" · 滚轮翻页 · {kitchen} · 按 J 关闭";
        }
    }

    // ── 交互 ───────────────────────────────────────────

    private void OnRowClicked(string recipeId)
    {
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return;
        }

        if (director.Menu.Toggle(recipeId, out string message))
        {
            UIToast.Show(message, 2.5f);
        }
        else if (!string.IsNullOrEmpty(message))
        {
            UIToast.ShowWarning(message);
        }

        Refresh();
    }

    private void OnResearchClicked()
    {
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return;
        }
        if (director.TryResearchSignature(out string message))
        {
            UIToast.Show(message, 4f);
            RebuildRows(director);   // 新菜立刻出现在列表里，不用关面板重开
        }
        else if (!string.IsNullOrEmpty(message))
        {
            UIToast.ShowWarning(message);
        }
        Refresh();
    }

    private void OnBuyClicked()
    {
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return;
        }

        PlayerWallet wallet = PlayerWallet.Instance;
        InnConfig config = director.Config;
        int batch = config != null ? Mathf.Max(1, config.ingredientBuyBatch) : 5;

        int cost = 0;
        IngredientType[] all = IngredientInfo.All();
        for (int i = 0; i < all.Length; i++)
        {
            int room = director.Inventory.Capacity - director.Inventory.Get(all[i]);
            cost += IngredientInfo.UnitPrice(all[i]) * Mathf.Min(batch, Mathf.Max(0, room));
        }

        if (cost <= 0)
        {
            UIToast.ShowWarning("库存已满，先拆柜子腾地方（或直接用掉）");
            return;
        }

        if (wallet == null || wallet.Silver < cost)
        {
            UIToast.ShowWarning($"采买需要 {cost} 两，银两不够");
            return;
        }

        if (!wallet.TrySpend(cost))
        {
            UIToast.ShowWarning("采买失败：银两不足");
            return;
        }

        int added = 0;
        for (int i = 0; i < all.Length; i++)
        {
            director.Inventory.Buy(all[i], batch, out int got);
            added += got;
        }

        director.NoteIngredientPurchase(cost);
        UIToast.Show($"采买 {added} 份食材，花 {cost} 两", 3f);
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

        Text text = CreateText(obj.transform, "Label", label, TextAnchor.MiddleCenter, 19);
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
