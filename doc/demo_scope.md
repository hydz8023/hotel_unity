# Demo 范围（玩法验证版）

> 本文档把"先用最小内容验证玩法"的范围定下来。目标不是做缩水版全游戏，而是用最低成本把《策划案》第 1.3 节的三条设计标准**验活**。验不过就说明方向要改，比做完 14 个系统才发现不好玩便宜一百倍。

---

## 1. 这份 demo 要证明什么

只验证三件事，对应第 1.3 节的三条不可妥协标准：

| 标准 | demo 要证明的 |
| :--- | :--- |
| **经营循环优先** | 玩家能跑通"扩建 / 招待 / 经营 / 赚钱"的循环，且每次游玩主轴都是它 |
| **布置即决策** | 家具摆放产生真实取舍与后果（空间冲突、动线、房间标签匹配），不是纯装饰 |
| **稀缺才有意思** | 银两、地盘、时间始终紧张，决策有代价也有反馈，后期不会通胀到"钱没处花" |

任何不属于这三件事的内容，一律不进 demo。

---

## 2. 必须有的内容

复用已做好的网格摆放 + JSON 存档（v0.1），不碰寻路、不碰员工 AI，全程手动操作。

| 内容 | 为什么必须有 | 验证哪条 |
| :--- | :--- | :--- |
| 一个网格房间 + 已建好的摆放 / 存档 | 布置的舞台，技术已就绪、零风险 | 布置即决策 |
| 3 种客人：普通旅人 / 文人 / 侠客，**需求互相冲突** | 文人要"静修"（屏风 + 离嘈杂），侠客要"兵器"（兵器架）；空间小就逼二选一 | 布置即决策 |
| 手动接待 → 满足需求 → 收钱 → 日结盈亏 | 经营循环本身 | 经营循环优先 |
| 4–5 件"有用"家具：床、屏风、兵器架、灶台、桌椅 | 每件都直接改结果，不是纯好看 | 布置即决策 |
| 极简银两进出：进 = 房费 + 餐饮，出 = 买家具 + 扩建 | 制造"钱怎么花"的决断 | 稀缺才有意思 |
| 客人耐心 + 有限空间 | 没对应房间 / 摆不对，客人直接走、钱没了 | 稀缺才有意思 |
| 清晰反馈：满意度气泡、丢客原因、日结报表 | 让每次取舍的后果看得见 | 循环清晰 |

**关键技术约定**：底层走网格（见策划案 4.4.0），不作自由摆放。

---

## 3. 砍掉的内容（这些是皮 / 后期加料，demo 不验）

一份都别进 demo，进了就又滑回范围爆炸：

- 员工 AI 与寻路（NavMesh）
- 势力好感
- 同业暗战（偷菜谱 / 造谣）
- 菜谱研发
- 风闻系统
- 多房型 / 多层
- 难度滑块
- 节日氛围
- 招聘 UI

---

## 4. 关键的"取舍时刻"要发生在前 3 分钟

demo 成败看一个瞬间：比如第一个文人因为没屏风住得不爽走了，玩家当场意识到——**"我摆的东西真的算数，而且空间不够我啥都摆"**。

这一下戳中，demo 就成了；如果玩家摆了半天发现怎么摆结果都一样，第二条标准就没立住。

---

## 5. 失败信号（开做之前先定死）

没有失败定义的 demo 等于白做。下列任一信号出现，说明玩法假设有问题，回去改：

| 信号 | 表现 | 说明什么 |
| :--- | :--- | :--- |
| **A 布置无后果** | 怎么摆结果都差不多，客人满不满意跟布局没关系 | 第二条没立住，布置系统本身要做重 |
| **B 不稀缺** | 钱要么永远花不完、要么卡死翻不了盘 | 第三条失败，经济没张力 |
| **C 循环不清** | 玩家不知道下一步该干嘛、在玩什么 | 第一条失败，核心循环没讲明白 |
| **D 反向（最阴）** | demo 好玩，但完全不靠布置，纯点按钮收钱就爽 | 核心其实不是"布置"，要重新想主轴 |

D 出现尤其要警惕：你以为的钩子不是真钩子，得重新定位核心。

---

## 6. 起步数值（价格与尺寸已按仿真定值，手感项待实测）

数值真源是 `Assets/Resources/InnConfig.asset` + `Assets/Data/*.asset`，下表只写口径；完整对照见 `doc/demo_tuning.csv`：

| 数值 | 当前值 | rationale |
| :--- | :--- | :--- |
| 起始银两 | 150（默认剧本「破败路边店」；「繁华镇店」90 两 / 声誉 60） | 够「3 张床 75 + 屏风 40」，第 1 天就必须选先买哪条客流线；Phase 6 体检：首日 150 凑不齐 4 床全套（215） |
| 网格大小 | **大堂 7×7、二楼 / 后院各 5×5**（三区独立网格）；按区扩建：每区最多 2 次、每次 X/Z 各 +1（大堂 7→9、二楼 / 后院 5→7），价格 80 起按三区累计次数每次 +40（Phase 6 收尾落地） | 场地小 + 扩建要钱，逼"先摆还是先扩"；空间硬约束从大堂转到二楼 |
| 接待能力 | **一张床每天只接一位客人**（`bedCapacityPerDay = 1`） | 接客上限 = 床数，这是"地"变成代价的唯一来源 |
| 单件家具 | 共 21 件：床 25 / 桌 20 / 椅 20 / 板凳 9 / 柜台 60 / 灶台 40 / 大灶 90 / 蒸笼 70 / 烤炉 100 / 狗窝 45 / 屏风 40 / 兵器架 40 / 刀枪架 70 … | 床是"量"的投入（单价低、靠数量堆），关键件负责解锁哪条客流线；设备（灶/蒸笼/烤炉）决定可做菜档 |
| 满配成本 | 核心套件（8 床 + 屏风 + 兵器架 + 1 椅）**≈ 300 两**（开局自带 7 件免费，折 69 两）；愿望单 + 自带占 大堂 8/25、二楼 19/25、后院 2/25 | Phase 6 仿真（三家对手）：满配日净收入 ≈169 两 → 1.77 天回本，第 4 天补齐（余额 302）；体检保守口径净日均 80 两 → 3.7 天 |
| 本镇客流 | **6–8 位**（对街三家平均分走 2 位，玩家到手约 4–6 位） | 拆出「本镇总需求 / 玩家份额」，声誉才有一席之地 |
| 对街对手 | **三家**：悦来（声誉 70 / +1.2 / 6% / 0.4%）、醉仙楼（55 / +1.8 / 3% / 0.6%）、黑风栈（40 / +2.4 / 9% / 0.5%） | 只争白日客流（夜里另有摸店/反击）；三家并行算份额、串行发额度 |
| 玩家声誉 | 初始 **45**（默认剧本；繁华镇店 60）；接待 +1.5 / 差评 −3 / 闹事 −5 | 长期账，决定份额；与「满意度」（当日情绪）分开 |
| 委托 | 5 条，合计 140 两 + 3 件家具 + 声誉 3 | 一次性奖励，压在一日收入（约 150 两）以下，不抹平「钱稀缺」 |
| 房费 / 餐饮 | 房费基准 15、餐饮 8 | 床有限，单人单价必须撑起 2 天回本 |
| 扩建 | 80 起、每次 +40，**每次客流 +2** | 只给格子时扩建是纯负收益；加客流后首扩约 1.5 天回本 |
| 客人耐心 | 没有对应标签房就走、扣钱 | 把"没布置对"直接变成丢收入 |
| 单局长度 | 1 个"天" ≈ 3 分钟（1×），连跑 2–3 天看曲线 | 够短能快速重开试不同摆法 |

> 上表数值由 `Tools/playtest_sim.py` 复核（500 次采样），结论见 [playtest_sim.md](playtest_sim.md)。加入床位上限后 **A/B/C/D 四个信号首次全部通过**：满配占 23/25 格（92%），第 4 天才买齐，扩建首扩 1.4 天回本但必须与买床同步。第 11/12 周又补了两个模式：**菜谱**（净餐饮默认三道 +74 两/日、加一道红烧肉 +75、全贵菜 +74 —— 边际收益最高的是「多加一道中档菜」）与**客房标签**（全通铺雇掌柜净亏、摆对 6 间标签房净 +18 两/日）。
>
> 第 7 周加入对街分流后重跑，四个信号仍然通过：玩家到手客流与改动前持平（6–7 位），多出来的是「份额由声誉决定」这条可解释性 —— 日结与委托面板都会写明今天被分走几位、声誉差多少。

