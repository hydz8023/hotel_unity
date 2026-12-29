# 同福客栈环境（InnEnvironment_Tongfu）设计定稿

> 状态：**P0–P3 已落地**（2026-12-29；V1 为 7×7/5×5，V2 基准 9×9/9×9/5×5；同日追加 **A 方案：三区合体同屏剖层**，见 §2.5）。代码见 `InnShellLayoutTongfu.cs` / `InnReservedCells.cs` / `InnEnvironment_Tongfu.prefab`，全量自检 36/36 PASS。
> 相关：[idear.md](idear.md)、[zone-prep-redesign.md](zone-prep-redesign.md)、[ui-system.md](ui-system.md)；设计板：Ardot《同福客栈 · 三区场景设计》 https://ardot.tencent.com/file/763299152994124
> 与源码冲突以源码为准。

## 0. 决策记录

| 项 | 拍板 |
| :--- | :--- |
| 做法 | **新建独立环境预制体** `Assets/Prefabs/Environments/InnEnvironment_Tongfu.prefab`，经 `InnEnvironmentCatalog` 切换；`InnEnvironment_Default`（清风客栈）不动其零件表，但随基准尺寸重烘 |
| 楼梯 | 允许占 **1×2 格**，两区统一 `(7,1)(7,2)`（同一世界坐标） |
| 匾额 | 写 **「同福客栈」**（形制复刻；剧目 IP 风险已知，由老板拍板） |
| **V2 容量** | 老板要求：**大堂能放 3–5 张桌 + 对应板凳；二楼能开 3–5 间客房** → 大堂 **9×9**、二楼 **9×9**、后院 5×5 中心 **(-2, 0, 7.87)**（原 z=9，已按合体几何左移前贴） |
| **合体方式（A 方案）** | 三区不再各自成场景/互相隐藏：**同层的大堂 + 后院永远同屏相连，二楼叠在上方只在操作二楼时展开**；页签与数字键 `1/2/3` 删除，切区靠点选网格/家具/楼梯格，放置预览悬停静默切区 |
| 尺寸机制（**已拍板**） | 走 A：**全局基准直接改 9×9**（Default 一起重烘；`InnConfig` / `StartScene` / `InnZoneManager` 常量 / 楼梯 / starter / 自检全部同步） |

## 1. 复刻口径

1. **只复刻形制与围合关系**：门、柜台、楼梯、后门、方桌区、院井、灶房七个锚点；其余自由发挥。
2. **布景与玩法分离**：固定布景进 `Shell`（不占可摆格），柜台 / 桌 / 凳 / 床 / 灶仍走网格，不改「布置即决策」。
3. **不碰存档版本与数值**：`allowedZones`、`InnZoneId`、存档 version 12、房间识别半径 2 全部不动；只改网格基准、壳体几何与 starter 落位。
4. 剧里影棚只有一层，二楼是楼梯上方的壳子 —— 二楼按「走廊 + 掌柜房 + 客房」推演即可。

## 2. 三区锚点（格坐标，左下角为 (0,0)，+x 向右、+z 向后）

`Expand` 往右上长、旧格索引不变，所以格坐标可写死。

### 2.1 大堂 9×9（`InnZoneId.Hall`，中心 (0,0)，格角 (-4.5,-4.5)）

| 锚点 | 格 / 位置 | 归属 | 说明 |
| :--- | :--- | :--- | :--- |
| 大门 | `(0,0)` 角门 | 固定 | 保留现有角门（寻路入口），门框 / 双扇门 / 门楣匾额 / 两侧灯笼 |
| 后门 | `(1,8)` | 固定 | 背墙末格开口 + 红门帘；与后院院门同 `x` 列 1（V1 是 `(1,6)`） |
| 楼梯 | `(7,1)(7,2)` 两格 | 固定 + 预留 | 贴 +X 右墙靠前；`InnStairs.HallCellX/Z = (7,1)`；梯下酒缸 |
| 柜台 | starter `(7,8)-(8,8)` | 可玩 | 2×1 贴背墙右角；背后做账房板 / 菜单牌 / 酒架（壳） |
| 关公像 | 后门旁墙根 | 固定 | 低于 1.2 m，不挡地面 |
| 方桌区 | 5 组桌心 `(2,2) (5,2) (2,6) (5,6) (7,4)` | 可玩 | 每桌 `table_01` 1×1 + 4 凳（上下左右），共 25 格；starter 只给 `(2,2)` 一组 + 柜台 |
| 走道 | 左列 `x=0` 全空；`z=4` 横街 `x=0..5` 空 | — | 入口→后门→柜台→楼梯口全可达 |

