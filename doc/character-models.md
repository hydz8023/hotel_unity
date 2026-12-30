# 人物模型（Blender 程序化生成 · 14 件）

> 状态：**已接入运行时（2026-12-29）**：客人 8 类全部换真实模型（池化换客型换模型，走路/坐/吃/躺整件姿态 + 脚下需求标签色环）；员工 5 岗全部有场景实体（跑堂沿用 `InnWaiter`，厨子/掌柜/说书人/护院由 `InnStaffPresence` 管理，按实际家具站位）；老乞丐也换成 `char_guest_beggar`。详见 §5。
>
> 总览图：[character-models-preview.png](character-models-preview.png)（后排 7：密探 / 店小二 / 厨子 / 掌柜 / 说书人 / 护院 / 工人；前排 7：旅人 / 文人 / 侠客 / 商贾 / 官差 / 镖师 / 乞丐）

## 1. 清单

与项目既有的 **8 类客人**（`Assets/Resources/Guests/guest_*.asset` 的 `guestTypeId`）和 **5 个员工岗位**（`InnStaffRole`）+ 1 类工人一一对应：

| id | 对应 | 造型要点 | 宽×深×高 (m) | 三角面 |
| :--- | :--- | :--- | :---: | ---: |
| `char_guest_traveler` | 客人 `traveler` 普通旅人 | 蓝布长衫、米色头巾、背后包袱卷 | 0.63×0.45×1.71 | 4496 |
| `char_guest_scholar` | 客人 `scholar` 文人 | 青绿长衫白领、方巾帽、右手书卷 | 0.66×0.42×1.76 | 4200 |
| `char_guest_swordsman` | 客人 `swordsman` 侠客 | 蓝劲装短摆、红额带/腰带、背后长剑 | 0.63×0.39×1.85 | 4688 |
| `char_guest_merchant` | 客人 `merchant` 商贾 | 紫袍金带、圆肚、瓜皮帽、腰挂算盘 + 钱袋 | 0.73×0.53×1.76 | 5548 |
| `char_guest_official` | 客人 `official` 官差 | 深色官服 + 胸前补子、乌纱帽、腰挎刀 | 0.74×0.42×1.82 | 4612 |
| `char_guest_escort` | 客人 `escort` 镖师 | 褐短打 + 皮甲肩甲、红头巾、背后大刀、绑腿 | 0.72×0.40×1.88 | 5024 |
| `char_guest_beggar` | 客人 `beggar` 乞丐 | 灰破衣打补丁、乱发、赤脚草鞋、竹杖 + 破碗 | 0.66×0.38×1.71 | 4824 |
| `char_guest_spy` | 客人 `spy` 密探 | 夜行衣、蒙面、斗笠、腰间飞镖袋 | 0.66×0.66×1.90 | 4276 |
| `char_staff_waiter` | 员工 跑堂/店小二 | 白衣蓝围腰、肩上白毛巾、小帽、右手托盘 + 碗壶 | 0.75×0.44×1.76 | 4820 |
| `char_staff_cook` | 员工 厨子 | 胖、蓝布衣、白围裙白厨帽、右手大勺 | 0.75×0.54×1.79 | 4052 |
| `char_staff_steward` | 员工 掌柜 | 暗色长衫 + 蓝马甲、瓜皮帽、右手账本、腰挂钥匙 | 0.64×0.42×1.76 | 4752 |
| `char_staff_storyteller` | 员工 说书人 | 蓝长衫白领、方巾帽、右手展开折扇 | 0.78×0.42×1.76 | 4308 |
| `char_staff_guard` | 员工 护院 | 褐短打 + 皮甲、深色头巾红抹额、络腮胡、长棍 | 0.72×0.40×1.74 | 4748 |
| `char_worker` | 工人（杂役/工匠） | 土黄短打、灰裤绑腿、肩搭汗巾、右手锤子 | 0.71×0.39×1.71 | 4460 |

## 2. 坐标与材质约定