---

## 7. 建议流程

1. **纸上先跑**：写代码前，用纸或白板把"客人来 → 摆错房 → 走人 → 亏钱 → 下次调整"这一圈跑两遍，确认逻辑自洽。纸上改一天，build 里改一个月。
2. **只做第 2 节的内容**，严格排除第 3 节。
3. **开做前贴出第 5 节的失败信号**，playtest 时逐条对照。
4. 验活三条标准后，再回头决定下一个系统做什么（大概率回到策划案的阶段规划）。

---

## 8. 程序实施方案（架构映射）

> 目标：把第 2 节的玩法用最小代码量落到现有 `Assets/script/` 架构上。
> 设计约束（来自 `AGENTS.md`）：SO 只存数据、MonoBehaviour 单一职责、复用既有摆放链路、UI 面板不碰网格/存档、UI 与摆放输入互斥。
> 架构审计见 `doc/architecture-analysis.md`（历史快照），当前状态以 [AGENTS.md](../AGENTS.md)「当前实现状态」为准。

> **实施进度（2026-12-02 实测）**：Phase 0 前置修复**已完成**；商店购买（校验余额）→ 关闭 Popup → `PlacementPreview.StartPlacement` → 落位成功后 `PlayerWallet.TrySpend` 扣银两的链路已通（`ShopPanel` 已落地）。起始银两已对齐 150。
> **Phase 1 已完成**：`FurnitureTag` / `GuestData` / `InnConfig` / `NeedMatcher`（纯逻辑）已建，`FurnitureData` 加 `providesTags`，家具库补齐床/兵器架/灶台。
> **Phase 2 / Phase 3 已完成**：`Guest` / `InnDirector` 已落地并接入 HUD / 日结；场景新增 `InnDirector`、`InnExpansion` 对象，开局等 HUD 打开后才营业。扩建按钮在 HUD 左上（`扩建 80 两`，每扩一次涨 40，最多 4 次；Phase 6 收尾起按区扩建：每区最多 2 次，价格按三区累计次数涨），余额不足/满级都有 `UIToast` 提示。
> **银两真源（已定案）**：按代码实际，采用 `PlayerWallet` 单例（`Assets/script/PlayerWallet.cs`）。本节所有经济读写统一走它。

### 8.1 复用清单（v0.1 已有，尽量零改动）

| 已有模块 | 在 demo 里的角色 | 是否要改 |
| :--- | :--- | :--- |
| `GridSystem` | 网格吸附/占用；`entryCell` + `WorldToCell` / `GetDistanceToEntry` / `Expand` | 已改（扩建时左下角世界位置不变，已放家具不位移） |
| `FurniturePlacer` | 拖拽/落位/删除 + 触发存档；`AddFurniture` 返回 bool 供预览判定扣款；`PlacedObjects` 只读视图供需求判定 | 已改（旋转 footprint 已修） |
| `PlacementPreview` | 购买预览 → 落位入口 | 不改（注入引用已落地） |
| `FurnitureDatabase` | 按 id/category 查家具；demo 直接用 | 不改 |
| `LayoutSaver` / `InnLayoutData` | 布局 JSON 存档；demo 复用 | 不改 |
| `UIManager` / `UIPanelBase` / `HUDPanel` / `DailyReportPanel` | HUD 显银两/需求/耐心、日结报表 | 小幅改 |
| `GameInputGate` / `GameInputMode` | Popup 打开时暂停世界输入 | 已改为经 `InputModeVariable`(SO) 绑定 |
| `PlayerWallet`（单例） | **银两唯一真源**：`Silver` / `TrySpend` / `Add` / `OnSilverChanged`；落位扣款、客人收入、扩建、HUD 显示都走它 | 已对齐起始银两 150；`HUDPanel` 已订阅 `OnSilverChanged` 实时刷新 |
| `ShopPanel` | 家具列表 → 校验余额 → 关闭 Popup → 进入放置预览（落位成功后由预览扣款） | 已落地，可直接复用 |

### 8.2 必须新增的模块

**数据层（纯 SO / 可序列化）**
- ✅ `FurnitureTag`（玩法标签枚举，与分类枚举 `FurnitureCategory` 语义独立、互不可替代；`ShopPanel` 当前不使用 `category`，保留该字段）：`Lodging`(床/住宿)、`Quiet`(屏风→静修)、`Weapon`(兵器架→兵器)、`Kitchen`(灶台)、`Dining`(桌椅)。`FurnitureData` 已加 `List<FurnitureTag> providesTags`（只新增字段，未重命名既有字段）。
- ✅ `GuestData : ScriptableObject`：`guestTypeId`、`displayName`、`roomFeeMultiplier`、`wantsMeal`、`requiredTag`、`minDistanceToEntry`、`requirementHint`、`patienceSeconds`、`failBehavior` + 失败惩罚字段。约定：**所有客人都需要床**，`requiredTag = Lodging` 即"通衢"（只要求床）；文人/侠客在床之外另需 `Quiet`(且距入口 ≥ `minDistanceToEntry`) / `Weapon`。
- **银两真源（已定案）**：复用 `PlayerWallet` 单例。银两是运行时可变状态，按「SO 只存配置」原则由 MonoBehaviour 承载。收入走 `PlayerWallet.Instance.Add(amount)`，支出走 `TrySpend(amount)`（返回 false 即余额不足，且只在家具落位成功后发生），HUD 订阅 `OnSilverChanged`。**银两不持久化**（demo 单局内有效，符合 ui-system.md「UI 不持久化」）。
- ✅ `InnConfig : ScriptableObject`：房费基准、餐饮单价、扩建成本、网格尺寸与扩建步长、每日客流区间与到达间隔、静修距离，均取自 `doc/demo_tuning.csv`，playtest 只改 SO 不改代码。

**运行时（MonoBehaviour，单一职责）**
- ✅ `NeedMatcher`（纯静态、无 Unity 依赖）：入参是 `IReadOnlyList<PlacedFurnitureInfo>`（每件家具的标签数组 + 到入口曼哈顿距离）。`Matches` 判定需求、`CalculateIncome` 算房费+餐饮、`DescribeMissing` 返回"没有床/缺少屏风/屏风离入口太近"用于 HUD 浮字。
  - 自检：项目未引入 `com.unity.test-framework`，改用 Editor 菜单 **Tools/客栈/自检 NeedMatcher**，覆盖通衢/静修边界/兵器/无床/餐饮收入/缺失文案共 17 条断言。
- ✅ `Guest : MonoBehaviour`（已落地）：持 `GuestData`；走到门口后开始耐心倒计时，每 0.4s 向 `InnDirector` 问一次"当前布置是否满足"（允许玩家临时补家具救回客人）；满足→`InnDirector.OnGuestServed` → `PlayerWallet.Add(收入)`、变绿上浮并离场；不满足且耐心耗尽→按 `failBehavior` 扣钱/差评/闹事，变灰下沉离场。运行时用胶囊+球拼占位小人，放在 Ignore Raycast 层避免挡家具拾取。
- ✅ `InnDirector : MonoBehaviour`（已落地）：日循环状态机（按 `InnConfig` 错峰生成客人 → 逐个评估 → 日终 `DailyReportPanel` → 次日）。维护当日收入/支出/满意度；支出用 `PlayerWallet.OnSilverChanged` 的负向差值统计（买家具、扩建、罚款都自动计入）；对 Guest 暴露 `IsSatisfied` / `CalculateIncome` / `DescribeMissing` / `OnGuestServed` / `OnGuestLeft`；对 HUD 暴露 `GetHudState()`。`config` / `guestPool` 留空时从 `Resources` 加载，再退回内置默认值（与 tuning 一致）。

