# UI 管理系统设计（hotel_unity）

> 与摆放系统并列的 UI 生命周期模块：设计规划 + 当前实现。工程约定与实现状态以 [AGENTS.md](../AGENTS.md) 为唯一权威；本文只维护 UI 侧细节。
> UI 阶段表 / panelId 规划以本文为唯一出处，[TimeLine.md](TimeLine.md) 只保留与排期的对应关系，不重复维护。

---

## 架构概览

```
UIPanelRegistry (SO)      ──►  panelId → UIPanelConfig
UIPanelConfig (SO)        ──►  prefab / layer / cache / pauseGameplay
UIManager (MonoBehaviour) ──►  Show / Close / Refresh / Popup 栈 / 输入模式
UIPanelBase               ──►  OnShow / OnRefresh / OnClose
InputModeVariable (SO)    ──►  输入模式唯一载体
GameInputGate             ──►  玩法层查询 AllowsWorldInput
```

### 主要类与职责

| 类 | 位置 | 职责 |
| :--- | :--- | :--- |
| `UIManager` | `Assets/script/UI/UIManager.cs` | 单例；`ShowPanel<T>` / `Refresh<T>` / `Close` / `CloseAll` / `TryCloseTopPopup`，层级自动创建，输入模式写入 SO |
| `UIPanelConfig` | `Assets/script/UI/Data/UIPanelConfig.cs` | SO，定义 panelId、prefab、layer、cache、pauseGameplay |
| `UIPanelRegistry` | `Assets/script/UI/Data/UIPanelRegistry.cs` | SO 注册表，panelId → Config |
| `InputModeVariable` | `Assets/script/UI/Data/InputModeVariable.cs` | SO，`Value` + `OnValueChanged` + `AllowsWorldInput` |
| `UIPanelBase` | `Assets/script/UI/Core/UIPanelBase.cs` | 面板基类，`OnShow` / `OnRefresh` / `OnClose`、`Arg<T>`、`RequestClose` |
| `UIPanelHandle` | `Assets/script/UI/Core/UIPanelHandle.cs` | 运行时句柄（Instance + View + Config） |
| `GameInputGate` | `Assets/script/UI/GameInputGate.cs` | 静态 `Bind(InputModeVariable)` + `AllowsWorldInput`；不持有 UIManager 引用 |
| `GameInputMode` | `Assets/script/UI/Core/GameInputMode.cs` | World / UIOnly / Blocked |
| `UILayer` | `Assets/script/UI/Core/UILayer.cs` | Background / HUD / Normal / Popup / Top |

### 目录与预制体

```
Assets/script/UI/
├── Core/          UILayer, GameInputMode, UIPanelBase, UIPanelHandle
├── Data/          UIPanelConfig, UIPanelRegistry, InputModeVariable
├── Panels/        HUDPanel / DailyReportPanel / ShopPanel / BuildPanel / MainScreenPanel / RumorBookPanel / QuestPanel
│                  （另有代码搭的 MenuPanel / RoomPanel / LedgerPanel / FactionEventPanel / NightPanel / CodexPanel，见下）
│                  （每个均为 XxxPanelBase + XxxPanel）
├── UIManager.cs
├── GameInputGate.cs
└── UIDemoController.cs   # F1 刷新 HUD / F2 日结 / B 商店 / F3 打烊 / F4 来客 / F5 扩建 / F6 倍速 / F7 日志目录 / F8 重开（开发期）

Assets/Prefabs/UI/         HUDPanel / DailyReportPanel / ShopPanel / BuildPanel / MainScreenPanel / RumorBookPanel / QuestPanel .prefab
Assets/Editor/UI/          UIPanelCodeGenerator.cs（生成器）
Tools/gen_build_ui_prefabs.py  生成 BuildPanel.prefab 并往 HUDPanel.prefab 追加 btn_build（不依赖 Unity）
```

> `UIPanelRuntimeFactory`、`HUDData`、`DailyReportData` 已移除，不再运行时构造 UI。

### Canvas 层级（完整规划）

