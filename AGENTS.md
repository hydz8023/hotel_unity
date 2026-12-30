# AGENTS 指南（hotel_unity）

> 本文件是**唯一权威**的工程约定与实现状态说明。`AGENTS.slim.md` 已合并进本文件，`CLAUDE.md` 仅为 Claude Code 的工具入口镜像。
> `doc/` 内为参考文件（策划、排期、审计、UI 设计），与代码不一致时以源码为准并同步修正文档。

## 项目概览

该仓库是一个 Unity 项目，核心目标是实现客栈场景中的网格化家具摆放系统，并在此基础上验证「布置即决策」的经营玩法（策划见 [doc/idear.md](doc/idear.md)）。

当前顶层结构：

- `Assets/`：游戏资源与玩法脚本。运行时 C# **统一在 `Assets/script/`**（含相机控制），目录大小写已统一，不存在 `Assets/Script/`。
- `Assets/Editor/`：编辑器工具（家具生成器、UI 面板代码生成器）。
- `Assets/Prefabs/UI/`：UI 面板预制体。
- `Assets/Prefabs/Environments/`：环境（客栈外观）预制体，运行时由 `InnEnvironmentManager` 进入游戏后实例化。
- `Assets/Resources/InnEnvironmentCatalog.asset`：环境目录，新增/切换环境只改预制体与这张表。
- `ProjectSettings/`：Unity 工程级配置资源。
- `.vscode/`：本地编辑器与调试配置。
- `doc/`：参考文档，职责见「文档索引」。
- `doc/unity-skills/`：Unity skills 参考副本（9 个 skill + 适配表，**写 Unity 相关代码前先看 `doc/unity-skills/README.md`**；面向 Unity 6.x，本工程为 2022.3，按适配表取舍）。
- `hotel_unity.slnx`：C# 工具链使用的解决方案文件（自动生成）。

## 速查

**核心链路**：拖拽/商店购买 → `GridSystem.SnapToGrid` 吸附（左下角为逻辑原点 `(0,0)`）→ `IsPositionAvailable` 校验 → 材质反馈 → `FurniturePlacer` 改已放置列表（唯一真源）→ `RebuildGridOccupancy()` 整表重建占用 → `LayoutSaver` 持久化。调试时 `OnDrawGizmos` 绘制网格并标注每格 `(x,z)`。

**UI 链路**：场景挂 `UIManager` → 启动先打开主界面（`MainScreenPanel`）→ 点「开始经营」经 `UIManager.EnterGame()` 关闭主界面并打开 HUD（HUD 打开后 `InnEnvironmentManager` 再按环境目录实例化默认环境）→ `Refresh<HUDPanel>` / `ShowPanel<DailyReportPanel>` 注入数据 → Popup（`pauseGameplay=true`）打开时 `InputMode=UIOnly`，摆放/预览/相机经 `GameInputGate` 暂停 → Esc 先关栈顶 Popup（`closeOnEscape=false` 的面板除外），再处理拖拽/预览取消。**建造入口**：HUD 的「建造」按钮（`btn_build` → `HUDPanelBase.buildButton`）→ `UIManager.ShowPanel<BuildPanel>()`（预制体 `Assets/Prefabs/UI/BuildPanel.prefab`，两级选择：`tra_typeStep` 列建筑类型 → `tra_itemStep` 列具体建筑）→ 点建筑只走 `InnBuildRules.Check`（与商店共用的纯逻辑：等级 → 预制体 → 银两）→ `RequestClose()` 后 `PlacementPreview.StartPlacement`，落位成功才由预览扣银两；面板不碰占用表、不写存档。预制体与 `btn_build` 由 `Tools/gen_build_ui_prefabs.py` 生成（`UIManager.buildPrefab` 已接场景）。

**难度与事件链路（第 17 周）**：主界面选档 → `PlayerPrefs["InnDifficulty"]` + `PlayerWallet.ApplyDifficulty`（开局银两），工资在 `InnDirector.PayrollRates` 一处套倍率、耐心在 `Guest.Initialize`，挑剔客权重与事件率/后果也从 `InnDifficultyTable` 读。**基准档「江湖掌柜」六系数必须全 1**。`StartDay` 先抽 8 条势力事件、没抽到才抽 10 条经营事件（同日只弹一类，共用 `FactionEventPanel`），面板点击只调 `InnDirector.TryResolveEventOption` 分流。经营事件的正邪后果写进 `InnAlignment`（−100~+100，只由选项改），回报是正/邪派抽客权重 ±20% 与踢馆帮腔；**踢馆唯一判定 `InnGuard.CanIntercept(onDuty, armories)`：在岗 + 兵器架**。存档 version 8（`alignment` + `eventSeen`）。

**任务与图鉴链路（第 18 周）**：委托表 `InnQuestCatalog`（主线 8 条 + 支线 7 条，共 15）→ `InnQuestLog` 只推进度（`RegisterServe` / `RegisterDay` / `RegisterMilestone` / `RegisterEvent` 四个入口，**快照类目标覆盖不累加**）→ `InnQuestBoard` 只发奖（银两走钱包、家具进待领队列按 `G` 落位）。**章节门在 `InnQuestLog.RefreshLocks` 一处**：第 N 章要等第 N-1 章全完成，`requiresId` 是支线链的同一套锁。图鉴 `InnCodexBook`（客人按「来过店里」、家具按「摆过」，PlayerPrefs 跨局）+ 成就 `InnAchievementCatalog` 12 条（判定是纯函数 `InnAchievementRules.Check`，`InnProgressBoard` 每 0.5 秒拼一份 `InnProgressSnapshot` 去评）。`I` 开 `CodexPanel`（只读，代码搭）。


**夜间竞争链路（第 19 周）**：`EndDay` 的日结面板关闭后 → `InnDirector.BeginNight()` 按「**说书人在岗 或 等级≥3**（取或、不叠加到 3 点）」算当夜 1–2 点，`InnNightPlan` **每夜重置不累积** → 自动弹 `NightPanel`（代码搭，字母键全占，调试用 `F10`；Esc 关掉=睡觉，`HandlePanelClosed` 兜底 `EndNight`，否则 `while(nightActive)` 卡死日循环）→ 按钮只调 `TryNightAction(type, rivalIndex)`，**门槛全过才扣点** → 成功率与损益只走 `InnNightActionRules.Chance` / `InnNightSettlement`（偷菜 35% + 轻功/刀法每级 10% − 对手每高 10 声誉 6%；造谣 45% + 说书每级 8%；**硬上限 75%、下限 5%**；警觉只次日一夜且成功率减半）→ 失败**只扣声誉、不罚银两**（`InnNightSettlement.Result` 结构里就没有银两字段，别加）。偷成的副本菜进 `InnStolenRecipeBook`（`RecipeCatalog.SetStolenBook` 动态层，`ById` 多查一层；静态 `All/Count` 仍是自检钉死的 12 道），**占在售 5 道名额、权重 ×0.8、售价 ×0.9、不进独家菜体系**。`FactionEventCatalog` 里已有的「菜谱失窃」事件与玩家偷菜不冲突：顺序是**日结 → 夜间 → 次日事件**，且 `rivals.AdvanceDay()` 必须在夜活之后（否则面板成功率与结算用的对手声誉不是一个数）。存档 **version 9**（`nightAlert` = `对手序号:天数`、`nightStolenRecipes` = `stolen_0|...`），旧档空串 = 没干过夜活；副本菜 id 与行动 id 发布后不要改。详见 [doc/night-competition.md](doc/night-competition.md)。**v1.1 方向二（夜战扩展）**：第 4 种行动「收买」`Bribe=3` 花 `BribeCost`（12 两）必成压对手声誉 6 点、不反噬不惹警觉，钱在扣点前校验、扣点后 `TrySpend`；对手声誉 ≤ `InnRival.RetireReputation`（10）即关门退场 —— 不再涨声誉、`TakeGuests` 跳过、夜袭不掷它、夜里被压到关门的来不及出手；退场**不落盘**（按声誉判断，存档仍 v11）。面板四个按钮一排、目标自动跳过关门者、全关门时夜里只能睡觉。详见 [doc/v1.1-night.md](doc/v1.1-night.md)。**v1.1 方向三（对手阶段）**：声誉 ≥80「扩张」（基准份额 +2%）、≤25「拼命」（基准 +4%、夜袭 ×2 封顶 100%）、≤10「关门」优先于拼命；阶段只在 `InnRival.Mood` 一处判，`EffectiveStealBase`/`EffectiveCounterChance` 供 `StealRate` 与 `InnDirector` 掷骰/结算用，不落盘。详见 [doc/v1.1-rival-mood.md](doc/v1.1-rival-mood.md)。


**竞争与菜谱链路（第 20 周）**：`InnRivals.CreateDefault()` **三家**——悦来（70，老店）、醉仙楼（55，长得快）、**黑风栈**（40，基准 9%、日涨 2.4、记仇 ×1.5、夜里摸店 35%）——`InnConfig` 里每家的 `grudge/counterChance` 都在，改数值只改配置。`BeginNight` 按名单顺序掷「今夜谁来」，第一家命中即停；睡觉或点数耗尽**都汇到 `SettleCounterRaid()`**（`raidSettled` 防重复扣声誉）→ 守夜把 Stolen 改成 **Blocked（不掷第二遍骰）**；被偷只扣声誉 2–3 + 对手 +1 + **`RumorBook.MarkUnread("night_theft")`**，没有银两字段、不许静默扣 → `rivals.AdvanceDay()` 在结算之后。菜谱三条动态线都走 `RecipeCatalog.SetDynamicBook`（静态 `All/Count` 仍是 12 道）：`InnSignatureRecipes` 研发招牌（60 两 + 酒肉各 2，售价 21 / 14.4s / 权重 ×1.25，**必须强于副本菜 16 / 16s / ×0.8**）、6 天一轮时令菜（`StartDay` 换季并 `menu.EnsureValid()`，**不落盘**）、`InnRecipeMastery`（4 道升 1 级，上限 3，每级出菜快 8%，`PumpKitchen` 用队首菜的系数除时间）。排行 `InnDishRanking.FlowBonus` 只由「在售菜 + 火候」算：`round(price/4) + 招牌3 + 时令2 − 副本2 + 火候级`，均分 ≥4.5 给 +1、≥7.0 给 +2，开局三家常为 3 分不给；`StartDay` 加到客流上下限、日结同一函数归因。`MenuPanel.RebuildRows` 按 `KnownRecipeIds()` 重建——副本/招牌/时令菜都能点上架。存档 **version 10**（`researchedRecipes` 只存研发菜、`recipeMastery` 存 `菜id:次数`），旧档空串 = 没研发过。详见 [doc/competition-recipes.md](doc/competition-recipes.md)。


**包打听与主线链路（第 21 周）**：包打听**不是第 6 个岗位**（不进工资表、不领日薪）—— 乞儿链三步（`beggar_feed`→`beggar_ear`→`beggar_guard`）全完成后在账房 `Y` 面板「请乞儿入行」免费入职，门槛纯函数 `InnAnalystBook.CanHire` 一处判定。天亮 `StartDay` 在**分客之后**调 `PushMorningIntel()`：没雇只提示门口有 N 条闲话（旧风闻最多 1 条），雇了读 `nightBook.LastNightReport`（判定真源仍是第 19/20 周夜间结算，不在这里重做）+ 逐家点名今晨被抢几位，`nightIntelCount++` 随存档走。**主线 5 章**（`InnStory.ChapterCount=5`，委托 15→19、主线 8→12）：第 4 章「请包打听 / 收 3 份动向」`requiresId` 引用乞儿链尾，新增目标 `AnalystHired`/`NightIntelRead`；第 5 章「声誉 90 / 结局」。章节门仍只在 `InnQuestLog.RefreshLocks` 一处，扩章只加数据。**结局**三条（侠义/邪道/中立）只看 `InnAlignment` 的 ±35（`InnEndingRules.Decide`），**不看好感**——好感是四本势力账，正邪才是玩家选出来的立场；第 5 章委托完成时 `InnQuestBoard.Grant` 通知导演裁定，触发看委托、分支看正邪。**开局剧本**两个：`InnScenario` 只改银两（150/90）与声誉（45/60），剧本给基准、难度再套系数（`PlayerWallet.scenarioSilverOverride`，不改 Inspector 的 `initialSilver`），剧本 id 随存档走、读老档写回 PlayerPrefs。存档 **version 11**（`analystState`/`scenarioId`/`endingId`/`nightIntelCount`），旧档空串兜底。详见 [doc/story-ch5.md](doc/story-ch5.md)。

**三区（Phase 1，设计稿 [doc/zone-prep-redesign.md](doc/zone-prep-redesign.md)）**：客栈拆成 大堂 / 二楼 / 后院 三块独立网格（`InnZoneId { Hall=0, SecondFloor=1, Courtyard=2 }`，枚举值写存档发布后不可改）。场景原有 `Plane` 网格做大堂（**9×9**，y=0、中心 (0,0)，`DefaultHallGridSize`）；`InnZoneManager`（场景对象，Awake 调 `BuildZones`）运行时建 `Zone_SecondFloor`（y=3.2、中心 (0,0)、`DefaultSecondFloorSize=9×9`）与 `Zone_Courtyard`（y=0、中心 **(-2, 0, 7.87)**、`DefaultCourtyardSize=5×5`；2026-12 合体：后院前墙贴住大堂背墙外沿 z=4.93、院门 (1,0) 与大堂后门 (1,8) 世界 x 对齐，`DefaultCourtyardOrigin=(-2,0,7.87)`）（各带 `GridSystem` + `InnZone`）。`GridSystem` 世界坐标一律用 `BaseY => transform.position.y`（吸附/取格/入口/Gizmos 都抬到分区地面）；**老系统（导演、包打听、壳、环境）只认大堂网格，统一调 `InnZoneManager.ResolveHallGrid()`，不许再 `FindObjectOfType<GridSystem>()`**（Phase 6 起 `InnExpansion` 按区取 `InnZoneManager.GetGrid(zone)`）。切区只走 `InnZoneManager.Switch(id, focusCamera=true)`：先 `FurniturePlacer.CancelActiveDrag()`、再 `CameraController.FocusZone`（编辑模式 / `focusCamera=false` 时不动相机），最后发 `OnZoneChanged`。**同屏剖层（A 方案，2026-12）**：三区不再各自隐藏、**页签 `InnZoneTabBar` 与数字键 `1/2/3` 已删**——规则只在 `InnZones.IsSecondFloorShown(active)` 一处：大堂 + 后院永远同屏可见，二楼只在当前操作二楼时展开（壳与二楼家具同步显隐，`InnEnvironmentManager.ApplyZoneVisibility` / `FurniturePlacer.RefreshZoneVisibility`）。切区入口三条：① 空地/家具点击 `FurniturePlacer.HandleGroundClick` → `InnZoneManager.TryPickZoneCell(ray, out zone, out cell)` 命中哪块网格就切哪区（二楼未展开时不参与点选），命中楼梯格（`InnStairs.IsStairCell`，大堂/二楼 `(7,1)(7,2)`）则上下楼；② 点中家具 `TrySelectFurniture` 跨区自动 `Switch` 再拖；③ 放置预览悬停 `PlacementPreview` 调用 `Switch(hoverZone, false)` 静默切到允许区。环境预制体多了 `SecondFloor` / `Courtyard` 两个子根（各挂 `InnShell(zoneIndex)`，localPosition 与 `InnZoneManager.Default*Origin` 一致；`InnShellLayout.BuildFor(style, zoneIndex, …)` 一份入口给烘焙/扩建/自检），由 `InnShellBaker.Bake/Verify` 与 `Tools/bake_inn_shell_environment.py`（dump 三区零件）一起维护；运行时 `InnEnvironmentManager` 按分区绑网格并显隐 `Shell`（大堂/后院恒显，二楼随当前区）。家具带 `FurnitureItem.zone`，`FurniturePlacer` 只允许操作当前区家具、按区建占用表，切区/添加/读档后 `RefreshZoneVisibility`：大堂+后院家具恒显、二楼家具随二楼展开。存档 **version 12**（`PlacedFurniture.zone` + `y`，旧档缺省 0=大堂），`LayoutHistory` 的克隆与判等比 `zone/y`。自检 `InnZoneSelfTest`（枚举、v12 往返、克隆判等、BaseY、BuildZones/Switch、点选切区 `TryPickZoneCell`、楼梯格、页签已删、预制体三区子根）

**同福环境与固定占位（V2，设计稿 [doc/tongfu-inn-layout.md](doc/tongfu-inn-layout.md)）**：`Assets/Prefabs/Environments/InnEnvironment_Tongfu.prefab` 经 `InnEnvironmentCatalog` 切换（`Default` 仍是默认，`Tongfu` 条目 `style:1`），预制体 `InnShell.layoutStyle` 与条目 `style` 一致；`InnEnvironmentManager.Show` 把 `style` 写进三区网格（`InnZoneManager.SetReservedStyle` → `GridSystem.reservedStyle`）。**固定占位表 `InnReservedCells`**（只对 style=1 生效，`GridSystem.IsPositionAvailable` 拦截）：大堂/二楼楼梯 `(7,1)(7,2)` + 大堂后门 `(1,8)`、后院 `(3,3)(4,3)(3,4)(4,4)(4,2)(0,4)(1,0)`；清风（Default）无预留格。同福壳（同屏剖层后）：大堂 162 件（门楣「同福客栈」匾额、**背墙 1.05 m 矮墙 + 后门洞 (1,8) 红门帘**、**菜单牌 / 酒架移到 +X 右墙**、关公像、楼梯 (7,1)(7,2) 10 级踏步、梯侧酒缸；去掉了背檐/屋面免得挡后院）、二楼 123 件（5 间房位矮隔断 + 门洞：上排 3 间 3×4、下排 2 间 3×3、走廊 z=3/4、梯厅 + 楼梯口）、后院 51 件（灶棚 2×2、井 (4,2)、磨 (0,4)、院门 (1,0) 对齐后门）。清风（Default）同样改矮背墙 + 后门洞 (1,8)、院门对齐 (1,0)、匾额挂到正面门楣、去掉外圈院墙与背檐（大堂 104 件 / 二楼 58 件 / 后院 40 件）。烘焙 `python Tools/bake_inn_shell_environment.py [--prefab Default|Tongfu|all] [--check]`、菜单 `InnShellBaker.Bake/Verify`，Dump 支持 `--style`/分区尺寸。已进 `SelfTestRunner`；全量自检可不开编辑器跑：`Unity.exe -batchMode -projectPath <工程> -executeMethod SelfTestRunner.RunAll -logFile Temp/batch_selftest.log -quit`（`RunAll` 发现场景里没有 GridSystem 会自动打开 StartScene）。

**初始配置与分区限制（Phase 2）**：`FurnitureData.allowedZoneMask`（位掩码：1 大堂 / 2 二楼 / 4 后院，**0 = 不限、兼容老资产**）是「什么家具只能摆哪」的唯一真源 —— 桌椅/板凳/柜台只在大堂；床/屏风/兵器架在二楼；灶台/大灶/橱柜/货架在后院；地毯大堂+二楼；花瓶/灯笼不限。**新增 `stool_01` 板凳**（1×1、Dining、餐位 1、9 两，大堂）；**`table_01.diningSeats` 4→1**（开局 1 桌 + 4 板凳 = 5 餐位，对齐 `EconomyCheck.startSeats`）；**`counter_01` 从 260 两 / 4 级降为 60 两 / 1 级的「掌柜工位」**（4 级的「新货」位交给 `weapon_rack_02` 刀枪架，保证每级都有新家具解锁：2 级雕花床/方桌/橱柜/货架、3 级大灶/灯笼、4 级刀枪架）。开局自带家具在 `InnStarterLayout`（纯数据：大堂 1 木桌 + 4 板凳 + 1 柜台，格坐标；`InnDirector.Start` 经 `FurniturePlacer.EnsureInitialLayout()` 无档摆 starter / 有档读档，`F8` 清档后 `PlaceStarterLayout` 重摆，读档按钮无档不再清空现有布置）；starter 免费、可移动旋转、**不可卖/不可拆**（按 id 识别，`RemoveFurniture` 与 Delete 键拦截）；板凳参与落座（`chairSpots` 优先于桌子）与跑堂歇脚。商店 `ShopPanel` 与 `BuildPanel` 按当前区过滤（`InnBuildRules.CollectCategories/CollectItems(…, zone)`、`Check(…, zone)` 先报 `WrongZone`，底部 `ZoneFilterHint` 提示切区）；`PlacementPreview` 落位/预览校验分区，委托奖励落到别的区时自动 `Switch`、放置中切到不允许的区自动取消（奖励回队）；家具功能行写「仅可摆：XX」。大堂基准 7×7 与按区扩建（大堂 7→9 / 二楼 5→7 / 后院 5→7）在 Phase 6 收尾落地（见下段「三区尺寸与按区扩建」）；Phase 2 时存档仍 **v12**（starter 不落盘），Phase 4 升至 **v13**（房间记录带 `zone`），Phase 6 升至 **v14**（二/后院网格尺寸）。

