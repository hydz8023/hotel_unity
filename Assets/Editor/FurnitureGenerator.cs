using UnityEditor;
using UnityEngine;

/// <summary>
/// 一键生成 v0.1 基础家具：primitive Prefab + FurnitureData 资产 + FurnitureDatabase。
/// - 菜单手动触发：客栈/生成基础家具
/// 采用两步法：先生成 prefab 并刷新，再重新加载 prefab 资产引用以生成 FurnitureData，
/// 避免 SaveAsPrefabAsset 后立即序列化导致的 prefab 引用为空（{fileID: 0}）。
/// </summary>
public static class FurnitureGenerator
{
    private const string PrefabFolder = "Assets/Prefabs/Furniture";
    private const string DataFolder = "Assets/Data";
    private const string DatabasePath = "Assets/Data/FurnitureDatabase.asset";

    private static readonly string[] FurnitureIds =
    {
        "table_01", "chair_01", "counter_01", "screen_01", "lantern_01", "vase_01",
        "bed_01", "weapon_rack_01", "stove_01"
    };

    private struct Spec
    {
        public string displayName;
        public Vector3 scale;
        public Vector2 gridSize;
        public int price;
        public FurnitureCategory category;
        public FurnitureTag[] tags;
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

    private static void CreatePrefab(string id, Spec spec)
    {
        // 根节点 pivot 贴地；Cube 子物体抬高，避免 Instantiate(y=0) 时家具半埋入地面。
        GameObject root = new GameObject(spec.displayName);
        GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
        mesh.name = "Mesh";
        mesh.transform.SetParent(root.transform, false);
        mesh.transform.localPosition = new Vector3(0f, spec.scale.y * 0.5f, 0f);
        mesh.transform.localScale = spec.scale;

        PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabFolder}/{id}.prefab");
        UnityEngine.Object.DestroyImmediate(root);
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
            case "table_01":   return new Spec { displayName = "木桌", scale = new Vector3(1.0f, 0.5f, 1.0f), gridSize = new Vector2(1, 1), price = 20, category = FurnitureCategory.TableAndChair, tags = new[] { FurnitureTag.Dining } };
            case "chair_01":   return new Spec { displayName = "木椅", scale = new Vector3(0.6f, 0.45f, 0.6f), gridSize = new Vector2(1, 1), price = 20, category = FurnitureCategory.TableAndChair, tags = new[] { FurnitureTag.Dining } };
            case "counter_01": return new Spec { displayName = "柜台", scale = new Vector3(2.0f, 1.0f, 0.8f), gridSize = new Vector2(2, 1), price = 260, category = FurnitureCategory.Counter };
            case "screen_01":  return new Spec { displayName = "屏风", scale = new Vector3(2.0f, 1.6f, 0.15f), gridSize = new Vector2(2, 1), price = 40, category = FurnitureCategory.Screen, tags = new[] { FurnitureTag.Quiet } };
            case "lantern_01": return new Spec { displayName = "灯笼", scale = new Vector3(0.5f, 0.9f, 0.5f), gridSize = new Vector2(1, 1), price = 70, category = FurnitureCategory.Lighting };
            case "vase_01":    return new Spec { displayName = "花瓶", scale = new Vector3(0.4f, 0.7f, 0.4f), gridSize = new Vector2(1, 1), price = 55, category = FurnitureCategory.Decoration };
            case "bed_01":     return new Spec { displayName = "木床", scale = new Vector3(1.0f, 0.45f, 2.0f), gridSize = new Vector2(1, 2), price = 25, category = FurnitureCategory.Bed, tags = new[] { FurnitureTag.Lodging } };
            case "weapon_rack_01": return new Spec { displayName = "兵器架", scale = new Vector3(1.2f, 1.5f, 0.3f), gridSize = new Vector2(1, 1), price = 40, category = FurnitureCategory.WeaponRack, tags = new[] { FurnitureTag.Weapon } };
            case "stove_01":   return new Spec { displayName = "灶台", scale = new Vector3(1.0f, 0.8f, 1.6f), gridSize = new Vector2(1, 2), price = 40, category = FurnitureCategory.Stove, tags = new[] { FurnitureTag.Kitchen } };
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
