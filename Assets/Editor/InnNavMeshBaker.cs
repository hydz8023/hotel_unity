using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 预烘焙地面 NavMesh。产物固定写 Assets/Resources/InnNavMesh.asset，运行时由 InnNavMesh 装载。
///
/// **为什么不在运行时烘**：地面永远不变（5×5 起、最多扩到 9×9，都是固定格），会动的只有家具。
/// 家具用 NavMeshObstacle 挖洞是局部的；为一块不变的地面付「每次拖家具都重烘」的代价没有收益，
/// 而且 Android 上重烘会触发 tile rebuild，抖动比耗时更明显。
///
/// **为什么要烘到最大尺寸**：GridSystem.ExpandGrid 会平移 gridOrigin 并改 gridSize，
/// 地面是「向左下长」的。这里一次烘满 9×9 的外接范围，之后扩建就不需要再烘。
///
/// 只造一个 Box 作为烘焙源，不从场景收集 Renderer —— 家具不该进烘焙，
/// 它们靠 Obstacle 挖洞；把家具烘进去反而会让「拖走家具后路没了」。
/// </summary>
public static class InnNavMeshBaker
{
    private const string OutputPath = "Assets/Resources/InnNavMesh.asset";

    [MenuItem("Tools/客栈/烘焙地面 NavMesh", priority = 210)]
    public static void Bake()
    {
        GridSystem grid = Object.FindObjectOfType<GridSystem>();
        if (grid == null)
        {
            EditorUtility.DisplayDialog("烘焙失败", "场景里找不到 GridSystem，请先打开 StartScene。", "好");
            return;
        }

        InnConfig config = Resources.Load<InnConfig>("InnConfig");
        float cell = Mathf.Max(0.01f, grid.cellSize);
        Vector2Int baseSize = grid.gridSize;
        int expandTimes = config != null ? Mathf.Max(0, config.expandMaxTimes) : 0;
        int expandStep = config != null ? Mathf.Max(1, config.expandStep) : 1;

        int maxX = baseSize.x + expandTimes * expandStep;
        int maxZ = baseSize.y + expandTimes * expandStep;

        // CellToWorld 返回格心，先退回左下角
        Vector3 corner = grid.CellToWorld(Vector2Int.zero)
                         - new Vector3(0.5f * cell, 0f, 0.5f * cell);

        // 向左下多给 2 格：客人站在门口格外，跑堂要能走到他身边
        const float MarginCells = 2f;
        float minX = corner.x - MarginCells * cell;
        float minZ = corner.z - MarginCells * cell;
        float sizeX = (maxX + MarginCells) * cell;
        float sizeZ = (maxZ + MarginCells) * cell;

        Vector3 center = new Vector3(minX + sizeX * 0.5f, 0f, minZ + sizeZ * 0.5f);

        NavMeshBuildSettings settings = BuildSettings();
        var sources = new System.Collections.Generic.List<NavMeshBuildSource>
        {
            new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box,
                // 顶面落在 y=0：中心 -0.1、厚 0.2
                size = new Vector3(sizeX, 0.2f, sizeZ),
                transform = Matrix4x4.TRS(new Vector3(center.x, -0.1f, center.z), Quaternion.identity, Vector3.one),
                area = 0
            }
        };

        Bounds bounds = new Bounds(new Vector3(center.x, 0.5f, center.z), new Vector3(sizeX, 2f, sizeZ));
        NavMeshData data = NavMeshBuilder.BuildNavMeshData(
            settings, sources, bounds, Vector3.zero, Quaternion.identity);

        if (data == null)
        {
            EditorUtility.DisplayDialog("烘焙失败", "NavMeshBuilder 返回空数据，检查 agentSettings。", "好");
            return;
        }

        EnsureFolder("Assets/Resources");

        if (AssetDatabase.LoadAssetAtPath<NavMeshData>(OutputPath) != null)
        {
            AssetDatabase.DeleteAsset(OutputPath);
        }

        AssetDatabase.CreateAsset(data, OutputPath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[InnNavMeshBaker] 已烘焙 {OutputPath}：地面 {sizeX:0.#}×{sizeZ:0.#} 米"
                  + $"（基准 {baseSize.x}×{baseSize.y}，上限 {maxX}×{maxZ}，外扩 {MarginCells} 格）"
                  + $"；agent 半径 {settings.agentRadius}、高 {settings.agentHeight}");
    }

    /// <summary>
    /// 取默认 agent 设置后改写。默认半径是 0.5 米 —— 在 1 米格子、家具之间只剩 1 米缝的布局里
    /// 半径 0.5 等于「任何两件家具之间都走不过去」，跑堂会全程绕远，看起来像寻路坏了。
    /// </summary>
    private static NavMeshBuildSettings BuildSettings()
    {
        NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
        settings.agentTypeID = 0;
        settings.agentRadius = 0.26f;
        settings.agentHeight = 1.55f;
        settings.agentSlope = 45f;
        settings.agentClimb = 0.3f;
        settings.overrideVoxelSize = true;
        settings.voxelSize = 1f / 12f;   // 12 体素/米：能分辨 1 米格，又不至于烘太久
        settings.minRegionArea = 0.5f;
        return settings;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
        {
            return;
        }

        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        string leaf = System.IO.Path.GetFileName(path);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
        {
            EnsureFolder(parent);
        }

        AssetDatabase.CreateFolder(parent, leaf);
    }
}