**准备—开门—打烊（Phase 3，设计稿 [doc/zone-prep-redesign.md](doc/zone-prep-redesign.md)）**：`InnDayPhase { Prep=0, Open=1, Settle=2, Night=3 }`（只活在内存、不落盘；读档 / `F8` 回到第 1 天 Prep）；`InnDayFlow` 是阶段判定的唯一真源（`CanSpawnGuests` / `CanRaiseEvent` / `CanOpen` / `CanCloseEarly` / `CanToggleBusiness` / `Next` / `Label` / `ActionLabel` / `CloseConfirmText`，`EarlyCloseRepPenalty = 0`）。`DayLoop` 改为 **`BeginPrep → WaitForOpen → OpenDay → WaitForDayEnd → EndDay`**：`BeginPrep` 只做计数器归位 / `RefreshCandidates` / 换时令菜 + `dishFlowBonus` / 同步今日食材单价与库存容量，**不放客、不扣工钱、不备料、不抽事件、不摇客流**；点「开门营业」（HUD 右下角代码搭的 `InnBusinessBar` 大按钮或 `F3` → `InnDirector.ToggleBusiness()`；开着任何 Popup 时拒绝并 toast）才进 `OpenDay`：付工钱 → 备料 → 摇客流 + 对街分流 → `PushMorningIntel` → 说书人增量 → `dayRunning=true` 开始放客 → 抽事件（事件没答完不放客）；没摆床只 toast 提示不拦开门。营业态按钮变「打烊」，`RequestCloseEarly` 先弹确认（`InnBusinessBar` 确认蒙层，Esc = 再等等；文案写明在店人数 / 厨房压单 / 不额外扣声誉），确认后 `CloseDayEarly`：停放客、在店客人 `ForceDismiss` 无惩罚离场、厨房剩余单交 `FlushKitchenBeforeReport` 按清算规则处理（`closeRequested` 让 `WaitForDayEnd` 不等厨房自然压完）；不额外扣声誉。`EndDay` 置 `Settle`、日结关掉后 `BeginNight` 置 `Night`、次日 `BeginPrep` 回 `Prep`；`EndDayNow` 与 `CloseDayEarly` 同一路径。HUD 快照加 `phase / phaseLabel / forecastText / businessLabel / canToggleBusiness`；准备行由纯函数 `InnDayForecast.Compute/Describe` 算（本镇客流 = 基准 + 扩建 + 等级 + 排行 + 今日变数；对街走 `EstimateRivalsTake` 只读预估、不改 carry 池；工钱走 `InnPayroll.TotalWage`、备料走 `InnInventory.RestockCost`；包打听在岗时第二行带昨夜动向），营业态显示「已到 / 目标 / 在店 / 厨房压单」。自检 `InnPrepSelfTest` 已进 `SelfTestRunner`。

**二楼住宿（Phase 4，设计稿 [doc/zone-prep-redesign.md](doc/zone-prep-redesign.md)）**：房间只认**二楼里的床** —— `PlacedFurnitureInfo` / `InnIndoorSpot` / `RoomInfo` 都带 `zone`，`InnDirector.GetSnapshot` 每件家具按自己分区的网格算格坐标与到入口距离（椅子/桌子餐位仍只认大堂），`InnRoomLayout.Build(placed, quietDistance, hangs, requiredBedZone)` 传 `SecondFloor` 过滤，**归房家具必须和床同区**（大堂地毯不算二楼床头），`RoomKey(zone, x, z)` 大堂沿用 `x_z`、二楼写 `1_x_z`。存档 **v13**：`RoomRecord.zone`；读 v13 之前的旧档时 `FurniturePlacer.LoadAllFurniture` 把大堂里的旧床与旧挂牌一并迁到二楼（同格坐标、y 换二楼地面）。楼梯口按区给格（V2）：大堂 9×9 与二楼 9×9 统一 `(7,1)`（`InnStairs.CellFor(zone)` 唯一入口；旧名 `CellX/CellZ/Cell` 仍是二楼到达点，值同为 7/1），两者中心世界 XZ 对齐在 `(3.0,-3.0)`；写死格坐标，扩建（左下角不动、索引不变）后不跟着跑；`InnDirector.TryGetStairWorldPosition(id)` 按区取格换算世界坐标。二楼 NavMesh 单独烘 `Resources/InnNavMesh_SecondFloor.asset`（`InnNavMeshBaker.Bake` 同时写大堂与二楼，顶面 y=3.2），`InnNavMesh` 装两份互不相连的数据（`IsSecondFloorReady`）；没烘二楼时退化「直接落到床边」。客人动线（`Guest`）：分到二楼床边 → 先走到大堂楼梯口 → `ClimbStairsToSecondFloor` 关 agent 换 y 到二楼到达点 → 二楼 NavMesh 走到床边 → `Lie`；**在大堂座位吃完也会起身去二楼客房躺下再离店**（`TryHeadToRoomAfterMeal`，先 `ReleaseSeatOnly` 还座位）；离场反向下楼（二楼走到楼梯口 → `DescendStairsToHall` → 大堂走回门口）；跑堂只送到大堂楼梯口（`Guest.IsUpstairs` 后停跟）。跨区显隐：`Guest` 每帧按 `InnZoneManager.CurrentZoneId` 切 renderer/collider，`GuestBubble.SetZoneHidden` 同步藏气泡。无二楼床时 `BedsTotal = 0`，气泡/HUD 照旧报「没有床」。自检 `InnSecondFloorSelfTest` 已进 `SelfTestRunner`；v12→v13 版本断言已同步（`InnIntelSelfTest` / `InnRecipeLabSelfTest` / `InnZoneSelfTest`）。

**后院厨房与设备菜谱（Phase 5，设计稿 [doc/zone-prep-redesign.md](doc/zone-prep-redesign.md)）**：**设备决定可做哪些菜** —— `Recipe.requiredStation` / `alternateStation`（`KitchenStation { None=0, Stove 土灶=1, BigStove 大灶=2, Steamer 蒸笼=3, Grill 烤炉=4 }`），判定只在纯规则 `KitchenStationRules.Satisfied(recipe, presentMask)` 一处（土灶档 = 任意明火：土灶/大灶/烤炉；大灶只认大灶；蒸笼/烤炉各自认；`None` 的动态菜不设门槛）。静态菜谱 **10→12 道**：土灶档 3 道（白粥/阳春面/清炒时蔬）、大灶档 3 道（红烧肉/醉鱼/花雕鸡）、**蒸菜 2 道（粉蒸肉 18 两 / 桂花糕 15 两，只认蒸笼，替家常）**、独家 4 道仍只叠「有火 + 势力敬重」，炭火烤肉可用**烤炉**顶替大灶（`alternateStation`）。家具侧 `FurnitureData.kitchenStation`（只有后院设备算数，`InnDirector.YardStationMask()` 按 `item.zone == Courtyard` 拼掩码）与 `nightGuardBonus`；新增 **`steamer_01` 蒸笼**（1×1、70 两、2 级、后院、厨具分类 `FurnitureCategory.KitchenGear`）、**`grill_01` 烤炉**（1×2、100 两、3 级、后院）、**`doghouse_01` 狗窝**（1×1、45 两、1 级、后院、夜防 +15）；灯笼补 `nightGuardBonus=10`；蒸笼/烤炉**不挂 `Kitchen` 标签**（不参与「有没有灶」与出菜提速），老资产缺字段默认 0。**开局配置加后院土灶**（`InnStarterLayout.StoveId="stove_01"` 落后院 (0,0)，`StarterPlacement.zone` 分区落位，`BuildLayout(hall, courtyard)`；仍是 starter 不可卖/不可拆）—— 新局只有土灶 = 恰好 3 道家常可卖。`InnMenu.SetStationCheck(...)` 由导演注入（与 `SetUnlockCheck` 同一套委托，菜单仍是纯 C#）：`Toggle` 设备不够拒并写「需 XX」、`EnsureValid` 摘掉做不了的菜并补足下限、`PickFor` 跳除设备不够的菜；`MenuPanel` 整行压暗写「需 大灶/蒸笼」，`FurniturePlacer` 加/拆家具时发 `OnFurniturePlaced` → `InnDirector.HandleFurnitureChanged` 立刻 `menu.EnsureValid()`（拆灶自动摘菜）。**院子夜防**：`InnNightActionRules.RaidChance(counterChance, yardGuardBonus)` 是唯一判定口（对手摸店率 − 加成，硬下限 5%、硬上限 75%，`YardGuardMaxBonus = 25%`）；导演 `RaidChanceFor(rival)` 供 `BeginNight` 掷骰 / `DescribeNightRival` 文案（写「院子夜防 −N%」）/ `SettleCounterRaid` 结算；院子空着 = 加成 0 = 现状数值不变；守夜行动本身仍必成。自检 `InnKitchenStationSelfTest`（150 条）已进 `SelfTestRunner`，全量 **35/35 PASS**（旧断言同步：菜谱 10→12 道、家具 18→21 件、starter 6→7 件、`家具种类 ≤ 24`）。未做：蒸笼/烤炉 +1 菜位（3–5 道硬边界未动）、招牌研发的「蒸笼或烤炉」后厨门槛留作开放项。

**数值重平衡（Phase 6，设计稿 [doc/zone-prep-redesign.md](doc/zone-prep-redesign.md)）**：**不改任何玩法数值**，只把两套体检工具拉回 Phase 2–5 的真实口径。`Assets/Editor/EconomyCheck.cs`（菜单 Tools/客栈/经济速率体检，`SelfTestRunner` 经 `AppendExtra` 一起跑）：起始按默认剧本 `InnScenario.Roadside`（150 两 / 声誉 45）；对街改 `AverageStolen` 对 `InnRivals` 三家做 10 天平均（6 位分走 2、8 位分走 2 → 玩家到手约 4–6 位）；玩法件判定 `IsPlayable` = 有标签 或 `kitchenStation != None` 或 `nightGuardBonus > 0`（21 件里 20 件，蒸笼/烤炉/狗窝/灯笼都算）；家具段按 `InnStarterLayout` 同 id 抵掉开局自带（−69 两）；收入段毛收入按 0.85 折算（三家对手下仿真 3a 轮第 1 天 110 → 第 4 天 150）、再扣工钱 10 与进货 `DailyRestock × UnitPrice` → **净日均 80 两**；**风险 B 判定改两层口径**：核心套件 `coreTotal = bed_01×8 + screen_01 + weapon_rack_01 + chair_01 = 300 两`（桌椅/土灶开局自带不计）→ `coreDays = 300 / 80 ≈ 3.7 天`，落在 2–8 天区间报「✓ 量级合理（目标 4 天）」；全部玩法件 **1100 两 ≈ 13.7 天**只作收集向长线展示、不参与判定；调参建议改「目标 4 天 → 需要净日均 75 两，超出 15% 才提示降初始银两」。`Tools/playtest_sim.py` 同步：`STARTER_OWNED` 开局注入（1 桌 4 凳 1 柜台 + 后院土灶）、`STATION_MASK/FIRE_MASK` + `station_mask/station_has/station_satisfied` 复刻 `KitchenStationRules`（土灶档 = 任意明火）、`pick_dish(..., station=)` 跳除设备不够的菜、`WISHLIST` 带分区三元组（愿单 300 两）、**对手补第三家（黑风栈）**、菜单固定布局灶台改大灶（`stove_02`）。**200 次复跑**：第 1 轮裸开 0 入住；第 2 轮 2 床 2.0 人/日；3a 第 1 天 110 两 → 第 3 天 129 → 第 4 天 150（余额 302）、第 4 天补齐核心（含开局 7 件共 18 件、床位 5/8）；3b 开局先扩建纯亏（第 3 天收入 42、余额 45）；第 4 轮第 5 天两扩收入 212、余额 358；信号 A/B/C 全过（满配净 169 两/日 → 1.77 天回本；空间三区各 25 格、二楼 19/25 是硬约束）；菜谱模式最高档 B/C/D 并列 +45 两/日、最差 E +10。全量自检 **35/35 PASS**（体检报告不再报风险 B，输出「✓ 量级合理」）。


**三区尺寸与按区扩建（Phase 6 收尾 / V2 基准 9×9）**：**大堂基准 9×9、二楼 9×9、后院 5×5，按区各自扩建（最高 11×11 / 11×11 / 7×7）**。`InnConfig`：`gridSize`(9×9 大堂)、`secondFloorGridSize`(9×9)、`courtyardGridSize`(5×5)、`expandMaxTimes = 2`（每区各 2 次）、`expandStep = 1`；`InnExpansion` 改造为**按区**：`ZoneExpandCount(zone)` 由该区 `gridSize` 与基准反推，`ExpandCount` = 三区累计（升级门槛/委托/成就/客流加成都按累计算），`NextCost` = `expandCost + 累计次数 × expandCostGrowth`（80/120/160/200/240/280），`CurrentSize/IsMaxed/CanExpand/TryExpand()` 看**当前区**、`TryExpand(zone)` 可指定区；`TryExpand` 成功扩该区网格并立即落盘；HUD 网格行写「等级｜区名 尺寸」，按钮写「扩建{区} {价} 两」/「{区}已满」，`GridTextKey` 带当前区。**楼梯**：`InnStairs.CellFor(Hall)=CellFor(SecondFloor)=(7,1)`（世界中心对齐 (3,-3)，两区同格）。**开局家具**按 9×9 落位：桌 (2,2)、凳 (1,2)(3,2)(2,1)(2,3)、柜台 (7,8)-(8,8)，后院土灶仍在 (0,0)。**存档 v14**：`InnLayoutData` 加 `secondFloorGridWidth/Height`、`courtyardGridWidth/Height`（大堂仍用 `gridWidth/Height`）；`FurniturePlacer` 按区恢复并用该区基准做 `IsPlausibleGridSize`（旧档 5×5 大堂对不上 7×7 → 忽略该字段，保持 7×7）；`InnDirector.RestartSession`（F8）三区各自 `Expand` 回基准并清占用。**场景/预制体**：`StartScene.unity` 大堂 `gridSize` 7×7→9×9；`python Tools/bake_inn_shell_environment.py` 重烘 Default 与 Tongfu 两个环境预制体（大堂 9×9、二楼 9×9、后院 5×5、后院根 (-2, 0, 7.87)）；NavMesh 已重烘为「大堂上限 11×11 外扩 2 格 = 13×13 米」（`InnNavMesh.asset` / `InnNavMesh_SecondFloor.asset`）；运行时 `InnShell.Update` 按各区 `gridSize` 自动重建壳。**仿真**：`playtest_sim.py` 读三区尺寸（`gridX/Y` 大堂 + `sideGridX/Y` 二楼·后院）、`expandMaxTotal = expandMaxTimes × 3`；200 次复跑数值结论不变（3a 第 3 天 129 / 第 4 天 150、满配净 169、1.77 天回本、第 4 天补齐），空间口径改为「大堂 8/49、二楼 19/25、后院 2/25；二楼 19/25 仍是硬约束」。新增自检 `InnZoneExpansionSelfTest`（47 条：默认值、扩一区不动别区、价格递增、上限/银两不足不扣款、切区跟随、缩回基准）→ 全量 **36/36 PASS**；`InnZoneSelfTest` 同步 v14 往返 / 烘焙 7×7 / 楼梯格 / 开局落位 7×7 断言，`InnSecondFloorSelfTest` 楼梯格与二楼 NavMesh 采样同步。未做：`doc/zone-prep-redesign.md` 里蒸笼/烤炉 +1 菜位与招牌研发后厨门槛仍留作开放项。

**经营链路**：`InnDirector`（场景 `InnDirector` 对象）等 HUD 打开后开局 → 第 1 天**准备阶段**（`BeginPrep`：只布置，不放客/不抽事件）→ 点「开门营业」调 `OpenDay` 摇出**本镇客流**（`InnConfig.guestsPerDayMin/Max` + 扩建加成），`InnRival.TakeGuests` 按**声誉差**分走一部分（至少留 1 位，小数进 carry 池跨天累积）→ 剩下的才错峰生成 `Guest`（胶囊小人走到门口）→ 每 0.4s 调 `InnDirector.TryServeGuest()` —— **判分房 + 抢房间 + 结算**一步完成（一间房每天只接一位客人，`InnRoomLedger` 记账）→ 两项都过才 `PlayerWallet.Add(收入)` + 满意度与声誉上涨，床位满则继续等；耐心耗尽按 `GuestData.failBehavior` 扣钱/差评/闹事并扣声誉 → 当日客人跑完（或营业中主动打烊），先让 `InnQuestBoard.ProcessDaySettled(盈利, 声誉)` 推进委托，再弹 `DailyReportPanel`（底部带对街形势与委托进度），关掉报表进夜间、睡觉后次日 `Prep`。HUD 每 0.05s 从 `InnDirector.GetHudState()` 拉状态（日/阶段/预估或进度/银两/满意度/客人需求/耐心条/事件提示/床位/声誉）。

**对街与声誉**：`InnRival`（纯 C#）只争白日客流，份额 = `clamp(6% + (对街声誉 − 玩家声誉) × 0.4%, 2%, 40%)`；**不按整位取整**，小数进 carry 池 —— 否则 6% 落在 6–8 人的客流里永远被舍成 0。`InnReputation`（纯 C#）是**长期账**（初始 50，接待 +1.5 / 差评 −3 / 闹事 −5），与「满意度」不是同一个数：满意度是**当日服务分**（`StartDay` 每天回 60），日结按当日值兑现 —— ≥ `satisfactionHighLine`（80）每位入住赏 `satisfactionTip`（1 两）且日结声誉 +`satisfactionHighRepBonus`（2），≤ `satisfactionLowLine`（40）日结声誉 −`satisfactionLowRepPenalty`（2），中间段不奖不罚；判定只在 `InnSatisfactionRules` 一处，数值全在 `InnConfig`（v1.1 方向一，见 [v1.1-satisfaction.md](doc/v1.1-satisfaction.md)）。声誉决定客流份额。

**委托**：`InnQuestCatalog` 5 条（接待总数 / 指定客型 / 单日盈利 / 声誉），`InnQuestLog` 只推进度、`InnQuestBoard` 只发奖（银两走 `PlayerWallet`、声誉走 `InnDirector.AddReputation`、家具进待领队列按 `G` 免费落位）。`QuestPanel` 按 `L` 打开，正文由 `BuildPanelText` 整块生成。

**客人气泡**：每位客人自带 `GuestBubble`（`Guest.Initialize` 里创建，独立根对象 + World Space Canvas，billboard 朝相机）。**站定后先让客人开口**（`InnDialogue.Greeting`，米色，1.4s），再每 0.4s 跟着判定刷新：第一行「名字 · 势力」（颜色来自 `GuestFactionInfo.ColorOf`），第二行是 `InnDirector.DescribeMissing` 的原话，三色区分 **绿=可入住 / 红=缺家具 / 橙=床位已满**；入住时显示「入住 +N」，缺需求离场时换成 `InnDialogue.Complaint(客型, 是否没床, 兜底)`。气泡不挂 GraphicRaycaster、放 Ignore Raycast 层，不拦选家具的射线；**它只做展示，不读任何玩法状态，判定仍只有 `NeedMatcher` 一个真源**。

**客人进屋（v1.1 方向九）**：接待成功（`TryServeGuest` 结算完）之后客人才**走进屋**：点上了菜去空座位（`chair_01` 优先、`table_01` 兜底，`InnSeatLedger` 先占先得），没点菜 / 座位满回分到的那间房到床边；落脚点 = 家具**四邻格**里离入口最近且 NavMesh 可走的一格（`InnGuestIndoorRules.SideCells` + `NavMesh.SamplePosition`，家具那格被 `NavMeshObstacle` 挖空站不进去）。`Guest` 新增 `Entering` / `Leaving` 状态（`IsServed` 含两者）：`MarkServed(income, gotMeal)` 里结算照旧立刻完成、`NotifyFinished` 照旧立刻通知，`NavMeshAgent` 只在 `Entering` / `Leaving` 期间启用（`StopAgent` 在吃饭 / 离场 / 回收 / 池化复用前禁用，别和手写站位抢 `transform`）。**第二段**：走到落脚点后 0.25s 挪上家具锚点（家具占格中心）并转向（椅子朝最近桌子、没桌子朝门口；床顺长边），姿态由 `InnGuestIndoorRules.ArrivalPose` 定：椅子 `EatSit`、桌子 `Eat`、床 `Lie`（`Guest.ApplyPose` 躺姿把占位几何放平）；吃完若真进了屋（`insideHouse`）就从家具下来沿 NavMesh 走回门口走回点（`InnGuestIndoorRules.DoorPoint` = 入口退 0.9 格）再缩没回收；跑堂接待成功且客人 `IsEntering` 时跟着走同一段路（`InnWaiter` escort，最多 3s，客人到位或超时收工）。走到（`AgentArrived`，带 0.1s 起步保护）再 `BeginEating`，超时 8s / 卡住 1.6s / 没 NavMesh / 没落脚点 / 路径作废都**原地开吃**（与旧行为一致）。**纯表现**：不改收入 / 房间账本 / 满意度，不落盘，仿真逐行不变。详见 [doc/v1.1-indoor.md](doc/v1.1-indoor.md)。

**风闻链路**：场景 `RumorBeggar` 在 `Start` 里按入口格外偏一格半就位（运行时自建身体 + BoxCollider + 头顶气泡，气泡写「新到 N 条闲话」这类招呼，**未读条数必须留在句子里**）→ 点击时自己发一次 `Physics.Raycast`（先过 `GameInputGate.AllowsWorldInput` 与 `EventSystem.IsPointerOverGameObject`），命中自己才 `UIManager.ShowPanel<RumorBookPanel>()` → 面板 Popup 层暂停玩法，`OnShow` 直接翻到第一条未读，翻页时 `RumorBook.MarkRead` 落 `PlayerPrefs`（跨局保留，F8 不清），标题金色=刚读、灰白=已读。**风闻文案唯一真源是 `RumorCatalog`（10 条），id 会写进 PlayerPrefs —— 发布后不要改 id**。

**声音链路**：`InnAudio`（`RuntimeInitializeOnLoadMethod` 自举 + `DontDestroyOnLoad`）持 6 路 `AudioSource` 池与 1 路 BGM，惰性订阅 `InnDirector.GuestServed`（铜钱）与 `OnDaySettled`（更鼓）；开门声在 `Guest.Initialize`、扫兴声在 `Guest.Leave`、报喜声在 `InnQuestBoard.Grant`。**Clip 全部由 `InnSfxSynth` 现算**（没有音频资源），换真素材只改 `InnAudio.ClipFor`。音量来自 `InnConfig.sfxVolume/bgmVolume/playBgm`，`M` 键静音（存 `PlayerPrefs`，对音效与 BGM 同时生效，面板开着也能按）。

