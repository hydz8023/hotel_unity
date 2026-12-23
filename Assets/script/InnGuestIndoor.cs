using System;
using System.Collections.Generic;

/// <summary>客人进屋后去哪（v1.1 方向九）。None = 没找到落脚点，留在门口演。</summary>
public enum InnIndoorSpotKind
{
    None = 0,
    DiningSeat = 1,   // 点了菜：去空着的座位（椅子优先，其次桌子）旁边
    Bedside = 2       // 没点菜 / 座位坐满：回分到的那间房，到床边
}

/// <summary>格坐标（纯 C#，不依赖 UnityEngine.Vector2Int）。</summary>
public readonly struct InnCell
{
    public readonly int x;
    public readonly int z;

    public InnCell(int x, int z)
    {
        this.x = x;
        this.z = z;
    }
}

/// <summary>
/// 屋内落脚点：去哪（kind / key）、站哪（世界坐标 x, z）、
/// 以及第二段加的「贴上家具」信息：坐/躺的锚点（家具中心）与朝向。
/// </summary>
public readonly struct InnIndoorSpot
{
    public readonly InnIndoorSpotKind kind;
    public readonly string key;

    /// <summary>走到的落脚点（家具四邻格上的可行走点），离场时从这里起步。</summary>
    public readonly float x;
    public readonly float z;

    /// <summary>是不是椅子（只有 DiningSeat 有意义：椅子坐下、桌子站着吃）。</summary>
    public readonly bool isChair;

    /// <summary>贴上家具的锚点（家具占格矩形中心）：椅子坐上去、床上躺下去。</summary>
    public readonly float anchorX;
    public readonly float anchorZ;

    /// <summary>到位后朝向（单位向量；0,0 = 保持当前朝向）。</summary>
    public readonly float faceX;
    public readonly float faceZ;

    /// <summary>
    /// 落脚点所在分区（<see cref="InnZoneId"/>；缺省 0 = 大堂）。
    /// Phase 4：Bedside 是分到二楼的房间，客人要先走到楼梯口再传送到二楼；座位仍在大堂。
    /// </summary>
    public readonly int zone;

    public InnIndoorSpot(InnIndoorSpotKind kind, string key, float x, float z)
        : this(kind, key, x, z, false, x, z, 0f, 0f, 0)
    {
    }

    public InnIndoorSpot(
        InnIndoorSpotKind kind, string key, float x, float z,
        bool isChair, float anchorX, float anchorZ, float faceX, float faceZ, int zone = 0)
    {
        this.kind = kind;
        this.key = key;
        this.x = x;
        this.z = z;
        this.isChair = isChair;
        this.anchorX = anchorX;
        this.anchorZ = anchorZ;
        this.faceX = faceX;
        this.faceZ = faceZ;
        this.zone = zone;
    }

    public bool IsValid => kind != InnIndoorSpotKind.None;

    public bool IsUpstairs => zone == (int)InnZoneId.SecondFloor;

    public bool HasFacing => faceX * faceX + faceZ * faceZ > 0.0001f;
}

/// <summary>一张可坐的餐桌位（椅子 / 桌子）在布置里的登记，运行时由 InnDirector 从家具对象收集。</summary>
public readonly struct InnDiningSpot
{
    public readonly string key;
    public readonly int gridX;
    public readonly int gridZ;
    public readonly int sizeX;
    public readonly int sizeZ;

    public InnDiningSpot(string key, int gridX, int gridZ, int sizeX, int sizeZ)
    {
        this.key = key;
        this.gridX = gridX;
        this.gridZ = gridZ;
        this.sizeX = sizeX;
        this.sizeZ = sizeZ;
    }
}

