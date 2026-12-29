using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 按区扩建自检（V2：大堂 9×9→11×11、二楼 9×9→11×11、后院 5×5→7×7，每区各 2 次）。
/// 菜单：Tools/客栈/自检 按区扩建。
///
/// 只查「改了不报错但会坏」的东西：
/// 1) 基准尺寸与每区上限来自 InnConfig 默认值（9×9 / 9×9 / 5×5、2 次、每次 +1）；
/// 2) 扩一个区只动那个区的网格，另外两区尺寸不变；
/// 3) 价格按三区累计次数递增（80 / 120 / 160 / 200 / 240 / 280），到该区上限拒绝且不扣款；
/// 4) 银两不足拒绝且不扣款；
/// 5) 「当前区」口径：切区后 CurrentSize / IsMaxed / 不传区的 TryExpand 都跟着当前区走；
/// 6) 缩回基准（F8 ResetSession 的 Expand 负增量路径）能把次数归零。
/// </summary>
public static class InnZoneExpansionSelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 按区扩建")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckConfigDefaults();
        CheckPerZoneExpansion();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== 按区扩建自检 ===");
        sb.AppendLine($"通过 {passed} 项，失败 {failures.Count} 项");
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

    private static void CheckConfigDefaults()
    {
        InnConfig config = ScriptableObject.CreateInstance<InnConfig>();
        try
        {
            Check("默认配置：大堂基准 9×9", config.gridSize, new Vector2Int(9, 9));
            Check("默认配置：二楼基准 9×9", config.secondFloorGridSize, new Vector2Int(9, 9));
            Check("默认配置：后院基准 5×5", config.courtyardGridSize, new Vector2Int(5, 5));
            Check("默认配置：每区最多扩建 2 次", config.expandMaxTimes, 2);
            Check("默认配置：每次扩建 +1 格", config.expandStep, 1);
            Check("默认配置：首扩 80 两、每次 +40", config.expandCost, 80);
        }
        finally
        {
            Object.DestroyImmediate(config);
        }
    }

    private static void CheckPerZoneExpansion()
    {
        GameObject hallGo = new GameObject("ExpansionTest_HallGrid");
        GameObject managerGo = new GameObject("ExpansionTest_Zones");
        GameObject expansionGo = new GameObject("ExpansionTest_Expansion");
        GameObject walletGo = new GameObject("ExpansionTest_Wallet");
        InnConfig config = ScriptableObject.CreateInstance<InnConfig>();
        try
        {
            GridSystem hallGrid = hallGo.AddComponent<GridSystem>();
            hallGrid.cellSize = 1f;
            hallGrid.gridSize = new Vector2Int(9, 9);
            hallGrid.gridOrigin = Vector2.zero;
            hallGrid.entryCell = Vector2Int.zero;

            InnZoneManager manager = managerGo.AddComponent<InnZoneManager>();
            SerializedObject mso = new SerializedObject(manager);
            mso.FindProperty("hallGrid").objectReferenceValue = hallGrid;
            mso.ApplyModifiedPropertiesWithoutUndo();
            manager.BuildZones();

            PlayerWallet wallet = walletGo.AddComponent<PlayerWallet>();
            SerializedObject wso = new SerializedObject(wallet);
            wso.FindProperty("silver").intValue = 1000;
            wso.ApplyModifiedPropertiesWithoutUndo();

            InnExpansion expansion = expansionGo.AddComponent<InnExpansion>();
            SerializedObject eso = new SerializedObject(expansion);
            eso.FindProperty("gridSystem").objectReferenceValue = hallGrid;
            eso.FindProperty("zoneManager").objectReferenceValue = manager;
            eso.FindProperty("wallet").objectReferenceValue = wallet;
            eso.FindProperty("config").objectReferenceValue = config;
            eso.ApplyModifiedPropertiesWithoutUndo();

            GridSystem hall = manager.GetGrid(InnZoneId.Hall);
            GridSystem second = manager.GetGrid(InnZoneId.SecondFloor);
            GridSystem yard = manager.GetGrid(InnZoneId.Courtyard);

            Check("起点：大堂 9×9 / 二楼 9×9 / 后院 5×5",
                hall.gridSize == new Vector2Int(9, 9)
                && second.gridSize == new Vector2Int(9, 9)
                && yard.gridSize == new Vector2Int(5, 5));
            Check("起点：当前区 = 大堂", expansion.CurrentZoneId == InnZoneId.Hall);
            Check("起点：当前尺寸 9×9", expansion.CurrentSize, new Vector2Int(9, 9));
            Check("起点：三区累计扩建 0 次", expansion.ExpandCount, 0);
            Check("起点：首扩 80 两", expansion.NextCost, 80);
            Check("起点：可扩建", expansion.CanExpand);

            // 1) 二楼扩建：只动二楼
            bool ok1 = expansion.TryExpand(InnZoneId.SecondFloor, out string msg1);
            Check("二楼扩建成功", ok1);
            Check("二楼 9×9 → 10×10", second.gridSize, new Vector2Int(10, 10));
            Check("大堂不受影响仍是 9×9", hall.gridSize, new Vector2Int(9, 9));
            Check("后院不受影响仍是 5×5", yard.gridSize, new Vector2Int(5, 5));
            Check("扣款 80 → 余额 920", wallet.Silver, 920);
            Check("二楼扩建次数 1", expansion.ZoneExpandCount(InnZoneId.SecondFloor), 1);
            Check("大堂扩建次数仍是 0", expansion.ZoneExpandCount(InnZoneId.Hall), 0);
            Check("三区累计 1 次", expansion.ExpandCount, 1);
            Check("下次价格 120（按累计次数涨）", expansion.NextCost, 120);
            Check("文案带区名与尺寸变化", msg1.Contains("二楼扩建完成 9×9 → 10×10"));

            // 2) 切到二楼：当前区尺寸跟区走，扩到上限
            manager.Switch(InnZoneId.SecondFloor);
            Check("切二楼后当前区 = 二楼", expansion.CurrentZoneId == InnZoneId.SecondFloor);
            Check("切二楼后当前尺寸 10×10", expansion.CurrentSize, new Vector2Int(10, 10));
            Check("二楼未满", !expansion.IsMaxed);
            Check("不传区扩的是当前区（二楼）",
                expansion.TryExpand(out string msg2) && second.gridSize == new Vector2Int(11, 11));
            Check("二楼再到 11×11 扣款 120 → 余额 800", wallet.Silver, 800);
            Check("文案写二楼 10×10 → 11×11", msg2.Contains("二楼扩建完成 10×10 → 11×11"));
            Check("二楼到上限", expansion.IsMaxed && !expansion.CanExpand);
            Check("二楼到上限后拒绝且不扣款",
                !expansion.TryExpand(out string msg3) && wallet.Silver == 800);
            Check("上限文案写区名与尺寸", msg3.Contains("二楼已到扩建上限（11×11）"));
            Check("后院仍 5×5（切区不影响别的区）", yard.gridSize == new Vector2Int(5, 5));

            // 3) 大堂 9→10→11（第 3 次 160、第 4 次 200）
            manager.Switch(InnZoneId.Hall);
            Check("切回大堂当前尺寸 9×9", expansion.CurrentSize, new Vector2Int(9, 9));
            Check("大堂首次扩建", expansion.TryExpand(out _) && hall.gridSize == new Vector2Int(10, 10));
            Check("大堂第二次扩建", expansion.TryExpand(out _) && hall.gridSize == new Vector2Int(11, 11));
            Check("大堂到 11×11 上限", expansion.IsMaxed && !expansion.CanExpand);
            Check("余额 1000-80-120-160-200=440", wallet.Silver, 440);
            Check("三区累计 4 次", expansion.ExpandCount, 4);
            Check("下次价格 240", expansion.NextCost, 240);

            // 4) 后院 5→6（240 两）→ 再扩要 280 但只剩 200 → 银两不足不扣款
            manager.Switch(InnZoneId.Courtyard);
            Check("切后院当前尺寸 5×5", expansion.CurrentSize, new Vector2Int(5, 5));
            Check("后院首次扩建（240 两）",
                expansion.TryExpand(out _) && yard.gridSize == new Vector2Int(6, 6));
            Check("余额 440-240=200", wallet.Silver, 200);
            Check("下次价格 280", expansion.NextCost, 280);
            Check("银两不足拒绝且不扣款",
                !expansion.TryExpand(out string msg4) && yard.gridSize == new Vector2Int(6, 6) && wallet.Silver == 200);
            Check("银两不足文案", msg4.Contains("银两不足"));

            // 5) 缩回基准（F8 的 Expand 负增量路径）→ 次数归零、价格回到首扩
            second.Expand(9 - second.gridSize.x, 9 - second.gridSize.y);
            Check("二楼可缩回 9×9 基准（F8 路径）", second.gridSize, new Vector2Int(9, 9));
            Check("缩回后二楼扩建次数归零", expansion.ZoneExpandCount(InnZoneId.SecondFloor), 0);
        }
        finally
        {
            Object.DestroyImmediate(expansionGo);
            Object.DestroyImmediate(walletGo);
            Object.DestroyImmediate(managerGo);
            Object.DestroyImmediate(hallGo);
            Object.DestroyImmediate(config);
        }
    }

    private static void Check(string label, object actual, object expected)
    {
        if (Equals(actual, expected))
        {
            passed++;
            return;
        }

        failures.Add($"{label}：期望 {expected}，实际 {actual}");
    }

    private static void Check(string label, bool condition)
    {
        if (condition)
        {
            passed++;
            return;
        }

        failures.Add(label);
    }
}
