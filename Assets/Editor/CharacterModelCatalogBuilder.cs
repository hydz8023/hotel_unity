using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 重建人物模型目录 Assets/Resources/CharacterModelCatalog.asset：
/// 扫描 Assets/Models/Characters/*.fbx，按固定清单顺序收进目录（清单外的 FBX 也一起收，排在后面）。
/// AssetRefreshRunner.Refresh 每次同步导入后自动调一次（人物脚本导完 FBX 就自动生效），
/// 也可手动走菜单 Tools/客栈/重建人物模型目录。
/// </summary>
public static class CharacterModelCatalogBuilder
{
    public const string ModelFolder = "Assets/Models/Characters";
    public const string CatalogPath = "Assets/Resources/CharacterModelCatalog.asset";

    /// <summary>8 类客人 + 5 岗员工 + 1 类工人（与 CharacterModelCheck.ExpectedIds 同序）。</summary>
    public static readonly string[] ExpectedIds =
    {
        "char_guest_traveler", "char_guest_scholar", "char_guest_swordsman", "char_guest_merchant",
        "char_guest_official", "char_guest_escort", "char_guest_beggar", "char_guest_spy",
        "char_staff_waiter", "char_staff_cook", "char_staff_steward", "char_staff_storyteller",
        "char_staff_guard", "char_worker",
    };

    [MenuItem("Tools/客栈/重建人物模型目录")]
    public static void Rebuild()
    {
        List<GameObject> models = new List<GameObject>();
        HashSet<string> seen = new HashSet<string>();

        for (int i = 0; i < ExpectedIds.Length; i++)
        {
            string id = ExpectedIds[i];
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}/{id}.fbx");
            if (model == null)
            {
                continue;
            }

            models.Add(model);
            seen.Add(id);
        }

        // 清单外的 FBX（以后新增人物）也收进来，按文件名排序保证目录内容稳定
        if (Directory.Exists(ModelFolder))
        {
            string[] files = Directory.GetFiles(ModelFolder, "*.fbx");
            System.Array.Sort(files, System.StringComparer.Ordinal);
            for (int i = 0; i < files.Length; i++)
            {
                string id = Path.GetFileNameWithoutExtension(files[i]);
                if (seen.Contains(id))
                {
                    continue;
                }

                string assetPath = $"{ModelFolder}/{id}.fbx";
                GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                if (model == null)
                {
                    continue;
                }

                models.Add(model);
                seen.Add(id);
            }
        }

        CharacterModelCatalog catalog = AssetDatabase.LoadAssetAtPath<CharacterModelCatalog>(CatalogPath);
        bool created = catalog == null;
        if (created)
        {
            catalog = ScriptableObject.CreateInstance<CharacterModelCatalog>();
        }

        bool same = !created && catalog.models != null && catalog.models.Length == models.Count;
        if (same)
        {
            for (int i = 0; i < models.Count; i++)
            {
                if (catalog.models[i] != models[i])
                {
                    same = false;
                    break;
                }
            }
        }

        if (same)
        {
            return;
        }

        catalog.models = models.ToArray();
        if (created)
        {
            string dir = Path.GetDirectoryName(CatalogPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }
        else
        {
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }

        Debug.Log($"[CharacterModelCatalog] 已重建人物模型目录：{models.Count} 件");
    }
}
