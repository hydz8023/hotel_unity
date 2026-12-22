using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// UI 加载/关闭/缓存管理器（第一阶段：HUD + Popup 两层）。
/// </summary>
public class UIManager : MonoBehaviour
{
    public static UIManager Instance { get; private set; }

    [Header("配置")]
    public UIPanelRegistry panelRegistry;
    public bool openHudOnStart = true;
    public bool openMainScreenOnStart = true;

    [Header("预制体引用（可选，优先于运行时构造）")]
    public GameObject hudPrefab;
    public GameObject dailyReportPrefab;
    public GameObject shopPrefab;
    public GameObject buildPrefab;
    public GameObject mainScreenPrefab;
    public GameObject rumorBookPrefab;
    public GameObject questPrefab;

    [Header("数据引用（商店等面板回退使用）")]
    public FurnitureDatabase furnitureDatabase;

    [Header("摆放逻辑（HUD 存储/读取按钮使用）")]
    public FurniturePlacer furniturePlacer;

    [Header("层级节点（可留空，运行时自动创建）")]
    public Canvas uiCanvas;
    public Camera uiCamera;
    public RectTransform hudLayer;
    public RectTransform popupLayer;
    public Image popupBlocker;

    public GameInputMode InputMode { get; private set; } = GameInputMode.World;

    [Header("SO 输入模式（驱动玩法层 GameInputGate，解耦单例依赖）")]
    public InputModeVariable inputMode;

    public System.Action<string> OnPanelOpened;
    public System.Action<string> OnPanelClosed;

