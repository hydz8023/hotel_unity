using System.Collections.Generic;

/// <summary>
/// 客栈建筑（台基、墙、柱、梁、檐、匾额、灯笼、酒旗、院前杂物）的**纯几何数据**。
///
/// 为什么单独拆出来：
/// - 不含任何 UnityEngine 类型，可以在编辑器外跑（`Tools/preview_inn_shell.py` 吃它导出的 JSON
///   出等距预览），不开 Unity 也能看比例；
/// - <see cref="InnShell"/> 只负责「把零件变成 GameObject」，尺寸/位置全在这里，调建筑只改这个文件；
/// - 墙要跟着栅格扩建（9×9 → 11×11）重算，所以参数是栅格尺寸，不写死坐标；
/// - 同福（style=1）走 InnShellLayoutTongfu，走同一个 BuildFor 入口。
///
/// 坐标约定与家具一致：单位米，y=0 是地面。相机在 (-X, -Z) 象限俯视（约 31°），
/// 所以 **-X 与 -Z 是玩家看到的两面**。
///
/// ⚠️ 为什么这两面不砌高墙：
/// 俯角 31° 时，高度 h 的遮挡物会盖住身后 h / tan31° ≈ 1.64h 的地面。2.3 米墙 = 挡住 3.8 米，
/// 5×5 的屋子几乎全被遮住，家具摆上去玩家看不见。所以采用「剖开式」：
/// 面向相机的两面只做 0.36 米台基 + 立柱 + 檐枋，实墙、檐口、屋顶全部放在背面（+X / +Z），
/// 那边永远在房屋之后，不遮挡地面。
///
/// ⚠️ 入口开在 (-X, -Z) 这个角上：
/// 客人出生点固定在 `entry + (-1,0,-1) × 1.2`（`InnDirector.SpawnGuest`），进屋走对角线。
/// 门开在某面墙中间的话，客人会直接从墙里穿过去 —— 寻路网是预先烘焙的，加墙不改路径。
/// 角上那根柱子也故意不立。
/// </summary>
public struct ShellPart
{
    public string name;
    public float x, y, z;        // 中心点
    public float sx, sy, sz;     // 尺寸（未旋转时的包围盒）
    public float rotX, rotY, rotZ;
    public string color;         // 配色键：Assets/Materials/Furniture/&lt;key&gt;.mat；"text" 表示文字
    public string text;          // 非空表示这一件是文字（世界空间 Canvas，不是方块）

    public ShellPart(string name, string color,
                     float x, float y, float z,
                     float sx, float sy, float sz,
                     float rotX = 0f, float rotY = 0f, float rotZ = 0f)
    {
        this.name = name;
        this.color = color;
        this.x = x;
        this.y = y;
        this.z = z;
        this.sx = sx;
        this.sy = sy;
        this.sz = sz;
        this.rotX = rotX;
        this.rotY = rotY;
        this.rotZ = rotZ;
        text = null;
    }
}

public static class InnShellLayout
{
    // ── 竖向尺寸 ──────────────────────────────────────
    public const float FloorTop = 0.025f;      // 木地板面高度，2.5cm：家具腿基本看不出被埋
    public const float PlinthHeight = 0.36f;   // 台基（正面只到膝盖以下，不挡视线）
    public const float WallThickness = 0.16f;
    public const float WallHeight = 2.30f;     // 实墙高度（只在背面）
    public const float BeamHeight = 0.22f;     // 檐枋
    public const float PostSize = 0.22f;
    public const float Margin = 0.35f;         // 墙内表面到栅格边界的余量，贴墙家具才不会插进墙里
    public const float OpenWidth = 1.70f;      // 敞门开口（沿两面墙，从角上算起）

    public const string InnName = "清风客栈";

    public static List<ShellPart> Build(int gridW, int gridH, float cellSize)
    {
        var parts = new List<ShellPart>(128);

        float halfX = gridW * cellSize * 0.5f;
        float halfZ = gridH * cellSize * 0.5f;
        float wx = halfX + Margin;             // 左右墙中线
        float wz = halfZ + Margin;             // 前后墙中线
        float t = WallThickness;
        float h = WallHeight;
        float endX = wx + t * 0.5f;
        float endZ = wz + t * 0.5f;

        float frontStartX = -wx + OpenWidth;   // 前侧（-Z）从 x 这头开始
        float leftStartZ = -wz + OpenWidth;    // 左侧（-X）从 z 这头开始

        // 合体后大堂后面就是「后院」分区（独立壳），这里不再砌 r=+4m 的外圈院墙——
        // 那圈墙的 +Z 段在 z=8.5 会直接横穿后院；院墙交由后院分区自己的壳。
        // 同屏剖层：背墙（+Z）改 1.05 m 矮墙 + 后门洞 (1,8)，让大堂视角能越过矮墙看到后院；
        // 檐口/屋面会挡住院子，也一并去掉（梁架留在柱子上当剖开的屋架）。
        AddFloor(parts, halfX, halfZ);
        AddPlinth(parts, wx, wz, endX, endZ, frontStartX, leftStartZ, t);
        AddRightWall(parts, wx, wz, endZ, t, h);
        AddLowBackWall(parts, halfX, wx, wz, endX, t, cellSize);
        AddPosts(parts, wx, wz, frontStartX, leftStartZ);
        AddBeams(parts, wx, wz);
        AddPlaque(parts, wx, wz);
        AddLanterns(parts, wx, wz);
        AddBanner(parts, wx, wz);
        AddEntrance(parts, wx, wz, frontStartX, leftStartZ);
        AddYardProps(parts, wx, wz);
        AddHallStairs(parts, gridW, gridH, cellSize);

        return parts;
    }