**扩建链路（Phase 6 起按区）**：HUD 左上「扩建{当前区} N 两」按钮 → `InnExpansion.TryExpand()`（扩**当前区**；`TryExpand(zone)` 可指定区）→ 该区次数上限（`InnConfig.expandMaxTimes = 2`，每区各自算：大堂 7→9、二楼/后院 5→7）→ 余额校验（价格按三区累计次数涨：80/120/160/200/240/280）→ `PlayerWallet.TrySpend` 成功后该区 `GridSystem.Expand(+expandStep,+expandStep)`（每次 +1；左下角世界坐标不变，已放家具/入口格不迁移）→ 立即 `SaveAllFurniture` 落盘（`InnLayoutData` 三区各一份尺寸）→ 该区 `InnShell` 自动按新尺寸重建壳。**扩建同时给产出**：`InnDirector.StartDay` 按 **三区累计** `ExpandCount × expandGuestBonus`（默认 +2）抬高当日客流上下限，否则扩建只给格子、实测是纯负收益。失败/满级走 `UIToast.ShowWarning` 弹到 HUD 提示条；`UIToast` 是静态事件通道，HUD 订阅显示，外部提示优先于导演提示。失败/满级走 `UIToast.ShowWarning` 弹到 HUD 提示条；`UIToast` 是静态事件通道，HUD 订阅显示，外部提示优先于导演提示。

**菜谱与厨房链路（第 11 周）**：`J` 开 `MenuPanel`（代码搭 UI，无预制体）→ 点一行在售/停售（`InnMenu.Toggle`，**3–5 道硬边界**）→ 底部「采买一批」按 `InnConfig.ingredientBuyBatch` 各买 5 份（受库存上限截断，上限 = 24 + 橱柜数 × 8）→ 开门时 `InnDirector.PrepareKitchenForNewDay()` 先 `RestockCost()` 问价、钱够才 `RestockDaily()` 扣钱进货（进 `dayExpense`）→ 客人入住时 `TryServeGuest` **只收房费**，餐饮走 `InnMenu.PickFor(faction, canCook)` 挑一道「在售且料够」的菜 → `inventory.TryConsume` 扣料 → `kitchen.Enqueue(dish, 客人, 菜价+餐位+备料)` → 有厨子时 `InnKitchen.Tick` 串行推进（1.6 倍 + 每多一口灶 +0.15），出锅 `SettleKitchenOrder` 才 `PlayerWallet.Add` 并计入 `mealIncomeToday`；没厨子按 `K` 手动出锅。**一道都做不出时**客人照样入住但没有饭钱，满意度 −`outOfStockPenalty`，日结写「缺料 N 位」。`EndDay` 先 `FlushKitchenBeforeReport()` 清算厨房：已出锅的照常入账，还压着的按**完成度**判（`InnKitchenClose.Caught`，六成以上算赶上、菜钱照收；不到就这顿白做 —— 钱退回、料已扣、满意度 −`kitchenLatePenalty`）。全量入账会白送钱，不清算又会漏掉已入住客人的饭钱，两头都不对。菜单/库存/厨房都是纯 C#（`RecipeCatalog` / `InnMenu` / `InnInventory` / `InnKitchen`），自检可离线跑。**第 14 周加四道势力独家菜**（素斋 / 炭火烤肉 / 一品锅 / 八宝鸭，`requiredFaction` + `requiredFavor=35`）：菜单上架、`EnsureValid` 补菜、`PickFor` 点单**跑同一个解锁判定** —— 判定只在 `InnDirector.Awake` 里注入一次（`recipe => recipe.UnlockMet(favor.Get(recipe.requiredFaction))`），`InnMenu` 自己不抓好感（仍是纯 C#）。好感掉回中立时 `EnsureValid()` 把菜单里的独家菜摘掉，不留「上了架却没人点」。独家菜毛利 12–15（家常 8–10），代价是料钱贵、出菜慢 12–22s。**v1.1 方向七（合口味）**：`Recipe.crowd` 之前只影响点单权重（×3），现在客人吃到 `crowd == 自己势力` 的菜（家常菜 `None` 不算）**上桌**才兑现：满意度 +`tasteMatchGain`（2）、赏钱 +`tasteMatchTip`（1 两），判定只在 `InnTasteRules`（`Matches` / `Tip` / `SatisfactionGain`，纯 C#）一处；下单时 `TryServeGuest` 把 `tasteMatch / tasteTip` 写进 `KitchenOrder`，`SettleKitchenOrder` 按 `Payout = income + tasteTip` 入账并加满意度（打烊没赶上的单走 `AbandonKitchenOrder`，不给），日结餐饮段写「合口味 N 道（赏钱 +X 两，满意度 +Y）」。**没吃到不罚**，不落盘（存档仍 v11）。详见 [doc/v1.1-taste.md](doc/v1.1-taste.md)。

**客房与挂牌链路（第 12 周）**：`InnDirector.GetSnapshot()` 顺手把布置聚成房间（`InnRoomLayout.Build`：每件非床家具归给最近的床，距离 > 2 格就算大堂；床按格坐标排序保证房间号稳定）→ 每间房按**家具组合**检测候选标签（静修 = 屏风 + 床离入口 ≥`quietDistance` + 房内无桌椅；兵器 = 兵器架 + 地毯；雅室 = 花瓶 + 雕花床）→ `InnRoomBook` 里的挂牌决定对外出售哪一个（单候选自动挂、多候选必须玩家在 `T` 面板选；挂牌与检测不符 → `hangInvalid`，退回通衢）。分房只走 `InnRoomLayout.Plan` 一个入口：客人不挑就优先给没挂牌的房；客人有愿望且有空着的对应房 → 匹配（**掌柜在岗**才收 `roomTagFeeBonus` 溢价、加满意度）；没有对应房时有掌柜就不将就（客人走，日结归因「没有静修房」），没掌柜就先到先住（满意度 −`roomTagMismatchPenalty`、无溢价）。房间占用按**房间 key**（床的格坐标）记在 `InnRoomLedger`（一间房每天只接一位）—— 按下标记账会在玩家往低坐标插床时整体后移，把「已入住」标到隔壁房。挂牌随 `InnLayoutData.rooms`（version 3）落盘，床一移动 key 就变 → 旧挂牌自动作废。

**等级与钱庄链路（第 13 周）**：`InnRank`（纯 C# 静态表，4 档：破店 / 小店 / 中级客栈 / 名号客栈）是等级的唯一真源，每档带升级费、**扩建次数与客房数双门槛**、客流加成、房费加成、钱庄额度、解锁文案。升级只走 `InnDirector.TryUpgradeRank`（先 `InnRank.CanUpgrade` 判门槛 → 再 `PlayerWallet.TrySpend` 扣钱 → 最后改等级；失败不扣钱不改等级），`Y` 键开 `LedgerPanel`（账房，代码搭 UI）上半显示等级与升级按钮、中部是钱庄、下部是江湖关系四行好感条（第 14 周加的第三段）。等级的实际效果落在三处：`StartDay` 把 `Rank.guestBonus` 与扩建加成**并列相加**（不乘倍率，否则「先升级再扩建」成唯一解）；`TryServeGuest` 在房费上加 `Rank.roomFeeBonus`；`FurnitureData.requiredRank` 卡住高档家具（雕花床/方桌/橱柜货架 = 2 级，大灶/灯笼 = 3 级，刀枪架 = 4 级；柜台原为 4 级，Phase 2 起降为 1 级掌柜工位），商店里未达等级的行变暗并写「需 N 级」。`InnBank`（纯 C#，不碰钱包）只管欠款本金 / 日息 / 额度，借钱与还钱在 `InnDirector.TryBorrow` / `TryRepay`；**日息在 `EndDay` 结**：付得出扣钱进 `dayExpense`，付不出 `RollInterest` 滚进本金并在日结写明。还款**不计入当日支出**（`suppressExpenseTracking` 兜住 `HandleSilverChanged`）—— 还债不是今天亏的钱。等级随 `InnLayoutData.innRank`（version 4）落盘，旧档读出 0 由 `InnRank.Clamp` 兜到 1 级；`F8` 重开一局等级与债务一起清零。

**势力好感链路（第 14 周）**：`InnFavor`（纯 C#）持四势力 −50~+50，档位五段（敌对 ≤−35 / 冷淡 ≤−15 / 中立 / 友善 ≥+15 / 敬重 ≥+35），`WeightOf` 决定抽客权重（0 / 0.5 / 1 / 1.5 / 1.5 —— **敬重与友善同权重**，敬重的回报在独家菜，再抬客流会滚雪球）。好感只从两处涨：**接待 +1、每势力每天封顶 +3**（`InnFavor.BeginDay` 在 `InnDirector.StartDay` 里清额度），以及**事件 ±2~±15**。客流总量仍由声誉与等级决定，好感只改「来的是哪一路」——`PickGuest` 把客池权重表交给 `InnFavor.PickIndex`，**权重 ≤0 的项永不返回**（敌对势力不来靠这条落地，不靠浮点运气）；总权重为 0 时退化为等概率，防止「客池没旅人 + 全势力敌对」把整局卡成没人来。事件：`FactionEventCatalog`（**8 条**静态数据，每个选项必然有涨有跌、必有免费项，四股势力**各有 4 条**能压到自己 —— 少于 4 条时一局压不到「冷淡」，负向档位就是死代码）+ `FactionEventBook`（触发率 **50%/天**、**同一条至少隔 3 天**（`CooldownDays`，按「上次演出的天数」算）、冷却记录随存档落盘）。**「一局一次」在 2026-12-07 被废掉**：它把一局的事件总量锁死在 4 条，专压一家最多 −18，`WeightOf` 的 0 与 0.5 两条分支等于没上线（详见 [doc/faction-favor.md](doc/faction-favor.md) 第 15 节）。`InnDirector.StartDay` 末尾 `TryRaiseFactionEvent` 弹 `FactionEventPanel`（`UIManager.BuildPanelInCode` 第 4 个代码面板，**没有关闭按钮、`closeOnEscape=false`，必须选一项**）；**等回话期间 `WaitForDayEnd` 不放客人进来**（弹窗只挡输入，时间照走，这时候放人会白扣耐心），选完立刻恢复放客。结算走 `InnDirector.TryResolveFactionEvent`（先查钱 → 扣钱 → 逐条 `favor.Add` → 声誉 → 写盘 → 关面板），面板只调它，不碰钱包。四个值 + 冷却记录存 `InnLayoutData`（version 6：`favorOrthodox/Evil/Court/Guild` + `favorEventsSeen`，后者每项是 **`事件id:天数`**；version 5 的裸 id 读档时当成「很久以前」立即可再演，不白送三天冷却），旧档读出来是「四面中立、一件没演过」，正是新开一局的状态；`F8` 清好感与冷却记录，并先清 `factionEventPending` 再关面板（否则关闭回调会被当成「外力关掉」再结算一次）。面板被外力关掉时有兜底：按第一条付得起的选项结掉，防当天一个客人都不来。

**playtest 链路**：`InnDirector.EndDay` 先组 `InnDayReport` → 触发 `OnDaySettled` → `InnPlaytestLog`（`RuntimeInitializeOnLoadMethod` 自建，`DontDestroyOnLoad`，惰性重订阅 `InnDirector.Instance`）追加一行到 `Application.persistentDataPath/playtest_log.csv` → 再弹 `DailyReportPanel`。`F8` → `InnDirector.RestartSession()`：`sessionId++` 让旧协程在各检查点 `yield break`、销毁客人、`FurniturePlacer.ClearAll()`、网格缩回 `config.gridSize`、`PlayerWallet.ResetToInitial()`、天数回 1，然后重启 `DayLoop`。`F6` 只改 `Time.timeScale`，不动数值。

**必须遵守**：不改已序列化 public 字段名；占用表是派生数据（只经 `FurniturePlacer.RebuildGridOccupancy()` 整表重建，禁止增量增删格子）；拖动期占用表不动，取消/回退不得回写占用；改家具 Transform 后必须重建占用并标脏存档；复用既有摆放链路；UI 面板不直接改网格占用或 `LayoutSaver`；网格显示与判定用同一坐标基准；日结数据一律经 `InnDayReport` 出口，埋点不得反向写玩法状态。

**Blender 家具模型（21 件，2026-12-29）**：`Tools/blender/build_furniture_models.py`（纯 bpy）按 `FurnitureShapes.json` 的包围盒 / 顶高 / 调色板程序化生成 21 件低模，导出 `Assets/Models/Furniture/<id>.fbx`（单网格多材质、pivot 居中贴地、+Z 正面），另有 `Tools/blender/FurnitureModels.blend` 源文件与 `doc/furniture-models-preview.png` 总览图。导入规则见 `Assets/Editor/FurnitureModelPostprocessor.cs`（**材质按名字映射回 `Assets/Materials/Furniture/<键>.mat`**）；自检 `Assets/Editor/FurnitureModelCheck.cs`（菜单 Tools/客栈/自检 家具模型，21/21 通过，报告 `Temp/furniture_model_report.txt`）。**已整件替换现有拼件 prefab（2026-12-29）**：`FurnitureGenerator.CreatePrefab` 有 FBX 就按模型搭（用 `LoadPrefabContents` 保留根 fileID 不断 `FurnitureData.prefab` 引用），prefab 结构 = 根 + `Collider`（BoxCollider，尺寸仍按外观表包围盒）+ `Model`（MeshFilter + MeshRenderer，`m_Mesh` 引用 `Assets/Models/Furniture/<id>.fbx`、多材质引用调色板 `.mat`），旧拼件子节点已无；缺模型的件/缺表才退回拼件/方块。重建入口：菜单 `客栈/刷新家具外观` 或批处理 `-executeMethod FurnitureGenerator.RefreshPrefabs`（子节点 `Collider`/`Model` 按名字复用，重复刷新 prefab 内容稳定；**脚本 `Tools/blender/build_furniture_models.py`、`Tools/gen_furniture_prefabs.py` 写盘后自动调它，不用手动触发**）。`Tools/gen_furniture_prefabs.py` 已改为**跳过有 FBX 的件**（只生成配色材质），`Tools/check_furniture_prefabs.py` 按有无 FBX 分两套结构校验（当前 21 个模型版全过）；`FurnitureModelCheck` 加「prefab 已整件替换」断言（21/21）；全量自检仍 36/36 PASS。详见 [doc/furniture-models.md](doc/furniture-models.md)。
**Blender 人物模型（14 件，2026-12-29）**：`Tools/blender/build_character_models.py`（纯 bpy）程序化生成 14 件低模人物并导出 `Assets/Models/Characters/<id>.fbx`（单网格多材质、pivot 脚底居中贴地、+Z 正面、3.7k–5.3k 三角）：**8 类客人** `char_guest_traveler/scholar/swordsman/merchant/official/escort/beggar/spy`（对应 `Guests/guest_*.asset` 的 guestTypeId）、**5 岗员工** `char_staff_waiter/cook/steward/storyteller/guard`（对应 `InnStaffRole`）、**1 类工人** `char_worker`。人物调色板 `Assets/Materials/Characters/*.mat`（20 色，`Tools/gen_character_materials.py` 生成）；导入映射 `Assets/Editor/CharacterModelPostprocessor.cs`（材质按名映射回 Characters 调色板）；自检 `Assets/Editor/CharacterModelCheck.cs`（菜单 `Tools/客栈/自检 人物模型`，14/14 通过，报告 `Temp/character_model_report.txt`）；源文件 `Tools/blender/CharacterModels.blend`、总览图 `doc/character-models-preview.png`。脚本导完 FBX 自动调 `AssetRefreshRunner.Refresh` 导入（同自动刷新约定）。**已接入运行时（2026-12-29）**：① 目录 `Assets/Resources/CharacterModelCatalog.asset`（`CharacterModelCatalogBuilder.Rebuild` 生成，`AssetRefreshRunner.Refresh` 每次自动重建）把 14 件 FBX 收成运行时可按 id 加载的资产；`CharacterVisuals`（`GuestModelId` / `StaffModelId` / `Attach`）是唯一挂模型入口，缺模型退回胶囊占位、统一 `Ignore Raycast` 层并清碰撞体。② 客人：`Guest.BuildVisual` 只建 `ClickBox` + 脚下 `TagMarker` 色环（需求标签色仍可读），`RefreshVisualForType` 按 `guestTypeId` 挂 `char_guest_<id>`（对象池复用时同客型不重建、换客型换模型）；无骨骼单网格模型整件做姿态——走路起伏/微倾、坐下沉 0.16m、躺姿绕 X 转 -90° 抬到床垫高，等待/待接待面向相机，气泡基础高度抬到 2.0m。③ 员工：`InnWaiter` 换 `char_staff_waiter` 并在离岗时隐藏（状态色改染脚下 `StateMarker` 环）；新增 `InnStaffPresence`（自举管理器）+ `InnStaffActor` 给厨子/掌柜/说书人/护院各建一个场景实体（在岗显示、离岗隐藏、轻轻起伏），站位由 `InnStaffStations.Resolve` 按实际家具算（厨子=后院灶台右侧面向灶台、掌柜=大堂柜台后侧面向大厅、说书人=茶桌斜后方面向茶桌、护院=大堂入口内侧面向门口；没有家具时按开局家具默认落位）；`RumorBeggar` 老乞丐也换成 `char_guest_beggar`。自检 `InnCharacterSelfTest`（菜单 `Tools/客栈/自检 人物接入`，74 项；全量 40/40 PASS）。**骨骼与职业动画（2026-12-30）**：14 件 FBX 都带 13 根骨（`Rig/Hips/Spine/Head/Arm.L/R→Forearm.L/R、Leg.L/R→Shin.L/R→Foot.L/R`，刚体蒙皮：上臂/前臂、大腿/小腿分段，手持物绑前臂，长袍下摆按左右腿软权重随步摆动）+ 12 个循环 take：`Walk`（0.8s，带膝弯肘屈）/ `Idle`（1.6s 呼吸）/ `Climb`（1.07s 高抬腿上楼）/ `Carry`（0.8s 小二端托盘走，托盘保持水平）/ `Serve`（1.2s 小二上菜前倾递盘）/ `Cook`（1.0s 厨子颠勺翻炒）/ `Sit`（1.6s 落座）/ `SitEat`（1.6s 坐着吃，抬手到嘴+咀嚼）/ `PourTea`（1.6s 提壶倒茶，前臂下压倾倒轻抖）/ `PourWater`（1.8s 双手提桶俯身翻倒）/ `Bow`（1.6s 抱拳作揖鞠躬）/ `Wipe`（1.2s 俯身擦桌左右快抹）。`CharacterModelPostprocessor` 走 Generic / NoAvatar 并按 `ClipNameMap` 改名 + 设循环；`CharacterAnimationSetup` 从 `char_guest_traveler.fbx` 复制出 12 个 `Assets/Animations/Character<动作>.anim` 与 `Assets/Resources/CharacterLocomotion.controller`（`Action` int 0..11 = `CharacterAction`、`Speed` 步频倍速，AnyState 过渡 0.14s，`AssetRefreshRunner.Refresh` 自动 Ensure 重建；菜单 `Tools/客栈/重建人物骨骼动画`）；`CharacterVisuals.Attach` 给模型实例挂 `CharacterAnim`（`HasSkeleton` / `SetAction(CharacterAction, speed)` / `Action`）。接入：`Guest` 走路/离场切 `Walk`（离场 1.35 倍速）、靠近楼梯口 1.6m 切 `Climb`、`Sit`→`Sit`、`EatSit`→`SitEat`（整件归零不再摇摆，站吃/躺仍整件微动）；`InnWaiter` 走 `Carry` / 到桌上菜播一轮 `Serve`（1.2s 纯表现）/ 站 `Idle`；`InnStaffPresence` 厨子有活 → `Cook` 颠勺（`InnStaffActor.SetAction`），掌柜每 14 秒前 2.4 秒 → `PourTea` 倒茶，其余 `Idle`（`PourWater` / `Bow` / `Wipe` 只在动作库，暂无自动触发点）。导出带骨骼必须 `bake_space_transform=False`（否则蒙皮下沉 7cm）；`CharacterModelCheck` 用 `BakeMesh` 真包围盒 + 13 骨/12 take 校验（14/14）。预览 `doc/character-anim-preview.png`、`doc/character-walk-preview.png`、`doc/character-pour-preview.png`。详见 [doc/character-models.md](doc/character-models.md)。

**脚本自动刷新（2026-12-29 老板要求）**：生成类脚本写盘后自己调 Unity 批处理刷新，不再手动点菜单——统一走 `Tools/unity_refresh.py` 的 `run_unity_method(method, log)`（找 Unity：`UNITY_EXE` 环境变量 → Unity Hub 安装目录最高版本 → PATH；检测到 Unity 编辑器正开着工程就跳过并提示切回编辑器自动导入；`HOTEL_NO_UNITY_REFRESH=1` 或脚本参数 `--no-refresh` 可跳过；失败只打日志摘要不打断脚本）。接入：`Tools/blender/build_furniture_models.py` → `FurnitureGenerator.RefreshPrefabs`；`Tools/gen_furniture_prefabs.py`（非 `--check`）→ `FurnitureGenerator.RefreshPrefabs`；`Tools/bake_inn_shell_environment.py`（非 `--check`）与 `Tools/gen_build_ui_prefabs.py` → `AssetRefreshRunner.Refresh`（`Assets/Editor/AssetRefreshRunner.cs`，只做同步 `AssetDatabase.Refresh`）。手动用：`python Tools/unity_refresh.py <executeMethod> [日志名]`。


