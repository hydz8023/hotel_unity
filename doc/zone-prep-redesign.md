# 三区客栈与「准备—开门—打烊」日流程设计

> 状态：设计稿（待拍板，未开工）。与源码冲突以源码为准；开工后本文件随实现更新。
> 相关：[idear.md](idear.md)（三条设计标准）、[v1.1-indoor.md](v1.1-indoor.md)（客人进屋）、[night-competition.md](night-competition.md)（夜间）、[competition-recipes.md](competition-recipes.md)（菜谱）。

## 0. 一句话

把现在「一开局自动进客、单层 5×5 大堂」的客栈，改成**一张同福客栈式的三层空间（大堂 / 二楼 / 后院）**，并给每天加上**准备阶段**：先布置、再手动开门；营业中可主动打烊。空间分区本身成为新的「布置即决策」维度——什么家具只能放哪、哪块地先扩、哪道菜先有设备做。

## 1. 现状 → 目标

| 项 | 现状 | 目标 |
| :--- | :--- | :--- |
| 日循环 | `DayLoop`：`StartDay` 自动扣工资/备料/抽事件/放客 → 客人走完 → 日结 → 夜 → 次日自动开门 | `准备 → 开门（手动）→ 营业（手动或自动打烊）→ 日结 → 夜间 → 次日准备` |
| 空间 | 单层 5×5（可扩到 9×9），所有家具混摆 | 三区：**大堂**（餐饮/事件/柜台）+ **二楼**（客房）+ **后院**（院子夜事件 + 厨房设备） |
| 起始布置 | 无家具，150 两自己买 | 大堂自带 **1 桌 + 4 板凳 + 1 柜台**（免费、可移动、不可卖） |
| 家具归属 | 无限制，哪都能摆 | 每件家具有 `allowedZones`（可摆区域白名单） |
| 厨房与菜谱 | 有灶台/大灶就能做全部菜（除独家菜） | 设备决定**可做菜谱集合**：土灶 3 道家常 → 大灶/蒸笼/烤炉解锁其余菜 |
| 夜间 | 面板选项，纯数值 | 面板选项不变；被摸店/守夜表现落**后院**，院子里的照明/看家家具给守夜加成 |

## 2. 空间设计

### 2.1 分区职责

| 区 | 摆什么 | 干什么 | 关键挂点 |
| :--- | :--- | :--- | :--- |
| **大堂** `Hall` | 餐桌、板凳/椅、柜台、屏风、地毯、灯笼、说书茶座 | 客人进门 → 等位（气泡）→ 入座吃饭 → 入住后走楼梯上楼；**白天事件**在这触发；掌柜站柜台后；说书人开讲 | 入口格、楼梯点、柜台工位、餐位计算、势力/经营事件 |
| **二楼** `SecondFloor` | 床、屏风、花瓶、橱柜/货架、兵器架、地毯 | **客房区**：`InnRoomLayout` 房间识别与挂牌、客人睡觉（躺姿）；住宿家具只在这生效 | 楼梯到达点、房间 key 加 zone、床位上限、床头锚点 |
| **后院** `Courtyard` | **院子**：灯笼、水井（新）、柴房/狗窝（新，看夜）；**厨房**：土灶、大灶、橱柜、货架、蒸笼/烤炉（新） | 白天厨房出菜照旧（数值系统不变）；**夜间事件**表现落院子；夜间守夜加成；厨房设备决定可做菜谱 | 夜间镜头点、厨房区格、`Recipe.requiredStation` |

### 2.2 造型参考（同福客栈）

- **大堂**：临街一层，敞开门脸；中间散摆方桌长凳；右手边柜台（曲尺形）；靠后一挂木梯通二楼。三区里可摆格子最多（初始 7×7）。
- **二楼**：回廊 + 客房隔间，初建 5×5，摆床与隔断即可成房（沿用屏风+床距离/兵器架+地毯/花瓶+雕花床的标签规则）。
- **后院**：院坝 + 灶房一体。院坝留白（夜事件镜头），灶房在靠后一小块（4×4 起，放灶台/橱柜/蒸笼），井/灯/狗窝散在院子。
- 三区放在**同一个环境预制体**的三个世界偏移根下（Hall y=0，SecondFloor y=+3 且在后方，Courtyard 在 Hall 后面），**各自一个 `GridSystem`、一个相机预设位**，不同时操作。

> 取消「单块 9×9」的全局扩建：改为**按区扩建**（每次选一个区加一圈格子，各有上限：大堂 7→9、二楼 5→7、后院 5→7）。扩建同时给客流/床位加成，不再只给格子。

### 2.3 家具归属与初始配置

- `FurnitureData` 加 `allowedZones`（位掩码/数组，空=旧行为=全允许，兼容老数据）。
  - 床/住宿标签类 → 仅二楼；灶台/橱柜/蒸笼/烤炉 → 仅后院厨房；餐桌/板凳/柜台/茶座 → 仅大堂；装饰/地毯/灯笼 → 通用或按件指定。
  - 商店与建造面板按**当前查看的区**过滤并给出「放这里不合适」的原因；拖拽中切区自动跟随。