    /// <summary>
    /// 大堂上二楼的楼梯：占固定的 (7,1)(7,2) 两格（与 <see cref="InnStairs"/> 一致，9×9 时世界 x∈[2.5,3.5]、z∈[-3.5,-1.5]）。
    /// 10 级踏步、每级 0.32 m，从地面升到 3.2 m（二楼地面）。清风 / 同福共用。
    /// </summary>
    public static void AddHallStairs(List<ShellPart> parts, int gridW, int gridH, float cellSize)
    {
        float halfX = gridW * cellSize * 0.5f;
        float halfZ = gridH * cellSize * 0.5f;
        float cx = -halfX + (7 + 0.5f) * cellSize;
        float z0 = -halfZ + 1 * cellSize;
        float z1 = z0 + 2f * cellSize;
        float width = 0.92f * cellSize;
        const int steps = 10;
        const float rise = 0.32f;
        float run = (z1 - z0) / steps;

        for (int i = 0; i < steps; i++)
        {
            float top = (i + 1) * rise;
            float zc = z0 + (i + 0.5f) * run;
            parts.Add(new ShellPart($"stairs_{i:00}", i % 2 == 0 ? "wood_mid" : "wood_dark",
                cx, top * 0.5f, zc, width, top, run + 0.02f));
        }

        // 外侧（-X）扶手：两根立柱 + 一根斜扶手
        float sideX = cx - width * 0.5f - 0.06f;
        parts.Add(new ShellPart("stairs_post_low", "wood_dark", sideX, 0.62f, z0 + 0.06f, 0.11f, 1.24f, 0.11f));
        parts.Add(new ShellPart("stairs_post_high", "wood_dark", sideX, 1.90f, z1 - 0.10f, 0.11f, 3.80f - 0.60f, 0.11f));
        float dz = z1 - z0 - 0.10f;
        float dy = 2.90f;
        float len = (float)System.Math.Sqrt(dz * dz + dy * dy);
        float tilt = -(float)(System.Math.Atan2(dy, dz) * 180.0 / System.Math.PI);
        parts.Add(new ShellPart("stairs_rail", "wood_dark", sideX, 1.14f + dy * 0.5f, (z0 + z1) * 0.5f,
            0.09f, 0.09f, len, rotX: tilt));
    }
    // ── 院墙：把「这家客栈的院子」框出来 ──────────────────────
    //    高度只有 1.25 米（加瓦帽 1.35），离栅格 ≥ 4 米，遮挡落在院子自己身上，
    //    不会盖住屋内地面。开口和屋门一样留在 (-X,-Z) 角，石板路正好穿过去。
    public static void AddCourtyard(List<ShellPart> parts, float halfX, float halfZ)
    {
        float r = System.Math.Max(halfX, halfZ) + 4.0f;      // 院墙到中心的距离
        float t = 0.34f;
        float h = 1.25f;
        const float gate = 2.20f;                            // 角上开口

        float startX = -r + gate;
        float startZ = -r + gate;

        // -Z 侧（从开口到右端）
        float lenZ = (r + t * 0.5f) - startX;
        parts.Add(new ShellPart("yard_front", "paper_warm",
            (startX + r + t * 0.5f) * 0.5f, h * 0.5f, -r, lenZ, h, t));
        // -X 侧
        float lenX = (r + t * 0.5f) - startZ;
        parts.Add(new ShellPart("yard_left", "paper_warm",
            -r, h * 0.5f, (startZ + r + t * 0.5f) * 0.5f, t, h, lenX));
        // +Z / +X 侧整面
        float full = r * 2f + t;
        parts.Add(new ShellPart("yard_back", "paper_warm", 0f, h * 0.5f, r, full, h, t));
        parts.Add(new ShellPart("yard_right", "paper_warm", r, h * 0.5f, 0f, t, h, full));

        // 瓦帽：压一圈青瓦，白墙灰顶才像院墙
        float capY = h + 0.05f;
        parts.Add(new ShellPart("yard_cap_front", "tile",
            (startX + r + t * 0.5f) * 0.5f, capY, -r, lenZ + 0.10f, 0.10f, t + 0.12f));
        parts.Add(new ShellPart("yard_cap_left", "tile",
            -r, capY, (startZ + r + t * 0.5f) * 0.5f, t + 0.12f, 0.10f, lenX + 0.10f));
        parts.Add(new ShellPart("yard_cap_back", "tile", 0f, capY, r, full + 0.10f, 0.10f, t + 0.12f));
        parts.Add(new ShellPart("yard_cap_right", "tile", r, capY, 0f, t + 0.12f, 0.10f, full + 0.10f));

        // 门柱：开口两侧各一根，比院墙高一截，路口才立得住
        float postH = 1.95f;
        parts.Add(new ShellPart("yard_post_front", "wood_dark", startX, postH * 0.5f, -r, 0.34f, postH, 0.34f));
        parts.Add(new ShellPart("yard_post_left", "wood_dark", -r, postH * 0.5f, startZ, 0.34f, postH, 0.34f));
        parts.Add(new ShellPart("yard_post_front_cap", "tile", startX, postH + 0.06f, -r, 0.44f, 0.12f, 0.44f));
        parts.Add(new ShellPart("yard_post_left_cap", "tile", -r, postH + 0.06f, startZ, 0.44f, 0.12f, 0.44f));

        // 门枕石
        parts.Add(new ShellPart("yard_step_front", "stone", startX, 0.06f, -r + 0.30f, 0.60f, 0.12f, 0.40f));
        parts.Add(new ShellPart("yard_step_left", "stone", -r + 0.30f, 0.06f, startZ, 0.40f, 0.12f, 0.60f));
    }

    // ── 木地板：0.5 米宽的板条，深浅交替、板长错开 ────────────────
    public static void AddFloor(List<ShellPart> parts, float halfX, float halfZ)
    {
        float deckX = halfX + 0.12f;
        float deckZ = halfZ + 0.12f;
        const float plankW = 0.50f;
        const float gap = 0.015f;
        float thick = 0.05f;
        float top = FloorTop;

        int count = (int)System.Math.Ceiling((2f * deckX) / plankW);
        for (int i = 0; i < count; i++)
        {
            float x0 = -deckX + i * plankW;
            float x1 = System.Math.Min(x0 + plankW, deckX);
            float w = x1 - x0 - gap;
            if (w <= 0.02f)
            {
                continue;
            }

            float inset = (i % 3) * 0.04f;     // 手工铺出来的错缝感
            parts.Add(new ShellPart(
                $"floor_{i:00}", (i % 2 == 0) ? "wood_mid" : "wood_light",
                (x0 + x1) * 0.5f, top - thick * 0.5f, 0f,
                w, thick, deckZ * 2f - inset));
        }
    }

