using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 一键生成 v0.1 基础家具：primitive Prefab + FurnitureData 资产 + FurnitureDatabase。
/// - 菜单手动触发：客栈/生成基础家具
/// - 只想重做外观（不动价格/标签）：客栈/刷新家具外观
/// 采用两步法：先生成 prefab 并刷新，再重新加载 prefab 资产引用以生成 FurnitureData，
/// 避免 SaveAsPrefabAsset 后立即序列化导致的 prefab 引用为空（{fileID: 0}）。
///
/// 家具长什么样不在这个文件里写死：外观来自 Assets/Data/FurnitureShapes.json（拼件表），
/// 由 Tools/gen_furniture_prefabs.py 生成同一份 prefab 文本。两边读同一张表，
/// 所以「跑菜单重建」不会把手工调过的外观打回方块。
/// </summary>
public static class FurnitureGenerator
{
    private const string PrefabFolder = "Assets/Prefabs/Furniture";
    private const string DataFolder = "Assets/Data";
    private const string DatabasePath = "Assets/Data/FurnitureDatabase.asset";
    private const string ShapePath = "Assets/Data/FurnitureShapes.json";
    private const string MaterialFolder = "Assets/Materials/Furniture";
    /// <summary>Blender 导出的家具模型（整件替换拼件外观）。缺 <id>.fbx 时退回拼件。</summary>
    private const string ModelFolder = "Assets/Models/Furniture";

    /// <summary>碰撞盒最小尺寸：薄片（地毯）和细杆（花瓶）太小会点不中。</summary>
    private const float MinColliderXZ = 0.4f;
    private const float MinColliderY = 0.35f;

    private static readonly string[] FurnitureIds =
    {
        "table_01", "chair_01", "counter_01", "screen_01", "lantern_01", "vase_01",
        "bed_01", "weapon_rack_01", "stove_01",
        // 第 10 周：家具扩到 17 种。新增项一律追加在末尾，商店按数据库顺序展示
        "table_02", "bench_01", "bed_02", "weapon_rack_02",
        "stove_02", "cabinet_01", "shelf_01", "rug_01",
        // Phase 2：板凳（开局自带 4 张，单买 9 两）
        "stool_01",
        // Phase 5：后厨设备与院子看家（蒸笼/烤炉/狗窝）
        "steamer_01", "grill_01", "doghouse_01"
    };

    private struct Spec
    {
        public string displayName;
        public Vector3 scale;
        public Vector2 gridSize;
        public int price;
        public FurnitureCategory category;
        public FurnitureTag[] tags;
        public int diningSeats;
        public int roomFeeBonus;
        public int mealBonus;
        /// <summary>需要几级客栈才买得到（0 当 1 处理）。见 InnRank。</summary>
        public int requiredRank;
        /// <summary>允许摆放的分区掩码（1 大堂 / 2 二楼 / 4 后院，0 = 不限）。见 FurnitureData.allowedZoneMask。</summary>
        public int allowedZoneMask;
        /// <summary>后厨工位（Phase 5）：0 无 / 1 土灶 / 2 大灶 / 3 蒸笼 / 4 烤炉。</summary>
        public KitchenStation kitchenStation;
        /// <summary>院子夜防加成（百分点，Phase 5）：只认摆在后院的家具。</summary>
        public int nightGuardBonus;
    }