- **初始家具（新局自动摆放，starter 标记）**：
  - 大堂：`table_01` ×1、`stool_01` ×4（新家具，1×1 Dining，餐位 1，价 ≈ 8–10 两）、`counter_01` ×1。
  - 餐位口径对齐现有基线：`table_01.diningSeats` 4→1 + 4 板凳 = **5 餐位**（「开局按 5 餐位算」）。
  - starter 家具免费、不可出售、可移动旋转；`counter_01` 不再走 260 两/4 级解锁，降级为「掌柜工位」（掌柜在岗的站位表现，后续可扩成排队/接待上限）。
  - 二楼、后院开局为空，玩家用起始 150 两置办（床 25 + 土灶 40 就够开张）。

### 2.4 镜头与切换

- HUD 左上/右侧常驻**区域页签**：大堂（1）/ 二楼（2）/ 后院（3），点击平滑切机位；打开与某区相关的面板（建造、客房、菜单）自动切到对应区。
- 非当前区保留渲染保灯光氛围；气泡/招牌等 World Space UI 按当前区显隐，避免穿帮。
- `E`/滚轮/WASD 相机控制不变，只换枢轴与机位预设。

## 3. 日流程设计

### 3.1 状态机

```
Prep（准备） ──点「开门营业」──▶ Open（营业） ──客人走完 / 点「打烊」──▶ Settle（日结） ──关报表──▶ Night（夜间，可跳过）
   ▲                                                                                                    │
   └────────────────────────────────────────── 次日 ◀───────────────────────────────────────────────────┘
```

`InnDirector` 新增 `DayPhase { Prep, Open, Settle, Night }`；`DayLoop` 改为 `BeginPrep → WaitForOpen → OpenDay → WaitForDayEnd → EndDay → 夜间 → 次日`。

### 3.2 准备阶段（新）

- **时间不流**：不生成客人、无耐心倒计时、厨房不推进、不抽事件；店内可自由布置。
- **能做的事**：买/卖/摆/移/转家具、撤销重做、扩建、改菜单、雇人/解雇/请师傅、挂牌客房、升等级、钱庄、看委托/风闻/情报。
- **必给的信息**（HUD 顶栏一行）：
  - 「第 N 天 · 准备中」+ 大按钮 **开门营业**
  - 今日预计客流 `N–M 位`（本镇客流 × 等级/扩建加成，已扣对手预估份额，用纯函数算）
  - 今日固定支出预估：工钱 `X` + 自动备料约 `Y` 两
  - 今日时令菜 / 昨夜经营情报（包打听）
- **从哪来**：开局进入第 1 天准备阶段；日结关掉并走完夜间（或睡觉）后进入次日准备阶段。
- **不强制**：没有床/没灶/钱不够备料也能开门，只给 toast 提示（不卡死）。

### 3.3 点「开门营业」时发生什么

顺序保持现有 StartDay 的口径，只是从「自动」改成「点击触发」：

1. 校验/弹确认（若有硬问题，如钱不够付工钱 → 提示会裁员，允许继续）
2. `PayDailyWages()` 付当天工钱（付不出按现有顺序裁人）
3. `PrepareKitchenForNewDay()` 同步库存上限并自动备料（扣钱计入当日支出）
4. 抽今日事件（势力事件优先，没抽到才经营事件）→ 必须三选一，期间不放客
5. 摇客流 + 对手分流 + 排行/好感/时令加成 → 定 `targetGuestsToday`
6. 进入 `Open`，开始错峰放客

### 3.4 营业中主动打烊

- HUD「开门营业」按钮在营业态变为 **打烊**。
- 点击弹确认：`还有 N 位客人在店 / 厨房压着 M 单，现在打烊他们按规则离场（不额外扣声誉），确认？` → 确认 → 走现有 `EndDay`：`FlushKitchenBeforeReport` 清算厨房 → 利息 → 满意度折算 → 委托 → 日结面板。
- 未进场的剩余客作废（少赚钱就是代价，不另罚）；已入住的餐钱/房费照常结算。
- 现有 `F3 立刻打烊` 调试键改调同一入口，不再绕过确认（或仍直通，自检用）。

### 3.5 与其他系统的边界

- **存档**：布局 + 进度落盘时机不变（改布置即存 / 日结存）。日进行中读档回到当天准备阶段（不存「营业到一半」）。
- **F8 重开**：清到第 1 天准备阶段 + 初始配置。
- **夜间**：不变；睡觉/点用完 → 夜袭结算 → `rivals.AdvanceDay()` → 次日 `Prep`。
- **事件**：只在开门时抽（原来是 StartDay 抽，时机不变）——准备阶段不弹事件，避免布置被面板打断。

## 4. 二楼住宿接入

- `InnRoomLayout`：只认二楼里的床；房间 key 改为 `zone + 床格坐标`，`InnRoomLedger` / 挂牌 / `InnRoomBook` 跟随；老档迁移时把旧床算作二楼或原样落回大堂兼容。
- **客人动线**：大堂入座吃饭（现状不动）→ 吃完入住若床位在二楼：走到大堂**楼梯点** → 淡出并传送到二楼楼梯到达点（或直接走二楼 NavMesh 到床边）→ 走到床边 `Lie` → 次日/离店反向下楼。
  - 最简可落地版：楼梯点 = 交互点，客人到点后 `NavMeshAgent` 关上、位置挪到二楼到达点再启用，纯表现、不改结算。
