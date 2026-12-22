using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 客栈建筑自检：菜单 **Tools/客栈/自检 客栈建筑**。
///
/// 建筑是**静态烘焙**在环境预制体里的（`Assets/Prefabs/Environments/InnEnvironment_Default.prefab`
/// 的 `Shell`，见 `InnShellBaker`），运行时由 `InnEnvironmentManager` 进入游戏后实例化；
/// 但几何仍然由 `InnShellLayout` 一张表算出来。改几个数字就可能出现
/// 「正面砌起了高墙，整间屋子的地面被挡住」或「入口被封住，客人从墙里穿过去」，
/// 也可能出现「改了布局忘了重烘，预制体里还是旧的」。
/// 所以这里把三条写成断言：
/// 1) 相机俯角只有 ~31°，高 2.3 米的墙会遮住 3.8 米地面 —— 面向相机的两面不许有高墙；
/// 2) 客人出生点在 entry + (-1,0,-1)×1.2，走的是对角线 —— 这条线不许穿过任何实体；
/// 3) 环境预制体里烘焙的 `Shell` 子对象数必须与零件表对得上（多一个少一个都是没重烘）。
/// </summary>
public static class InnShellSelfTest
{
    private static int passed;
    private static readonly List<string> failures = new List<string>();

    [MenuItem("Tools/客栈/自检 客栈建筑")]
    public static void Run()
    {
        passed = 0;
        failures.Clear();

        CheckBasics();
        CheckZoneLayouts();
        CheckCoversGrid();
        CheckNoWallOnCameraSide();
        CheckEntrancePathClear();
        CheckExpansion();
        CheckBaked();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"客栈建筑自检：通过 {passed} 项，失败 {failures.Count} 项");
        foreach (string f in failures)
        {
            sb.AppendLine("  ✗ " + f);
        }

