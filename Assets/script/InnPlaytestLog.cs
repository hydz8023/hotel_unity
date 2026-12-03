using System;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Playtest 埋点：每天结束时把经营数据追加到 CSV，供对照 demo_scope 第 5 节的失败信号。
/// 自动创建（无需改场景），随场景加载初始化；订阅 <see cref="InnDirector.OnDaySettled"/>。
///
/// 落盘位置见 <see cref="FilePath"/>（Windows 为 %USERPROFILE%\AppData\LocalLow\&lt;公司&gt;\&lt;产品&gt;\playtest_log.csv）。
/// 每次启动运行算一个 session，多局数据追加在同一文件里，按 session 列区分。
/// </summary>
public class InnPlaytestLog : MonoBehaviour
{
    private const string FileName = "playtest_log.csv";

    private const string Header =
        "session,day,guests,served,lost,income,expense,silverEnd,satisfaction,gridW,gridH,furnitureCount," +
        "layoutSignature,lostBreakdown,seconds,bedsUsed,bedsTotal,townFlow,rivalStolen,reputation,rivalRep,questsDone,waiterServed";

    /// <summary>关掉后不再写文件（正式包默认保留，便于持续收数据）。</summary>
    [SerializeField] private bool writeLog = true;

    private InnDirector director;
    private string sessionId;

    /// <summary>CSV 的完整路径。</summary>
    public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        GameObject go = new GameObject("[InnPlaytestLog]");
        DontDestroyOnLoad(go);
        go.AddComponent<InnPlaytestLog>();
    }

    private void Awake()
    {
        // 同一秒内多次启动会撞 key，加随机后缀避免混成一组
        sessionId = $"{DateTime.Now:yyyyMMdd_HHmmss}_{UnityEngine.Random.Range(100, 999)}";
    }

    private void Update()
    {
        // InnDirector 可能在场景加载后才出现/被替换，惰性重新订阅
        InnDirector current = InnDirector.Instance;
        if (current == director)
        {
            return;
        }

        if (director != null)
        {
            director.OnDaySettled -= HandleDaySettled;
        }

        director = current;

        if (director != null)
        {
            director.OnDaySettled += HandleDaySettled;
        }
    }

    private void OnDestroy()
    {
        if (director != null)
        {
            director.OnDaySettled -= HandleDaySettled;
        }
    }

    private void HandleDaySettled(InnDayReport report)
    {
        if (!writeLog)
        {
            return;
        }

        try
        {
            bool isNewFile = !File.Exists(FilePath);
            StringBuilder sb = new StringBuilder();

            if (isNewFile)
            {
                sb.Append(Header).Append('\n');
            }

            sb.Append(sessionId).Append(',')
              .Append(report.day).Append(',')
              .Append(report.guests).Append(',')
              .Append(report.served).Append(',')
              .Append(report.lost).Append(',')
              .Append(report.income).Append(',')
              .Append(report.expense).Append(',')
              .Append(report.silverEnd).Append(',')
              .Append(report.satisfaction.ToString("F1")).Append(',')
              .Append(report.gridWidth).Append(',')
              .Append(report.gridHeight).Append(',')
              .Append(report.furnitureCount).Append(',')
              .Append(Escape(report.layoutSignature)).Append(',')
              .Append(Escape(report.lostBreakdown)).Append(',')
              .Append(report.seconds.ToString("F1")).Append(',')
              .Append(report.bedsUsed).Append(',')
              .Append(report.bedsTotal).Append(',')
              .Append(report.townFlow).Append(',')
              .Append(report.rivalStolen).Append(',')
              .Append(report.reputation).Append(',')
              .Append(report.rivalReputation).Append(',')
              .Append(report.questsDone).Append(',')
              .Append(report.waiterServed).Append('\n');

            // UTF-8 BOM 让 Excel 直接打开不乱码；追加写入时不会重复写 BOM
            File.AppendAllText(FilePath, sb.ToString(), new UTF8Encoding(true));
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[InnPlaytestLog] 写入 CSV 失败：{e.Message}");
        }
    }

    /// <summary>用资源管理器打开 CSV 所在目录（Windows/macOS/Linux 均走 shell 默认处理）。</summary>
    public static void OpenFolder()
    {
        string dir = Application.persistentDataPath;
        Debug.Log($"[InnPlaytestLog] 日志目录：{dir}");

        try
        {
            Application.OpenURL("file://" + dir.Replace("\\", "/"));
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[InnPlaytestLog] 无法打开目录：{e.Message}");
        }
    }

    /// <summary>当前日志文件是否已产生。</summary>
    public static bool HasLog => File.Exists(FilePath);

    private static string Escape(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "none";
        }

        return value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
    }
}