**UI**
- ✅ `HUDPanel` 已扩展：银两（`OnSilverChanged` 实时）+ 第 N 日 + 满意度 + 当前客人（`名称｜需求｜缺什么｜耐心 Ns`）+ 耐心条（颜色随剩余时间由绿转红）+ 事件提示条（入住/丢客原因，5–6s 淡出）。数据来自 `InnDirector.GetHudState()`，每 0.05s 拉一次；无 `InnDirector` 时回退旧的参数刷新（F1 仍可用）。
- `DailyReportPanel` 复用（已有），按当前 API 调用 `UIManager.ShowPanel<DailyReportPanel>(day, income, expense, satisfaction)`；参数是 `object[]`，面板内 `Arg<T>` 解包（`HUDData` / `DailyReportData` 已移除）。
- 购买入口：`ShopPanel` 已实现「列表 → 校验余额 → 关闭 Popup → `PlacementPreview.StartPlacement` → 落位成功后 `PlayerWallet.TrySpend`」，余额不足时面板内显示「还差 N」并同步弹 `UIToast`。
- ✅ 扩建入口：`InnExpansion`（单例，场景独立对象）持有 `GridSystem` + `InnConfig`。HUD 左上「扩建」按钮 → `TryExpand()` → 校验次数上限 → 校验余额 → `TrySpend` 成功后 `GridSystem.Expand(+1,+1)` → 立即存档。价格每扩一次 +`expandCostGrowth`(40)，次数上限 `expandMaxTimes`(2)（Phase 6 收尾起按区扩建：每区最多 2 次、每次 +1 格，价格按三区累计次数涨），大堂 7×7 → 9×9、二楼 / 后院 5×5 → 7×7。网格左下角世界坐标不变，已放家具与入口格不迁移。**每次扩建额外给当日客流 +2**（`expandGuestBonus`），否则扩建只给格子、纯负收益。
- ✅ 跨面板提示：`UIToast`（静态事件，非 MonoBehaviour），HUD 订阅后由 `ToastText` 统一显示，**外部提示优先于 `InnDirector` 的导演提示**，警告用橙红色。购买/扩建/读档都走这一条。

### 8.3 前置修复（Phase 0，已完成）

> 状态以 [AGENTS.md](../AGENTS.md)「当前实现状态」为准；原始问题清单见 [architecture-analysis.md](architecture-analysis.md)（历史快照）。

1. **旋转 footprint**：已修并收敛。朝向换算统一在 `GridSystem.GetFootprint(baseSize, rotationY)`（90°/270° 交换长宽），`FurniturePlacer` 与 `PlacementPreview` 共用同一口径。
2. **占用态 NRE**：已修。`GridSystem.EnsureGrid()` 惰性初始化，`IsPositionAvailable` / `RebuildOccupancy` 调用前均确保数组存在。
3. **占用表维护方式**：已收敛。`FurniturePlacer.placedFurnitures` 是唯一真源，`occupiedGrid` 只在增删改后由 `RebuildGridOccupancy()` 整表重建；拖动期间占用表不动，校验时把家具自己原格子视作空闲。自检菜单 **Tools/客栈/自检 占用表**。
4. **隐藏依赖 / 单例耦合**：已处理。`PlacementPreview` 改 `[SerializeField]` 注入（保留旧场景兼容回退）；`GameInputGate` 由 `UIManager.Awake` 绑定 `InputModeVariable`(SO)，玩法层不再反向依赖 `UIManager.Instance`。

Phase 0 已不再是阻塞项，银两口径已定案，可直接进入 Phase 1。

### 8.4 一次"接待→收钱"的执行链路

1. **先分账再生成**：`StartDay` 摇出「本镇客流」（`guestsPerDayMin/Max` + 扩建加成），`InnRival.TakeGuests` 按声誉差分走一部分（至少留 1 位），剩下的才进生成队列。所以「被对街抢客」不是客人来了又走，而是根本没来 —— 日结与 toast 都会写明分走几位。
2. 客人按 `InnConfig` 错峰生成，`Guest` 带 `GuestData` 从入口外侧走进来，到位后开始耐心倒计时，头顶冒出需求气泡（「文人 · 正派 / 缺屏风」）。
3. `Guest` 每 0.4s 调 `InnDirector.TryServeGuest(guest, out income)` —— **判需求 + 抢铺位 + 结算**在一次调用里完成：内部收集 `FurniturePlacer.PlacedObjects` 的 `providesTags` + 各家具到 `entryCell` 的曼哈顿距离（0.25s 缓存），先过 `InnRoomLayout.Plan`（房间标签 + 掌柜是否在岗），再向 `InnRoomLedger` 要那间房（一间房每天只接一位客人）。
4. 两关都过：算收入（`房费基准×multiplier` + 餐饮 if 灶台&桌椅）→ `PlayerWallet.Instance.Add(收入)`（触发 `OnSilverChanged` → HUD 实时刷新）+ 满意度 +3；气泡变绿显示「入住 +N」，客人上浮消失。只差床位时气泡变橙显示「床位已满」，玩家当场就知道该加床而不是再买屏风。
5. 不满足且耐心耗尽：按 `failBehavior` 差评/扣钱/闹事；客人冒一句抱怨再走（`InnDialogue` 按客型与「是否没床」挑，`GuestData.complaintLine` 只在没写台词时兜底），HUD 提示「XX 走了：缺少屏风（扣 10 银两）」。
6. 日终（当日客人全部结束）：先让 `InnQuestBoard.ProcessDaySettled(盈利, 声誉)` 推进「日盈利 / 声誉」类委托并发奖，再汇总 → `UIManager.ShowPanel<DailyReportPanel>(day, income, expense, satisfaction, 流失归因, 到店, 入住, 流失, 对街形势行)`；关闭报表（Esc 或按钮）→ `OnPanelClosed` 回调 → 次日。Popup 打开时 `InputMode=UIOnly` 写入 `InputModeVariable`，世界输入经 `GameInputGate` 暂停（已有机制）。

> 第 3 步让"摆错/没摆"直接变成"收不到钱"，落地第 1.3 节第二条；第 4 步让银两流动可见，落地第三条；**气泡**让"哪个客人要什么、我缺哪一件"不用读 HUD 也能看出来 —— 这是第 4 节「前 3 分钟看懂取舍」的前提。

### 8.5 实现顺序（带可验证里程碑）

- **Phase 0 — 前置修复（已完成）**：旋转 footprint、占用 NRE、`PlacementPreview` 注入引用、`GameInputGate` SO 解耦均已落地。里程碑已达成：现有摆放/存档行为不变，旋转后占用正确、空场景不崩。
- **Phase 1 — 数据 + 标签匹配（纯逻辑）（已完成）**：`FurnitureTag`、`FurnitureData.providesTags`、`GuestData`、`InnConfig`、`NeedMatcher` 已落地，Editor 菜单自检 17 条断言覆盖文人静修距离边界。里程碑已达成：判定逻辑与场景解耦，可独立验证。
- **Phase 2 — 客人 + 日循环（已完成）**：`Guest` / `InnDirector` 接入 HUD / `DailyReport`；收入写 `PlayerWallet.Add`、`entryCell` 距离判定生效。里程碑已达成：跑通一天，文人因无屏风离场扣钱可见。调试快捷键：`F3` 立刻打烊出报表、`F4` 立刻来客。
- **Phase 3 — 经济闭合（已完成）**：购买扣款由 `PlacementPreview` 在 `AddFurniture` 返回 true 后 `TrySpend` 完成，`ShopPanel` 只校验余额；扩建按钮（`InnExpansion`）与余额不足反馈（`UIToast` + 商店「还差 N」）已落地。网格尺寸随布局存档（`InnLayoutData.gridWidth/gridHeight`，版本升到 2），扩建后重开仍在。里程碑已达成：前 3 分钟被迫"先摆还是先扩"；信号 A/B/C 开始可观测。调试快捷键：`F5` 直接扩建一次。
- **Phase 4 — Playtest（工具已就绪，模型仿真已出结论，待实测手感）**：新增 `InnPlaytestLog`（每日自动落 `playtest_log.csv`，含到店/入住/流失、收支、`layoutSignature`、丢客归因、当日耗时）、`InnDirector.RestartSession()`（`F8` 不退出运行换摆法重开）、时间倍速（`F6` 1×/2×/4×）、菜单 **Tools/客栈/经济速率体检**（跑之前先算「日收入 vs 家具总价」量级）。操作步骤与判定表见 [playtest.md](playtest.md)；**数值仿真结论见 [playtest_sim.md](playtest_sim.md)**：加入床位上限并重新配平后，A（布置算数）/B（钱稀缺）/C（空间代价）/D（扩建有意义）**首次全部通过**。
- **Phase 5 — 江湖客人（已完成，对应 TimeLine v0.3 第 5 周）**：`GuestFaction`（无门派/正派/邪派/朝廷/商帮）+ `GuestData.faction` 与 `complaintLine`；`GuestBubble` 让每位等待中的客人头顶直接显示「名字 · 势力 / 缺什么」，三种状态分别上色（绿=可入住、红=缺家具、橙=床位已满），缺需求离场时改成一句江湖味的抱怨。势力在本阶段**只做展示**，好感度联动留到 v0.5。里程碑已达成：不用读 HUD 也能看出「谁在等、我缺哪一件、该加床还是加家具」。
- **Phase 6 — 风闻与小乞丐（已完成，对应 TimeLine v0.3 第 6 周）**：`RumorCatalog`（10 条指南文案，每条只讲一条**已实现**规则，并说清"所以该怎么摆/怎么花"）+ `RumorBook`（已读状态存 `PlayerPrefs`，跨局保留，F8 重开不清）+ `RumorBookPanel`（单条翻阅、打开即算读过、首尾置灰）+ `RumorBeggar`（场景新增对象，运行时自建身体/碰撞体/头顶气泡，气泡上带「新到 N 条」角标，点击开簿）。里程碑已达成：新玩家不用问人，点门口那小乞丐就能知道「一张床只接一位客」「文人屏风要离门四格」这类硬规则。

