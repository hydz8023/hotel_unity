using System;
using UnityEngine;

/// <summary>
/// 环境（客栈外观）目录：把可用环境列成一张可配置表，运行时由 <see cref="InnEnvironmentManager"/> 按 id 取用。
///
/// 新增环境：把环境预制体放进 `Assets/Prefabs/Environments/`（根节点挂 <see cref="InnShell"/>），
/// 再往本目录加一条 `id / displayName / prefab`；切换环境调 `InnEnvironmentManager.Switch(id)`。
/// 目录本身固定放 `Assets/Resources/InnEnvironmentCatalog.asset`。
/// </summary>
[CreateAssetMenu(fileName = "InnEnvironmentCatalog", menuName = "客栈/环境目录")]
public class InnEnvironmentCatalog : ScriptableObject
{
    [Serializable]
    public class Entry
    {
        public string id;
        public string displayName;
        public GameObject prefab;

        [Tooltip("风格号：0 清风（Default，无固定占位）/ 1 同福（InnReservedCells 预留格生效；与预制体 InnShell.layoutStyle 一致）")]
        public int style;
    }

    public string defaultId = "Default";
    public Entry[] entries = new Entry[0];

    public int Count => entries != null ? entries.Length : 0;

    public Entry Find(string id)
    {
        if (entries == null || string.IsNullOrEmpty(id))
        {
            return null;
        }

        for (int i = 0; i < entries.Length; i++)
        {
            if (entries[i] != null && entries[i].id == id)
            {
                return entries[i];
            }
        }

        return null;
    }

    /// <summary>默认环境 id；配置的 defaultId 不存在时退回第一条可用环境，仍没有返回 null。</summary>
    public string ResolveDefaultId()
    {
        Entry configured = Find(defaultId);
        if (configured != null && configured.prefab != null)
        {
            return configured.id;
        }

        if (entries != null)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i] != null && entries[i].prefab != null)
                {
                    return entries[i].id;
                }
            }
        }

        return null;
    }

    public string[] Ids()
    {
        if (entries == null)
        {
            return new string[0];
        }

        int count = 0;
        for (int i = 0; i < entries.Length; i++)
        {
            if (entries[i] != null && !string.IsNullOrEmpty(entries[i].id))
            {
                count++;
            }
        }

        string[] ids = new string[count];
        int index = 0;
        for (int i = 0; i < entries.Length; i++)
        {
            if (entries[i] != null && !string.IsNullOrEmpty(entries[i].id))
            {
                ids[index++] = entries[i].id;
            }
        }

        return ids;
    }
}