| UILayer | Sort 意图 | 当前状态 | 典型用途 |
| :--- | :--- | :--- | :--- |
| Background | 0 | 未启用 | 全屏背景、场景内嵌 UI |
| HUD | 50 | **已启用** | 银两、满意度、常驻信息 |
| Normal | 100 | 未启用 | 侧边栏、风闻簿常驻页 |
| Popup | 200 | **已启用** | 日结、商店、招聘弹窗 |
| Top | 300 | 未启用 | Toast、加载遮罩 |

`GetLayerTransform` 目前只对 HUD 返回独立节点，其余层（含 Normal/Background/Top）统一回退到 `popupLayer`，与「第二阶段启用完整 Layer」的计划一致。

---

## 面板生命周期与加载流程

```mermaid
sequenceDiagram
    participant Caller
    participant UIManager
    participant Registry
    participant Panel

    Caller->>UIManager: ShowPanel<T>(args) / Show(panelId, param)
    UIManager->>UIManager: ResolveConfig(panelId)
    alt Registry 存在
        UIManager->>Registry: GetPanel(panelId)
    else
        UIManager->>UIManager: CreateBuiltinConfig(panelId)
    end
    UIManager->>UIManager: activePanels 命中？
    alt 命中
        UIManager->>UIManager: ShowHandle(existing)
    else
        UIManager->>UIManager: CreateHandle(config)
        UIManager->>UIManager: InstantiatePanel(config, parent)
        alt config.prefab != null
            UIManager->>UIManager: Instantiate(prefab)
        else 未配置 Prefab
            UIManager->>UIManager: LogError + 空 RectTransform 占位
        end
        UIManager->>Panel: GetComponent<UIPanelBase> / BindPanelId
        UIManager->>UIManager: ShowHandle(handle)
    end
    UIManager->>Panel: OnShow(param)
    UIManager->>UIManager: RefreshInputMode / RefreshPopupBlocker
    UIManager-->>Caller: 返回 View
```

**关键步骤**：

1. `ResolveConfig`：Registry 优先，否则 `CreateBuiltinConfig` 内置配置（MainScreen / HUD / DailyReport / Shop）。
2. 已存在实例 → 直接 `ShowHandle`（SetActive + OnShow）。
3. 新建：`CreateHandle` → `InstantiatePanel`（**仅 Prefab**）→ 获取 `UIPanelBase` → `BindPanelId`。
4. `ShowHandle`：激活、调用生命周期、入 Popup 栈、切换输入模式、触发 `OnPanelOpened`。
5. `panelId` 由类名推导（`ShopPanel` → `Shop`），参数按位置传入 `object[]`，面板内用 `Arg<T>(args, index)` 解包。

---

## 关闭与缓存策略