- **单位米；原点 = 脚底中心**（pivot 贴地居中，包围盒 XZ 中心偏差 < 0.18m）；**+Z 为正面**（面朝 +Z），+Y 向上。和家具模型同一套约定。
- 单网格多材质（一件 = 1 个 FBX 网格）；所有部件 join 成一个 mesh，14 件均为 3.7k–5.3k 三角。
- Blender 里的材质名 = `Assets/Materials/Characters/<键>.mat` 的文件名。调色板在 `Tools/gen_character_materials.py`（20 色：复用家具色值 + `skin` / `skin_tan` / `hair` / `cloth_white` / `cloth_green` / `cloth_purple` / `cloth_yellow` / `cloth_gray` / `cloth_dark` / `cloth_brown` / `leather`）。
- Unity 导入由 `Assets/Editor/CharacterModelPostprocessor.cs` 自动完成：关动画/相机/灯光、不压缩、可读；材质按名字映射回 `Assets/Materials/Characters/<键>.mat`（改色只改项目材质）。

## 3. 文件

| 路径 | 说明 |
| :--- | :--- |
| `Assets/Models/Characters/<id>.fbx` | 14 件人物模型 |
| `Assets/Materials/Characters/*.mat` | 20 个人物调色板材质 |
| `Tools/blender/build_character_models.py` | 生成脚本（纯 bpy；导完 FBX 自动调 Unity 刷新导入） |
| `Tools/blender/CharacterModels.blend` | 源文件（7×2 排开展示，不进 Assets） |
| `Tools/gen_character_materials.py` | 生成/校验人物调色板材质（`--check` 只验不写） |
| `doc/character-models-preview.png` | 总览渲染图 |
| `Assets/Editor/CharacterModelCheck.cs` | 自检（菜单 `Tools/客栈/自检 人物模型`，报告 `Temp/character_model_report.txt`） |

## 4. 重跑与验证

```bash
# 生成材质（首次或改色后）
python Tools/gen_character_materials.py

# 重生成 14 件 FBX + 总览图 + 自动刷新 Unity
blender -b -P Tools/blender/build_character_models.py
# 设 HOTEL_NO_UNITY_REFRESH=1 可跳过自动刷新

# Unity 批处理自检（14/14 通过）
Unity.exe -batchMode -projectPath D:/workspace/hotel_unity \
  -executeMethod CharacterModelCheck.Run -logFile Temp/batch_charactercheck.log -quit
```

自检项：14 件齐全（缺件/多文件会报）、网格面数 ≥ 250 三角、pivot 居中（±0.18m）、贴地（最低点 ≈ 0）、身高 1.35–2.05m、宽 ≤0.95m、深 ≤0.75m、材质全为人物调色板且存在。

## 5. 运行时接入（已落地，2026-12-29）

### 5.1 模型目录与加载入口

| 文件 | 作用 |
| :--- | :--- |
| `Assets/Resources/CharacterModelCatalog.asset` | 人物模型目录：14 件 FBX 的引用列表。`Assets/Editor/CharacterModelCatalogBuilder.cs` 生成（菜单 `Tools/客栈/重建人物模型目录`；`AssetRefreshRunner.Refresh` 每次同步导入后自动重建，内容不变不写盘） |
| `Assets/script/CharacterModelCatalog.cs` | 运行时 `Load()` / `Find(id)`（按模型名，不区分大小写），静态缓存 |
| `Assets/script/CharacterVisuals.cs` | **唯一挂模型入口**：`GuestModelId(guestTypeId)` → `char_guest_<id>`、`StaffModelId(role)` → `char_staff_<role>`、`WorkerId` → `char_worker`；`Attach(parent, id)` 实例化 FBX 为子物体 `Model`（清零局部变换、清碰撞体、整棵子树设到 parent 层）；模型缺失时退回胶囊占位 |

模型 id 发布后不要改（与 `Guests/guest_*.asset` 的 `guestTypeId`、`InnStaffRole` 枚举一一对应）。FBX 导入仍走 `CharacterModelPostprocessor`（Assets/Models/Characters 原路径，不进 Resources）。

### 5.2 客人（`Guest.cs`）

