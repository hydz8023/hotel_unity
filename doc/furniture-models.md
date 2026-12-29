# Blender 家具模型（21 件）

> 2026-12-29。用 Blender 程序化生成与项目家具一一对应的低模，尺寸 / 原点 / 朝向 / 调色板全部对齐 `Assets/Data/FurnitureShapes.json` 与 `Assets/Materials/Furniture/`。

## 产物

| 路径 | 内容 |
| :--- | :--- |
| `Tools/blender/build_furniture_models.py` | 生成脚本（纯 `bpy`，不依赖插件），21 件每件一个 build 函数 |
| `Tools/blender/FurnitureModels.blend` | Blender 源文件（21 件按 7×3 排开；不进 `Assets/`，免得被 Unity 当模型导入） |
| `Assets/Models/Furniture/<id>.fbx` | 每件家具一个 FBX：**单网格 + 多材质**，pivot 在占地中心地面 y=0，+Z 为正面（椅背 / 床头在 -Z） |
| `Assets/Editor/FurnitureModelPostprocessor.cs` | 导入规则：关动画/相机/灯、关闭压缩、`isReadable`；**材质按名字映射回 `Assets/Materials/Furniture/<键>.mat`**（Blender 里材质名即调色板键） |
| `Assets/Editor/FurnitureModelCheck.cs` | 自检（菜单 `Tools/客栈/自检 家具模型`）：21 件 FBX 齐全、面数 ≥ 80、不超 `gridSize`、pivot 居中贴地、材质全是调色板材质；报告写 `Temp/furniture_model_report.txt` |
| `doc/furniture-models-preview.png` | 总览渲染图（Cycles，1920×1200） |

## 与现有「拼件方块」的关系（已整件替换）

2026-12-29：21 件家具 prefab 已**整件替换**为 FBX 模型做视觉，玩法数值 / 存档 / 占位规则一律未动，全量自检 36/36 PASS。

| 项 | 说明 |
| :--- | :--- |
| prefab 结构 | 根 `<id>`（原根 fileID 保留，`FurnitureData.prefab` 引用不断）+ `Collider`（BoxCollider，尺寸仍按 `FurnitureShapes.json` 包围盒算）+ `Model`（MeshFilter + MeshRenderer：`m_Mesh` 引用 `Assets/Models/Furniture/<id>.fbx`，多材质引用 `Assets/Materials/Furniture/*.mat`） |
| 旧拼件 | 启用的 prefab 里已无内置 Cube 子节点；`FurnitureShapes.json` 仍保留，用于碰撞盒尺寸与「外观表完整性」自检，并在某件缺 FBX 时作为退回外观 |
| 重建入口 | Unity 菜单 `客栈/刷新家具外观`，或批处理 `Unity.exe -batchMode -projectPath D:/workspace/hotel_unity -executeMethod FurnitureGenerator.RefreshPrefabs -logFile Temp/batch_refreshfurniture.log -quit`（`FurnitureGenerator.CreatePrefab` 有 FBX 走 `BuildFromModel`，用 `LoadPrefabContents` 保留根 fileID；`Collider`/`Model` 按名字复用，重复刷新 prefab 内容不变）。**脚本 `Tools/blender/build_furniture_models.py` 与 `Tools/gen_furniture_prefabs.py` 写完盘会自动调这个刷新，不用手动触发**（公共入口 `Tools/unity_refresh.py`，Unity 编辑器开着时自动跳过等它导入） |
| 脚本 | `Tools/gen_furniture_prefabs.py` 改为**跳过有 FBX 的件**（只生成配色材质，不再写拼件版 prefab）；`Tools/check_furniture_prefabs.py` 按有无 FBX 分两套结构校验（当前 21 个模型版全过） |
| 自检 | `FurnitureModelCheck` 新增「prefab 已整件替换」：模型网格引用本件 FBX、无残留内置 Cube、prefab 材质全是调色板材质、有 BoxCollider（21/21 通过） |
| 渲染 | FBX 导入器关压缩 / 可读；材质映射由 `FurnitureModelPostprocessor` 按名对回调色板材质，改色调色板 `.mat` 即可 |