- `Close(panelId)`：调用 `OnClose()`；`cacheOnClose == true` → `SetActive(false)` + `IsVisible=false`（保留实例）；否则 `Destroy` 并从 `activePanels` 移除。
- `HUDPanel` 在 `OnShow` 订阅 `PlayerWallet.OnSilverChanged`、`OnClose` 退订，扣款/收入后银两数字实时刷新，不依赖重新 `Refresh`。
- `HUDPanel` 另在 `Update` 里每 0.05s 调 `InnDirector.GetHudState()` 铺「第 N 日 / 满意度 / 当前客人需求 / 耐心条 / 事件提示」；没有 `InnDirector` 时退化为旧的参数刷新（`Refresh<HUDPanel>(silver, satisfaction)` 仍兼容）。UI 只读状态，不回写玩法。
- `HUDPanel` 同一节拍刷新当前区的网格文本「等级｜区名 W×H」（该区满级时后缀「｜该区已满」）与「扩建{区名} N 两」按钮（该区满级置灰写「{区名}已满」），数据来自 `InnExpansion.Instance`（Phase 6 收尾起按当前区、价格按三区累计次数）。点击按钮只调 `InnExpansion.TryExpand()`（按当前区扩），**面板本身不碰网格占用、不改存档**。
- **建造面板（`BuildPanel`，Popup）**：HUD 第二行的「建造」按钮（`btn_build` → `HUDPanel.buildButton`）→ `UIManager.ShowPanel<BuildPanel>()`。面板是预制体实现、两级选择：第 1 级 `tra_typeStep` 列建筑类型（`InnBuildRules.CollectCategories` 按 `FurnitureCategory` 枚举顺序、只列库里有货的分类，`tra_typeGrid` 三列）；点类型切到第 2 级 `tra_itemStep` 列出该类型的具体建筑（`InnBuildRules.CollectItems`），`btn_back` 返回类型页。两级的行都是克隆预制体里的模板节点（`btn_type` / `btn_item`，inactive），代码只填文案、绑点击、切步骤。未解锁行压暗并写 `InnFurnitureInfo.LockText`。点选建筑时只走 `InnBuildRules.Check`（等级 → 预制体 → 银两，与商店同一口径），通过后 `RequestClose()` + `PlacementPreview.StartPlacement`，落位成功才扣银两；面板不碰网格占用也不写存档。`database` / `placementPreview` 留空时回退 `UIManager.furnitureDatabase` / 场景查找。
- **Phase 2–6 增补（三区 / 日阶段 / 设备菜谱）**：`HUDPanel` 在 HUD 层（全屏）顶部居中加代码搭的 `InnZoneTabBar`（三区页签 大堂 / 二楼 / 后院，无预制体，`HUDPanel.Awake` 里 `Attach`，点击走 `InnZoneManager.Switch`，与键盘 `1/2/3` 同一入口）；右下角加模块化的 `InnBusinessBar`（大按钮「开门营业」↔「打烊」，营业中主动打烊先弹确认蒙层、`Esc` = 再等等；调 `InnDirector.ToggleBusiness()` / `RequestCloseEarly()`）；准备态 HUD 行显示 `InnDayForecast` 的今日预估（本镇客流 / 今日变数 / 工钱 / 备料 / 风闻）。`ShopPanel` 与 `BuildPanel` 按当前区过滤（`InnBuildRules.CollectCategories/Items(…, zone)`，底部 `ZoneFilterHint` 提示切区），`PlacementPreview` 校验分区。`MenuPanel` 设备不够的行整行压暗写「需 大灶/蒸笼」（Phase 5）。**没有预制体、整屏代码搭的面板**扩到 5 个：`MenuPanel`（`J`）、`RoomPanel`（`T`）、`LedgerPanel`（`Y`）、`FactionEventPanel`（事件弹窗）、`NightPanel`（夜间行动，`F10` 调试），外加只读的 `CodexPanel`（`I`）—— `UIManager.InstantiatePanel` 的 prefab 为空分支只认这几个 panelId，其余缺 prefab 仍报错。日结面板底部带对街形势与委托进度；`DailyReportPanel` 的数值口径不变。
- **提示条优先级**：`UIToast`（静态事件，`Show` / `ShowWarning`）> `InnDirector` 的导演提示。两者共用一个 `ToastText`，外部提示到期后自动回落到导演提示，全部无内容时淡出。购买失败/扩建失败/读档失败都走 `UIToast.ShowWarning`（橙红），成功走 `Show`。
- 面板实例化后由 `UIFontFallback.Apply` 统一补中文：Unity 内置 Arial（LiberationSans）无中文字形，缺字形时优先加载内置 `Resources/Fonts/NotoSansCJKsc-Regular`（Noto Sans CJK SC，OFL 1.1，随包分发、真机可用），内置字体不可用才退到系统 CJK 字体（仅编辑器/PC）。面板预制体本身仍保留 Arial，因此 Scene 视图里中文可能显示为方块，属预期行为，运行即正常。
- **日结面板的流失明细**：`DailyReportPanel` 除了收支/盈亏/满意度，还显示「今日到店 N · 入住 M · 流失 K」+ 按原因的逐行明细（来自 `InnDayReport.lostBreakdown`，`;` 分隔、面板内换成换行）。参数约定 `ShowPanel<DailyReportPanel>(day, income, expense, satisfaction, lostBreakdown, guests, served, lost)`；只传前四个（旧调试调用）时该行隐藏，不会误显示「无人到店」。
- Popup 关闭后自动 `RemoveFromPopupStack`；`TryCloseTopPopup` 供 Esc 优先关闭栈顶 Popup，`closeOnEscape=false` 的面板（如主界面）会拒绝关闭。