- `Guest.BuildVisual` 只搭骨架：`ClickBox`（BoxCollider，层 2 `Ignore Raycast`，点击接待用）+ `TagMarker`（脚下扁圆柱色环，沿用 `StateColor` 按需求标签染色，模型本体保持各自服装配色，不再整身染色）。
- `RefreshVisualForType(data)` 按 `guestTypeId` 挂 `char_guest_<id>`：对象池复用时**同客型不重建、换客型才换模型**；`renderers` 汇总模型所有网格 + 色环，跨区显隐照旧整组开关。
- **走路 / 离场 / 上楼 / 坐 / 坐着吃改由骨骼动画接管**（见 §6）：`CharacterAnim.SetAction` 切 `Walk`（离场 1.35 倍速）/ `Climb`（靠近楼梯口 1.6m 内）/ `Sit`（落座等待）/ `SitEat`（坐吃），整件模型局部变换归零（`ApplyPose` 对 Walk/Leave/Sit/EatSit 直接归零、`UpdateWalking` 不再抬 `pos.y`）；**站着吃（`Eat`）与躺（`Lie`）**仍由 `InnGuestMotion` 采样驱动整件位移：站吃下沉 0.55×0.16m + 前倾 5° + 小腹起伏、躺姿绕 X 轴 -90° 放平并抬到床垫高度（`y≈0.78`、沿 -Z 展开，头朝床头）；无骨骼占位（胶囊）才沿用旧版整件摇摆兜底（含坐姿下沉 0.16m）。朝向：进场沿行进方向，等待/待接待缓慢转向相机方向，进屋由 NavMeshAgent 转向，贴椅/床后由落脚点朝向接管。
- 气泡基础高度由 1.55m 抬到 2.0m（模型身高 1.71–1.90m）。

### 5.3 员工场景实体

| 岗位 | 实体 | 站位（`InnStaffStations.Resolve`） | 行为 |
| :--- | :--- | :--- | :--- |
| 跑堂 | `InnWaiter`（已有寻路实体） | 门口内侧待命 / 在客人间走动（原有逻辑） | 换 `char_staff_waiter` 模型；离岗隐藏；脚下 `StateMarker` 环显示状态色（待客蓝 / 接客金 / 歇脚灰） |
| 厨子 | `InnStaffPresence` 下的 `Staff_Cook`（`InnStaffActor`） | 后院：第一件厨房设备（土灶/大灶/蒸笼/烤炉）右侧 0.95m，面向设备；无家具时按开局土灶落位 | 在岗显示 / 离岗隐藏；后厨有待做菜时起伏加快 |
| 掌柜 | `Staff_Steward` | 大堂：柜台（`counter_01`）后侧 0.95m，面向大厅；无柜台时按开局柜台落位 | 在岗显示 / 离岗隐藏；闲时每 14 秒播一轮倒茶 `PourTea`（2.4s） |
| 说书人 | `Staff_Storyteller` | 大堂：第一张木桌（`table_01`）斜后方 0.95m，面向茶桌；无桌子时按开局木桌落位 | 在岗显示；开讲中起伏更明显 |
| 护院 | `Staff_Guard` | 大堂：入口格内侧 (0.9, 0.6) 处，面向门口 | 在岗显示 / 离岗隐藏 |

- `InnStaffPresence` 自举（`RuntimeInitializeOnLoadMethod`，`DontDestroyOnLoad`），只读 `InnDirector.IsStaffOnDuty(role)` 显隐，不改雇佣/工钱；每 0.5 秒按 `FurniturePlacer.PlacedObjects` 重算站位，家具挪动后员工跟着换位置。
- `InnStaffActor`：根 = 站位与朝向，子物体 `Model` = 人物 FBX；`Configure(role)` / `SetStation` / `Animate` / `SetAction` / `SetVisible`，层统一 2（不挡家具/客人射线）。站姿呼吸交给骨骼 Idle 动画，`Animate` 对带骨骼模型直接返回（只有胶囊占位才整件起伏）；`SetAction(CharacterAction)` 由 `InnStaffPresence` 每帧按岗位调：厨子有活 → `Cook` 颠勺，掌柜按节律（每 14 秒前 2.4 秒）→ `PourTea` 倒茶，其余 `Idle`。
- `InnWaiter` 跑堂动作（`UpdateWalkAnimation`）：走路端托盘 `Carry`、到桌成功上菜（客人原地开吃）播一轮 `Serve` 1.2s、站着 `Idle`；按 `agent.velocity` / 实际位移切，不用恒真的 `IsWalking()`。
- `RumorBeggar` 老乞丐也由压扁胶囊换成 `char_guest_beggar`，点击盒与气泡高度按模型包围盒自适应。
- 工人 `char_worker` 仍在资产库（暂无对应玩法岗位，未生成实体）。

### 5.4 自检

