using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 把 <see cref="InnShellLayout"/> 的零件表搭成客栈建筑（墙、柱、檐、屋顶、匾额、灯笼、院前杂物）。
///
/// 建筑本身**静态烘焙在环境预制体里**（`Assets/Prefabs/Environments/InnEnvironment_Default.prefab`
/// 的 `Shell` 下那一百多个方块，由 <c>Tools/bake_inn_shell_environment.py</c> 或菜单
/// **Tools/客栈/烘焙客栈建筑到环境预制体** 写入），运行时由 <see cref="InnEnvironmentManager"/>
/// 进入游戏后实例化。本组件平时什么都不做，
/// 只有在**栅格扩建**（gridSize 与 <see cref="bakedSize"/> 不一致）时才清掉旧建筑重搭一遍 ——
/// 静态摆好的墙没法跟着 9×9 → 11×11 自己外扩，这一步必须留。
///
/// 约定：
/// - 所有零件**不挂 Collider**：选家具的射线按 `furnitureLayer` 过滤，多一层碰撞体只会添乱；
/// - 全部放 `Ignore Raycast` 层，UI 点击也不会误命中；
/// - 材质从 Inspector 的 palette 取（顺序见 <see cref="PaletteKeys"/>），缺哪个就用配色表兜一个，
///   这样只把脚本挂上去、不连线也能看，连了线就是家具同款材质。
/// </summary>
public class InnShell : MonoBehaviour
{
    [Header("依赖")]
    [SerializeField] private GridSystem gridSystem;

    [Header("材质（顺序必须与 PaletteKeys 一致；留空则按配色表现建）")]
    [SerializeField] private Material[] palette;

    [Header("外观")]
    [SerializeField] private bool castShadows = true;
    [SerializeField] private bool lanternLights = true;

    [Header("分区（0 大堂 / 1 二楼 / 2 后院，与 InnZoneId 同值）")]
    [SerializeField] private int zoneIndex;

    [Header("风格（0 清风 Default / 1 同福 Tongfu，与 InnEnvironmentCatalog.Entry.style 一致）")]
    [SerializeField] private int layoutStyle;

    [Header("预制体烘焙（由烘焙工具写入，不要手改）")]
    [Tooltip("预制体里已经摆好的建筑对应的栅格尺寸；与 GridSystem 一致时启动不重建。")]
    [SerializeField] private Vector2Int bakedSize;
    [SerializeField] private float bakedCell = 1f;

    /// <summary>palette 数组的下标含义，和 Assets/Data/FurnitureShapes.json 的配色键一致。</summary>
    public static readonly string[] PaletteKeys =
    {
        "wood_dark", "wood_mid", "wood_light", "stone", "cloth_red", "cloth_blue",
        "lacquer_red", "ceramic", "metal", "paper_warm", "ember", "lantern_glow", "tile",
    };

    private static readonly Color[] PaletteColors =
    {
        new Color(0.32f, 0.21f, 0.13f), new Color(0.55f, 0.37f, 0.24f), new Color(0.72f, 0.54f, 0.35f),
        new Color(0.40f, 0.38f, 0.35f), new Color(0.60f, 0.24f, 0.22f), new Color(0.26f, 0.32f, 0.42f),
        new Color(0.55f, 0.16f, 0.14f), new Color(0.88f, 0.85f, 0.78f), new Color(0.42f, 0.44f, 0.47f),
        new Color(0.94f, 0.86f, 0.66f), new Color(0.95f, 0.45f, 0.12f), new Color(0.98f, 0.80f, 0.45f),
    };

    private const int IgnoreRaycastLayer = 2;
    private const string ShellRootName = "Shell";
    private const string BundledFontPath = "Fonts/NotoSansCJKsc-Regular";

    private readonly List<GameObject> spawned = new List<GameObject>();
    private Transform shellRoot;
    private Vector2Int builtSize = new Vector2Int(-1, -1);
    private float builtCell = -1f;
    private static Mesh cubeMesh;

    /// <summary>
    /// 由 <see cref="InnEnvironmentManager"/> 在实例化环境预制体后注入场景里的 GridSystem。
    /// 预制体不能序列化场景对象引用（存盘会丢），所以 `gridSystem` 在预制体里是空的，必须从外部绑定。
    /// </summary>
    public void BindGrid(GridSystem grid)
    {
        gridSystem = grid;
    }

    /// <summary>本组件负责哪个分区（0 大堂 / 1 二楼 / 2 后院）。预制体内已烘好，运行时不需要再改。</summary>
    public int ZoneIndex
    {
        get { return zoneIndex; }
    }

    /// <summary>烘焙 / 建分区壳时写入分区编号。</summary>
    public void SetZone(int index)
    {
        zoneIndex = index;
    }