### 不走面板体系的世界空间 UI：客人需求气泡

`GuestBubble`（`Assets/script/GuestBubble.cs`）**刻意不进 `UIManager`**，理由有三：

1. 它属于某个客人而非某个界面 —— 生命周期跟着 `Guest`（客人销毁时 `Dispose`），进面板缓存池反而会留一堆孤儿 Canvas。
2. 位置由世界坐标决定（客人头顶 + billboard 朝相机），不走 `UILayer` 的屏幕空间锚点。
3. 它不参与输入互斥：没有 `GraphicRaycaster`、挂在 Ignore Raycast 层，`InputMode=UIOnly` 时也不需要暂停 —— 它不接收点击。

字号/尺寸常量写在 `GuestBubble` 顶部（`BubbleScale` / `BubbleWidth` / `BubbleHeight` / `NameFontSize` / `NeedFontSize`）。字体走 `UIFontFallback.Resolve()`（同一套内置 Noto CJK 逻辑，运行时 `AddComponent<Text>` 不经过 `Reset`，必须显式赋 `font`）。**后续若要加更多世界空间标签（如家具提示），先把这块抽成通用组件，不要再复制一份 Canvas 创建代码。**

---

## 面板实例化（Prefab 优先）

`UIManager.InstantiatePanel` 只走 Prefab：`config.prefab != null` 时 `Instantiate`；未配置时**不再运行时构造**，改为打 `LogError` 并生成一个空 `RectTransform` 占位（便于在 Inspector 里补齐引用时发现）。所有面板必须由「预制体 + 生成器」产出，见 [AGENTS.md](../AGENTS.md) 第 7 条。

---

## 输入互斥机制

1. Popup 打开且 `pauseGameplay=true` → `UIManager.RefreshInputMode` 置 `InputMode = UIOnly` 并写入 `InputModeVariable.Value`。
2. `GameInputGate.Bind(inputMode)` 在 `UIManager.Awake` 完成；`AllowsWorldInput` 只读 SO，玩法层**不依赖 `UIManager.Instance`**（未绑定时默认允许世界输入）。
3. `FurniturePlacer`、`PlacementPreview`、`CameraController` 在 `!AllowsWorldInput` 时跳过射线/输入处理。
4. Esc 流程：`UIManager.TryCloseTopPopup` → 无 Popup 时才允许摆放取消逻辑。

---

## 事件与扩展点

- `UIManager.OnPanelOpened / OnPanelClosed`：外部可订阅（`InnDirector` 就靠 `OnPanelClosed("DailyReport")` 判断日结关掉、进入次日）。
- `UIPanelBase.RequestClose()`：面板内部请求关闭自身。
- 未来扩展：Addressables 异步加载、转场动画、对象池、多 Layer 完整支持。

---

## 使用示例

```csharp
// 打开日结（panelId 由类名推导，参数为 object[]）
UIManager.ShowPanel<DailyReportPanel>(day, income, expense, satisfaction, lostBreakdown, guests, served, lost);

// 打开商店
UIManager.ShowPanel<ShopPanel>();

// 刷新 HUD
UIManager.Instance.Refresh<HUDPanel>(silver, satisfactionValue);

// 关闭（Close 为实例方法）
UIManager.Instance.Close("DailyReport");

// 查询
if (UIManager.Instance.HasOpenPopup()) { ... }
```

---

## 第一阶段（已实现）

**目标**：HUD + 日结 Popup 的最小可用框架，与摆放/相机输入互斥。

### 已实现能力