/// <summary>
/// 客人进屋的规则层（v1.1 方向九，第一段：走到座位 / 床边）。
///
/// 口径：
/// - 接待成功（TryServeGuest）之后才进屋：点了菜去空座位，没点菜（或座位坐满）回房到床边；
/// - 站在「家具旁边一格」：家具那一格被 NavMeshObstacle 挖空，站不进去，只能停在相邻的可行走格；
/// - 纯表现：收入、房间账本、满意度在 TryServeGuest 里已经结完，走路不推迟结算、不改任何数值；
/// - 走不到（没烘 NavMesh / 路被堵 / 超时）就地开吃，与旧行为一致，不阻断日循环。
///
/// 纯 C#，无 UnityEngine 依赖，可进离线断言（Assets/Editor/InnGuestIndoorSelfTest.cs）。
/// </summary>
public static class InnGuestIndoorRules
{
    /// <summary>屋内步行速度（米/秒）。比跑堂慢一点，和门外走进来的观感接近。</summary>
    public const float WalkSpeed = 1.5f;

    /// <summary>停在离目标多远处（交给 NavMeshAgent.stoppingDistance）。</summary>
    public const float StoppingDistance = 0.35f;

    /// <summary>剩余距离落在 stoppingDistance + 这个容差内就算到了。</summary>
    public const float ArriveTolerance = 0.05f;

    /// <summary>走路时连续多少秒没挪动算卡住（家具把路挖断 / 被挤住）。</summary>
    public const float StuckSeconds = 1.6f;

    /// <summary>进屋总时长上限：就算一直在挪，绕远超过这个数也不再拖（表现不该拖住下一天）。</summary>
    public const float WalkTimeoutSeconds = 8f;

    /// <summary>两次位移检测之间隔多久（秒）。</summary>
    public const float ProgressCheckSeconds = 0.2f;

    /// <summary>位移平方阈值：0.04 世界单位以内都算没动。</summary>
    public const float MinMoveSqr = 0.0016f;

    /// <summary>从落脚点挪上家具（坐椅子 / 躺上床）和离场下家具的过渡时长（秒）。</summary>
    public const float SettleSeconds = 0.25f;

    /// <summary>门口走回点离入口格中心多少格（与等待位中心一致：entry + (-1,-1) × 0.9 格）。</summary>
    public const float DoorOffsetCells = 0.9f;

    /// <summary>剩余距离够不够近（NavMesh 的 remainingDistance 口径）。</summary>
    public static bool Arrived(float remainingDistance, float stoppingDistance)
    {
        // 1e-4 容差：0.35f + 0.05f 在 float32 里是 0.39999998，会把正好等于边界的 0.40 判成没到
        return remainingDistance <= stoppingDistance + ArriveTolerance + 1e-4f;
    }

    /// <summary>这一拍的位移算不算「在走」。</summary>
    public static bool CountsAsMove(float dx, float dz)
    {
        // 1e-6 容差：0.04f² 在 float32 里是 0.0015999999，会把正好等于阈值的位移判成没动
        return dx * dx + dz * dz >= MinMoveSqr - 1e-6f;
    }

    /// <summary>该不该放弃进屋、就地开吃：总时长超上限，或者原地不动够久。</summary>
    public static bool ShouldGiveUp(float elapsed, float noMoveSeconds)
    {
        return elapsed >= WalkTimeoutSeconds || noMoveSeconds >= StuckSeconds;
    }

    /// <summary>
    /// 到位后演什么姿态：椅子 → 坐着吃（EatSit），桌子 → 站着吃（Eat），
    /// 床边 → 躺下（Lie）；没落脚点（就地开吃）→ 站着吃。
    /// </summary>
    public static InnGuestPose ArrivalPose(InnIndoorSpot spot)
    {
        switch (spot.kind)
        {
            case InnIndoorSpotKind.Bedside:
                return InnGuestPose.Lie;
            case InnIndoorSpotKind.DiningSeat:
                return spot.isChair ? InnGuestPose.EatSit : InnGuestPose.Eat;
            default:
                return InnGuestPose.Eat;
        }
    }