- **Phase 7 — 对街对手与基础委托（已完成，对应 TimeLine v0.3 第 7 周）**：`InnRival`（悦来客栈，只争白日客流；份额 = `clamp(6% + 声誉差 × 0.4%, 2%, 40%)`，小数进 carry 池跨天累积）+ `InnReputation`（初始 50，接待 +1.5 / 差评 −3 / 闹事 −5）+ `InnQuestLog` / `InnQuestCatalog`（5 条委托，奖励 140 两 + 3 件家具 + 声誉 3）+ `InnQuestBoard`（发奖、待领家具按 `G` 进入免费放置）+ `QuestPanel`（`L` 打开，一屏看完进度、奖励与对街形势）。客流口径拆成「本镇 6–8 位 → 对街按声誉分走 0–1 位 → 玩家到手 6–7 位」，与改动前难度持平但多了一层可解释性。里程碑已达成：日结直接写「对街悦来客栈分走 1/7 位（声誉 52 vs 76）」，玩家第一次能看见「客流被对街抢走一成」。

- **Phase 8 — 声音与台词（已完成，对应 TimeLine v0.3 第 8 周）**：`InnSfxSynth` 运行时合成 5 个音效（铜钱 / 门轴 / 扫兴 / 铃声 / 更鼓）+ 16 秒五声循环 BGM，`InnAudio` 自举播放（6 路音效池、`M` 静音存 PlayerPrefs、音量读 `InnConfig`），**`Assets` 里没有任何音频文件**。台词从「每人一句」改成 `InnDialogue` 的池子（每客型 4 句抱怨 + 1 句没床位 + 2–3 句招呼），客人站定先打招呼 1.4s 再报需求，乞丐按未读条数招呼。联合测试按 500 次复跑，五轮表格与 A/B/C/D 结论与 Phase 7 完全一致。里程碑已达成：日结不只有数字，还有关门那声更鼓；客人不再是「走到门口就报缺什么」的提示牌。

- **Phase 9 — 店小二与寻路（已完成，对应 TimeLine v0.4 第 9 周）**：`InnWaiter` 自举 + `NavMeshAgent` 从 `InnDirector.ReadyGuests` 挑最近一位走过去，调 `TryServeGuest(guest, InnServeSource.Waiter, out income)`；**跑堂里没有一行需求判定**，来源只影响小费与日结计数。寻路走**预烘焙 + `NavMeshObstacle` 挖洞**（原计划的「家具变更后动态烘焙」不采用：地面永不变形、家具在动、工程未装 `com.unity.ai.navigation`，理由见 [nav-and-staff.md](nav-and-staff.md)）。客人新增 `Ready` 状态：需求满足后等人接，没跑堂则当场自助（等同 v0.2）、有跑堂来不了则 6 秒兜底，期间耐心照常下降 —— 所以「门口被堵死」有真实代价。体力 100/接待 −20，见底去最近的椅子歇脚。里程碑已达成：雇跑堂后自动迎客（`H` 键可切换对比），堵路时能从「客人改走自助、拿不到小费」看出来。

- **Phase 10 — 家具功能与商店（已完成，对应 TimeLine v0.4 第 10 周）**：家具从「有/没有的标签」升级成「有数值的功能件」—— `FurnitureData` 加 `diningSeats`（餐位）/ `roomFeeBonus`（房费加成，取全场最好的床）/ `mealBonus`（备料，累加后封顶），`NeedMatcher.MealValue` 把餐位换成单人餐费（每 3 席 +1 两、封顶 +4，备料另加、封顶 +3）。于是「买桌椅就有餐饮收入提升」第一次成立：起步 5 席 → 9 两/人，摆到 18 席 + 橱柜 → 14 两/人，8 位客人日收入 230 → 270（见 [playtest_sim.md](playtest_sim.md) 第 10 周对照）。商店 `ShopPanel` 加 6 个分类页签（全部/桌椅/床铺/厨房/陈设/器物）与每行两排文字（名字+分类 / 功能说明，数值优先）；页签搭在 `ScrollRect` 顶部并把 Viewport 顶边收进来 —— **页签不能放进 Content**，否则翻两行就滚走了。家具扩到 **17 种**（新增方桌/长凳/雕花床/刀枪架/大灶/橱柜/货架/地毯）。新增 `Ctrl+Z`/`Ctrl+Y` 撤销重做：`LayoutHistory` 用**快照对 + 银两增量**而不是逆操作，购买记 `-price`、撤销自动退钱、重做先查余额。旋转打磨：`GridSystem.ClampToGrid` 把吸附点夹进网格内，贴墙的长条家具转 90° 不再「原地变红但看不出为什么」。里程碑已达成：买桌椅直接看到日收入变化，且两段加成各自封顶，床位仍是接客上限。

- **Phase 11 — 菜谱与食材（已完成，对应 TimeLine v0.4 第 11 周）**：餐饮从「每人固定餐费」升级成「**今天卖哪几道菜**」。`IngredientInfo` 给 4 种食材（米/菜/肉/酒）单价与每日到货量，`RecipeCatalog` 给 6 道菜（白粥 6 两 6 秒 … 花雕鸡 15 两 16 秒，每道菜有食材配方与偏爱客群），`InnMenu` 管在售 **3–5 道**（`MinServed` 是硬下限：菜单清空等于把餐饮玩法关掉），`InnInventory` 管库存（上限 = 24 + 橱柜数 × 8），`InnKitchen` 管**串行订单队列**（一次只做一道，按菜谱秒数推进）。于是「决定卖哪几道菜」第一次成立：6 道只能上 5 道，卖花雕鸡就得先囤肉和酒，贵菜每单多 7–9 两但成本与出菜时间也更高。收入口径同步改成「**房费入住当场收、饭钱出锅才入账**」：客人只点「在售且料够」的菜，缺料时人照样住下但没有饭钱、满意度 −3，日结写「缺料 N 位」。雇厨子（`C`）厨房自动出菜（1.6 倍 + 每多一口灶 +0.15），没厨子按 `K` 自己做；打烊时 `FlushKitchenBeforeReport()` 强制清算剩余订单，不漏已入住客人的饭钱。`J` 开 `MenuPanel`（**唯一没有预制体的面板**，整屏代码搭）配菜 + 采买。里程碑已达成：开局 3 道便宜菜能跑通，想提收入必须换菜单 + 补货。

- **Phase 12 — 客房标签（已完成，对应 TimeLine v0.4 第 12 周）**：住宿从「有床就行」升级成「**这间房卖什么**」。房间不是画出来的，而是**按距离聚类**：一张床 + 周围 2 格内的家具算一间房（`InnRoomLayout.Build`），家具归给最近的那张床，超过半径就归大堂 —— 同一套网格既能摆大堂也能隔客房，玩家不用学额外操作。每间房按**家具组合**检测候选标签：**静修**（屏风 + 床离入口 ≥4 + 房内无桌椅）、**兵器**（兵器架 + 地毯）、**雅室**（花瓶 + 雕花床），房型分**通铺**（木床）与**地字房**（雕花床）。玩家在 `T` 面板**挂牌**决定对外卖哪个标签（单候选自动挂、多候选必须手选，一间房不能同时卖静修和兵器）。分房只走 `InnRoomLayout.Plan` 一个入口：客人不挑就优先给没挂牌的房；有愿望且有空着的对应房 → 匹配；**雇掌柜（`P`）才精挑**，标签房收 4 两溢价并加满意度，没有对应房就不将就（客人走、日结归因「没有静修房」）；**没掌柜先到先住**，住不合心意扣 5 满意度、拿不到溢价。于是「同尺寸房间的差异化布置」第一次成立：同样的 5×5，摆屏风卖给文人、摆兵器架+地毯卖给侠客、摆花瓶+雕花床卖给商贾（新增第 4 类客人）。挂牌随 `InnLayoutData.rooms`（version 3）落盘，床一移动 key 就变、旧挂牌自动作废。里程碑已达成：文人住静修房满意度 +2、房费 +4；摆错家具的惩罚是明确的（有掌柜直接丢客，没掌柜掉满意度）。

