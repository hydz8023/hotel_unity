using UnityEditor;
using UnityEngine;

/// <summary>
/// 批处理入口：只让 Unity 把磁盘上改动过的资产同步重新导入一遍。
/// 给 Tools/*.py 在直接写完 prefab / 材质文本后自动调用（脚本跑完自己刷新，不用手动点菜单）：
///   Unity.exe -batchMode -projectPath &lt;工程&gt; -executeMethod AssetRefreshRunner.Refresh -quit
/// （家具 prefab 要按 FBX 重建时走 FurnitureGenerator.RefreshPrefabs，不走这里。）
/// </summary>
public static class AssetRefreshRunner
{
    public static void Refresh()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        // 人物模型导完/改动后自动重建目录与骨骼动画（增量：内容没变不写盘）
        CharacterModelCatalogBuilder.Rebuild();
        CharacterAnimationSetup.Ensure();
        Debug.Log("[AssetRefreshRunner] AssetDatabase.Refresh 完成（同步导入）");
    }
}
