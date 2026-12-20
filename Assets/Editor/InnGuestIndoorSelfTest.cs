using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 客人进屋自检（v1.1 方向九，第一段：走到座位 / 床边）。菜单：Tools/客栈/自检 客人进屋。
///
/// 只查「改坏也不报错」的两件事：
/// 1) 纯规则层：四邻格候选与排序、到点 / 卡住 / 超时阈值、餐桌位账本先占先得；
/// 2) 烘焙 NavMesh 在、且入口格真的可行走（客人从门口起步得先能站上 NavMesh）。
/// 真正的接入（点菜去座位 / 没点菜回房 / 走不到就地开吃）由离线断言与 Unity 实跑兜底。
/// </summary>
public static class InnGuestIndoorSelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 客人进屋")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckSideCells();
        CheckWalkRules();
        CheckSeatLedger();
        CheckNavMesh();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== 客人进屋自检 ===");
        sb.AppendLine($"通过 {passed}，失败 {failures.Count}");
        for (int i = 0; i < failures.Count; i++)
        {
            sb.AppendLine("  ✗ " + failures[i]);
        }

        if (failures.Count == 0)
        {
            Debug.Log(sb.ToString());
        }
        else
        {
            Debug.LogError(sb.ToString());
        }
    }

    private static void CheckSideCells()
    {
        // 1×1 椅子在 (2,2)、5×5 网格、入口 (0,0)：四个四邻格，按到入口距离从近到远，同距按 x 再按 z
        List<InnCell> chair = InnGuestIndoorRules.SideCells(2, 2, 1, 1, 5, 5, 0, 0);
        Check("椅子四邻格有 4 个", chair.Count == 4);
        if (chair.Count == 4)
        {
            Check("椅子邻格最近是 (1,2)", chair[0].x == 1 && chair[0].z == 2);
            Check("椅子邻格次近是 (2,1)", chair[1].x == 2 && chair[1].z == 1);
            Check("椅子邻格第三是 (2,3)", chair[2].x == 2 && chair[2].z == 3);
            Check("椅子邻格最远是 (3,2)", chair[3].x == 3 && chair[3].z == 2);
            for (int i = 0; i < chair.Count; i++)
            {
                Check("椅子邻格不含自己", !(chair[i].x == 2 && chair[i].z == 2));
            }
        }

        // 1×2 床在 (2,2)：上下左右共 6 格，不含对角
        List<InnCell> bed = InnGuestIndoorRules.SideCells(2, 2, 1, 2, 5, 5, 0, 0);
        Check("床四邻格有 6 个", bed.Count == 6);
        if (bed.Count == 6)
        {
            Check("床邻格最近是 (1,2)", bed[0].x == 1 && bed[0].z == 2);
            Check("床邻格次近是 (2,1)", bed[1].x == 2 && bed[1].z == 1);
            Check("床邻格第三是 (1,3)", bed[2].x == 1 && bed[2].z == 3);
            Check("床邻格最远是 (3,3)", bed[5].x == 3 && bed[5].z == 3);
        }

        // 贴着网格左下角的床：网格外的邻格必须剔掉（网格外没有地板可走）
        List<InnCell> corner = InnGuestIndoorRules.SideCells(0, 0, 1, 1, 5, 5, 0, 0);
        Check("角落家具邻格只剩网格内 2 个", corner.Count == 2);
        if (corner.Count == 2)
        {
            Check("角落邻格先 (0,1)", corner[0].x == 0 && corner[0].z == 1);
            Check("角落邻格后 (1,0)", corner[1].x == 1 && corner[1].z == 0);
        }
    }

    private static void CheckWalkRules()
    {
        Check("到了：剩余 0.35 停距 0.35", InnGuestIndoorRules.Arrived(0.35f, 0.35f));
        Check("到了：剩余 0.40 停距 0.35（容差内）", InnGuestIndoorRules.Arrived(0.40f, 0.35f));
        Check("没到：剩余 0.45 停距 0.35", !InnGuestIndoorRules.Arrived(0.45f, 0.35f));

        Check("位移 0.04 算在走", InnGuestIndoorRules.CountsAsMove(0.04f, 0f));
        Check("位移 (0.03,0.03) 算在走", InnGuestIndoorRules.CountsAsMove(0.03f, 0.03f));
        Check("位移 (0.02,0.02) 不算走", !InnGuestIndoorRules.CountsAsMove(0.02f, 0.02f));
        Check("原地不动不算走", !InnGuestIndoorRules.CountsAsMove(0f, 0f));

        Check("超时 8 秒放弃", InnGuestIndoorRules.ShouldGiveUp(InnGuestIndoorRules.WalkTimeoutSeconds, 0f));
        Check("没超时不放弃", !InnGuestIndoorRules.ShouldGiveUp(InnGuestIndoorRules.WalkTimeoutSeconds - 0.1f, 0f));
        Check("卡住 1.6 秒放弃", InnGuestIndoorRules.ShouldGiveUp(1f, InnGuestIndoorRules.StuckSeconds));
        Check("卡住 1.5 秒不放弃", !InnGuestIndoorRules.ShouldGiveUp(1f, InnGuestIndoorRules.StuckSeconds - 0.1f));
    }

    private static void CheckSeatLedger()
    {
        InnSeatLedger ledger = new InnSeatLedger();
        Check("空座位能占", ledger.TryTake("seat_1_1"));
        Check("同一座位不能重复占", !ledger.TryTake("seat_1_1"));
        Check("已占数 1", ledger.Taken == 1);
        Check("已占查询为真", ledger.IsTaken("seat_1_1"));
        Check("空 key 不能占", !ledger.TryTake(""));
        Check("空 key 不算已占", !ledger.IsTaken(null));

        ledger.Release("seat_1_1");
        Check("释放后能再占", ledger.TryTake("seat_1_1"));
        ledger.Release(null);
        ledger.Reset();
        Check("Reset 后清零", ledger.Taken == 0);
    }

    private static void CheckNavMesh()
    {
        NavMeshData data = Resources.Load<NavMeshData>(InnNavMesh.ResourcePath);
        if (data == null)
        {
            failures.Add("烘焙资产缺失：跑菜单 Tools/客栈/烘焙地面 NavMesh（客人会退回门口开吃）");
            return;
        }

        passed++;
        NavMeshDataInstance probe = NavMesh.AddNavMeshData(data);
        try
        {
            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            bool walkable = tri.indices != null && tri.indices.Length >= 3;
            Check("NavMesh 有可行走面", walkable);

            GridSystem grid = Object.FindObjectOfType<GridSystem>();
            if (grid != null)
            {
                Vector3 entry = grid.EntryWorldPosition;
                Check("入口格在 NavMesh 上", NavMesh.SamplePosition(entry, out _, 0.5f, NavMesh.AllAreas));
                Vector3 outside = entry + new Vector3(-grid.cellSize, 0f, -grid.cellSize) * 1.2f;
                Check("门外出生点在 NavMesh 上", NavMesh.SamplePosition(outside, out _, 0.5f, NavMesh.AllAreas));
            }
            else
            {
                failures.Add("场景里找不到 GridSystem（跳过入口 NavMesh 采样检查）");
            }
        }
        finally
        {
            if (probe.valid)
            {
                probe.Remove();
            }
        }
    }

    private static void Check(string name, bool ok)
    {
        if (ok)
        {
            passed++;
        }
        else
        {
            failures.Add(name);
        }
    }
}