> v0.3 全部四周（第 5–8 周）已完成，标签包 `v0.3` 与更新说明见 [release_v0.3.md](release_v0.3.md)。v0.4 全部五周（第 9–13 周：店小二 + 预烘焙寻路、家具功能与商店、菜谱与食材、客房标签、经济与升级）已完成，v0.4 版本里程碑「布置即玩法」达成。下一段按 [TimeLine.md](TimeLine.md) 推进 v0.5 第 14 周（势力好感）。

### 8.5.1 场景外观（2026-12-03）

原来 `StartScene` 只有一块 20×20 的草地平面，看不出是客栈。现在整座建筑**静态烘焙在环境预制体 `Assets/Prefabs/Environments/InnEnvironment_Default.prefab` 的 `Shell` 下**（打开预制体就能看见，不用按 Play；运行时由 `InnEnvironmentManager` 进入游戏后实例化），几何仍由一张零件表算出：

- `InnShellLayout.cs` 出**纯几何表**（当时 156 件 / 5×5；Phase 6 收尾起默认按大堂 7×7 烘 178 件，`bake_inn_shell_environment.py --grid 7 7` 已是默认）：木地板、0.36 米石台基、立柱 + 檐枋、背面实墙、单坡青瓦顶（含屋脊、封檐板、瓦当、椽）、堂号匾额「清风客栈」、门口两只红灯笼（带暖光灯）、酒旗、酒坛水缸柴堆、石板路与台阶、一圈白墙灰瓦的院墙。
- **面向相机的 -X/-Z 两面故意不砌高墙**：相机俯角约 31°，2.3 米墙会遮住身后 3.8 米地面，5×5 的屋子就看不见了。实墙、屋顶、匾额全放在 +X/+Z 背面。
- **入口开在 (-X,-Z) 角**：客人出生点固定在 `entry + (-1,0,-1)×1.2`，走对角线进屋，门开在墙中间会让人从墙里穿过去（寻路网预先烘焙，加墙不改路径）。
- 建筑随扩建自动重建（大堂 7×7 → 9×9、二楼 / 后院 5×5 → 7×7，`Update` 里比较 `gridSize`），院前杂物、台阶、石板路都按「相对入口角」算，不会在扩建后跑到墙中间。
- 地面平面换成夯土色 `Assets/Materials/Inn/Ground.mat`；新增青瓦材质 `Assets/Materials/Furniture/tile.mat`。
- 预览：`Tools/preview_inn_shell.py` 读零件表画等距图（相机参数照抄 `Main Camera`），调比例不用开 Unity。

### 8.6 文件清单（预估）

**新增（Phase 13 经济与升级，2026-12-06）**
- `Assets/script/InnRank.cs`（4 档等级表：`InnRankInfo` + `Of/Clamp/Label/IsMax/Next/CanUpgrade/RequirementText`，纯 C#）
- `Assets/script/InnBank.cs`（钱庄账本：`Principal/InterestDue/Available/TryBorrow/Repay/RollInterest`，不碰钱包）
- `Assets/script/UI/Panels/LedgerPanel/LedgerPanel.cs`（**代码搭建，无预制体**：上半等级 + 升级按钮，下半钱庄借还）
- `Assets/Editor/InnEconomySelfTest.cs`（菜单 **Tools/客栈/自检 经济与升级**，71 条断言）
- `FurnitureData.requiredRank`（家具解锁等级），`bed_02/table_02/cabinet_01/shelf_01` = 2 级、`stove_02/weapon_rack_02/lantern_01` = 3 级、`counter_01` = 4 级
- `InnLayoutData.innRank`（version 4）；`FurniturePlacer` 存档写入、读档恢复（旧档兜到 1 级）
- `InnConfig`：`loanDailyRate` / `loanStep`
- `InnDayReport`：`innRank` / `loanPrincipal` / `loanInterest` / `loanRolled`（**不进 CSV**）；`InnHudState`：`innRank` / `rankName` / `loanPrincipal`
- `InnDirector`：`Rank` / `Bank` / `TryUpgradeRank` / `TryBorrow` / `TryRepay` / `SetRankFromSave`，`StartDay` 加等级客流、`TryServeGuest` 加等级房费、`EndDay` 结息
- `ShopPanel`：未达等级的行变暗 + 右侧写「需 N 级」，标题行显示当前等级
- `HUDPanel`：左上改「小店 Lv2｜大堂 7×7」（按当前区显示区名与尺寸），有欠款时多一段「｜欠 200」
- 顺手修：`Button` 默认 ColorTint 会覆盖 `targetGraphic` 颜色 → 商店行与客房行改 `Transition.None`

**新增（Phase 12 客房标签，2026-12-05）**
- `Assets/script/InnRoomTag.cs`（`RoomTag` 位标志 + `RoomType` + `RoomTagInfo`：显示名 / 达成条件 / 客人愿望文案）
- `Assets/script/InnRoomLayout.cs`（房间聚类 + 标签检测 + 分房 `Plan`，纯 C#）
- `Assets/script/InnRoomBook.cs`（挂牌表，key = 床的格坐标；`Set/Prune/Export/Import`）
- `Assets/script/InnRoomLedger.cs`（客房账本：按房间下标记占用，取代旧的 `BedLedger`）
- `Assets/script/InnSteward.cs`（掌柜自举：`P` 雇/解雇、`T` 开客房面板；不判需求）
- `Assets/script/UI/Panels/RoomPanel/RoomPanel.cs`（**代码搭建，无预制体**：每间房一行 + 点行循环挂牌 + 雇掌柜）
- `Assets/Editor/InnRoomSelfTest.cs`（菜单 **Tools/客栈/自检 客房与挂牌**，85 条断言）
- `Assets/Resources/Guests/guest_merchant.asset`（第 4 类客人「商贾」，要雅室，房费 ×1.5）
- `FurnitureTag` 追加 `Rug / Decor / Deluxe`（地毯 / 花瓶 / 雕花床），`rug_01`、`vase_01`、`bed_02` 资产同步
- `PlacedFurnitureInfo` 追加占地格（`gridX/gridZ/sizeX/sizeZ`），`InnDirector.GetSnapshot` 顺手重建 `rooms` 与账本
- `InnLayoutData.rooms` + `RoomRecord`（version 3）；`FurniturePlacer` 存档写入、读档恢复
- `InnConfig`：`roomTagFeeBonus` / `roomTagMatchGain` / `roomTagMismatchPenalty` / `stewardOnDutyAtStart`
- `InnDayReport`：`roomsTagged` / `roomTagMatched` / `roomTagMissed` / `roomTagPremium` / `stewardOnDuty`（**不进 CSV**）
- `HUDPanel`：「客房 N/M（挂 K）」「掌柜 在」

**新增（Phase 11 菜谱与食材，2026-12-05）**
- `Assets/script/InnIngredients.cs`（4 种食材 + `IngredientInfo`：显示名 / 单价 / 每日到货量，纯静态）
- `Assets/script/RecipeCatalog.cs`（6 道菜的唯一真源：菜价 / 烹饪秒数 / 偏爱客群 / 食材配方；`DefaultServedIds` = 开局 3 道）
- `Assets/script/InnInventory.cs`（库存：报价 `RestockCost` / 到货 `RestockDaily` / 采买 `Buy` / **先校验再扣料**的 `TryConsume`；上限 = 24 + 橱柜 × 8）
- `Assets/script/InnMenu.cs`（在售 3–5 道硬边界、`Toggle` 带拒绝原因、`PickFor(faction, canCook, rng)` 客群权重 ×3）
- `Assets/script/InnKitchen.cs`（串行订单队列：`Tick` 只推进队首、`CompleteFront` 手动出菜、`DrainAll` 打烊清算）
- `Assets/script/InnCook.cs`（自举厨子：`C` 雇/解雇、`K` 手动出菜、`J` 开菜单面板；不判需求不结算）
- `Assets/script/UI/Panels/MenuPanel/MenuPanel.cs`（**代码搭建的面板，无预制体**：标题 / 库存 / 6 行菜谱 / 采买 / 关闭）
- `Assets/Editor/InnKitchenSelfTest.cs`（菜单 **Tools/客栈/自检 菜谱与厨房**，73 条断言）
- `InnDirector`：`Inventory` / `Menu` / `Kitchen` 三个纯 C# 子系统 + `PrepareKitchenForNewDay` / `PumpKitchen` / `SettleKitchenOrder` / `CookFrontManually` / `FlushKitchenBeforeReport` / `SyncInventoryCapacity` / `NoteIngredientPurchase`
- `InnConfig`：`outOfStockPenalty` / `ingredientBuyBatch` / `cookOnDutyAtStart`
- `NeedMatcher.MealValueFor(dishPrice, …)`（菜价 + 餐位 + 备料；旧 `MealValue` 保留同源）
- `InnDayReport`：`mealIncome` / `ingredientCost` / `dishesSold` / `outOfStock` / `menuCount` / `kitchenFlushed`（**不进 CSV**，只上日结面板，避免旧日志列错位）
- `UIManager.BuildPanelInCode`（prefab 为空时构造 `MenuPanel`，只认这一个 panelId）
- `HUDPanel`：`GridText` 尾部加「｜厨 N单」/「｜缺料!」

