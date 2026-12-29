using System.Collections.Generic;

/// <summary>
/// 同福客栈（`InnEnvironment_Tongfu`，style = 1）的三区壳零件表（V2：大堂 9×9 / 二楼 9×9 / 后院 5×5）。
/// 与 <see cref="InnShellLayout"/> 一样是**纯几何数据**，不引用 UnityEngine，Dump 控制台程序可直接编译。
///
/// 复刻口径（见 doc/tongfu-inn-layout.md）：
/// - 只复刻形制：角门 + 门楣「同福客栈」匾额、后门 (1,8) 红门帘 + 通向后院的矮墙门洞、楼梯 (7,1)(7,2)、
///   右墙菜单牌 / 酒架 / 关公像、二楼 5 间房位矮隔断、后院灶棚 / 井 / 磨 / 院门 (1,0)；
/// - 固定占位格必须与 <see cref="InnReservedCells"/> 一致，壳只负责长得像，拦摆放靠占位表；
/// - 仍走「剖开式」：高墙与屋面只在 +X / +Z，近侧 (-X,-Z) 只留台基、柱、矮栏杆，避免挡住俯视地面；
/// - 同屏剖层（2026-12）：大堂与后院同层相连，大堂背墙（+Z）只砌 1.05 m 矮墙 + 后门洞，
///   这样从大堂视角能越过矮墙看到后院；菜单牌/酒架移到 +X 右墙（柜台旁），后门/院门按世界 x 对齐。
/// </summary>
public static class InnShellLayoutTongfu
{
    public const string InnName = "同福客栈";

    private const float FloorTop = InnShellLayout.FloorTop;

    /// <summary>分区入口：0 大堂 / 1 二楼 / 2 后院（与 InnZoneId 同值）。</summary>
    public static List<ShellPart> BuildFor(int zoneIndex, int gridW, int gridH, float cellSize)
    {
        switch (zoneIndex)
        {
            case 1: return BuildSecondFloor(gridW, gridH, cellSize);
            case 2: return BuildCourtyard(gridW, gridH, cellSize);
            default: return BuildHall(gridW, gridH, cellSize);
        }
    }

    // ─────────────────────────────────────────────────────────────
    //  大堂 9×9：角门、门楣匾额、后门帘、菜单牌 / 酒架 / 关公像、楼梯 (7,1)(7,2)
    // ─────────────────────────────────────────────────────────────
    public static List<ShellPart> BuildHall(int gridW, int gridH, float cellSize)
    {
        var parts = new List<ShellPart>(170);

        float halfX = gridW * cellSize * 0.5f;
        float halfZ = gridH * cellSize * 0.5f;
        float wx = halfX + InnShellLayout.Margin;
        float wz = halfZ + InnShellLayout.Margin;
        float t = InnShellLayout.WallThickness;
        float h = InnShellLayout.WallHeight;
        float endX = wx + t * 0.5f;
        float endZ = wz + t * 0.5f;
        float frontStartX = -wx + InnShellLayout.OpenWidth;
        float leftStartZ = -wz + InnShellLayout.OpenWidth;

        InnShellLayout.AddFloor(parts, halfX, halfZ);
        InnShellLayout.AddPlinth(parts, wx, wz, endX, endZ, frontStartX, leftStartZ, t);
        AddRightWall(parts, wx, wz, endZ, t, h);
        AddLowBackWall(parts, halfX, wx, wz, endX, t, cellSize);
        InnShellLayout.AddPosts(parts, wx, wz, frontStartX, leftStartZ);
        InnShellLayout.AddBeams(parts, wx, wz);
        // 合体后大堂背后就是后院：檐口/屋面会挡住院子，不再砌（梁架留在柱子上当剖开的屋架）
        InnShellLayout.AddEntrance(parts, wx, wz, frontStartX, leftStartZ);
        InnShellLayout.AddYardProps(parts, wx, wz);
        InnShellLayout.AddBanner(parts, wx, wz);
        InnShellLayout.AddHallStairs(parts, gridW, gridH, cellSize);

        AddGateLanterns(parts, wx, wz, frontStartX, leftStartZ);
        AddLintelPlaque(parts, wz, frontStartX);
        AddHallLantern(parts, "lantern_hall_a", -1.60f, 2.60f);
        AddHallLantern(parts, "lantern_hall_b", 1.10f, 2.60f);

        float inZ = wz - t * 0.5f - 0.015f;
        float inX = wx - t * 0.5f - 0.015f;
        AddBackDoor(parts, inZ, halfX, cellSize);
        AddMenuBoard(parts, inX, 2.35f);
        AddWineRack(parts, inX, 4.05f);
        AddGuanGongShrine(parts, inZ, -1.40f);
        AddStairJars(parts, halfX, halfZ, cellSize);

        return parts;
    }

