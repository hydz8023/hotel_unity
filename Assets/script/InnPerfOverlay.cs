using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 运行时性能浮层（v1.0 第 23 周）。
///
/// 排期里"稳定 60fps（中画质）"这条验收，在第 22 周结束时是**无法判定**的：
/// 全工程没有帧率测量，vSync 又硬编码为开。这个组件就是补那把尺子：
/// 帧率 / 平均帧时间 / 最差帧 / 超预算比例 / 每帧 GC / 同屏客数，一屏看完。
///
/// 设计约束：
/// - **默认开着**：不打开的东西没有人会用。F11 可隐藏，不挡操作（射线穿透，无 GraphicRaycaster）。
/// - **采样零分配**：文本 0.25 秒刷一次，统计全走预分配环形缓冲。
/// - **不改玩法**：只读导演与设置，不推进时间、不加钱、不动客流。
/// - F12 是压力入口：把同屏客数刷到 20（第 23 周确认的压力口径）。
/// </summary>
public class InnPerfOverlay : MonoBehaviour
{
    private const KeyCode ToggleKey = KeyCode.F11;
    private const KeyCode StressKey = KeyCode.F12;

    /// <summary>压力口径：同屏 20 客。日客流上限 23 位/日、到店间隔 20–35 秒，正常只有 2–4 位同屏。</summary>
    private const int StressGuestTarget = 20;

    /// <summary>60fps 的帧预算。超预算比例比平均帧率更能说明"是不是一直在掉"。60fps 预算 16.7ms。</summary>
    private const float BudgetMs = 1000f / 60f;

    private const float RedrawInterval = 0.25f;
    private const float GcWindow = 0.5f;

    private static InnPerfOverlay instance;

    private readonly InnPerfStats stats = new InnPerfStats();
    private Canvas uiCanvas;
    private Text label;
    private bool built;
    private bool visible = true;
    private float nextRedrawAt;

    private long gcWindowStartBytes;
    private float gcWindowStartAt;
    private float gcKbPerFrame;
    private bool gcAvailable = true;
    private bool gcProbed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        Ensure();
    }

    public static InnPerfOverlay Ensure()
    {
        if (instance != null)
        {
            return instance;
        }

        GameObject go = new GameObject("InnPerfOverlay");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<InnPerfOverlay>();
        return instance;
    }

    private void Update()
    {
        // 用 unscaled：倍速/暂停时也得反映真实渲染成本
        stats.Sample(Time.unscaledDeltaTime);
        TrackGc();

        if (Input.GetKeyDown(ToggleKey))
        {
            SetVisible(!visible);
        }

        if (Input.GetKeyDown(StressKey))
        {
            SpawnStressGuests();
        }

        if (!visible)
        {
            return;
        }

        EnsureBuilt();
        if (Time.unscaledTime >= nextRedrawAt)
        {
            nextRedrawAt = Time.unscaledTime + RedrawInterval;
            Redraw();
        }
    }

    private void SetVisible(bool value)
    {
        visible = value;
        EnsureBuilt();
        if (uiCanvas != null)
        {
            uiCanvas.enabled = value;
        }
    }

    private void TrackGc()
    {
        if (!gcProbed)
        {
            gcProbed = true;
            try
            {
                gcWindowStartBytes = GC.GetAllocatedBytesForCurrentThread();
            }
            catch (Exception)
            {
                gcAvailable = false;   // 老运行时没有这个 API：不显示，不影响其它指标
            }

            gcWindowStartAt = Time.unscaledTime;
            return;
        }

        if (!gcAvailable)
        {
            return;
        }

        float elapsed = Time.unscaledTime - gcWindowStartAt;
        if (elapsed < GcWindow)
        {
            return;
        }

        long now = GC.GetAllocatedBytesForCurrentThread();
        long bytes = now - gcWindowStartBytes;
        int frames = Mathf.Max(1, Mathf.RoundToInt(elapsed / Mathf.Max(0.0001f, stats.AverageMs / 1000f)));
        gcKbPerFrame = bytes / 1024f / frames;
        gcWindowStartBytes = now;
        gcWindowStartAt = Time.unscaledTime;
    }

    /// <summary>压力入口：不足 20 位就补到 20 位。只在营业中有效（导演自己会拒）。</summary>
    private void SpawnStressGuests()
    {
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return;
        }

        int before = director.ActiveGuestCount;
        int want = StressGuestTarget - before;
        if (want <= 0)
        {
            UIToast.Show($"同屏已有 {before} 位客（压力口径 {StressGuestTarget}）", 3f);
            return;
        }

        int added = director.DebugSpawnGuests(want);
        if (added > 0)
        {
            UIToast.Show($"压力测试：补了 {added} 位客，同屏 {director.ActiveGuestCount}", 3f);
        }
        else
        {
            UIToast.Show("压力测试要在营业中按 F12", 3f);
        }
    }

    private void Redraw()
    {
        if (label == null)
        {
            return;
        }

        float avg = stats.AverageMs;
        float fps = stats.Fps;
        float worst = stats.WorstMs;
        float over = stats.OverBudgetRatio(BudgetMs) * 100f;

        int guests = InnDirector.Instance != null ? InnDirector.Instance.ActiveGuestCount : 0;
        string quality = InnSettings.QualityAt(InnSettingsStore.CurrentQuality).name;
        string vsync = InnSettingsStore.VSyncEnabled ? "开" : "关";
        string gc = gcAvailable ? $"{gcKbPerFrame:0.0}KB/帧" : "不可用";

        label.text =
            $"FPS {fps:0.0}   {avg:0.0}ms   最差 {worst:0.0}ms   超16.7ms {over:0}%\n" +
            $"GC {gc}   同屏客 {guests}   画质 {quality}   vsync {vsync}\n" +
            "F11 隐藏   F12 刷到 20 客";
    }

    private void EnsureBuilt()
    {
        if (built)
        {
            return;
        }

        built = true;

        GameObject canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);
        canvasGo.layer = 5;   // UI 层

        uiCanvas = canvasGo.GetComponent<Canvas>();
        uiCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        uiCanvas.sortingOrder = 500;   // 压在 HUD 之上：调试信息不该被面板盖住

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = 1f;

        GameObject textGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
        textGo.layer = 5;
        textGo.transform.SetParent(canvasGo.transform, false);

        RectTransform rect = (RectTransform)textGo.transform;
        rect.anchorMin = new Vector2(1f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 1f);
        rect.sizeDelta = new Vector2(420f, 84f);
        rect.anchoredPosition = new Vector2(-12f, -12f);

        label = textGo.GetComponent<Text>();
        label.font = UIFontFallback.Resolve();
        label.fontSize = 15;
        label.alignment = TextAnchor.UpperRight;
        label.color = new Color(0.86f, 0.94f, 0.88f);
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.raycastTarget = false;
        label.supportRichText = false;

        Shadow shadow = textGo.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
        shadow.effectDistance = new Vector2(1f, -1f);

        UIFontFallback.Apply(canvasGo);

        uiCanvas.enabled = visible;
        Redraw();
    }
}