        if (failures.Count == 0)
        {
            Debug.Log(sb.ToString());
        }
        else
        {
            Debug.LogError(sb.ToString());
        }
    }

    // ── 基础：数量 / 命名 / 配色 / 尺寸 / 不埋地 ────────────────
    private static void CheckBasics()
    {
        List<ShellPart> parts = InnShellLayout.Build(5, 5, 1f);
        Check("零件数 ≥ 80（5×5）", parts.Count >= 80, true);

        var names = new HashSet<string>();
        var palette = new HashSet<string>(InnShell.PaletteKeys);
        int textCount = 0;
        int lanternBodies = 0;
        bool sizeOk = true;
        bool aboveGround = true;
        bool colorOk = true;

        for (int i = 0; i < parts.Count; i++)
        {
            ShellPart p = parts[i];
            if (!names.Add(p.name))
            {
                failures.Add($"零件名重复：{p.name}");
            }

            if (p.color == "text")
            {
                textCount++;
            }
            else if (!palette.Contains(p.color))
            {
                colorOk = false;
            }

            if (p.sx <= 0f || p.sy <= 0f || p.sz <= 0f)
            {
                sizeOk = false;
            }

            // 木地板是「浮在地面上的一层板」，底面埋进地里 2.5cm 是故意的（不然和地面 z-fighting）；
            // 其余零件底部不能低于地面
            if (!p.name.StartsWith("floor_") && p.y - p.sy * 0.5f < -0.012f)
            {
                aboveGround = false;
            }

            if (p.name == "lantern_gate_front_body" || p.name == "lantern_gate_left_body")
            {
                lanternBodies++;
            }
        }

        Check("零件名唯一", names.Count, parts.Count);
        Check("配色键都在 InnShell.PaletteKeys 里", colorOk, true);
        Check("没有零尺寸零件", sizeOk, true);
        Check("除木地板外没有零件埋进地面（底部 ≥ -0.012）", aboveGround, true);
        Check("匾额有且只有一块", textCount, 1);
        Check("匾额文字是「客栈」类招牌名", InnShellLayout.InnName.Length >= 2, true);
        Check("灯笼两只", lanternBodies, 2);
        Check("配色数量与 PaletteKeys 一致", InnShell.PaletteKeys.Length, 13);
    }

    // ── 地板必须盖满整块栅格，别露草皮 ───────────────────────
    private static void CheckCoversGrid()
    {
        const int grid = 5;
        List<ShellPart> parts = InnShellLayout.Build(grid, grid, 1f);
        float half = grid * 0.5f;

        float minX = float.MaxValue, maxX = float.MinValue;
        float minZ = float.MaxValue, maxZ = float.MinValue;
        int count = 0;

        foreach (ShellPart p in parts)
        {
            if (!p.name.StartsWith("floor_"))
            {
                continue;
            }
            count++;
            minX = Mathf.Min(minX, p.x - p.sx * 0.5f);
            maxX = Mathf.Max(maxX, p.x + p.sx * 0.5f);
            minZ = Mathf.Min(minZ, p.z - p.sz * 0.5f);
            maxZ = Mathf.Max(maxZ, p.z + p.sz * 0.5f);
        }

        Check("地板条数 ≥ 8", count >= 8, true);
        Check("地板左右盖满栅格", minX <= -half && maxX >= half, true);
        Check("地板前后盖满栅格", minZ <= -half && maxZ >= half, true);
        Check("地板面高度在 0.01–0.05 米（家具不会被明显埋住）",
            InnShellLayout.FloorTop > 0.01f && InnShellLayout.FloorTop < 0.05f, true);
    }

    // ── 核心约束：面向相机的两面不能有高墙（否则挡住屋内地面）────────
    private static void CheckNoWallOnCameraSide()
    {
        const int grid = 5;
        List<ShellPart> parts = InnShellLayout.Build(grid, grid, 1f);
        float half = grid * 0.5f;
        float nearEdge = half + InnShellLayout.Margin - 0.45f;   // 门口立柱、匾额之类允许贴着边缘

        bool ok = true;
        string worst = null;

        foreach (ShellPart p in parts)
        {
            if (!IsTallWall(p, half))
            {
                continue;
            }

            // 近侧 = -X 或 -Z 方向。只要整件都在栅格之外的背面区域就算合格
            if (!IsBehind(p, nearEdge))
            {
                ok = false;
                worst = p.name;
                break;
            }
        }

        Check("面向相机的 -X/-Z 侧没有大面高墙" + (worst != null ? $"（违规：{worst}）" : ""), ok, true);

        // 负向自检：判定本身得能抓住问题。否则哪天把谓词放宽，上面那条就变成永远通过。
        // 真墙搬到近侧 → 必须判违规；栅格外的低院墙 → 必须放行。
        ShellPart probe = new ShellPart("probe_wall_near", "wall", -half + 0.4f, 1.15f, 0f, 0.16f, 2.3f, 3f);
        Check("负向：近侧大面高墙会被判违规", IsTallWall(probe, half) && !IsBehind(probe, nearEdge), true);
        ShellPart yard = new ShellPart("probe_yard_low", "yard", -half - 4f, 0.62f, 0f, 0.34f, 1.25f, 6f);
        Check("负向：栅格外的 1.25 米院墙不算违规", IsTallWall(yard, half), false);

        // 屋顶/檐口只在背面：正面出现就等于给整间屋子加了盖子
        bool eaveOnlyBack = true;
        string leak = null;
        foreach (ShellPart p in parts)
        {
            if (!p.name.StartsWith("roof_") && !p.name.StartsWith("eave_") && !p.name.StartsWith("fascia_"))
            {
                continue;
            }

            bool behindZ = p.z - p.sz * 0.5f >= nearEdge;
            bool behindX = p.x - p.sx * 0.5f >= nearEdge;
            if (!behindZ && !behindX)
            {
                eaveOnlyBack = false;
                leak = p.name;
                break;
            }
        }
        Check("屋顶/檐口只在 +X/+Z 背面" + (leak != null ? $"（漏到近侧：{leak}）" : ""), eaveOnlyBack, true);
    }

    // ── 入口通道：客人从出生点斜穿进屋，这条线不能有实体 ─────────────
    private static void CheckEntrancePathClear()
    {
        const int grid = 5;
        List<ShellPart> parts = InnShellLayout.Build(grid, grid, 1f);
        float half = grid * 0.5f;

        // 与 InnDirector.SpawnGuest 保持一致：outside = entry + (-1,0,-1) × 1.2
        // entry 是格子 (0,0) 的中心，即左下角 + (0.5, 0.5)
        Vector3 entry = new Vector3(-half + 0.5f, 0.9f, -half + 0.5f);
        Vector3 spawn = entry + new Vector3(-1f, 0f, -1f) * 1.2f;

        string blocked = null;
        foreach (ShellPart p in parts)
        {
            if (!IsSolidForWalking(p))
            {
                continue;
            }

            if (SegmentHitsBox(spawn, entry, p))
            {
                blocked = p.name;
                break;
            }
        }

        Check("入口通道（出生点 → 入口格）没有实体挡路" +
              (blocked != null ? $"（挡住的是 {blocked}）" : ""), blocked == null, true);

        // 门槛石不该高到要「翻」过去
        float maxThreshold = 0f;
        foreach (ShellPart p in parts)
        {
            if (p.name.StartsWith("threshold"))
            {
                maxThreshold = Mathf.Max(maxThreshold, p.y + p.sy * 0.5f);
            }
        }
        Check("门槛石高度 ≤ 0.12 米", maxThreshold <= 0.12f, true);
    }

    /// <summary>会挡人的零件：有点高度、又不是地板/门槛/石路这种可以踩过去的东西。</summary>
    private static bool IsSolidForWalking(ShellPart p)
    {
        if (p.name.StartsWith("floor_") || p.name.StartsWith("threshold") ||
            p.name.StartsWith("entry_pad") || p.name.StartsWith("path_") ||
            p.name.StartsWith("step_") || p.color == "text")
        {
            return false;
        }
        return p.y + p.sy * 0.5f > 0.2f;    // 0.2 米以下当台阶踩过去
    }

    // ── 预制体烘焙：点「烘焙客栈建筑到环境预制体」之后有没有跟代码同步 ─────────
    private static void CheckBaked()
    {
        InnEnvironmentCatalog catalog = Resources.Load<InnEnvironmentCatalog>(InnEnvironmentManager.CatalogResourcePath);
        Check("环境目录存在（Resources/InnEnvironmentCatalog）", catalog != null, true);
        if (catalog == null)
        {
            return;
        }

        string defaultId = catalog.ResolveDefaultId();
        InnEnvironmentCatalog.Entry entry = defaultId != null ? catalog.Find(defaultId) : null;
        Check("环境目录有默认环境", entry != null && entry.prefab != null, true);
        if (entry == null || entry.prefab == null)
        {
            return;
        }

        InnShell shell = entry.prefab.GetComponent<InnShell>();
        Transform root = entry.prefab.transform.Find("Shell");
        Check("环境预制体烘焙了 Shell（没有就点 Tools/客栈/烘焙客栈建筑到环境预制体）",
            root != null && shell != null, true);
        if (root == null || shell == null)
        {
            return;
        }

        GridSystem grid = InnZoneManager.ResolveHallGrid();
        Check("场景里有 GridSystem", grid != null, true);
        if (grid == null)
        {
            return;
        }

        List<ShellPart> parts = InnShellLayout.Build(grid.gridSize.x, grid.gridSize.y, grid.cellSize);
        Check("大堂烘焙尺寸与 GridSystem 一致（改了 gridSize 要重烘）", shell.BakedSize == grid.gridSize, true);
        Check("大堂 Shell 子对象数 = 零件 + 灯笼灯", root.childCount, parts.Count + CountLanterns(parts));

        // 二楼 / 后院：子根各挂 InnShell，尺寸按默认分区网格
        Vector2Int zoneSize = InnZoneManager.DefaultZoneGridSize;
        string[] zoneNames = { "SecondFloor", "Courtyard" };
        int[] zoneIds = { 1, 2 };
        for (int z = 0; z < zoneNames.Length; z++)
        {
            Transform zoneRoot = entry.prefab.transform.Find(zoneNames[z]);
            InnShell zoneShell = zoneRoot != null ? zoneRoot.GetComponent<InnShell>() : null;
            Transform zoneBaked = zoneShell != null ? zoneShell.transform.Find("Shell") : null;
            Check($"{zoneNames[z]} 子根存在且挂了 InnShell（分区号 {zoneIds[z]}）",
                zoneShell != null && zoneShell.ZoneIndex == zoneIds[z], true);
            if (zoneShell == null || zoneBaked == null)
            {
                continue;
            }

            List<ShellPart> zoneParts = InnShellLayout.BuildFor(zoneIds[z], zoneSize.x, zoneSize.y, grid.cellSize);
            Check($"{zoneNames[z]} 烘焙尺寸 = {zoneSize.x}×{zoneSize.y}", zoneShell.BakedSize == zoneSize, true);
            Check($"{zoneNames[z]} Shell 子对象数 = 零件 + 灯笼灯",
                zoneBaked.childCount, zoneParts.Count + CountLanterns(zoneParts));
        }
    }

    private static int CountLanterns(List<ShellPart> parts)
    {
        int count = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            if (InnShellLayout.IsLanternBody(parts[i].name))
            {
                count++;
            }
        }
        return count;
    }

    // ── 分区布局：配色 / 命名 / 尺寸 / 不埋地 / 近侧不挡视线 ────────────
    private static void CheckZoneLayouts()
    {
        var palette = new HashSet<string>(InnShell.PaletteKeys);
        string[] labels = { "二楼", "后院" };
        int[] zones = { 1, 2 };

        for (int z = 0; z < zones.Length; z++)
        {
            List<ShellPart> parts = InnShellLayout.BuildFor(zones[z], 5, 5, 1f);
            Check($"{labels[z]}零件数 ≥ 30", parts.Count >= 30, true);

            var names = new HashSet<string>();
            bool dup = false, colorOk = true, sizeOk = true, aboveGround = true, nearSideOk = true;
            string intruder = null;
            const float half = 2.5f;
            float nearEdge = half + InnShellLayout.Margin - 0.45f;

            for (int i = 0; i < parts.Count; i++)
            {
                ShellPart p = parts[i];
                if (!names.Add(p.name)) dup = true;
                if (p.color != "text" && !palette.Contains(p.color)) colorOk = false;
                if (p.sx <= 0f || p.sy <= 0f || p.sz <= 0f) sizeOk = false;
                if (!p.name.StartsWith("floor_") && p.y - p.sy * 0.5f < -0.012f) aboveGround = false;
                if (IsTallWall(p, half) && !IsBehind(p, nearEdge))
                {
                    nearSideOk = false;
                    intruder = p.name;
                }
            }

            Check($"{labels[z]}零件名唯一", dup, false);
            Check($"{labels[z]}配色键都在 PaletteKeys 里", colorOk, true);
            Check($"{labels[z]}没有零尺寸零件", sizeOk, true);
            Check($"{labels[z]}除地板外没有零件埋进地面", aboveGround, true);
            Check($"{labels[z]}面向相机的 -X/-Z 侧没有大面高墙" + (intruder != null ? $"（违规：{intruder}）" : ""),
                nearSideOk, true);
        }

        List<ShellPart> second = InnShellLayout.BuildFor(1, 5, 5, 1f);
        Check("二楼有走廊灯笼两盏", CountLanterns(second), 2);
        List<ShellPart> courtyard = InnShellLayout.BuildFor(2, 5, 5, 1f);
        bool hasWell = false, hasHearth = false;
        foreach (ShellPart p in courtyard)
        {
            if (p.name == "well_base") hasWell = true;
            if (p.name == "shed_hearth") hasHearth = true;
        }
        Check("后院有水井", hasWell, true);
        Check("后院有灶台", hasHearth, true);
    }

    // ── 扩建后仍然成立（9×9 是上限）──────────────────────
    private static void CheckExpansion()
    {
        List<ShellPart> small = InnShellLayout.Build(5, 5, 1f);
        List<ShellPart> big = InnShellLayout.Build(9, 9, 1f);

        Check("9×9 零件数多于 5×5", big.Count > small.Count, true);

        // 墙必须跟着栅格外扩，否则扩建后家具会被墙压住
        float smallWall = FindWallEdge(small);
        float bigWall = FindWallEdge(big);
        Check("扩建后墙体外移", bigWall > smallWall + 1.5f, true);

        // 与 5×5 同一套判定：扩建到 9×9 后，近侧依然只许有台基、立柱、檐枋。
        // 注意别把院墙算进来 —— 院墙在 -X/-Z 侧，但整块都落在栅格之外（9×9 时在 -8.5），
        // 只有 1.25 米高、离屋里 4 米远，挡不住室内地面；檐枋则是细长条，也不是「墙」。
        bool stillBehind = true;
        string intruder = null;
        float nearEdge = 4.5f + InnShellLayout.Margin - 0.45f;
        foreach (ShellPart p in big)
        {
            if (!IsTallWall(p, 4.5f) || IsBehind(p, nearEdge))
            {
                continue;
            }
            stillBehind = false;
            intruder = p.name;
            break;
        }
        Check("9×9 时近侧仍无高墙" + (intruder != null ? $"（违规：{intruder}）" : ""), stillBehind, true);
    }

    private static float FindWallEdge(List<ShellPart> parts)
    {
        float edge = 0f;
        foreach (ShellPart p in parts)
        {
            if (p.name == "wall_back")
            {
                edge = p.z;
            }
        }
        return edge;
    }

    // ── 工具 ─────────────────────────────────────
    /// <summary>
    /// 「大面高墙」＝ 够高（顶部 ≥ 1.5 米）、够厚（高度 ≥ 0.8 米）、够长（≥ 1.2 米）的一整块板，
    /// 而且这块板必须**伸进栅格范围**。柱子、灯笼、檐枋（细长条）、
    /// 以及整块落在栅格之外的院墙都不算 —— 它们挡不住屋里的地面。
    /// </summary>
    private static bool IsTallWall(ShellPart p, float half)
    {
        if (p.name.StartsWith("floor_"))
        {
            return false;
        }

        float top = p.y + p.sy * 0.5f;
        if (top < 1.5f || p.sy < 0.8f || Mathf.Max(p.sx, p.sz) < 1.2f)
        {
            return false;
        }

        // 完全在栅格之外（四条边都不与 [-half, half] 相交）→ 不是「屋里的墙」
        if (p.x - p.sx * 0.5f > half || p.x + p.sx * 0.5f < -half ||
            p.z - p.sz * 0.5f > half || p.z + p.sz * 0.5f < -half)
        {
            return false;
        }

        return true;
    }

    /// <summary>零件是否整块都落在 +X/+Z 的背面区域（内表面不越过 nearEdge）。</summary>
    private static bool IsBehind(ShellPart p, float nearEdge)
    {
        return p.z - p.sz * 0.5f >= nearEdge || p.x - p.sx * 0.5f >= nearEdge;
    }

    /// <summary>线段与零件包围盒（忽略旋转）是否相交；用 3D 的 slab 判定。</summary>
    private static bool SegmentHitsBox(Vector3 a, Vector3 b, ShellPart p)
    {
        float minX = p.x - p.sx * 0.5f, maxX = p.x + p.sx * 0.5f;
        float minY = p.y - p.sy * 0.5f, maxY = p.y + p.sy * 0.5f;
        float minZ = p.z - p.sz * 0.5f, maxZ = p.z + p.sz * 0.5f;

        float t0 = 0f, t1 = 1f;
        return Slab(a.x, b.x, minX, maxX, ref t0, ref t1)
            && Slab(a.y, b.y, minY, maxY, ref t0, ref t1)
            && Slab(a.z, b.z, minZ, maxZ, ref t0, ref t1);
    }

    private static bool Slab(float start, float end, float min, float max, ref float t0, ref float t1)
    {
        float d = end - start;
        if (Mathf.Abs(d) < 1e-6f)
        {
            return start >= min && start <= max;
        }

        float tA = (min - start) / d;
        float tB = (max - start) / d;
        if (tA > tB)
        {
            float tmp = tA;
            tA = tB;
            tB = tmp;
        }

        t0 = Mathf.Max(t0, tA);
        t1 = Mathf.Min(t1, tB);
        return t0 <= t1;
    }

    private static void Check(string label, bool actual, bool expected)
    {
        if (actual == expected)
        {
            passed++;
        }
        else
        {
            failures.Add($"{label}：期望 {expected}，实际 {actual}");
        }
    }

    private static void Check(string label, int actual, int expected)
    {
        if (actual == expected)
        {
            passed++;
        }
        else
        {
            failures.Add($"{label}：期望 {expected}，实际 {actual}");
        }
    }
}