    /// <summary>大堂右墙（+X）整面实墙 + 内壁腰线 / 立筋。背墙不砌整面（见 AddLowBackWall）。</summary>
    private static void AddRightWall(List<ShellPart> parts, float wx, float wz, float endZ, float t, float h)
    {
        float full = endZ * 2f + 0.02f;
        parts.Add(new ShellPart("wall_right", "wood_light", wx, h * 0.5f, 0f, t, h, full));

        float inX = wx - t * 0.5f - 0.015f;
        parts.Add(new ShellPart("wall_right_rail", "wood_dark", inX, 0.30f, 0f, 0.03f, 0.14f, full - 0.3f));
        parts.Add(new ShellPart("wall_right_rail_top", "wood_dark", inX, 2.02f, 0f, 0.03f, 0.10f, full - 0.3f));
        for (int i = 1; i < 5; i++)
        {
            float z = -wz + i * ((wz * 2f) / 5f);
            parts.Add(new ShellPart($"wall_right_stud_{i}", "wood_dark", inX, h * 0.5f, z, 0.03f, h, 0.16f));
        }
    }

    /// <summary>
    /// 大堂背墙（+Z）改 1.05 m 矮墙 + 后门 (1,8) 门洞：大堂后面紧贴后院，同屏要能看穿过去。
    /// 矮墙高度与后院前墙一致（1.05 m + 瓦帽），两块拼成一道连续的矮隔墙。
    /// </summary>
    private static void AddLowBackWall(List<ShellPart> parts, float halfX, float wx, float wz,
                                       float endX, float t, float cellSize)
    {
        const float lowH = 1.05f;
        float gateX0 = -halfX + 1f * cellSize;
        float gateX1 = gateX0 + cellSize;
        AddLowBackSegment(parts, "wall_back_low_l", -endX, gateX0, lowH, t, wz);
        AddLowBackSegment(parts, "wall_back_low_r", gateX1, endX, lowH, t, wz);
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

    private static void AddGateLanterns(List<ShellPart> parts, float wx, float wz,
                                        float frontStartX, float leftStartZ)
    {
        AddHallLantern(parts, "lantern_gate_front", frontStartX + 0.30f, -(wz + 0.26f));
        AddHallLantern(parts, "lantern_gate_left", -(wx + 0.26f), leftStartZ + 0.30f);
    }

    private static void AddHallLantern(List<ShellPart> parts, string prefix, float x, float z)
    {
        parts.Add(new ShellPart(prefix + "_cord", "wood_dark", x, 2.20f, z, 0.03f, 0.34f, 0.03f));
        parts.Add(new ShellPart(prefix + "_cap_top", "metal", x, 2.01f, z, 0.34f, 0.06f, 0.34f));
        parts.Add(new ShellPart(prefix + "_body", "lacquer_red", x, 1.77f, z, 0.34f, 0.44f, 0.34f));
        parts.Add(new ShellPart(prefix + "_glow", "lantern_glow", x, 1.77f, z, 0.21f, 0.31f, 0.21f));
        parts.Add(new ShellPart(prefix + "_cap_bottom", "metal", x, 1.53f, z, 0.28f, 0.05f, 0.28f));
        parts.Add(new ShellPart(prefix + "_tassel", "lacquer_red", x, 1.38f, z, 0.06f, 0.24f, 0.06f));
    }

    /// <summary>门楣匾额：挂在前檐枋上（正对相机，rotY 180），写「同福客栈」。</summary>
    private static void AddLintelPlaque(List<ShellPart> parts, float wz, float frontStartX)
    {
        float x = frontStartX + 0.66f;
        float y = 2.12f;
        float z = -(wz + 0.20f);

        parts.Add(new ShellPart("plaque_board", "wood_dark", x, y, z, 1.86f, 0.58f, 0.08f));
        parts.Add(new ShellPart("plaque_trim_top", "metal", x, y + 0.28f, z - 0.02f, 1.94f, 0.06f, 0.10f));
        parts.Add(new ShellPart("plaque_trim_bottom", "metal", x, y - 0.28f, z - 0.02f, 1.94f, 0.06f, 0.10f));
        parts.Add(new ShellPart("plaque_trim_left", "metal", x - 0.92f, y, z - 0.02f, 0.07f, 0.56f, 0.10f));
        parts.Add(new ShellPart("plaque_trim_right", "metal", x + 0.92f, y, z - 0.02f, 0.07f, 0.56f, 0.10f));

        ShellPart text = new ShellPart("plaque_text", "text", x, y, z - 0.055f, 1.66f, 0.44f, 0.02f, rotY: 180f);
        text.text = InnName;
        parts.Add(text);
    }

    /// <summary>后门：开在背墙 (1,8) 列上，门框 + 门洞 + 红门帘；门洞直通后院院门 (1,0)（世界 x 对齐）。</summary>
    private static void AddBackDoor(List<ShellPart> parts, float inZ, float halfX, float cellSize)
    {
        float x = -halfX + 1.5f * cellSize;
        float doorW = 0.86f * cellSize;

        parts.Add(new ShellPart("backdoor_dark", "wood_dark", x, 0.98f, inZ - 0.005f, doorW, 1.92f, 0.03f));
        parts.Add(new ShellPart("backdoor_post_l", "wood_dark", x - doorW * 0.5f - 0.06f, 1.06f, inZ - 0.03f, 0.12f, 2.12f, 0.10f));
        parts.Add(new ShellPart("backdoor_post_r", "wood_dark", x + doorW * 0.5f + 0.06f, 1.06f, inZ - 0.03f, 0.12f, 2.12f, 0.10f));
        parts.Add(new ShellPart("backdoor_lintel", "wood_dark", x, 2.18f, inZ - 0.03f, doorW + 0.42f, 0.14f, 0.12f));
        parts.Add(new ShellPart("backdoor_curtain", "cloth_red", x, 1.10f, inZ - 0.075f, doorW, 1.62f, 0.04f));
        parts.Add(new ShellPart("backdoor_curtain_hem", "paper_warm", x, 0.38f, inZ - 0.08f, doorW, 0.13f, 0.045f));
        parts.Add(new ShellPart("backdoor_curtain_tie", "metal", x, 1.05f, inZ - 0.095f, doorW + 0.04f, 0.05f, 0.03f));
    }

    /// <summary>右墙菜单木牌（+X 内壁，柜台旁）：木框 + 一排纸签（不写字，避免 IP 文本扩散）。</summary>
    private static void AddMenuBoard(List<ShellPart> parts, float inX, float z)
    {
        float y = 1.58f;
        float w = 1.50f;    // 沿 Z 的宽
        float hh = 0.86f;
        parts.Add(new ShellPart("menu_board", "wood_dark", inX - 0.035f, y, z, 0.05f, hh, w));
        parts.Add(new ShellPart("menu_board_top", "wood_mid", inX - 0.045f, y + hh * 0.5f + 0.025f, z, 0.07f, 0.07f, w + 0.10f));
        parts.Add(new ShellPart("menu_board_bottom", "wood_mid", inX - 0.045f, y - hh * 0.5f - 0.025f, z, 0.07f, 0.07f, w + 0.10f));
        parts.Add(new ShellPart("menu_board_left", "wood_mid", inX - 0.045f, y, z - w * 0.5f - 0.025f, 0.07f, hh + 0.10f, 0.07f));
        parts.Add(new ShellPart("menu_board_right", "wood_mid", inX - 0.045f, y, z + w * 0.5f + 0.025f, 0.07f, hh + 0.10f, 0.07f));

        for (int col = 0; col < 4; col++)
        {
            for (int row = 0; row < 2; row++)
            {
                float sz = z - w * 0.5f + 0.22f + col * ((w - 0.44f) / 3f);
                float sy = y + 0.19f - row * 0.36f;
                parts.Add(new ShellPart($"menu_slip_{col}_{row}", "paper_warm", inX - 0.065f, sy, sz, 0.02f, 0.28f, 0.20f));
            }
        }
    }

    /// <summary>右墙酒架（+X 内壁，柜台后方）：三层搁板 + 几个酒坛。</summary>
    private static void AddWineRack(List<ShellPart> parts, float inX, float z)
    {
        float w = 1.05f;
        parts.Add(new ShellPart("winerack_post_l", "wood_dark", inX - 0.10f, 0.85f, z - w * 0.5f, 0.10f, 1.70f, 0.08f));
        parts.Add(new ShellPart("winerack_post_r", "wood_dark", inX - 0.10f, 0.85f, z + w * 0.5f, 0.10f, 1.70f, 0.08f));
        for (int i = 0; i < 3; i++)
        {
            float sy = 0.55f + i * 0.48f;
            parts.Add(new ShellPart($"winerack_shelf_{i}", "wood_mid", inX - 0.10f, sy, z, 0.24f, 0.06f, w + 0.08f));
            for (int j = 0; j < 3; j++)
            {
                float jz = z - 0.30f + j * 0.30f;
                float jarH = 0.28f - (j % 2) * 0.04f;
                parts.Add(new ShellPart($"winerack_jar_{i}_{j}", "ceramic", inX - 0.14f, sy + 0.03f + jarH * 0.5f, jz,
                    0.18f, jarH, 0.18f));
            }
        }
    }

    /// <summary>关公像：后门旁墙根的小神龛，整体高度压在 1.2 m 以下，不挡地面。</summary>
    private static void AddGuanGongShrine(List<ShellPart> parts, float inZ, float x)
    {
        float z = inZ - 0.24f;
        parts.Add(new ShellPart("shrine_pedestal", "stone", x, 0.14f, z, 0.48f, 0.28f, 0.36f));
        parts.Add(new ShellPart("shrine_table", "lacquer_red", x, 0.31f, z, 0.42f, 0.06f, 0.32f));
        parts.Add(new ShellPart("shrine_robe", "lacquer_red", x, 0.56f, z, 0.24f, 0.44f, 0.18f));
        parts.Add(new ShellPart("shrine_head", "paper_warm", x, 0.84f, z + 0.01f, 0.16f, 0.16f, 0.15f));
        parts.Add(new ShellPart("shrine_beard", "wood_dark", x, 0.72f, z + 0.10f, 0.08f, 0.16f, 0.04f));
        parts.Add(new ShellPart("shrine_blade", "metal", x + 0.16f, 0.72f, z + 0.02f, 0.04f, 0.92f, 0.04f));
        parts.Add(new ShellPart("shrine_candle", "ember", x - 0.14f, 0.37f, z + 0.06f, 0.06f, 0.08f, 0.06f));
    }

    /// <summary>梯下酒缸：贴楼梯 (7,1)(7,2) 右侧（靠 +X 墙）摆两只，不占可摆格中心区。</summary>
    private static void AddStairJars(List<ShellPart> parts, float halfX, float halfZ, float cellSize)
    {
        float cx = -halfX + (7 + 0.5f) * cellSize;
        for (int i = 0; i < 2; i++)
        {
            float x = cx + 0.50f;
            float z = -halfZ + (1.35f + i * 0.72f) * cellSize;
            parts.Add(new ShellPart($"stair_jar_{i}", "ceramic", x, 0.19f, z, 0.30f, 0.38f, 0.30f));
            parts.Add(new ShellPart($"stair_jar_{i}_lid", "lacquer_red", x, 0.40f, z, 0.34f, 0.05f, 0.34f));
        }
    }

    // ─────────────────────────────────────────────────────────────
    //  二楼 9×9：5 间房位矮隔断（1.1 m，留 1 格门洞朝走廊）+ 梯厅 + 楼梯口 + 窗纸
    //  上排 3 间 cols 0-2 / 3-5 / 6-8，rows 5-8；走廊 rows 3-4；下排 2 间 cols 0-2 / 3-5，rows 0-2；
    //  梯厅 cols 6-8，rows 0-2，含楼梯口 (7,1)(7,2)。
    // ─────────────────────────────────────────────────────────────
    public static List<ShellPart> BuildSecondFloor(int gridW, int gridH, float cellSize)
    {
        var parts = new List<ShellPart>(200);

        float halfX = gridW * cellSize * 0.5f;
        float halfZ = gridH * cellSize * 0.5f;
        float wx = halfX + InnShellLayout.Margin;
        float wz = halfZ + InnShellLayout.Margin;
        float t = InnShellLayout.WallThickness;
        float h = 2.10f;

        InnShellLayout.AddFloor(parts, halfX, halfZ);

        // 背面两面实墙（+X / +Z）
        float full = (wz + t * 0.5f) * 2f;
        parts.Add(new ShellPart("wall2_back", "wood_light", 0f, h * 0.5f, wz, full, h, t));
        parts.Add(new ShellPart("wall2_right", "wood_light", wx, h * 0.5f, 0f, t, h, full));

        float inZ = wz - t * 0.5f - 0.015f;
        float inX = wx - t * 0.5f - 0.015f;
        parts.Add(new ShellPart("wall2_back_rail", "wood_dark", 0f, 1.05f, inZ, full - 0.3f, 0.10f, 0.03f));
        parts.Add(new ShellPart("wall2_right_rail", "wood_dark", inX, 1.05f, 0f, 0.03f, 0.10f, full - 0.3f));

        // 近侧低栏杆（0.95 m）
        float railH = 0.95f;
        float railZ = -(wz - 0.12f);
        float railX = -(wx - 0.12f);
        float railLen = (wx - 0.30f) * 2f;
        parts.Add(new ShellPart("rail2_front", "wood_mid", 0f, railH, railZ, railLen, 0.10f, 0.10f));
        parts.Add(new ShellPart("rail2_left", "wood_mid", railX, railH, 0f, 0.10f, 0.10f, railLen));
        parts.Add(new ShellPart("rail2_front_low", "wood_mid", 0f, 0.32f, railZ, railLen, 0.06f, 0.08f));
        parts.Add(new ShellPart("rail2_left_low", "wood_mid", railX, 0.32f, 0f, 0.08f, 0.06f, railLen));
        for (int i = 0; i < 6; i++)
        {
            float tPos = -railLen * 0.5f + (i + 1) * (railLen / 7f);
            parts.Add(new ShellPart($"rail2_fb_{i}", "wood_dark", tPos, railH * 0.5f, railZ, 0.08f, railH, 0.08f));
            parts.Add(new ShellPart($"rail2_lb_{i}", "wood_dark", railX, railH * 0.5f, tPos, 0.08f, railH, 0.08f));
        }

        // 角柱
        float postH = h + 0.18f;
        float p = InnShellLayout.PostSize;
        parts.Add(new ShellPart("post2_right_front", "wood_dark", wx, postH * 0.5f, -wz, p, postH, p));
        parts.Add(new ShellPart("post2_left_back", "wood_dark", -wx, postH * 0.5f, wz, p, postH, p));
        parts.Add(new ShellPart("post2_right_back", "wood_dark", wx, postH * 0.5f, wz, p, postH, p));

        // 顶部两道细梁
        float beamY = h - 0.06f;
        parts.Add(new ShellPart("beam2_front", "wood_dark", 0f, beamY, -wz, full + 0.2f, 0.13f, 0.14f));
        parts.Add(new ShellPart("beam2_mid", "wood_dark", 0f, beamY, 0f, full - 0.3f, 0.10f, 0.12f));

        AddRoomPartitions(parts, halfX, halfZ, cellSize);
        AddStairwell(parts, halfX, halfZ, cellSize);
        AddSecondFloorWindows(parts, halfX, halfZ, inZ, inX, cellSize);

        // 走廊灯笼
        InnShellLayout.AddZoneLantern(parts, "lantern2_a", -halfX + 2.5f * cellSize, -halfZ + 3.5f * cellSize);
        InnShellLayout.AddZoneLantern(parts, "lantern2_b", -halfX + 6.5f * cellSize, -halfZ + 3.5f * cellSize);

        return parts;
    }

    private static void AddRoomPartitions(List<ShellPart> parts, float halfX, float halfZ, float cellSize)
    {
        const float partH = 1.08f;
        const float thick = 0.12f;
        float gap = 0.90f * cellSize;

        // 横墙（沿 X）：z = row 5（走廊与上排三间之间），门洞在每间房中线
        float zRow5 = -halfZ + 5f * cellSize;
        AddPartitionRun(parts, "part2_up", true, zRow5, -halfX, halfX, partH, thick, gap,
            new[] { -halfX + 1.5f * cellSize, -halfX + 4.5f * cellSize, -halfX + 7.5f * cellSize }, 0);

        // 横墙（沿 X）：z = row 3（下排两间与走廊之间，只到 col 6；右侧梯厅敞开）
        float zRow3 = -halfZ + 3f * cellSize;
        AddPartitionRun(parts, "part2_low", true, zRow3, -halfX, -halfX + 6f * cellSize, partH, thick, gap,
            new[] { -halfX + 1.5f * cellSize, -halfX + 4.5f * cellSize }, 0);

        // 纵墙（沿 Z）：x = col 3，下排两间之间（rows 0-2）与上排房间之间（rows 5-8）
        float xCol3 = -halfX + 3f * cellSize;
        AddPartitionRun(parts, "part2_mid_low", false, xCol3, -halfZ, zRow3, partH, thick, 0f, new float[0], 0);
        AddPartitionRun(parts, "part2_mid_up", false, xCol3, zRow5, halfZ, partH, thick, 0f, new float[0], 0);

        // 纵墙（沿 Z）：x = col 6，下排右间与梯厅之间、上排右两间之间
        float xCol6 = -halfX + 6f * cellSize;
        AddPartitionRun(parts, "part2_right_low", false, xCol6, -halfZ, zRow3, partH, thick, 0f, new float[0], 0);
        AddPartitionRun(parts, "part2_right_up", false, xCol6, zRow5, halfZ, partH, thick, 0f, new float[0], 0);
    }

    /// <summary>沿一条直线砌矮隔断，在 gapCenters 处留门洞。</summary>
    private static void AddPartitionRun(List<ShellPart> parts, string prefix, bool alongX,
        float fixedCoord, float start, float end, float height, float thickness, float gapWidth,
        float[] gapCenters, int indexStart)
    {
        var sorted = new List<float>();
        if (gapCenters != null)
        {
            for (int i = 0; i < gapCenters.Length; i++)
            {
                sorted.Add(gapCenters[i]);
            }
        }
        sorted.Sort();

        float cursor = start;
        int idx = indexStart;
        for (int i = 0; i < sorted.Count; i++)
        {
            float g0 = sorted[i] - gapWidth * 0.5f;
            float g1 = sorted[i] + gapWidth * 0.5f;
            if (g1 <= start || g0 >= end)
            {
                continue;
            }
            if (g0 > cursor + 0.05f)
            {
                AddPartitionSegment(parts, prefix, alongX, fixedCoord, cursor, g0, height, thickness, idx++);
            }
            cursor = System.Math.Max(cursor, g1);
        }
        if (end > cursor + 0.05f)
        {
            AddPartitionSegment(parts, prefix, alongX, fixedCoord, cursor, end, height, thickness, idx);
        }
    }

    private static void AddPartitionSegment(List<ShellPart> parts, string prefix, bool alongX,
        float fixedCoord, float a, float b, float height, float thickness, int index)
    {
        float len = b - a;
        float mid = (a + b) * 0.5f;
        if (alongX)
        {
            parts.Add(new ShellPart($"{prefix}_{index}", "wood_mid", mid, height * 0.5f, fixedCoord, len, height, thickness));
            parts.Add(new ShellPart($"{prefix}_{index}_cap", "wood_dark", mid, height + 0.04f, fixedCoord, len + 0.06f, 0.07f, thickness + 0.06f));
        }
        else
        {
            parts.Add(new ShellPart($"{prefix}_{index}", "wood_mid", fixedCoord, height * 0.5f, mid, thickness, height, len));
            parts.Add(new ShellPart($"{prefix}_{index}_cap", "wood_dark", fixedCoord, height + 0.04f, mid, thickness + 0.06f, 0.07f, len + 0.06f));
        }
    }

    /// <summary>二楼楼梯口：贴格 (7,1)(7,2)，深色洞口 + 左侧栏杆 + 立柱。</summary>
    private static void AddStairwell(List<ShellPart> parts, float halfX, float halfZ, float cellSize)
    {
        float x0 = -halfX + 7f * cellSize;
        float x1 = -halfX + 8f * cellSize;
        float z0 = -halfZ + 1f * cellSize;
        float z1 = -halfZ + 3f * cellSize;
        float cx = (x0 + x1) * 0.5f;
        float cz = (z0 + z1) * 0.5f;

        // 洞口：盖一层深色板，读起来就是向下的楼梯口
        parts.Add(new ShellPart("stairwell_hole", "wood_dark", cx, FloorTop + 0.008f, cz, x1 - x0, 0.012f, z1 - z0));
        parts.Add(new ShellPart("stairwell_hole_inner", "wood_mid", cx, FloorTop + 0.016f, cz + 0.55f,
            x1 - x0 - 0.16f, 0.01f, 0.24f));
        parts.Add(new ShellPart("stairwell_hole_inner2", "wood_mid", cx, FloorTop + 0.016f, cz + 0.25f,
            x1 - x0 - 0.16f, 0.01f, 0.24f));

        // -X 侧栏杆（挡人不让直接踩进楼梯口）
        float railH = 0.86f;
        parts.Add(new ShellPart("stairwell_rail", "wood_mid", x0, railH, cz, 0.08f, 0.08f, z1 - z0));
        parts.Add(new ShellPart("stairwell_rail_low", "wood_mid", x0, 0.28f, cz, 0.07f, 0.06f, z1 - z0));
        parts.Add(new ShellPart("stairwell_post_a", "wood_dark", x0, railH * 0.5f, z0, 0.09f, railH, 0.09f));
        parts.Add(new ShellPart("stairwell_post_b", "wood_dark", x0, railH * 0.5f, z1, 0.09f, railH, 0.09f));
    }

    private static void AddSecondFloorWindows(List<ShellPart> parts, float halfX, float halfZ,
                                              float inZ, float inX, float cellSize)
    {
        // 背墙（+Z）上排三间各一扇窗
        for (int i = 0; i < 3; i++)
        {
            float x = -halfX + (1.5f + i * 3f) * cellSize;
            AddWindowBack(parts, $"win2_back_{i}", x, 1.38f, inZ - 0.02f);
        }

        // 右侧墙（+X）：上排右间（掌柜房）与梯厅各一扇
        float zRoom = -halfZ + 6.5f * cellSize;
        AddWindowRight(parts, "win2_right_a", 1.38f, zRoom, inX - 0.02f);
        float zHall = -halfZ + 1.5f * cellSize;
        AddWindowRight(parts, "win2_right_b", 1.38f, zHall, inX - 0.02f);
    }

    private static void AddWindowBack(List<ShellPart> parts, string name, float x, float y, float z)
    {
        parts.Add(new ShellPart(name, "paper_warm", x, y, z, 1.04f, 0.84f, 0.03f));
        parts.Add(new ShellPart(name + "_top", "wood_dark", x, y + 0.45f, z - 0.012f, 1.16f, 0.07f, 0.06f));
        parts.Add(new ShellPart(name + "_bottom", "wood_dark", x, y - 0.45f, z - 0.012f, 1.16f, 0.07f, 0.06f));
        parts.Add(new ShellPart(name + "_left", "wood_dark", x - 0.54f, y, z - 0.012f, 0.07f, 0.84f, 0.06f));
        parts.Add(new ShellPart(name + "_right", "wood_dark", x + 0.54f, y, z - 0.012f, 0.07f, 0.84f, 0.06f));
        parts.Add(new ShellPart(name + "_mullion", "wood_dark", x, y, z - 0.016f, 0.05f, 0.84f, 0.045f));
        parts.Add(new ShellPart(name + "_bar_a", "wood_dark", x, y + 0.14f, z - 0.016f, 1.04f, 0.04f, 0.045f));
        parts.Add(new ShellPart(name + "_bar_b", "wood_dark", x, y - 0.14f, z - 0.016f, 1.04f, 0.04f, 0.045f));
    }

    private static void AddWindowRight(List<ShellPart> parts, string name, float y, float z, float x)
    {
        parts.Add(new ShellPart(name, "paper_warm", x, y, z, 0.03f, 0.84f, 1.04f));
        parts.Add(new ShellPart(name + "_top", "wood_dark", x - 0.012f, y + 0.45f, z, 0.06f, 0.07f, 1.16f));
        parts.Add(new ShellPart(name + "_bottom", "wood_dark", x - 0.012f, y - 0.45f, z, 0.06f, 0.07f, 1.16f));
        parts.Add(new ShellPart(name + "_front", "wood_dark", x - 0.012f, y, z - 0.54f, 0.06f, 0.84f, 0.07f));
        parts.Add(new ShellPart(name + "_back", "wood_dark", x - 0.012f, y, z + 0.54f, 0.06f, 0.84f, 0.07f));
        parts.Add(new ShellPart(name + "_mullion", "wood_dark", x - 0.016f, y, z, 0.045f, 0.84f, 0.05f));
        parts.Add(new ShellPart(name + "_bar_a", "wood_dark", x - 0.016f, y + 0.14f, z, 0.045f, 0.04f, 1.04f));
        parts.Add(new ShellPart(name + "_bar_b", "wood_dark", x - 0.016f, y - 0.14f, z, 0.045f, 0.04f, 1.04f));
    }

    // ─────────────────────────────────────────────────────────────
    //  后院 5×5（中心 (-2, 0, 7.87)，前墙贴大堂背墙）：灶棚 (3,3)-(4,4)、井 (4,2)、石磨 (0,4)、院门 (1,0)
    // ─────────────────────────────────────────────────────────────
    public static List<ShellPart> BuildCourtyard(int gridW, int gridH, float cellSize)
    {
        var parts = new List<ShellPart>(130);

        float halfX = gridW * cellSize * 0.5f;
        float halfZ = gridH * cellSize * 0.5f;
        float wx = halfX + 0.30f;
        float wz = halfZ + 0.30f;
        float t = 0.28f;

        // 院坝铺地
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
                (x0 + x1) * 0.5f, 0f, 0f, w, 0.04f, deckZ * 2f));
        }

        // 背 / 右两面高墙，近侧两面矮墙
        float nearH = 1.05f;
        float farH = 1.55f;
        float full = (wx + t * 0.5f) * 2f;
        parts.Add(new ShellPart("cyard_wall_back", "paper_warm", 0f, farH * 0.5f, wz, full, farH, t));
        parts.Add(new ShellPart("cyard_wall_right", "paper_warm", wx, farH * 0.5f, 0f, t, farH, full));
        parts.Add(new ShellPart("cyard_cap_back", "tile", 0f, farH + 0.05f, wz, full + 0.10f, 0.10f, t + 0.12f));
        parts.Add(new ShellPart("cyard_cap_right", "tile", wx, farH + 0.05f, 0f, t + 0.12f, 0.10f, full + 0.10f));

        // 左墙（-X）整面矮墙
        float sideLen = (wz + t * 0.5f) * 2f;
        parts.Add(new ShellPart("cyard_wall_left", "paper_warm", -wx, nearH * 0.5f, 0f, t, nearH, sideLen));
        parts.Add(new ShellPart("cyard_cap_left", "tile", -wx, nearH + 0.05f, 0f, t + 0.12f, 0.10f, sideLen + 0.10f));

        // 前墙（-Z）在格 (1,0) 处开院门（与大堂后门 (1,8) 世界 x 对齐，门洞都占 x -3.5 ~ -2.5）
        float gateX0 = -halfX + 1f * cellSize;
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
        parts.Add(new ShellPart("cyard_gate_step", "stone", (gateX0 + gateX1) * 0.5f, 0.05f, -wz - 0.24f,
            gateX1 - gateX0 - 0.06f, 0.10f, 0.44f));

        AddShed(parts, halfX, halfZ, cellSize);
        AddWell(parts, halfX, halfZ, cellSize);
        AddMill(parts, halfX, halfZ, cellSize);

        // 院外杂物：靠前墙外 / 左墙外的柴堆与水缸（不占格）
        parts.Add(new ShellPart("cyard_log_a", "wood_dark", -1.95f, 0.14f, -(wz + 0.55f), 0.90f, 0.26f, 0.26f));
        parts.Add(new ShellPart("cyard_log_b", "wood_dark", -1.95f, 0.14f, -(wz + 0.95f), 0.90f, 0.26f, 0.26f));
        parts.Add(new ShellPart("cyard_log_c", "wood_dark", -1.95f, 0.38f, -(wz + 0.75f), 0.90f, 0.26f, 0.26f));
        parts.Add(new ShellPart("cyard_vat", "ceramic", -(wx + 0.52f), 0.30f, 1.35f, 0.62f, 0.58f, 0.62f));
        parts.Add(new ShellPart("cyard_vat_rim", "stone", -(wx + 0.52f), 0.62f, 1.35f, 0.70f, 0.06f, 0.70f));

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

    /// <summary>灶棚：占格 (3,3)-(4,4)（2×2），前柱 + 顶部细梁 + 石灶台 + 灶火。</summary>
    private static void AddShed(List<ShellPart> parts, float halfX, float halfZ, float cellSize)
    {
        float x0 = -halfX + 3f * cellSize;
        float x1 = halfX;
        float z0 = -halfZ + 3f * cellSize;
        float z1 = halfZ;
        float cx = (x0 + x1) * 0.5f;
        float cz = (z0 + z1) * 0.5f;
        float w = x1 - x0;
        float d = z1 - z0;
        float shedH = 2.05f;

        float px0 = x0 + 0.16f;
        float px1 = x1 - 0.16f;
        float pz0 = z0 + 0.16f;
        parts.Add(new ShellPart("shed_post_a", "wood_dark", px0, shedH * 0.5f, pz0, 0.20f, shedH, 0.20f));
        parts.Add(new ShellPart("shed_post_b", "wood_dark", px1, shedH * 0.5f, pz0, 0.20f, shedH, 0.20f));
        parts.Add(new ShellPart("shed_beam_front", "wood_dark", cx, shedH + 0.06f, pz0, w, 0.14f, 0.16f));
        parts.Add(new ShellPart("shed_beam_left", "wood_dark", px0, shedH + 0.06f, cz, 0.16f, 0.14f, d));
        parts.Add(new ShellPart("shed_beam_right", "wood_dark", px1, shedH + 0.06f, cz, 0.16f, 0.14f, d));
        parts.Add(new ShellPart("shed_rafter_a", "wood_mid", cx, shedH + 0.17f, z0 + 0.60f, w - 0.10f, 0.10f, 0.12f));
        parts.Add(new ShellPart("shed_rafter_b", "wood_mid", cx, shedH + 0.17f, z1 - 0.45f, w - 0.10f, 0.10f, 0.12f));
        parts.Add(new ShellPart("shed_roof_edge", "tile", cx, shedH + 0.27f, pz0 - 0.06f, w + 0.12f, 0.07f, 0.34f));

        // 石灶台 + 灶火 + 大锅
        parts.Add(new ShellPart("shed_hearth", "stone", cx - 0.06f, 0.20f, cz - 0.08f, 1.34f, 0.40f, 0.94f));
        parts.Add(new ShellPart("shed_hearth_fire", "ember", cx - 0.34f, 0.43f, cz - 0.08f, 0.34f, 0.06f, 0.44f));
        parts.Add(new ShellPart("shed_wok", "metal", cx + 0.30f, 0.44f, cz - 0.08f, 0.52f, 0.10f, 0.52f));
    }

    /// <summary>水井：占格 (4,2) 一格，石基 + 井栏 + 辘轳。</summary>
    private static void AddWell(List<ShellPart> parts, float halfX, float halfZ, float cellSize)
    {
        float x = -halfX + 4.5f * cellSize;
        float z = -halfZ + 2.5f * cellSize;
        parts.Add(new ShellPart("well_base", "stone", x, 0.24f, z, 0.84f, 0.48f, 0.84f));
        parts.Add(new ShellPart("well_rim", "stone", x, 0.53f, z, 0.94f, 0.10f, 0.94f));
        parts.Add(new ShellPart("well_water", "cloth_blue", x, 0.49f, z, 0.52f, 0.04f, 0.52f));
        parts.Add(new ShellPart("well_post_a", "wood_dark", x - 0.38f, 0.86f, z, 0.11f, 1.14f, 0.11f));
        parts.Add(new ShellPart("well_post_b", "wood_dark", x + 0.38f, 0.86f, z, 0.11f, 1.14f, 0.11f));
        parts.Add(new ShellPart("well_bar", "wood_dark", x, 1.40f, z, 0.94f, 0.10f, 0.13f));
        parts.Add(new ShellPart("well_rope", "paper_warm", x, 1.16f, z, 0.04f, 0.42f, 0.04f));
    }

    /// <summary>石磨：占格 (0,4) 一格。</summary>
    private static void AddMill(List<ShellPart> parts, float halfX, float halfZ, float cellSize)
    {
        float x = -halfX + 0.5f * cellSize;
        float z = -halfZ + 4.5f * cellSize;
        parts.Add(new ShellPart("mill_base", "stone", x, 0.12f, z, 0.72f, 0.24f, 0.72f));
        parts.Add(new ShellPart("mill_stone", "stone", x, 0.35f, z, 0.52f, 0.22f, 0.52f));
        parts.Add(new ShellPart("mill_top", "stone", x, 0.50f, z, 0.56f, 0.08f, 0.56f));
        parts.Add(new ShellPart("mill_handle", "wood_dark", x + 0.34f, 0.48f, z, 0.34f, 0.08f, 0.09f));
        parts.Add(new ShellPart("mill_post", "wood_dark", x - 0.36f, 0.36f, z + 0.20f, 0.10f, 0.72f, 0.10f));
    }

    private static void Drop(List<ShellPart> parts, params string[] names)
    {
        for (int i = parts.Count - 1; i >= 0; i--)
        {
            for (int j = 0; j < names.Length; j++)
            {
                if (parts[i].name == names[j])
                {
                    parts.RemoveAt(i);
                    break;
                }
            }
        }
    }
}