**新增（Phase 1 已完成）**
- `Assets/script/FurnitureTag.cs`（枚举）
- `Assets/script/GuestData.cs`（SO + `GuestFailBehavior`）
- `Assets/script/NeedMatcher.cs`（纯逻辑 + `PlacedFurnitureInfo`）
- `Assets/script/Data/InnConfig.cs`（SO，集中数值）
- `Assets/Editor/NeedMatcherSelfTest.cs`（菜单自检，替代未引入的 Test Framework）

**新增（床位上限，2026-12-03）**
- `Assets/script/BedLedger.cs`（纯 C# 铺位账本，`Capacity = 床数 × bedCapacityPerDay`；第 12 周由 `InnRoomLedger` 取代）
- `InnConfig.bedCapacityPerDay`（默认 1）、`InnDirector.TryServeGuest`（判需求 + 抢铺位 + 结算一次完成）、`InnDayReport.bedsUsed/bedsTotal`（CSV 同步两列）

**新增（Phase 5 江湖客人，2026-12-03）**
- `Assets/script/GuestFaction.cs`（势力枚举 + `GuestFactionInfo` 显示名/配色的唯一出处，纯静态、可断言）
- `Assets/script/GuestBubble.cs`（World Space Canvas 气泡，独立根对象跟随客人 + billboard 朝相机；尺寸/字号是文件顶部常量）
- `GuestData.faction` / `complaintLine`（势力只展示；抱怨台词在缺需求离场时冒出来）

**新增（Phase 6 风闻与小乞丐，2026-12-03）**
- `Assets/script/RumorCatalog.cs`（10 条风闻文案 + `Get` / `IndexOf`；`id` 写进 PlayerPrefs，**发布后不要改**）
- `Assets/script/RumorBook.cs`（已读状态；`CountUnread(集合)` 是纯函数版，供自检脱离存档验算法）
- `Assets/script/RumorBeggar.cs`（门口 NPC：运行时自建身体 / BoxCollider / 头顶气泡；`offsetFromEntry` 默认朝网格外，避免占可摆家具的格子挡射线）
- `Assets/script/UI/Panels/RumorBookPanel/`（Base + 业务类，`btn_`/`txt_` 命名与前缀规则一致，之后可用生成器刷新）
- `Assets/Prefabs/UI/RumorBookPanel.prefab`（760×520，标题 / 页码 / 正文 / 未读提示 / 上一条 / 下一条 / 合上）
- `Assets/Editor/RumorBookSelfTest.cs`（菜单 **Tools/客栈/自检 风闻簿**，16 条断言：条数区间、id 唯一与分隔符、越界兜底、未读计数含脏 id）
- `UIManager.rumorBookPrefab` + `CreateBuiltinConfig` 的 `RumorBook` 分支（Popup，暂停玩法）
- `StartScene.unity`：新增 `RumorBeggar` 对象（`gridSystem` 留空 → 运行时查找）

**新增（Phase 7 对街对手与委托，2026-12-03）**
- `Assets/script/InnRival.cs`（对街模型：声誉、日成长、分流公式、carry 小数池；纯 C#，自检可断言）
- `Assets/script/InnReputation.cs`（玩家声誉：初始 50、接待 +1.5、差评 −3、闹事 −5；纯 C#）
- `Assets/script/InnQuest.cs` / `InnQuestCatalog.cs` / `InnQuestLog.cs`（委托定义 / 5 条文案与数值 / 进度账本，三层分开才好测）
- `Assets/script/InnQuestBoard.cs`（自举 MonoBehaviour：订阅入住事件推进度、发奖、待领家具按 `G` 进入免费放置、给面板拼文本）
- `Assets/script/UI/Panels/QuestPanel/`（Base + 业务类；正文整块由 `InnQuestBoard.BuildPanelText` 生成，改文案不碰预制体）
- `Assets/Prefabs/UI/QuestPanel.prefab`（760×520，标题 / 正文 / 合上；正文是一整块 Text，内容由代码拼）
- `Assets/Editor/InnProgressSelfTest.cs`（菜单 **Tools/客栈/自检 委托与对手**，47 条断言：分流 clamp 与小数池、声誉增减与档位、委托推进/封顶/重置、奖励文案）
- `PlacementPreview.StartPlacement(furniture, free)` + `Placed` / `Cancelled` 事件（委托奖励免单落位；Esc 取消不丢奖励）
- `InnConfig`：`rivalName` / `rivalReputation` / `rivalDailyGrowth` / `rivalStealBase` / `rivalStealPerPoint`；`guestsPerDayMin/Max` 改为本镇口径 6/8
- `UIManager.questPrefab` + `CreateBuiltinConfig` 的 `Quest` 分支（Popup，暂停玩法）
- `InnDayReport` 新增 `townFlow` / `rivalStolen` / `reputation` / `rivalReputation` / `questsDone`（CSV 同步五列）

**新增（Phase 8 声音与台词，2026-12-03）**
- `Assets/script/InnSfxSynth.cs`（程序化合成：`CreateSfx(InnSfx)` / `CreateBgm()`，纯函数、无资源依赖；金属=非整数倍泛音，木质=低通噪声，BGM=五声音阶 32 拍 + 反馈延迟 + 尾部淡出）
- `Assets/script/InnAudio.cs`（自举单例：6 路音效池 + 1 路 BGM，惰性订阅 `GuestServed` / `OnDaySettled`，`M` 键静音，音量读 `InnConfig`）
- `Assets/script/InnDialogue.cs`（台词池：客型 × 是否没床 × 招呼，纯静态数据，自检可数句数与重复）
- `Assets/Editor/InnFlavorSelfTest.cs`（菜单 **Tools/客栈/自检 台词与音效**，50 条断言：句数下限 / 无空句 / 无重复 / 未知客型兜底 / 未读数入文案 / 5 个音效与 BGM 不是静音 / BGM 尾部已淡出）
- `InnConfig` 新增 `sfxVolume` / `bgmVolume` / `playBgm`（`Assets/Resources/InnConfig.asset` 同步）
- `Guest`：站定先 `InnDialogue.Greeting`（1.4s 后切需求）、离场用 `InnDialogue.Complaint`、进出门轴声与扫兴声
- `RumorBeggar`：气泡改用 `InnDialogue.BeggarLine`，**只在未读数变化时重挑**（每 0.5s 重挑会让字一直闪）
- `InnQuestBoard`：发奖时播报喜铃声

**新增（Phase 9 店小二与寻路，2026-12-03）**
- `Assets/script/InnStaff.cs`（纯 C#：`InnServeSource` 枚举 / `InnWaiterStamina` 体力模型 / `InnWaiterPick.Nearest` 选客规则，自检可脱离场景跑）
- `Assets/script/InnWaiter.cs`（自举 MonoBehaviour + `NavMeshAgent`；从 `InnDirector.ReadyGuests` 挑最近一位走过去调 `TryServeGuest(guest, Waiter, out income)`；`H` 键雇佣/解雇；体力见底去最近的 `chair_01` 歇脚）
- `Assets/script/InnNavMesh.cs`（`AfterSceneLoad` 装载 `Resources/InnNavMesh.asset`；缺失只警告、退化为直线移动）
- `Assets/script/InnObstacle.cs`（家具挂 `NavMeshObstacle`：size 用**未旋转**格数、`SetCarving` 供拖拽期间关洞）
- `Assets/Editor/InnNavMeshBaker.cs`（菜单 **Tools/客栈/烘焙地面 NavMesh**：14×14、agent 半径 0.26、体素 1/12）
- `Assets/Editor/InnStaffSelfTest.cs`（菜单 **Tools/客栈/自检 店小二与寻路**，60 条断言）
- `Guest`：新增 `Ready` 状态（需求满足后等人接）、`HandleReadyClick`（左键点客人手动接待）、`ServeNow` 三条路径统一入口、`IsAtDoor`
- `InnDirector`：`TryServeGuest(guest, source, out income)` 重载、`ReadyGuests`、`waiterServedToday`、`InnDayReport.waiterServed`、日结「小二引路 N/M 位」、`RestartSession` 重置跑堂
- `FurniturePlacer`：`AddFurniture` / `LoadAllFurniture` 统一挂 obstacle，拖拽关 carve、落位恢复
- `InnConfig` 新增 9 个店小二字段（`Assets/Resources/InnConfig.asset` 同步）；`InnPlaytestLog` CSV 追加 `waiterServed`
- 文档：[nav-and-staff.md](nav-and-staff.md)（为什么预烘焙、agent 参数、Obstacle 三个坑、职责边界、三种接待路径、体力）