    // ── 台基：正/左两面到膝盖的石头矮边，把屋子「托」起来 ───────────
    public static void AddPlinth(List<ShellPart> parts, float wx, float wz,
                                  float endX, float endZ,
                                  float frontStartX, float leftStartZ, float t)
    {
        float y = PlinthHeight * 0.5f;
        float thickness = 0.22f;

        // 前侧：从敞门边到右端头（角上留口给客人进）
        float frontW = endX - frontStartX;
        parts.Add(new ShellPart("plinth_front", "stone",
            (frontStartX + endX) * 0.5f, y, -(wz + t * 0.5f) + thickness * 0.5f,
            frontW, PlinthHeight, thickness));

        // 左侧：从敞门边到里端头
        float leftW = endZ - leftStartZ;
        parts.Add(new ShellPart("plinth_left", "stone",
            -(wx + t * 0.5f) + thickness * 0.5f, y, (leftStartZ + endZ) * 0.5f,
            thickness, PlinthHeight, leftW));

        // 台基压顶：一条深色石沿，边界更清楚
        parts.Add(new ShellPart("plinth_cap_front", "stone",
            (frontStartX + endX) * 0.5f, PlinthHeight + 0.02f, -(wz + t * 0.5f) + thickness * 0.5f,
            frontW + 0.04f, 0.06f, thickness + 0.08f));
        parts.Add(new ShellPart("plinth_cap_left", "stone",
            -(wx + t * 0.5f) + thickness * 0.5f, PlinthHeight + 0.02f, (leftStartZ + endZ) * 0.5f,
            thickness + 0.08f, 0.06f, leftW + 0.04f));
    }

    // ── 背面右墙（+X）整面实墙 + 内壁腰线（合体后只剩右边一面高墙）──────────
    public static void AddRightWall(List<ShellPart> parts, float wx, float wz,
                                    float endZ, float t, float h)
    {
        float full = endZ * 2f + 0.02f;
        parts.Add(new ShellPart("wall_right", "wood_light", wx, h * 0.5f, 0f, t, h, full));

        float inX = wx - t * 0.5f - 0.015f;
        parts.Add(new ShellPart("wall_right_rail", "wood_dark", inX, 0.30f, 0f, 0.03f, 0.14f, full - 0.3f));
        for (int i = 1; i < 5; i++)
        {
            float z = -wz + i * ((wz * 2f) / 5f);
            parts.Add(new ShellPart($"wall_right_stud_{i}", "wood_dark", inX, h * 0.5f, z, 0.03f, h, 0.16f));
        }
    }

    /// <summary>
    /// 大堂背墙（+Z）矮墙 + 后门洞：高 1.05 m，与后院前墙等高，两块拼成一道矮隔墙，
    /// 同屏时能越过它看到后院。后门开在 (1,8)（与后院院门 (1,0) 世界 x 对齐）。
    /// </summary>
    public static void AddLowBackWall(List<ShellPart> parts, float halfX, float wx, float wz,
                                      float endX, float t, float cellSize)
    {
        const float lowH = 1.05f;
        float gateX0 = -halfX + 1f * cellSize;
        float gateX1 = gateX0 + cellSize;
        AddLowBackSegment(parts, "wall_back_low_l", -endX, gateX0, lowH, t, wz);
        AddLowBackSegment(parts, "wall_back_low_r", gateX1, endX, lowH, t, wz);

        float inZ = wz - t * 0.5f - 0.015f;
        float railL = (gateX0 - 0.16f) - (-endX + 0.16f);
        float railR = (endX - 0.16f) - (gateX1 + 0.16f);
        if (railL > 0.2f)
        {
            parts.Add(new ShellPart("wall_back_low_rail_l", "wood_dark",
                (-endX + 0.16f + gateX0 - 0.16f) * 0.5f, 0.30f, inZ, railL, 0.14f, 0.03f));
        }
        if (railR > 0.2f)
        {
            parts.Add(new ShellPart("wall_back_low_rail_r", "wood_dark",
                (gateX1 + 0.16f + endX - 0.16f) * 0.5f, 0.30f, inZ, railR, 0.14f, 0.03f));
        }
    }

    private static void AddLowBackSegment(List<ShellPart> parts, string name, float x0, float x1,
                                          float height, float t, float z)
    {
        float len = x1 - x0;
        if (len <= 0.02f)
        {
            return;
        }
        float mid = (x0 + x1) * 0.5f;
        parts.Add(new ShellPart(name, "wood_light", mid, height * 0.5f, z, len, height, t));
        parts.Add(new ShellPart(name + "_cap", "tile", mid, height + 0.04f, z, len + 0.04f, 0.08f, t + 0.08f));
    }

    // ── 背面实墙：+X / +Z 两面（相机在背后看不见它们挡地面）──────────
    public static void AddBackWalls(List<ShellPart> parts, float wx, float wz,
                                     float endX, float endZ, float t, float h)
    {
        float full = endZ * 2f + 0.02f;
        parts.Add(new ShellPart("wall_right", "wood_light", wx, h * 0.5f, 0f, t, h, full));
        parts.Add(new ShellPart("wall_back", "wood_light", 0f, h * 0.5f, wz, full, h, t));

        // 内侧面露在相机视野里，加几条木框让它不像一块板
        float inZ = wz - t * 0.5f - 0.015f;
        float inX = wx - t * 0.5f - 0.015f;
        parts.Add(new ShellPart("wall_back_rail_top", "wood_dark", 0f, 2.02f, inZ, full - 0.3f, 0.10f, 0.03f));
        parts.Add(new ShellPart("wall_back_rail_low", "wood_dark", 0f, 0.30f, inZ, full - 0.3f, 0.14f, 0.03f));
        for (int i = 0; i < 5; i++)
        {
            float x = -wx + 0.55f + i * ((wx * 2f - 1.1f) / 4f);
            parts.Add(new ShellPart($"wall_back_stud_{i}", "wood_dark", x, h * 0.5f, inZ, 0.16f, h, 0.03f));
        }

        parts.Add(new ShellPart("wall_right_rail", "wood_dark", inX, 0.30f, 0f, 0.03f, 0.14f, full - 0.3f));

        // 后墙挂一幅布幔：整间屋子只有木板会显得空，布色是唯一的软装
        parts.Add(new ShellPart("wall_back_rod", "wood_dark", wx * 0.45f, 2.28f, inZ - 0.03f, 1.10f, 0.06f, 0.06f));
        parts.Add(new ShellPart("wall_back_cloth", "cloth_blue", wx * 0.45f, 1.42f, inZ - 0.05f, 0.98f, 1.66f, 0.04f));
        parts.Add(new ShellPart("wall_back_cloth_hem", "paper_warm", wx * 0.45f, 0.57f, inZ - 0.055f, 0.98f, 0.14f, 0.05f));
    }