```bash
Unity.exe -batchMode -projectPath D:/workspace/hotel_unity \
  -executeMethod SelfTestRunner.RunAll -logFile Temp/batch_selftest.log -quit
# Temp/selftest_report.txt：InnCharacterSelfTest 通过 91 项，全量 37/37 PASS
# 人物模型自检（13 骨 + 12 动作 take）：通过 14 项
```

`InnCharacterSelfTest`（菜单 `Tools/客栈/自检 人物接入`）覆盖：目录 14 件齐全且指向对应 FBX、客人/岗位映射、`Attach` 网格/材质/层/无碰撞体/缺模型兜底 + 蒙皮/骨骼节点（含肘 `Forearm`、膝 `Shin`）/`CharacterAnim`、`Guest` 视觉骨架 + 换模型 + 走路（骨骼接管整件归零）/坐吃 `SitEat`/坐等 `Sit`/躺/站姿态、`InnStaffActor` 挂模型/换岗不重复/显隐/站位/微动（骨骼接管不额外起伏）/`SetAction(Cook)`、12 个动作的枚举序 = 动画表序 = `Assets/Animations/Character<动作>.anim` 资产（含 `PourTea/PourWater/Bow/Wipe`）、四个岗位的默认站位与朝向。
`CharacterModelCheck`（菜单 `Tools/客栈/自检 人物模型`）另查蒙皮网格、13 根骨骼层级 `Rig/Hips/...`、FBX 内 12 个 take（`Walk/Idle/Climb/Carry/Serve/Cook/Sit/SitEat/PourTea/PourWater/Bow/Wipe`）全在。

## 6. 骨骼与职业动画（2026-12-30）

> 预览：`doc/character-anim-preview.png`（左→右：小二 Carry 端盘走 / 小二 Serve 上菜 / 厨子 Cook 颠勺 / 旅人 Climb 上楼 / 文人 Sit 坐 / 官差 SitEat 坐吃）；`doc/character-walk-preview.png`（14 人 Walk 第 7 帧，t=0.25 最大步幅）；`doc/character-pour-preview.png`（左→右：掌柜 PourTea 倒茶 / 厨子 PourWater 倒水 / 旅人 Bow 作揖 / 小二 Wipe 擦桌）；站姿总览仍为 `doc/character-models-preview.png`。

- **骨架（13 根骨，刚体蒙皮为主）**：`Rig`（Armature）→ `Hips` → `Spine` → `Head` / `Arm.L` / `Arm.R` → `Forearm.L` / `Forearm.R`；`Hips` → `Leg.L` / `Leg.R` → `Shin.L` / `Shin.R` → `Foot.L` / `Foot.R`。每个部件整件权重 1.0 绑一根骨（`_track(o, bone)` 建顶点组，join 后自动合并）；`arms()` 在肘 z=1.12 拆上臂 / 前臂两段、`legs()` 在膝 z=0.46 拆大腿 / 小腿两段，手持物绑 `Forearm.L/R`；**长袍下摆另做软权重**（`_skirt_follow_legs`：下摆下段按顶点 x 左右分给 `Leg.L`/`Leg.R` 最多 0.82、往腰口衰减到 0、侧面 x≈0 渐到 0 不撕侧缝），走路时袍摆随迈腿摆动、腿不从袍面戳出来。
  - 绑骨约定：裙/腰/腰挂/算盘/补丁/背剑 → `Hips` 或 `Spine`；躯干/护甲/围裙/肩甲/背包/背后刀剑 → `Spine`；头/发/帽子头巾/胡须/蒙面 → `Head`；上臂 → `Arm.L/R`；前臂 + 袖口 + 手 + 手持物（书卷/钱袋/竹杖/破碗/托盘/大勺/账本/折扇/长棍/锤子）→ `Forearm.L/R`；大腿 → `Leg.L/R`；小腿 + 绑腿 → `Shin.L/R`；鞋/光脚/草鞋 → `Foot.L/R`。
  - 厨子大勺改为握柄末端、勺头前倾 55° 探向灶台（前臂弯举时勺头正好落向锅面）。
