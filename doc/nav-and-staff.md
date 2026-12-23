# 寻路与店小二（v0.4 第 9 周）

> 第 9 周做的是「先跑通一个岗位」。掌柜 / 厨子 / 账房按同一套结构往后排，
> 所以这一份文档定的是**范式**，不是只记录跑堂一个人。

## 1. 结论：预烘焙地面 + NavMeshObstacle 挖洞

| 维度 | 预烘焙 + Obstacle 代理（**采用**） | 运行时烘焙 |
| :--- | :--- | :--- |
| 烘焙时机 | 编辑期烘一次，产物进 `Assets/Resources/InnNavMesh.asset` | 每次拖家具／扩建／读档重烘 |
| 运行时开销 | 0。carve 只重算局部 tile | 每次 20–80ms + tile rebuild，帧率抖动比耗时更明显 |
| 家具处理 | 家具挂 `NavMeshObstacle`，挡住自己那一格 | 家具当烘焙源，每次整片重算 |
| 依赖 | 不需要任何包（`NavMeshObstacle` 在内置 `modules.ai`） | 需要 `com.unity.ai.navigation`（本项目**没装**） |
| 扩建 | 编辑期按 9×9 上限烘满，扩建直接复用 | 每次扩建重烘 |

**四条硬约束决定了这个选择**（不是偏好）：

1. **没装 `com.unity.ai.navigation`** —— `manifest.json` 里只有内置 `com.unity.modules.ai`，`NavMeshSurface` 组件根本不存在。运行时烘焙得用底层 `NavMeshBuilder.BuildNavMeshData` 自己管 `NavMeshBuildSettings`、bounds 外扩、`NavMeshDataInstance` 生命周期。
2. **地面永不变形** —— 大堂 7×7 / 二楼·后院 5×5 起、按区 `expandMaxTimes=2`、`expandStep=1`，上限 9×9，全是固定格。`GridSystem.Expand` 只平移 `gridOrigin` 并改 `gridSize`，**不产生新形状**。
3. **家具在动** —— 玩家一天能拖十几次。为一块不变的地面付每次拖动的重烘代价，收益为零。
4. **客人只有 6–7 位/天** —— NavMesh 查询压力极低，不需要为"路径实时变化"买单。

## 2. 烘焙怎么做

菜单 **Tools/客栈/烘焙地面 NavMesh** → 写 `Assets/Resources/InnNavMesh.asset`。

- **范围**：以初始 5×5 的左下角为基准，向左下外扩 2 格（门口站位）、向右上烘到 9×9 上限，即约 **14×14 米**。扩建是「向左下长」的，所以一次烘满之后不用再烘。
- **烘焙源只有一个 Box**，不从场景收集 Renderer。**家具不能烘进去** —— 烘进去的话，玩家把家具拖走之后路还是断的，而且拖到新位置又要在原地重烘。
- **agent 参数**：半径 `0.26`、高 `1.55`、坡度 45、步高 `0.3`、体素 `1/12` 米。
  - 默认 agent 半径是 **0.5 米**。1 米格子、家具之间只剩 1 米缝的布局里，半径 0.5 意味着**任何两件家具之间都走不过去**，跑堂会全程绕大圈，看起来像寻路坏了。这是这个项目最容易踩的一个坑。
- 资产缺失时 `InnNavMesh.TryInstall()` 只打一条 warning，跑堂退化为直线移动 —— **不能报错中断**，否则漏跑一次工具整个 demo 起不来。

## 3. 家具怎么挡路

`FurniturePlacer.AddFurniture` 和 `LoadAllFurniture` 两个入口统一调 `InnObstacle.Attach`。

三个细节，错任何一个都会表现为「跑堂莫名绕远」：

1. **`size` 用未旋转的格数**，方向交给家具 root 的 Y 旋转。拿旋转后的 footprint 会再转一次，长方形的柜台/屏风会斜着挡路。
2. **拖拽开始时 `carving = false`，落位/取消后恢复 `true`**。`carveOnlyStationary = true` 的洞在物体移动期间不跟着走，不关的话客人和跑堂会从家具"将要"占的位置穿过去。
3. **高度固定 1.6 米**，不用算真实家具高度 —— 只要高过 `agentClimb` 就会被当成墙。

## 4. 跑堂的职责边界

```
玩家点客人 ─┐
店小二走过来 ├─→ InnDirector.TryServeGuest(guest, source, out income)
无跑堂兜底 ─┘        ├─ NeedMatcher.Matches   （需求判定，唯一真源）
                     ├─ InnRoomLedger.TryOccupy（房间抢占，唯一真源）
                     └─ OnGuestServed         （银两 + 声誉 + 委托进度）
```