    // ── 立柱：三个角 + 敞门两侧（角上那根故意不立）＋ 柱头垫块 ────────
    public static void AddPosts(List<ShellPart> parts, float wx, float wz,
                                 float frontStartX, float leftStartZ)
    {
        float postH = WallHeight + BeamHeight;
        float p = PostSize;

        var posts = new[]
        {
            ("post_front_right", wx, -wz),
            ("post_right_back", wx, wz),
            ("post_left_back", -wx, wz),
            ("post_gate_front", frontStartX, -wz),
            ("post_gate_left", -wx, leftStartZ),
        };

        foreach (var post in posts)
        {
            parts.Add(new ShellPart(post.Item1, "wood_dark",
                post.Item2, postH * 0.5f, post.Item3, p, postH, p));
            parts.Add(new ShellPart(post.Item1 + "_cap", "wood_mid",
                post.Item2, WallHeight - 0.02f, post.Item3,
                p + 0.16f, 0.08f, p + 0.16f));
        }

    }

    // ── 檐枋：四边一圈，正面的横梁架在两根门柱上 ─────────────────
    public static void AddBeams(List<ShellPart> parts, float wx, float wz)
    {
        float beamY = WallHeight + BeamHeight * 0.5f;
        float len = (wx + 0.30f) * 2f;

        parts.Add(new ShellPart("beam_front", "wood_dark", 0f, beamY, -wz, len, BeamHeight, 0.30f));
        parts.Add(new ShellPart("beam_back", "wood_dark", 0f, beamY, wz, len, BeamHeight, 0.30f));
        parts.Add(new ShellPart("beam_left", "wood_dark", -wx, beamY, 0f, 0.30f, BeamHeight, len));
        parts.Add(new ShellPart("beam_right", "wood_dark", wx, beamY, 0f, 0.30f, BeamHeight, len));
    }

    // ── 背面出檐 + 屋面：只做 +X / +Z，正面不做（会挡住整间屋子的地面）──
    //    做法是单坡顶：内缘压在后墙墙头（2.62 米），往外斜下 14° 落到 2.34 米，
    //    坡脚用封檐板收口、内缘加屋脊 —— 三件套咬住，屋顶才不会像一片浮板。
    public static void AddBackEaves(List<ShellPart> parts, float wx, float wz)
    {
        const float slopeY = 2.62f;      // 内缘高度（檐枋顶 2.52 再抬一点，压住墙头）
        const float depth = 1.50f;       // 出檐进深
        const float tilt = 11f;
        float drop = depth * (float)System.Math.Tan(tilt * System.Math.PI / 180.0);   // 坡脚比内缘低多少

        float midZ = wz + 0.06f + depth * 0.5f;
        float midY = slopeY - drop * 0.5f;
        float len = (wx + 0.30f) * 2f + 0.30f;

        // 屋面
        parts.Add(new ShellPart("roof_back", "tile", 0f, midY, midZ, len, 0.07f, depth, rotX: tilt));
        parts.Add(new ShellPart("roof_right", "tile", midZ, midY, 0f, depth, 0.07f, len, rotZ: -tilt));

        // 屋脊：压住墙面与屋面的接缝
        float ridgeZ = wz + 0.06f;
        parts.Add(new ShellPart("ridge_back", "tile", 0f, slopeY + 0.06f, ridgeZ, len, 0.14f, 0.22f));
        parts.Add(new ShellPart("ridge_right", "tile", ridgeZ, slopeY + 0.06f, 0f, 0.22f, 0.14f, len));

        // 封檐板：坡脚的竖板，檐口靠它收边
        float edgeZ = wz + 0.06f + depth - 0.02f;
        float edgeY = slopeY - drop;
        parts.Add(new ShellPart("fascia_back", "wood_dark", 0f, edgeY - 0.06f, edgeZ, len + 0.06f, 0.26f, 0.10f));
        parts.Add(new ShellPart("fascia_right", "wood_dark", edgeZ, edgeY - 0.06f, 0f, 0.10f, 0.26f, len + 0.06f));

        // 瓦当：坡脚一排小方头，把「一片瓦」的层次做出来
        // （命名用序号而不是坐标：Hierarchy 里 `tilecap_back_-2.85` 这种没法看）
        int capIndex = 0;
        for (float x = -wx; x <= wx + 0.01f; x += 0.32f, capIndex++)
        {
            parts.Add(new ShellPart($"tilecap_back_{capIndex:00}", "tile",
                x, edgeY - 0.05f, edgeZ - 0.02f, 0.13f, 0.13f, 0.10f));
        }
        capIndex = 0;
        for (float z = -wz; z <= wz + 0.01f; z += 0.32f, capIndex++)
        {
            parts.Add(new ShellPart($"tilecap_right_{capIndex:00}", "tile",
                edgeZ - 0.02f, edgeY - 0.05f, z, 0.10f, 0.13f, 0.13f));
        }

        // 椽：贴在屋面底下，坡向外
        float rafterY = midY - 0.08f;
        const float step = 0.78f;
        int n = (int)System.Math.Floor((wx * 2f) / step);
        for (int i = 0; i <= n; i++)
        {
            float x = -wx + i * step;
            parts.Add(new ShellPart($"rafter_back_{i:00}", "wood_mid",
                x, rafterY, midZ, 0.08f, 0.10f, depth - 0.10f, rotX: tilt));
        }

        int m = (int)System.Math.Floor((wz * 2f) / step);
        for (int i = 0; i <= m; i++)
        {
            float z = -wz + i * step;
            parts.Add(new ShellPart($"rafter_right_{i:00}", "wood_mid",
                midZ, rafterY, z, depth - 0.10f, 0.10f, 0.08f, rotZ: -tilt));
        }
    }