**新增（Phase 10 家具功能与商店，2026-12-03）**
- `Assets/script/InnFurnitureInfo.cs`（商店分类页 `ShopTabs` + 家具功能文案的唯一真源）
- `Assets/script/InnLayoutHistory.cs`（撤销/重做栈：快照对 + `silverDelta`，纯 C#）
- `Assets/Editor/InnFurnitureSelfTest.cs`（菜单 **Tools/客栈/自检 家具与撤销**）
- `Assets/Data/*.asset` 新增 8 件家具（`table_02` / `bench_01` / `bed_02` / `weapon_rack_02` / `stove_02` / `cabinet_01` / `shelf_01` / `rug_01`）与对应 `Assets/Prefabs/Furniture/*.prefab`；`FurnitureDatabase.asset` 17 条
- `FurnitureData`：新增 `diningSeats` / `roomFeeBonus` / `mealBonus`；`FurnitureTag` 追加 `Storage`；`FurnitureCategory` 追加 `Cabinet`（**只能追加，索引即存档值**）
- `NeedMatcher`：`MealValue` / `TotalDiningSeats` / `BestRoomFeeBonus` / `TotalMealBonus`，`CalculateIncome` 的第 4 参改成「算好的单人餐费」
- `InnDirector`：快照带上三个功能数值、`MealValueNow` / `DiningSeatsNow` 供面板读取
- `GridSystem.ClampToGrid`（旋转后夹回网格内）
- `FurniturePlacer`：`CaptureLayout` / `ApplyLayout` / `UndoLayout` / `RedoLayout`、`AddFurniture` 增 `paidSilver` 参数、拖拽前拍快照
- `ShopPanel`：分类页签、功能说明行、切页签后列表回顶部
- `Assets/Editor/FurnitureGenerator.cs`：`FurnitureIds` 扩到 17 条，`Spec` 加三个功能数值；prefab 改为按 `Assets/Data/FurnitureShapes.json` 拼件生成，新增菜单 **客栈/刷新家具外观（只重建预制体）**（不动价格/标签）
- `Assets/Data/FurnitureShapes.json` + `Tools/gen_furniture_prefabs.py`：家具外观唯一数据源（155 个拼件 / 17 件）与生成器；`Tools/preview_furniture.py` 输出等距预览 SVG（不开 Unity 也能看比例）；`Assets/Materials/Furniture/*.mat` 12 种配色
- 文档：[playtest_sim.md](playtest_sim.md) 第 10 周对照表；[playtest.md](playtest.md) 3.3 节；`demo_tuning.csv` 新增 13 行

**新增（Phase 2 已完成）**
- `Assets/script/Guest.cs`（MonoBehaviour，客人状态机 + 占位小人）
- `Assets/script/InnDirector.cs`（MonoBehaviour，日循环 + 布置快照 + `InnHudState`）
- `Assets/Editor/GuestGenerator.cs`（菜单 **客栈/生成客人数据**，产出 `Assets/Resources/InnConfig.asset` 与 `Resources/Guests/guest_*.asset`）

**新增（Phase 3 已完成）**
- `Assets/script/InnExpansion.cs`（MonoBehaviour，单例；扩建校验/扣款/扩网格/存档，`CurrentSize` / `NextCost` / `ExpandCount` 供 HUD 读）
- `Assets/script/InnShellLayout.cs` + `InnShell.cs` + `Assets/Editor/InnShellBaker.cs`（几何表 + 环境预制体烘焙；改布局后跑菜单 **Tools/客栈/烘焙客栈建筑到环境预制体**，或用 `Tools/bake_inn_shell_environment.py`；运行时由 `InnEnvironmentManager` 按 `Resources/InnEnvironmentCatalog` 动态添加）
- `Assets/script/UI/Core/UIToast.cs`（静态提示通道，`Show` / `ShowWarning`）

**新增（Phase 4 工具）**
- `Assets/script/InnPlaytestLog.cs`（运行时埋点，`RuntimeInitializeOnLoadMethod` 自建、常驻；订阅 `InnDirector.OnDaySettled`，每日追加一行到 `Application.persistentDataPath/playtest_log.csv`）
- `Assets/Editor/EconomyCheck.cs`（菜单 **Tools/客栈/经济速率体检**：用当前资产推算日收入 / 家具总价 / 回本天数，先排除量级失衡）
- `Assets/Editor/DataIntegrityCheck.cs`（菜单 **Tools/客栈/自检 数据完整性**：验证家具标签真的反序列化出来了、每种客人需求都有家具能提供）

**修改（Phase 4）**
- `InnDirector.cs`：新增 `InnDayReport` 结构 + `OnDaySettled` 事件 + 当日统计（`servedToday` / `lostToday` / 丢客归因）；`RestartSession()` 重开一局；`TimeScale` 属性；`DayLoop` 带 `sessionId` 会话隔离
- `PlayerWallet.cs`：新增 `ResetToInitial()`
- `FurniturePlacer.cs`：新增 `ClearAll()`（清家具 + 清占用 + 删存档）
- `UIDemoController.cs`：新增 `F6` 倍速 / `F7` 日志目录 / `F8` 重开
- `Assets/Data/*.asset`：`providesTags` 从手写的 hex（`01000000`）改为 Unity 标准序列化（`- 1`），否则 Unity 会静默丢弃，导致所有客人「没有床」而必然流失
- `DailyReportPanel` + `DailyReportPanelBase` + prefab：面板高 320 → 430，新增 `LossText` 显示「到店 / 入住 / 流失」与逐条流失原因（`InnDayReport.lostBreakdown`）；`InnDirector.EndDay` 追加 4 个参数（归因串、到店、入住、流失）
- `LayoutSaver`：保存改为原子写（`.tmp` → `File.Replace`），读档加异常兜底（坏档/版本过高按无存档处理，不抛异常到玩法）；`FurniturePlacer` 加变更防抖（`saveDebounceSeconds` 0.5s，`OnDisable`/退出强制 flush），扩建与手动存档仍立即写
- `Assets/Editor/EconomyCheck.cs`：体检报告末尾给出**具体调参建议值**（目标 3 天买齐 → 反推 `baseRoomFee` / `mealPrice` / `guestsPerDay`），并注明日收入是「全部客人被满足」的上限、按 30% 流失折算

**新增（中文字体，真机可用的前提）**
- `Assets/Resources/Fonts/NotoSansCJKsc-Regular.otf`（Noto Sans CJK SC Regular，SIL OFL 1.1；许可见仓库根 `THIRD_PARTY_NOTICES.md`）
- `Assets/script/UI/Core/UIFontFallback.cs`：改为「内置字体优先 → 系统字体兜底」，并缓存解析结果（原来每次开面板都重试系统字体）

**新增（占用表收敛，替代原 P2 待办）**
- `Assets/Editor/GridOccupancySelfTest.cs`（菜单 **Tools/客栈/自检 占用表**，35 条断言）

**修改（占用表收敛）**
- `GridSystem.cs`：占用表改为派生 —— 新增 `GridOccupancy` 结构 + `RebuildOccupancy(IList<GridOccupancy>)`（整表重建，返回重叠冲突数）+ `GetFootprint(baseSize, rotationY)`（唯一朝向换算口径）；`IsPositionAvailable` 增「忽略区」重载；`OccupyCells` 移除
- `FurniturePlacer.cs`：`placedFurnitures` 为唯一真源，增删改/落位后统一 `RebuildGridOccupancy()`；拖动期不再解除占用，取消/失败零回写（同时修掉「落位失败回退时按新朝向占用原格子」的错配）
- `PlacementPreview.cs`：删掉自成一套的 footprint 换算，改用 `GridSystem.GetFootprint`
- `FurnitureData.cs`：新增 `GridSizeInt`（footprint 一律从它取，避免各处自行强转）