**最小验证**：脚本可编译；**先跑一次菜单 Tools/客栈/烘焙地面 NavMesh**（否则跑堂退化直线移动，自检也会红）；菜单 **Tools/客栈/自检 占用表**、**Tools/客栈/自检 NeedMatcher**、**Tools/客栈/自检 风闻簿**、**Tools/客栈/自检 委托与对手**、**Tools/客栈/自检 台词与音效**、**Tools/客栈/自检 店小二与寻路**、**Tools/客栈/自检 家具与撤销**、**Tools/客栈/自检 菜谱与厨房**、**Tools/客栈/自检 客房与挂牌**、**Tools/客栈/自检 经济与升级**、**Tools/客栈/自检 势力好感**、**Tools/客栈/自检 雇工成本**、**Tools/客栈/自检 说书人**、**Tools/客栈/自检 护院**、**Tools/客栈/自检 招聘候选人**、**Tools/客栈/自检 对手客栈**、**Tools/客栈/自检 前瞻风闻** 全绿；家具可移动/旋转/取消（含「拖到非法位置松手」后原地不动、不报重复占用）；**`B` 开商店能看到分类页签（按区过滤）、切页签后列表换类且回到顶部、每行有功能说明**；**买桌椅后单人餐饮从 8 涨到 9 以上**；**`Ctrl+Z` 撤销摆放/移动/删除，购买要退钱；`Ctrl+Y` 重做，钱不够时拒绝且布局不变**；**贴墙的长条家具按 `R` 会往里夹一格而不是原地变红**；保存后重载布局一致；Gizmos 坐标正常；相机 `WASD/QE/滚轮` 与枢轴正确；客人到门口后头顶先冒一句招呼、1.4s 后切成需求、补上家具后进「等着呢，小二引路」、跑堂走过来才入住并多收小费、`H` 解雇后客人自己进屋、床位满时变橙、缺需求离场冒抱怨台词（同一客型每次可能不同）；点门口小乞丐能开风闻簿（翻页、合上、Esc）、读完再点未读数下降、`F9` 清空后角标回到 10；开局 toast 与日结底部出现「对街…分走 N/M 位」和「小二引路 N/M 位」、HUD 显示「声誉」与「小二 在岗 xx%」、`L` 能开委托面板、`G` 能免费摆出奖励家具（`Esc` 取消后再按 `G` 仍在）；`Ready` 状态下直接点客人能立刻入住；把家具堆在门口堵死通道后，跑堂走不过去、客人 6 秒后自助入住；体力见底（连做 5 位）后跑堂自己走去椅子边歇脚、回到 60% 回岗；客人进门有门轴声、收钱有铜钱声、委托完成有铃声、打烊有更鼓、BGM 循环无「咔」声、`M` 静音后重启仍静音；**`J` 开菜单面板能看到 4 种库存与 12 道菜（家常 8 道正常显示；底下 4 道带 ★ 的独家菜整行压暗、写「敬重解锁」，点上去提示「需要某势力敬重 +35」）、滚轮能翻到那四道、点一行能上下架、只剩 3 道时停售被拒、底部采买扣钱且库存上涨**；**把某势力好感刷到 +35 后重开菜单，对应那道独家菜变亮、上得了架、文人也真点得到（账单上菜名是「素斋」不是「清炒时蔬」）**；**卖贵菜（红烧肉/花雕鸡）后入住 toast 写「已下单（+N 待上菜）」，几秒后「上桌 +N 两」、HUD 的「厨 N单」跟着变**；**`C` 解雇厨子后菜不再自动出，按 `K` 才出锅；`C` 重新雇回来自动恢复**；**把肉/酒吃空后换回便宜菜仍能出菜，全缺料时客人照样入住但日结写「缺料 N 位」且餐饮为 0**；**打烊时厨房还有单，日结写「打烊时厨房还压着 N 单」且收入包含这几单**；**`T` 开客房面板能看到每间房的「可挂/在售/入住中」、点一行能循环挂牌、摆错家具（屏风离床 3 格、房里有桌椅）时面板写「无（缺…）」**；**不雇掌柜时文人照样入住但日结写「有 N 位没住上想要的房」且满意度下降；按 `P` 雇掌柜后同样布局下文人直接走、日结归因「没有静修房」**；**摆好静修房并挂牌、雇掌柜后文人入住 toast 带「静修房 +4」，日结写「标签房匹配 N 位，溢价 +X 两」**；**移动床后该房挂牌变「失效」，需重新挂牌**；**`Y` 开账房能看到当前等级、升级条件与钱庄欠款，条件不够时按钮不可点并写明差什么；升到「小店」后商店里的雕花床从灰变亮、买得到；借 100 两后 HUD 出现「欠 100」、日结多一行「今日利息 2 两」，还清后这两处都消失**；**`Y` 账房第三段「江湖关系」四行都在（正/邪/朝廷/商帮，行首按势力配色）：开局都写「中立」、条停在中点、数值 0；接待几位或选过事件之后条往左/右长、档位与口味称谓跟着换（如朝廷掉到敌对写「通缉中」）；摸到敬重时数值旁出现 ★，菜单里对应独家菜同时解锁**；**连开几天会弹势力事件窗（没有关闭按钮、`Esc` 也关不掉）；八条事件都见得到，同一条至少隔 3 天才会再来（第 1 天演过、第 2/3 天必不重复、第 4 天可能再来）；弹窗期间不来客人，三选一之后 toast 写明结算并立刻开始进人；`F8` 重开后冷却清空、事件能重新出现**；**日结多一行「工钱 10 两（店小二 6 + 厨子 4）」（开局跑堂+厨子 = 10 两/日）；`H` 解雇店小二再雇回来要扣 15 两雇金，银两不够时 toast 写「雇不起店小二：雇金 15 两 + 今日工钱 6 两（共 21 两），手上只有 N 两」；把银两花到只剩几两过一夜，开门 toast 末尾出现「（工钱付不出，厨子走了）」且日结的工钱明细跟着变**；**`N` 开伙计面板：三行员工写着在岗/未雇与日薪、雇人按钮显示的是「雇金 + 当日工钱」的实际扣款额（如「雇 21 两」）；两条词条按钮在没人时写「先雇人」、钱不够写「差 N 两」、到顶写「已精通」；花 20 两学轻功入门后出门看跑堂明显跑快了（2.2 → 2.86），日结多一行「今日请师傅 20 两｜轻功 入门」；再学一级要 45 两；`F8` 重开后词条回到「未学」**；**`N` 面板第 5 行是护院：雇他扣 8 + 3 = 11 两（按钮写「雇 11 两」）、状态列写「在岗　日薪 3」；雇了掌柜**但故意不摆兵器架**过一夜，侠客饿走时日结写「护院压住 1 起闹事，声誉少扣 2 点」；补上兵器架（再雇掌柜）后侠客不再走，日结改写成「护院站了一天，没人闹事」，声誉那行也确实少掉这 2 点的差别；工钱明细里出现「+ 护院 3」，把银两花到付不起时第一个走的也是他**；**`V` 开对街情报：两家声誉 / 今日各分走几位 / 成长速度，只有「收起」一个按钮；推到第 4 天后去风闻簿翻到最后一页看「明日风闻」，次日日结必须出现兑现回声（粮行抬价 / 赶集 / 路上不太平），涨价日进货花费翻倍**；`F8` 重开第 1 天仍无变数、第 4 天预告与上一局相同**；**`N` 面板第三段「今日应聘」列出 3–5 位（顶上小字写明等级 / 声望 / 人数）：白身候选人按钮写「请 21 两」、带入门轻功的写「请 37 两」且第二列写「轻功 入门　移速 ×1.30」；请走后该行变「已请走」、按钮置灰，上方词条行同步从「未学」跳到「入门」，再按「请师傅」只要 45 两（不是 20 两）；同一天反复开关 `N` 看到的是同一批人，`F3` 打烊进第 2 天后换一批；`F8` 重开回到第 1 天那批；把银两花光时按钮写「差 N 两」，店里已经有人的岗位写「已经有人，先解雇」，词条已精通时写「手艺已到顶」**；**厨房连下 3 单后第 4 位客人日结写「厨房忙不过来，N 位的菜没接」；学了刀法后同样客流下这条明显变少；解雇厨子后不按 `K` 等于放弃第 4 单起的所有饭钱**；F1 刷新 HUD、F2 日结、B 商店、F3 立刻打烊、F4 立刻来客、F5 扩建、F6 倍速、F7 日志目录、F8 重开一局（跑堂回门口、体力回满、撤销栈清空、库存清零回 3 道默认菜单），日结打开时无法拖拽、Esc 可关闭；点 HUD 按钮不会误选中/拖动背后的家具。

## 代码组织方式

玩法代码统一在 `Assets/script/`，已形成较清晰的职责分层：

- **摆放与交互逻辑**
  - `GridSystem.cs`：网格吸附、占用检测、`RebuildOccupancy`（整表重建占用表，返回重叠冲突数）、`GetFootprint`（唯一朝向换算口径）；`EnsureGrid()` 惰性初始化避免 NRE。
  - `FurniturePlacer.cs`：拖拽/移动/旋转/落位/删除；`placedFurnitures` 是唯一真源，占用表由 `RebuildGridOccupancy()` 派生重建，触发 `LayoutSaver` 存档。
  - `PlacementPreview.cs`：购买预览（跟随/校验/放置/取消），依赖 Inspector 注入。
- **相机控制**
  - `CameraController.cs`：`WASD` 平移、`Q/E` 水平旋转、滚轮缩放；旋转时绕当前视角中心点公转。
- **客栈建筑（环境外观，动态加载）**
  - `InnShellLayout.cs` / `InnShellLayoutTongfu.cs`：建筑零件的**纯几何表**（不依赖 UnityEngine）。台基、四面墙、柱、檐枋、单坡屋顶、匾额、灯笼、酒旗、院墙、院前杂物全在这里按栅格尺寸算，按栅格尺寸自动外扩（基准 9×9/9×9/5×5，上限 11×11/11×11/7×7）。`InnShellLayout.BuildFor(style, zoneIndex, …)` 分发：0 清风 / 1 同福（`InnShell.layoutStyle`）。
  - `InnEnvironmentManager.cs`：**环境不再静态摆在 `StartScene`**。`StartScene` 只挂管理器，等 HUD 打开（进入游戏）后读 `Resources/InnEnvironmentCatalog`，按默认 id 实例化 `Assets/Prefabs/Environments/*.prefab`；`Show(id)` 强制重建、`Switch(id)` 同 id 不重建；实例化后给每个 `InnShell.BindGrid` 注入场景的 `GridSystem`（预制体不能持有场景引用）。目录缺失/id 不存在只告警、保持当前环境。
  - `InnEnvironmentCatalog.cs`：环境目录 SO（`id / displayName / prefab` + `defaultId`）。**新增环境** = 复制环境预制体放 `Assets/Prefabs/Environments/` + 在 `Resources/InnEnvironmentCatalog.asset` 加一条；**切换** = `InnEnvironmentManager.Instance.Switch(id)`。
  - `InnShell.cs`：**建筑静态烘焙在环境预制体里**（`InnEnvironment_Default.prefab` 9×9 大堂 104 件 / 二楼 58 件 / 后院 40 件 + `InnEnvironment_Tongfu.prefab` 9×9 大堂 162 件 / 二楼 123 件 / 后院 51 件，含匾额与灯笼灯），打开预制体就能看见，不用按 Play。组件平时什么都不做；只有 `gridSize` 变了（扩建）才清掉重搭。**不挂 Collider、统一 Ignore Raycast 层**。
  - ⚠️ **改完 `InnShellLayout.cs` 必须重烘**，否则预制体里还是旧建筑。两条路等价：菜单 **Tools/客栈/烘焙客栈建筑到环境预制体**（编辑器里点，直接改写预制体），或 `python Tools/bake_inn_shell_environment.py`（不开 Unity，改完先看一眼）。烘焙会把 `bakedSize` / `bakedCell` 写进 `InnShell`，自检用它们判断预制体有没有落后于代码。
  - ⚠️ **环境预制体改一次会整份重存，编辑器工具改动后注意别手改文件**：烘焙工具扫 `Assets/Prefabs/Environments/` 下所有根挂 `InnShell` 的预制体；改布局统一跑工具，不要手工改 158 个子物体。
  - `Tools/preview_inn_shell.py` + `Tools/preview_furniture.py`：等距预览，不开 Unity 就能看比例（相机参数照抄 `Main Camera`）。
  - ⚠️ **相机俯角只有约 31°，高度 h 的东西会遮住身后 1.64h 的地面**：2.3 米墙挡住 3.8 米，小屋子会看不见。所以 -X/-Z（面向相机）两面只做 0.36 米台基 + 立柱 + 檐枋，实墙、屋顶、匾额全部放在 +X/+Z 背面。**别为了「更像房子」把近侧墙加回来**，家具会被墙挡住。
  - ⚠️ 入口必须开在 (-X,-Z) 角上：客人出生点固定为 `entry + (-1,0,-1)×1.2`，走对角线进屋；门开在墙中间会让客人直接从墙里穿过去（寻路网预先烘焙，加墙不改路径）。
- **数据模型**
  - `FurnitureData.cs`：家具定义（`ScriptableObject`）。
  - `FurnitureDatabase.cs`：家具库索引与按分类查询。
  - `FurnitureItem.cs`：运行时实例与 `FurnitureData` 的绑定组件。
  - `Assets/Data/FurnitureShapes.json`：家具**外观**的唯一数据源（拼件表，单位米、原点在占地格中心、+Z 为正面）。`Tools/gen_furniture_prefabs.py` 按它生成 prefab，编辑器菜单 **客栈/刷新家具外观** 也读同一张表重建。改外观只改这张表，**别把尺寸写死回 `FurnitureGenerator`**，否则跑一次菜单就把手工调好的模型打回方块。
  - `Assets/Materials/Furniture/*.mat`：13 种配色（木三档 / 布两色 / 漆红 / 陶 / 金属 / 石 / 火 / 纸 / 灯笼芯 / 青瓦），拼件用 `color` 键引用。
  - `InnLayoutData.cs`：可序列化布局模型（`InnLayoutData` + `PlacedFurniture`）。
- **持久化**
  - `LayoutSaver.cs`：基于 JSON 的保存/读取/删除入口，路径在 `Application.persistentDataPath` 下。
- **经济（demo 起步）**
  - `PlayerWallet.cs`：银两单例，`TrySpend` / `Add` + `OnSilverChanged`；`ShopPanel` 购买时校验余额，`PlacementPreview` 落位成功后扣款。
  - **当前数值口径（Phase 6 重定标：默认剧本 150 两 / 声誉 45；家具 21 种、桌餐位 1、板凳 9、柜台 60/1 级）**：起始银两 150（`InnScenario.Roadside`，难度再套系数）；房费基准 15、餐饮 8（**再加餐位翻台与备料加成，见下**）、**本镇客流 6–8（对街三家平均分走 2 位，玩家到手约 4–6 位）**；家具 21 种 —— 床 25 / 雕花床 90 / 桌 20（餐位 1）/ 椅 20 / 板凳 9 / 方桌 45 / 长凳 30 / 灶台 40（土灶档）/ 大灶 90（大灶档）/ 蒸笼 70（蒸笼档）/ 烤炉 100（烤炉档）/ 屏风 40 / 兵器架 40 / 刀枪架 70 / 橱柜 60 / 货架 40 / 地毯 35 / 狗窝 45（夜防 +15），装饰 柜台 60 / 灯笼 70（夜防 +10）/ 花瓶 55；共 21 件。
    **家具功能数值**（第 10 周起）挂在 `FurnitureData` 上：`diningSeats`（餐位）→ 影响单人餐费、`roomFeeBonus`（房费加成，取全场最好的床）、`mealBonus`（备料加成，累加后封顶）。餐费 = `mealPrice + clamp((餐位−1)/mealSeatsPerBonus, 0, mealSeatBonusMax) + clamp(ΣmealBonus, 0, mealCabinetBonusMax)`，默认 3 / 4 / 3 → 餐饮从 8 最多涨到 15。
    **床可重复买**：`bedCapacityPerDay = 1` → 接客上限 = 床数。**Phase 6 口径（三家对手 + 三区）**：核心套件（8 床 + 屏风 + 兵器架 + 1 椅）**300 两**（开局自带 1 桌 4 凳 1 柜台 + 后院土灶共 7 件免费，折 69 两 / 原价 156 两），大堂 7×7（49 格）+ 二楼 / 后院各 5×5（25 格）（愿望单 + 开局自带：大堂 8/49、二楼 19/25、后院 2/25）；满配日**净**收入实测 ≈169 两（毛 179 − 工钱 10）→ 约 **1.77 天回本**；`EconomyCheck` 保守口径（毛 × 0.85 − 工钱 − 进货 → 净日均 80 两）算 **3.7 天凑齐核心套件**（判定区间 2–8 天、目标 4 天）；全部玩法件 1100 两 ≈ 13.7 天（收集向长线，不参与判定）。网格基准 **大堂 7×7 / 二楼·后院 5×5**；**按区扩建**：选当前区扩、每区最多 2 次、每次 +1 格（大堂 7→9、二楼 / 后院 5→7），80 起、三区累计每扩一次 +40 且**当日客流 +2**。改任一处都要同步 `Assets/Data/*.asset`、`Assets/Editor/FurnitureGenerator.cs` 的 `GetSpec`、`Assets/Resources/InnConfig.asset`、`doc/demo_tuning.csv`，并用 `python Tools/playtest_sim.py` 复核。
