# 人物模型（Blender 程序化生成 · 14 件）

> 状态：**已接入运行时（2026-12-29）**：客人 8 类全部换真实模型（池化换客型换模型，走路/坐/吃/躺整件姿态 + 脚下需求标签色环）；员工 5 岗全部有场景实体（跑堂沿用 `InnWaiter`，厨子/掌柜/说书人/护院由 `InnStaffPresence` 管理，按实际家具站位）；老乞丐也换成 `char_guest_beggar`。详见 §5。
>
> 总览图：[character-models-preview.png](character-models-preview.png)（后排 7：密探 / 店小二 / 厨子 / 掌柜 / 说书人 / 护院 / 工人；前排 7：旅人 / 文人 / 侠客 / 商贾 / 官差 / 镖师 / 乞丐）

## 1. 清单

与项目既有的 **8 类客人**（`Assets/Resources/Guests/guest_*.asset` 的 `guestTypeId`）和 **5 个员工岗位**（`InnStaffRole`）+ 1 类工人一一对应：

| id | 对应 | 造型要点 | 宽×深×高 (m) | 三角面 |
| :--- | :--- | :--- | :---: | ---: |
| `char_guest_traveler` | 客人 `traveler` 普通旅人 | 蓝布长衫、米色头巾、背后包袱卷 | 0.63×0.45×1.71 | 4208 |
| `char_guest_scholar` | 客人 `scholar` 文人 | 青绿长衫白领、方巾帽、右手书卷 | 0.66×0.42×1.76 | 3912 |
| `char_guest_swordsman` | 客人 `swordsman` 侠客 | 蓝劲装短摆、红额带/腰带、背后长剑 | 0.63×0.39×1.85 | 4400 |
| `char_guest_merchant` | 客人 `merchant` 商贾 | 紫袍金带、圆肚、瓜皮帽、腰挂算盘 + 钱袋 | 0.73×0.53×1.76 | 5260 |
| `char_guest_official` | 客人 `official` 官差 | 深色官服 + 胸前补子、乌纱帽、腰挎刀 | 0.74×0.42×1.82 | 4324 |
| `char_guest_escort` | 客人 `escort` 镖师 | 褐短打 + 皮甲肩甲、红头巾、背后大刀、绑腿 | 0.72×0.40×1.88 | 4736 |
| `char_guest_beggar` | 客人 `beggar` 乞丐 | 灰破衣打补丁、乱发、赤脚草鞋、竹杖 + 破碗 | 0.66×0.38×1.71 | 4536 |
| `char_guest_spy` | 客人 `spy` 密探 | 夜行衣、蒙面、斗笠、腰间飞镖袋 | 0.66×0.66×1.90 | 3988 |
| `char_staff_waiter` | 员工 跑堂/店小二 | 白衣蓝围腰、肩上白毛巾、小帽、右手托盘 + 碗壶 | 0.75×0.44×1.76 | 4532 |
| `char_staff_cook` | 员工 厨子 | 胖、蓝布衣、白围裙白厨帽、右手大勺 | 0.75×0.54×1.79 | 3764 |
| `char_staff_steward` | 员工 掌柜 | 暗色长衫 + 蓝马甲、瓜皮帽、右手账本、腰挂钥匙 | 0.64×0.42×1.76 | 4464 |
| `char_staff_storyteller` | 员工 说书人 | 蓝长衫白领、方巾帽、右手展开折扇 | 0.78×0.42×1.76 | 4020 |
| `char_staff_guard` | 员工 护院 | 褐短打 + 皮甲、深色头巾红抹额、络腮胡、长棍 | 0.72×0.40×1.74 | 4460 |
| `char_worker` | 工人（杂役/工匠） | 土黄短打、灰裤绑腿、肩搭汗巾、右手锤子 | 0.71×0.39×1.71 | 4172 |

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
- 单网格模型无骨骼，姿态仍由 `InnGuestMotion` 采样驱动整件模型：走路上下起伏 + 左右微倾、坐姿下沉 0.16m + 前倾 4°、吃（坐/站）小腹起伏、躺姿绕 X 轴 -90° 放平并抬到床垫高度（`y≈0.78`、沿 -Z 展开，头朝床头）。朝向：进场沿行进方向，等待/待接待缓慢转向相机方向，进屋由 NavMeshAgent 转向，贴椅/床后由落脚点朝向接管。
- 气泡基础高度由 1.55m 抬到 2.0m（模型身高 1.71–1.90m）。

### 5.3 员工场景实体

| 岗位 | 实体 | 站位（`InnStaffStations.Resolve`） | 行为 |
| :--- | :--- | :--- | :--- |
| 跑堂 | `InnWaiter`（已有寻路实体） | 门口内侧待命 / 在客人间走动（原有逻辑） | 换 `char_staff_waiter` 模型；离岗隐藏；脚下 `StateMarker` 环显示状态色（待客蓝 / 接客金 / 歇脚灰） |
| 厨子 | `InnStaffPresence` 下的 `Staff_Cook`（`InnStaffActor`） | 后院：第一件厨房设备（土灶/大灶/蒸笼/烤炉）右侧 0.95m，面向设备；无家具时按开局土灶落位 | 在岗显示 / 离岗隐藏；后厨有待做菜时起伏加快 |
| 掌柜 | `Staff_Steward` | 大堂：柜台（`counter_01`）后侧 0.95m，面向大厅；无柜台时按开局柜台落位 | 在岗显示 / 离岗隐藏 |
| 说书人 | `Staff_Storyteller` | 大堂：第一张木桌（`table_01`）斜后方 0.95m，面向茶桌；无桌子时按开局木桌落位 | 在岗显示；开讲中起伏更明显 |
| 护院 | `Staff_Guard` | 大堂：入口格内侧 (0.9, 0.6) 处，面向门口 | 在岗显示 / 离岗隐藏 |

- `InnStaffPresence` 自举（`RuntimeInitializeOnLoadMethod`，`DontDestroyOnLoad`），只读 `InnDirector.IsStaffOnDuty(role)` 显隐，不改雇佣/工钱；每 0.5 秒按 `FurniturePlacer.PlacedObjects` 重算站位，家具挪动后员工跟着换位置。
- `InnStaffActor`：根 = 站位与朝向，子物体 `Model` = 人物 FBX；`Configure(role)` / `SetStation` / `Animate` / `SetVisible`，层统一 2（不挡家具/客人射线）。
- `RumorBeggar` 老乞丐也由压扁胶囊换成 `char_guest_beggar`，点击盒与气泡高度按模型包围盒自适应。
- 工人 `char_worker` 仍在资产库（暂无对应玩法岗位，未生成实体）。

### 5.4 自检

```bash
Unity.exe -batchMode -projectPath D:/workspace/hotel_unity \
  -executeMethod SelfTestRunner.RunAll -logFile Temp/batch_selftest.log -quit
# Temp/selftest_report.txt：InnCharacterSelfTest 通过 69 项，全量 37/37 PASS
```

`InnCharacterSelfTest`（菜单 `Tools/客栈/自检 人物接入`）覆盖：目录 14 件齐全且指向对应 FBX、客人/岗位映射、`Attach` 网格/材质/层/无碰撞体/缺模型兜底、`Guest` 视觉骨架 + 换模型 + 走路/躺/站姿态、`InnStaffActor` 挂模型/换岗不重复/显隐/站位/微动、四个岗位的默认站位与朝向。