    /// <summary>本组件用哪套零件表：0 清风（InnShellLayout）/ 1 同福（InnShellLayoutTongfu）。</summary>
    public int LayoutStyle
    {
        get { return layoutStyle; }
    }

    /// <summary>烘焙器写入风格号。</summary>
    public void SetLayoutStyle(int style)
    {
        layoutStyle = style;
    }

    private void Start()
    {
        if (gridSystem == null)
        {
            gridSystem = InnZoneManager.ResolveHallGrid();
        }

        // 预制体里已经烘好了同尺寸的建筑：什么都不用做
        // （`Shell` 万一被手动删了，这里也要能落回重建，不然整座建筑消失）
        Transform bakedRoot = transform.Find(ShellRootName);
        if (bakedRoot != null
            && gridSystem != null
            && bakedSize == gridSystem.gridSize
            && Mathf.Approximately(bakedCell, gridSystem.cellSize))
        {
            builtSize = bakedSize;
            builtCell = bakedCell;
            shellRoot = bakedRoot;
            return;
        }

        Rebuild();
    }

    private void Update()
    {
        // 扩建只改 gridSize，比较一次 int2 + float，代价可以忽略
        if (gridSystem == null)
        {
            return;
        }

        if (gridSystem.gridSize != builtSize || !Mathf.Approximately(gridSystem.cellSize, builtCell))
        {
            Rebuild();
        }
    }

    /// <summary>
    /// 按当前栅格尺寸重搭整座建筑。平时不调用（建筑已静态烘焙在场景里）；
    /// 格子变大/变小时由 Update 触发，也用于手动修复。
    /// </summary>
    public void Rebuild()
    {
        Clear();

        if (gridSystem == null)
        {
            gridSystem = InnZoneManager.ResolveHallGrid();
        }
        if (gridSystem == null)
        {
            Debug.LogWarning("[InnShell] 找不到 GridSystem，客栈建筑不生成。");
            return;
        }

        builtSize = gridSystem.gridSize;
        builtCell = gridSystem.cellSize;
        shellRoot = EnsureRoot();

        List<ShellPart> parts = InnShellLayout.BuildFor(layoutStyle, zoneIndex, builtSize.x, builtSize.y, builtCell);
        Material[] materials = ResolvePalette();

        for (int i = 0; i < parts.Count; i++)
        {
            ShellPart part = parts[i];
            if (part.color == "text" && !string.IsNullOrEmpty(part.text))
            {
                spawned.Add(BuildText(part));
            }
            else
            {
                spawned.Add(BuildCube(part, materials));
            }
        }

        if (lanternLights)
        {
            AddLanternLights(parts);
        }
    }

    private void OnDestroy()
    {
        // 场景关闭 / 退出 Play 时整棵子树会随父对象一起销毁，这里只需断开引用。
        // 不能走 Clear()：它会 SetParent(null) 把烘焙好的 158 个子对象摘成场景根对象，
        // 退出时 Unity 会报 "Some objects were not cleaned up when closing the scene"。
        spawned.Clear();
        shellRoot = null;
    }

    /// <summary>复用预制体里烘焙好的 `Shell` 父节点；没有就新建一个。</summary>
    private Transform EnsureRoot()
    {
        Transform existing = transform.Find(ShellRootName);
        if (existing != null)
        {
            return existing;
        }

        GameObject rootGo = new GameObject(ShellRootName);
        rootGo.layer = IgnoreRaycastLayer;
        rootGo.transform.SetParent(transform, false);
        return rootGo.transform;
    }

    private void Clear()
    {
        for (int i = 0; i < spawned.Count; i++)
        {
            if (spawned[i] != null)
            {
                Destroy(spawned[i]);
            }
        }
        spawned.Clear();

        if (shellRoot == null)
        {
            shellRoot = transform.Find(ShellRootName);
        }
        if (shellRoot == null)
        {
            return;
        }

        // 静态烘焙的对象不在 spawned 列表里，扩建时也得一并清掉（先脱离父节点，避免同帧新建时并存）
        for (int i = shellRoot.childCount - 1; i >= 0; i--)
        {
            GameObject child = shellRoot.GetChild(i).gameObject;
            child.transform.SetParent(null, false);
            Destroy(child);
        }
    }

