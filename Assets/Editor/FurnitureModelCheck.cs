using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Blender 家具模型自检（菜单：Tools/客栈/自检 家具模型）。
/// 查 21 件 Assets/Models/Furniture/&lt;id&gt;.fbx 是否「能直接当项目家具用」：
/// 1) 每件家具都有对应 FBX，且能加载出网格、面数像件真模型（≥ 80 三角形，不是单块方块）；
/// 2) 占地不超出 FurnitureData.gridSize（允许 6cm 余量）；
/// 3) pivot 居中贴地：包围盒 XZ 中心 ±0.25m 内、底面在 y=0 ±0.03m；
/// 4) 材质全部是 Assets/Materials/Furniture 下的调色板材质（不是 FBX 里嵌的灰色默认材质）。
/// 全绿才写「通过」；报告固定写到 Temp/furniture_model_report.txt（批处理可读）。
/// </summary>
public static class FurnitureModelCheck
{
    private const string ModelFolder = "Assets/Models/Furniture";
    private const string MaterialFolder = "Assets/Materials/Furniture";
    private const string ReportPath = "Temp/furniture_model_report.txt";
    private const int MinTriangles = 80;

    [MenuItem("Tools/客栈/自检 家具模型")]
    public static void Run()
    {
        FurnitureDatabase db = AssetDatabase.LoadAssetAtPath<FurnitureDatabase>("Assets/Data/FurnitureDatabase.asset");
        if (db == null)
        {
            Debug.LogError("[FurnitureModelCheck] 找不到 Assets/Data/FurnitureDatabase.asset");
            return;
        }

        var sb = new StringBuilder();
        sb.AppendLine("=== Blender 家具模型自检 ===");
        int passed = 0;
        int failed = 0;
        var lines = new List<string>();

        for (int i = 0; i < db.allFurniture.Count; i++)
        {
            FurnitureData data = db.allFurniture[i];
            if (data == null || string.IsNullOrEmpty(data.furnitureId))
            {
                continue;
            }

            string id = data.furnitureId;
            string path = $"{ModelFolder}/{id}.fbx";
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (model == null)
            {
                failed++;
                lines.Add($"✗ {id}：缺 FBX（{path}）");
                continue;
            }

            GameObject instance = Object.Instantiate(model);
            try
            {
                string problem = Validate(id, instance, data);
                if (problem == null)
                {
                    passed++;
                    lines.Add($"✓ {id}：{model.GetComponentsInChildren<MeshFilter>().Length} 网格 / {data.gridSize.x}×{data.gridSize.y} 格");
                }
                else
                {
                    failed++;
                    lines.Add($"✗ {id}：{problem}");
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        sb.AppendLine($"通过 {passed} 项，失败 {failed} 项");
        for (int i = 0; i < lines.Count; i++)
        {
            sb.AppendLine("  " + lines[i]);
        }

        Directory.CreateDirectory("Temp");
        File.WriteAllText(ReportPath, sb.ToString());
        if (failed == 0)
        {
            Debug.Log(sb.ToString());
        }
        else
        {
            Debug.LogError(sb.ToString());
        }
    }

    private static string Validate(string id, GameObject instance, FurnitureData data)
    {
        MeshFilter[] filters = instance.GetComponentsInChildren<MeshFilter>();
        Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
        if (filters.Length == 0 || renderers.Length == 0)
        {
            return "没有任何网格（导入失败？）";
        }

        int triangles = 0;
        for (int i = 0; i < filters.Length; i++)
        {
            Mesh mesh = filters[i].sharedMesh;
            if (mesh != null)
            {
                triangles += mesh.triangles.Length / 3;
            }
        }
        if (triangles < MinTriangles)
        {
            return $"面数太少（{triangles} < {MinTriangles}），不像家具模型";
        }

        bool hasBounds = false;
        Bounds bounds = new Bounds();
        var materialProblems = new List<string>();
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (!hasBounds)
            {
                bounds = r.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(r.bounds);
            }

            Material[] mats = r.sharedMaterials;
            for (int m = 0; m < mats.Length; m++)
            {
                Material mat = mats[m];
                if (mat == null)
                {
                    materialProblems.Add("空材质");
                    continue;
                }
                string matPath = AssetDatabase.GetAssetPath(mat);
                if (string.IsNullOrEmpty(matPath) || !matPath.StartsWith(MaterialFolder)
                    || !File.Exists(matPath))
                {
                    materialProblems.Add($"{mat.name} 不是项目调色板材质（{matPath}）");
                }
            }
        }

        if (materialProblems.Count > 0)
        {
            return "材质问题：" + string.Join("；", materialProblems.ToArray());
        }

        float halfX = data.gridSize.x * 0.5f + 0.06f;
        float halfZ = data.gridSize.y * 0.5f + 0.06f;
        if (Mathf.Abs(bounds.center.x) > 0.25f || Mathf.Abs(bounds.center.z) > 0.25f)
        {
            return $"pivot 没居中：包围盒中心 ({bounds.center.x:0.00}, {bounds.center.z:0.00})";
        }
        if (bounds.min.y < -0.03f || bounds.min.y > 0.05f)
        {
            return $"没贴地：最低点 y={bounds.min.y:0.00}";
        }
        if (bounds.max.x > halfX || bounds.min.x < -halfX || bounds.max.z > halfZ || bounds.min.z < -halfZ)
        {
            return $"超出占地 {data.gridSize.x}×{data.gridSize.y} 格：X[{bounds.min.x:0.00},{bounds.max.x:0.00}] Z[{bounds.min.z:0.00},{bounds.max.z:0.00}]";
        }

        return null;
    }
}