- **动作（30fps，12 个 take 都随每件 FBX 导出；`_pose()` 全骨补零，`_leg_cycle()` 统一算腿相位）**：
  - `Walk` 24f / 0.8s：腿 ±26°、小腿在向前摆的半周期弯到 42°（脚补 `-0.85·(腿+小腿)` 保贴地）、手臂反摆 ±22° + 肘随前摆弯到 -24°、胯 `-0.055·sin²` + ±5° 扭转、`Spine` 前倾 4°。
  - `Idle` 48f / 1.6s：胯呼吸 ±0.006m、胸口 ±1.2°、头轻点、肘微屈 -8°。
  - `Climb` 32f / 1.07s（上楼）：大腿偏置 -14°、摆幅 -34±34 高抬腿，膝弯 56°；`Spine` 前倾 12°、双臂抬到身前 -40° 扶栏、头微抬 -6°。
  - `Carry` 24f / 0.8s（小二端托盘走）：`Arm.R -14°` + `Forearm.R +10°`（合计 -4°，**托盘全程基本水平**——托盘绑在前臂上，前臂转多少托盘歪多少，不能按普通摆臂做）、左臂自然摆、步幅 22°。
  - `Serve` 36f / 1.2s（小二上菜）：`s=(1-cos a)/2` 0→1→0，上身前倾 `2+12s`°、右臂前递 `Arm.R -14-24s` + `Forearm.R +10+24s`（合计恒 -4° 托盘不歪）、左臂收回身前 -40~-52°、微屈膝低头。
  - `Cook` 30f / 1.0s（厨子颠勺）：上身前倾 9°+ 盯灶（`Head` 低 11°）、右手 `Arm.R -24±4` + `Forearm.R -8±9` 画圈翻炒 + 颠勺（2 次/循环）、左手前扶 -30/-28。
  - `Sit` 48f / 1.6s、`SitEat` 48f / 1.6s（客人坐 / 坐着吃）：`Hips` 下沉 `SIT_DROP=-0.37`、大腿 -82° 前平 + 小腿 +82° 垂下（脚踝落回 0.09）、`Spine` 前倾 7~9°、双手搭桌沿/膝；`SitEat` 左手端碗胸前 -72°、右手每循环一次（`(1-cos)/2`）夹菜送到嘴边（`Forearm.R -66-40·bite`），咀嚼 2 次（头随咀嚼轻点）。
  - `PourTea` 48f / 1.6s（倒茶）：`lift=(1-cos a)/2` 抬壶包络、`tip=clamp01((lift-0.55)/0.45)` 只在抬到位后倾倒；右手提壶抬到胸前（`Arm.R -48·lift`、`Forearm.R -58·lift` 合计约 -106°），倾倒时前臂 +46° 压下去（壶嘴朝下）+ `Arm.R -12·tip`，`sin(5a)·tip` 手腕轻抖；`Spine 2+8·lift+5·tip`、`Head 3+8·lift+6·tip` 低头看杯，左手 -22/-40 扶杯。
  - `PourWater` 54f / 1.8s（倒水）：双手提桶抬起（左 `Arm -42/Forearm -52`、右 `Arm -38/Forearm -56`），`tip>0` 时双前臂各 +46~48° 往前下方翻倒（`slosh=sin(4a)·tip` 液面晃），`Spine 3+15·lift+9·tip` 上身前倾最大 27°、屈膝下沉（`Hips` z 最低 -0.06）。
  - `Bow` 48f / 1.6s（作揖）：`s=(1-cos a)/2`、`bow=clamp01((s-0.35)/0.65)`；双手抱拳抬到胸前（`Arm ±35·s` 内收 `∓20·s`、`Forearm -100·s`），`Spine 2+6·s+21·bow` 鞠躬、`Head 3·s+12·bow`、`Hips` 下沉 `-0.02·bow` + 微屈膝。
  - `Wipe` 36f / 1.2s（擦桌）：俯身 `Spine 18°`、`Head 13°`，左手撑桌沿（`Arm.L -28`/`Forearm.L -16`），右手压低（`Arm.R -34`/`Forearm.R -10` 让手落在桌面高度）按 `sw=sin(2a)` 左右快抹、`push=cos(2a)` 前后压，`Spine` 随抹布 ±4° 扭转（2 个来回/循环）。
  - 实现：`_world_rot` 把世界轴欧拉角换算成骨骼局部四元数（`rest⁻¹·R·rest`；子骨角度叠在父骨之上），`_make_action` 每帧 13 骨全打 key 到 action，压进 NLA track（name = take 名），FBX 导出 `object_types={"ARMATURE","MESH"}`、`bake_anim_use_nla_strips=True`、`bake_space_transform=False`（带骨骼时不能烘轴，否则蒙皮会下沉 7cm）。