**修改**
- `FurnitureData.cs`：**已加** `providesTags`；`FurnitureCategory` 追加 `Bed` / `WeaponRack` / `Stove`（末尾追加，不影响既有索引）
- `FurniturePlacer.cs`：已改 `AddFurniture` 返回 bool 供预览判定；`PlacedObjects` 只读视图供 `InnDirector` 组装快照（旋转 footprint 已修，扣款不在这里）
- `GridSystem.cs`：`entryCell`、`GetCellDistanceToEntry`、`CellToWorld` / `EntryWorldPosition`、`Expand`（空守卫已加）、`ClearOccupancy`（读档重建前清占用，修掉旧占用残留）
- `InnLayoutData.cs`：**存档版本 1 → 2**，新增 `gridWidth` / `gridHeight`（0 表示旧存档，加载时保持场景尺寸）
- `FurniturePlacer.cs`：存档写入网格尺寸、读档先恢复尺寸再 `ClearOccupancy`；点 UI 时不再穿透选中/拖动家具（`EventSystem.IsPointerOverGameObject`）
- `PlayerWallet.cs`：**已改** `initialSilver` 100 → 150，与 tuning 对齐（场景里原来覆盖成 10000，已改回 150）
- `HUDPanel.cs` + `HUDPanel.prefab`：已加日/客人/耐心条/提示条，并修掉白底白字；Phase 3 再加「扩建 N 两」按钮与「客栈 5×5」尺寸文本（每 0.05s 刷新，满级置灰；Phase 6 收尾改为按当前区显示「等级｜区名 尺寸」与「扩建{区名} N 两」，读 `InnZoneManager.GetGrid(zone).gridSize`）
- `HUDPanelBase.cs`：新增 `expandButton` 序列化字段（生成器模板同步）
- `UIDemoController.cs`：新增 `F3` 打烊、`F4` 来客、`F5` 扩建
- `StartScene.unity`：新增 `InnDirector`、`InnExpansion` 对象；`GridSystem` 初始网格 20×20 → **8×8 → 5×5**（2026-12-02 按仿真收到 5×5，与 `InnConfig.gridSize` 必须一致，否则扩建次数会反推错；Phase 6 收尾起大堂基准 **7×7**）；`PlayerWallet.initialSilver=150`

> 路径以 [AGENTS.md](../AGENTS.md) 为准：运行时代码统一 `Assets/script/`，UI 为 `Assets/script/UI/`，编辑器工具为 `Assets/Editor/`。

### 8.7 约定遵守（改动前 self-check）

- [ ] SO 仍只存数据（`GuestData` / `InnConfig` 无场景态；银两不进 SO）
- [ ] 复用 `FurniturePlacer` 摆放链路，不重写射线/校验
- [ ] 任何改 Transform 的动作仍同步占用 + `LayoutSaver`（不破坏不变式）
- [ ] 不重命名既有序列化字段（只新增）
- [ ] 经济读写只走 `PlayerWallet`（`Add` / `TrySpend`），扣款只在落位成功后，不新增第二个银两真源
- [ ] UI 面板不直接改网格占用/`LayoutSaver`
- [ ] `GameInputGate` 互斥保留

### 8.8 开放问题与决策点

- **银两真源（已决议）**：以代码实际为准 —— `PlayerWallet` 单例是唯一真源，`TrySpend` / `Add` / `OnSilverChanged` 是唯一出入口。`Guest` / `InnDirector` 可持 `PlayerWallet.Instance`（运行时状态单例，非 UI 反向依赖）。
- **起始银两（已对齐）**：`PlayerWallet.initialSilver` 为 150；按 2026-12-03 的仿真（含床位上限），150 够「3 张床 75 + 屏风 40」，第 1 天就必须选一条客流线，暂不再调。
- **扣款时机（已决议并落地）**：改为落位成功后扣。`ShopPanel.OnBuyClicked` 只校验 `wallet.Silver`，`PlacementPreview.PlaceFurniture` 在 `FurniturePlacer.AddFurniture` 返回 true 后 `TrySpend`；Esc 取消或落位失败均不扣款，无需退款路径。`AddFurniture` 已由 void 改为返回 bool。
- **静修"距大堂"（已按此实现）**：demo 是单网格房间，无独立大堂。`GridSystem.entryCell` 设为左下角 `(0,0)`，曼哈顿距离 ≥ `GuestData.minDistanceToEntry` 即满足；N 由 `InnConfig.quietDistance`（当前 4）经生成器写入文人数据。5×5 场地下 Manhattan ≥4 的格子有 10 个，屏风 2×1 仍有多个落点，不构成死局。
- **床的并发上限（已落地）**：改成"一张床每天只服务一位客人"。第 6 周的 `BedLedger` 记 `容量 = 床数 × bedCapacityPerDay`（第 12 周升级为按房间记账的 `InnRoomLedger`），`InnDirector.TryServeGuest` 把「判需求 + 抢铺位 + 结算」做成一次原子操作（否则两位客人会同时看到最后一张空床），铺位在新的一天清零。想多接客就要多买床，床占 2 格 → 5×5 很快放不下 → 必须扩建，一次把 B/C/D 都堵上。数值与结论见 [playtest_sim.md](playtest_sim.md) 第 1、4 节。
- **扩建实现（已落地）**：用最简方案 —— `GridSystem.Expand` 增大 `gridSize` 并保留已占用格，同时平移 `gridOrigin` 让左下角世界坐标不变，因此已放家具、入口格、客人路径都不需要迁移。价格 80 起、每次 +40、全部走 `InnConfig`；**每次扩建当日客流 +2**（`expandGuestBonus`）；网格尺寸进存档（v14 起三区各存一份）；Phase 1 起三区独立网格，Phase 6 收尾起大堂 7×7、二楼 / 后院各 5×5，按区扩建（每区最多 2 次、每次 +1 格，价格按三区累计次数涨），扩建后重开仍保留。读档时若存档尺寸不在「基准 + n×步长」范围内（例如调过基准尺寸的旧档），忽略该字段并告警，避免扩建次数反推偏大。
- **客流口径与分流（已落地）**：`guestsPerDayMin/Max` 改为**本镇客流**（6–8），对街按声誉分走一部分后才是玩家的到店人数（6–7）。份额 = `clamp(6% + (对街声誉 − 玩家声誉) × 0.4%, 2%, 40%)`，**不按整位取整**，小数进 carry 池跨天累积 —— 否则 6% 落在 6–8 人的客流里永远被舍成 0，机制等于不存在。至少给玩家留 1 位。
- **声誉与满意度分开（已落地）**：满意度是当日情绪（涨落快、只显示），声誉是长期账（决定客流份额）。不复用同一个数是因为满意度会因一天的服务冲高，若直接拿来分客流，第 2 天就会把对街甩开，压力消失。声誉输入：接待 +1.5 / 差评 −3 / 闹事 −5，初始 50。
- **委托发奖（已落地）**：银两走 `PlayerWallet.Add`、声誉走 `InnDirector.AddReputation`、家具进待领队列按 `G` 免费落位（`PlacementPreview.StartPlacement(data, free:true)`）。刻意**不自动摆放** —— 玩家可能正拖着别的家具，突然手里多出半透明物件会打断操作；Esc 取消会把奖励塞回队列，不会丢。
- **音频资源（已决议）**：不引入 `.wav`/`.mp3`，声音全部由 `InnSfxSynth` 运行时合成。理由是链路优先：本项目的美术（客人、乞丐、气泡）本就是运行时拼几何体的占位，声音照做同一条路，v0.3 就能听到「有反馈」；同时避免二进制资源进 git、也避开不同机器导入压缩设置不一致。代价是质感上限低 —— 换取素材时只改 `InnAudio.ClipFor`，其余代码不动。
- **台词优先级（已落地）**：`InnDialogue` 的池子优先，`GuestData.complaintLine` 退为「新客型还没写台词」时的兜底。这样内置三种客型每局听到的抱怨都不一样；新增客型时只要在 `InnDialogue` 加一组即可，忘了加也不会变哑巴（落到通用池）。
- **单例解耦（P1）**：玩法层对 `UIManager.Instance` 的依赖已由 `InputModeVariable`(SO) 解耦；`PlayerWallet.Instance` 是主动保留的运行时状态单例。`InnDirector` 与玩法层通信仍建议走事件/SO，避免单例依赖扩散。