- **NavMesh**：二楼单独烘一份（旧 `NavMeshBuilder` API 支持多份数据，但落点查询要按区过滤）；二楼没烘时退化为直线走（沿用现有「没 NavMesh 原地开吃」的兜底策略）。
- 跑堂 escort 只跟到大堂楼梯口为止。

## 5. 后院厨房与「设备决定菜谱」

### 5.1 设备表（建议值，落地前由 EconomyCheck 复核）

| 设备 | 家具 | 占格/区域 | 造价 | 效果 |
| :--- | :--- | :--- | :--- | :--- |
| 土灶 | `stove_01`（已有） | 厨房 1×2 | 40 | 后厨开火；解锁家常：白粥、阳春面、清炒时蔬 |
| 大灶 | `stove_02`（已有） | 厨房 2×2 | 90 | 出菜提速（现状）；解锁家常：红烧肉、醉鱼、花雕鸡 |
| 蒸笼 | `steamer_01`（新） | 厨房 1×1 | 70 | 解锁招牌里的蒸菜；+1 菜位上限（4→5） |
| 烤炉 | `grill_01`（新） | 厨房 1×2 | 100 | 解锁「炭火烤肉」提前可做（仍守势力敬重锁）；+1 菜位（5→6? 需重审 3–5 硬边界） |
| 橱柜/货架 | `cabinet_01`/`shelf_01`（已有） | 厨房 | 60/40 | 备料上限 +8（现状，搬进后院） |
| 灯笼 / 狗窝 | `lantern_01`（已有）/ `doghouse_01`（新） | 院子 | 70 / 45 | 夜间被摸店时守夜成功率 +10% / +15%（封顶仍 75%） |

- 新增 2 道蒸菜（如「粉蒸肉」「桂花糕」）进静态表 **10→12 道**（同步改 `RecipeCatalog.Count` 钉死断言与自检）；或者先不加新菜、蒸笼只解锁现有独家菜的第二把钥匙——**推荐前者**，否则设备只是换皮门槛。
- 设备是「修改菜谱」的实体来源：`InnMenu.EnsureValid()` 发现已上架菜的 `requiredStation` 在当前后院不满足就自动摘掉；`MenuPanel` 里做不了的菜整行压暗写「需 大灶/蒸笼」，与现有「敬重解锁」同一种呈现。
- 只有**后院**的灶具算数；大堂/二楼摆灶台不生效（`allowedZones` 直接禁止）。

### 5.2 菜谱体系分工（不破坏现有动态层）

- 家常 6 道：设备门槛（新）。
- 4 道势力独家菜：仍只靠势力敬重 +35 解锁 + 至少有一口能开火的灶（不叠设备门槛）。
- 招牌/时令/副本菜：现有机制不变；招牌研发需「蒸笼或烤炉至少有一座」作为后厨门槛（可选，先留作开放项）。

## 6. 大堂事件与院子夜事件

- **大堂（白天）**：现有 8 条势力事件 + 10 条经营事件即大堂事件，面板形式不变；加一层表现锚点：事件弹出时镜头若不在大堂则拉回大堂。说书人/茶座、掌柜柜台都属大堂。
- **院子（夜间）**：`NightPanel` 行动不变；触发夜袭/守夜时镜头切后院并播翻墙/敲门表现；守夜成功率吃院子装备加成（灯笼/狗窝，见 5.1 表）；院子空着 = 现状数值。
- 不新增独立事件表，先把「在哪发生」和「院子摆放有什么用」两件事落地。

## 7. 数据与存档变更

- 存档 **version 12**：
  - `InnLayoutData.furnitures[]` 每件加 `zone`（枚举 `Hall/SecondFloor/Courtyard`）；旧档缺省 `Hall`。
  - `zones`：每区 `gridWidth/gridHeight/expandCount`；`rooms` key 加 zone 前缀。
  - `starter` 标记不落盘也可以（按初始列表识别），但初始位置要落盘（玩家可移动）。
  - 旧档迁移：v11 档读入时全部家具归大堂、床位超限时原样保留但不计入二楼房间（或直接提示重开）；`F8` 清空。
- 配置项（`InnConfig` / 家具资产）：新增区域尺寸、设备造价、守夜加成数值，全部数据化。

## 8. 实现流程

> 原则：每个 Phase 结束项目都能编译、旧自检绿（断言口径同步）、能实跑一局；不一次性推倒。

### Phase 0 — 拍板与冻结（0.5 天）
- 确认本文档待定项（§9），冻结：区域尺寸/初始配置/设备表/是否加 2 道蒸菜。
- 产出：本文件定稿 + `InnConfig`/资产字段命名清单（避免返工）。

### Phase 1 — 空间骨架：三区 + 相机 + 网格多区（最大风险，先做）
- 新预制体（或重构 `InnEnvironment_Default`）：三个区根 + 各自 `GridSystem`/相机预设/楼梯点/入口点；同福式外观（大堂门脸+柜台+梯、二楼隔间、后院院墙+灶房）。
- 新脚本：`InnZone`（id、网格、机位、锚点）、`InnZoneManager`（当前区、`SwitchZone`、区切换事件）。
- 改造引用点：`FurniturePlacer`（gridSystem 按当前区）、`InnShell.BindGrid`（按区）、`LayoutSaver`、`PlacementPreview`、`CameraController`、`InnEnvironmentManager`。
- HUD 区域页签 + 热键 1/2/3；`InnShellBaker`/`bake_inn_shell_environment.py` 支持三区块校验；NavMesh 分区（二楼/后院单独烘，缺省兜底直线）。
- 验收：三区可切、可摆、可保存重载；旧单区自检仍绿（先让二楼/后院空着）。