- **Unity 导入（`CharacterModelPostprocessor`）**：`importAnimation=true`、`animationType=Generic`、`avatarSetup=NoAvatar`；`OnPreprocessAnimation` 按 `ClipNameMap`（`siteat` 必须先于 `sit`）把 take 统一改名 `Walk / Idle / Climb / Carry / Serve / Cook / Sit / SitEat / PourTea / PourWater / Bow / Wipe` 并 `loopTime=true`。
- **共享动画资产（`CharacterAnimationSetup`）**：从 `char_guest_traveler.fbx` 按名取 12 个 clip，逐条复制曲线 + `AnimationClipSettings.loopTime=true` 生成 `Assets/Animations/Character<动作>.anim`（FBX 内嵌 clip 不能 Instantiate/CopySerialized 成 AnimationClip 资产；不复制 clip settings 的话播到时长末尾就停住不循环）；再生成 `Assets/Resources/CharacterLocomotion.controller`：参数 `Action`（int 0..11 = `CharacterAction`）+ `Speed`（float，只给 Walk/Carry 当步频倍速），12 个状态 + 12 条 AnyState 过渡（条件 `Action == 值`、`canTransitionToSelf=false`、0.14s 过渡），默认 `Idle`。`AssetRefreshRunner.Refresh` 调 `Ensure()`：任一 clip / controller 缺件，或任一 FBX 比 controller 新 → 强制重导 14 件 FBX 后重建（菜单 `Tools/客栈/重建人物骨骼动画` 可手动重建）。
- **运行时（`CharacterAnim`，挂在模型实例根上，`CharacterVisuals.Attach` 自动添加）**：`Ensure()` 配 `Animator`（`applyRootMotion=false`、`AlwaysAnimate`）、绑 controller；`HasSkeleton` = 有 controller 且有 `SkinnedMeshRenderer`；`SetAction(CharacterAction, speed)` 设 `Action` + `Speed`，`Action` 属性记最近请求的动作；老接口 `SetMoving(bool, speed)` 保留为 `SetAction(Walk / Idle)` 的包装。
  - `Guest`：`ApplyPose` 骨骼分支——`Walk` / `Leave` → `Walk`（离场 1.35 倍速）；`ApplyWalkPose` → `UpdateClimbVisual` 按 `ClimbPromptDistance=1.6m` 判是否靠近楼梯口（上楼进店 `enterViaStairs && enterPhase==0` 在大堂、离店 `leavePhase==1` 在二楼）→ `Climb`；`Sit` → `Sit`、`EatSit` → `SitEat`（整件局部变换归零，坐姿全由 clip 承担）；`Stand` / `Eat` / `Lie` 仍整件微动 + `Idle`。楼梯是传送上下楼的（没真实台阶），上楼动作靠楼梯口附近这段 `Climb` 补。
  - `InnWaiter`：走路播 `Carry`、站着 `Idle`、到桌成功上菜且客人原地开吃时播一轮 `Serve`（1.2s，`serveVisualUntil` 纯表现，不改结算时序；跟客人进屋 escort 时不播）。
  - `InnStaffActor.SetAction` + `InnStaffPresence`：厨子有活（`director.Kitchen` 非空）→ `Cook` 颠勺；掌柜按节律（`StewardTeaPeriod=14s` 里前 `StewardTeaSeconds=2.4s`，相位按 `slot.seed` 错开）→ `PourTea` 倒茶，其余时间 / 岗位 → `Idle`；`Animate` 对带骨骼模型直接返回。换模型（`Configure`）后沿用同一个动作。
  - 新增的 `PourWater` / `Bow` / `Wipe` 目前只在动作库里（场景里的员工/客人暂无自动触发点），需要时由调用方 `SetAction` 直接切。
- **自检**：`CharacterModelCheck` 查 13 根骨层级 + 12 个 take（14/14）；`InnCharacterSelfTest` 断言含肘膝节点、`EatSit → CharacterAction.SitEat`、`Sit → Action.Sit`、厨子 `SetAction(Cook)`、掌柜 `SetAction(PourTea)`、枚举序 = 动画表序 = clip 资产（91/91，全量 37/37 PASS）。