    private readonly Dictionary<string, UIPanelHandle> activePanels = new Dictionary<string, UIPanelHandle>();
    private readonly Stack<string> popupStack = new Stack<string>();
    // panelRegistry 没配时兜底用的运行时配置：按 panelId 缓存，避免每开一次面板
    // CreateInstance 一个新的 SO（原生对象不会被 GC，会泄漏）。
    private readonly Dictionary<string, UIPanelConfig> builtinConfigs = new Dictionary<string, UIPanelConfig>();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        GameInputGate.Bind(inputMode);
        EnsureUICamera();
        EnsureCanvasHierarchy();
        EnsureEventSystem();
    }

    /// <summary>
    /// 确保场景存在 EventSystem（uGUI 按钮/滚动依赖）。缺失时自动创建。
    /// </summary>
    private void EnsureEventSystem()
    {
        if (UnityEngine.EventSystems.EventSystem.current != null)
            return;

        GameObject eventSystem = new GameObject("EventSystem",
            typeof(UnityEngine.EventSystems.EventSystem),
            typeof(UnityEngine.EventSystems.StandaloneInputModule));
        eventSystem.transform.SetParent(transform, false);
    }

    private void Start()
    {
        if (openMainScreenOnStart && ShowPanel<MainScreenPanel>() != null)
        {
            return;
        }

        OpenHud();
    }

    /// <summary>打开 HUD（openHudOnStart 为 false 时跳过）。</summary>
    public void OpenHud()
    {
        if (!openHudOnStart)
        {
            return;
        }

        int silver = PlayerWallet.Instance != null ? PlayerWallet.Instance.Silver : 0;
        ShowPanel<HUDPanel>(silver, 0f);
    }

    /// <summary>开始游戏：关闭主界面并打开 HUD。由 MainScreenPanel 调用。</summary>
    public void EnterGame()
    {
        Close(ResolvePanelId(typeof(MainScreenPanel)));
        OpenHud();
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            TryCloseTopPopup();
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        foreach (UIPanelConfig config in builtinConfigs.Values)
        {
            if (config != null)
            {
                Destroy(config);
            }
        }

        builtinConfigs.Clear();
    }

    public bool IsOpen(string panelId)
    {
        return activePanels.TryGetValue(panelId, out UIPanelHandle handle) && handle.IsVisible;
    }

    /// <summary>按面板类型查询是否打开（ID 为去掉 Panel 后缀的类名）。</summary>
    public bool IsOpen<T>() where T : UIPanelBase
    {
        return IsOpen(ResolvePanelId(typeof(T)));
    }

    public static void ShowPanel(string panelId, params object[] args)
    {
        if (Instance != null)
        {
            Instance.Show(panelId, args);
        }
    }

    /// <summary>
    /// 通过面板类型打开面板（panelId 由类名推导：去掉尾部 "Panel"）。
    /// 例如 ShowPanel&lt;ShopPanel&gt;() 等价于 ShowPanel("Shop")。
    /// 参数按位置传入，面板内用 Arg&lt;T&gt;(args, index) 解包。
    /// </summary>
    public static T ShowPanel<T>(params object[] args) where T : UIPanelBase
    {
        if (Instance == null)
        {
            return null;
        }

        return Instance.Show(ResolvePanelId(typeof(T)), args) as T;
    }

    /// <summary>
    /// 通过 Type 打开面板（ShowPanel&lt;T&gt; 的非泛型形式）。
    /// </summary>
    public static UIPanelBase ShowPanel(Type panelType, params object[] args)
    {
        if (panelType == null)
        {
            Debug.LogError("ShowPanel: panelType 不能为 null。");
            return null;
        }

        if (!typeof(UIPanelBase).IsAssignableFrom(panelType))
        {
            Debug.LogError($"ShowPanel: {panelType.Name} 不是 UIPanelBase 的子类。");
            return null;
        }

        return Instance != null ? Instance.Show(ResolvePanelId(panelType), args) : null;
    }

    private static string ResolvePanelId(Type panelType)
    {
        const string suffix = "Panel";
        string name = panelType.Name;
        return name.EndsWith(suffix, StringComparison.Ordinal)
            ? name.Substring(0, name.Length - suffix.Length)
            : name;
    }

    public bool HasOpenPopup()
    {
        return popupStack.Count > 0;
    }

    public T GetPanel<T>(string panelId) where T : UIPanelBase
    {
        if (activePanels.TryGetValue(panelId, out UIPanelHandle handle) && handle.View != null)
        {
            return handle.View as T;
        }

        return null;
    }

    private UIPanelBase Show(string panelId, object param = null)
    {
        UIPanelConfig config = ResolveConfig(panelId);
        if (config == null)
        {
            Debug.LogError($"未找到 UI 面板配置：{panelId}");
            return null;
        }

        if (activePanels.TryGetValue(panelId, out UIPanelHandle existing))
        {
            ShowHandle(existing, param);
            return existing.View;
        }

        UIPanelHandle handle = CreateHandle(config);
        if (handle.View == null)
        {
            Debug.LogError($"面板 Prefab 缺少 UIPanelBase 组件：{panelId}");
            Destroy(handle.Instance);
            return null;
        }

        activePanels.Add(panelId, handle);
        ShowHandle(handle, param);
        return handle.View;
    }

    public void Refresh(string panelId, params object[] args)
    {
        if (!activePanels.TryGetValue(panelId, out UIPanelHandle handle) || handle.View == null)
        {
            return;
        }

        handle.View.OnRefresh(args);
    }

    /// <summary>
    /// 通过面板类型刷新（panelId 由类名推导）。
    /// </summary>
    public void Refresh<T>(params object[] args) where T : UIPanelBase
    {
        Refresh(ResolvePanelId(typeof(T)), args);
    }

    public void Close(string panelId)
    {
        if (!activePanels.TryGetValue(panelId, out UIPanelHandle handle))
        {
            return;
        }

        handle.View?.OnClose();

        if (handle.Config != null && handle.Config.cacheOnClose)
        {
            handle.Instance.SetActive(false);
            handle.IsVisible = false;
        }
        else
        {
            Destroy(handle.Instance);
            activePanels.Remove(panelId);
        }

        RemoveFromPopupStack(panelId);
        RefreshInputMode();
        RefreshPopupBlocker();
        OnPanelClosed?.Invoke(panelId);
    }

    public bool TryCloseTopPopup()
    {
        if (popupStack.Count == 0)
        {
            return false;
        }

        string topPanelId = popupStack.Peek();
        if (activePanels.TryGetValue(topPanelId, out UIPanelHandle topHandle)
            && topHandle.Config != null
            && !topHandle.Config.closeOnEscape)
        {
            return false;
        }

        Close(topPanelId);
        return true;
    }

    public void CloseAll(UILayer? layer = null)
    {
        List<string> panelIds = new List<string>(activePanels.Keys);
        foreach (string panelId in panelIds)
        {
            UIPanelHandle handle = activePanels[panelId];
            if (layer.HasValue && handle.Config.layer != layer.Value)
            {
                continue;
            }

            Close(panelId);
        }
    }

    private UIPanelHandle CreateHandle(UIPanelConfig config)
    {
        Transform parent = GetLayerTransform(config.layer);
        GameObject instance = InstantiatePanel(config, parent);
        UIFontFallback.Apply(instance);

        UIPanelBase view = instance.GetComponent<UIPanelBase>();
        if (view == null)
        {
            view = instance.GetComponentInChildren<UIPanelBase>();
        }

        view?.BindPanelId(config.panelId);

        return new UIPanelHandle
        {
            PanelId = config.panelId,
            Config = config,
            Instance = instance,
            View = view,
            IsVisible = false
        };
    }

    private GameObject InstantiatePanel(UIPanelConfig config, Transform parent)
    {
        if (config.prefab != null)
        {
            return Instantiate(config.prefab, parent);
        }

        // 代码搭建的面板（第 11 周起）：不维护预制体，直接建根节点再挂组件。
        // 只有明确支持的几个面板走这条路，其余缺 prefab 仍然报错 —— 免得配置漏了却静默半残。
        GameObject built = BuildPanelInCode(config.panelId, parent);
        if (built != null)
        {
            return built;
        }

        Debug.LogError($"面板 {config.panelId} 未配置 Prefab，无法实例化。");
        GameObject fallback = new GameObject(config.panelId, typeof(RectTransform));
        fallback.layer = LayerMask.NameToLayer("UI");
        fallback.transform.SetParent(parent, false);
        return fallback;
    }

    private static GameObject BuildPanelInCode(string panelId, Transform parent)
    {
        GameObject go = null;
        if (panelId == ResolvePanelId(typeof(MenuPanel)))
        {
            go = new GameObject(panelId, typeof(RectTransform), typeof(MenuPanel));
        }
        else if (panelId == ResolvePanelId(typeof(RoomPanel)))
        {
            go = new GameObject(panelId, typeof(RectTransform), typeof(RoomPanel));
        }
        else if (panelId == ResolvePanelId(typeof(LedgerPanel)))
        {
            go = new GameObject(panelId, typeof(RectTransform), typeof(LedgerPanel));
        }
        else if (panelId == ResolvePanelId(typeof(FactionEventPanel)))
        {
            go = new GameObject(panelId, typeof(RectTransform), typeof(FactionEventPanel));
        }
        else if (panelId == ResolvePanelId(typeof(StaffPanel)))
        {
            go = new GameObject(panelId, typeof(RectTransform), typeof(StaffPanel));
        }
        else if (panelId == ResolvePanelId(typeof(RivalPanel)))
        {
            go = new GameObject(panelId, typeof(RectTransform), typeof(RivalPanel));
        }
        else if (panelId == ResolvePanelId(typeof(CodexPanel)))
        {
            go = new GameObject(panelId, typeof(RectTransform), typeof(CodexPanel));
        }
        else if (panelId == ResolvePanelId(typeof(NightPanel)))
        {
            go = new GameObject(panelId, typeof(RectTransform), typeof(NightPanel));
        }
        else if (panelId == ResolvePanelId(typeof(SettingsPanel)))
        {
            go = new GameObject(panelId, typeof(RectTransform), typeof(SettingsPanel));
        }

        if (go == null)
        {
            return null;
        }

        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        return go;
    }

    private void ShowHandle(UIPanelHandle handle, object param)
    {
        handle.Instance.SetActive(true);
        handle.IsVisible = true;
        handle.View?.OnShow(param);

        if (handle.Config.layer == UILayer.Popup)
        {
            PushPopup(handle.PanelId);
        }

        RefreshInputMode();
        RefreshPopupBlocker();
        OnPanelOpened?.Invoke(handle.PanelId);
    }

    private UIPanelConfig ResolveConfig(string panelId)
    {
        UIPanelConfig config = panelRegistry != null ? panelRegistry.GetPanel(panelId) : null;
        if (config != null)
        {
            return config;
        }

        if (builtinConfigs.TryGetValue(panelId, out UIPanelConfig cached))
        {
            return cached;
        }

        UIPanelConfig created = CreateBuiltinConfig(panelId);
        if (created != null)
        {
            builtinConfigs.Add(panelId, created);
        }

        return created;
    }

    private UIPanelConfig CreateBuiltinConfig(string panelId)
    {
        UIPanelConfig config = ScriptableObject.CreateInstance<UIPanelConfig>();
        config.panelId = panelId;

        if (panelId == ResolvePanelId(typeof(MainScreenPanel)))
        {
            config.layer = UILayer.Popup;
            config.cacheOnClose = false;
            config.blockInputBelow = true;
            config.pauseGameplay = true;
            config.closeOnEscape = false;
            config.prefab = mainScreenPrefab;
            return config;
        }

        if (panelId == ResolvePanelId(typeof(HUDPanel)))
        {
            config.layer = UILayer.HUD;
            config.cacheOnClose = true;
            config.blockInputBelow = false;
            config.pauseGameplay = false;
            config.prefab = hudPrefab;
            return config;
        }

        if (panelId == ResolvePanelId(typeof(DailyReportPanel)))
        {
            config.layer = UILayer.Popup;
            config.cacheOnClose = true;
            config.blockInputBelow = true;
            config.pauseGameplay = true;
            config.prefab = dailyReportPrefab;
            return config;
        }

        if (panelId == ResolvePanelId(typeof(ShopPanel)))
        {
            config.layer = UILayer.Popup;
            config.cacheOnClose = true;
            config.blockInputBelow = true;
            config.pauseGameplay = true;
            config.prefab = shopPrefab;
            return config;
        }

        // 风闻簿：先按 Popup 落地（暂停玩法）。
        // TimeLine 原计划挂在 UI 第二阶段 Normal 层（边看边玩），但当前只有 Popup 一层可用，
        // 而风闻是"读说明书"，暂停反而更专注；等 Normal 层真正独立出来再迁。
        if (panelId == ResolvePanelId(typeof(RumorBookPanel)))
        {
            config.layer = UILayer.Popup;
            config.cacheOnClose = true;
            config.blockInputBelow = true;
            config.pauseGameplay = true;
            config.prefab = rumorBookPrefab;
            return config;
        }

        if (panelId == ResolvePanelId(typeof(QuestPanel)))
        {
            config.layer = UILayer.Popup;
            config.cacheOnClose = true;
            config.blockInputBelow = true;
            config.pauseGameplay = true;
            config.prefab = questPrefab;
            return config;
        }

        // 建造面板：HUD「建造」按钮 → 类型 → 具体建筑 → PlacementPreview.StartPlacement（预制体实现）
        if (panelId == ResolvePanelId(typeof(BuildPanel)))
        {
            config.layer = UILayer.Popup;
            config.cacheOnClose = true;
            config.blockInputBelow = true;
            config.pauseGameplay = true;
            config.prefab = buildPrefab;
            return config;
        }

        // 今日菜单（第 11 周）：整个面板由代码搭，没有预制体 —— 见 InstantiatePanel 的构造分支
        if (panelId == ResolvePanelId(typeof(MenuPanel)))
        {
            config.layer = UILayer.Popup;
            config.cacheOnClose = true;
            config.blockInputBelow = true;
            config.pauseGameplay = true;
            return config;
        }

        // 客房挂牌（第 12 周）：同样是代码搭的面板
        if (panelId == ResolvePanelId(typeof(RoomPanel)))
        {
            config.layer = UILayer.Popup;
            config.cacheOnClose = true;
            config.blockInputBelow = true;
            config.pauseGameplay = true;
            return config;
        }

        // 账房（第 13 周）：等级 + 钱庄，代码搭的面板
        if (panelId == ResolvePanelId(typeof(LedgerPanel)))
        {
            config.layer = UILayer.Popup;
            config.cacheOnClose = true;
            config.blockInputBelow = true;
            config.pauseGameplay = true;
            return config;
        }

        // 势力事件（第 14 周）：必须选一项才能继续，所以**不给 Esc 关**。
        // 面板本身也没做关闭按钮 —— 唯一的出口是点一个选项。
        if (panelId == ResolvePanelId(typeof(FactionEventPanel)))
        {
            config.layer = UILayer.Popup;
            config.cacheOnClose = true;
            config.blockInputBelow = true;
            config.pauseGameplay = true;
            config.closeOnEscape = false;
            return config;
        }

        // 伙计（第 15 周）：雇人 + 词条，代码搭的面板，普通可关
        if (panelId == ResolvePanelId(typeof(StaffPanel)))
        {
            config.layer = UILayer.Popup;
            config.cacheOnClose = true;
            config.blockInputBelow = true;
            config.pauseGameplay = true;
            return config;
        }

        // 对街情报（第 16 周）：只读面板，代码搭，普通可关
        if (panelId == ResolvePanelId(typeof(RivalPanel)))
        {
            config.layer = UILayer.Popup;
            config.cacheOnClose = true;
            config.blockInputBelow = true;
            config.pauseGameplay = true;
            return config;
        }

        // 图鉴与成就（第 18 周）：只读，代码搭，普通可关
        if (panelId == ResolvePanelId(typeof(CodexPanel)))
        {
            config.layer = UILayer.Popup;
            config.cacheOnClose = true;
            config.blockInputBelow = true;
            config.pauseGameplay = true;
            return config;
        }

        // 夜间行动（第 19 周）：代码搭，可关（睡觉/关掉都结束今夜，导演兜底）
        if (panelId == ResolvePanelId(typeof(NightPanel)))
        {
            config.layer = UILayer.Popup;
            config.cacheOnClose = true;
            config.blockInputBelow = true;
            config.pauseGameplay = true;
            return config;
        }

        // 设置（第 22 周）：普通 Popup，暂停玩法，Esc 可关
        if (panelId == ResolvePanelId(typeof(SettingsPanel)))
        {
            config.layer = UILayer.Popup;
            config.cacheOnClose = true;
            config.blockInputBelow = true;
            config.pauseGameplay = true;
            return config;
        }

        Destroy(config);
        return null;
    }

    private Transform GetLayerTransform(UILayer layer)
    {
        EnsureCanvasHierarchy();

        switch (layer)
        {
            case UILayer.HUD:
                return hudLayer;
            case UILayer.Popup:
            case UILayer.Normal:
            case UILayer.Background:
            case UILayer.Top:
            default:
                return popupLayer;
        }
    }

    private void PushPopup(string panelId)
    {
        RemoveFromPopupStack(panelId);
        popupStack.Push(panelId);
    }

    private void RemoveFromPopupStack(string panelId)
    {
        if (popupStack.Count == 0)
        {
            return;
        }

        Stack<string> temp = new Stack<string>();
        while (popupStack.Count > 0)
        {
            string id = popupStack.Pop();
            if (id != panelId)
            {
                temp.Push(id);
            }
        }

        while (temp.Count > 0)
        {
            popupStack.Push(temp.Pop());
        }
    }

    private void RefreshInputMode()
    {
        bool pauseGameplay = false;
        foreach (UIPanelHandle handle in activePanels.Values)
        {
            if (!handle.IsVisible || handle.Config == null || !handle.Config.pauseGameplay)
            {
                continue;
            }

            pauseGameplay = true;
            break;
        }

        InputMode = pauseGameplay ? GameInputMode.UIOnly : GameInputMode.World;

        // 同步写入 SO，使玩法层（经 GameInputGate）无需依赖本单例即可感知输入模式
        if (inputMode != null)
            inputMode.Value = InputMode;
    }

    private void RefreshPopupBlocker()
    {
        if (popupBlocker == null)
        {
            return;
        }

        bool showBlocker = false;
        foreach (string panelId in popupStack)
        {
            if (!activePanels.TryGetValue(panelId, out UIPanelHandle handle) || !handle.IsVisible)
            {
                continue;
            }

            if (handle.Config != null && handle.Config.blockInputBelow)
            {
                showBlocker = true;
                break;
            }
        }

        popupBlocker.gameObject.SetActive(showBlocker);
        if (showBlocker)
        {
            popupBlocker.transform.SetAsFirstSibling();
        }
    }

    /// <summary>
    /// 创建专用 UI Camera（如果未在 Inspector 中指定）。
    /// UI Camera 仅渲染 UI 层，以 DepthOnly 叠加在主相机上。
    /// </summary>
    private void EnsureUICamera()
    {
        if (uiCamera != null)
            return;

        GameObject camObj = new GameObject("UI Camera", typeof(Camera));
        camObj.layer = LayerMask.NameToLayer("UI");
        camObj.transform.SetParent(transform, false);
        uiCamera = camObj.GetComponent<Camera>();

        uiCamera.clearFlags = CameraClearFlags.Depth;
        uiCamera.cullingMask = LayerMask.GetMask("UI");
        uiCamera.orthographic = false;
        uiCamera.fieldOfView = 60f;
        uiCamera.nearClipPlane = 0.3f;
        uiCamera.farClipPlane = 200f;
        uiCamera.depth = 1f;          // 高于 Main Camera (depth=-1)
        uiCamera.allowHDR = false;
        uiCamera.allowMSAA = false;
        uiCamera.useOcclusionCulling = false;

        // 不包含 AudioListener（音效监听由 Main Camera 负责）
        AudioListener uiListener = uiCamera.GetComponent<AudioListener>();
        if (uiListener != null)
            Destroy(uiListener);

        // 修正主相机：移除 UI 层，避免重复渲染
        Camera mainCam = Camera.main;
        if (mainCam != null && mainCam != uiCamera)
        {
            mainCam.cullingMask &= ~LayerMask.GetMask("UI");
        }
    }

    private void EnsureCanvasHierarchy()
    {
        if (uiCanvas == null)
        {
            GameObject canvasObject = new GameObject("UICanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.layer = LayerMask.NameToLayer("UI");
            canvasObject.transform.SetParent(transform, false);
            uiCanvas = canvasObject.GetComponent<Canvas>();

            // 使用 ScreenSpaceCamera 模式，由独立 UI Camera 渲染
            uiCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            uiCanvas.worldCamera = uiCamera;
            uiCanvas.planeDistance = 100f;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
        }

        if (hudLayer == null)
        {
            hudLayer = CreateLayerRect("HUDLayer", uiCanvas.transform);
        }

        if (popupLayer == null)
        {
            popupLayer = CreateLayerRect("PopupLayer", uiCanvas.transform);
        }

        if (popupBlocker == null)
        {
            popupBlocker = CreatePopupBlocker(popupLayer);
        }
    }

    private static RectTransform CreateLayerRect(string name, Transform parent)
    {
        GameObject layerObject = new GameObject(name, typeof(RectTransform));
        layerObject.layer = LayerMask.NameToLayer("UI");
        layerObject.transform.SetParent(parent, false);
        RectTransform rect = layerObject.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return rect;
    }

    private static Image CreatePopupBlocker(RectTransform parent)
    {
        GameObject blockerObject = new GameObject("PopupBlocker", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        blockerObject.layer = LayerMask.NameToLayer("UI");
        blockerObject.transform.SetParent(parent, false);
        blockerObject.transform.SetAsFirstSibling();

        RectTransform rect = blockerObject.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Image image = blockerObject.GetComponent<Image>();
        image.color = new Color(0f, 0f, 0f, 0.45f);
        image.raycastTarget = true;
        blockerObject.SetActive(false);
        return image;
    }
}
