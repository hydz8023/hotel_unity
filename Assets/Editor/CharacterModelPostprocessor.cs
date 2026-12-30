using UnityEditor;
using UnityEngine;

/// <summary>
/// Blender 导出人物模型（Assets/Models/Characters/*.fbx）的导入设置：
/// - 只留网格 + 骨架 + 动画，关掉相机 / 灯光 / 混合形状；
/// - rig = Generic（无 Avatar 也能按骨骼路径播），动画 take 按名字改成
///   Walk / Idle / Climb / Carry / Serve / Cook / Sit / SitEat / PourTea / PourWater / Bow / Wipe 并设循环；
/// - 材质按名字映射回人物调色板 Assets/Materials/Characters/&lt;颜色&gt;.mat
///   （Blender 脚本里材质名就是调色板键，如 skin / cloth_blue / leather），
///   进 Unity 不需要重新配材质，改色只改项目材质。
/// </summary>
public class CharacterModelPostprocessor : AssetPostprocessor
{
    private const string ModelFolder = "Assets/Models/Characters/";
    private const string MaterialFolder = "Assets/Materials/Characters/";

    private void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(ModelFolder) || !assetPath.EndsWith(".fbx"))
        {
            return;
        }

        ModelImporter importer = (ModelImporter)assetImporter;
        importer.globalScale = 1f;
        importer.useFileScale = true;
        importer.importAnimation = true;
        importer.animationType = ModelImporterAnimationType.Generic;
        importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importBlendShapes = false;
        importer.isReadable = true;                 // 人物模型自检要读顶点包围盒
        importer.importNormals = ModelImporterNormals.Import;
        importer.meshCompression = ModelImporterMeshCompression.Off;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
    }

    /// <summary>动画面解析在 OnPreprocessAnimation 阶段才就绪：把 Blender 的 take 统一改名并设循环。</summary>
    private void OnPreprocessAnimation()
    {
        if (!assetPath.StartsWith(ModelFolder) || !assetPath.EndsWith(".fbx"))
        {
            return;
        }

        ModelImporter importer = (ModelImporter)assetImporter;
        ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
        if (clips == null || clips.Length == 0)
        {
            return;
        }

        bool changed = false;
        for (int i = 0; i < clips.Length; i++)
        {
            ModelImporterClipAnimation clip = clips[i];
            string key = (clip.name + "|" + clip.takeName).ToLowerInvariant();
            string mapped = MapClipName(key);
            if (mapped != null)
            {
                clip.name = mapped;
                clip.loopTime = true;
                changed = true;
            }
        }

        if (changed)
        {
            importer.clipAnimations = clips;
        }
    }

    /// <summary>Blender 的 take 名 → 统一 clip 名（"siteat" 必须先于 "sit" 判断）。</summary>
    private static readonly string[][] ClipNameMap =
    {
        new[] { "siteat", "SitEat" },
        new[] { "pourwater", "PourWater" },
        new[] { "pourtea", "PourTea" },
        new[] { "climb", "Climb" },
        new[] { "carry", "Carry" },
        new[] { "serve", "Serve" },
        new[] { "cook", "Cook" },
        new[] { "bow", "Bow" },
        new[] { "wipe", "Wipe" },
        new[] { "sit", "Sit" },
        new[] { "walk", "Walk" },
        new[] { "idle", "Idle" },
    };

    private static string MapClipName(string key)
    {
        for (int i = 0; i < ClipNameMap.Length; i++)
        {
            if (key.Contains(ClipNameMap[i][0]))
            {
                return ClipNameMap[i][1];
            }
        }

        return null;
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
            Debug.LogWarning($"[CharacterModelPostprocessor] {assetPath} 用到未知材质「{material.name}」，退回导入器默认。");
        }
        return palette;
    }
}
