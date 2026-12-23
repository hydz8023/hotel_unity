using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 临时工具：一键跑完全部编辑器自检并把结果写到 Temp/selftest_report.txt。
/// 两种触发方式：
///   1) 存在 Temp/run_all_selftests.flag 时，脚本编译后的域重载自动跑一次（跑完删旗标）；
///   2) 菜单 Tools/客栈/自检 全部（汇总）。
/// </summary>
[InitializeOnLoad]
public static class SelfTestRunner
{
    // 用工程根绝对路径：编辑器进程的当前目录不一定是工程根（从 Hub 启动时尤其如此），
    // 写相对路径会出现「旗标放在工程 Temp 下却永远读不到」。
    private static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
    private static string FlagPath => Path.Combine(ProjectRoot, "Temp", "run_all_selftests.flag");
    private static string OutPath => Path.Combine(ProjectRoot, "Temp", "selftest_report.txt");

    static SelfTestRunner()
    {
        EditorApplication.delayCall += TryRunFromFlag;
    }

    /// <summary>
    /// 批处理（-batchMode -executeMethod SelfTestRunner.RunAll）启动时没有打开任何场景，
    /// 建筑 / 寻路 / 烘焙校验依赖 StartScene 里的 GridSystem：没找到就先把 StartScene 打开。
    /// </summary>
    private static void EnsureSceneLoaded()
    {
        if (UnityEngine.Object.FindObjectOfType<GridSystem>() != null)
        {
            return;
        }

        const string scenePath = "Assets/Scene/StartScene.unity";
        if (File.Exists(Path.Combine(ProjectRoot, scenePath)))
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        }
    }

    private static void TryRunFromFlag()
    {
        if (File.Exists(FlagPath))
        {
            try { File.Delete(FlagPath); } catch { }
            RunAll();
        }
    }

    [MenuItem("Tools/客栈/自检 全部（汇总）")]
    public static void RunAll()
    {
        EnsureSceneLoaded();

        StringBuilder report = new StringBuilder();
        report.AppendLine("==== 全量自检汇总 @ " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====");
        report.AppendLine("isPlaying=" + EditorApplication.isPlaying + " isCompiling=" + EditorApplication.isCompiling);
        report.AppendLine();

        string[] names =
        {
            "GridOccupancySelfTest",
            "NeedMatcherSelfTest",
            "RumorBookSelfTest",
            "InnProgressSelfTest",
            "InnFlavorSelfTest",
            "InnPresentationSelfTest",
            "InnStaffSelfTest",
            "InnFurnitureSelfTest",
            "InnKitchenSelfTest",
            "InnRoomSelfTest",
            "InnEconomySelfTest",
            "InnFavorSelfTest",
            "InnPayrollSelfTest",
            "InnStorytellerSelfTest",
            "InnGuardSelfTest",
            "InnCandidateSelfTest",
            "InnRivalsSelfTest",
            "InnForecastSelfTest",
            "InnDifficultySelfTest",
            "InnEventSelfTest",
            "InnNightSelfTest",
            "InnRecipeLabSelfTest",
            "InnSatisfactionSelfTest",
            "InnIntelSelfTest",
            "InnStorySelfTest",
            "InnTasteSelfTest",
            "InnGuestTypesSelfTest",
            "InnGuestIndoorSelfTest",
            "InnStaffSkillSelfTest",
            "InnPerfSelfTest",
            "InnShellSelfTest",
            "InnZoneSelfTest",
            "InnPrepSelfTest",
            "InnSecondFloorSelfTest",
        };

        List<KeyValuePair<LogType, string>> curLogs = new List<KeyValuePair<LogType, string>>();
        Application.LogCallback cb = (cond, stack, type) =>
        {
            curLogs.Add(new KeyValuePair<LogType, string>(type, cond));
        };
        Application.logMessageReceived += cb;

        int totalPass = 0, totalFail = 0, totalCrash = 0;
        StringBuilder details = new StringBuilder();
        try
        {
            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i];
                curLogs.Clear();
                Type type = null;
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    type = asm.GetType(name);
                    if (type != null) break;
                }

                string crash = null;
                if (type == null)
                {
                    crash = "找不到类型 " + name;
                }
                else
                {
                    try
                    {
                        MethodInfo mi = type.GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
                        if (mi == null) crash = "找不到 Run()";
                        else mi.Invoke(null, null);
                    }
                    catch (TargetInvocationException tie)
                    {
                        crash = (tie.InnerException ?? tie).ToString();
                    }
                    catch (Exception ex)
                    {
                        crash = ex.ToString();
                    }
                }

                bool bad = crash != null;
                StringBuilder logText = new StringBuilder();
                foreach (KeyValuePair<LogType, string> kv in curLogs)
                {
                    if (kv.Key == LogType.Error || kv.Key == LogType.Exception || kv.Key == LogType.Assert) bad = true;
                    logText.AppendLine("    [" + kv.Key + "] " + kv.Value.Replace("\r", "").Replace("\n", "\n    "));
                }

                Match m = Regex.Match(logText.ToString(), @"通过\s*(\d+)\s*项[，,]\s*失败\s*(\d+)\s*项");
                int pass = m.Success ? int.Parse(m.Groups[1].Value) : -1;
                int fail = m.Success ? int.Parse(m.Groups[2].Value) : -1;
                if (fail > 0) bad = true;
                if (crash != null) totalCrash++;
                if (bad) totalFail++; else totalPass++;
                if (pass >= 0) report.AppendLine((bad ? "FAIL " : "PASS ") + name + " | 通过 " + pass + "，失败 " + fail);
                else report.AppendLine((bad ? "FAIL " : "PASS ") + name + " | 未解析到统计行");

                details.AppendLine("── " + name + " " + (bad ? "【FAIL】" : "【PASS】"));
                if (crash != null) details.AppendLine("    [CRASH] " + crash);
                if (bad || pass < 0)
                {
                    details.Append(logText);
                }
                details.AppendLine();
            }

            // 附加检查：数据完整性 / 经济体检 / 客栈烘焙校验
            AppendExtra(report, details, "DataIntegrityWindow", "DataIntegrityCheck.BuildReport");
            AppendExtra(report, details, "EconomyCheckWindow", "EconomyCheckWindow.BuildReport");

            curLogs.Clear();
            string shellCrash = null;
            try
            {
                MethodInfo mi = typeof(InnShellBaker).GetMethod("Verify", BindingFlags.Public | BindingFlags.Static);
                mi.Invoke(null, null);
            }
            catch (Exception ex) { shellCrash = ex.ToString(); }
            bool shellBad = shellCrash != null;
            StringBuilder shellLog = new StringBuilder();
            foreach (KeyValuePair<LogType, string> kv in curLogs)
            {
                if (kv.Key == LogType.Error || kv.Key == LogType.Exception || kv.Key == LogType.Assert) shellBad = true;
                shellLog.AppendLine("    [" + kv.Key + "] " + kv.Value.Replace("\r", "").Replace("\n", "\n    "));
            }
            report.AppendLine((shellBad ? "FAIL " : "PASS ") + "InnShellBaker.Verify");
            details.AppendLine("── InnShellBaker.Verify " + (shellBad ? "【FAIL】" : "【PASS】"));
            if (shellCrash != null) details.AppendLine("    [CRASH] " + shellCrash);
            details.Append(shellLog);
            details.AppendLine();
        }
        finally
        {
            Application.logMessageReceived -= cb;
        }

        report.AppendLine();
        report.AppendLine("SUMMARY: 脚本自检 " + (totalPass + totalFail) + " 项 → PASS " + totalPass + " / FAIL " + totalFail + " / CRASH " + totalCrash);
        report.AppendLine();
        report.Append(details);

        try
        {
            File.WriteAllText(OutPath, report.ToString(), new UTF8Encoding(false));
            Debug.Log("[SelfTestRunner] 报告已写出：" + Path.GetFullPath(OutPath));
        }
        catch (Exception ex)
        {
            Debug.LogError("[SelfTestRunner] 写报告失败：" + ex);
        }
    }

    private static void AppendExtra(StringBuilder report, StringBuilder details, string typeName, string label)
    {
        Type t = null;
        foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            t = asm.GetType(typeName);
            if (t != null) break;
        }
        if (t == null)
        {
            report.AppendLine("MISSING " + label);
            return;
        }
        string text = null;
        string err = null;
        try
        {
            MethodInfo mi = t.GetMethod("BuildReport", BindingFlags.NonPublic | BindingFlags.Static);
            text = mi != null ? (string)mi.Invoke(null, null) : null;
        }
        catch (Exception ex) { err = ex.ToString(); }
        if (text == null)
        {
            report.AppendLine("FAIL " + label + " | 未取到报告" + (err != null ? " " + err : ""));
            return;
        }
        bool hasProblem = text.Contains("错误") && !text.Contains("错误 0") && !text.Contains("0 个错误")
                          || text.Contains("❌");
        report.AppendLine((hasProblem ? "CHECK " : "PASS ") + label + " | 报告 " + text.Length + " 字");
        details.AppendLine("── " + label + "（原始报告）");
        details.AppendLine(text);
        details.AppendLine();
    }
}
