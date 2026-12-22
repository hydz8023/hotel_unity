# Unity Skills（项目参考副本）

来源：`D:/workspace/awesome-gamedev-agent-skills/skills/unity/`，原样复制（9 个 skill，含各自 `references/`、`scripts/`、`agents/`）。
**这些 skill 面向 Unity 6.7 / 6.3 LTS，本工程是 Unity 2022.3.14f1c1（中国版）**，用之前先看下面的适配表，别照搬 6.x API。

## 适配表（对照本工程实测）

| Skill | 适用 | 本工程注意 |
| :--- | :--- | :--- |
| `unity-csharp-scripting` | ✅ 常用 | 无 asmdef，全部在 `Assembly-CSharp`；30 个 `*SelfTest.cs` 走编辑器菜单。触发条件里针对 Unity 6 的部分（如进入 Play 模式重载域）不适用：本工程 `m_EnterPlayModeOptionsEnabled: 0`，域重载是开的。`scripts/check_unity_project.py .` 可直接跑（校验 `.meta`/GUID） |
| `unity-scriptableobjects` | ✅ 常用 | `InnConfig`、`GuestData`、`InnDifficultyTable` 规范。Play 模式改 SO 字段会写回 `.asset` 这条坑真实存在，`InputModeVariable` 曾中招（已改 `[NonSerialized]`） |
| `unity-navmesh` | ⚠️ 思路参考 | 用 `NavMeshSurface` / AI Navigation 2.0 的写法**不适用**。本工程是旧 API：`NavMeshBuilder.BuildNavMeshData` + `NavMesh.AddNavMeshData` + `Resources/InnNavMesh.asset`（见 `InnNavMesh.cs`、`InnNavMeshBaker.cs`）。`NavMeshAgent` 用法（`SamplePosition`、`Warp`、`isOnNavMesh`、与 `NavMeshObstacle` 不同对象）仍可参考 |
| `unity-build-pipeline` | ⚠️ 部分 | 2022 没有 Build Profiles，用 `BuildPlayerOptions` + `BuildPipeline.BuildPlayer`。**场景列表已补**（`EditorBuildSettings.asset` 已列 `StartScene.unity`），但还没有脚本化构建入口 |
| `unity-build-size` | ⚠️ 部分 | 贴图 / glTFast / 音频 / StreamingAssets 这些杠杆本工程都没有。唯一问题：`Assets/Resources/Fonts/NotoSansCJKsc-Regular.otf` 15.7 MB，Resources 必进包；`InnShell.cs` / `UIFontFallback.cs` 靠它兜底中文，不能直接删。`scripts/check_unity_build_size.py . --platform Android` 可复跑 |
| `unity-input-system` | ❌ 不适用 | `activeInputHandler: 0`，无 Input System 包，48 处 `Input.Get*` 正常。别按 skill 迁移，除非决定升级到新输入系统 |
| `unity-physics` | ⚠️ 少量 | 没有 `Rigidbody` / `Rigidbody2D` / `CharacterController`，只有 4 处只读 `Physics.Raycast`（都带 `QueryTriggerInteraction.Ignore`）；`Tilemap` 也未用。仅射线/层矩阵部分有参考价值 |
| `unity-animation` | ❌ 不适用 | 无 `.controller`、无 `Animator`；客人是代码搭的占位几何，姿态由 `InnGuestIndoorRules`/`Guest.ApplyPose` 直接摆 |
| `unity-tilemap-2d` | ❌ 不适用 | 网格由 `GridSystem` 自管，不用 Tilemap；manifest 里有模块但没用到 |

## 目前跑过的检查

- `unity-csharp-scripting/scripts/check_unity_project.py .` → 0 errors / 0 warnings（587 个文件）
- `unity-build-size/scripts/check_unity_build_size.py . --platform Standalone|Android` → 仅字体一条 warning
- `dotnet build Assembly-CSharp.csproj` → 0 errors（3 条既有 warning）

## 已按 skill 落地的改动

1. 构建场景列表空 → 已加 `StartScene.unity`
2. `InputModeVariable._value` 运行时写回资产 → 改 `[NonSerialized]` + `initialMode`
3. `UIPanelConfig` 每次 `ResolveConfig` 新建、销毁时泄漏 → `builtinConfigs` 缓存 + `OnDestroy` 统一销毁
4. Unity 对象上的 `?.` → 全部改 `!= null`
5. `Physics.Raycast` 显式加 `QueryTriggerInteraction.Ignore`
6. HUD 每 0.05s 的字符串分配 → 数据侧与渲染侧双向缓存

## 留给以后

- 脚本化构建入口（`BuildPlayer` + `BuildReport.summary.result` 校验）
- 字体子集化或换 TMP 静态字库，并同步改加载路径
