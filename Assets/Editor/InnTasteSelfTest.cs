using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 菜谱合口味自检（v1.1 方向七）。菜单：Tools/客栈/自检 菜谱合口味。
///
/// 只查「改坏也不报错」的两件事：
/// 1) InnConfig 里两个合口味数值还在、且非负；
/// 2) 纯函数规则在边界上的取舍（家常菜不算、同势力才算、不同势力不算、负配置按 0）。
/// 真正的接入（下单写进订单、上桌才兑现、打烊没赶上不给）由离线断言和仿真表兜底。
/// </summary>
public static class InnTasteSelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 菜谱合口味")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckConfig();
        CheckRules();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== 菜谱合口味自检 ===");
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

        Check("合口味满意度加成非负", config.tasteMatchGain >= 0f);
        Check("合口味赏钱非负", config.tasteMatchTip >= 0);
        Check("合口味满意度加成不盖过一次接待", config.tasteMatchGain <= 10f);
    }

    private static void CheckRules()
    {
        Recipe congee = RecipeCatalog.ById(RecipeCatalog.Congee);        // 家常菜，crowd = None
        Recipe greens = RecipeCatalog.ById(RecipeCatalog.Greens);        // 正派偏爱
        Recipe noodle = RecipeCatalog.ById(RecipeCatalog.Noodle);        // 朝廷偏爱

        Check("家常菜不算合口味", InnTasteRules.Matches(congee, GuestFaction.Orthodox) == false);
        Check("空菜不算合口味", InnTasteRules.Matches(null, GuestFaction.Orthodox) == false);
        Check("同势力算合口味", InnTasteRules.Matches(greens, GuestFaction.Orthodox));
        Check("不同势力不算", InnTasteRules.Matches(greens, GuestFaction.Court) == false);
        Check("旅人没有偏爱菜", InnTasteRules.Matches(greens, GuestFaction.None) == false);

        Check("合口味给赏钱", InnTasteRules.Tip(greens, GuestFaction.Orthodox, 1) == 1);
        Check("不合口味不给赏钱", InnTasteRules.Tip(greens, GuestFaction.Court, 1) == 0);
        Check("家常菜不给赏钱", InnTasteRules.Tip(congee, GuestFaction.None, 1) == 0);
        Check("赏钱配置 0 不给", InnTasteRules.Tip(greens, GuestFaction.Orthodox, 0) == 0);
        Check("负赏钱按 0", InnTasteRules.Tip(greens, GuestFaction.Orthodox, -5) == 0);

        Check("合口味加满意度", InnTasteRules.SatisfactionGain(greens, GuestFaction.Orthodox, 2f) == 2f);
        Check("不合口味不加", InnTasteRules.SatisfactionGain(noodle, GuestFaction.Orthodox, 2f) == 0f);
        Check("负加成按 0", InnTasteRules.SatisfactionGain(greens, GuestFaction.Orthodox, -3f) == 0f);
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