> **实现状态：已完成（2026-12-22）**。落地方式与上面草案有两处不同：
> 1) 二楼 / 后院不在场景里手摆三份网格，而是由 `InnZoneManager.BuildZones()`（Awake）建 `Zone_SecondFloor`（y=3.2，中心 (0,0)）/ `Zone_Courtyard`（y=0，中心 (0,8)）子对象，各带 `GridSystem` + `InnZone`；大堂仍是场景原有 `Plane` 网格。`GridSystem` 用 `BaseY => transform.position.y` 支持抬高，世界 XZ 仍与大堂同坐标系。老系统统一走 `InnZoneManager.ResolveHallGrid()`。
> 2) 家具存档在三区落地时就必须带 `zone` 与 `y`，所以 **version 12 已在 Phase 1 用掉**（`PlacedFurniture.zone` + `y`，旧档缺省 0 = 大堂）。Phase 2 的初始配置 / `allowedZones` 如无新字段则不需要再升版本。
> 已完成：`InnEnvironment_Default.prefab` 烘焙 `SecondFloor` / `Courtyard` 两个子根（各挂 `InnShell(zoneIndex)`，`InnShellLayout.BuildFor` 一份入口；`InnShellBaker` 与 `bake_inn_shell_environment.py` 同步三区）；`InnEnvironmentManager` 按区绑网格并按当前区显隐三区建筑壳；`FurniturePlacer` 只操作当前区家具、按区建占用表、按区显隐家具；`CameraController.FocusZone` 切机位；HUD 顶部代码搭 `InnZoneTabBar` + 数字键 1/2/3 切区；新增自检 `InnZoneSelfTest`（57 条），全量自检 32/32 PASS（批处理模式亦可跑）。
> 未做（挪到 Phase 4）：二楼 / 后院各自的 NavMesh 烘焙 —— 当前只有大堂放客，客人 / 跑堂不进二 / 后院，分区寻路等「二楼住宿动线」一起做；`InnNavMesh` 仍是整张大堂地面。

### Phase 2 — 初始配置 + 区域限制
- 新家具 `stool_01`（板凳）+ `FurnitureData.allowedZones`；`table_01.diningSeats` 4→1。
- 初始配置表（`starter`）：大堂 1 桌 4 凳 1 柜台自动落位；新局/`F8` 生成；starter 不可卖。
- 商店与 `BuildPanel` 按区过滤、`PlacementPreview` 落位校验区域；`counter_01` 转「掌柜工位」（降级价格/等级锁，掌柜站位表现）。
- 存档 v12 + 迁移；自检：`InnZoneSelfTest`（区域过滤、餐位 5、starter 不可卖）。
- 验收：新局进大堂就是一家能开张的店，二楼/后院靠买。

> **实现状态：已完成（2026-12-22）**。落地口径：
> 1) 分区字段落在 `FurnitureData.allowedZoneMask`（1 大堂 / 2 二楼 / 4 后院，0 = 不限兼容老资产），分区归属：桌椅/板凳/柜台 = 大堂，床/屏风/兵器架 = 二楼，灶台/大灶/橱柜/货架 = 后院，地毯 = 大堂+二楼，灯笼/花瓶不限；功能行追加「仅可摆：XX」。
> 2) 新家具 `stool_01` 板凳（1×1、Dining、餐位 1、9 两、大堂）；`table_01` 餐位 4→1（开局 1 桌 4 板凳 = 5 餐位，对齐 `EconomyCheck.startSeats`）；`counter_01` 60 两 / 1 级「掌柜工位」，原 4 级新货位交给 `weapon_rack_02` 刀枪架（每级都有新家具解锁）。
> 3) 开局配置在 `InnStarterLayout`（纯数据：桌 (2,2)、凳 (1,2)(3,2)(2,1)(2,3)、柜台 (3,4)），`InnDirector.Start` 经 `FurniturePlacer.EnsureInitialLayout()` 决定读档/摆 starter，`F8` 清档后重摆；starter **不落盘**（按 id 识别），免费、可移动旋转、不可卖/拆（`RemoveFurniture` 与 Delete 键拦截）。
> 4) 商店 / `BuildPanel` 按当前区过滤并提示「另有 N 件要切区买」；`InnBuildBlock.WrongZone` 在 `NotEnoughSilver` 之前判定（`Check(furniture, rank, silver, zone)` 分区 → 等级 → 预制体 → 银两）；`PlacementPreview` 落位校验 + 非本区家具自动 `Switch` 到允许区，放置中切到不允许区自动取消。
> 5) 大堂仍 **5×5**（7×7 与按区扩建曲线并入 Phase 6 数值重平衡）；存档仍 **version 12**（无新字段）。
> 6) 自检：`InnZoneSelfTest` 追加区域过滤 / starter / 不可拆 / 餐位 5 / 等级口径断言（133 条全过），`InnFurnitureSelfTest` / `InnEconomySelfTest` 同步口径；全量自检 32/32 PASS。