批处理校验命令：

```bash
Unity.exe -batchMode -projectPath D:/workspace/hotel_unity -executeMethod FurnitureModelCheck.Run -logFile Temp/batch_modelcheck.log -quit
python Tools/check_furniture_prefabs.py
```

## 尺寸速查（米；占地 = 格数 × 1m）

| 家具 | 占地 | 顶高 | 造型要点 |
| :--- | :--- | :--- | :--- |
| table_01 | 1×1 | 0.52 | 圆桌面（车削）+ 四圆腿 + 十字撑 |
| table_02 | 2×1 | 0.52 | 长圆角桌 + 四腿 + 牙板 |
| chair_01 | 1×1 | 0.84 | 靠背椅：立柱 + 弧顶搭脑 + 靠背板 |
| stool_01 | 1×1 | 0.45 | 圆凳 + 四腿 + 枨 |
| bench_01 | 2×1 | 0.42 | 长条凳 + 四腿 |
| counter_01 | 2×1 | 0.97 | 柜台：木框分格 + 金属拉手 + 台面出檐 |
| screen_01 | 2×1 | 1.62 | 三扇屏风：框 + 纸心 + 细格 + 荷叶脚 |
| lantern_01 | 1×1 | 1.08 | 落地灯架 + 红灯笼（发光芯）+ 流苏 |
| vase_01 | 1×1 | 0.96 | 车削花瓶：木托 + 瓷瓶 + 红口沿 |
| bed_01 | 1×2 | 1.07 | 单人床：高床头 + 矮床尾 + 被褥枕 |
| bed_02 | 1×2 | 1.90 | 雕花架子床：四柱 + 顶架 + 围板 + 红被 |
| weapon_rack_01 | 1×1 | 1.70 | 单格兵器架 + 两杆枪 |
| weapon_rack_02 | 2×1 | 1.82 | 双格兵器架 + 枪 / 刀 |
| stove_01 | 1×2 | 1.34 | 土灶：石灶身 + 铁锅 + 灶膛火 + 烟囱 |
| stove_02 | 2×2 | 1.74 | 大灶：双灶眼 + 高烟囱 |
| steamer_01 | 1×1 | 1.25 | 蒸笼：石基 + 三层竹屉 + 盖 + 捆箍 |
| grill_01 | 1×2 | 1.27 | 烤炉：石槽 + 炭火 + 铁栅 + 抽风罩 |
| cabinet_01 | 1×2 | 1.85 | 高柜：下双门 + 上开放格（陶罐）+ 檐口 |
| shelf_01 | 1×1 | 1.75 | 四层货架 + 陶罐 / 布包 / 纸包 |
| rug_01 | 2×2 | 0.04 | 地毯：蓝底 + 红边 + 菱形纹 |
| doghouse_01 | 1×1 | 0.92 | 木板狗窝 + 人字顶 + 红脊 + 门洞 |

## 重新生成

```bash
blender -b --factory-startup -P Tools/blender/build_furniture_models.py
```

- Blender 路径：`C:\Program Files\Blender Foundation\Blender 5.3\blender.exe`（5.3 实测通过）。
- 脚本自己读 `Assets/Data/FurnitureShapes.json` 的包围盒算尺寸；导出 FBX 后顺手排 7×3 阵列存 `.blend` 并渲染 `doc/furniture-models-preview.png`。
- 校验：Unity 批处理
  `Unity.exe -batchMode -projectPath D:/workspace/hotel_unity -executeMethod FurnitureModelCheck.Run -logFile Temp/batch_modelcheck.log -quit`
  看 `Temp/furniture_model_report.txt`（当前 21/21 通过）。