    // ── 一个方块零件 ──────────────────────────────────────
    private GameObject BuildCube(ShellPart part, Material[] materials)
    {
        GameObject go = new GameObject(part.name);
        go.layer = IgnoreRaycastLayer;
        go.transform.SetParent(shellRoot, false);
        go.transform.localPosition = new Vector3(part.x, part.y, part.z);
        go.transform.localRotation = Quaternion.Euler(part.rotX, part.rotY, part.rotZ);
        go.transform.localScale = new Vector3(part.sx, part.sy, part.sz);

        MeshFilter filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = CubeMesh();

        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = ResolveMaterial(materials, part.color);
        renderer.shadowCastingMode = castShadows
            ? UnityEngine.Rendering.ShadowCastingMode.On
            : UnityEngine.Rendering.ShadowCastingMode.Off;

        // 地板只要接收阴影，不必自己投影
        if (part.name.StartsWith("floor_"))
        {
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        return go;
    }

    // ── 匾额文字：世界空间 Canvas + Text（和 GuestBubble 同一套做法）────────
    private GameObject BuildText(ShellPart part)
    {
        GameObject go = new GameObject(part.name, typeof(RectTransform));
        go.layer = IgnoreRaycastLayer;
        go.transform.SetParent(shellRoot, false);

        RectTransform rect = (RectTransform)go.transform;
        const float pixelsWide = 420f;
        const float pixelsHigh = 120f;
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
        text.font = ResolveFont();
        text.text = part.text;
        text.fontSize = 62;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = new Color(0.93f, 0.79f, 0.44f);
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.supportRichText = false;
        text.raycastTarget = false;

        return go;
    }

    // ── 灯笼里的暖光：没有它，夜里那两只灯笼只是一对红盒子 ─────────────
    private void AddLanternLights(List<ShellPart> parts)
    {
        for (int i = 0; i < parts.Count; i++)
        {
            ShellPart part = parts[i];
            if (!InnShellLayout.IsLanternBody(part.name))
            {
                continue;
            }

            GameObject lightGo = new GameObject(part.name + "_light");
            lightGo.layer = IgnoreRaycastLayer;
            lightGo.transform.SetParent(shellRoot, false);
            lightGo.transform.localPosition = new Vector3(part.x, part.y, part.z);

            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.72f, 0.42f);
            light.range = 4.5f;
            light.intensity = 1.4f;
            light.shadows = LightShadows.None;

            spawned.Add(lightGo);
        }
    }

    // ── 资源 ─────────────────────────────────────────
    private Material[] ResolvePalette()
    {
        Material[] result = new Material[PaletteKeys.Length];
        for (int i = 0; i < PaletteKeys.Length; i++)
        {
            Material material = palette != null && i < palette.Length ? palette[i] : null;
            result[i] = material != null ? material : CreateFallbackMaterial(i);
        }
        return result;
    }

    private Material ResolveMaterial(Material[] materials, string key)
    {
        int index = System.Array.IndexOf(PaletteKeys, key);
        if (index < 0 || index >= materials.Length)
        {
            Debug.LogWarning($"[InnShell] 未知配色 {key}，用木色代替。");
            return materials[1];
        }
        return materials[index];
    }

    private static readonly Dictionary<int, Material> fallbackMaterials = new Dictionary<int, Material>();

    private static Material CreateFallbackMaterial(int index)
    {
        if (fallbackMaterials.TryGetValue(index, out Material cached) && cached != null)
        {
            return cached;
        }

        Shader shader = Shader.Find("Standard");
        Material material = new Material(shader != null ? shader : Shader.Find("Diffuse"))
        {
            name = "InnShell_" + PaletteKeys[index],
            color = PaletteColors[index],
        };
        fallbackMaterials[index] = material;
        return material;
    }

    private static Mesh CubeMesh()
    {
        if (cubeMesh != null)
        {
            return cubeMesh;
        }

        // 借一个内置 Cube 的网格：CreatePrimitive 会顺带挂碰撞体，取完网格立刻销毁
        GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cubeMesh = temp.GetComponent<MeshFilter>().sharedMesh;
        DestroyImmediate(temp);
        return cubeMesh;
    }

    private static Font ResolveFont()
    {
        Font font = Resources.Load<Font>(BundledFontPath);
        if (font == null)
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        return font;
    }

#if UNITY_EDITOR
    /// <summary>
    /// 编辑器烘焙工具用：记录预制体里已经摆好的尺寸并接管 `Shell` 父节点，
    /// 让 Play 时 Start 直接跳过生成。
    /// </summary>
    public void MarkBaked(Vector2Int size, float cell)
    {
        bakedSize = size;
        bakedCell = cell;
        builtSize = size;
        builtCell = cell;
        shellRoot = transform.Find(ShellRootName);
    }

    /// <summary>烘焙前的尺寸，供编辑器判断要不要重烘。</summary>
    public Vector2Int BakedSize
    {
        get { return bakedSize; }
    }

    public float BakedCell
    {
        get { return bakedCell; }
    }
#endif
}