- **经营玩法（demo Phase 1–3）**
  - `FurnitureTag.cs`：玩法标签枚举（`Lodging` / `Quiet` / `Weapon` / `Kitchen` / `Dining`），与分类枚举 `FurnitureCategory` 语义独立。
  - `GuestData.cs`：客人类型（SO，纯数据）+ `GuestFailBehavior`（差评/扣钱/闹事）+ `faction`（势力，本阶段只展示）+ `complaintLine`（**兜底**抱怨台词；正常走 `InnDialogue` 的池子）。
  - `GuestFaction.cs`：四势力枚举 + `GuestFactionInfo`（显示名 / 配色 / 合法性判断的唯一出处，纯静态可断言）。
  - `GuestBubble.cs`：客人头顶需求气泡（World Space Canvas，独立根对象跟随 + billboard）；尺寸与字号是文件顶部常量，投屏看不清就先调 `BubbleScale`。小乞丐的头顶提示复用同一个组件。
  - `RumorCatalog.cs`：风闻文案表（10 条，纯静态）；`RumorBook.cs`：已读状态（`PlayerPrefs`，跨局保留；`CountUnread(集合)` 为纯函数版供自检）。
  - `InnRival.cs` / `InnReputation.cs`：对街分流与玩家声誉，**纯 C#**（不依赖 MonoBehaviour，自检可直接断言公式）；分流带 carry 小数池，别改成整位取整。
  - `InnQuest.cs` / `InnQuestCatalog.cs` / `InnQuestLog.cs`：委托定义、5 条文案数值、进度账本三层分开；`InnQuestLog` 只吃 `guestTypeId` 字符串，不碰 `GuestData`，所以能在自检里纯逻辑跑。
  - `InnQuestBoard.cs`：自举 MonoBehaviour（`AfterSceneLoad` 自建对象，同 `InnPlaytestLog`），负责发奖、待领家具、面板文本；**不自动摆放奖励家具**，要玩家按 `G`，避免打断手里的拖拽。
  - `RumorBeggar.cs`：门口小乞丐（运行时自建身体/碰撞体/气泡，点击开风闻簿）。
  - `InnDialogue.cs`：台词库，**纯静态数据**（每个客型 4 句缺家具抱怨 + 1 句「没床位」+ 2–3 句招呼，乞丐的招呼按未读数给）。台词只在「客型 × 是否没床」这一层分叉，不读玩法状态，自检直接数句数与重复。
  - `InnSfxSynth.cs`：程序化音频合成，`CreateSfx(InnSfx)` / `CreateBgm()` 直接返回 `AudioClip`。**没有任何 .wav 资源**，改听感就是改这里的参数；短音效靠正弦 + 指数衰减，金属靠非整数倍泛音、木质靠低通噪声。
  - `InnAudio.cs`：自举音频单例（6 路音效池 + 1 路 BGM + `M` 键静音），惰性订阅 `GuestServed` / `OnDaySettled`；音量读 `InnConfig`。替换真素材只改 `ClipFor`。
  - `InnNavMesh.cs`：把编辑期烘焙的 `Resources/InnNavMesh.asset` 装进运行时（`AfterSceneLoad`）。**资产缺失只警告、不中断** —— 跑堂退化成直线移动，游戏仍可玩。烘焙工具是 `Assets/Editor/InnNavMeshBaker.cs`（菜单 **Tools/客栈/烘焙地面 NavMesh**）。
  - `InnObstacle.cs`：给家具挂 `NavMeshObstacle`。`size` 必须用**未旋转**的格数（方向交给 root 的 Y 旋转），否则长方形家具会斜着挡路；拖拽期间 `SetCarving(false)`，落位恢复。
  - `InnStaff.cs`：跑堂的纯逻辑层 —— `InnServeSource`（Self/Waiter/Player）、`InnWaiterStamina`（体力阈值与三种恢复速率）、`InnWaiterPick.Nearest`（选客：最近优先 + 冷却跳过）。**不依赖 MonoBehaviour，自检可纯逻辑跑**。
  - `InnWaiter.cs`：店小二（自举，`NavMeshAgent` 驱动）。走到 `Ready` 客人身边 → `director.TryServeGuest(guest, InnServeSource.Waiter, out income)`。**里面没有任何需求判定**，判定仍只走 `InnRoomLayout.Plan` + 客房账本；来源只影响小费与日结计数。`H` 键雇佣/解雇，体力见底去最近的 `chair_01` 歇脚。
  - `InnFurnitureInfo.cs`：家具对玩家可见的「功能文案」与商店分类页（`ShopTabs`）的唯一真源。**新增 FurnitureCategory 必须同时给它安排一个页签**，否则那类家具在商店里买不到（数据完整性检查会红）。`LockText` 是未解锁行的统一文案（商店/建造面板共用）。
  - `InnBuildRules.cs`：建造面板与商店共用的纯静态规则（`CollectCategories` / `CollectItems` / `Check`）：类型按 `FurnitureCategory` 枚举顺序只列有货的分类；点建筑前置校验顺序 = 等级 → 预制体 → 银两；不扣款。**两个面板不许再各写一份等级/银两判定**；自检 `Tools/客栈/自检 家具与撤销` 的 `CheckBuildRules` 钉住。
  - `InnLayoutHistory.cs`：撤销/重做栈（纯 C#）。存的是**布局快照对**（before/after）+ `silverDelta`，不是「逆操作」——满配才二十几件，拍快照比实现移动/旋转/删除/购买的逆操作可靠得多。`silverDelta` 记的是「应用 after 时钱包的变化」，撤销按 `-delta` 退钱，所以中途的营业收不会被撤销一起抹掉。
  - `InnIngredients.cs`：食材枚举（米/菜/肉/酒）+ `IngredientInfo`（显示名、采买单价、每日到货量），纯静态。
  - `RecipeCatalog.cs`：**菜谱唯一真源**（12 道菜，纯静态，Phase 5 起带设备工位）：id / 菜名 / 基础菜价 / 烹饪秒数 / 偏爱客群 / 食材配方 / 解锁势力与门槛（家常菜不填）；`DefaultServedIds` 是开局在售的 3 道，全是家常菜。**加菜只改这里**，菜单、点单、厨房、自检全部读它。独家菜排末尾 —— `EnsureValid` 补菜按目录顺序走，先补家常的。
  - `InnInventory.cs`：食材库存（纯 C#）。`RestockCost()` 报价、`RestockDaily()` 到货、`Buy()` 手动采买、`TryConsume()` **先整体校验再扣料**、上限 = `BaseCapacity + 橱柜数 × CapPerCabinet`。
  - `InnMenu.cs`：今日菜单（纯 C#）。在售 **3–5 道硬边界**（`MinServed` / `MaxServed`）、`Toggle` 带拒绝原因、`PickFor(faction, canCook, rng)` 只在「在售且料够」里挑且客群匹配权重 ×3。**收 `GuestFaction` 而不是 `GuestData`**，这一层才能离线自检。
  - `InnKitchen.cs`：厨房订单队列（纯 C#）。**串行**只推进队首，`Speed` 由厨子与灶台数决定；`CompleteFront()` 是玩家亲手出菜，`TakeRemaining()` 交出**没做完**的单（保持原状），`InnKitchenClose.Caught()` 判「打烊时做到六成算赶上」。
  - `InnCook.cs`：厨子（自举 MonoBehaviour）。只负责「厨房会不会自己转」+ 按键（`C` 雇/解雇、`K` 手动出菜、`J` 开关菜单面板），**不判需求、不结算**。第 11 周不做厨房动线，没有实体模型。
  - `NeedMatcher.cs`：纯静态判定，**与房间无关的数值口径**（餐位 / 备料 / 房费 / 收入拆账）的唯一真源；入参 `PlacedFurnitureInfo`（标签 + 占地格 + 到入口曼哈顿距离），不依赖场景。第 12 周把「客人要什么房」整体交给 `InnRoomLayout`，这里不再判标签。
  - `InnRoomTag.cs`：`RoomTag`（静修/兵器/雅室，位标志）+ `RoomType`（通铺/地字房）+ `RoomTagInfo`（显示名 / 达成条件 / 客人愿望文案）。文案唯一真源，面板与日结都读它。
  - `InnRoomLayout.cs`：房间聚类 + 标签检测 + 分房（纯 C#）。`Build` 把布置聚成房间、`Plan` 按客人愿望挑房（掌柜在岗才精挑）、`Describe` 给面板一行文案。**「这间房卖什么」只在这里判**。
  - `InnRoomBook.cs`：挂牌表（静态纯数据，key = 床的格坐标 `x_z`）。`Set/Get/Prune/Export/Import`；床一移动 key 就变，旧挂牌自然成为孤儿（存档导出时清掉）。
  - `InnRoomLedger.cs`：客房账本（纯 C#）。按**房间 key**（床的格坐标）记占用，`Configure(rooms)/TryOccupy(key)/IsOccupied(key)/FirstFree/ResetUsage`；一间房每天只接一位。用 key 而不是下标，是因为玩家在低 z 处插一张床会让所有下标后移、把「已入住」标到隔壁房。取代旧的 `BedLedger`（计数式，分房时不知道哪间空）。
  - `InnSteward.cs`：掌柜（自举 MonoBehaviour）。只负责「分房精不精」+ 按键（`P` 雇/解雇、`T` 开关客房面板），**不判需求、不结算** —— 和 `InnWaiter` / `InnCook` 同一条原则。
  - `InnRank.cs`：客栈等级表（纯 C# 静态表，4 档）。`Of/Clamp/Label/IsMax/Next/CanUpgrade/RequirementText`。升级门槛（扩建次数 + 客房数 + 银两）与各级加成、钱庄额度的**唯一真源**；面板与自检都读它，不各写一份。
  - `InnBank.cs`：钱庄账本（纯 C#，不碰 `PlayerWallet`）。`Principal/InterestDue/Available/TryBorrow/Repay/RollInterest/Reset`；进出银两由 `InnDirector` 负责，这里只记欠多少。
  - `Data/InnConfig.cs`：经营数值集中配置（SO），数值源 `doc/demo_tuning.csv`。
  - `InnPlaytestLog.cs`：playtest 埋点。`RuntimeInitializeOnLoadMethod` 自建、随场景常驻，把每天数据追加到 `persistentDataPath/playtest_log.csv`。
  - `Guest.cs`：单个客人状态机（走近 → 等待并轮询判定 → 入住收钱/超时离场），不直接读写钱包。
  - `InnDirector.cs`：日循环导演（错峰放客 → 判定 → 结算 → 日结 → 次日）+ 布置快照组装 + HUD 状态出口 `InnHudState`。
  - `InnExpansion.cs`：扩建单例，`TryExpand` = 次数上限 → 余额 → `TrySpend` → `GridSystem.Expand` → 存档；`CurrentSize` / `NextCost` / `ExpandCount`（由尺寸反推，读档后价格自然接上）供 HUD 读。
  - `UI/Core/UIToast.cs`：静态提示通道（`Show` / `ShowWarning`），HUD 订阅后统一显示，外部提示优先于导演提示。
  - `Assets/Editor/GuestGenerator.cs`：菜单 **客栈/生成客人数据**，产出 `Assets/Resources/InnConfig.asset` + `Resources/Guests/guest_*.asset`（含 `faction` / `complaintLine`；运行时 `Resources.Load` 自动接管，无需拖引用）。**改 `GuestData` 字段后必须同步本文件，否则跑一次菜单就把新字段写回旧值。**
- **UI 管理（第一阶段 + 生成器模式）**
  - `UIManager.cs`：面板 Show/Close/Refresh、Popup 栈、输入模式切换；`ShowPanel<T>` / `Refresh<T>` 按类名推导 panelId。
  - `UIPanelRegistry` / `UIPanelConfig`：面板 id 与 Prefab/层级配置（ScriptableObject）。
  - `UIPanelBase` / `UIPanelHandle`：面板基类与运行时句柄，生命周期 `OnShow` / `OnRefresh` / `OnClose`，参数用 `Arg<T>(object[], index)` 解包。
  - 已生成面板：`HUDPanel`、`DailyReportPanel`、`ShopPanel`、`BuildPanel`、`MainScreenPanel`、`RumorBookPanel`、`QuestPanel`（`UI/Panels/<Name>/` 下 Base + 业务类，Prefab 在 `Assets/Prefabs/UI/`）。
  - `MenuPanel`（第 11 周）、`RoomPanel`（第 12 周）、`LedgerPanel`（第 13 周）与 `FactionEventPanel`（第 14 周）是**没有预制体**的面板：整屏由代码搭（菜单：库存/可滚动菜谱/采买；客房：每间一行 + 点行循环挂牌 + 雇掌柜；账房：等级与升级按钮 + 钱庄借还 + 江湖关系四行好感条（第 14 周第三段）；势力事件：正文 + 三个选项，没有关闭按钮）。菜单的菜谱区是 `ScrollRect` + `RectMask2D`（12 道塞不进一屏，行高不动、一屏仍是 6 行）。`UIManager.InstantiatePanel` 在 prefab 为空时走 `BuildPanelInCode`，只认这四个 panelId —— 其余缺 prefab 仍然报错，免得配置漏了却静默半残。一周改三次版式的面板不值得维护一份 YAML。
  - `InputModeVariable`（SO）+ `GameInputGate`：输入模式由 SO 承载，玩法层不反向依赖 `UIManager.Instance`。
  - `UIDemoController`：开发期 F1 刷新 HUD、F2 打开日结、B 打开商店、F3 打烊、F4 来客、F5 扩建、F6 倍速、F7 日志目录、F8 重开一局、F9 清空风闻已读、L 委托面板、G 领取委托奖励（`H` 雇/解雇店小二在 `InnWaiter` 自己那里，因为它不依赖 UI 层）。
  - 详见 [doc/ui-system.md](doc/ui-system.md)。

## 当前运行链路

1. 玩家拖拽已有家具，或从商店购买（`ShopPanel` 校验余额 → 关闭 Popup → `PlacementPreview.StartPlacement` → 落位成功后 `PlayerWallet.TrySpend` 扣款）。
2. 位置通过 `GridSystem.SnapToGrid` 吸附到网格点（基于左下角原点换算）。
3. 通过 `GridSystem.IsPositionAvailable` 校验可用性；尺寸由 `GridSystem.GetFootprint` 按当前旋转交换长宽。拖动已有家具时额外传入「原位置 + 原 footprint」作为忽略区（`IsPositionAvailable(pos, size, ignorePos, ignoreSize)`），占用表全程不动。
4. 依据校验结果切换材质，提供可视化反馈。
5. 确认放置后，`FurniturePlacer` 先更新家具 Transform，再 `RebuildGridOccupancy()` 整表重建占用，最后标脏存档；落位失败/取消只回退 Transform，不碰占用表。
6. 客人侧：`InnDirector` 按 `InnConfig` 生成 `Guest` → `NeedMatcher.Matches(guest, 当前布置快照)` 判定 → 需求满足进 `Ready`（等人接）→ 跑堂/玩家点击/兜底自助调 `TryServeGuest` 收钱、超时按失败策略惩罚 → 日终 `DailyReportPanel`。
7. 跑堂侧：`InnWaiter` 每 0.25s 从 `InnDirector.ReadyGuests` 挑最近的一位 → `NavMeshAgent` 寻路走过去 → 到达后调同一个 `TryServeGuest(guest, InnServeSource.Waiter, out income)`；家具的 `NavMeshObstacle` 决定他能从哪条缝穿过去。
8. 调试时 `GridSystem.OnDrawGizmos` 会绘制网格线、标出 `entryCell`（黄框），并在每个格子中心显示 `(x,z)` 坐标（左下角为 `(0,0)`）。

## 需要保持的约定

- `ScriptableObject` 类保持为纯数据容器，避免引入场景态行为。
- `MonoBehaviour` 类聚焦单一运行时职责（网格、放置、预览等）。
- 任何会改变家具 Transform 的功能，都必须重建占用表并标脏存档数据。
- 占用表只能由 `FurniturePlacer` 从已放置列表派生重建，不要在别处直接写格子。
- 优先复用既有摆放链路，不重复实现射线检测与可放置校验逻辑。
- 公共 Inspector 字段默认保持稳定，如需改名要附带迁移方案。
- 网格坐标约定统一以左下角为逻辑原点；显示与判定必须使用同一坐标基准。

### 寻路与员工（v0.4 第 9 周起）

- **NavMesh 只预烘焙，不在运行时重烘**。地面不变、家具在动；运行时烘焙还要装 `com.unity.ai.navigation`，工程没装。改了网格基准尺寸或入口位置，要重跑 **Tools/客栈/烘焙地面 NavMesh**。
- **家具挡路只走 `NavMeshObstacle`**，不要把家具塞进烘焙源 —— 塞进去之后玩家把家具拖走，路还是断的。
- **员工只能替代「谁去点那一下」**，不许自己判需求、不许自己算收入。所有接待必须收敛到 `InnDirector.TryServeGuest`，否则日结归因会分叉。
- `NavMeshObstacle.size` 一律用**未旋转**的格数（方向交给 root 旋转），新增家具时不要传入 `GetFootprint` 的结果。
- 拖动家具时必须 `InnObstacle.SetCarving(false)`，落位/取消后恢复 —— 漏了会出现「客人和跑堂穿过家具」。
- **雇人是要花钱的（第 15 周起）**：雇/解雇只能走 `InnDirector.TryHire` / `Fire`，岗位组件不许自己改 `onDuty`（会变成「人在岗但没扣钱」）。工钱在 `StartDay` 里预付，付不出按 `InnPayroll.WhoToCut` 走人 —— 那套「按性价比从高到低逐个能付就先付」的写法有专门的自检回归断言，别改成「反过来砍到付得起为止」（会把 7 两的玩家的人全赶光）。
- **闹事的扣分只有一处口径（第 15 周第 4 步起）**：`InnReputation.OnLost(behavior, calmTrouble)` 不自己判「护院在不在」，**5 → 3 的换算只写在 `InnGuard.TroubleLoss`**。以后要加「别的岗位也能减轻闹事」，改 `InnGuard` 的判定，别在 `OnLost` 里加分支 —— 声誉的扣分点一旦分裂成两处，日结和面板就会给出两个数。
- **词条只改一处数值（第 15 周起）**：`InnStaffSkill` 只回答「几级 = 多少倍率/加成」，`InnWaiter.Speed` 与 `InnDirector.KitchenSpeed` 只负责乘/加，**都不判「学没学」**。未学必须是**正好 1 倍 / 0 加成**（自检钉住）—— 差一点点就会让没请过师傅的伙计和旧版本行为不一致。想加「跨障碍 / 同时接单 / 批量出菜」之前先读 [staff-skill.md](doc/staff-skill.md) 第 2 节「为什么不做这些」。
- **对街分账只有一处口径（第 16 周起）**：两家各按**本镇总客流**算份额，额度按先后顺序发，合计 ≤ `townFlow − 1`。要改分流规则先改 `InnRivals.TakeGuests`，别在 `InnDirector.StartDay` 里另加一次抽取。风闻的预告与生效**必须错开一天**，且预告的每条都要在日结有兑现回声 —— 假消息比没消息更伤。
- **第 17 周口径**：难度基准档「江湖掌柜」六系数**必须全 1**，否则第 9–16 周所有仿真结论作废；倍率只改日薪、不改雇金与收入。经营事件和势力事件是**两张表、两套冷却**，同一天只弹一类，共用面板但结算分两处（`TryResolveInnEventOption` / `TryResolveFactionEvent`）。正邪秤只由事件选项改，接待客人不改；踢馆判定只在 `InnGuard.CanIntercept`。事件 id 写进存档，**发布后不要改**
- **第 18 周口径**：委托总数 15（主线 8 + 支线 7），主线章节**必须**按章解锁 —— 面板只渲染当前章，不锁就会「看不见却照拿奖励」。快照类目标（等级/扩建/风闻/事件）在 log 里是**覆盖**不是累加，重复调用安全；累计类（接待）才是加法。成就判定只在 `InnAchievementRules.Check`（纯函数），`InnAchievementBook` 只负责存取 PlayerPrefs，自检不得调 `Evaluate`。图鉴与成就**跨局保留**，`F8` 不清 —— 它们属于玩家，不属于这一局。委托 id / 成就 id 发布后不要改
- **候选池不落盘、手艺买断进店（第 15 周第 5 步起）**：`InnCandidates.Generate` 是纯函数（种子 = 天 + 等级 + 声望），**别改成按人存等级** —— 那会推翻第 2 步的岗位词条簿、存档 v7 与「换人不退钱」。雇人的扣钱只在 `InnDirector.TryHireInternal` 一处（`TryHire` 与 `TryHireCandidate` 都走它），候选人的溢价加在雇金上，**日薪不许浮动**（分叉到发薪 / 砍人 / 日结 / 仿真）。门槛判定只在 `CanHireCandidate`，面板不自己判钱和人在不在。
- **厨房有排队上限**：`InnKitchen.Capacity` 排满后 `Enqueue` 返回 **null**，调用方必须把它当「这顿没接」处理（不扣料、掉满意度、记 `kitchenBusyToday`）。这是「出菜慢」唯一的真实代价，去掉它刀法就退化成面板上的一个数字。

### 家具模型（v0.4 第 10 周后）

- **结构固定三件套**：根节点只有 `Transform`；子物体 `Collider` 只挂一个 `BoxCollider`（尺寸＝所有拼件的实际包围盒，供选家具的射线命中）；每个拼件只有 `MeshFilter` + `MeshRenderer`，**不许再挂 `Collider`** —— 挂了之后一次点击会命中好几个碰撞体，`GetComponentInParent<FurnitureItem>` 看着还能用，但拖拽/选中会出现重复命中。
- **`+Z` 是家具正面**（椅背、床头、门板都在 `-Z`）。旋转仍然只绕 Y，footprint 仍由 `GridSystem.GetFootprint` 换算，拼件表里**不要**为了「转个角度更好看」让部件伸出占地格 —— 会压到邻格。
- **拖拽染色必须遍历整棵子树的 `Renderer`，并用 `MaterialPropertyBlock` 覆盖 `_Color`**，不能换 `material`。换材质会把拼件各自的木色/布色/金属色一起抹平；材质是共享资产，改了还会污染所有同类家具，松手后还原不回来。
- 改完外观跑 **客栈/刷新家具外观（只重建预制体）**，不要跑「生成基础家具」—— 后者会把 `Assets/Data/*.asset` 里的价格/标签/功能数值写回 `GetSpec` 的默认值。
- **重建 prefab 必须保留根 GameObject 的 fileID**：`FurnitureData.prefab` 存的是 `{fileID: <根 GameObject>, guid: <prefab>}`，只保 GUID 不保 fileID 会静默变成 null 引用 —— 自检报「没有缺预制体的家具：期望 0，实际 17」、商店点家具没反应、已摆的家具重进场景消失。脚本侧 `Tools/gen_furniture_prefabs.py` 从 `Assets/Data/<id>.asset` 读回该 ID 并保留（**不能从被覆盖过的 prefab 里读**，原 ID 已经没了）；编辑器侧 `FurnitureGenerator.RepairPrefabReferences()` 在重建后补回空引用。校验脚本 `Tools/check_furniture_prefabs.py` 会同时比 GUID 与 fileID。

## 本仓库代理改动规则

在此项目中新增或修改代码时，遵循以下规则：

1. **遵守 Unity 序列化约束**
   - 不要随意重命名已序列化的公共字段。
   - 优先采用增量式改动；若必须重命名，需提供兼容/迁移说明。
2. **保持摆放不变式**
   - `placedFurnitures` 是唯一真源；占用表是派生物，只能整表重建。
   - 拖动期不得改占用表；取消/回退路径不得回写占用。
   - 任何改变家具 Transform 的动作都必须重建占用并落盘。
3. **复用现有数据契约**
   - `furnitureId` 是主要检索键。
   - `PlacedFurniture` 是运行时实例的持久化单元。
4. **保持文件归类一致**
   - 运行时玩法逻辑统一放在 `Assets/script/`（含相机，目录大小写已统一）。
   - UI 管理逻辑统一放在 `Assets/script/UI/`。
   - 编辑器工具统一放在 `Assets/Editor/`。
   - 新增数据类按用途选择可序列化类或 `ScriptableObject`。
5. **UI 与摆放互斥**
   - `pauseGameplay=true` 的面板打开时，`UIManager` 把 `InputMode=UIOnly` 写入 `InputModeVariable`，`GameInputGate.AllowsWorldInput=false`，摆放/预览/相机停止响应。
   - Esc 优先关闭顶层 Popup，再处理拖拽/预览取消。
   - UI 面板不直接修改网格占用或 `LayoutSaver` 数据。
6. **改动后验证**
   - 检查修改脚本的编译错误。
   - 若改动摆放流程，至少验证：移动、旋转（非正方形家具 footprint 正确）、取消、保存、重载。
   - 若改动网格可视化，确认 Gizmos 与格子坐标显示正常。
   - 若改动相机，确认 `WASD` 移动与滚轮缩放均生效，高度保持在 3–30 内。
   - 若改动 UI，确认 Popup 打开时摆放/相机暂停，Esc 可关闭 Popup；开发期用 F1 / F2 / B 快速验证。
7. **UI 面板代码生成规范（生成器模式）**
   - 所有 UI 面板一律采用「预制体 + 生成器模式」：`XxxPanelBase`（`[SerializeField]` 字段）+ `XxxPanel`（业务逻辑，继承 Base）。禁止再写单文件直接继承 `UIPanelBase`、在 `Awake` 里手写 `FindRecursive` 绑定字段。
   - 新增面板固定流程：**先创建预制体** `Assets/Prefabs/UI/<Name>.prefab`，子节点按生成器前缀命名（`btn_`/`img_`/`raw_`/`txt_`/`sld_`/`tog_`/`dd_`/`input_`/`scroll_`/`tra_`）；然后在 Project 视图选中该预制体 → 右键 `Assets/生成UIPanel代码`（即 `UIPanelCodeGenerator.ValidateGenerateMenu` 校验的菜单项），生成 `Assets/script/UI/Panels/<Name>/<Name>Base.cs` + `<Name>.cs` 并自动绑定引用。
   - 生成后在 `<Name>.cs` 中编写 `OnShow` / `OnRefresh` / `OnClose` 业务逻辑；同步在 `UIManager` 增加 `CreateBuiltinConfig` 分支与 prefab 字段。
   - 旧单文件面板迁移到生成器模式时，保留原 `.meta`（GUID）不变，避免 prefab 脚本引用失效。
   - 已按此规范落地：`HUDPanel` / `DailyReportPanel` / `ShopPanel` / `MainScreenPanel` / `RumorBookPanel` / `QuestPanel`（`RumorBookPanel` 与 `QuestPanel` 的首版 Base 是手写的，字段名严格按 `btn_`/`txt_` 规则推导，在 Project 视图跑一次生成器会得到同样的结果）；生成器产出的 Base 与 `UIPanelBase` 生命周期命名一致，不存在 `OnOpen` 分歧。`MainScreenPanel` 已接入 `CreateBuiltinConfig`（Popup 分支、`cacheOnClose=false`、不可 Esc 关闭），业务类实现「开始经营」→ `UIManager.EnterGame()`。

