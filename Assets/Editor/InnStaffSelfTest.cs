using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 店小二 / 寻路自检（v0.4 第 9 周）。
/// 菜单：Tools/客栈/自检 店小二与寻路
///
/// 三块各自独立验证：
/// 1. 体力模型（InnWaiterStamina）：阈值、clamp、三种恢复速率
/// 2. 选客规则（InnWaiterPick）：最近优先、冷却跳过
/// 3. 家具阻挡（InnObstacle）：尺寸按未旋转格数、carving 开关、组件不重复
///
/// 第 1、2 块是纯 C#，不需要场景；第 3 块会建临时对象，跑完立刻销毁。
/// 寻路本身（agent 会不会绕开家具）只能真跑 —— 那取决于烘焙出来的 NavMesh，
/// 这里只验「烘焙资产在不在」。
/// </summary>
public static class InnStaffSelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 店小二与寻路")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckStamina();
        CheckPick();
        CheckObstacle();
        CheckNavMeshAsset();
        CheckConfig();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== 店小二与寻路自检 ===");
        sb.AppendLine($"通过 {passed}，失败 {failures.Count}");
        if (failures.Count > 0)
        {
            sb.AppendLine();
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

    // ── 体力 ────────────────────────────────────────────
    private static void CheckStamina()
    {
        // 参数取 InnConfig 的默认值：100 上限、每次接待 20、待命 6/s、走路 2/s、歇脚 20/s
        InnWaiterStamina s = new InnWaiterStamina(100f, 20f, 6f, 2f, 20f);

        Check("初始体力满", Mathf.RoundToInt(s.Value), 100);
        Check("初始比例 1", Mathf.RoundToInt(s.Normalized * 100f), 100);
        Check("初始不累", s.IsTired, false);

        s.SpendServing();
        Check("接待一位扣 20", Mathf.RoundToInt(s.Value), 80);

        s.SpendServing();
        s.SpendServing();
        s.SpendServing();
        s.SpendServing();
        Check("连做 5 位见底", Mathf.RoundToInt(s.Value), 0);
        Check("见底不出现负数", s.Value >= 0f, true);
        Check("比例为 0", Mathf.RoundToInt(s.Normalized * 100f), 0);
        Check("见底算累", s.IsTired, true);
        Check("见底不能回岗", s.CanResume, false);

        // 阈值边界：TiredAt=20、ResumeAt=60，必须取闭区间（= 时就该成立）
        InnWaiterStamina at20 = new InnWaiterStamina(100f, 80f, 6f, 2f, 20f);
        at20.SpendServing();
        Check("恰好 20 算累", Mathf.RoundToInt(at20.Value), 20);
        Check("恰好 20 的 IsTired", at20.IsTired, true);

        InnWaiterStamina at21 = new InnWaiterStamina(100f, 79f, 6f, 2f, 20f);
        at21.SpendServing();
        Check("21 还不算累", at21.IsTired, false);

        InnWaiterStamina at60 = new InnWaiterStamina(100f, 40f, 6f, 2f, 20f);
        at60.SpendServing();
        Check("恰好 60 可回岗", at60.CanResume, true);

        InnWaiterStamina at59 = new InnWaiterStamina(100f, 41f, 6f, 2f, 20f);
        at59.SpendServing();
        Check("59 还不能回岗", at59.CanResume, false);

        // 三种恢复速率：待命 6/s、走路 2/s、歇脚 20/s，一秒后的结果必须严格递增
        InnWaiterStamina idle = EmptyStamina();
        idle.Regenerate(1f, false, false);
        Check("待命 1 秒回 6", Mathf.RoundToInt(idle.Value), 6);

        InnWaiterStamina walk = EmptyStamina();
        walk.Regenerate(1f, false, true);
        Check("走路 1 秒回 2", Mathf.RoundToInt(walk.Value), 2);

        InnWaiterStamina rest = EmptyStamina();
        rest.Regenerate(1f, true, false);
        Check("歇脚 1 秒回 20", Mathf.RoundToInt(rest.Value), 20);
        Check("歇脚比待命快", rest.Value > idle.Value, true);
        Check("待命比走路快", idle.Value > walk.Value, true);

        // 回血不能越过上限
        InnWaiterStamina full = new InnWaiterStamina(100f, 20f, 6f, 2f, 20f);
        full.Regenerate(60f, true, false);
        Check("回血封顶在上限", Mathf.RoundToInt(full.Value), 100);

        // deltaTime <= 0 不该改动任何东西（暂停帧、Time.timeScale=0 会传 0 进来）
        InnWaiterStamina paused = EmptyStamina();
        paused.Regenerate(0f, true, false);
        Check("零时长不回血", Mathf.RoundToInt(paused.Value), 0);
        paused.Regenerate(-1f, true, false);
        Check("负时长不回血", Mathf.RoundToInt(paused.Value), 0);

        // 参数兜底：配置被误改成 0 或负数时不能让模型失去意义
        InnWaiterStamina bad = new InnWaiterStamina(-5f, 20f, 0f, 0f, 0f);
        Check("负上限夹到 1", Mathf.RoundToInt(bad.Max), 1);
        bad.Regenerate(1f, false, false);
        Check("零恢复速率仍能慢慢回", bad.Value > 0f, true);

        InnWaiterStamina reset = EmptyStamina();
        reset.ResetToFull();
        Check("重置回满", Mathf.RoundToInt(reset.Value), 100);
    }

    /// <summary>造一个空体力的小二（把上限和消耗设成一样，扣一次就归零）。</summary>
    private static InnWaiterStamina EmptyStamina()
    {
        InnWaiterStamina s = new InnWaiterStamina(100f, 100f, 6f, 2f, 20f);
        s.SpendServing();
        return s;
    }

    // ── 选客 ────────────────────────────────────────────
    private static void CheckPick()
    {
        Check("空列表返回 -1", InnWaiterPick.Nearest(Vector3.zero, new List<Vector3>(), null, 0f), -1);
        Check("空引用返回 -1", InnWaiterPick.Nearest(Vector3.zero, null, null, 0f), -1);

        // 三个客人：距离 1 / 5 / 3，最近的是 0 号
        List<Vector3> spots = new List<Vector3>
        {
            new Vector3(1f, 0f, 0f),
            new Vector3(5f, 0f, 0f),
            new Vector3(3f, 0f, 0f)
        };

        Check("挑最近的", InnWaiterPick.Nearest(Vector3.zero, spots, null, 0f), 0);
        Check("没有冷却信息也能挑", InnWaiterPick.Nearest(Vector3.zero, spots, new float[0], 0f), 0);

        // 0 号在冷却中 → 退而求其次选 2 号（距离 3），而不是越过去选 1 号
        float[] blocked = { 10f, 0f, 0f };
        Check("跳过冷却中的最近点", InnWaiterPick.Nearest(Vector3.zero, spots, blocked, 0f), 2);
        Check("冷却结束后又能选它", InnWaiterPick.Nearest(Vector3.zero, spots, blocked, 10f), 0);

        // 全员冷却 → 一位也挑不出来，跑堂该去待命而不是硬贴上去
        float[] allBlocked = { 10f, 10f, 10f };
        Check("全员冷却返回 -1", InnWaiterPick.Nearest(Vector3.zero, spots, allBlocked, 5f), -1);

        // 冷却数组比候选短时不能越界
        float[] shortBlocked = { 10f };
        Check("冷却数组偏短不越界", InnWaiterPick.Nearest(Vector3.zero, spots, shortBlocked, 0f), 2);
    }

    // ── 家具阻挡 ────────────────────────────────────────
    private static void CheckObstacle()
    {
        GameObject go = new GameObject("SelfTest_Furniture");

        try
        {
            // 2×1 格的柜台，格边长 1 米
            NavMeshObstacle ob = InnObstacle.Attach(go, new Vector2Int(2, 1), 1f);
            Check("挂上了 obstacle", ob != null, true);

            NavMeshObstacle found = go.GetComponent<NavMeshObstacle>();
            Check("组件确实在物体上", found != null, true);
            Check("形状是 Box", found.shape, NavMeshObstacleShape.Box);
            Check("开启了 carving", found.carving, true);

            // size 用未旋转的格数：2×1 格 → x=2、z=1，高度是固定值
            Check("size.x 按格宽", Mathf.RoundToInt(found.size.x), 2);
            Check("size.z 按格深", Mathf.RoundToInt(found.size.z), 1);
            Check("size.y 是固定高度", Mathf.RoundToInt(found.size.y), Mathf.RoundToInt(InnObstacle.ObstacleHeight));
            Check("center.y 抬到半高", Mathf.RoundToInt(found.center.y * 2f), Mathf.RoundToInt(InnObstacle.ObstacleHeight));

            // 重复 Attach 不能叠出两个组件（否则 carve 会算两遍，挖出更深的洞）
            InnObstacle.Attach(go, new Vector2Int(2, 1), 1f);
            Check("重复挂载只有一个组件", go.GetComponents<NavMeshObstacle>().Length, 1);

            InnObstacle.SetCarving(go, false);
            Check("拖拽时关掉 carve", go.GetComponent<NavMeshObstacle>().carving, false);
            InnObstacle.SetCarving(go, true);
            Check("落位后恢复 carve", go.GetComponent<NavMeshObstacle>().carving, true);

            // 格边长 0.5 米时，同样的 2×1 格应该是 1×0.5 米
            NavMeshObstacle half = InnObstacle.Attach(go, new Vector2Int(2, 1), 0.5f);
            Check("尺寸跟着格边长缩放", Mathf.RoundToInt(half.size.x * 10f), 10);

            // 空对象不该抛异常（家具被销毁后可能还有人调）
            Check("空对象不抛异常", InnObstacle.Attach(null, Vector2Int.one, 1f) == null, true);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }

        // 没有 obstacle 组件的对象：SetCarving 应该安静地什么都不做，而不是顺手补一个组件
        GameObject plain = new GameObject("SelfTest_NoObstacle");
        try
        {
            InnObstacle.SetCarving(plain, false);
            Check("改 carve 不会凭空补组件", plain.GetComponent<NavMeshObstacle>() == null, true);
        }
        finally
        {
            Object.DestroyImmediate(plain);
        }

        // 拿不到 FurnitureData 时按渲染范围兜底
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            // 1 米立方 → 1×1 格
            NavMeshObstacle ob = InnObstacle.AttachFromRenderer(cube, 1f);
            Check("兜底：按渲染范围算格数", Mathf.RoundToInt(ob.size.x), 1);
            Check("兜底：z 同样为 1 格", Mathf.RoundToInt(ob.size.z), 1);
        }
        finally
        {
            Object.DestroyImmediate(cube);
        }
    }

    // ── 烘焙资产 ────────────────────────────────────────
    private static void CheckNavMeshAsset()
    {
        NavMeshData data = Resources.Load<NavMeshData>(InnNavMesh.ResourcePath);
        if (data == null)
        {
            failures.Add("烘焙资产缺失：跑菜单 Tools/客栈/烘焙地面 NavMesh（跑堂会退化成直线移动）");
            return;
        }

        passed++;
        // 覆盖范围必须容得下 9×9 的地面（5×5 基准 + 4 次扩建各 1 格）
        Bounds bounds = data.sourceBounds;
        Check("烘焙范围够 9 格宽", bounds.size.x >= 9f, true);
        Check("烘焙范围够 9 格深", bounds.size.z >= 9f, true);

        // 光有 sourceBounds 不代表烘出了多边形：Box 源一旦尺寸/变换写错，
        // 会得到一个"烘焙成功但零三角形"的资产，运行时表现为 agent 建不出来。
        // 这里临时挂上去数三角形，数完立刻摘掉。
        NavMeshDataInstance probe = NavMesh.AddNavMeshData(data);
        try
        {
            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            bool walkable = tri.indices != null && tri.indices.Length >= 3;
            Check("NavMesh 真的有可行走面", walkable, true);
        }
        finally
        {
            if (probe.valid)
            {
                probe.Remove();
            }
        }
    }

    // ── 配置 ────────────────────────────────────────────
    private static void CheckConfig()
    {
        InnConfig config = Resources.Load<InnConfig>("InnConfig");
        if (config == null)
        {
            failures.Add("找不到 Resources/InnConfig.asset");
            return;
        }

        Check("小费不为负", config.waiterTip >= 0, true);
        Check("等待跑堂的耐心上限合理", config.waiterGraceSeconds >= 1f, true);
        // 上限必须大于单次消耗的两倍，否则「连做 2 位」都做不到，体力条一开局就见底
        Check("体力至少够做 2 位", config.waiterStaminaMax >= config.waiterServeCost * 2f, true);
        Check("歇脚比待命快", config.waiterRestRegen > config.waiterIdleRegen, true);
        Check("待命比走路快", config.waiterIdleRegen > config.waiterWalkRegen, true);

        // 接待来源：三个值必须相异，否则日结里跑堂计数会混进"客人自助"
        Check("Self 与 Waiter 不同", InnServeSource.Self == InnServeSource.Waiter, false);
        Check("Waiter 与 Player 不同", InnServeSource.Waiter == InnServeSource.Player, false);
        Check("Self 与 Player 不同", InnServeSource.Self == InnServeSource.Player, false);
    }

    private static void Check(string name, bool actual, bool expected)
    {
        if (actual == expected)
        {
            passed++;
            return;
        }

        failures.Add($"{name}：期望 {expected}，实际 {actual}");
    }

    private static void Check(string name, int actual, int expected)
    {
        if (actual == expected)
        {
            passed++;
            return;
        }

        failures.Add($"{name}：期望 {expected}，实际 {actual}");
    }

    private static void Check(string name, NavMeshObstacleShape actual, NavMeshObstacleShape expected)
    {
        if (actual == expected)
        {
            passed++;
            return;
        }

        failures.Add($"{name}：期望 {expected}，实际 {actual}");
    }
}
