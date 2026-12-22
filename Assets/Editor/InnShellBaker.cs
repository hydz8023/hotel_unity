using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 把 <see cref="InnShellLayout"/> 的零件表**烘焙成环境预制体里的静态对象**
/// （`Assets/Prefabs/Environments/*.prefab`），打开预制体就能看见，不用按 Play；
/// 运行时由 <see cref="InnEnvironmentManager"/> 进入游戏后实例化。
///
/// 和 `Tools/bake_inn_shell_environment.py` 是同一件事的两条路：
/// 那个脚本不开 Unity 也能跑（CI / 改完布局先看一眼），这个菜单在编辑器里点一下就行。
/// 两边都读同一张零件表，谁跑都一样。
///
/// 用法：改完 `InnShellLayout.cs` 或 `gridSize` 后点 **Tools/客栈/烘焙客栈建筑到环境预制体**，
/// 保存预制体即可（`PrefabUtility.SaveAsPrefabAsset` 会直接落盘）。
/// </summary>
public static class InnShellBaker
{
    private const string EnvironmentsDir = "Assets/Prefabs/Environments";
    private const string ShellName = "Shell";
    private const int IgnoreRaycastLayer = 2;
    private const string BundledFontPath = "Fonts/NotoSansCJKsc-Regular";

    [MenuItem("Tools/客栈/烘焙客栈建筑到环境预制体", false, 20)]
    public static void Bake()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("烘焙客栈建筑", "请先退出 Play 模式再烘焙。", "好");
            return;
        }

        GridSystem grid = Object.FindObjectOfType<GridSystem>();
        if (grid == null)
        {
            EditorUtility.DisplayDialog("烘焙客栈建筑", "场景里找不到 GridSystem，请先打开 StartScene。", "好");
            return;
        }

        string[] paths = FindEnvironmentPrefabs();
        if (paths.Length == 0)
        {
            EditorUtility.DisplayDialog("烘焙客栈建筑",
                $"在 {EnvironmentsDir} 下找不到环境预制体。", "好");
            return;
        }

        Vector2Int size = grid.gridSize;
        float cell = grid.cellSize;
        int baked = 0;
        int failed = 0;

        for (int i = 0; i < paths.Length; i++)
        {
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]);
            if (asset == null || asset.GetComponent<InnShell>() == null)
            {
                Debug.LogWarning($"[InnShellBaker] 跳过 {paths[i]}：根节点没有挂 InnShell。");
                failed++;
                continue;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(paths[i]);
            try
            {
                InnShell shell = root.GetComponent<InnShell>();
                int removed = DestroyOldShell(shell.transform);

                GameObject shellRoot = new GameObject(ShellName);
                shellRoot.layer = IgnoreRaycastLayer;
                shellRoot.transform.SetParent(shell.transform, false);
                List<ShellPart> parts = InnShellLayout.Build(size.x, size.y, cell);
                Material[] palette = ReadPalette(shell);
                Mesh cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

                int cubes = 0;
                int texts = 0;
                for (int p = 0; p < parts.Count; p++)
                {
                    ShellPart part = parts[p];
                    if (part.color == "text" && !string.IsNullOrEmpty(part.text))
                    {
                        BuildText(part, shellRoot.transform);
                        texts++;
                    }
                    else
                    {
                        BuildCube(part, shellRoot.transform, cube, palette);
                        cubes++;
                    }
                }

                int lights = AddLanternLights(parts, shellRoot.transform);
                shell.MarkBaked(size, cell);

                PrefabUtility.SaveAsPrefabAsset(root, paths[i]);
                baked++;
                Debug.Log($"[InnShellBaker] 已烘焙 {paths[i]}（{size.x}×{size.y}）：清理旧对象 {removed} 个，" +
                          $"方块 {cubes}、匾额 {texts}、灯笼灯 {lights}。");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[InnShellBaker] 环境预制体烘焙完成：成功 {baked} 个，跳过 {failed} 个。");
    }

    [MenuItem("Tools/客栈/校验客栈烘焙", false, 21)]
    public static void Verify()
    {
        GridSystem grid = Object.FindObjectOfType<GridSystem>();
        if (grid == null)
        {
            Debug.LogError("[InnShellBaker] 场景里找不到 GridSystem，请先打开 StartScene。");
            return;
        }

        string[] paths = FindEnvironmentPrefabs();
        if (paths.Length == 0)
        {
            Debug.LogError($"[InnShellBaker] {EnvironmentsDir} 下没有环境预制体。");
            return;
        }

        bool allOk = true;
        for (int i = 0; i < paths.Length; i++)        {
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]);
            InnShell shell = asset != null ? asset.GetComponent<InnShell>() : null;
            Transform root = asset != null ? asset.transform.Find(ShellName) : null;
            if (shell == null || root == null)
            {
                Debug.LogError($"[InnShellBaker] {paths[i]} 还没烘焙过（找不到 InnShell 或 Shell）。");
                allOk = false;
                continue;
            }

            List<ShellPart> parts = InnShellLayout.Build(grid.gridSize.x, grid.gridSize.y, grid.cellSize);
            int expectLights = 0;
            for (int p = 0; p < parts.Count; p++)
            {
                if (parts[p].name != null && parts[p].name.StartsWith("lantern_")
                    && parts[p].name.EndsWith("_body"))
                {
                    expectLights++;
                }
            }

            int expect = parts.Count + expectLights;
            int actual = root.childCount;
            bool sizeOk = shell.BakedSize == grid.gridSize
                          && Mathf.Approximately(shell.BakedCell, grid.cellSize);
            bool ok = actual == expect && sizeOk;

            if (ok)
            {
                Debug.Log($"[InnShellBaker] 校验通过：{paths[i]}，{actual} 个子对象，烘焙尺寸与 GridSystem 一致。");
            }
            else
            {
                allOk = false;
                Debug.LogError($"[InnShellBaker] 校验失败：{paths[i]} 子对象 {actual} 个（应为 {expect}），" +
                               $"烘焙尺寸 {shell.BakedSize} / {shell.BakedCell}，" +
                               $"当前 {grid.gridSize} / {grid.cellSize}。点「烘焙客栈建筑到环境预制体」重烘。");
            }
        }

        if (allOk)
        {
            Debug.Log($"[InnShellBaker] 校验通过：{paths.Length} 个环境预制体均与 GridSystem 一致。");
        }
    }

    // ── 装配 ─────────────────────────────────────────
    private static string[] FindEnvironmentPrefabs()
    {
        if (!AssetDatabase.IsValidFolder(EnvironmentsDir))
        {
            return new string[0];
        }

        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { EnvironmentsDir });
        List<string> paths = new List<string>(guids.Length);
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (!string.IsNullOrEmpty(path) && !paths.Contains(path))
            {
                paths.Add(path);
            }
        }

        paths.Sort(System.StringComparer.Ordinal);
        return paths.ToArray();
    }

    private static int DestroyOldShell(Transform host)
    {
        Transform old = host.Find(ShellName);
        if (old == null)
        {
            return 0;
        }

        int count = CountAll(old);
        Object.DestroyImmediate(old.gameObject);
        return count;
    }

    private static int CountAll(Transform root)
    {
        int total = 1;
        for (int i = 0; i < root.childCount; i++)
        {
            total += CountAll(root.GetChild(i));
        }
        return total;
    }

    private static void BuildCube(ShellPart part, Transform parent, Mesh cube, Material[] palette)
    {
        GameObject go = new GameObject(part.name);
        go.layer = IgnoreRaycastLayer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(part.x, part.y, part.z);
        go.transform.localRotation = Quaternion.Euler(part.rotX, part.rotY, part.rotZ);
        go.transform.localScale = new Vector3(part.sx, part.sy, part.sz);

        MeshFilter filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = cube;

        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = ResolveMaterial(palette, part.color);
        renderer.shadowCastingMode = part.name.StartsWith("floor_")
            ? UnityEngine.Rendering.ShadowCastingMode.Off
            : UnityEngine.Rendering.ShadowCastingMode.On;
    }

    private static void BuildText(ShellPart part, Transform parent)
    {
        GameObject go = new GameObject(part.name, typeof(RectTransform));
        go.layer = IgnoreRaycastLayer;
        go.transform.SetParent(parent, false);

        const float pixelsWide = 420f;
        const float pixelsHigh = 120f;

        RectTransform rect = (RectTransform)go.transform;
        rect.sizeDelta = new Vector2(pixelsWide, pixelsHigh);
        rect.localScale = Vector3.one * (part.sx / pixelsWide);
        rect.localPosition = new Vector3(part.x, part.y, part.z);
        rect.localRotation = Quaternion.Euler(part.rotX, part.rotY, part.rotZ);

        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 30;

        GameObject textGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
        textGo.layer = IgnoreRaycastLayer;
        textGo.transform.SetParent(go.transform, false);

        RectTransform textRect = (RectTransform)textGo.transform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;

        Text text = textGo.GetComponent<Text>();
        text.font = Resources.Load<Font>(BundledFontPath);
        if (text.font == null)
        {
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        text.text = part.text;
        text.fontSize = 62;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = new Color(0.93f, 0.79f, 0.44f);
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.supportRichText = false;
        text.raycastTarget = false;
    }

    private static int AddLanternLights(List<ShellPart> parts, Transform parent)
    {
        int count = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            ShellPart part = parts[i];
            if (part.name == null || !part.name.StartsWith("lantern_") || !part.name.EndsWith("_body"))
            {
                continue;
            }

            GameObject lightGo = new GameObject(part.name + "_light");
            lightGo.layer = IgnoreRaycastLayer;
            lightGo.transform.SetParent(parent, false);
            lightGo.transform.localPosition = new Vector3(part.x, part.y, part.z);

            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.72f, 0.42f);
            light.range = 4.5f;
            light.intensity = 1.4f;
            light.shadows = LightShadows.None;
            count++;
        }
        return count;
    }

    private static Material[] ReadPalette(InnShell shell)
    {
        SerializedObject serialized = new SerializedObject(shell);
        SerializedProperty prop = serialized.FindProperty("palette");
        Material[] result = new Material[InnShell.PaletteKeys.Length];

        for (int i = 0; i < result.Length; i++)
        {
            if (prop != null && i < prop.arraySize)
            {
                result[i] = prop.GetArrayElementAtIndex(i).objectReferenceValue as Material;
            }
        }

        for (int i = 0; i < result.Length; i++)
        {
            if (result[i] == null)
            {
                Debug.LogWarning($"[InnShellBaker] 调色板第 {i} 项（{InnShell.PaletteKeys[i]}）没连线，该配色会变成洋红。");
            }
        }

        return result;
    }

    private static Material ResolveMaterial(Material[] palette, string key)
    {
        int index = System.Array.IndexOf(InnShell.PaletteKeys, key);
        if (index < 0 || index >= palette.Length)
        {
            Debug.LogWarning($"[InnShellBaker] 未知配色 {key}");
            return null;
        }
        return palette[index];
    }
}