### Phase 3 — 日循环：准备 / 开门 / 打烊
- `InnDirector`：`DayPhase`、`BeginPrep`、`OpenDay`、`RequestCloseEarly`；`StartDay` 拆分（计数器重置/应聘/时令/情报留 Prep；工钱/备料/抽事件/分客/放客挪 OpenDay）。
- 纯函数 `InnDayForecast`：预估客流范围、对手份额、预计工钱+备料（供 HUD 与自检共用）。
- HUD：准备态（「准备中」+ 预估行 + 大按钮「开门营业」）；营业态（按钮变「打烊」+确认弹窗）；`F3` 复用入口；`DailyReport` 关掉→夜间→次日 Prep。
- 自检：新增 `InnPrepSelfTest`（Prep 不放客/不抽事件、开门顺序、打烊结算不罚声誉、F8 回首日 Prep）；修依赖「StartDay 即开客」的旧自检。
- 验收：完整跑 3 天「布置→开门→打烊→夜→次日」，事件只在开门后弹。

> **实现状态：已完成（2026-12-22，自检 33/33 PASS；人工 3 天实机流程尚未走）**。落地口径：
> 1) `InnDayPhase { Prep, Open, Settle, Night }`（不落盘，读档 / `F8` 回 Prep）+ `InnDayFlow` 纯规则（放客/抽事件/开门/打烊/按钮/确认文案唯一判定口，`EarlyCloseRepPenalty = 0`）。
> 2) `DayLoop`：`BeginPrep → WaitForOpen → OpenDay → WaitForDayEnd → EndDay`；`BeginPrep` 只做计数器归位 / 刷新候选 / 换时令菜 + `dishFlowBonus` / 同步今日单价与库存容量；`OpenDay` 顺序：付工钱 → 备料 → 摇客流 + 对街分流 → `PushMorningIntel` → 说书人增量 → 放客 → 抽事件（事件没答完不放客）；没摆床只 toast 提示不拦开门（Prep 不强制配置）。
> 3) 主动打烊：`ToggleBusiness()` / `RequestCloseEarly()` 先弹确认（`InnBusinessBar` 蒙层，Esc = 再等等；开着 Popup 时拒绝并 toast），确认后 `CloseDayEarly()`：停放客、在店客人 `ForceDismiss` 无惩罚离场、厨房剩余单交 `FlushKitchenBeforeReport`（不等厨房自然压完）；`EndDayNow` 与 `CloseDayEarly` 同一路径；`F3` 从「立刻打烊」改为 `ToggleBusiness` 同一入口。
> 4) HUD：`InnBusinessBar`（代码搭，仿 `InnZoneTabBar`）底部预估行 + 大按钮（准备「开门营业」/ 营业「打烊」）+ 确认蒙层；`InnHudState` 加 `phase / phaseLabel / forecastText / businessLabel / canToggleBusiness`；`DayText` 显示「第 N 日 · 阶段名」。
> 5) `InnDayForecast` 纯函数：`Compute(input)` 算来客区间（本镇 = 基准 + 扩建 + 等级 + 排行 + 今日变数；对街 `EstimateRivalsTake` 只读预估、不改 carry）、工钱（`InnPayroll.TotalWage`）、备料（`InnInventory.RestockCost`），`Describe` / `DescribeOpen` 出文案；包打听在岗时准备行第二行带昨夜动向。
> 6) 自检：新增 `InnPrepSelfTest`（113 条：阶段规则、Prep 不放客/不抽事件、打烊不罚声誉、确认文案、预估公式/只读/文案），全量 33/33 PASS；人工验收（新局→准备→开门→打烊→夜→次日至 3 天）待在编辑器里实跑一次。

### Phase 4 — 二楼住宿
- `InnRoomLayout`/`InnRoomBook`/`InnRoomLedger` 加 zone；只认二楼床。
- 客人入住在二楼时的上楼动线（楼梯传送 + 二楼走位/躺姿），跑堂只送到楼梯口；跨区时气泡显隐。
- 验收：文人/侠客住上二楼，日结归因与挂牌照旧；无二楼床时退回空旷床位提示。

> **实现状态：已完成**（2026-12-23）。
> 1) `PlacedFurnitureInfo` / `InnIndoorSpot` / `RoomInfo` / `RoomRecord` 加 `zone`；`InnDirector.GetSnapshot` 每件家具按自己分区网格算格坐标与入口距离（餐位仍只认大堂）；`InnRoomLayout.Build(…, requiredBedZone)` 只认二楼床、归房家具必须与床同区；`RoomKey(zone,x,z)` 大堂沿用 `x_z`、二楼写 `1_x_z`。
> 2) 存档升 **v13**（`RoomRecord.zone`）；读 v13 之前旧档时 `FurniturePlacer.LoadAllFurniture` 把大堂里的旧床与旧挂牌一并迁到二楼（同格坐标、y 换二楼地面）。
> 3) 楼梯格固定 `InnStairs.Cell = (4, 0)`（两区同格 XZ、只差 BaseY）；`InnNavMeshBaker.Bake` 同时烘 `Resources/InnNavMesh.asset` 与 `Resources/InnNavMesh_SecondFloor.asset`（顶面 y=3.2，互不相连），`InnNavMesh.IsSecondFloorReady` 判二楼；没烘二楼时退化为直接落到床边。
> 4) `Guest`：二楼床边先到大堂楼梯口 → `ClimbStairsToSecondFloor` 换 y 传送到二楼到达点 → 二楼 NavMesh 走到床边 → `Lie`；**在大堂座位吃完也起身去二楼客房躺下再离店**（`TryHeadToRoomAfterMeal`，先 `ReleaseSeatOnly`）；离场反向下楼（`DescendStairsToHall`）。跑堂送到楼梯口（`Guest.IsUpstairs` 后停跟）；跨区按 `InnZoneManager.CurrentZoneId` 切 renderer/collider，`GuestBubble.SetZoneHidden` 同步藏气泡。
> 5) 没做：真正「二楼过夜、次日下楼」仍没做 —— 当前日循环要等 `activeGuests.Count == 0` 才进日结，躺下后仍按 `EatSeconds` 起身下楼离店；过夜需把住宿跨天分离（另起改动）。大堂仍 5×5。
> 6) 自检：新增 `InnSecondFloorSelfTest`（分区过滤、同区归房、带区挂牌往返、楼梯格、二楼 NavMesh 采样），全量 **34/34 PASS**；v12→v13 版本断言同步（`InnIntelSelfTest` / `InnRecipeLabSelfTest` / `InnZoneSelfTest`）。

