using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 性能与平衡自检（v1.0 第 23 周）。菜单：Tools/客栈/自检 性能与平衡。
///
/// 这一周改的东西有一半"改坏也不报错"：池子租还错位只是重开一局后看到两个客人重叠；
/// 气泡没挂到共享 Canvas 只是白花 20 次绘制；声誉递减系数写错只是第 3 天就顶满。
/// 所以断言分四组：
/// 1) 帧时间统计口径（窗口、最差帧、超预算比例）；
/// 2) 客人对象池的租还语义（同一个对象、计数不涨、池不越界）；
/// 3) 气泡合批的结构事实（没有独立 Canvas、父节点是共享 Canvas）；
/// 4) 数值五项：声誉上限与递减、势力敌对线、跑堂卡住阈值。
/// </summary>
public static class InnPerfSelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 性能与平衡")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckPerfStats();
        CheckPool();
        CheckBubbleSharing();
        CheckNumbers();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== 性能与平衡自检 ===");
        sb.AppendLine($"通过 {passed}，失败 {failures.Count}");
        if (failures.Count > 0)
        {
            for (int i = 0; i < failures.Count; i++)
            {
                sb.AppendLine("  ✗ " + failures[i]);
            }
            Debug.LogError(sb.ToString());
        }
        else
        {
            Debug.Log(sb.ToString());
        }
    }

    // ── 1. 帧时间统计 ──────────────────────────────────────

    private static void CheckPerfStats()
    {
        InnPerfStats stats = new InnPerfStats(30);
        Check("空窗口中位数为 0", stats.Percentile(0.5f), 0f);

        for (int i = 0; i < 30; i++)
        {
            stats.Sample(1f / 60f);
        }

        CheckNear("60 帧均值 16.67ms", stats.AverageMs, 1000f / 60f, 0.01f);
        CheckNear("FPS 反算 60", stats.Fps, 60f, 0.1f);
        Check("全 60 帧不超预算", stats.OverBudgetRatio(17f), 0f);

        stats.Reset();
        // 10ms / 50ms / 10ms：只有中间那帧超过 16.67ms，超预算占 1/3
        stats.Sample(0.01f);
        stats.Sample(0.05f);
        stats.Sample(0.01f);
        CheckNear("最差帧取 p99", stats.WorstMs, 50f, 0.01f);
        CheckNear("超 16.7ms 占 1/3", stats.OverBudgetRatio(1000f / 60f), 1f / 3f, 0.001f);

        stats.Reset();
        stats.Sample(0f);
        stats.Sample(-1f);
        Check("零/负帧时被丢弃", stats.Count, 0);

        InnPerfStats big = new InnPerfStats(10);
        for (int i = 0; i < 50; i++)
        {
            big.Sample(0.02f);
        }
        Check("窗口封顶在 capacity", big.Count, 10);
    }

    // ── 2. 客人对象池 ──────────────────────────────────────

    private static void CheckPool()
    {
        // 先清池：上一次自检留下的待复用对象会让「首租要真造一个」随机失败
        InnGuestPool.ResetForNewSession();

        int idleBefore = InnGuestPool.IdleCount;
        int createdBefore = InnGuestPool.CreatedCount;

        Guest first = InnGuestPool.Rent();
        Check("租到非空客人", first != null, true);
        Check("租出后不在池里", InnGuestPool.IdleCount, idleBefore);
        Check("首租要真造一个", InnGuestPool.CreatedCount, createdBefore + 1);

        InnGuestPool.Return(first);
        Check("还回后池 +1", InnGuestPool.IdleCount, idleBefore + 1);

        Guest second = InnGuestPool.Rent();
        Check("复用同一个对象", ReferenceEquals(first, second), true);
        Check("复用时不再新建", InnGuestPool.CreatedCount, createdBefore + 1);

        InnGuestPool.Return(second);
        InnGuestPool.ResetForNewSession();
        Check("清空池", InnGuestPool.IdleCount, 0);

        // 池根是编辑器里临时造的，清掉免得留在场景
        GameObject poolRoot = GameObject.Find("GuestPool");
        if (poolRoot != null)
        {
            Object.DestroyImmediate(poolRoot);
        }
    }

    // ── 3. 气泡合批 ────────────────────────────────────────

    private static void CheckBubbleSharing()
    {
        GameObject ownerGo = new GameObject("TestGuest");
        GuestBubble bubble = GuestBubble.Create(ownerGo.transform, 1.6f);

        // 用 Unity 的 == 判空（UnityEngine.Object 的 null 语义不能用 object.Equals 比）
        Check("气泡不再自带 Canvas", bubble.GetComponent<Canvas>() == null, true);
        Check("气泡挂在共享 Canvas 下", bubble.transform.parent, GuestBubbleCanvas.Root);
        Check("共享 Canvas 是唯一的", GuestBubbleCanvas.Instance != null, true);

        bubble.SetContent("测试", "需要屏风", Color.white);
        bubble.SetVisible(true);
        Check("可见时进更新列表", GuestBubbleCanvas.BubbleCount > 0, true);

        bubble.SetVisible(false);
        Check("隐藏时退出更新列表", GuestBubbleCanvas.BubbleCount, 0);
        Check("隐藏后对象失活", bubble.gameObject.activeSelf, false);

        bubble.Dispose();
        Object.DestroyImmediate(ownerGo);

        GameObject canvasRoot = GameObject.Find("GuestBubbleCanvas");
        if (canvasRoot != null)
        {
            Object.DestroyImmediate(canvasRoot);
        }
    }

    // ── 4. 数值五项 ────────────────────────────────────────

    private static void CheckNumbers()
    {
        Check("声誉上限 120", InnReputation.Max, 120f);
        Check("开局声誉 50", InnReputation.Initial, 50f);

        InnReputation low = new InnReputation(50f);
        float lowGain = low.OnServed();

        InnReputation high = new InnReputation(110f);
        float highGain = high.OnServed();

        Check("越高涨得越慢", highGain < lowGain, true);
        Check("低段仍接近 1.5", lowGain > 1f, true);

        InnReputation full = new InnReputation(InnReputation.Max);
        Check("顶满后不再涨", full.OnServed(), 0f);

        Check("100 是名动一方", InnReputation.Tier(100f), "名动一方");
        Check("80 是小有名气", InnReputation.Tier(80f), "小有名气");
        Check("50 是初露头角", InnReputation.Tier(50f), "初露头角");
        // 第 23 周门槛等比放大：≥48 初露头角、≥32 平平无奇、<32 声名狼藉
        Check("35 是平平无奇", InnReputation.Tier(35f), "平平无奇");
        Check("30 是声名狼藉", InnReputation.Tier(30f), "声名狼藉");

        Check("敌对线 -20", InnFavor.HostileAt, -20);
        Check("-22 判敌对", InnFavor.TierOf(-22) == FavorTier.Hostile, true);
        Check("-19 判冷淡", InnFavor.TierOf(-19) == FavorTier.Cold, true);

        Check("无位移不放弃", InnWaiterStuckRules.ShouldAbandon(2.4f), false);
        Check("2.5 秒放弃", InnWaiterStuckRules.ShouldAbandon(2.5f), true);
        Check("连卡两次重新落位", InnWaiterStuckRules.ShouldWarp(2), true);
    }

    private static void Check(string label, object actual, object expected)
    {
        if (Equals(actual, expected))
        {
            passed++;
            return;
        }

        failures.Add($"{label}: 期望 {expected}，实际 {actual}");
    }

    private static void CheckNear(string label, float actual, float expected, float tolerance)
    {
        if (Mathf.Abs(actual - expected) <= tolerance)
        {
            passed++;
            return;
        }

        failures.Add($"{label}: 期望 {expected}±{tolerance}，实际 {actual}");
    }
}