容量校验（已 BFS）：占用 29 格（5 桌×5 格 + 柜台 2 + 楼梯 2），可走 50 格；每张凳至少一个可达邻格；后门 `(1,8)`、柜台前 `(6,8)/(7,7)`、楼梯邻格 `(7,0)/(6,1)` 全部可达。玩家可沿既有空位加到 5 桌（20 凳）；想加第 6 桌需挪桌。

### 2.2 二楼 9×9（`InnZoneId.SecondFloor`，y = 3.2，中心 (0,0)，格角 (-4.5,-4.5)）

| 区块 | 格 | 说明 |
| :--- | :--- | :--- |
| 上排 3 间（3×4） | `x0-2 / 3-5 / 6-8`，`z5-8` | 房位 12 格；右间为**掌柜房**（靠楼梯） |
| 走廊 | `z=3,4` 全宽 9 格 | 2 格宽，横向贯通 |
| 下排 2 间（3×3） | `x0-2 / 3-5`，`z0-2` | 房位 9 格 |
| 梯厅 | `x6-8`，`z0-2` | 含楼梯口 `(7,1)(7,2)`；楼梯格为预留格 |
| 床位示意 | `(1,7) (4,7) (7,7) (1,0) (4,0)`，均 1×2 竖放 | 只是建议落位，不进 starter；床来自委托奖励 / 商店 |
| 隔断 | 房位边界 | 壳固定布景：1.1 m 矮墙 + 每间 1 格门洞（朝走廊），**不占格、不参与房间识别** |

- 合计：5 间房位（4 客房 + 1 掌柜房，都能放床出售）+ 走廊 18 格 + 梯厅 9 格 = 81 格。
- 房间识别不变：一张床 = 一间房，床半径 2 格（切比雪夫）内家具归最近床；床之间最小间距 3 格（上排三张床 x=1/4/7）。
- 相机 / 玩法：楼梯口到达格 `(7,1)`（`InnStairs.SecondFloorCellX/Z = 7,1`），与大堂楼梯格 `(7,1)` 世界坐标相同。

### 2.3 后院 5×5（`InnZoneId.Courtyard`，**中心 (-2, 0, 7.87)**，V2 早期是 z=9、V1 是 z=8）

| 锚点 | 格 | 归属 | 说明 |
| :--- | :--- | :--- | :--- |
| 灶棚 | `(3,3)-(4,4)` 四格 | 固定 | 棚架 + 石基 + 灶火 |
| 井 | `(4,2)` 一格 | 固定 | |
| 石磨 | `(0,4)` 一格 | 固定 | |
| 院门 | `(1,0)` 一格门道 | 固定 | 与大堂后门同 `x` 列 1 |
| 土灶 | starter `(0,0)-(0,1)` | 可玩 | 不变 |
| 柴堆 / 水缸 / 晾衣 | 墙外 margin | 固定 | 不占格 |
| 合体定位 | 原点 `(-2, 0, 7.87)` | — | 后院前墙（t=0.28）中心 z=5.07、外沿 z=4.93 **贴住**大堂背墙外沿 z=4.93（墙缝 0）；x=-2 让院门 `(1,0)` 与后门 `(1,8)` 世界同在 x∈[-3.5,-2.5] |

### 2.4 固定占位表（`InnReservedCells`）

| 区 | 预留格 |
| :--- | :--- |
| 大堂 | `(7,1) (7,2) (1,8)`（后门门道） |
| 二楼 | `(7,1) (7,2)` |
| 后院 | `(3,3) (4,3) (3,4) (4,4) (4,2) (0,4) (1,0)` |

只对 `Tongfu` 环境生效；Default 无预留格。`GridSystem.IsPositionAvailable` 对预留格返回不可用，拖拽预览提示「此处是固定布景」。

### 2.5 合体同屏剖层（A 方案，2026-12）

老板要求「大堂 二楼 后院合在一起，不是单独的三个场景」，选 **A（同屏剖层）**：