## 当前实现状态（截至 2026-12-08）

> 对照源码实测；[doc/architecture-analysis.md](doc/architecture-analysis.md) 是更早时点的审计快照，问题状态以本节为准。

| 项 | 状态 |
| :--- | :--- |
| 目录大小写 `Assets/Script/` vs `Assets/script/` | **已统一**为 `Assets/script/`（相机也在内），旧描述作废 |
| 旋转后占用 footprint 不更新（原 P0-①） | **已修并收敛**：朝向换算统一到 `GridSystem.GetFootprint(baseSize, rotationY)`（90°/270° 交换长宽），`FurniturePlacer` / `PlacementPreview` 都调它，不再各写一份 |
| `occupiedGrid` 在 `Start` 前为 null（原 P0-②） | **已修**：`GridSystem.EnsureGrid()` 惰性初始化 |
| 玩法层反向依赖 `UIManager.Instance`（原 P1-④） | **已解耦**：`InputModeVariable`(SO) + `GameInputGate.Bind`；单例仅 UI 内部使用 |
| `PlacementPreview` 用 `FindObjectOfType`（原 P1-③） | **基本已修**：改 `[SerializeField]` 注入，仅保留旧场景兼容回退 |
| UI 生成器模式 | **已落地**：4 个面板均为 Base + 业务类，Prefab 齐全 |
| `UIPanelRuntimeFactory` / `HUDData` / `DailyReportData` | **已移除**：改为 Prefab 实例化 + `object[]` 参数 |
| 新增模块（旧文档未记录） | `PlayerWallet`、`InputModeVariable`、`ShopPanel`、`MainScreenPanel`、`Assets/Editor/FurnitureGenerator.cs`、`Assets/Editor/UI/UIPanelCodeGenerator.cs` |
| 银两扣款时机 | **已定案并落地**：`ShopPanel` 只校验余额；`PlacementPreview` 在 `AddFurniture` 返回 true 后 `TrySpend`；取消/落位失败不扣款 |
| 起始银两 | **已对齐**：`PlayerWallet.initialSilver = 150`，与 `demo_tuning.csv` 一致 |
| `MainScreenPanel` | **已接入**：启动先显示；Popup 分支（`pauseGameplay`、`closeOnEscape=false`、`cacheOnClose=false`）；点「开始经营」→ `UIManager.EnterGame()` → 关闭并打开 HUD |
| 序列化清理 | **已完成**：`FurnitureCategory` 改英文并锁定索引顺序（`TableAndChair`/`Counter`/`Screen`/`Decoration`/`Lighting`，只可追加）；删除 `PlacedFurniture.instanceId` 死字段；`InnLayoutData.CurrentVersion` + `LayoutSaver.LoadLayout` 版本校验 |
| HUD 银两刷新 | **已接通**：`HUDPanel` 订阅 `PlayerWallet.OnSilverChanged`（`OnShow` 订阅、`OnClose` 退订），落位扣款后数字实时变化 |
| HUD 经营信息 | **已接通**：`HUDPanel` 每 0.05s 从 `InnDirector.GetHudState()` 拉「第 N 日 / 满意度 / 当前客人需求 / 耐心条 / 事件提示」，无 `InnDirector` 时回退旧参数刷新（F1 仍可用）；HUD 预制体由 240×110 白底改为 480×200 深色面板（原白字压白底不可见的问题一并修掉） |
| HUD 床位显示 | **已接通**：`GridText` 拼成「破店｜大堂 7×7｜客房 2/4（挂 1）｜声誉 56…」，读 `InnDirector.BedsUsed/BedsTotal`；床位满 + 还有客人流失时，日结 `lostBreakdown` 会出现「床位已满」 |
| 床位上限（信号 C） | **已实现**：一床一天一位客人。`InnRoomLedger` 记账，`InnDirector.TryServeGuest` 把「判需求 + 抢铺位 + 结算」做成原子操作（避免两位客人同时看到最后一张空床），铺位在新的一天 `ResetUsage()`。效果：满配 8 床 + 全套占 23/25 格（92%），把「空间」第一次变成硬约束 |
| 江湖客人（v0.3 第 5 周） | **已完成**：`GuestFaction`（无门派/正派/邪派/朝廷/商帮）+ `GuestData.faction`，本阶段**只做展示**（气泡 + HUD「文人·正派」），好感度联动留 v0.5 第 14 周。**五类客人覆盖五条势力**（旅人无门派 / 文人正派 / 侠客邪派 / 商贾商帮 / 官差朝廷，官差是第 14 周补的）—— 第 11 周的「客群偏爱」才有四条分支，否则侠客与商贾会共用商帮那张表；缺需求离场时客人先抱怨一句再走（第 8 周起改由 `InnDialogue` 按客型挑，`complaintLine` 退为兜底） |
| 需求气泡 | **已实现**：`GuestBubble` 给每位等待中的客人头顶挂一块 World Space Canvas（名字·势力 / 缺什么），绿=可入住、红=缺家具、橙=**床位已满**（和「缺家具」必须分开色，否则玩家会以为还得再买屏风）。排队时按 3 个高度槽错开；气泡只读 `DescribeMissing` 的输出，不新增判定真源 |
| 风闻簿（v0.3 第 6 周） | **已实现**：`RumorCatalog` 10 条指南文案（每条只讲一条已实现规则）+ `RumorBook` 已读状态（`PlayerPrefs`，跨局保留）+ `RumorBookPanel`（单条翻阅、打开即算读过、首尾置灰）。**先按 Popup 落地**，未等 UI 第二阶段 Normal 层（理由见 [ui-system.md](doc/ui-system.md) 新增 panelId 表下方） |
| 对街对手（v0.3 第 7 周） | **已实现**：`InnRival` 只争白日客流，份额按声誉差算并带 carry 小数池；**客流口径改成「本镇 6–8 → 玩家到手 6–7」**，难度与改动前持平，多出来的是可解释性（日结/toast 直说分走几位） |
| 玩家声誉 | **已实现**：`InnReputation` 初始 50、接待 +1.5 / 差评 −3 / 闹事 −5；HUD 的「声誉」与「满意度」是两个数（前者长期决定份额，后者是当日服务分，v1.1 起有产出：高口碑赏钱 + 日结声誉加减）。床位不够也算差评 —— 先买床同时是保声誉 |
| 基础委托（v0.3 第 7 周） | **已实现**：`InnQuestCatalog` 5 条（合计 140 两 + 3 件家具 + 声誉 3）；`InnQuestLog` 推进度、`InnQuestBoard` 发奖、`QuestPanel`（`L`）展示；家具奖励按 `G` 免费落位，`Esc` 取消会存回队列 |
| 门口小乞丐 | **已实现**：场景 `RumorBeggar` 对象，`Start` 时按入口格外偏一格半就位；身体/BoxCollider/头顶气泡运行时自建，气泡按未读数招呼（「新到 N 条闲话」这类，橙色=还有未读）。点击走自己的 `Physics.Raycast`（先过 `GameInputGate` 与 `IsPointerOverGameObject`），命中自己才开簿，不抢 `FurniturePlacer` 的点击 |
| 声音与台词（v0.3 第 8 周） | **已实现**：`InnSfxSynth` 现算 5 个音效（铜钱/门轴/扫兴/铃声/更鼓）+ 16 秒五声循环 BGM，`InnAudio` 自举播放并订阅经营事件，`M` 静音存 `PlayerPrefs`；**`Assets` 里没有任何音频文件**。台词拆成「客型 × 是否没床」的池子（每型 4 句抱怨），客人站定先招呼 1.4s 再谈需求。文档与更新说明见 [release_v0.3.md](doc/release_v0.3.md) |
| 寻路（v0.4 第 9 周） | **已实现，预烘焙**：`Assets/Editor/InnNavMeshBaker.cs` 菜单烘焙出 `Resources/InnNavMesh.asset`（14×14，覆盖 9×9 上限 + 门口外扩 2 格），`InnNavMesh` 运行时装载。**明确不采用运行时烘焙**（地面永不变形、家具在动、工程未装 `com.unity.ai.navigation`）；家具走 `NavMeshObstacle` 挖洞，拖拽期间关 carve。见 [nav-and-staff.md](doc/nav-and-staff.md) |
| 店小二（v0.4 第 9 周） | **已实现 1 个岗位**：`InnWaiter`（自举 + `NavMeshAgent`）从 `ReadyGuests` 挑最近的一位走过去，调 `TryServeGuest(guest, InnServeSource.Waiter, …)`；`H` 键雇佣/解雇。客人需求满足后进 `Ready`（不再立刻进屋），没跑堂则当场自助、有跑堂来不了则 6 秒兜底；`Ready` 期间耐心照常下降，所以布局堵死会有真实代价。体力 100/接待 −20，见底去最近的 `chair_01` 歇脚 |
| 等级与钱庄（v0.4 第 13 周） | **已完成**：`InnRank` 4 档（破店/小店/中级客栈/名号客栈），升级卡**扩建次数 + 客房数 + 银两**三条门槛，回报是客流 +1~3/日、房费 +1~3 两/位、钱庄额度 200→1200 两，并**解锁高档家具**（雕花床/方桌/橱柜货架 = 2 级，大灶/灯笼 = 3 级，刀枪架 = 4 级；柜台 Phase 2 起为 1 级掌柜工位）；`Y` 开账房面板升级与借钱。`InnBank` 日息 2%（付不出滚进本金），日结自动结息并单列一行。等级随布局存档（`InnLayoutData.innRank`，version 4），旧档读出 0 兜到 1 级，`F8` 重开一局等级与债务一起清零 |
| 客房标签（v0.4 第 12 周） | **已完成**：房间 = 一张床 + 周围 2 格内的家具（无墙，按距离聚类）；房型 通铺（木床）/ 地字房（雕花床）；三标签 **静修 / 兵器 / 雅室** 由家具组合检测，玩家在 `T` 面板**挂牌**决定这间房卖哪个；`P` 雇掌柜后按标签精挑客人、标签房收 `roomTagFeeBonus` 溢价，没掌柜则先到先住、住不合心意扣满意度。挂牌随布局存档（`InnLayoutData.rooms`，version 3），床移动即失效。天字房 / 小院 / 暖阁留 v0.5 |
| 菜谱与食材（v0.4 第 11 周） | **已完成**：4 种食材（米/菜/肉/酒）+ 6 道家常菜（白粥 10 两 … 花雕鸡 18 两；第 14 周 4 道势力独家菜 + Phase 5 2 道蒸菜，共 12 道），菜单在售 **3–5 道**；客人只点「在售且料够」的菜，客群匹配的菜被点率约 ×3；每日开门自动进货（先问价，钱不够就不进），`J` 面板可手动采买、库存上限 = 24 + 橱柜数 × 8。**餐饮收入从「入住即收」改成「下单 → 出菜 → 入账」**：房费当场收，饭钱等 `InnKitchen` 串行做完才进钱包；雇厨子（`C`）自动出菜（1.6 倍 + 每多一口灶 +0.15），没厨子按 `K` 自己做；打烊强制清算剩余订单，不漏饭钱。缺料时客人照样入住但没有饭钱、满意度 −3，日结写「缺料 N 位」。 |
| 接待来源 | **已收敛**：`InnServeSource`（Self/Waiter/Player）只影响「小费」与「日结计数」，判定仍只有 `InnRoomLayout.Plan` + 客房账本两个真源。日结底部显示「小二引路 N/M 位」 |
| 雇工成本（v0.5 第 15 周，第 1 步） | **已完成**：岗位从「一键免费切换」改成**雇金 + 日薪**（店小二 15/6、厨子 10/4、掌柜 25/8、说书人 20/6、护院 8/3），**开工时预付**而不是打烊再结（顺带堵住「下午雇人晚上解雇」白用半天）。雇/解雇只能走 `InnDirector.TryHire` / `Fire`，岗位组件不许自己改 `onDuty`。付不出工钱时按「掌柜→店小二→厨子→说书人→护院」逐个能付就先付，付不起的当场走人 —— **手里还有钱就不会把人赶光**（7 两时留店小二，不是全赶走）。日结单列一行 `工钱 10 两（店小二 6 + 厨子 4）`。自检 `Tools/客栈/自检 雇工成本` 90 条。**仿真已补上工钱与小费**：跑堂 6 + 厨子 4 开工预付、小费 2×入住约 12 两/日，跑堂净 +6 两/日（3 天回本 15 两雇金）。见 [staff-skill.md](doc/staff-skill.md) |
| 说书人（v0.5 第 15 周，第 3 步） | **已完成**：第四个岗位，**不碰店里任何流程**，只在开门时改三个数 —— ① 每接待一位客人多攒 **0.5 声望**（走 `InnReputation.OnServed(bonus)`）；② **每天多招一位文人**（增量客流，插在 `PickGuest` 最前面、不参与势力加权；正派 ≤−35 时招不来，不许绕过「敌对不来」）；③ 江湖传闻触发率 **50%→65%**（`FactionEventBook.Pick` 多一个 `triggerChance` 参数）。**前置是大堂茶座**（`diningSeats ≥ 2`）—— **在岗 ≠ 开讲**，没茶座就是每天白付 6 两，判定只在 `InnStoryteller.CanPerform`。**不新增家具种类**（新家具要重跑 `FurnitureGenerator`，会覆盖 Data 里的价格/标签；茶座本质就是一桌两椅，用现成餐位判）。定价 **20/6**（雇金/日薪），按「满床时招来的人住不下」这个最坏情况定，不按「一位文人 38 两」定。他没有场景对象，状态就是 `InnDirector` 里一个 bool；没有词条（本事是嘴不是身手）；砍人顺序里**第一个走**。`N` 面板第 4 行，状态列单写「开讲中 / 缺茶座」。自检 `Tools/客栈/自检 说书人`。**仿真结论：净 +6.2 两/日、3.2 天回本；没茶座那档收入一分不差、工钱照付（−6.0/日）—— 声望那 +0.5/位换不到钱，声誉第 5 天就顶满。** 见 [staff-skill.md](doc/staff-skill.md) 第 3 节 |
| 护院（v0.5 第 15 周，第 4 步） | **已完成（只做了半个）**：第五个岗位，**只压「闹事」**——侠客耐心耗尽走人时满意度 −24、声誉 −5，护院在岗只把**声誉那档压回 −3**（= 差评档），**满意度照扣**（他护的是店的名声，不是客人的脾气）。判定只在 `InnGuard.TroubleLoss(baseLoss, onDuty)` 一处，`InnReputation.OnLost(behavior, calmTrouble)` 只负责把算好的数扣掉。**没有前置条件**（和说书人不同：他站在门口本身就是岗位，不需要道具，否则「雇了没效果」玩家看不懂 —— 第 17 周踢馆才需要判「拦不拦得住」）。定价 **8/3**，五个岗位里最便宜，`CutOrder` 里**第一个走**。`N` 面板第 5 行。自检 `Tools/客栈/自检 护院`。**仿真结论：缺兵器房又雇了掌柜 → +15.0 两/日；标签房配齐 → 收入一分不差、工钱照付（−3.1/日）；没掌柜 → 闹事恒为 0，纯支出。正确玩法是去补一件兵器架（25 两买断），所以他在 demo 里更像止血贴。** 见 [staff-skill.md](doc/staff-skill.md) 第 4 节 |
| 第 16 周：对街第二家 + 前瞻风闻 | **已完成（2026-12-08）**：`InnRivals` 管两家对手，**并行算份额（各按本镇总客流 × 声誉份额）、串行分额度（老店优先、至少留 1 位、carry 跨天）**；单家调用与第 7 周完全一致。`V` 键 `RivalPanel`（代码搭、只读，白日无主动手段）。`InnForecast` 三类变数**今日预告、明日生效**（涨价食材 ×2 / 节日房费 +4 客流 +2 / 淡日客流 −2），涨价进 `InnInventory.PriceMultiplier`，风闻簿末页追加「明日风闻」不进目录不计已读。**仿真全面漂移**：满配净 171→155 两/日、回本 2.11→2.32 天、说书人 +6.2→+9.9、护院 +15→+34.2。自检 `Tools/客栈/自检 对手客栈`（38 条）、`自检 前瞻风闻`（53 条）。见 [rival-forecast.md](doc/rival-forecast.md) |
| 第 17 周：三档难度 + 内容 | **已完成（2026-12-08）**：`InnDifficultyTable` 六系数（**基准档全 1**，没有收入倍率、只作用日薪不作用雇金），开档主界面选、开工锁定；客池 5→8（镖师/乞丐/密探）；`InnEventCatalog` 10 条经营事件与 `InnEventBook`（4 天冷却、与 8 条势力事件两表两冷却、同日互斥、共用面板），`InnDirector.TryResolveEventOption` 是面板唯一入口；踢馆补上护院后半岗位（`InnGuard.CanIntercept`：在岗 + 兵器架）；`InnAlignment` 正邪秤只由事件选项改、影响正/邪派权重 ±20% 与踢馆帮腔，账房单列一行。存档 v7→v8。自检 `难度系数`/`新客型`/`江湖事件`。**仿真全表重跑**：满配净 155→136 两/日、回本 2.32→2.64 天、说书人 +9.9→+7.1、护院 +34.2→+14.4。见 [difficulty-events.md](doc/difficulty-events.md) |
| 第 18 周：任务与图鉴 | **已完成（2026-12-08）**：`InnStory` 主线三章（8 条委托，章 = 三次升级）+ 支线 7 条（删掉与主线重复的「初来乍到」，加「乞儿入行」三步）；`InnQuest` 加 `chapter`/`requiresId`、四种新目标（等级/扩建/风闻/事件）；**章节门**挡「看不见却照发奖」；`InnCodexBook` 图鉴（客人 8 型 + 家具 17 件，跨局）+ `InnAchievementCatalog` **12 条成就**（2 称号、1 家具奖）+ `InnProgressBoard` 轮询评成就；`I` 开 `CodexPanel`。自检 `主线与成就`；旧自检与数据完整性检查同步到 15 条口径。见 [story-codex.md](doc/story-codex.md) |
| 招聘 UI（v0.5 第 15 周，第 5 步） | **已完成**：`N` 面板第三段「今日应聘」（窗口 640→**900**）。每天按「天 + 等级 + 声望」确定性刷候选人，**等级管来几位（3/4/5/5）、声望管最多带几级（60 起入门、85 起精通）**；生成是纯函数、不落盘、存档仍 v7。自带手艺按「学费总和 × 0.8」折进**雇金溢价**（轻功入门 16 / 精通 52、刀法入门 12 / 精通 40），一次付清比「先雇白身再请师傅」省 3–13 两但要当场拿得出钱。**手艺买断进店**：写进 `InnStaffSkillBook` 的岗位条目、解雇不丢，没推翻第 2 步「换人不退钱」；只浮动雇金、不浮动日薪（日薪分叉到发薪 / 砍人 / 日结 / 仿真四处）。雇人扣钱收敛到 `TryHireInternal` 一处；`CanHireCandidate` 拦「岗位已有人 / 手艺已到顶 / 钱不够」，面板只读结论。自检 `Tools/客栈/自检 招聘候选人` 86 条。**仿真没重跑**（理由见 staff-skill.md 5.5）。见 [staff-skill.md](doc/staff-skill.md) 第 5 节 |
| 武功词条（v0.5 第 15 周，第 2 步） | **已完成**：两条词条、三级（未学/入门/精通）、**一次性花费且不随雇人重置**（换人不退钱、手艺不丢）。**轻功**（店小二）移速 ×1.30 / ×1.60，20/45 两；**刀法**（厨子）出菜速度 +0.4 / +0.8，15/35 两。掌柜**不给词条**（判断力不是身手）。门槛判定只在 `InnDirector.CanLearnSkill`、扣钱只在 `TryLearnSkill`；效果只有一个出口（`WaiterSpeedMultiplier` / `SkillKitchenBonus`），`InnWaiter` 与 `KitchenSpeed` 只乘/加。**同时补了厨房排队上限 3 单**（排满就拒单、料不扣、满意度 −2、日结单列一行）—— 在此之前厨房无限排队 + 打烊全量清算，出菜快慢一分钱不差，刀法根本没有载体。界面是新面板 **`N` 伙计**（四人雇/解雇 + 两条请师傅），存档 version 7。自检 `Tools/客栈/自检 武功词条` 66 条。**仿真已建厨房串行队列**：结果和预期相反 —— 客人 20–35 秒才来一位，最慢一品锅 22s÷1.6=13.75 秒也已出锅，厨房峰值只有 1 单，上限 3 单（甚至压到 1 单）从不触发，刀法仍是 0 两/日收益。见 [staff-skill.md](doc/staff-skill.md) 第 2 节 |
| 家具功能化（v0.4 第 10 周） | **已实现**：`FurnitureData` 加 `diningSeats` / `roomFeeBonus` / `mealBonus`，`NeedMatcher.MealValue` 把「餐位 → 翻台加成」「备料 → 餐饮加成」算进单人餐费（两段各自封顶），`BestRoomFeeBonus` 取全场最好的床。桌椅因此从「有/没有」变成「有几桌」：日收入 230 → 270 两（8 位客人），见 [playtest_sim.md](doc/playtest_sim.md) 第 10 周对照 |
| 家具商店分类 | **已实现**：`InnFurnitureInfo.ShopTabs` 6 个页签（全部/桌椅/床铺/厨房/陈设/器物），`ShopPanel` 在 `ScrollRect` 顶部现搭页签行并把 Viewport 顶边收进来（页签**不能**放进 Content，否则翻两行就滚走了）；每行两排文字 —— 名字+分类、功能说明（数值优先）。每个 FurnitureCategory 必须**正好**落在一个页签里，数据完整性检查会验 |
| 撤销 / 重做（v0.4 第 10 周） | **已实现**：`LayoutHistory`（快照法，上限 30 步）+ `FurniturePlacer.CaptureLayout/ApplyLayout`，`Ctrl+Z` 撤销、`Ctrl+Y` 重做。购买记录 `silverDelta = -price`，撤销自动退钱；重做前先查余额，钱不够整条不执行（不出现「布局改了钱没扣」）。拖动、读档、重开一局都会清掉对应状态 |
| 旋转碰撞打磨 | **已实现**：`GridSystem.ClampToGrid` 把吸附点夹到「footprint 完全在网格内」的最接近位置 —— 长条家具贴墙转 90° 会多占出一格，不夹回来的话玩家只看到凭空变红，读不出是越界。界内位置原样返回，不引入浮点抖动 |
| 家具种类 | **18 种**（第 10 周从 9 种扩到 17 种，Phase 2 加板凳 `stool_01` 到 18 种）：木床/雕花床、木桌/方桌/木椅/长凳/板凳、灶台/大灶、屏风、兵器架/刀枪架、橱柜/货架、柜台、灯笼、花瓶、地毯。`Assets/Editor/FurnitureGenerator.cs` 的 `FurnitureIds` 与 `GetSpec` 是唯一生成入口，**手改 YAML 会被下次跑菜单覆盖** |
| demo Phase 2 | **已完成**：`Guest`（走近→等待轮询→入住/离场）+ `InnDirector`（日循环、错峰放客、收入/支出/满意度、日结转次日、HUD 状态、F3/F4 调试口）；场景新增 `InnDirector` 对象；`GridSystem` 加 `CellToWorld` / `EntryWorldPosition`；`InnDirector` 开局改为等 HUD 打开后才营业 |
| demo Phase 3 | **已完成**：`InnExpansion`（单例）+ HUD「扩建」按钮 + `UIToast` 提示通道；价格 80 起、每次 +40、上限 4 次（5×5 → 9×9，每次 +1 格；Phase 6 改为按区：每区 2 次、每次 +1，大堂 7→9 / 二楼 / 后院 5→7）；**每次扩建当日客流 +2**（`InnConfig.expandGuestBonus`），让扩建有正回报；网格尺寸随布局存档（`InnLayoutData` v2）；读档前 `GridSystem.ClearOccupancy` 修掉旧占用残留；`FurniturePlacer` 点 UI 不再穿透；读档时校验存档尺寸是否落在「基准 + n×步长」，拦住改过基准尺寸的旧档 |
| demo Phase 4 | **工具已就绪**：`InnPlaytestLog` 每日自动落 `playtest_log.csv`（到店/入住/流失、收支、`layoutSignature`、丢客归因、当日耗时）；`InnDirector.RestartSession()` + `F8` 不退出运行换摆法；`F6` 时间倍速 1×/2×/4×；菜单 **Tools/客栈/经济速率体检** 预判「日收入 vs 家具总价」量级。操作与判定见 [doc/playtest.md](doc/playtest.md) |
| demo Phase 1 | **已完成**：`FurnitureTag` / `GuestData` / `InnConfig` / `NeedMatcher`（纯逻辑，入参 `PlacedFurnitureInfo`）；`FurnitureData` 加 `providesTags`；家具库补齐 `bed_01` / `weapon_rack_01` / `stove_01` 并打标签；`GridSystem` 加 `entryCell` / `GetDistanceToEntry` / `Expand`；`FurniturePlacer` 加 `PlacedObjects` |
| 需求自检 | 项目**未引入** `com.unity.test-framework`，改用 Editor 菜单 **Tools/客栈/自检 NeedMatcher**（31 条断言：收入、餐位与备料加成、床数统计、势力展示映射。**匹配规则与床位账本在第 12 周搬到「自检 客房与挂牌」**），不以新增包换取测试 |
| 委托与对手自检 | 菜单 **Tools/客栈/自检 委托与对手**（`Assets/Editor/InnProgressSelfTest.cs`，47 条断言）：分流 clamp 与小数池、至少留 1 位、声誉增减与档位、委托推进/封顶/重置、奖励文案格式 |
| 台词与音效自检 | 菜单 **Tools/客栈/自检 台词与音效**（`Assets/Editor/InnFlavorSelfTest.cs`，56 条断言，含循环）：每客型抱怨 ≥4 句且无空句/重复、没床位台词存在、未知客型落到通用池不清音；5 个音效逐个建 Clip 并检查**不是静音**（采样峰值 >0.1）、BGM 长度 16 秒且尾部已淡出。合成的典型故障是「Clip 建得出来但全零」，必须靠断言抓 |
| 店小二与寻路自检 | 菜单 **Tools/客栈/自检 店小二与寻路**（`Assets/Editor/InnStaffSelfTest.cs`，60 条断言）：体力阈值取闭区间（`=20` 算累、`=60` 可回岗）、clamp 不出负/不超上限、三种恢复速率严格递增、`deltaTime ≤ 0` 不改变；选客最近优先且跳过冷却、冷却数组偏短不越界；`NavMeshObstacle` 尺寸按**未旋转**格数、重复挂载只有一个组件、carve 开关；烘焙资产存在、覆盖 ≥9 格、**真的烘出可行走多边形**（临时挂上去数三角形，否则「烘焙成功但零三角形」查不出来）；配置自洽（体力够做 2 位、歇脚快于待命快于走路） |
| 家具与撤销自检 | 菜单 **Tools/客栈/自检 家具与撤销**（`Assets/Editor/InnFurnitureSelfTest.cs`，57 处断言调用，其中分类页与真实资产两组在循环里逐项跑）：撤销栈推入/取出/重做清空/栈深封顶/`Peek` 语义、空操作不入栈（否则玩家连按 Ctrl+Z 会觉得没反应）、`Clone` 必须深拷贝、浮点极小差视为同一位置；功能文案（餐位/房费/备料/纯装饰）；**每个 FurnitureCategory 必须正好落在一个商店页签里**；`ClampToGrid` 只往里挪、界内原样返回、超尺寸不抛异常；真实资产 ≥15 且 ≤20 种、无缺预制体、餐饮家具必有餐位、备料家具必有加成、房费加成只挂在床上；**外观表覆盖全部家具、每件都是多拼件而非单块方块、拼件不埋地不出格不缺材质** |
| 经济与升级自检 | 菜单 **Tools/客栈/自检 经济与升级**（`Assets/Editor/InnEconomySelfTest.cs`，71 条断言）：等级表（钳制 / 满级 / 单调性 / 文案）、升级门槛（扩建、客房、银两分别能拦住人且理由说得清、满级不能升、越界等级按 1 级判）、钱庄（额度上限 / 借还封顶 / 日息向上取整 / 滚息 / 免息 / 重置）、家具解锁（每级都有新货、木床屏风兵器架地毯花瓶开局可买、雕花床锁 2 级、1 级有买得起的床）、存档（version 4 + `innRank` JSON 往返 + 旧档兜底） |
| 客房与挂牌自检 | 菜单 **Tools/客栈/自检 客房与挂牌**（`Assets/Editor/InnRoomSelfTest.cs`，85 条断言）：房间聚类（半径 2 格 / 归最近床 / 按格坐标排序）；标签检测（静修要屏风 + 距入口 ≥4 + 无桌椅；兵器要兵器架 + 地毯；雅室要花瓶 + 雕花床）；挂牌（单候选自动、多候选必须手选、挂错失效并标记、摘牌回落）；分房（通衢优先普通房、有掌柜没对应房就不将就、没掌柜先到先住不匹配、房满/没床的原因文案）；客房账本（重复占/越界/退房/次日清零/撤房截断）；挂牌存档往返（只导出活着的房、脏 tag 与空记录被忽略、孤儿被清理）；每类客人想要的房都能靠现有家具做出来 |
| 势力好感自检 | 菜单 **Tools/客栈/自检 势力好感**（`Assets/Editor/InnFavorSelfTest.cs`，约 350 条断言）：初始四势力全 0 / 旅人不进表；五档阈值**边界两侧都判**（−35 敌对 vs −34 冷淡、−15 vs −14、+14 vs +15、+34 vs +35）；权重表（敌对 0 / 冷淡 0.5 / 中立 1 / 友善与敬重同为 1.5 —— 敬重同权重是有意的，回报在独家菜）、旅人恒 1.0、三势力全敌对时总权重为 0 且旅人兜底；接待 +1 与**每势力每日封顶 +3**（封顶按势力算、跨天重置、到 +50 时不白占额度、接待旅人不涨任何势力）；事件加减与 ±50 钳制（返回值是实际增量）、`Set` 读档钳制、`Reset` 同时清空当日额度；档位文案（正数带 +、负数不带、旅人空串）、`Ratio` 中点 0.5；加权抽取 `PickIndex`（空表/null/全零返回 −1、**权重 0 的项在 roll=0 时也不选中**、冷淡 0.5 vs 友善 1.5 的分界、10000 次统计里敌对一次都不出现且友善占约 60%）；**事件表**（8 条 / 每条 ≥2 选项、**必须有免费项**否则没钱的玩家会卡在无关闭按钮的弹窗里、整场事件有涨有跌、牵涉 ≥2 势力、单条 delta ≤15、**四股势力各有 4 条能压到自己**、后果文案精确比对防重复拼接）；**事件簿**（触发率边界 0.49 出 / 0.5 不出、pickRoll 落到首尾、**冷却窗口 3 天**：第 1 天演过后第 2/3 天冷却、第 4 天回来、冷却期抽不到它、重复演不增计数且重新计时、天数倒退写不进、全进冷却当天抽不出、脏 id 记不进与导入被过滤、导出 `id:天数` 且按字典序、旧档裸 id 立即可再演、Reset）；**结算**（逐条 delta 落到对应势力、跨事件互不串味、反复同一选项仍钳在 ±50）；**口味称谓**（四势力 × 五档都有词、同一势力五档互不相同、同一档四势力互不相同、旅人与越界势力返回空串、+35/−35 取到的确实是敬重/敌对的词） |
| 雇工成本自检 | 菜单 **Tools/客栈/自检 雇工成本**（`Assets/Editor/InnPayrollSelfTest.cs`，90 条断言）：十条费率与岗位数量/枚举连号（数组下标靠它，脱节会静默取错人）、**日薪必须低于各自产出**（跑堂 6 < 小费 10、掌柜 8 < 标签溢价 16、说书人 6 < 文人房费 19.5、护院 3 < 最好情况 5.8，否则雇人在数学上永远亏）、十几组在岗组合的合计工钱（五人满编 27 两）；「付不起砍谁」的全部边界 —— 钱够一个不走、差一点先砍厨子、13 两砍跑堂留掌柜+厨子、0 两全走、单独在岗、负银两按 0、**返回顺序固定（护院→说书人→厨子→跑堂→掌柜）**；最关键的一条回归断言：**7 两只砍厨子与掌柜、绝不把跑堂也赶走**（改成「反过来砍到付得起为止」会立刻红） |
| 护院自检 | 菜单 **Tools/客栈/自检 护院**（`Assets/Editor/InnGuardSelfTest.cs`，38 条断言）：**5 → 3 的换算**（在岗/不在岗、差评档进函数不该被动到、传 1.5 与 0 与负数都原样返回 —— 压下来只会变小、不会变大）、`SavedPerTrouble()` 就是 5−3、`InnReputation.OnLost` 的**实际扣分**（闹事 50→45、有护院 50→47、差评两档一模一样 47、罚款型也不受护院影响）、**封底**（声誉 3 扣 5 停在 0、名义仍记 5；0 不会扣成负数）、状态字与效果文案（含「−5」「−3」「满意度」「侠客」）、护院**没有词条**且词条簿写不进、`RoleCount = 5` 与枚举连号 |
| 说书人自检 | 菜单 **Tools/客栈/自检 说书人**（`Assets/Editor/InnStorytellerSelfTest.cs`，约 60 条断言）：茶座门槛（0/1/2/3/负数，差几个餐位）、**在岗 ≠ 开讲**的四种组合（没雇有茶座、雇了没茶座都算「不开讲」）、状态字「未雇/缺茶座/开讲中」、三个效果（每天 1 位文人、+0.5 声望、**没开讲必须正好 0**）、传闻概率（0.5→0.65 走容差比较，封顶 1、负数夹 0）、效果文案含门槛与加成、**文人 id 与 `guest_scholar.asset` 对齐**（改名而代码没改 = 每天白加一位客流却没人来）、文人是正派且房费 >1、说书人没有词条且词条簿写不进、四人合计工钱与砍人顺序（**他第一个走**）、`InnReputation.OnServed(bonus)` 的返回是**实际**增量（顶满时变小） |
| 对手客栈自检 | 菜单 **Tools/客栈/自检 对手客栈**（`Assets/Editor/InnRivalsSelfTest.cs`，38 条）：单家回归、carry 累积与钳位、**额度截断部分留在 carry 不作废**、两家并行份额/串行额度（各 10% 时分 1+1、至少留 8 位）、性格差异、15 天成长后差距缩小、空池与文案、份额上下限 |
| 前瞻风闻自检 | 菜单 **Tools/客栈/自检 前瞻风闻**（`Assets/Editor/InnForecastSelfTest.cs`，53 条）：前 3 天无变数、**20 天逐日钉死「第 d 天预告 = 第 d+1 天生效」**、8 天循环三类都出现且涨价不连续、三类数值互不串台、预告不说精确数字而日结说清、**涨价后到货与手动采买都真的更贵**、倍率 0 时单价仍 ≥1 |
| 招聘候选人自检 | 菜单 **Tools/客栈/自检 招聘候选人**（`Assets/Editor/InnCandidateSelfTest.cs`，86 条断言）：规则参数钳制（池下限 1、上限不低于下限、折扣 0–1、门槛写反时精通不早于入门）、**名字表与权重表长度对齐岗位数**（加岗位忘了补表会取到空名字）、等级→人数 1/2/3/4 = 3/4/5/5 与越界钳制、**声望门槛两侧 59/60/84/85**、溢价只读 `InnStaffSkill.CostOf`（0.8 折 = 16/52/12/40）、**纯函数生成同参同果 / 异天异等级异声望换人**、池内不重名且至少一位有词条岗位、**20 批里无词条岗位恒 0 级 0 溢价**（护院在候选池天然最弱）、报价与「买不到提升」判定、文案精确比对、一次付清确实比分期便宜但不是白送；末尾三条「对齐守卫」钉住岗位数 5 / 词条上限 2 / **存档仍是 v7**（谁把这一步改成 v8 立刻红） |
| 武功词条自检 | 菜单 **Tools/客栈/自检 武功词条**（`Assets/Editor/InnStaffSkillSelfTest.cs`，66 条断言）：词条归属（跑堂→轻功、厨子→刀法、**掌柜没有**、`RoleOf` 对 None 返回 −1）；花费表与越界返回 0、**二级必须比一级贵**（否则「攒满」永远最优）；**未学必须正好 1 倍 / 0 加成**（这条决定没请过师傅的伙计和旧版本表现一致）、负等级与超上限也退回 1/0；2.2 → 2.86 / 3.52、1.6 + 0.4 / 0.8 = 2.0 / 2.4、**刀法精通不超过满灶台（2.5）**；等级名「未学/入门/精通」（越界当未学）；效果文案精确比对（`移速 ×1.30`、`出菜速度 +0.4`，0 级按一级展示）；等级簿（写入、夹取 −4/9、**掌柜写不进**、描述顺序、Reset）；存档往返（version 7 两个 int、**旧档读出未学**、导入 null 清空、脏档 7/−2 夹成 2/0） |
| 菜谱与厨房自检 | 菜单 **Tools/客栈/自检 菜谱与厨房**（`Assets/Editor/InnKitchenSelfTest.cs`，约 120 条断言）：菜谱 **12 道（8 家常 + 4 独家）** / 独家菜各归一势力、门槛统一 +35、毛利高于最好卖的家常菜、**四面中立时一道也上不了架**、敬重后能上架且点得到、好感掉回中立被摘牌 / id 唯一 / 菜价与耗时区间 / **每道菜食材成本低于售价** / 4 种食材都被用到；菜单 3–5 道边界（3 道时停售被拒、满 5 道再加被拒、停一道能换一道）、`EnsureValid` 清幽灵菜并补到下限；**点单只在「在售且料够」里挑**、客群匹配的菜被点率显著高于平均（3000 次统计）、全缺料返回 null；库存报价与实际扣费一致、上限截断、**缺一样料时一点料都不扣**、扣料数量按配方；厨房串行（只推进队首、第二单原地不动）、2 倍速 7 秒出锅、手动出菜立刻完成、`TakeRemaining` 交出剩余全部单且**保持原状**（不再默认「已出锅」）、做一半的单完成度 50%、2 倍速下完成度按实际进度算、`InnKitchenClose.Caught` 判「做到六成算赶上」（67% 算 / 0% 不算 / 门槛 70% 时 67% 不算 / 门槛 ≤0 一律算 / 空单不算 / 缺省六成）；**排队上限**（排满 3 单拒单、拒单不进队列、出货腾位后能再接、上限 0 一律拒、不设上限时行为不变）；餐价 = 菜价 + 封顶加成（旧 `MealValue` 与新 `MealValueFor` 同源） |
| 客栈建筑自检 | 菜单 **Tools/客栈/自检 客栈建筑**（`Assets/Editor/InnShellSelfTest.cs`，28 条断言）：零件数/命名唯一/配色键/尺寸/除地板外不埋地；地板盖满栅格；**面向相机的 -X/-Z 侧没有大面高墙**、屋顶只在背面（这条防的是「墙把整间屋子的地面遮住」）；入口通道（出生点 → 入口格）不被实体挡住、门槛石 ≤0.12 米；9×9 扩建后墙体外移且近侧仍无高墙；两条负向自检（真墙搬到近侧必须被抓住、栅格外 1.25 米院墙必须放行）；环境目录/默认环境/prefab 烘焙与 `GridSystem` 同步。**「高墙」的判据是 `IsTallWall`：顶部 ≥1.5 米 + 高度 ≥0.8 米 + 长度 ≥1.2 米 + 必须伸进栅格范围** —— 别用「面积」当判据，檐枋（0.22 米厚、10 米长）和院墙（在 -8.5、离屋里 4 米、只 1.25 米高）都会误报 |
| 客栈烘焙自检 | 菜单 **Tools/客栈/校验客栈烘焙**，或含在 **自检 客栈建筑** 里：扫 `Assets/Prefabs/Environments/`，每个预制体的 `Shell` 子对象数 = 零件数 + 灯笼灯数、`bakedSize` 与 `GridSystem.gridSize` 一致（防「改了布局忘了重烘」）；目录 `Resources/InnEnvironmentCatalog.asset` 的默认环境必须指向烘焙好的预制体 |
| 中文字体 | **已内置**：`Assets/Resources/Fonts/NotoSansCJKsc-Regular.otf`（Noto Sans CJK SC，SIL OFL 1.1，可随包分发，见 `THIRD_PARTY_NOTICES.md`）。`UIFontFallback` 由 `UIManager.CreateHandle` 对所有面板调用：缺字形时先加载内置字体（真机可用），内置字体不可用才退到系统 CJK 字体（仅编辑器/PC）。替换字体保持文件名与路径不变即可（真机若 OTF 渲染异常，换同族 TTF 同名替换，无需改代码） |
| 存档加固 | **已完成**：`LayoutSaver` 原子写（写 `.tmp` → `File.Replace`）、读档异常兜底（坏档/版本过高按无存档处理，不把异常抛给玩法）、`FurniturePlacer` 变更防抖（`saveDebounceSeconds` 默认 0.5s 合并写盘，`OnDisable`/退出强制 flush）。扩建与手动存档仍走 `SaveAllFurniture()` 立即落盘 |
| 日结归因 | **已接通**：`DailyReportPanel` 除收支/盈亏/满意度，还显示「到店 / 入住 / 流失」与逐条流失原因（`InnDayReport.lostBreakdown`），玩家当场看到「文人：缺少屏风×2」而不用等 CSV |
| 占用表口径（原 P2） | **已收敛**：`FurniturePlacer.placedFurnitures` 是唯一真源，`GridSystem.occupiedGrid` 改为派生物 —— 增删改后一律 `RebuildGridOccupancy()` 整表重建（`GridSystem.RebuildOccupancy(IList<GridOccupancy>)`），`OccupyCells` 已私有化/移除，不再有「加一处必须配一处释放」的成对维护；`InnLayoutData` 只在磁盘边界出现（写入来自列表、读入先灌列表再重建）。拖动改为「占用表全程不动 + 校验时把自己原格子视作空闲」（`IsPositionAvailable(pos, size, ignorePos, ignoreSize)`），取消/落位失败不再回写占用；顺带修掉「落位失败回退时按新朝向占用原格子」的错配 |
| 占用表自检 | 菜单 **Tools/客栈/自检 占用表**（`Assets/Editor/GridOccupancySelfTest.cs`，35 条断言）：几何往返、footprint 旋转、单件占用/越界、拖动忽略自己、重建幂等与释放、重叠冲突计数、扩建/缩回后左下角不变且旧占用保留 |
| 家具标签资产格式 | **`providesTags` 是紧凑 hex，这是 Unity 的正常输出**：`List<FurnitureTag>` 被序列化成「每个元素 4 字节小端 uint32」的十六进制串 —— `01000000` = 一个元素 [Quiet]、`0000000008000000` = 两个元素 [Lodging, Deluxe]、空列表写成空值。**不要**手改成 `- 0` 列表或 `[0, 8]` 数组：与 Unity 实际输出不一致时会被**静默丢空**，表现为「所有客人永远没有床」。改标签一律跑 **客栈/生成基础家具** 让 Unity 自己写；`Tools/playtest_sim.py` 用正则抓原文再按小端还原，不能交给 YAML（`01000000` 会被 YAML 1.1 当成八进制） |
| 数值仿真 | **已跑十二版（模型，非引擎）**：`Tools/playtest_sim.py` 读真实资产数值复刻日循环、`InnRoomLayout.Plan` 分房、`InnMenu.PickFor` 点菜与食材库存、`InnFavor` 加权抽客与八条江湖事件、`InnKitchen` 串行厨房、`InnPayroll` 工钱与跑堂小费、`InnStoryteller` 说书人、`InnGuard` 护院、`InnRivals` 三家对手、`InnForecast` 三类前瞻变数，500 次采样。第 11 周加**菜谱模式**（5 种打法净餐饮 +75/+75/+73/+73/+14 两/日，**加菜不涨净利** —— 六道家常菜毛利都在 8–10 两；四道独家菜毛利 12–15，要好感摸到敬重才解锁，不在基线里）；第 12 周加**客房标签模式**（全通铺雇掌柜净亏、摆对 6 间标签房后净 +17 两/日，「少接 0.4 位换每位多 4 两」）；第 14 周加**势力模式**（15 天局：押一派多赚 +5~+17 两/日，独家菜第 10 天解锁；事件改「8 条 / 50% / 隔 3 天」之后一局演 7.4 次、重复 29%，**「冷淡」这条抽客分支真的上线了**（押正派会把商帮打到 −15、商帮客人权重减半），但「敌对 ≤−35」还是到不了 —— 专压一派 15 天最低 −19，`WeightOf` 的 0 分支仍是死代码）；第 15 周加**餐饮与人力**（工钱 10 两/日开工预付、小费 12 两/日、厨房串行队列：跑堂净 +6、厨子净 +53，**轻功与刀法都是 +0 两/日** —— 小费拿到率本来就 100%、厨房峰值只有 1 单）；第 15 周第 3 步加**说书人**（有茶座净 +6.2 两/日、3.2 天回本；没茶座收入一分不差、工钱照付 −6.0/日；声望 +0.5/位换不到钱，声誉第 5 天就顶满）；第 15 周第 4 步加**护院**（缺兵器房又雇掌柜 +15.0 两/日、标签房配齐 −3.1/日、没掌柜闹事恒为 0 —— 他只在「摆错房」时值钱）。**第 15 周 500 次复跑（当时口径：单层 5×5 / 两家对手，已被 Phase 6 取代）**：满配 8 床 + 全套 360 两 / 23 格（92%），满配日**净**收入 171 两（毛 181 − 工钱 10，2.11 天回本，第 4 天才买齐），扩建首扩 80 两 ≈ 1.3 天回本但必须与买床同步。**第 16 周两家对手 + 前瞻风闻已入模型**：满配净 155 两/日（单家时 171）、回本 2.32 天；说书人 +9.9（单家 +6.2）、护院 +34.2（单家 +15）—— 长期线收益变高是因为客流被分走更多、声誉不再早早顶满 100。**第 5 步招聘 UI 不入模型**（只改一次性雇金与词条达到时机，日循环数值未变；仿真一行没改）。**第 17 周客池 5→8 + 三档难度已入模型并重跑**：满配净 155→136 两/日、回本 2.32→2.64 天、说书人 +9.9→+7.1、护院 +34.2→+14.4（乞丐 0.4 倍房费、不点餐进常驻客池，文人/侠客出现率被摊薄）；三档同一布局净额 192/191/188 两/日、日薪 9/10/13，10 天经营事件 3.2/4.5/5.9 件。**三档「回本天数」不可横比**。**Phase 6（三区 / 开局自带 / 设备门槛 / 三家对手）已入模型并 200 次复跑**：开局注入 starter 7 件（免费 156 两）；菜谱按 `KitchenStationRules` 跳设备不够的菜；愿望单改三区（大堂 1 椅、二楼 8 床 + 屏风 + 兵器架）300 两；对手补黑风栈。结论：裸开 0 入住 → 2 床 2.0 人/日 → 补齐第 3 天 4.7、第 4 天 5.4 人/日；满配净 169 两/日 → 1.77 天回本、第 4 天补齐（余额 302）；大堂 49 格、二楼 / 后院各 25 格、二楼 19/25 仍是硬约束；菜谱最高档 +45 两/日、最差 E +10；3a 第 3 天收入 129、第 4 天 150（大堂基准改 7×7、按区扩建后复跑数值不变）。详见 [doc/playtest_sim.md](doc/playtest_sim.md) |