### Phase 5 — 后院厨房与设备菜谱
- `Recipe.requiredStation` + `KitchenStation` 枚举；`stove_01`→土灶、`stove_02`→大灶；新增 `steamer_01`、`grill_01`（+可选 2 道蒸菜，静态表 10→12）。
- `InnMenu.EnsureValid/PickFor`、`MenuPanel` 压暗行与「需 XX」原因、`InnKitchen` 出菜系数沿用。
- 院子夜战 hook：灯笼/狗窝 → 守夜成功率（`InnNightActionRules` 唯一判定口）。
- 自检：`InnKitchenStationSelfTest`（无灶只能做 3 道、装大灶解锁、上架后拆灶自动摘菜、菜单压暗文案）。
- 验收：新局只有土灶能开 3 道菜，买大灶后菜单解锁硬菜；后院空着不影响夜间现状数值。

> **实现状态：已完成**（2026-12-23，全量自检 **35/35 PASS**）。
> 1) 新纯规则 `Assets/script/InnKitchenStation.cs`：`KitchenStation { None, Stove 土灶, BigStove 大灶, Steamer 蒸笼, Grill 烤炉 }` + `KitchenStationRules`（`MaskOf` / `Has` / `Satisfied` / `Hint` / `Describe`；土灶档 = 任意明火：土灶/大灶/烤炉，大灶只认大灶，蒸笼/烤炉各自认）。`Recipe` 加 `requiredStation` / `alternateStation`（默认 `None`，动态菜/招牌/副本/时令不设门槛），构造函数末尾追加可选参数、旧调用不用改。
> 2) 菜谱 **10→12 道**：土灶档 3 道（白粥/阳春面/清炒时蔬）；大灶档 3 道（红烧肉/醉鱼/花雕鸡）；**蒸菜 2 道（`steamed_pork` 粉蒸肉 18 两、`osmanthus_cake` 桂花糕 15 两，毛利 11，压独家菜 12+ 之下）只认蒸笼**，排在家常末尾、独家之前（独家仍占目录最后 4 位，`CheckExclusiveMenu` 的倒序取法不动）；独家 4 道只叠「有火（Stove 档）+ 敬重」，**炭火烤肉 required=BigStove / alternate=Grill**（烤炉可提前顶替，仍守邪派敬重锁）。
> 3) 家具：`FurnitureData` 加 `kitchenStation` / `nightGuardBonus`；`FurnitureCategory` 末尾加 `KitchenGear`（归「厨房」页签）。新资产 **`steamer_01` 蒸笼**（1×1、70 两、2 级、后院）、**`grill_01` 烤炉**（1×2、100 两、3 级、后院）、**`doghouse_01` 狗窝**（1×1、45 两、1 级、后院、夜防 +15）；`stove_01`→Stove、`stove_02`→BigStove、`lantern_01`→夜防 +10；蒸笼/烤炉**不挂 Kitchen 标签**（不算「多一口灶」、不出菜提速）；三件新家具的形状进了 `FurnitureShapes.json`、prefab/资产/数据库由脚本生成并入库（总家具 21 件）。`InnFurnitureInfo.FunctionText` 写「后厨设备：蒸笼」「院子夜防：摸店 −15%」。
> 4) **开局配置加后院土灶**（`InnStarterLayout`：`StarterPlacement.zone`，土灶落后院 (0,0)，`Items` 7 件 / `BuildLayout(hall, courtyard)`；`FurniturePlacer.PlaceStarterLayout` 按区取网格）—— 新局只有土灶 = 只能卖 3 道家常（验收口径）；仍是 starter 不可卖/不可拆。后院/二楼其余仍靠玩家置办。
> 5) 菜单三路径同口径：`InnMenu.SetStationCheck`（导演注入 `recipe => KitchenStationRules.Satisfied(recipe, YardStationMask())`，只认 `zone == Courtyard` 的家具；为 null 时自检不受影响）；`Toggle` 设备不够拒并写「XX做不了（需 大灶，去后院落一口设备）」；`EnsureValid` 摘菜并补足下限（一口灶都没有时菜单清空、补回土灶恢复 3 道）；`PickFor` 跳过设备不够的菜；`MenuPanel` 整行压暗写「需 XX」，可做时在 tag 后带工位名。`FurniturePlacer` 的 `AddFurniture` / `RemoveFurniture` 也发 `OnFurniturePlaced`，`InnDirector.HandleFurnitureChanged` 立刻 `menu.EnsureValid()`（上架后拆灶/拆蒸笼自动摘菜）。
> 6) 院子夜防：`InnNightActionRules.RaidChance(counterChance, yardGuardBonus)` 唯一判定口（对手摸店率 − 院子加成，加成封顶 `YardGuardMaxBonus = 0.25`，结果夹硬下限 5% / 硬上限 75%；对手本来不来仍 0）。与设计稿原文「守夜成功率 +10%/+15%」的落地差异：**守夜行动本身仍必成（第 19 周口径不改）**，灯笼/狗窝的加成改成压「对手夜里摸店的概率」（`BeginNight` 掷骰、`DescribeNightRival` 文案写「夜里 25% 摸店（院子夜防 −25%）」、`SettleCounterRaid` 结算都走 `RaidChanceFor`）。院子空着 = 加成 0：黑风栈 35%、拼命 70% 等现状数值一分不变。
> 7) 未做 / 留作开放项：蒸笼/烤炉的「+1 菜位上限」（在售 3–5 道硬边界未动）；招牌研发的「蒸笼或烤炉至少一座」后厨门槛；经济重平衡（初始土灶让 Phase 2 风险 B 的家具总价再变，留给 Phase 6 重跑 `EconomyCheck` / `playtest_sim.py`）；人工实机跑「新局 3 道 → 买大灶 → 菜单解锁硬菜」。
> 8) 自检：新增 `InnKitchenStationSelfTest`（150 条：工位标注、`KitchenStationRules`、菜单装/拆设备、`PickFor`/`EnsureValid`、开局土灶、真实资产/外观/页签、`RaidChance` 边界与反击结算）；旧断言同步（`InnKitchenSelfTest` 12 道 8 家常、`InnNightSelfTest` / `InnRecipeLabSelfTest` 12 道、`InnZoneSelfTest` 家具 21 件 + starter 7 件分区落位、`InnFurnitureSelfTest` 种类 ≤24 与 starter 分区），`DataIntegrityCheck` 全过。

