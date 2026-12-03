# Playtest 手册（Phase 4）

> 目的：用 2–3 天一轮的短局，验证 `demo_scope` 第 1 节的三条标准，并对照 `demo_scope` 第 5 节的失败信号。
> 数值全在 `Assets/Resources/InnConfig.asset` 与 `Assets/Resources/Guests/*.asset`，**改资产不改代码**。
>
> **先看 [playtest_sim.md](playtest_sim.md)**：已用真实配置跑过三轮仿真。加入「一张床每天只接一位客人」之后，A/B/C/D 四个信号**首次全部通过**（详见该文第 4 节）。所以这份手册现在只验三件模型验不了的事：**手感**、**玩家能不能在前 3 分钟 get 到"床位就是接客上限"**、以及**"钱紧"是压迫感还是憋屈**。

---

## 1. 跑之前

1. Unity 打开 `Assets/Scene/StartScene.unity`（外部改过场景，务必重新加载）。首次打开会导入内置中文字体 `Assets/Resources/Fonts/NotoSansCJKsc-Regular.otf`（约 16 MB，导入要等几秒）。
   - **网格基准已从 8×8 改成 5×5**。若本地有旧存档（`persistentDataPath/inn_layout.json` 里 `gridWidth=8`），启动时会打一条警告并忽略存档尺寸 —— 想彻底干净就跑 `F8` 重开一局（银两归位、家具清空、网格回到 5×5）。
   - **CSV 这轮又多了 5 列**（`townFlow/rivalStolen/reputation/rivalRep/questsDone`）。旧文件列数对不上会串列，跑之前把老的 `playtest_log.csv` 删掉或改名。
2. 菜单 **客栈/生成基础家具**、**客栈/生成客人数据** 各跑一次（没跑过的话会用内置默认值，也能玩，但改不了数）。
3. 菜单 **Tools/客栈/经济速率体检** 看一眼量级。它会直接告诉你「日收入 vs 家具总价」是偏多还是卡死，**先排除显而易见的失衡再进游戏**。
4. 菜单 **Tools/客栈/自检 数据完整性** 与 **Tools/客栈/自检 占用表** 各跑一次，确认都是绿色（前者验家具标签读到了，后者验摆放/占用口径没坏）。
   - 若报「没有家具提供 Lodging」：说明 `Assets/Data/*.asset` 的 `providesTags` 又坏了，跑 **客栈/生成基础家具** 让 Unity 自己重写一遍（别手改 YAML）。
5. Play → 点「开始经营」。

## 2. 调试快捷键

| 键 | 作用 |
| :--- | :--- |
| `B` | 开关家具铺 |
| `F1` | 手动刷一次 HUD |
| `F2` | 弹一次日结（演示数据） |
| `F3` | 立刻打烊 → 当天立即结算 |
| `F4` | 立刻来一位客人 |
| `F5` | 立刻扩建一次（等价于点按钮，照常扣钱） |
| `F6` | 时间倍速 1× → 2× → 4×（一天不用真等 5–8 分钟） |
| `F7` | 打开 playtest 日志目录 |
| `F8` | **重开一局**：清空家具、银两归位 150、回到第 1 天 |
| `R` | 拖拽中旋转家具（90°） |
| `Delete` / `Backspace` | 拖拽中删除家具（不退款） |
| `L` | 开关委托面板（Popup，暂停玩法；再按一次合上） |
| `G` | 领取委托奖励的家具（进入免费放置；`Esc` 取消会存回去） |
| `Esc` | 取消拖拽 / 关栈顶弹窗 |

> `F6` 只改 `Time.timeScale`，不动任何数值，所以倍速下的结果与 1× 等价。**只在观察节奏时用，别在记录耗时时用。**

## 3. 当场就能看到的结论

日结面板除了收支/盈亏/满意度，还会显示 **今日到店 / 入住 / 流失**、逐条流失原因，以及底部一段对街形势（`对街 悦来客栈：声誉 52 vs 76　今日分走 1/7 位` + 委托进度）。例如：

```
今日到店 6 · 入住 4 · 流失 2
文人：床位已满x1
侠客：缺少兵器架x1
```

这一行是信号 A 和 C 的即时证据：**换了摆法，流失原因有没有从"缺家具"变成"床位已满"**。前者是没摆对，后者是床不够 —— 两种都得靠"再买一张床（或扩地放床）"解决，这正是这一版要教给玩家的规则。想留证据再去看 CSV。

