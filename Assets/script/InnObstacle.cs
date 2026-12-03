using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 给家具挂/更新 NavMeshObstacle（预烘焙方案里「家具挡路」的唯一实现方式）。
///
/// 关键点：size 用**未旋转**的格数，方向交给家具 root 的 Y 旋转。
/// 如果拿旋转后的 footprint 去设 size，root 转了 90° 就会在空间里再转一次，
/// 长方形的柜台/屏风会歪着挡路 —— 这类错误在 Gizmos 里几乎看不出来，只会表现为
/// 「跑堂莫名其妙绕远」。
/// </summary>
public static class InnObstacle
{
    /// <summary>挡路高度。不需要真实家具高度：只要高过 agent 的步高就会被当成墙。</summary>
    public const float ObstacleHeight = 1.6f;

    /// <summary>挂上或刷新一个 obstacle。重复调用安全（会复用已有组件）。</summary>
    public static NavMeshObstacle Attach(GameObject root, Vector2Int baseFootprint, float cellSize)
    {
        if (root == null)
        {
            return null;
        }

        NavMeshObstacle obstacle = root.GetComponent<NavMeshObstacle>();
        if (obstacle == null)
        {
            obstacle = root.AddComponent<NavMeshObstacle>();
        }

        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.carving = true;
        // 家具是「拖到位就一动不动」的静态件，用 carving + carveOnlyStationary：
        // 只在落位时挖一次洞。真正需要每帧跟的是拖拽过程，那段由 SetCarving 关掉。
        obstacle.carveOnlyStationary = true;

        float sizeX = Mathf.Max(1, baseFootprint.x) * cellSize;
        float sizeZ = Mathf.Max(1, baseFootprint.y) * cellSize;
        obstacle.size = new Vector3(sizeX, ObstacleHeight, sizeZ);
        obstacle.center = new Vector3(0f, ObstacleHeight * 0.5f, 0f);

        return obstacle;
    }

    /// <summary>
    /// 拖拽期间关掉 carve，落位后再打开。
    ///
    /// 不关的话：家具在动，carveOnlyStationary 判定它「尚未静止」不会挖洞，
    /// 洞还留在原位 —— 客人/跑堂会从家具**将要**占的位置穿过去，落地瞬间又被抬出来。
    /// </summary>
    public static void SetCarving(GameObject root, bool on)
    {
        if (root == null)
        {
            return;
        }

        NavMeshObstacle obstacle = root.GetComponent<NavMeshObstacle>();
        if (obstacle != null)
        {
            obstacle.carving = on;
        }
    }

    /// <summary>按家具预制体里的实际渲染范围兜底：拿不到 FurnitureData 时也能挡个大概。</summary>
    public static NavMeshObstacle AttachFromRenderer(GameObject root, float cellSize)
    {
        if (root == null)
        {
            return null;
        }

        Bounds bounds = new Bounds(root.transform.position, Vector3.zero);
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
        bool any = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null)
            {
                continue;
            }

            if (!any)
            {
                bounds = renderers[i].bounds;
                any = true;
            }
            else
            {
                bounds.Encapsulate(renderers[i].bounds);
            }
        }

        Vector2Int cells = any
            ? new Vector2Int(
                Mathf.Max(1, Mathf.RoundToInt(bounds.size.x / Mathf.Max(0.01f, cellSize))),
                Mathf.Max(1, Mathf.RoundToInt(bounds.size.z / Mathf.Max(0.01f, cellSize))))
            : Vector2Int.one;

        return Attach(root, cells, cellSize);
    }
}
