using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 满意度口碑自检（v1.1 方向一）。菜单：Tools/客栈/自检 满意度口碑。
///
/// 这组断言只查两件「改坏也不报错」的事：
/// 1) InnConfig 里五个月子（高低线 / 赏钱 / 加扣声誉）还在、关系合理（高线 > 基准 60 > 低线）；
/// 2) 纯函数规则在边界上的取舍（高线含等号、低线含等号、中间段不奖不罚）。
/// 真正的接入（开盘重置、接待赏钱、日结结算）由离线断言和仿真表兜底，这里不重复。
/// </summary>
public static class InnSatisfactionSelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 满意度口碑")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckConfig();
        CheckRules();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== 满意度口碑自检 ===");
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

    private static void CheckConfig()
    {
        InnConfig config = Resources.Load<InnConfig>("InnConfig");
        Check("InnConfig 可加载", config != null);
        if (config == null)
        {
            return;
        }

        Check("满意线高于基准 60", config.satisfactionHighLine > 60f);
        Check("不满线低于基准 60", config.satisfactionLowLine < 60f);
        Check("满意线高于不满线", config.satisfactionHighLine > config.satisfactionLowLine);
        Check("赏钱非负", config.satisfactionTip >= 0);
        Check("口碑好加声誉非负", config.satisfactionHighRepBonus >= 0);
        Check("口碑差扣声誉非负", config.satisfactionLowRepPenalty >= 0);
    }

    private static void CheckRules()
    {
        const float high = 80f;
        const float low = 40f;

        Check("中间段声誉不变", InnSatisfactionRules.ReputationDelta(60f, high, low, 2, 2) == 0);
        Check("高线含等号 +2", InnSatisfactionRules.ReputationDelta(high, high, low, 2, 2) == 2);
        Check("差 0.1 不加", InnSatisfactionRules.ReputationDelta(high - 0.1f, high, low, 2, 2) == 0);
        Check("低线含等号 -2", InnSatisfactionRules.ReputationDelta(low, high, low, 2, 2) == -2);
        Check("高 0.1 不扣", InnSatisfactionRules.ReputationDelta(low + 0.1f, high, low, 2, 2) == 0);
        Check("高线触发赏钱", InnSatisfactionRules.TipBonus(high, high, 1) == 1);
        Check("未到高线无赏钱", InnSatisfactionRules.TipBonus(high - 0.1f, high, 1) == 0);
        Check("赏钱配置为 0 时不给", InnSatisfactionRules.TipBonus(high + 5f, high, 0) == 0);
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
