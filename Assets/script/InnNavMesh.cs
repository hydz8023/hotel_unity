using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 把编辑期烘焙好的 NavMesh 数据装进运行时。
///
/// 为什么是预烘焙而不是运行时烘焙：这个工程的地面永远不变（5×5 起、最多扩到 9×9，
/// 都是固定格），会动的只有家具。为「地面」付每次拖家具都重烘的代价没有收益，
/// 而家具用 NavMeshObstacle 挖洞是局部的、几乎零成本。详见 doc/nav-and-staff.md。
///
/// 烘焙数据缺失时**不能报错中断**：跑堂会退化成直线移动，游戏仍可玩。
/// 否则玩家（或同事）漏跑一次烘焙工具，整个 demo 就起不来。
///
/// Phase 4：二楼单独烘一份 <c>Resources/InnNavMesh_SecondFloor.asset</c>（整张面抬高到 3.2 米），
/// 和大堂是两张互不相连的 NavMesh 数据 —— 上下楼靠 Guest 在楼梯口换 y 传送，不靠寻路跨层。
/// 二楼资产缺失时客人上楼退化为「直接落到床边」，不影响大堂与结算。
/// </summary>
public static class InnNavMesh
{
    /// <summary>大堂烘焙产物固定放这个路径，Assets/Editor/InnNavMeshBaker.cs 也写这里。</summary>
    public const string ResourcePath = "InnNavMesh";

    /// <summary>二楼烘焙产物路径（Phase 4 起）。</summary>
    public const string SecondFloorResourcePath = "InnNavMesh_SecondFloor";

    private static NavMeshDataInstance instance;
    private static NavMeshDataInstance secondFloorInstance;
    private static bool attempted;
    private static bool missing;
    private static bool secondAttempted;
    private static bool secondMissing;

    /// <summary>大堂 NavMesh 是否已就绪。跑堂与寻路在这之前不能碰 NavMeshAgent。</summary>
    public static bool IsReady => instance.valid;

    /// <summary>二楼 NavMesh 是否已就绪（Phase 4）。没就绪时上楼退化为直接落位。</summary>
    public static bool IsSecondFloorReady => secondFloorInstance.valid;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        TryInstall();
    }

    /// <summary>
    /// 装载烘焙数据（大堂 + 二楼，各自独立）。可重复调用（已有实例时直接返回 true，不会重复 Add）。
    /// 大堂返回 false 表示资产不存在 —— 这是可接受的降级路径，不是错误。
    /// </summary>
    public static bool TryInstall()
    {
        bool hall = TryInstallHall();
        TryInstallSecondFloor();
        return hall;
    }

    private static bool TryInstallHall()
    {
        if (instance.valid)
        {
            return true;
        }

        if (missing)
        {
            return false;
        }

        attempted = true;

        NavMeshData data = Resources.Load<NavMeshData>(ResourcePath);
        if (data == null)
        {
            missing = true;
            Debug.LogWarning(
                $"[InnNavMesh] 未找到 Resources/{ResourcePath}.asset，跑堂将退化为直线移动。" +
                "跑菜单 Tools/客栈/烘焙地面 NavMesh 生成即可。");
            return false;
        }

        // 数据里存的是烘焙时的世界坐标，不加偏移直接用
        instance = NavMesh.AddNavMeshData(data);
        Debug.Log($"[InnNavMesh] 已装载烘焙数据 {ResourcePath}"
                  + $"（覆盖 {data.sourceBounds.size.x:0.#}×{data.sourceBounds.size.z:0.#} 米）");
        return true;
    }

    /// <summary>
    /// 装载二楼烘焙数据。缺失只告警一次：上楼走「直接落到床边」的退化路径，不影响大堂和结算。
    /// </summary>
    public static bool TryInstallSecondFloor()
    {
        if (secondFloorInstance.valid)
        {
            return true;
        }

        if (secondMissing)
        {
            return false;
        }

        secondAttempted = true;

        NavMeshData data = Resources.Load<NavMeshData>(SecondFloorResourcePath);
        if (data == null)
        {
            secondMissing = true;
            Debug.LogWarning(
                $"[InnNavMesh] 未找到 Resources/{SecondFloorResourcePath}.asset，二楼客人将退化为直接落位。" +
                "跑菜单 Tools/客栈/烘焙地面 NavMesh 生成即可。");
            return false;
        }

        secondFloorInstance = NavMesh.AddNavMeshData(data);
        Debug.Log($"[InnNavMesh] 已装载二楼烘焙数据 {SecondFloorResourcePath}"
                  + $"（覆盖 {data.sourceBounds.size.x:0.#}×{data.sourceBounds.size.z:0.#} 米，"
                  + $" y 中心 {data.sourceBounds.center.y:0.##}）");
        return true;
    }

    /// <summary>退出播放/切换场景时卸掉，避免编辑器里残留上一局的数据。</summary>
    public static void Uninstall()
    {
        if (instance.valid)
        {
            instance.Remove();
        }

        if (secondFloorInstance.valid)
        {
            secondFloorInstance.Remove();
        }

        instance = default;
        secondFloorInstance = default;
        attempted = false;
        missing = false;
        secondAttempted = false;
        secondMissing = false;
    }

    /// <summary>自检用：让下一次 TryInstall 重新读一遍资产。</summary>
    public static void ResetCache()
    {
        Uninstall();
    }
}