    // ── 匾额：挂在入口门楣（正面檐枋）上，正对相机 —— 背墙改成矮墙后没处可挂 ─────
    private static void AddPlaque(List<ShellPart> parts, float wx, float wz)
    {
        float x = -wx + OpenWidth * 0.5f;
        float y = 2.12f;
        float z = -(wz + 0.20f);

        parts.Add(new ShellPart("plaque_board", "wood_dark", x, y, z, 2.10f, 0.64f, 0.07f));
        parts.Add(new ShellPart("plaque_trim_top", "metal", x, y + 0.31f, z - 0.02f, 2.16f, 0.06f, 0.09f));
        parts.Add(new ShellPart("plaque_trim_bottom", "metal", x, y - 0.31f, z - 0.02f, 2.16f, 0.06f, 0.09f));

        ShellPart text = new ShellPart("plaque_text", "text", x, y, z - 0.05f, 1.92f, 0.46f, 0.02f, rotY: 180f);
        text.text = InnName;
        parts.Add(text);
    }

    // ── 两只红灯笼：挂在敞门两侧的门柱上，正好夹住入口 ────────────────
    private static void AddLanterns(List<ShellPart> parts, float wx, float wz)
    {
        // 贴着敞门两根门柱的外侧挂：按栅格尺寸算，扩建后不会飘到墙中间
        float frontStartX = -wx + OpenWidth;
        float leftStartZ = -wz + OpenWidth;
        var spots = new[]
        {
            ("lantern_gate_front", frontStartX, -(wz + 0.26f)),
            ("lantern_gate_left", -(wx + 0.26f), leftStartZ),
        };

        foreach (var s in spots)
        {
            float x = s.Item2;
            float z = s.Item3;
            string n = s.Item1;

            parts.Add(new ShellPart(n + "_cord", "wood_dark", x, 2.20f, z, 0.03f, 0.34f, 0.03f));
            parts.Add(new ShellPart(n + "_cap_top", "metal", x, 2.01f, z, 0.34f, 0.06f, 0.34f));
            parts.Add(new ShellPart(n + "_body", "lacquer_red", x, 1.77f, z, 0.34f, 0.44f, 0.34f));
            parts.Add(new ShellPart(n + "_glow", "lantern_glow", x, 1.77f, z, 0.21f, 0.31f, 0.21f));
            parts.Add(new ShellPart(n + "_cap_bottom", "metal", x, 1.53f, z, 0.28f, 0.05f, 0.28f));
            parts.Add(new ShellPart(n + "_tassel", "lacquer_red", x, 1.38f, z, 0.06f, 0.24f, 0.06f));
        }
    }

    // ── 酒旗：门外一根杆挑一幅红布 ─────────────────────────
    public static void AddBanner(List<ShellPart> parts, float wx, float wz)
    {
        float x = -(wx + 0.85f);
        float z = -wz + 1.80f;

        parts.Add(new ShellPart("banner_pole", "wood_dark", x, 1.65f, z, 0.10f, 3.30f, 0.10f));
        parts.Add(new ShellPart("banner_arm", "wood_dark", x, 3.18f, z + 0.42f, 0.08f, 0.08f, 0.92f));
        parts.Add(new ShellPart("banner_finial", "metal", x, 3.36f, z, 0.14f, 0.14f, 0.14f));
        parts.Add(new ShellPart("banner_cloth", "cloth_red", x + 0.02f, 2.42f, z + 0.40f, 0.05f, 1.45f, 0.62f));
        parts.Add(new ShellPart("banner_hem", "paper_warm", x + 0.025f, 1.65f, z + 0.40f, 0.055f, 0.16f, 0.62f));
        parts.Add(new ShellPart("banner_top_bar", "wood_dark", x + 0.02f, 3.14f, z + 0.40f, 0.07f, 0.06f, 0.66f));
    }

    // ── 入口：门槛石 + 斜向石板路 + 门口一块石地 ───────────────
    public static void AddEntrance(List<ShellPart> parts, float wx, float wz,
                                    float frontStartX, float leftStartZ)
    {
        float y = 0.045f;

        parts.Add(new ShellPart("threshold_front", "stone",
            (frontStartX - wx) * 0.5f, y, -wz, OpenWidth - 0.1f, 0.09f, 0.42f));
        parts.Add(new ShellPart("threshold_left", "stone",
            -wx, y, (leftStartZ - wz) * 0.5f, 0.42f, 0.09f, OpenWidth - 0.1f));

        // 门口石地：铺在敞门下方，和木地板做一个材质上的分界
        parts.Add(new ShellPart("entry_pad", "stone",
            -wx + OpenWidth * 0.5f + 0.10f, 0.026f, -wz + OpenWidth * 0.5f + 0.10f,
            OpenWidth - 0.30f, 0.02f, OpenWidth - 0.30f, rotY: 45f));

        // 台阶：沿两面墙做出 L 形，把 0.36 米台基接回地面
        float gateMid = (-wx + frontStartX) * 0.5f;     // 开口中点，扩建后自动跟着走
        parts.Add(new ShellPart("step_front", "stone",
            gateMid, 0.075f, -(wz + 0.46f), 2.00f, 0.15f, 0.66f));
        parts.Add(new ShellPart("step_left", "stone",
            -(wx + 0.46f), 0.075f, gateMid, 0.66f, 0.15f, 2.00f));

        // 石板路：沿着客人走进来的那条对角线
        for (int i = 0; i < 6; i++)
        {
            float k = 0.62f + i * 0.72f;
            parts.Add(new ShellPart($"path_{i}", "stone",
                -wx - k * 0.7071f, 0.03f, -wz - k * 0.7071f,
                1.30f, 0.06f, 0.52f, rotY: 45f));
        }
    }