    [MenuItem("客栈/生成基础家具")]
    public static void Generate()
    {
        EnsureFolder(PrefabFolder);
        EnsureFolder(DataFolder);

        // 第一步：生成所有 prefab，随后刷新确保资产可被稳定引用
        foreach (string id in FurnitureIds)
        {
            Spec spec = GetSpec(id);
            CreatePrefab(id, spec);
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 第二步：重新加载 prefab 资产引用，生成 FurnitureData，再组装数据库
        // 复用已存在的数据库资产，避免重建导致 GUID 变化、场景引用断裂
        FurnitureDatabase db = AssetDatabase.LoadAssetAtPath<FurnitureDatabase>(DatabasePath);
        if (db == null)
        {
            db = ScriptableObject.CreateInstance<FurnitureDatabase>();
            AssetDatabase.CreateAsset(db, DatabasePath);
        }

        db.allFurniture.Clear();
        foreach (string id in FurnitureIds)
        {
            Spec spec = GetSpec(id);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/{id}.prefab");
            db.allFurniture.Add(CreateFurnitureData(id, prefab, spec));
        }

        EditorUtility.SetDirty(db);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[FurnitureGenerator] 已生成 {db.allFurniture.Count} 种基础家具与 FurnitureDatabase。");
    }

    /// <summary>
    /// 只重建 prefab 外观，不碰 FurnitureData（价格/标签/功能数值一律保持现状）。
    /// 调外观时用这个：走「生成基础家具」会把 Assets/Data/*.asset 里的数值写回 Spec 默认值。
    /// </summary>
    [MenuItem("客栈/刷新家具外观（只重建预制体）")]
    public static void RefreshPrefabs()
    {
        shapeCache = null;      // 刚改完 JSON 时能读到新表
        materialCache.Clear();

        foreach (string id in FurnitureIds)
        {
            CreatePrefab(id, GetSpec(id));
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        int repaired = RepairPrefabReferences();
        Debug.Log($"[FurnitureGenerator] 已重建 {FurnitureIds.Length} 个家具 prefab（有 FBX 模型的整件替换、缺模型的按拼件表；未改动家具数值）"
                  + (repaired > 0 ? $"，并修复了 {repaired} 个空引用。" : "。"));
    }

    /// <summary>
    /// 把 FurnitureData.prefab 重新指向重建后的 prefab 根节点。
    /// 资产引用是「GUID + 根 GameObject 的 fileID」，SaveAsPrefabAsset 覆盖时根节点 fileID 可能变，
    /// 变了 Unity 只会默默解析成 null —— 商店里点了没反应，自检报「缺预制体」。
    /// 只在引用为空时修复，不动已有引用（避免误改）。
    /// </summary>
    private static int RepairPrefabReferences()
    {
        string[] guids = AssetDatabase.FindAssets("t:FurnitureData", new[] { DataFolder });
        int repaired = 0;
        foreach (string guid in guids)
        {
            FurnitureData data = AssetDatabase.LoadAssetAtPath<FurnitureData>(
                AssetDatabase.GUIDToAssetPath(guid));
            if (data == null || string.IsNullOrEmpty(data.furnitureId) || data.prefab != null)
            {
                continue;
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                $"{PrefabFolder}/{data.furnitureId}.prefab");
            if (prefab == null)
            {
                continue;
            }

            data.prefab = prefab;
            EditorUtility.SetDirty(data);
            repaired++;
        }

        if (repaired > 0)
        {
            AssetDatabase.SaveAssets();
        }
        return repaired;
    }

    /// <summary>
    /// 强制重建：删除全部家具资产与数据库后重新生成。
    /// 会更换资产 GUID，场景中的 furnitureDatabase 引用需重新拖拽，仅在需要恢复默认数值时使用。
    /// </summary>
    [MenuItem("客栈/重置基础家具（重建资产）")]
    public static void RegenerateAll()
    {
        Cleanup();
        AssetDatabase.Refresh();
        Generate();
    }

    private static void Cleanup()
    {
        foreach (string id in FurnitureIds)
        {
            DeleteAssetIfExists($"{DataFolder}/{id}.asset");
            DeleteAssetIfExists($"{PrefabFolder}/{id}.prefab");
        }
        DeleteAssetIfExists(DatabasePath);
        AssetDatabase.Refresh();
    }

    private static void DeleteAssetIfExists(string path)
    {
        if (AssetDatabase.LoadAssetAtPath<Object>(path) != null)
        {
            AssetDatabase.DeleteAsset(path);
        }
    }

    /// <summary>家具外观表里的一件拼件。字段名必须和 FurnitureShapes.json 一致（JsonUtility 按名匹配）。</summary>
    [System.Serializable]
    private class ShapePart
    {
        public string name;
        public float[] pos;
        public float[] size;
        public float rotY;
        public string color;
    }

    [System.Serializable]
    private class ShapeEntry
    {
        public string id;
        public ShapePart[] parts;
    }

    [System.Serializable]
    private class ShapeFile
    {
        public ShapeEntry[] shapes;
    }

    private static Dictionary<string, ShapeEntry> shapeCache;
    private static readonly Dictionary<string, Material> materialCache = new Dictionary<string, Material>();

    private static Dictionary<string, ShapeEntry> LoadShapes()
    {
        if (shapeCache != null)
        {
            return shapeCache;
        }

        shapeCache = new Dictionary<string, ShapeEntry>();
        TextAsset json = AssetDatabase.LoadAssetAtPath<TextAsset>(ShapePath);
        if (json == null)
        {
            Debug.LogWarning($"[FurnitureGenerator] 找不到外观表 {ShapePath}，将退回方块外观。");
            return shapeCache;
        }

        ShapeFile file = JsonUtility.FromJson<ShapeFile>(json.text);
        if (file == null || file.shapes == null)
        {
            Debug.LogWarning($"[FurnitureGenerator] 外观表解析失败（{ShapePath}），将退回方块外观。");
            return shapeCache;
        }

        foreach (ShapeEntry entry in file.shapes)
        {
            if (entry != null && !string.IsNullOrEmpty(entry.id))
            {
                shapeCache[entry.id] = entry;
            }
        }
        return shapeCache;
    }

    private static Material LoadMaterial(string color)
    {
        if (string.IsNullOrEmpty(color))
        {
            return null;
        }
        if (materialCache.TryGetValue(color, out Material cached))
        {
            return cached;
        }

        Material mat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/{color}.mat");
        if (mat == null)
        {
            Debug.LogWarning($"[FurnitureGenerator] 缺配色材质 {color}.mat（{MaterialFolder}）");
        }
        materialCache[color] = mat;
        return mat;
    }

    // ── 自检钩子（InnFurnitureSelfTest 用）──────────────

    /// <summary>外观表被改过之后调用：丢掉缓存，下次重新读盘。</summary>
    public static void ReloadShapeTable()
    {
        shapeCache = null;
        materialCache.Clear();
    }

    /// <summary>
    /// 这件家具的外观问题清单（空数组 = 通过）。规则与 Tools/check_furniture_prefabs.py 一致：
    /// 不许缺条目、不许还是单块方块、不许埋地、不许超占地格、配色材质必须存在。
    /// </summary>
    public static string[] ShapeProblems(string id, Vector2Int footprint)
    {
        List<string> problems = new List<string>();
        if (!LoadShapes().TryGetValue(id, out ShapeEntry shape) || shape.parts == null || shape.parts.Length == 0)
        {
            problems.Add("外观表无此条目（跑菜单会退回方块）");
            return problems.ToArray();
        }

        if (shape.parts.Length < 2)
        {
            problems.Add($"只有 {shape.parts.Length} 个拼件，等于还是一个方块");
        }

        float halfX = footprint.x * 0.5f;
        float halfZ = footprint.y * 0.5f;
        foreach (ShapePart part in shape.parts)
        {
            Vector3 p = ToVector(part.pos);
            Vector3 s = ToVector(part.size);
            string name = string.IsNullOrEmpty(part.name) ? "?" : part.name;

            if (p.y - s.y * 0.5f < -0.005f)
            {
                problems.Add($"{name} 埋进地面");
            }
            if (Mathf.Abs(p.x) + s.x * 0.5f > halfX + 0.03f)
            {
                problems.Add($"{name} 超出占地 X");
            }
            if (Mathf.Abs(p.z) + s.z * 0.5f > halfZ + 0.03f)
            {
                problems.Add($"{name} 超出占地 Z");
            }
            if (s.x <= 0f || s.y <= 0f || s.z <= 0f)
            {
                problems.Add($"{name} 尺寸为零");
            }
            if (string.IsNullOrEmpty(part.color) ||
                AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/{part.color}.mat") == null)
            {
                problems.Add($"{name} 缺材质 {part.color}.mat");
            }
        }
        return problems.ToArray();
    }

    private static void CreatePrefab(string id, Spec spec)
    {
        string path = $"{PrefabFolder}/{id}.prefab";
        bool hasModel = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}/{id}.fbx") != null;

        // 已有 prefab 用 LoadPrefabContents 打开再存回：根节点 fileID 不变，
        // FurnitureData.prefab 的「GUID + 根 fileID」引用不断；新件才新建根。
        GameObject root;
        bool loaded = false;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null)
        {
            root = PrefabUtility.LoadPrefabContents(path);
            loaded = true;
            foreach (Component c in root.GetComponents<Component>())
            {
                if (!(c is Transform))
                {
                    Object.DestroyImmediate(c);
                }
            }
        }
        else
        {
            root = new GameObject(id);
        }

        // 根节点 pivot 贴地：拼件/模型本身都以占地中心地面为原点，root 永远是 0
        if (hasModel)
        {
            // 整件替换：FBX 模型做视觉（2026-12-29 起 21 件都有模型）。
            // 子节点（Collider / Model）按名字复用：重复刷新时 prefab 内容不变，git 不会每次全红
            BuildFromModel(root, id);
        }
        else if (LoadShapes().TryGetValue(id, out ShapeEntry shape) && shape.parts != null && shape.parts.Length > 0)
        {
            ClearChildren(root);
            BuildFromShape(root, shape);
        }
        else
        {
            // 外观表和模型都缺这一件时退回一个方块：宁可难看，也不要生成空 prefab（商店里会变成隐形家具）
            Debug.LogWarning($"[FurnitureGenerator] 外观表与模型都缺 {id}，退回方块外观。");
            ClearChildren(root);
            GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mesh.name = "Mesh";
            mesh.transform.SetParent(root.transform, false);
            mesh.transform.localPosition = new Vector3(0f, spec.scale.y * 0.5f, 0f);
            mesh.transform.localScale = spec.scale;
        }

        PrefabUtility.SaveAsPrefabAsset(root, path);
        if (loaded)
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        else
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// 按 Blender 模型（Assets/Models/Furniture/&lt;id&gt;.fbx）整件搭一个家具：
    /// - Collider 子物体：按外观表包围盒（和拼件路径同一口径；缺表则读模型渲染器包围盒）
    /// - Model 子物体：MeshFilter + MeshRenderer，直接引用 FBX 里的网格和它的多材质
    ///   （材质由 FurnitureModelPostprocessor 映射回调色板 Assets/Materials/Furniture/*.mat）
    /// </summary>
    private static void BuildFromModel(GameObject root, string id)
    {
        string modelPath = $"{ModelFolder}/{id}.fbx";
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        MeshFilter[] filters = model.GetComponentsInChildren<MeshFilter>(true);
        if (filters.Length == 0)
        {
            Debug.LogWarning($"[FurnitureGenerator] {modelPath} 里没有网格，退回拼件/方块。");
            if (LoadShapes().TryGetValue(id, out ShapeEntry fallback) && fallback.parts != null && fallback.parts.Length > 0)
            {
                ClearChildren(root);
                BuildFromShape(root, fallback);
            }
            return;
        }

        // 旧拼件子节点清掉，只留 Collider 与 Model*（后面按名字复用）
        for (int i = root.transform.childCount - 1; i >= 0; i--)
        {
            Transform child = root.transform.GetChild(i);
            if (child.name != "Collider" && !child.name.StartsWith("Model"))
            {
                Object.DestroyImmediate(child.gameObject);
            }
        }

        float minX, maxX, maxY, minZ, maxZ;
        if (!TryShapeBounds(id, out minX, out maxX, out maxY, out minZ, out maxZ))
        {
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
            minX = minZ = float.MaxValue;
            maxX = maxZ = maxY = float.MinValue;
            foreach (Renderer r in renderers)
            {
                Bounds b = r.localBounds;
                Vector3 c = b.center;
                minX = Mathf.Min(minX, c.x - b.extents.x);
                maxX = Mathf.Max(maxX, c.x + b.extents.x);
                minZ = Mathf.Min(minZ, c.z - b.extents.z);
                maxZ = Mathf.Max(maxZ, c.z + b.extents.z);
                maxY = Mathf.Max(maxY, c.y + b.extents.y);
            }
        }
        AddCollider(root, minX, maxX, maxY, minZ, maxZ);

        // 期望的 Model 子节点名；多余的旧 Model_* 删掉，缺的/已有的复用同名节点
        string[] modelNames = new string[filters.Length];
        for (int i = 0; i < filters.Length; i++)
        {
            modelNames[i] = filters.Length == 1 ? "Model" : "Model_" + i;
        }
        for (int i = root.transform.childCount - 1; i >= 0; i--)
        {
            Transform child = root.transform.GetChild(i);
            if (child.name.StartsWith("Model") && System.Array.IndexOf(modelNames, child.name) < 0)
            {
                Object.DestroyImmediate(child.gameObject);
            }
        }

        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter src = filters[i];
            if (src.sharedMesh == null)
            {
                continue;
            }

            Transform existing = root.transform.Find(modelNames[i]);
            GameObject go = existing != null ? existing.gameObject : new GameObject(modelNames[i]);
            if (existing == null)
            {
                go.transform.SetParent(root.transform, false);
            }
            // 模型内网格相对 FBX 根的变换（当前导出都是单网格且变换为单位阵）
            Matrix4x4 local = model.transform.worldToLocalMatrix * src.transform.localToWorldMatrix;
            go.transform.localPosition = local.GetColumn(3);
            go.transform.localRotation = local.rotation;
            go.transform.localScale = local.lossyScale;

            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf == null)
            {
                mf = go.AddComponent<MeshFilter>();
            }
            mf.sharedMesh = src.sharedMesh;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr == null)
            {
                mr = go.AddComponent<MeshRenderer>();
            }
            MeshRenderer srcRenderer = src.GetComponent<MeshRenderer>();
            mr.sharedMaterials = srcRenderer != null ? srcRenderer.sharedMaterials : new Material[0];
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;
        }
    }

    private static void ClearChildren(GameObject root)
    {
        for (int i = root.transform.childCount - 1; i >= 0; i--)
        {
            Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        }
    }

    /// <summary>按外观表算拼件包围盒（供碰撞盒用）。表里没有该 id 返回 false。</summary>
    private static bool TryShapeBounds(string id, out float minX, out float maxX, out float maxY,
                                       out float minZ, out float maxZ)
    {
        minX = float.MaxValue;
        maxX = float.MinValue;
        maxY = 0f;
        minZ = float.MaxValue;
        maxZ = float.MinValue;
        if (!LoadShapes().TryGetValue(id, out ShapeEntry shape) || shape.parts == null || shape.parts.Length == 0)
        {
            return false;
        }

        foreach (ShapePart part in shape.parts)
        {
            Vector3 p = ToVector(part.pos);
            Vector3 s = ToVector(part.size);
            minX = Mathf.Min(minX, p.x - s.x * 0.5f);
            maxX = Mathf.Max(maxX, p.x + s.x * 0.5f);
            minZ = Mathf.Min(minZ, p.z - s.z * 0.5f);
            maxZ = Mathf.Max(maxZ, p.z + s.z * 0.5f);
            maxY = Mathf.Max(maxY, p.y + s.y * 0.5f);
        }
        return true;
    }

    private static void AddCollider(GameObject root, float minX, float maxX, float maxY, float minZ, float maxZ)
    {
        Vector3 center = new Vector3((minX + maxX) * 0.5f, 0f, (minZ + maxZ) * 0.5f);
        Vector3 size = new Vector3(
            Mathf.Max(MinColliderXZ, maxX - minX),
            Mathf.Max(MinColliderY, maxY),
            Mathf.Max(MinColliderXZ, maxZ - minZ));

        // 已有 Collider 子节点直接复用（重复刷新时 prefab 内容保持稳定）
        Transform existing = root.transform.Find("Collider");
        GameObject colliderGo = existing != null ? existing.gameObject : new GameObject("Collider");
        if (existing == null)
        {
            colliderGo.transform.SetParent(root.transform, false);
        }
        BoxCollider box = colliderGo.GetComponent<BoxCollider>();
        if (box == null)
        {
            box = colliderGo.AddComponent<BoxCollider>();
        }
        box.size = size;
        box.center = new Vector3(center.x, size.y * 0.5f, center.z);
    }

    /// <summary>
    /// 按拼件表搭一个家具。结构约定（和 Tools/gen_furniture_prefabs.py 完全一致）：
    /// - Collider 子物体：只有一个 BoxCollider，尺寸=所有拼件的实际包围盒（选家具的射线打它）
    /// - 每个拼件：MeshFilter + MeshRenderer，不挂 Collider —— 挂了一点击会命中好几个碰撞体
    /// </summary>
    private static void BuildFromShape(GameObject root, ShapeEntry shape)
    {
        float minX = float.MaxValue, maxX = float.MinValue;
        float maxY = 0f;
        float minZ = float.MaxValue, maxZ = float.MinValue;

        foreach (ShapePart part in shape.parts)
        {
            Vector3 p = ToVector(part.pos);
            Vector3 s = ToVector(part.size);
            minX = Mathf.Min(minX, p.x - s.x * 0.5f);
            maxX = Mathf.Max(maxX, p.x + s.x * 0.5f);
            minZ = Mathf.Min(minZ, p.z - s.z * 0.5f);
            maxZ = Mathf.Max(maxZ, p.z + s.z * 0.5f);
            maxY = Mathf.Max(maxY, p.y + s.y * 0.5f);
        }

        AddCollider(root, minX, maxX, maxY, minZ, maxZ);

        foreach (ShapePart part in shape.parts)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = string.IsNullOrEmpty(part.name) ? "part" : part.name;
            // CreatePrimitive 自带 BoxCollider，拆掉：家具只留一个碰撞体
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = ToVector(part.pos);
            go.transform.localScale = ToVector(part.size);
            go.transform.localRotation = Quaternion.Euler(0f, part.rotY, 0f);

            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                // 用 sharedMaterial：用 material 会在编辑期给每个拼件克隆一份材质
                renderer.sharedMaterial = LoadMaterial(part.color);
            }
        }
    }

    private static Vector3 ToVector(float[] v)
    {
        if (v == null || v.Length < 3)
        {
            return Vector3.one;
        }
        return new Vector3(v[0], v[1], v[2]);
    }

    private static FurnitureData CreateFurnitureData(string id, GameObject prefab, Spec spec)
    {
        string path = $"{DataFolder}/{id}.asset";
        FurnitureData data = AssetDatabase.LoadAssetAtPath<FurnitureData>(path);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<FurnitureData>();
            AssetDatabase.CreateAsset(data, path);
        }

        data.furnitureId = id;
        data.furnitureName = spec.displayName;
        data.prefab = prefab;
        data.gridSize = spec.gridSize;
        data.price = spec.price;
        data.category = spec.category;
        data.diningSeats = spec.diningSeats;
        data.roomFeeBonus = spec.roomFeeBonus;
        data.mealBonus = spec.mealBonus;
        data.requiredRank = Mathf.Max(1, spec.requiredRank);
        data.allowedZoneMask = spec.allowedZoneMask;
        data.kitchenStation = spec.kitchenStation;
        data.nightGuardBonus = Mathf.Max(0, spec.nightGuardBonus);
        if (data.providesTags == null)
        {
            data.providesTags = new System.Collections.Generic.List<FurnitureTag>();
        }
        data.providesTags.Clear();
        if (spec.tags != null)
        {
            data.providesTags.AddRange(spec.tags);
        }

        EditorUtility.SetDirty(data);
        return data;
    }

    private static Spec GetSpec(string id)
    {
        switch (id)
        {
            // 价格口径（2026-12-03 按「一张床每天只接一位客人」重定）：床是接客上限，属于"量"的投入，
            // 所以单价压低、靠数量累积；关键件（屏风/兵器架/灶台）保持中等价位，卡"解锁哪条客流线"。
            // 满配 = 8 床 + 全套 ≈ 360 两，实测满配日收入 ≈156 两（≈2.3 天回本）。
            // 改这里必须同步 Assets/Data/*.asset 的 price，否则跑一次本菜单会把价格写回默认值。
            // 结构上"床管量、关键件管解锁"：床 25（一床一天一位客人，靠数量堆），屏风 / 兵器架 40 各换 1/3 客流，灶台 40 + 桌 20 换餐费。
            // 改这里必须同步 Assets/Data/*.asset 的 price 字段，否则跑一次本菜单会把价格写回默认值。
            // ── Phase 2：分区限制（allowedZoneMask：1 大堂 / 2 二楼 / 4 后院，0 = 不限）──
            //    大堂：桌椅/板凳/柜台；二楼：住宿与房间标签件（床/屏风/兵器架）；后院：厨房设备（灶/橱柜/货架）。
            //    花瓶/灯笼是通用装饰（0）；地毯可摆大堂与二楼（3，兵器房需要它）。
            //    餐位口径：木桌 1 + 板凳 1×4 = 5 餐位（开局自带 1 桌 4 凳 1 柜台，对齐 EconomyCheck 的 startSeats=5）。
            case "table_01":   return new Spec { displayName = "木桌", scale = new Vector3(1.0f, 0.5f, 1.0f), gridSize = new Vector2(1, 1), price = 20, category = FurnitureCategory.TableAndChair, tags = new[] { FurnitureTag.Dining }, diningSeats = 1, allowedZoneMask = FurnitureData.ZoneMaskHall };
            case "chair_01":   return new Spec { displayName = "木椅", scale = new Vector3(0.6f, 0.45f, 0.6f), gridSize = new Vector2(1, 1), price = 20, category = FurnitureCategory.TableAndChair, tags = new[] { FurnitureTag.Dining }, diningSeats = 1, allowedZoneMask = FurnitureData.ZoneMaskHall };
            // 柜台（Phase 2）：从 260 两 / 4 级降级为「掌柜工位」，开局自带一件，单买 60 两 1 级可买
            case "counter_01": return new Spec { displayName = "柜台", scale = new Vector3(2.0f, 1.0f, 0.8f), gridSize = new Vector2(2, 1), price = 60, category = FurnitureCategory.Counter, requiredRank = 1, allowedZoneMask = FurnitureData.ZoneMaskHall };
            case "screen_01":  return new Spec { displayName = "屏风", scale = new Vector3(2.0f, 1.6f, 0.15f), gridSize = new Vector2(2, 1), price = 40, category = FurnitureCategory.Screen, tags = new[] { FurnitureTag.Quiet }, allowedZoneMask = FurnitureData.ZoneMaskSecondFloor };
            case "lantern_01": return new Spec { displayName = "灯笼", scale = new Vector3(0.5f, 0.9f, 0.5f), gridSize = new Vector2(1, 1), price = 70, category = FurnitureCategory.Lighting, requiredRank = 3, nightGuardBonus = 10 };
            case "vase_01":    return new Spec { displayName = "花瓶", scale = new Vector3(0.4f, 0.7f, 0.4f), gridSize = new Vector2(1, 1), price = 55, category = FurnitureCategory.Decoration };
            case "bed_01":     return new Spec { displayName = "木床", scale = new Vector3(1.0f, 0.45f, 2.0f), gridSize = new Vector2(1, 2), price = 25, category = FurnitureCategory.Bed, tags = new[] { FurnitureTag.Lodging }, allowedZoneMask = FurnitureData.ZoneMaskSecondFloor };
            case "weapon_rack_01": return new Spec { displayName = "兵器架", scale = new Vector3(1.2f, 1.5f, 0.3f), gridSize = new Vector2(1, 1), price = 40, category = FurnitureCategory.WeaponRack, tags = new[] { FurnitureTag.Weapon }, allowedZoneMask = FurnitureData.ZoneMaskSecondFloor };
            case "stove_01":   return new Spec { displayName = "灶台", scale = new Vector3(1.0f, 0.8f, 1.6f), gridSize = new Vector2(1, 2), price = 40, category = FurnitureCategory.Stove, tags = new[] { FurnitureTag.Kitchen }, allowedZoneMask = FurnitureData.ZoneMaskCourtyard, kitchenStation = KitchenStation.Stove };

            // ── 第 10 周：功能化与扩充。价格口径：功能更强的同类件更贵，
            //    但"量"的投入（床/桌）必须便宜，否则玩家只会买关键件、不铺量。
            case "table_02":   return new Spec { displayName = "方桌", scale = new Vector3(2.0f, 0.5f, 1.0f), gridSize = new Vector2(2, 1), price = 45, category = FurnitureCategory.TableAndChair, tags = new[] { FurnitureTag.Dining }, diningSeats = 6, requiredRank = 2, allowedZoneMask = FurnitureData.ZoneMaskHall };
            case "bench_01":   return new Spec { displayName = "长凳", scale = new Vector3(2.0f, 0.35f, 0.5f), gridSize = new Vector2(2, 1), price = 30, category = FurnitureCategory.TableAndChair, tags = new[] { FurnitureTag.Dining }, diningSeats = 3, allowedZoneMask = FurnitureData.ZoneMaskHall };
            case "bed_02":     return new Spec { displayName = "雕花床", scale = new Vector3(1.0f, 0.55f, 2.0f), gridSize = new Vector2(1, 2), price = 90, category = FurnitureCategory.Bed, tags = new[] { FurnitureTag.Lodging }, roomFeeBonus = 8, requiredRank = 2, allowedZoneMask = FurnitureData.ZoneMaskSecondFloor };
            case "weapon_rack_02": return new Spec { displayName = "刀枪架", scale = new Vector3(2.0f, 1.5f, 0.3f), gridSize = new Vector2(2, 1), price = 70, category = FurnitureCategory.WeaponRack, tags = new[] { FurnitureTag.Weapon }, requiredRank = 4, allowedZoneMask = FurnitureData.ZoneMaskSecondFloor }; // Phase 2：柜台降为 1 级掌柜工位后，把 4 级的「新货」位交给刀枪架
            case "stove_02":   return new Spec { displayName = "大灶", scale = new Vector3(2.0f, 0.9f, 2.0f), gridSize = new Vector2(2, 2), price = 90, category = FurnitureCategory.Stove, tags = new[] { FurnitureTag.Kitchen }, requiredRank = 3, allowedZoneMask = FurnitureData.ZoneMaskCourtyard, kitchenStation = KitchenStation.BigStove };
            case "cabinet_01": return new Spec { displayName = "橱柜", scale = new Vector3(1.0f, 1.4f, 2.0f), gridSize = new Vector2(1, 2), price = 60, category = FurnitureCategory.Cabinet, tags = new[] { FurnitureTag.Storage }, mealBonus = 2, requiredRank = 2, allowedZoneMask = FurnitureData.ZoneMaskCourtyard };
            case "shelf_01":   return new Spec { displayName = "货架", scale = new Vector3(1.0f, 1.6f, 1.0f), gridSize = new Vector2(1, 1), price = 40, category = FurnitureCategory.Cabinet, tags = new[] { FurnitureTag.Storage }, mealBonus = 1, requiredRank = 2, allowedZoneMask = FurnitureData.ZoneMaskCourtyard };
            case "rug_01":     return new Spec { displayName = "地毯", scale = new Vector3(2.0f, 0.05f, 2.0f), gridSize = new Vector2(2, 2), price = 35, category = FurnitureCategory.Decoration, allowedZoneMask = FurnitureData.ZoneMaskHall | FurnitureData.ZoneMaskSecondFloor };
            case "stool_01":   return new Spec { displayName = "板凳", scale = new Vector3(0.5f, 0.45f, 0.5f), gridSize = new Vector2(1, 1), price = 9, category = FurnitureCategory.TableAndChair, tags = new[] { FurnitureTag.Dining }, diningSeats = 1, requiredRank = 1, allowedZoneMask = FurnitureData.ZoneMaskHall };
            // Phase 5：后厨设备与院子看家 —— 蒸笼/烤炉不挂 Kitchen 标签（不参与「有没有灶」和出菜提速），只靠 kitchenStation 解锁菜谱
            case "steamer_01": return new Spec { displayName = "蒸笼", scale = new Vector3(0.8f, 0.9f, 0.8f), gridSize = new Vector2(1, 1), price = 70, category = FurnitureCategory.KitchenGear, requiredRank = 2, allowedZoneMask = FurnitureData.ZoneMaskCourtyard, kitchenStation = KitchenStation.Steamer };
            case "grill_01":   return new Spec { displayName = "烤炉", scale = new Vector3(1.0f, 1.1f, 2.0f), gridSize = new Vector2(1, 2), price = 100, category = FurnitureCategory.KitchenGear, requiredRank = 3, allowedZoneMask = FurnitureData.ZoneMaskCourtyard, kitchenStation = KitchenStation.Grill };
            case "doghouse_01": return new Spec { displayName = "狗窝", scale = new Vector3(1.0f, 0.9f, 1.0f), gridSize = new Vector2(1, 1), price = 45, category = FurnitureCategory.Decoration, requiredRank = 1, allowedZoneMask = FurnitureData.ZoneMaskCourtyard, nightGuardBonus = 15 };
            default: throw new System.ArgumentException($"未知家具 id: {id}");
        }
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;

        string parent = string.Empty;
        foreach (string segment in path.Split('/'))
        {
            string current = string.IsNullOrEmpty(parent) ? segment : $"{parent}/{segment}";
            if (!AssetDatabase.IsValidFolder(current))
            {
                AssetDatabase.CreateFolder(parent, segment);
            }
            parent = current;
        }
    }
}
