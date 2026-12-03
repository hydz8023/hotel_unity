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
/// </summary>
public static class InnNavMesh
{
    /// <summary>烘焙产物固定放这个路径，Assets/Editor/InnNavMeshBaker.cs 也写这里。</summary>
    public const string ResourcePath = "InnNavMesh";

    private static NavMeshDataInstance instance;
    private static bool attempted;
    private static bool missing;

    /// <summary>NavMesh 是否已就绪。跑堂与寻路在这之前不能碰 NavMeshAgent。</summary>
    public static bool IsReady => instance.valid;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        TryInstall();
    }

    /// <summary>
    /// 装载烘焙数据。可重复调用（已有实例时直接返回 true，不会重复 Add）。
    /// 返回 false 表示资产不存在 —— 这是可接受的降级路径，不是错误。
    /// </summary>
    public static bool TryInstall()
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

    /// <summary>退出播放/切换场景时卸掉，避免编辑器里残留上一局的数据。</summary>
    public static void Uninstall()
    {
        if (instance.valid)
        {
            instance.Remove();
        }

        instance = default;
        attempted = false;
        missing = false;
    }

    /// <summary>自检用：让下一次 TryInstall 重新读一遍资产。</summary>
    public static void ResetCache()
    {
        Uninstall();
    }
}