    // ── 院子杂物：酒坛 / 水缸 / 柴堆，全在墙外，不占可摆家具的格子 ──────
    public static void AddYardProps(List<ShellPart> parts, float wx, float wz)
    {
        parts.Add(new ShellPart("jar_a", "ceramic", -wx + 1.55f, 0.21f, -(wz + 0.62f), 0.42f, 0.42f, 0.42f));
        parts.Add(new ShellPart("jar_a_lid", "lacquer_red", -wx + 1.55f, 0.45f, -(wz + 0.62f), 0.46f, 0.06f, 0.46f));
        parts.Add(new ShellPart("jar_b", "ceramic", -wx + 2.05f, 0.18f, -(wz + 0.70f), 0.36f, 0.36f, 0.36f));
        parts.Add(new ShellPart("jar_b_lid", "lacquer_red", -wx + 2.05f, 0.38f, -(wz + 0.70f), 0.40f, 0.05f, 0.40f));

        parts.Add(new ShellPart("vat", "stone", -(wx + 0.78f), 0.30f, 0.55f, 0.72f, 0.60f, 0.72f));
        parts.Add(new ShellPart("vat_rim", "stone", -(wx + 0.78f), 0.61f, 0.55f, 0.80f, 0.06f, 0.80f));

        parts.Add(new ShellPart("log_a", "wood_dark", -(wx + 0.70f), 0.11f, -wz + 0.75f, 0.20f, 0.20f, 0.62f));
        parts.Add(new ShellPart("log_b", "wood_dark", -(wx + 0.70f), 0.11f, -wz + 1.40f, 0.20f, 0.20f, 0.62f));
        parts.Add(new ShellPart("log_c", "wood_dark", -(wx + 0.70f), 0.31f, -wz + 1.08f, 0.20f, 0.20f, 0.62f));
    }

    // ─────────────────────────────────────────────────────────────
    //  二楼：客房层（隔断 + 低栏杆 + 楼梯口），与大堂同一套「剖开式」：
    //  高墙只在 +X / +Z 背面，近侧 (-X,-Z) 只留矮栏杆与立柱，不挡俯视视线。
    // ─────────────────────────────────────────────────────────────
    public static List<ShellPart> BuildSecondFloor(int gridW, int gridH, float cellSize)
    {
        var parts = new List<ShellPart>(96);

        float halfX = gridW * cellSize * 0.5f;
        float halfZ = gridH * cellSize * 0.5f;
        float wx = halfX + Margin;
        float wz = halfZ + Margin;
        float t = WallThickness;
        float h = 2.10f;                 // 楼层比大堂略矮

        AddFloor(parts, halfX, halfZ);

        // 背面两面实墙（+X / +Z）
        float full = (wz + t * 0.5f) * 2f;
        parts.Add(new ShellPart("wall2_back", "wood_light", 0f, h * 0.5f, wz, full, h, t));
        parts.Add(new ShellPart("wall2_right", "wood_light", wx, h * 0.5f, 0f, t, h, full));

        // 内壁腰线
        float inZ = wz - t * 0.5f - 0.015f;
        float inX = wx - t * 0.5f - 0.015f;
        parts.Add(new ShellPart("wall2_back_rail", "wood_dark", 0f, 1.05f, inZ, full - 0.3f, 0.10f, 0.03f));
        parts.Add(new ShellPart("wall2_right_rail", "wood_dark", inX, 1.05f, 0f, 0.03f, 0.10f, full - 0.3f));

        // 近侧低栏杆（0.95 米）：-Z 与 -X 两面，到角柱前断开
        float railH = 0.95f;
        float railZ = -(wz - 0.12f);
        float railX = -(wx - 0.12f);
        float railLen = (wx - 0.30f) * 2f;
        parts.Add(new ShellPart("rail2_front", "wood_mid", 0f, railH, railZ, railLen, 0.10f, 0.10f));
        parts.Add(new ShellPart("rail2_left", "wood_mid", railX, railH, 0f, 0.10f, 0.10f, railLen));
        parts.Add(new ShellPart("rail2_front_low", "wood_mid", 0f, 0.32f, railZ, railLen, 0.06f, 0.08f));
        parts.Add(new ShellPart("rail2_left_low", "wood_mid", railX, 0.32f, 0f, 0.08f, 0.06f, railLen));
        for (int i = 0; i < 4; i++)
        {
            float tPos = -railLen * 0.5f + (i + 1) * (railLen / 5f);
            parts.Add(new ShellPart($"rail2_fb_{i}", "wood_dark", tPos, railH * 0.5f, railZ, 0.08f, railH, 0.08f));
            parts.Add(new ShellPart($"rail2_lb_{i}", "wood_dark", railX, railH * 0.5f, tPos, 0.08f, railH, 0.08f));
        }

        // 角柱
        float postH = h + 0.18f;
        float p = PostSize;
        parts.Add(new ShellPart("post2_right_front", "wood_dark", wx, postH * 0.5f, -wz, p, postH, p));
        parts.Add(new ShellPart("post2_left_back", "wood_dark", -wx, postH * 0.5f, wz, p, postH, p));
        parts.Add(new ShellPart("post2_right_back", "wood_dark", wx, postH * 0.5f, wz, p, postH, p));

        // 客房隔断：中间一道 1.1 米矮墙，把二楼分成前后两间，中间留 1 米过道
        float partH = 1.10f;
        float partZ = 0.05f;
        float gapHalf = 0.55f;
        float outer = wx - 0.35f;
        float segLen = outer - gapHalf;
        if (segLen > 0.3f)
        {
            float segX = (outer + gapHalf) * 0.5f;
            parts.Add(new ShellPart("part2_left", "wood_mid", -segX, partH * 0.5f, partZ, segLen, partH, 0.12f));
            parts.Add(new ShellPart("part2_right", "wood_mid", segX, partH * 0.5f, partZ, segLen, partH, 0.12f));
            parts.Add(new ShellPart("part2_left_cap", "wood_dark", -segX, partH + 0.04f, partZ, segLen + 0.06f, 0.08f, 0.17f));
            parts.Add(new ShellPart("part2_right_cap", "wood_dark", segX, partH + 0.04f, partZ, segLen + 0.06f, 0.08f, 0.17f));
        }

        // 楼梯口标记：贴 (7,1)(7,2) 楼梯格（与 InnStairs 一致），三级踏步 + 扶手立柱
        float stairX = -halfX + 7 * cellSize + 0.34f;
        float stairZ = -halfZ + 1 * cellSize + 0.45f;
        for (int i = 0; i < 3; i++)
        {
            float stepH = 0.10f + i * 0.10f;
            parts.Add(new ShellPart($"stair2_{i}", i % 2 == 0 ? "wood_mid" : "wood_dark",
                stairX + i * 0.34f, stepH * 0.5f, stairZ, 0.32f, stepH, 0.90f));
        }
        parts.Add(new ShellPart("stair2_post", "wood_dark", stairX - 0.20f, 0.55f, stairZ - 0.48f, 0.10f, 1.10f, 0.10f));

        // 顶部横梁：两道细梁，像木构楼板搁栅
        float beamY = h - 0.06f;
        parts.Add(new ShellPart("beam2_front", "wood_dark", 0f, beamY, -wz, full + 0.2f, 0.13f, 0.14f));
        parts.Add(new ShellPart("beam2_mid", "wood_dark", 0f, beamY, 0f, full - 0.3f, 0.10f, 0.12f));

        // 走廊灯笼（两盏，夜里二楼不黑）
        AddZoneLantern(parts, "lantern2_a", -wx + 0.55f, -wz + 1.35f);
        AddZoneLantern(parts, "lantern2_b", wx - 0.55f, -wz + 1.35f);

        return parts;
    }