### Phase 6 — 数值重平衡 + 文档
- 重跑 `EconomyCheck`（风险 B：初始免费家具让总价 875 → 约 600 出头，目标 4 天买齐要重算）、`playtest_sim.py`、`Tools/客栈/经济速率体检`；调初始银两/设备价/扩建客流。
- 更新 `AGENTS.md`（速查链路写 Prep/Open/打烊、三区、设备菜谱、存档 v12）、`README`、`doc/ui-system.md`、`doc/story-*` 中受影响的步骤。
- 验收：经济体检不再报风险 B（或给出新的合理区间），仿真 A/B/C/D 全过。

> **实现状态：已完成**（2026-12-23，全量自检 **35/35 PASS**）—— 结论是「不改数值，先校准标尺」。
> 1) 旧口径为什么失真：Phase 2–5 把家具 18→21 件、开局自带 7 件免费、对街两家→三家，旧的「满配 360 两 / 2.11 天回本」不再对得上。`EconomyCheck` 按真实规则重定标：起始取默认剧本 `InnScenario.Roadside`（150 两 / 声誉 45）；对街 `AverageStolen` 对 `InnRivals` 三家做 10 天平均（6 位分走 2、8 位分走 2 → 玩家到手约 4–6 位）；玩法件 `IsPlayable` = 有标签 或 `kitchenStation != None` 或 `nightGuardBonus > 0`（21 件里 20 件，蒸笼/烤炉/狗窝/灯笼都算）；家具总价按 `InnStarterLayout` 同 id 抵掉开局自带（−69 两）；收入毛 × 0.85（三家对手下仿真 3a 第 1 天 110 → 第 4 天 150）再扣工钱 10 与进货 `DailyRestock × UnitPrice` → **净日均 80 两**。
> 2) 风险 B 改两层口径：核心套件（8 床 + 屏风 + 兵器架 + 1 椅 = **300 两**，桌椅/土灶开局自带不计）→ 300 / 80 ≈ **3.7 天**，落在 2–8 天区间且贴近 4 天目标，报「✓ 量级合理」；全部玩法件 **1100 两 ≈ 13.7 天**是收集向长线，不进判定。起始可行性：首日 150 两凑不齐 4 床全套（215 两 = 4 床 + 屏风 + 兵器架 + 地毯），必须取舍。
> 3) 调参结论：**不动任何 `InnConfig` / 家具价 / 扩建数值** —— 核心套件 3.7 天、中级客栈（Lv3）约 30 分钟都在目标区间。体检的调参建议改为「目标 4 天 → 需要净日均 75 两，超出 15% 才提示降初始银两」，留着以后改数值时有尺子。
> 4) `Tools/playtest_sim.py` 同步：`STARTER_OWNED` 开局注入 7 件（免费 156 两）；`STATION_MASK/FIRE_MASK` + `station_mask/station_has/station_satisfied` 复刻 `KitchenStationRules`、`pick_dish(..., station=)` 跳设备不够的菜；`WISHLIST` 带分区三元组（大堂 1 椅、二楼 8 床 + 屏风 + 兵器架，总价 300 两）；对手补第三家黑风栈；菜单固定布局土灶改大灶（`stove_02`）。200 次复跑：裸开 0 入住 → 2 床 2.0 人/日 → 3a 第 3 天 4.7、第 4 天 5.4 人/日；满配净 169 两/日、1.77 天回本、第 4 天补齐（余额 302）；3b 开局先扩建纯亏（第 3 天收入 42、余额 45）；第 4 轮第 5 天两扩收入 212、余额 358；空间三区各 25 格（大堂 8/25、二楼 19/25、后院 2/25，二楼是硬约束）；菜谱最高档 B/C/D 并列 +45 两/日、最差 E +10。信号 A/B/C 全过。
> 5) 文档：`README.md`（三区 5×5、操作表、Phase 1–6 摘要）、`AGENTS.md`（新增 Phase 6 段；经济速查改 21 件 / 核心套件 300 两 / 净日均 80 / 3.7 天；仿真段加 Phase 6 口径）、`doc/playtest_sim.md`（Phase 6 复查段）、本节、`doc/night-competition.md` / `doc/faction-favor.md`（菜谱 10→12 道）、`doc/demo_scope.md`（三区 5×5 现状注记）。
> 6) **未做 / 留口径**：§9 拍的「大堂 7×7 + 按区扩建（大堂 7→9 / 二楼 5→7 / 后院 5→7）」**未落代码**，仍是三区各 5×5 + 扩建只放大堂单网格 —— 牵动 `InnZoneManager.DefaultZoneGridSize`、`InnStairs.Cell (4,0)`、`InnExpansion` 单网格、`InnShellLayout`/烘焙与三份 NavMesh，留作开放项（要做单独一轮）。蒸笼/烤炉 +1 菜位、招牌研发后厨门槛仍是 Phase 5 开放项。（→ 已由下条 7) 收尾落地）
> 7) **收尾（2026-12-23 同日，全量自检 36/36 PASS）**：§9 拍的「大堂 7×7 + 按区扩建」已落代码 —— `InnConfig` 默认大堂 7×7 / 二楼·后院 5×5、`expandMaxTimes=2`、`expandStep=1`；`InnZoneManager.DefaultHallGridSize=7×7`；`InnStairs.CellFor(zone)`（大堂 (5,1)、二楼 (4,0)，世界位同为 (2,-2)）；`InnExpansion` 按区扩建、价格按三区累计次数涨（80/120/160/200/240/280）、`F8` 重开三区各自缩回基准；环境壳与离线烘焙改 7×7（178 零件、`--check` 通过；NavMesh 上限 9×9 不变，无需重烘）；存档 **v14**（`secondFloorGridWidth/Height`、`courtyardGridWidth/Height`，旧档 5×5 忽略并告警）；HUD 显示「等级｜区名 尺寸」与「扩建{区} N 两」；开局 7 件搬进 7×7；新增 `InnZoneExpansionSelfTest`（47 条）→ 36/36 PASS；仿真 200 次复跑数值结论不变（大堂 49 格、二楼 / 后院各 25 格，二楼 19/25 仍是硬约束）。蒸笼/烤炉 +1 菜位、招牌研发后厨门槛仍留作开放项。