- [x] `UIManager`：`ShowPanel<T>` / `Close` / `Refresh<T>` / `CloseAll` / `TryCloseTopPopup`
- [x] `UIPanelConfig` + `UIPanelRegistry`（无 Registry 时使用内置 MainScreen / HUD / DailyReport / Shop 配置）
- [x] `UIPanelBase` 生命周期：`OnShow` / `OnRefresh` / `OnClose`（与生成器产出一致）
- [x] 两层节点：`HUDLayer` + `PopupLayer` + Popup 遮罩（自动创建 Canvas / UI Camera / EventSystem）
- [x] `cacheOnClose`：关闭时 Hide 而非 Destroy
- [x] `GameInputMode` + `InputModeVariable`(SO)：`pauseGameplay=true` 时切 `UIOnly`，玩法层经 `GameInputGate` 感知
- [x] Esc：优先关闭顶层 Popup；无 Popup 时再取消拖拽/预览
- [x] 面板：`HUDPanel`、`DailyReportPanel`、`ShopPanel`、`MainScreenPanel`、`RumorBookPanel`、`QuestPanel`（均由 `Assets/Prefabs/UI/` 下预制体实例化）
- [x] `ShopPanel`：列出家具 → 校验余额 → 关闭 Popup → `PlacementPreview.StartPlacement`（落位成功后由预览扣款）
- [x] `BuildPanel`（预制体）：HUD「建造」→ 建筑类型 → 具体建筑 → 与商店共用的 `InnBuildRules.Check` → `PlacementPreview.StartPlacement`（规则自检见 `Tools/客栈/自检 家具与撤销` 的 `CheckBuildRules`）
- [x] `UIDemoController`：F1 刷新 HUD、F2 打开日结、B 打开商店（演示数据）

### 场景接入

1. 在场景中创建空物体，挂载 `UIManager`（可选挂 `UIDemoController`），为 `mainScreenPrefab` / `hudPrefab` / `dailyReportPrefab` / `shopPrefab` / `rumorBookPrefab` / `inputMode` 赋值。
2. （可选）创建 `UIPanelRegistry` SO，填入各面板的 `UIPanelConfig` 与 Prefab。
3. 运行后先显示主界面，点「开始经营」关闭主界面并打开 HUD；经营系统就绪后调用：

```csharp
UIManager.Instance.Refresh<HUDPanel>(silver, satisfaction);
UIManager.ShowPanel<DailyReportPanel>(day, income, expense, satisfaction);
```

### 面板 ID 与默认配置

无 Registry 时由 `CreateBuiltinConfig` 生成（MainScreen / HUD / DailyReport / Shop / RumorBook / Quest）；`MainScreenPanel` 启动时优先显示，Esc 不可关闭。

| panelId | Layer | pauseGameplay | cacheOnClose | blockInputBelow | 说明 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `MainScreen` | Popup | true | false | true | 启动主界面；点「开始经营」关闭并打开 HUD（Esc 不可关闭） |
| `HUD` | HUD | false | true | false | 常驻信息（第 N 日、日阶段与预估、三区页签、银两、满意度、当前客人需求、耐心条、客栈尺寸 + 床位占用 + 扩建按钮、右下角开门/打烊大按钮、事件提示），与摆放并存 |
| `DailyReport` | Popup | true | true | true | 日结弹窗，挡输入；含当日收支、盈亏、满意度与**流失归因** |
| `Shop` | Popup | true | true | true | 家具商店，挡输入；购买后关闭再进入放置预览 |
| `RumorBook` | Popup | true | true | true | 风闻簿，挡输入；门口小乞丐点击打开，单条翻阅、打开即算读过 |
| `Quest` | Popup | true | true | true | 委托面板，挡输入；`L` 打开，一屏看完 5 条进度 + 对街形势 |

---

## 第二阶段（v0.3–v0.4 预估）

**目标**：完整 Layer + 与摆放/预览深度互斥；商店等高频面板。

> `FurnitureShop` 已以 `ShopPanel` 提前落地，本阶段剩余工作为 Normal 层与手动服务面板。

### 计划扩展

- [ ] 启用 `Background` / `Normal` / `Top` 层节点与 Sort Order 策略（当前 `GetLayerTransform` 仍回退 popupLayer）
- [ ] Popup 栈完善：非栈顶 Close、CloseAllPopup
- [ ] 按面板配置 `cacheOnClose`（低频大面板 Destroy）
- [ ] `ManualServicePanel`（v0.2 手动 fallback UI 正式化）
- [ ] `UIManager.OnPanelOpened/Closed` 订阅方：暂停/恢复日循环
- [ ] EventSystem 与 UI Layer 射线分区（避免点 UI 触发家具射线）

### 新增 panelId（预估）