---

## 4. 数据落在哪

每次运行（一个 session）自动写 `playtest_log.csv`：

```
Windows: %USERPROFILE%\AppData\LocalLow\<公司名>\<产品名>\playtest_log.csv
```

`F7` 直接打开目录。用 Excel / 表格软件打开（UTF-8 BOM，中文不乱码）。

列含义：

| 列 | 含义 | 用来判断 |
| :--- | :--- | :--- |
| `session` | 本次运行的标识，多局数据按它分组 | — |
| `day` | 第几天 | — |
| `guests` | 当日实际到店人数 | — |
| `served` | 需求被满足并入住 | 信号 A / C |
| `lost` | 耐心耗尽离场 | 信号 A / C |
| `income` / `expense` | 当日收入 / 支出 | 信号 B |
| `silverEnd` | 当日结束时的银两 | 信号 B（看曲线） |
| `satisfaction` | 满意度 | 信号 A / C |
| `gridW` × `gridH` | 当日网格尺寸 | 信号 B（扩建节奏） |
| `furnitureCount` | 当日家具件数 | 信号 A |
| `layoutSignature` | 家具构成，如 `bed_01x2\|screen_01` | **信号 A 的核心对照列** |
| `lostBreakdown` | 丢客归因，如 `文人:缺少屏风x2` | 信号 A / C |
| `seconds` | 这一天实际耗时（秒） | 单局长度（当前约 160–200s ≈ 3 分钟） |
| `bedsUsed` / `bedsTotal` | 当天用掉的铺位 / 总铺位 | 信号 C：`bedsUsed == bedsTotal` 且还有流失 → 就是床不够，该买床或扩地 |
| `townFlow` | 本镇客流（对街分账之前） | 对照 `guests`：差额就是被对街拿走的人数 |
| `rivalStolen` | 被对街分走的客人数 | 第 7 周的观察项：开局应在 0–1 之间（约一成） |
| `reputation` / `rivalRep` | 当日结束时玩家 / 对街声誉 | 声誉涨不上去 → 份额一直被压着；掉到 30 以下说明流失太多 |
| `questsDone` | 当日结束时已完成委托数 | 看 5 条委托是不是 4 天内能推完 |

## 5. 三轮跑法（每轮只验一个假设）

**第 1 轮 · 裸开（什么都不买）**
一直走到日结。预期：除通衢客外全部流失，`lost` 高、`silverEnd` 下降。
- 若 `lost = 0` 或几乎不掉钱 → **信号 A 的前兆**：布置不影响结果。

**第 2 轮 · 只买床（`F8` 重开后买 1–2 张床）**
预期：普通旅人能入住，文人/侠客离开，`lostBreakdown` 出现「文人:缺少屏风」「侠客:缺少兵器架」。
- 对比第 1 轮的 `served`：如果两轮结果几乎一样 → **信号 A 成立，布置系统要做重**。

**第 3 轮 · 买家具 vs 扩建（`F8` 重开）**
起始 150 两只够「3 张床 75 + 屏风 40」= 115，所以这一轮验的就是"钱怎么花"。分两次跑：
- 3a：3 张床 75 + 屏风 40 = 115（把文人线打开），不扩建。
- 3b：1 张床 25 + 扩建 80 = 105（把场地打开），剩下的慢慢攒。
- 对比两次的 `income` / `silverEnd`：**3b 第 3 天应该明显更差**（仿真里是 28 vs 115 两），因为扩建吃掉了买床的钱 → 床位不够 → 客人接不了。如果你自己跑出来 3b 不亏，说明扩建的客流加成没生效，去查 `InnDirector.StartDay` 的 `expandBonus` 与 `InnExpansion.ExpandCount`。
- 顺带验第 4 件事：HUD 左上「客栈 5×5｜床位 2/4」这串字，你在买第 3 张床之前**有没有注意到**。没注意到就说明床位提示要做得更刺眼（比如床位满时变红）。
- 手感：3a 里你会不会觉得"钱太紧、什么都想买"？如果是**憋屈**而不是**取舍**，说明价格该小幅回调（每件 -5 ~ -10），别一次调回去。

## 6. 判定表