### Phase 7 — 全量回归
- `Temp/selftest_report.txt` 全组 PASS；`DataIntegrityCheck`、`InnShellBaker.Verify`、`check_unity_project.py`、`check_furniture_prefabs.py`、`bake_inn_shell_environment.py --check` 全绿。
- 人工验收：新局→准备→布置→开门→打烊→夜→次日；二楼入住；后院设备改菜谱；Esc/切区/存档重载。

## 9. 风险与待拍板

**风险**
1. **NavMesh 三层**：旧 `NavMeshBuilder` 单数据 → 按区拆份/过滤，二楼不烘时只能退化直线走（体验差）；预制体烘焙脚本要跟着改。
2. **单网格假设牵动面**：`FurniturePlacer.gridSystem`、`InnShell.BindGrid`、`LayoutSaver`、`InnRoomLayout`、`PlacementPreview`、`CameraController` 都默认「一个场景一个网格」，Phase 1 要一次改干净。
3. **经济**：初始免费家具 + 餐位口径改动会动餐费阶梯与「风险 B」，必须 Phase 6 重跑仿真，不能拍脑袋。
4. **存档兼容**：v11→v12 迁移做不干净会让老档花屏/丢家具；考虑「读旧档提示重开」的退化选项。
5. **范围**：三区 + 设备菜谱一次做完体量大，Phase 1–3 是必做核心，Phase 4/5 可分批上线（后院先只做厨房数值、二楼先只做区域）。

**待拍板（默认取本文件建议值）**
- 区域尺寸：大堂 7×7（可扩 9×9）、二楼 5×5、后院 5×5 —— 是否按此？
- 初始配置是否只有「1 桌 4 凳 1 柜台」，二楼/后院全空？（默认是）
- 厨房是否新增 2 道蒸菜把静态表从 10 扩到 12，还是设备只锁现有 6 道家常菜？（默认扩到 12）
- 扩建是否改成按区分别扩建（推荐），还是保留单次全局扩建同时三区各加一格？
- 二楼客人动线：楼梯点传送到二楼（省事）还是建真楼梯走上去（费事但好看）？（默认传送 + 淡出）