| 项 | 规则 |
| :--- | :--- |
| 显隐（唯一规则） | `InnZones.IsSecondFloorShown(activeZoneIndex) => activeZoneIndex == (int)InnZoneId.SecondFloor`：**大堂 + 后院恒显**（同层相连）；**二楼只在当前区是二楼时展开**（楼板盖住大堂，不能常显）；壳见 `InnEnvironmentManager.ApplyZoneVisibility`，家具见 `FurniturePlacer.RefreshZoneVisibility`（仅隐藏对象，占用表/存档/经营照常） |
| 几何 | 大堂背墙外沿 z=4.93；后院原点 `(-2, 0, 7.87)`（前墙外沿 4.93 相贴，门洞对齐 x∈[-3.5,-2.5]）；`StartScene.unity` 与烘焙脚本 `ZONE_ROOT_SPECS` 同步 |
| 切区入口 | 页签 `InnZoneTabBar` 与键盘 `1/2/3` **已删**。① 点空地：`FurniturePlacer.HandleGroundClick` → `TryPickZoneCell` 命中哪区切哪区，命中楼梯格（`InnStairs.IsStairCell` 大堂/二楼 `(7,1)(7,2)`）上楼/回大堂 + toast；② 点家具：`TrySelectFurniture` 跨区自动 `Switch` 再拖；③ 放置预览悬停 `PlacementPreview` 调 `Switch(hoverZone, false)` 静默切到允许区（不搬相机） |
| 壳改造 | 两套风格大堂统一「剖开式」：**背墙（+Z）改 1.05 m 矮墙 + tile 压顶 + 后门洞 (1,8)**、**去掉背面檐口/屋面**（会遮住后院）、匾额挂正面门楣；同福菜单牌/酒架移到 +X 右墙、大堂后门 (1,8) 进占位表；Default 同样改矮背墙/匾额前置/去掉 r=+4m 外圈院墙，后院院门从 (-X,-Z) 角改到 `(1,0)` |
| 件数（烘焙后） | Default 大堂 104 / 二楼 58 / 后院 40；Tongfu 大堂 162 / 二楼 123 / 后院 51 |
| 自检 | `InnZoneSelfTest` 190 条（点选切区、楼梯格、页签已删、后院中心 `(-2,0,7.87)`、占位表 3 格）；`InnShellSelfTest` 91 条（`FindWallEdge` 认 `wall_back_low_*`） |

## 3. 现有壳必须处理的冲突（V1 遗留 + V2 新增）

| # | 冲突 | 现状 | 处理 |
| :--- | :--- | :--- | :--- |
| 1 | 匾额挂错墙 | `AddPlaque` 挂在 +Z 背墙内面 | 移到门楣；背墙让给菜单木牌 / 酒架 |
| 2 | 大堂没有楼梯 | `InnStairs` 二楼有落点、大堂壳里是空的 | 同福壳补楼梯，占 `(7,1)(7,2)` |
| 3 | 井 / 灶棚压可摆格 | 井在 (-1.35, 6.65)、炉火在 (1.65, 9.45) 都落在 5×5 内 | 挪到 §2.3 位置，走占位表 |
| 4 | 后门对不上院门 | 旧：两墙间隙 1.14 m，院门在 (-X,-Z) 角上错位 2 m | **已改（A 方案）**：后院原点 `(-2,0,7.87)` 贴墙，大堂后门 `(1,8)` ↔ 院门 `(1,0)` 世界 x 对齐；页签删除，改点选/楼梯切区 |
| 5 | **V2 尺寸** | 基准 7×7 / 5×5 装不下 5 桌与 5 间房 | 改全局基准（见 §4）；Default 壳按 9×9 重烘 |

## 4. 实现落点（P1 起）

| 文件 / 资源 | 改动 |
| :--- | :--- |
| `Assets/Resources/InnConfig.asset` | `gridSize` 7×7 → **9×9**；`secondFloorGridSize` 5×5 → **9×9**；`courtyardGridSize` 保持 5×5；`expandMaxTimes/expandStep` 暂不动（上限变 11×11，NavMesh 需重烘） |
| `Assets/Scene/StartScene.unity` | 主 `GridSystem.gridSize` 9×9；`InnZoneManager.secondFloorSize` 9×9、`courtyardOrigin = (-2, 0, 7.87)` |
| `Assets/script/InnZoneManager.cs` | `DefaultHallGridSize` 9×9；`DefaultSecondFloorSize` 9×9 / `DefaultCourtyardSize` 5×5；`DefaultCourtyardOrigin = (-2, 0, 7.87)`；`TryPickZoneCell` 点选切区；`Switch(id, focusCamera)` |
| `Assets/script/InnStairs.cs` | 大堂 `(7,1)`、二楼 `(7,1)`（两区同格，注释更新） |
| `Assets/script/InnStarterLayout.cs` | 桌 `(2,2)` + 四凳 `(1,2)(3,2)(2,1)(2,3)`；柜台 `(7,8)`；后院土灶不变 |
| `Assets/script/InnShellLayoutTongfu.cs`（新） | 同福三区壳零件表（9×9 大堂 / 9×9 二楼 / 5×5 后院） |
| `Assets/script/InnShellLayout.cs` / `InnShell.cs` | `BuildFor(style, zoneIndex, gridW, gridH)` 分发；`InnShell.layoutStyle` |
| `Assets/Editor/InnShellBaker.cs` + `Tools/bake_inn_shell_environment.py` + `Tools/InnShellDump` | 按 style 烘焙；`Default` 与 `Tongfu` 都按新尺寸 / 新后院中心重烘 |
| `Assets/Editor/InnNavMeshBaker.cs` + 两张 NavMesh 资产 | 重烘：基准 9+2=11 → 地面 13×13；二楼同范围抬到 y=3.2 |
| `Assets/Editor/InnZoneSelfTest.cs` / `InnZoneExpansionSelfTest.cs` 等 | 断言里的 7×7 / 5×5 / 楼梯格数字全部更新（改用 `Default*` 常量） |
| `Assets/Resources/InnEnvironmentCatalog.asset` | 追加 `Tongfu` 条目，`defaultId` 仍 `Default` |
| `Assets/script/InnReservedCells.cs`（新） | 预留表 + `GridSystem` / `FurniturePlacer` / 摆放预览接入 |
| `Assets/script/CameraController.cs` | 无需改：`ResolveOcclusion` 已按 `grid.WorldBounds` 自适应；9×9 是现有可扩建上限，视野/遮挡已验证过 |

