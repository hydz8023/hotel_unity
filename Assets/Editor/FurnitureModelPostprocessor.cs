using UnityEditor;
using UnityEngine;

/// <summary>
/// Blender 导出家具模型（Assets/Models/Furniture/*.fbx）的导入设置：
/// - 关掉动画 / 相机 / 灯光，只留网格；
/// - 材质按名字映射回项目调色板 Assets/Materials/Furniture/&lt;颜色&gt;.mat
///   （Blender 脚本里材质名就是调色板键，如 wood_light / lacquer_red / ember），
///   这样模型进 Unity 不需要重新配材质，改色只改项目材质。
/// </summary>
public class FurnitureModelPostprocessor : AssetPostprocessor
{
    private const string ModelFolder = "Assets/Models/Furniture/";
    private const string MaterialFolder = "Assets/Materials/Furniture/";

    private void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(ModelFolder) || !assetPath.EndsWith(".fbx"))
        {
            return;
        }

        ModelImporter importer = (ModelImporter)assetImporter;
        importer.globalScale = 1f;
        importer.useFileScale = true;
        importer.importAnimation = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importBlendShapes = false;
        importer.isReadable = true;                 // 家具模型自检要读顶点包围盒
        importer.importNormals = ModelImporterNormals.Import;
        importer.meshCompression = ModelImporterMeshCompression.Off;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
    }

    private Material OnAssignMaterialModel(Material material, Renderer renderer)
    {
        if (!assetPath.StartsWith(ModelFolder) || !assetPath.EndsWith(".fbx") || material == null)
        {
            return null;
        }

        // 材质名可能带 .001 之类的重复后缀，先取主干再找项目材质
        string key = material.name;
        int dot = key.IndexOf('.');
        if (dot > 0)
        {
            key = key.Substring(0, dot);
        }

        Material palette = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + key + ".mat");
        if (palette == null)
        {
            Debug.LogWarning($"[FurnitureModelPostprocessor] {assetPath} 用到未知材质「{material.name}」，退回导入器默认。");
        }
        return palette;
    }
}
