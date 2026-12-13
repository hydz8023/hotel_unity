using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 客人对象池（v1.0 第 23 周）。
///
/// 改之前：每位客人 `new GameObject` + AddComponent + 6 个 CreatePrimitive + 4 个气泡节点，
/// 离场时整棵 Destroy。3 小时 ≈ 48 天 ≈ 400 位客人 → 约 4400 次 Instantiate/Destroy，
/// 这是长局里 GC 尖峰的主要来源。
///
/// 改之后：同一批对象反复租还。池只缓存**已结束**的客人（activeGuests 里的永远不会同时在池里），
/// 所以不会出现"同一个客人被两位引用"的情况。
///
/// 上限 24 与压力口径 20 对齐：留 4 个余量给离场表现尾巴，再多说明池子没在回收，宁可销毁止损。
/// </summary>
public static class InnGuestPool
{
    private const int MaxIdle = 24;

    private static readonly Stack<Guest> idle = new Stack<Guest>(MaxIdle);
    private static Transform root;

    /// <summary>池里待复用的客人数量。性能浮层与自检用。</summary>
    public static int IdleCount => idle.Count;

    /// <summary>真正 new 出来的客人总数。稳态下这个数应该停在「同屏峰值 + 池容量」，不再增长。</summary>
    public static int CreatedCount { get; private set; }

    /// <summary>命中池的次数与总数一起看，才知道池子有没有起作用。</summary>
    public static int ReuseCount { get; private set; }

    public static Guest Rent()
    {
        while (idle.Count > 0)
        {
            Guest pooled = idle.Pop();
            if (pooled == null)
            {
                continue;   // 被外部销毁过（场景卸载），直接跳过
            }

            ReuseCount++;
            pooled.transform.SetParent(null, false);
            pooled.gameObject.SetActive(true);
            return pooled;
        }

        CreatedCount++;
        GameObject go = new GameObject("Guest");
        return go.AddComponent<Guest>();
    }

    public static void Return(Guest guest)
    {
        if (guest == null || idle.Contains(guest))
        {
            return;
        }

        if (idle.Count >= MaxIdle)
        {
            // 池满了还回来：说明同时结束的客人多于预期，销毁比无限增长安全
            Object.Destroy(guest.gameObject);
            return;
        }

        guest.gameObject.SetActive(false);
        guest.transform.SetParent(EnsureRoot(), false);
        guest.transform.position = Vector3.zero;
        idle.Push(guest);
    }

    /// <summary>重开一局：池里的对象留着复用，不再跨局累积。</summary>
    public static void ResetForNewSession()
    {
        idle.Clear();
    }

    private static Transform EnsureRoot()
    {
        if (root != null)
        {
            return root;
        }

        GameObject go = new GameObject("GuestPool");
        if (Application.isPlaying)
        {
            Object.DontDestroyOnLoad(go);
        }

        root = go.transform;
        return root;
    }
}
