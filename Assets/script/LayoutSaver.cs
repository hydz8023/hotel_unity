using UnityEngine;
using System;
using System.IO;

//保存/加载系统
public static class LayoutSaver
{
    /// <summary>原子写的中转文件后缀，写完再替换正式文件，避免写一半崩溃留下坏档。</summary>
    private const string TempSuffix = ".tmp";

    private static string GetSavePath(string innId)
    {
        return Path.Combine(Application.persistentDataPath, $"inn_{innId}_layout.json");
    }

    /// <summary>
    /// 保存布局。先写临时文件再替换，避免中途退出/断电留下半截 JSON。
    /// 失败只记日志，不抛异常打断玩法。
    /// </summary>
    public static void SaveLayout(InnLayoutData layout)
    {
        if (layout == null || string.IsNullOrEmpty(layout.innId))
        {
            Debug.LogWarning("布局保存跳过：layout 为空或缺少 innId。");
            return;
        }

        string path = GetSavePath(layout.innId);
        string tempPath = path + TempSuffix;
        string json = JsonUtility.ToJson(layout, true);

        try
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(tempPath, json);

            if (File.Exists(path))
            {
                // 原子替换（同时保留旧文件回滚能力由 Replace 自身保证）
                File.Replace(tempPath, path, null);
            }
            else
            {
                File.Move(tempPath, path);
            }

            Debug.Log($"布局已保存到：{path}");
        }
        catch (Exception e)
        {
            Debug.LogError($"布局保存失败：{path}\n{e}");
            TryDelete(tempPath);
        }
    }

    /// <summary>
    /// 读取布局。文件损坏/格式不符时返回 null 并告警，绝不把异常抛给调用方。
    /// </summary>
    public static InnLayoutData LoadLayout(string innId)
    {
        string path = GetSavePath(innId);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            string json = File.ReadAllText(path);
            InnLayoutData layout = JsonUtility.FromJson<InnLayoutData>(json);

            if (layout == null)
            {
                Debug.LogWarning($"布局存档解析结果为空，按无存档处理：{path}");
                return null;
            }

            if (layout.furnitures == null)
            {
                layout.furnitures = new System.Collections.Generic.List<PlacedFurniture>();
            }

            if (layout.version > InnLayoutData.CurrentVersion)
            {
                Debug.LogWarning(
                    $"存档版本 {layout.version} 高于当前支持版本 {InnLayoutData.CurrentVersion}，可能存在字段缺失：{path}");
            }

            // 旧存档（version < 2）没有网格尺寸字段，默认 0，加载时保持场景当前尺寸
            return layout;
        }
        catch (Exception e)
        {
            Debug.LogError($"布局存档损坏，已按无存档处理：{path}\n{e}");
            return null;
        }
    }

    public static bool HasSaveFile(string innId)
    {
        return File.Exists(GetSavePath(innId));
    }

    public static void DeleteSave(string innId)
    {
        string path = GetSavePath(innId);
        TryDelete(path);
        TryDelete(path + TempSuffix);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"删除存档失败：{path}\n{e}");
        }
    }
}
