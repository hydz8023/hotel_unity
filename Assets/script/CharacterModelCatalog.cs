using System;
using UnityEngine;

/// <summary>
/// 人物模型目录（Assets/Resources/CharacterModelCatalog.asset）：
/// 把 Assets/Models/Characters 下的 14 件 FBX 收进一张可被 Resources.Load 的资产里，
/// 运行时按模型 id（如 char_guest_scholar / char_staff_cook）取到对应 FBX。
///
/// 为什么要目录而不是把 FBX 塞进 Resources：FBX 的导入设置由 CharacterModelPostprocessor
/// 按 Assets/Models/Characters 路径管，模型文件不挪窝；目录资产只存引用，重建在
/// Assets/Editor/CharacterModelCatalogBuilder.cs（AssetRefreshRunner.Refresh 会自动跑）。
/// </summary>
public class CharacterModelCatalog : ScriptableObject
{
    public const string ResourcePath = "CharacterModelCatalog";

    public GameObject[] models = new GameObject[0];

    private static CharacterModelCatalog cached;
    private static bool attempted;

    /// <summary>从 Resources 读目录（只读一次，失败后不反复重试）。</summary>
    public static CharacterModelCatalog Load()
    {
        if (!attempted)
        {
            attempted = true;
            cached = Resources.Load<CharacterModelCatalog>(ResourcePath);
        }

        return cached;
    }

    /// <summary>自检换场景/重导入后重读。</summary>
    public static void ClearCache()
    {
        cached = null;
        attempted = false;
    }

    public int Count
    {
        get { return models != null ? models.Length : 0; }
    }

    public GameObject Find(string id)
    {
        if (string.IsNullOrEmpty(id) || models == null)
        {
            return null;
        }

        for (int i = 0; i < models.Length; i++)
        {
            GameObject model = models[i];
            if (model != null && string.Equals(model.name, id, StringComparison.OrdinalIgnoreCase))
            {
                return model;
            }
        }

        return null;
    }
}
