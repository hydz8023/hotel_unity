using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Blender 人物模型自检（菜单：Tools/客栈/自检 人物模型）。
/// 查 14 件 Assets/Models/Characters/&lt;id&gt;.fbx 是否「能直接当项目角色用」：
/// 1) 清单齐全（8 类客人 + 5 岗员工 + 1 类工人），能加载出网格、面数 ≥ 250 三角；
/// 2) pivot 居中贴地：包围盒 XZ 中心 ±0.18m 内、底面在 y=0 附近；
/// 3) 身材尺度合理：高 1.35–2.05m、宽 ≤0.95m、深 ≤0.75m（站得进 1×1 格）；
/// 4) 材质全部是 Assets/Materials/Characters 下的人物调色板材质（不是导入器默认灰材质）。
/// 全绿才写「通过」；报告固定写到 Temp/character_model_report.txt（批处理可读）。
/// </summary>
public static class CharacterModelCheck
{
    private const string ModelFolder = "Assets/Models/Characters";
    private const string MaterialFolder = "Assets/Materials/Characters";
    private const string ReportPath = "Temp/character_model_report.txt";
    private const int MinTriangles = 250;

    private static readonly string[] ExpectedIds =
    {
        "char_guest_traveler", "char_guest_scholar", "char_guest_swordsman", "char_guest_merchant",
        "char_guest_official", "char_guest_escort", "char_guest_beggar", "char_guest_spy",
        "char_staff_waiter", "char_staff_cook", "char_staff_steward", "char_staff_storyteller",
        "char_staff_guard", "char_worker",
    };

    [MenuItem("Tools/客栈/自检 人物模型")]
    public static void Run()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== Blender 人物模型自检 ===");
        int passed = 0;
        int failed = 0;
        var lines = new List<string>();

        for (int i = 0; i < ExpectedIds.Length; i++)
        {
            string id = ExpectedIds[i];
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
                string problem = Validate(instance);
                if (problem == null)
                {
                    passed++;
                    lines.Add($"✓ {id}：{model.GetComponentsInChildren<MeshFilter>().Length} 网格 / {Triangles(instance)} 三角");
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

        // 目录里多出来的 FBX 也提示一句（脚本重跑漏删 / 手放文件）
        if (Directory.Exists(ModelFolder))
        {
            foreach (string file in Directory.GetFiles(ModelFolder, "*.fbx"))
            {
                string id = Path.GetFileNameWithoutExtension(file);
                if (System.Array.IndexOf(ExpectedIds, id) < 0)
                {
                    lines.Add($"! {id}：目录里多出清单外的人物模型（不计入通过数）");
                }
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

    private static int Triangles(GameObject instance)
    {
        int triangles = 0;
        MeshFilter[] filters = instance.GetComponentsInChildren<MeshFilter>();
        for (int i = 0; i < filters.Length; i++)
        {
            Mesh mesh = filters[i].sharedMesh;
            if (mesh != null)
            {
                triangles += mesh.triangles.Length / 3;
            }
        }
        return triangles;
    }

    private static string Validate(GameObject instance)
    {
        MeshFilter[] filters = instance.GetComponentsInChildren<MeshFilter>();
        Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
        if (filters.Length == 0 || renderers.Length == 0)
        {
            return "没有任何网格（导入失败？）";
        }

        int triangles = Triangles(instance);
        if (triangles < MinTriangles)
        {
            return $"面数太少（{triangles} < {MinTriangles}），不像人物模型";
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
                    materialProblems.Add($"{mat.name} 不是人物调色板材质（{matPath}）");
                }
            }
        }

        if (materialProblems.Count > 0)
        {
            return "材质问题：" + string.Join("；", materialProblems.ToArray());
        }

        if (Mathf.Abs(bounds.center.x) > 0.18f || Mathf.Abs(bounds.center.z) > 0.18f)
        {
            return $"pivot 没居中：包围盒中心 ({bounds.center.x:0.00}, {bounds.center.z:0.00})";
        }
        if (bounds.min.y < -0.02f || bounds.min.y > 0.04f)
        {
            return $"没贴地：最低点 y={bounds.min.y:0.00}";
        }
        if (bounds.size.y < 1.35f || bounds.size.y > 2.05f)
        {
            return $"身高不合理：{bounds.size.y:0.00}m（应在 1.35–2.05）";
        }
        if (bounds.size.x > 0.95f)
        {
            return $"太宽：{bounds.size.x:0.00}m（>0.95 会顶到相邻格）";
        }
        if (bounds.size.z > 0.75f)
        {
            return $"太深：{bounds.size.z:0.00}m（>0.75）";
        }
        return null;
    }
}