`InnWaiter` 里**没有任何 `providesTags` / 床位判断**。这不是洁癖：一旦跑堂自己判一次需求，就会和玩家手动接待走出两套结论，日结的归因立刻对不上。

`TryServeGuest` 的 `source` 只影响两件事：**加小费**、**日结分开计数**。

## 5. 客人被接待的三条路径

第 9 周给 `Guest` 加了 `Ready` 状态：需求满足**不再等于立刻进屋**。

| 情形 | 走向 | 结果 |
| :--- | :--- | :--- |
| 有跑堂在岗 | 进 `Ready`，等跑堂走过来 | 跑堂到达 → `TryServeGuest(Waiter)` → 多收小费 |
| 玩家点客人 | 随时可直接点（`Ready` 期间） | `TryServeGuest(Player)` → 同样有小费 |
| **没有跑堂** | 进 `Ready` 后**当场**自助入住 | 与 v0.2 完全一致，玩家无感 |
| 有跑堂但来不了（被堵/在歇脚） | 等满 `waiterGraceSeconds`（6 秒）后自助入住 | 拿不到小费，但客人不会被饿死 |

**`Ready` 期间耐心照常下降。** 这是让「布局堵死 → 跑堂跑不动 → 客人流失」这条因果链成立的关键；不扣耐心的话雇跑堂就是纯白赚，布局好坏也看不出来。

## 6. 体力与休息

- 上限 100，接待一位扣 20 → **连轴转 5 位必须歇一次**。
- 恢复：待命 6/s、走路 2/s、在椅子旁歇脚 20/s。
- 掉到 **20 以下**去歇着，回到 **60** 才回岗。阈值取闭区间（`= 20` 就算累），否则刚好卡在 20 时会来回抖。
- 休息点 = **最近的一把 `chair_01`**。椅子本来就是「餐饮」需求件，多给一个用途不用新增美术。
- 找不到椅子就原地回血（不阻断），只是回得慢。

## 7. 数值入口

全部在 `InnConfig`（对应 `doc/demo_tuning.csv`）：

| 字段 | 默认 | 说明 |
| :--- | :--- | :--- |
| `waiterOnDutyAtStart` | true | 开局是否已雇人。关掉 = 回到 v0.2 |
| `waiterSpeed` | 2.2 | 移动速度（米/秒） |
| `waiterTip` | 2 | 有人引路时的小费（两/位） |
| `waiterGraceSeconds` | 6 | 客人等跑堂的上限 |
| `waiterStaminaMax` | 100 | 体力上限 |
| `waiterServeCost` | 20 | 接待一位的消耗 |
| `waiterIdleRegen` / `waiterWalkRegen` / `waiterRestRegen` | 6 / 2 / 20 | 三种恢复速率 |

**小费的定位**：雇人有回报的**可见信号**，不是主要收入。默认 2 两 / 位、一天 6–7 位 ≈ 12–14 两，占日收入约 8%。想让它更有存在感就调到 4–5，但别超过房费的 1/3 —— 否则玩家会算「先雇人比先摆家具划算」，把布局教学顺序打乱。

**雇工成本（v0.5 第 15 周起）**：三个岗位都要付雇金与日薪，六个字段是 `waiterHireCost` / `waiterDailyWage` / `cookHireCost` / `cookDailyWage` / `stewardHireCost` / `stewardDailyWage`。这一节原本写的「H 键**临时**雇佣」已经不成立 —— 雇一次扣一次钱、解雇不退。规则、数值依据与「付不出工钱时走谁」见 [staff-skill.md](staff-skill.md) 第 1 节。

## 8. 已知限制

- **只有一个跑堂**。客人扎堆到店时他一定跑不过来，`waiterGraceSeconds` 兜底会让后几位自助入住。这是刻意留的：第 10 周做「招聘多个」时才有对比。
- **跑堂不会绕过玩家正在拖拽的家具**。拖拽期间那件家具的 carve 是关的（见 §3），跑堂可能从它身上走过去。可接受 —— 拖拽只持续几秒。
- **NavMesh 不覆盖网格外太远的地方**。客人站位在门口外约 1 格，烘焙时已外扩 2 格；如果以后把入口挪到网格中间，要重跑烘焙。
- **`Ready` 状态没有专属台词**。目前固定「等着呢，小二引路」，等 v0.5 做客人性格时再按客型分池。