**存档与旧档**：`InnLayoutData` 存了 `gridWidth/gridHeight` 与二楼/后院尺寸；旧档读档会按旧尺寸（7×7 / 5×5）恢复，**只有新开局或重置布局才吃到 9×9**。楼梯格改到 `(7,1)` 后，旧 7×7 档该格越界（`InnStairs.InBounds` 有兜底，但楼梯玩法点会失效）→ **升级后旧档需重开**，写入发布说明。

## 5. 美术清单（P4）

- 材质现 13 色，扩 4 色：`brick_grey`（青砖）、`plaster_white`（白灰墙）、`wood_plank`（深木板）、`paper_lit`（窗纸透光）。改一处要同步：`InnShell.PaletteKeys`、`Assets/Materials/Furniture/`、`Tools/preview_inn_shell.py` 的 `PALETTE`。
- 剪影优先：屋檐瓦当 / 翘角、门框、楼梯、栏杆、柜台、窗户、匾额字、灯笼。
- 遮挡规律 `h / tan31° ≈ 1.64h`：柜台上方只挂低于 1.2 m 的装饰；二楼隔断、柜台、屏风高度 ≤1.2 m，高件一律贴 +X / +Z 背面。
- 光照：灯笼点光已有 `lantern_*_body` 规则；补黄昏暖调环境光、夜里窗纸自发光。

## 6. 分期与验收

| 期 | 交付 | 验收 |
| :--- | :--- | :--- |
| P0 | 本文档 V2 + Ardot 设计板 | 9×9 大堂放 5 桌四凳、9×9 二楼划 5 间房、走道全连通 |
| P1 ✅ | 全局基准 9×9 + 同福大堂壳 + 新预制体 + catalog + 占位表 | 切 Tongfu：一眼认出角门 + 门楣匾额 + 菜单牌 + 楼梯 `(7,1)(7,2)` + 后门帘 `(1,8)`；地面无遮挡；楼梯格不可摆；Default 壳重烘后对齐 9×9 |
| P2 ✅ | 二楼：楼梯口对位、5 间房隔断门洞、窗纸 | 上二楼落在 `(7,1)`；5 间房位可分别放床并各自识别；走廊 2 格贯通 |
| P3 ✅ | 后院：灶棚 / 井 / 磨 / 院门（中心 z=9 → 合体后 `(-2,0,7.87)`） | 开局土灶 `(0,0)-(0,1)` 正常；井/磨/灶棚格不可摆；后门与院门同列 |
| **P5 ✅** | **A 方案同屏剖层**（见 §2.5） | 大堂+后院同屏相连、二楼操作时展开；页签/1-2-3 已删；点空地/家具/楼梯格/预览悬停都能切区；全量自检 36/36 PASS |
| P4 | +4 材质、暖光、灯笼 / 窗纸 | 预览图 `--preview` 与实机观感一致 |

## 7. 风险与待确认

- ~~尺寸机制待拍板~~：已走 A（全局基准 9×9，Default 一起重烘）。
- ~~NavMesh 只烘到 9×9 / 自检硬编码~~：已重烘 13×13（上限 11×11 + 外扩 2 格），自检改用 `Default*Size` 常量并新增同福断言。
- 匾额写「同福客栈」按老板拍板执行；不做剧名、角色名、酒旗字样等其他 IP 文本扩散。
- 壳零件继续增长，P4 前做烘焙期静态合批，避免逐件 MeshRenderer 掉帧。