| 信号 | 看哪列 | 触发条件 | 怎么改 |
| :--- | :--- | :--- | :--- |
| **A 布置无后果** | `served` / `lost` / `layoutSignature` | 不同 `layoutSignature` 下 `served/lost` 比例几乎不变 | 提高标签稀缺度：加 `quietDistance`、减少 `guestsPerDay`、或让客人的 `requiredTag` 组合互斥 |
| **B 不稀缺** | `silverEnd` / `expense` | 第 2 天就把满配买齐（当前预期是第 4 天）；或 3 天连一张床都攒不够 | 前者涨价（`Assets/Data/*.asset` + `FurnitureGenerator.GetSpec` 一起改）；后者降价或提高 `baseRoomFee` |
| **C 地不值钱** | `bedsUsed` / `bedsTotal` / `furnitureCount` | 全程 `bedsTotal` 都 ≤ 4、且 5×5 还空一半 | 提高本镇客流（`guestsPerDayMin/Max`），或让床更便宜（更多人有意愿买床），把场地逼到 90% 以上 |
| **对街无感** | `townFlow` − `guests` / `rivalStolen` / 主观 | 玩家从没注意到「今天少来了一位」；或反过来，份额常年 30% 以上让人觉得被针对 | 前者看开局 toast 与日结那行是不是被忽略（加显眼度）；后者调 `rivalStealBase` / `rivalReputation`，别直接砍客流 |
| **C 循环不清** | `served` + 主观 | 自己玩的时候不知道下一步干嘛 | 加强 HUD 提示（`GuestData.requirementHint`）、日结里直接写「今天为什么亏」 |
| **D 反向** | 主观 | 不摆家具、纯点 B 买最贵的，也觉得爽 | 核心定位问题，停下来重新想主轴，别加功能 |

**目标量级**（`经济速率体检` 会直接给结论）：满配日收入 ≈ 153 两，满配总价 ≈ 360 两（8 床 + 全套），**回本 2.4 天 / 实测第 4 天才齐**；每天净收入 ≈ 1–2 张床（60–90 两）。满配占 23/25 格（92%）。本镇客流 6–8 位、对街分走 0–1 位、玩家到手 6–7 位。

## 7. 调参入口

改 `Assets/Resources/InnConfig.asset`，**改完直接 Play 生效，不用重启编辑器**（运行时已加载的值不会变，需重新 Play）。

| 字段 | 影响 | 何时动 |
| :--- | :--- | :--- |
| `baseRoomFee` / `mealPrice` | 全局收入水位 | 信号 B |
| `guestsPerDayMin/Max` | 一天的压力（**本镇口径**，对街会先分走一部分） | 信号 B / C（太少会闲） |
| `rivalName` / `rivalReputation` / `rivalDailyGrowth` | 对街的名字、开局声誉、每天成长 | 对街太强（份额常年 30%+）就降 `rivalReputation` 或 `rivalDailyGrowth` |
| `rivalStealBase` / `rivalStealPerPoint` | 基准份额 / 每点声誉差的斜率 | 想整体减轻压力调这两条，而不是砍客流 |
| `spawnIntervalMin/Max` | 单局时长 | 一天 > 10 分钟就调小 |
| `expandCost` / `expandCostGrowth` / `expandMaxTimes` | 扩建的代价与空间上限 | 信号 B |
| `quietDistance` | 静修门槛 | 文人太容易/太难满足 |

改 `Assets/Resources/Guests/*.asset`：

| 字段 | 影响 |
| :--- | :--- |
| `roomFeeMultiplier` | 该客人的价值 |
| `patienceSeconds` | 留给你补家具的时间（20–30 秒是「来不及救」和「来得及」的分界，重点调这个） |
| `requiredTag` / `minDistanceToEntry` | 需求冲突的强度 |
| `failSilverPenalty` / `failSatisfactionPenalty` | 丢客的痛感 |

## 8. 记录建议

CSV 只有数字，判断还要靠主观。每轮跑完在 `doc/playtest_notes.md`（自己建）里记三行：

1. 这轮摆了什么（家具清单 + 位置特征，例如「屏风贴左上角，离门 5 格」）
2. 我当时的想法是什么（为什么这么摆）
3. 结果什么时候让我意外

第 3 行最重要：**意外 = 系统在起作用的证据**；如果三轮都没有意外，说明布置还没真正影响结果。