    /// <summary>从 from 指向 to 的单位朝向（XZ 平面）。两点重合返回 false 且朝向清零。</summary>
    public static bool FaceDirection(
        float fromX, float fromZ, float toX, float toZ,
        out float fx, out float fz)
    {
        float dx = toX - fromX;
        float dz = toZ - fromZ;
        float len = (float)Math.Sqrt(dx * dx + dz * dz);
        if (len < 0.0001f)
        {
            fx = 0f;
            fz = 0f;
            return false;
        }

        fx = dx / len;
        fz = dz / len;
        return true;
    }

    /// <summary>
    /// 离场走回门口的终点：入口格中心朝门外方向退 <see cref="DoorOffsetCells"/> 格，
    /// 和等待位中心同一个点（entry + (-cell, -cell) × 0.9）。
    /// </summary>
    public static void DoorPoint(float entryX, float entryZ, float cellSize, out float x, out float z)
    {
        float cell = cellSize > 0f ? cellSize : 1f;
        x = entryX - DoorOffsetCells * cell;
        z = entryZ - DoorOffsetCells * cell;
    }

    /// <summary>
    /// 家具矩形四周「能站人」的格子（不含家具自己占的格），按到入口的曼哈顿距离从近到远排。
    /// 只留网格内的格子：网格外没有地板可走，站到门口外反而像穿墙。
    /// 同距离时按 x、再按 z 排，保证自检与运行时拿到同一个顺序。
    /// </summary>
    public static List<InnCell> SideCells(
        int gridX, int gridZ, int sizeX, int sizeZ,
        int gridWidth, int gridHeight, int entryX, int entryZ)
    {
        List<InnCell> cells = new List<InnCell>(8);
        if (sizeX < 1) sizeX = 1;
        if (sizeZ < 1) sizeZ = 1;

        int minX = gridX;
        int maxX = gridX + sizeX - 1;
        int minZ = gridZ;
        int maxZ = gridZ + sizeZ - 1;

        for (int x = minX - 1; x <= maxX + 1; x++)
        {
            for (int z = minZ - 1; z <= maxZ + 1; z++)
            {
                bool inside = x >= minX && x <= maxX && z >= minZ && z <= maxZ;
                if (inside)
                {
                    continue;
                }

                // 只取上下左右相邻（四邻域），不要对角格：对角站人像悬在角上
                int dx = x < minX ? minX - x : (x > maxX ? x - maxX : 0);
                int dz = z < minZ ? minZ - z : (z > maxZ ? z - maxZ : 0);
                if (dx + dz != 1)
                {
                    continue;
                }

                if (x < 0 || x >= gridWidth || z < 0 || z >= gridHeight)
                {
                    continue;
                }

                cells.Add(new InnCell(x, z));
            }
        }

        cells.Sort((a, b) =>
        {
            int da = Math.Abs(a.x - entryX) + Math.Abs(a.z - entryZ);
            int db = Math.Abs(b.x - entryX) + Math.Abs(b.z - entryZ);
            if (da != db)
            {
                return da.CompareTo(db);
            }

            if (a.x != b.x)
            {
                return a.x.CompareTo(b.x);
            }

            return a.z.CompareTo(b.z);
        });

        return cells;
    }
}

/// <summary>
/// 餐桌位占用账本（v1.1 方向九）：一位客人往座位走 / 坐着吃饭时，后来的客人不会站到同一把椅子上。
/// 纯 C#；客人回收时由 InnDirector.ReleaseIndoorSpot 归还。
/// </summary>
public sealed class InnSeatLedger
{
    private readonly HashSet<string> taken = new HashSet<string>();

    public int Taken => taken.Count;

    public bool IsTaken(string key)
    {
        return !string.IsNullOrEmpty(key) && taken.Contains(key);
    }

    public bool TryTake(string key)
    {
        if (string.IsNullOrEmpty(key) || taken.Contains(key))
        {
            return false;
        }

        taken.Add(key);
        return true;
    }

    public void Release(string key)
    {
        if (!string.IsNullOrEmpty(key))
        {
            taken.Remove(key);
        }
    }

    public void Reset()
    {
        taken.Clear();
    }
}