    /// <summary>分区用的小灯笼：悬挂件 + 红框 + 灯芯（烘焙时按 *_body 加一盏点光）。</summary>
    public static void AddZoneLantern(List<ShellPart> parts, string prefix, float x, float z)
    {
        parts.Add(new ShellPart(prefix + "_cord", "wood_dark", x, 2.02f, z, 0.03f, 0.36f, 0.03f));
        parts.Add(new ShellPart(prefix + "_body", "lacquer_red", x, 1.62f, z, 0.30f, 0.40f, 0.30f));
        parts.Add(new ShellPart(prefix + "_glow", "lantern_glow", x, 1.62f, z, 0.19f, 0.28f, 0.19f));
        parts.Add(new ShellPart(prefix + "_cap", "metal", x, 1.84f, z, 0.34f, 0.05f, 0.34f));
        parts.Add(new ShellPart(prefix + "_tassel", "lacquer_red", x, 1.38f, z, 0.05f, 0.14f, 0.05f));
    }

    // ─────────────────────────────────────────────────────────────
    //  后院：院坝 + 靠后角的灶房棚架。院墙近侧 1.05 米、背侧 1.55 米；
    //  (-X,-Z) 角留院门。不放大块屋顶，俯视视线不被挡。
    // ─────────────────────────────────────────────────────────────
    public static List<ShellPart> BuildCourtyard(int gridW, int gridH, float cellSize)
    {
        var parts = new List<ShellPart>(96);

        float halfX = gridW * cellSize * 0.5f;
        float halfZ = gridH * cellSize * 0.5f;
        float wx = halfX + 0.30f;
        float wz = halfZ + 0.30f;
        float t = 0.28f;

        // 院坝铺地：1 米宽石板条，深浅交替
        const float slabW = 1.0f;
        const float gap = 0.02f;
        float deckX = halfX + 0.10f;
        float deckZ = halfZ + 0.10f;
        int count = (int)System.Math.Ceiling((deckX * 2f) / slabW);
        for (int i = 0; i < count; i++)
        {
            float x0 = -deckX + i * slabW;
            float x1 = System.Math.Min(x0 + slabW, deckX);
            float w = x1 - x0 - gap;
            if (w <= 0.02f)
            {
                continue;
            }

            parts.Add(new ShellPart($"floor_yard_{i:00}", i % 2 == 0 ? "stone" : "paper_warm",
                (x0 + x1) * 0.5f, 0.0f, 0f, w, 0.04f, deckZ * 2f, 0f, 0f, 0f));
        }

        // 院墙：背/右两面 1.55 米，近侧两面 1.05 米；前墙 (1,0) 留院门
        float nearH = 1.05f;
        float farH = 1.55f;

        // +Z 背面、+X 右面（高）
        float full = (wx + t * 0.5f) * 2f;
        parts.Add(new ShellPart("cyard_wall_back", "paper_warm", 0f, farH * 0.5f, wz, full, farH, t));
        parts.Add(new ShellPart("cyard_wall_right", "paper_warm", wx, farH * 0.5f, 0f, t, farH, full));
        parts.Add(new ShellPart("cyard_cap_back", "tile", 0f, farH + 0.05f, wz, full + 0.10f, 0.10f, t + 0.12f));
        parts.Add(new ShellPart("cyard_cap_right", "tile", wx, farH + 0.05f, 0f, t + 0.12f, 0.10f, full + 0.10f));

        // 合体后：-X 左面整面矮墙；-Z 前墙在格 (1,0) 开院门，与大堂后门 (1,8) 世界 x 对齐
        // （门洞都占 x -3.5 ~ -2.5）。旧版院门开在 (-X,-Z) 角上，合体后与大堂后门错位 2 米。
        float sideLen = (wz + t * 0.5f) * 2f;
        parts.Add(new ShellPart("cyard_wall_left", "paper_warm", -wx, nearH * 0.5f, 0f, t, nearH, sideLen));
        parts.Add(new ShellPart("cyard_cap_left", "tile", -wx, nearH + 0.05f, 0f, t + 0.12f, 0.10f, sideLen + 0.10f));

        float gateX0 = -halfX + cellSize;
        float gateX1 = gateX0 + cellSize;
        AddYardWallSegment(parts, "cyard_wall_front_l", -wx, gateX0, nearH, t, -wz);
        AddYardWallSegment(parts, "cyard_wall_front_r", gateX1, wx + t * 0.5f, nearH, t, -wz);

        float postH = 1.72f;
        parts.Add(new ShellPart("cyard_post_l", "wood_dark", gateX0, postH * 0.5f, -wz, 0.26f, postH, 0.30f));
        parts.Add(new ShellPart("cyard_post_r", "wood_dark", gateX1, postH * 0.5f, -wz, 0.26f, postH, 0.30f));
        parts.Add(new ShellPart("cyard_post_l_cap", "tile", gateX0, postH + 0.06f, -wz, 0.36f, 0.12f, 0.40f));
        parts.Add(new ShellPart("cyard_post_r_cap", "tile", gateX1, postH + 0.06f, -wz, 0.36f, 0.12f, 0.40f));
        parts.Add(new ShellPart("cyard_gate_lintel", "wood_dark", (gateX0 + gateX1) * 0.5f, postH - 0.10f, -wz,
            gateX1 - gateX0 + 0.34f, 0.16f, 0.34f));
        parts.Add(new ShellPart("cyard_gate_lintel_cap", "tile", (gateX0 + gateX1) * 0.5f, postH + 0.08f, -wz,
            gateX1 - gateX0 + 0.50f, 0.10f, 0.46f));

        // 灶房棚架：占 +X/+Z 角落约 2.4×2.4，靠院墙当背/右墙，只立前柱 + 顶部细梁
        float shed = 2.4f;
        float sx = wx - shed * 0.5f - 0.05f;
        float sz = wz - shed * 0.5f - 0.05f;
        float shedH = 2.05f;
        parts.Add(new ShellPart("shed_post_a", "wood_dark", sx - shed * 0.5f, shedH * 0.5f, sz - shed * 0.5f, 0.20f, shedH, 0.20f));
        parts.Add(new ShellPart("shed_post_b", "wood_dark", sx - shed * 0.5f, shedH * 0.5f, 0.10f, 0.20f, shedH, 0.20f));
        parts.Add(new ShellPart("shed_beam_x", "wood_dark", sx, shedH + 0.06f, sz - shed * 0.5f, shed + 0.30f, 0.14f, 0.16f));
        parts.Add(new ShellPart("shed_beam_z", "wood_dark", sx - shed * 0.5f, shedH + 0.06f, sz, 0.16f, 0.14f, shed + 0.30f));
        parts.Add(new ShellPart("shed_rafter_a", "wood_mid", sx, shedH + 0.16f, sz - 0.75f, shed, 0.10f, 0.12f));
        parts.Add(new ShellPart("shed_rafter_b", "wood_mid", sx, shedH + 0.16f, sz + 0.25f, shed, 0.10f, 0.12f));
        // 灶台石基 + 灶火
        parts.Add(new ShellPart("shed_hearth", "stone", sx + 0.10f, 0.20f, sz - 0.10f, 1.30f, 0.40f, 0.95f));
        parts.Add(new ShellPart("shed_hearth_fire", "ember", sx + 0.10f, 0.43f, sz - 0.10f, 0.62f, 0.06f, 0.42f));

        // 水井（院子前左角）
        float wellX = -halfX + 1.15f;
        float wellZ = -halfZ + 1.15f;
        parts.Add(new ShellPart("well_base", "stone", wellX, 0.26f, wellZ, 0.86f, 0.52f, 0.86f));
        parts.Add(new ShellPart("well_rim", "stone", wellX, 0.56f, wellZ, 0.98f, 0.10f, 0.98f));
        parts.Add(new ShellPart("well_water", "cloth_blue", wellX, 0.52f, wellZ, 0.56f, 0.04f, 0.56f));
        parts.Add(new ShellPart("well_post_a", "wood_dark", wellX - 0.42f, 0.90f, wellZ, 0.12f, 1.24f, 0.12f));
        parts.Add(new ShellPart("well_post_b", "wood_dark", wellX + 0.42f, 0.90f, wellZ, 0.12f, 1.24f, 0.12f));
        parts.Add(new ShellPart("well_bar", "wood_dark", wellX, 1.48f, wellZ, 1.06f, 0.12f, 0.14f));

        // 柴堆 / 水缸（靠左前墙，不占可摆格的中心区）
        parts.Add(new ShellPart("cyard_log_a", "wood_dark", -halfX + 0.35f, 0.13f, 0.55f, 0.26f, 0.26f, 0.90f));
        parts.Add(new ShellPart("cyard_log_b", "wood_dark", -halfX + 0.35f, 0.13f, 1.55f, 0.26f, 0.26f, 0.90f));
        parts.Add(new ShellPart("cyard_vat", "ceramic", halfX - 0.35f, 0.29f, -halfZ + 1.20f, 0.62f, 0.58f, 0.62f));
        parts.Add(new ShellPart("cyard_vat_rim", "stone", halfX - 0.35f, 0.60f, -halfZ + 1.20f, 0.70f, 0.06f, 0.70f));

        return parts;
    }