| panelId | Layer | 首现版本 |
| :--- | :--- | :--- |
| `ManualService` | Popup | v0.2 |
| `RumorBook` | ~~Normal~~ → **Popup（已落地）** | v0.3 |
| `Quest` | Popup | v0.3（第 7 周） |

> `QuestPanel` 的正文是**一整块 Text**，内容全部由 `InnQuestBoard.BuildPanelText()` 拼（带 rich text 配色）：
> 委托条数、进度、奖励都在数据里，行数变化不会挤坏排版，改文案也不用碰预制体。代价是没法做逐行点击——本阶段确实也不需要。
>
> `RumorBook` 原本计划挂 Normal 层（边看边玩），实际先按 Popup 落地：`GetLayerTransform` 目前把 Normal 一并回退到 `popupLayer`，而风闻是"读说明书"，暂停看更专注。**Normal 层的独立节点留给 v0.4 的商店/员工面板**（那时需要"边摆边看报价"才值得拆），届时把 `RumorBook` 一起迁过去即可，面板代码不用改。

---

## 第三阶段（v0.5–v1.0 预估）

**目标**：内容面板增多后的性能与体验。

### 计划扩展

- [ ] Addressables 异步加载（接口与 `ShowPanel` 保持不变）
- [ ] `Top` 层：Toast、`LoadingOverlay`
- [ ] 面板转场（淡入淡出 / 缩放，可选 DOTween）
- [ ] 对象池：高频 Instantiate 的面板（如订单气泡）
- [ ] 设置、夜间阶段、势力/对手情报等大面板 `cacheOnClose=false`
- [ ] 与存档分离：UI 不持久化，仅展示经营数据

### 新增 panelId（预估）

| panelId | Layer | 首现版本 |
| :--- | :--- | :--- |
| `FactionStatus` | HUD/Normal | v0.5 |
| `OpponentIntel` | Popup | v0.5 |
| `NightPhase` | Popup | v1.0 |
| `Settings` | Popup | v1.0 |

---

## 现状与注意事项（2026-12-02 实测）

- **目录**：已统一为 `Assets/script/UI/`，不存在 `Assets/Script/UI/` 重复目录。
- **生成器模式**：`HUDPanel` / `DailyReportPanel` / `ShopPanel` / `MainScreenPanel` / `RumorBookPanel` / `QuestPanel` 均为 Base + 业务类；生命周期统一 `OnShow` / `OnRefresh` / `OnClose`，不存在 `OnOpen` 分歧。
- **单例解耦**：玩法层经 `InputModeVariable`(SO) + `GameInputGate` 查询输入模式；`UIManager.Instance` 仍存在，但仅 UI 内部（`RequestClose`、面板取 `furnitureDatabase` / `furniturePlacer`）使用。
- **MainScreenPanel**：已接入。`CreateBuiltinConfig` 有 Popup 分支（`pauseGameplay=true`、`cacheOnClose=false`、`closeOnEscape=false`），业务类实现「开始经营」→ `UIManager.EnterGame()`。Prefab 已补齐背景/标题/按钮并绑定脚本（此前是空壳且 Canvas scale=0）。
- **层级**：仅 HUD / Popup 两层实际创建，其余层回退到 `popupLayer`。
- **维护**：修改 `UIManager` 或新增面板时同步更新本文档与 [AGENTS.md](../AGENTS.md)。

---

## 设计原则（与 AGENTS.md 一致）

1. **ScriptableObject 只存配置**，打开/关闭逻辑只在 `UIManager` 与 `UIPanelBase` 子类。
2. **`panelId` 稳定**，与 `furnitureId` 同级，改名需迁移说明。
3. **每个 Show 必须有对称 Close**，避免孤儿实例。
4. **经营规则不进 UI**：面板只展示/转发操作，数据由后续 Service 提供。
5. **不改变布局不变式**：UI 模块不直接改网格占用与 `LayoutSaver` 数据。
6. **玩法层不反向依赖 UI 单例**：输入模式一律经 `InputModeVariable` / `GameInputGate`。

---

## 参考

- 工程约定与实现状态：[AGENTS.md](../AGENTS.md)
- 版本排期：[TimeLine.md](TimeLine.md)
- 架构审计（历史快照）：[architecture-analysis.md](architecture-analysis.md)