**demo 进度**：[doc/demo_scope.md](doc/demo_scope.md) 第 8 节的 Phase 0（前置修复）、Phase 1（数据 + 标签匹配）、Phase 2（客人 + 日循环）、Phase 3（经济闭合）、Phase 5（江湖客人）、Phase 6（风闻与小乞丐）、Phase 7（对街对手 + 5 条委托）、Phase 8（声音与台词）、Phase 9（店小二 + 预烘焙寻路）已完成。Phase 4（playtest）的观测工具已就绪，**[模型仿真已出结论](doc/playtest_sim.md)**：加入床位上限后 A/B/C/D 首次全过；第 7 周加对街分流后重跑仍全过，玩家到手客流与改动前持平（6–7 位）；第 8 周按 500 次复跑，各轮表格与配平结论**完全一致**（无漂移）。**v0.3 已打标签包**，更新说明见 [release_v0.3.md](doc/release_v0.3.md)。实跑主要验手感：玩家能否在前 3 分钟 get 到「床位 = 接客上限」、「每天少来一位」是被理解为压力还是被忽略，以及音效/台词会不会烦。**银两真源已定案**：按代码实际采用 `PlayerWallet` 单例，详见该文 8.2。

**下一步（按 [TimeLine.md](doc/TimeLine.md)）**：v0.5 **第 17 周「难度与内容」**（三档预设难度 + 系数表、客人 +3、随机事件框架累计 10 个、正邪声望与势力联动）—— 尚未开工。第 14–16 周均已完成，完成记录留在下面。