    private static void AddYardWallSegment(List<ShellPart> parts, string name, float x0, float x1,
                                           float height, float t, float z)
    {
        float len = x1 - x0;
        if (len <= 0.02f)
        {
            return;
        }
        float mid = (x0 + x1) * 0.5f;
        parts.Add(new ShellPart(name, "paper_warm", mid, height * 0.5f, z, len, height, t));
        parts.Add(new ShellPart(name + "_cap", "tile", mid, height + 0.05f, z, len + 0.06f, 0.10f, t + 0.12f));
    }

    // ─────────────────────────────────────────────────────────────
    //  分区入口：zoneIndex 与 InnZoneId 枚举同值（0 大堂 / 1 二楼 / 2 后院）。
    //  预制体烘焙、运行时扩建、自检三处都走这里，避免各写一份 switch。
    // ─────────────────────────────────────────────────────────────
    public static List<ShellPart> BuildFor(int zoneIndex, int gridW, int gridH, float cellSize)
    {
        switch (zoneIndex)
        {
            case 1: return BuildSecondFloor(gridW, gridH, cellSize);
            case 2: return BuildCourtyard(gridW, gridH, cellSize);
            default: return Build(gridW, gridH, cellSize);
        }
    }

    /// <summary>风格号：0 清风（Default）/ 1 同福（Tongfu）。</summary>
    public const int StyleDefault = 0;
    public const int StyleTongfu = 1;

    /// <summary>
    /// 按「风格 + 分区」取零件表。烘焙器、运行时重建、自检、Dump 工具都走这里；
    /// 同福（1）走 <see cref="InnShellLayoutTongfu"/>，其余走清风这套。
    /// </summary>
    public static List<ShellPart> BuildFor(int style, int zoneIndex, int gridW, int gridH, float cellSize)
    {
        if (style == StyleTongfu)
        {
            return InnShellLayoutTongfu.BuildFor(zoneIndex, gridW, gridH, cellSize);
        }

        return BuildFor(zoneIndex, gridW, gridH, cellSize);
    }

    /// <summary>灯笼本体（红框）：烘焙时按它挂一盏点光。分区灯笼叫 lantern2_a_body，前缀不是 "lantern_"，按包含判定。</summary>
    public static bool IsLanternBody(string partName)
    {
        return partName != null && partName.EndsWith("_body") && partName.Contains("lantern");
    }
}
