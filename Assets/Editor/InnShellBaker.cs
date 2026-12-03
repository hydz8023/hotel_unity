using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 把 <see cref="InnShellLayout"/> 的零件表**烘焙成场景里的静态对象**，
/// 打开场景就能看见，不用按 Play。
///
/// 和 `Tools/bake_inn_shell_scene.py` 是同一件事的两条路：
/// 那个脚本不开 Unity 也能跑（CI / 改完布局先看一眼），这个菜单在编辑器里点一下就行。
/// 两边都读同一张零件表，谁跑都一样。
///
/// 用法：改完 `InnShellLayout.cs` 或 `gridSize` 后点 **Tools/客栈/烘焙客栈建筑到场景**，
/// 然后 Ctrl+S 保存场景。
/// </summary>
public static class InnShellBaker
{
    private const string HostName = "InnEnvironment";
    private const string ShellName = "Shell";
    private const int IgnoreRaycastLayer = 2;
    private const string BundledFontPath = "Fonts/NotoSansCJKsc-Regular";

    [MenuItem("Tools/客栈/烘焙客栈建筑到场景", false, 20)]
    public static void Bake()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("烘焙客栈建筑", "请先退出 Play 模式再烘焙。", "好");
            return;
        }

        InnShell shell = FindHost();
        if (shell == null)
        {
            EditorUtility.DisplayDialog("烘焙客栈建筑",
                $"场景里找不到挂着 InnShell 的 {HostName} 对象。", "好");
            return;
        }

        GridSystem grid = Object.FindObjectOfType<GridSystem>();
        if (grid == null)
        {
            EditorUtility.DisplayDialog("烘焙客栈建筑", "场景里找不到 GridSystem。", "好");
            return;
        }

        Vector2Int size = grid.gridSize;
        float cell = grid.cellSize;

        Undo.RegisterFullObjectHierarchyUndo(shell.gameObject, "烘焙客栈建筑");
        int removed = DestroyOldShell(shell.transform);

        GameObject root = new GameObject(ShellName);
        root.layer = IgnoreRaycastLayer;
        root.transform.SetParent(shell.transform, false);
        List<ShellPart> parts = InnShellLayout.Build(size.x, size.y, cell);
        Material[] palette = ReadPalette(shell);
        Mesh cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

        int cubes = 0;
        int texts = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            ShellPart part = parts[i];
            if (part.color == "text" && !string.IsNullOrEmpty(part.text))
            {
                BuildText(part, root.transform);
                texts++;
            }
            else
            {
                BuildCube(part, root.transform, cube, palette);
                cubes++;
            }
        }

        Undo.RegisterCreatedObjectUndo(root, "烘焙客栈建筑");
        int lights = AddLanternLights(parts, root.transform);

        shell.MarkBaked(size, cell);
        EditorUtility.SetDirty(shell);
        EditorSceneManager.MarkSceneDirty(shell.gameObject.scene);

        Debug.Log($"[InnShellBaker] 已烘焙 {size.x}×{size.y} 客栈建筑：清理旧对象 {removed} 个，" +
                  $"方块 {cubes}、匾额 {texts}、灯笼灯 {lights}。记得 Ctrl+S 保存场景。");
    }

    [MenuItem("Tools/客栈/校验客栈烘焙", false, 21)]
    public static void Verify()
    {
        InnShell shell = FindHost();
        if (shell == null)
        {
            Debug.LogError($"[InnShellBaker] 场景里找不到 {HostName}。");
            return;
        }

        GridSystem grid = Object.FindObjectOfType<GridSystem>();
        Transform root = shell.transform.Find(ShellName);
        if (root == null || grid == null)
        {
            Debug.LogError("[InnShellBaker] 还没烘焙过（找不到 Shell 或 GridSystem）。");
            return;
        }

        List<ShellPart> parts = InnShellLayout.Build(grid.gridSize.x, grid.gridSize.y, grid.cellSize);
        int expectLights = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i].name != null && parts[i].name.StartsWith("lantern_")
                && parts[i].name.EndsWith("_body"))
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
            Debug.Log($"[InnShellBaker] 校验通过：{actual} 个子对象，烘焙尺寸与 GridSystem 一致。");
        }
        else
        {
            Debug.LogError($"[InnShellBaker] 校验失败：子对象 {actual} 个（应为 {expect}），" +
                           $"烘焙尺寸 {shell.BakedSize} / {shell.BakedCell}，" +
                           $"当前 {grid.gridSize} / {grid.cellSize}。点「烘焙客栈建筑到场景」重烘。");
        }
    }

    // ── 装配 ─────────────────────────────────────────
    private static InnShell FindHost()
    {
        GameObject host = GameObject.Find(HostName);
        return host != null ? host.GetComponent<InnShell>() : null;
    }

    private static int DestroyOldShell(Transform host)
    {
        Transform old = host.Find(ShellName);
        if (old == null)
        {
            return 0;
        }

        int count = CountAll(old);
        Undo.DestroyObjectImmediate(old.gameObject);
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