**第 15 周「扩展员工与技能」五步全部完成（2026-12-07）**：**第 1 步「雇工成本」** —— 三个岗位从「一键免费切换」改成「雇金 + 日薪」（店小二 15/6、厨子 10/4、掌柜 25/8），开工预付、雇时补当日工钱、解雇不退。**第 2 步「武功词条」也已完成** —— 轻功（移速 ×1.30/×1.60，20/45 两）+ 刀法（出菜 +0.4/+0.8，15/35 两），三级、一次性花费、人必须在岗；同时补了**厨房排队上限 3 单**，让「出菜慢」第一次有真实代价。界面是新面板 `N 伙计`。设计与数值依据见 [doc/staff-skill.md](doc/staff-skill.md)。

**第 5 步「招聘 UI」也已完成（2026-12-07）—— v0.5 第 15 周五步全部落地**：`N` 面板第三段「今日应聘」，每天按「天数 + 客栈等级 + 声望」确定性刷 3/4/5/5 位候选人；等级决定来几位、声望（60 / 85）决定最多带入门 / 精通。自带手艺按「学费总和 × 0.8」折进雇金（一次付清比先雇白身再请师傅便宜 3–13 两，但要当场拿得出钱）。**手艺买断进店**：写的是第 2 步那本岗位词条簿、解雇不丢、存档仍是 v7；只浮动雇金不浮动日薪；候选池不落盘。按钮即原因（差 N 两 / 已经有人 / 手艺已到顶 / 已请走）。自检 `Tools/客栈/自检 招聘候选人` 86 条。**仿真一行没改**：这一步只动一次性雇金与词条达到时机，日循环数值未变，而两条词条在默认节奏下本来就是 +0.0 两/日。见 [doc/staff-skill.md](doc/staff-skill.md) 第 5 节。

**第 3 步「说书人」也已完成**（2026-12-07）：第四个岗位，改三个数（声望 +0.5/位、每天多一位文人、江湖传闻 50%→65%），**前置是大堂茶座（餐位 ≥2）—— 在岗 ≠ 开讲**，没茶座就是白付 6 两/日。定价 20/6，按「满床时招来的人住不下」的最坏情况定。仿真：净 +6.2 两/日、3.2 天回本。设计与落点见 [doc/staff-skill.md](doc/staff-skill.md) 第 3 节。

**第 4 步「护院」也已完成**（2026-12-07，**只做了半个**）：第五个岗位，只压「闹事」—— 侠客饿着走人原本声誉 −5，在岗压回 −3，满意度照扣。**没有前置条件**（站门口就是岗位，第 17 周踢馆才需要判「拦不拦得住」）。定价 8/3（全店最便宜），砍人顺序里第一个走。仿真：缺兵器房又雇了掌柜 +15.0 两/日、标签房配齐 −3.1/日、没掌柜闹事恒为 0 —— **正确玩法是补一件兵器架，不是雇他**，所以他在 demo 里更像止血贴，真正的价值载体是踢馆。见 [doc/staff-skill.md](doc/staff-skill.md) 第 4 节。

> 以下是第 14 周（势力好感）的完结记录，9 步全部落地，设计与实测见 [doc/faction-favor.md](doc/faction-favor.md)。三条结论：
① **与声誉正交**：声誉管「饼多大」（对街分流，一行代码不改），好感管「饼怎么分」（`PickGuest` 加权抽取）。不做 idear 那套四条 −100~+100 的对称条，五条数值线 HUD 读不懂；
② **来源事件为主、接待为底流**：接待该势力客人 +1（**每势力每天封顶 +3**，不封顶会退化成「经营时长」），事件 ±5~15 且必然对冲；**不做自然衰减**（玩家会困惑），靠对冲压制单边上涨；
③ **回报两层**：档位改客人权重（±15 / ±35 五档，范围 ±50 —— ±100 体系下「敬重」在 demo 时长内走不到），敬重解锁该势力独家菜 1 道（四道，只用现有 4 种食材，毛利比普通菜高 3–5 两）。
第 14 周先做 4 个事件打通系统（官府查夜 / 书生赊账 / 镖局借道 / 和尚化缘），**后来在方案 A 补丁里扩到 8 条**（+ 刀客求医 / 税吏加征 / 山贼寄赃 / 义学立碑，补上「正派 ↔ 邪派」「朝廷 ↔ 商帮」这两对空缺）。界面放 `LedgerPanel` 第三段「江湖关系」，不新增键位（T/Y/J/L/B 已占满）。**不动**声誉、满意度、客房标签溢价 —— 动任何一个都要重跑全部仿真。

实现顺序（✅ 为已完成）：`InnFavor`（纯 C#）✅ → `PickGuest` 加权 ✅ → 事件表与触发 ✅ → 事件弹窗面板 ✅ → 四道独家菜 ✅ → 账房第三段 ✅ → 自检 ✅ → 仿真加「势力模式」✅ → **方案 A 补丁（事件 8 条 + 隔 3 天 + 50%/天）✅**。员工范式照旧：新增岗位照抄 `InnWaiter` / `InnCook` / `InnSteward` 的结构 —— 自举 + 只调既有业务入口，不许自己判需求。

**方案 A 补丁的实测结果（2026-12-07）**：① **「冷淡」活了** —— 押一派会把对手压到 −15 上下，商帮客人权重减半、旅人占比 15→19%，账房会写「断了你的货」「通缉中」这类词仍看不到；押正派因为顺手打死商帮，从上一版的「最好」掉到「最差」（八条事件每条压两家，押一派必然得罪另一派，这是零和账）。② **「敌对 ≤−35」还是死分支** —— 另开两种「专压一派」压力测试打法，15 天最低只到 −19，离 −35 差一个量级。要再往前走只有方案 B（每条事件补一个单边 −20 的狠选项，会撞自检的「必有涨有跌」与「单条 ≤15」两条硬断言）或把 demo 拉到 20 天以上。③ 押一派的钱回报从 +2~+13 涨到 **+5~+17 两/日**，独家菜解锁提前到第 10 天（88–92% 的局）。

**仿真给出的两个缺口，方案 A 之后的状态**：① **「冷淡」已修好、「敌对」仍不可达** —— 事件从「4 条一局一次」改成「8 条、同一条隔 3 天、50%/天」后，一局演 7.4 次、重复 29%，专压一派 15 天最低 −19（此前全局最低 −4）。`WeightOf` 的 **0.5（冷淡减半）真的上线了**，但 0（敌对不来）还是死分支 —— 要动就是方案 B（单边 −20 狠选项）或 20 天以上的局。② **押一派只多赚 +5~+17 两/日**，敬重的钱回报仍被菜单分摊吃掉，玩家只会为「解锁内容」站队；要修就调 `InnMenu.PickFor` 的独家菜权重（×3 → ×6）。细节见 [doc/faction-favor.md](doc/faction-favor.md) 第 14–15 节。

**开局一次到底**：进场景 → 主界面点「开始经营」→ HUD 出现且 `InnDirector` 开局（第 1 日）→ 3s 后第一位客人走到门口 → 按 B 买床落位即可收钱（若客人已在等，补摆后 0.4s 内自动判定）→ 客人跑完自动出日结 → Esc/关闭进次日。

## 文档索引

只保留一份权威，避免多处重复编辑：

| 文件 | 唯一职责 |
| :--- | :--- |
| `AGENTS.md`（本文件） | 工程约定、代码组织、当前实现状态（**唯一权威**） |
| `CLAUDE.md` | Claude Code 工具入口（仅 GitNexus 指令镜像，勿单独扩写） |
| `.github/agents/unity-code-reviewer.agent.md` | 代码审查 Agent 的角色与流程（约定引用本文件） |
| `doc/idear.md` | 策划案：玩法与系统设计 |
| `doc/TimeLine.md` | 版本排期与周计划（**版本清单唯一出处**） |
| `doc/ui-system.md` | UI 架构与分阶段规划（**UI 阶段表唯一出处**） |
| `doc/unity-skills/` | **Unity skills 参考副本**（来源 `awesome-gamedev-agent-skills/skills/unity`）：9 个 skill 原样保留，`README.md` 是对照本工程的适配表（哪些适用、哪些 6.x API 不能用、已落地的 6 条修复、留给以后的事）。**写 Unity 相关代码前先读 `README.md`**；`.meta`/GUID 与构建体积检查脚本可直接跑 |
| `doc/architecture-analysis.md` | 架构审计历史快照（问题清单 + 状态更新） |
| `doc/demo_scope.md` | demo 验证范围与程序实施方案 |
| `doc/playtest.md` | Playtest 操作手册：快捷键、CSV 列含义、三轮跑法、失败信号判定表 |
| `doc/release_v0.3.md` | **v0.3 更新说明**（面向试玩者）：怎么开一局、这版多了什么、已知限制、怎么验 |
| `doc/nav-and-staff.md` | **寻路与员工口径**：为什么预烘焙而不是运行时烘焙、烘焙范围与 agent 参数、家具 Obstacle 的三个坑、跑堂职责边界、客人被接待的三条路径、体力与休息。新增岗位前先看这份 |
| `doc/playtest_sim.md` | 数值仿真结论（真实资产数值 + 规则复刻；第 3 节五轮日循环表已按 **Phase 6 三家对手 + 三区 + 开局自带 + 设备门槛**口径 200 次复跑：愿望单 300 两、满配净 169 两/日、1.77 天回本、第 4 天补齐、二楼 19/25、菜谱最高档 +45 两/日），第 10/11/12/14/15 周五个追加对照（餐饮升级、菜谱模式、客房标签模式、势力模式、**餐饮与人力：串行厨房 × 工钱 × 小费**）、A–I 九个信号的判定、**六条**要注意的事（满意度是空指标；侠客已从商帮改挂邪派；官差补上五类客人；势力好感的负向两档走不到；**厨房队列上限在 demo 节奏下从不触发**）；脚本 `Tools/playtest_sim.py` |
| `doc/demo_tuning.csv` | demo 数值表（家具价格 / 网格 / 扩建均为**已定值**，仍标注 `[PLACEHOLDER]` 的项是待实跑确认的手感项） |
| `doc/faction-favor.md` | **v0.5 第 14 周势力好感设计定稿 + 实现记录**：与声誉的正交分工（为什么不照 idear 做四条 −100~+100）、五档阈值与权重、三个好感来源（接待封顶 +3 / 事件对冲 / 委托）、四道独家菜、**八个**微型事件的具体选项与效果、触发与存档（50%/天、同一条隔 3 天、存档带天数）、界面落点、与已有系统的边界；第 14–15 节是三次仿真的结论与「方案 A 事件可重复」的落地记录（冷淡活了、敌对仍不可达）。**实现前先读这份** |
| `doc/staff-skill.md` | **v0.5 第 15 周扩展员工与技能**：为什么先给「用人」定价、雇金/日薪/预付的六条规则、三个岗位的数值依据（回本对齐买床、厨子故意不回本）、付不出工钱时「按性价比逐个能付就先付」的走人算法与临界点对照、日结与 toast 的显示口径、数值入口与实现落点；**第 2 步武功词条**：两条三级、为什么掌柜没有、为什么不做「跨障碍 / 同时接单 / 批量出菜」、厨房排队上限这个「刀法载体」、N 键面板与已知缺口；**第 3 步说书人**：三个效果（声望 +0.5/位、每天一位文人、传闻 50%→65%）、**「在岗 ≠ 开讲」的茶座门槛与为什么不新增家具**、为什么按「满床住不下」的最坏情况定价（20/6）、声望这条线为什么换不到钱（第 5 天顶满）、砍人顺序把他排第一的理由、实现落点表；**第 4 步护院**：只做了半个（闹事声誉 −5→−3、满意度照扣）、**为什么他反而没有前置条件**、四档布局的定价表（缺兵器房 +15.0 / 配齐 −3.1 / 没掌柜 0）、「正确玩法是补兵器架而不是雇他」这条硬发现、第 17 周踢馆要补什么；**第 5 步招聘 UI**：手艺买断进店的口径、等级 / 声望两条解锁线、雇金溢价定价表、为什么仿真没重跑、留给第 17 周的「手艺跟人走」；五步全部落地。**做员工相关功能前先读这份** |
| `doc/rival-forecast.md` | **v0.5 第 16 周三件事**：第二家对手为什么用「并行算份额、串行分额度」、两家性格的数值差异、为什么情报面板不做按钮、前瞻风闻为什么隔天且必须兑现、仿真全面漂移的数字。做对街 / 风闻相关功能前先读这份 |
| `doc/story-codex.md` | **v0.5 第 18 周三件事**：主线三章为什么用「升级」当锚点、章节门为什么必须在 log 里、快照类目标为什么覆盖不累加、乞儿入行链的口径、图鉴为什么存 PlayerPrefs、12 条成就的数值依据、成就判定与存储为什么拆成两个类。**做任务 / 图鉴 / 成就相关功能前先读这份** |
| `doc/difficulty-events.md` | **v0.5 第 17 周三件事**：三档难度系数表与「为什么没有收入倍率 / 为什么工资倍率不碰雇金」、三类新客的分工、10 条经营事件与势力事件的互斥口径、踢馆为什么需要兵器架、正邪秤只由选项改的理由、存档 v8 兼容、客池扩到 8 类后的仿真漂移。**做难度 / 事件 / 正邪相关功能前先读这份** |
| `THIRD_PARTY_NOTICES.md` | 第三方资源与许可（当前：Noto Sans CJK SC，OFL 1.1） |

## 后续可选重构建议

- 在 `Assets/script/` 下引入子目录：
  - `Placement/`（`GridSystem`、`FurniturePlacer`、`PlacementPreview`）
  - `Data/`（`FurnitureData`、`FurnitureDatabase`、`InnLayoutData`）
  - `Persistence/`（`LayoutSaver`）
  - `Runtime/`（`FurnitureItem`）

`UI/` 子目录已落地，无需再拆。该重构可提升后续扩展性，同时不改变现有运行行为。

<!-- gitnexus:start -->
# GitNexus — Code Intelligence

This project is indexed by GitNexus as **hotel_unity** (376 symbols, 558 relationships, 15 execution flows). Use the GitNexus MCP tools to understand code, assess impact, and navigate safely.

> If any GitNexus tool warns the index is stale, run `npx gitnexus analyze` in terminal first.

## Always Do

- **MUST run impact analysis before editing any symbol.** Before modifying a function, class, or method, run `gitnexus_impact({target: "symbolName", direction: "upstream"})` and report the blast radius (direct callers, affected processes, risk level) to the user.
- **MUST run `gitnexus_detect_changes()` before committing** to verify your changes only affect expected symbols and execution flows.
- **MUST warn the user** if impact analysis returns HIGH or CRITICAL risk before proceeding with edits.
- When exploring unfamiliar code, use `gitnexus_query({query: "concept"})` to find execution flows instead of grepping. It returns process-grouped results ranked by relevance.
- When you need full context on a specific symbol — callers, callees, which execution flows it participates in — use `gitnexus_context({name: "symbolName"})`.

## Never Do

- NEVER edit a function, class, or method without first running `gitnexus_impact` on it.
- NEVER ignore HIGH or CRITICAL risk warnings from impact analysis.
- NEVER rename symbols with find-and-replace — use `gitnexus_rename` which understands the call graph.
- NEVER commit changes without running `gitnexus_detect_changes()` to check affected scope.

## Resources

| Resource | Use for |
|----------|---------|
| `gitnexus://repo/hotel_unity/context` | Codebase overview, check index freshness |
| `gitnexus://repo/hotel_unity/clusters` | All functional areas |
| `gitnexus://repo/hotel_unity/processes` | All execution flows |
| `gitnexus://repo/hotel_unity/process/{name}` | Step-by-step execution trace |

## CLI

| Task | Read this skill file |
|------|---------------------|
| Understand architecture / "How does X work?" | `.claude/skills/gitnexus/gitnexus-exploring/SKILL.md` |
| Blast radius / "What breaks if I change X?" | `.claude/skills/gitnexus/gitnexus-impact-analysis/SKILL.md` |
| Trace bugs / "Why is X failing?" | `.claude/skills/gitnexus/gitnexus-debugging/SKILL.md` |
| Rename / extract / split / refactor | `.claude/skills/gitnexus/gitnexus-refactoring/SKILL.md` |
| Tools, resources, schema reference | `.claude/skills/gitnexus/gitnexus-guide/SKILL.md` |
| Index, status, clean, wiki CLI commands | `.claude/skills/gitnexus/gitnexus-cli/SKILL.md` |

<!-- gitnexus:end -->
