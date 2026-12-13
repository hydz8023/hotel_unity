using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 所有客人气泡共用的世界空间 Canvas（v1.0 第 23 周）。
///
/// 改之前：每位客人自带一个 WorldSpace Canvas（<see cref="GuestBubble"/> 自己 AddComponent），
/// 同屏 20 客就是 20 个独立 Canvas —— UGUI 的合批以 Canvas 为单位，
/// 一个 Canvas 内的 Image/Text 才可能并到一批；20 个 Canvas 意味着至少 20 次独立绘制，
/// 且每个都有自己的 rebuild 队列与相机对齐计算。
///
/// 改之后：1 个 Canvas + N 个子节点，位置与朝向由这里**每帧只算一次相机**后统一推给气泡。
/// 顺带省掉 N 次 `Camera.main` 与 N 个 LateUpdate 调用。
///
/// 这个 Canvas 不挂 GraphicRaycaster：气泡本来就不该拦射线。
/// </summary>
public class GuestBubbleCanvas : MonoBehaviour
{
    /// <summary>气泡排序层。与改造前一致，盖住 3D 物件即可（HUD 在 Overlay，不受影响）。</summary>
    private const int SortingOrder = 40;

    /// <summary>初始容量按压力口径 20 客 + 余量给足，避免运行中扩容。</summary>
    private const int InitialCapacity = 32;

    private static GuestBubbleCanvas instance;

    private readonly List<GuestBubble> bubbles = new List<GuestBubble>(InitialCapacity);
    private Camera cachedCamera;

    public static GuestBubbleCanvas Instance
    {
        get
        {
            Ensure();
            return instance;
        }
    }

    /// <summary>气泡的父节点。没有它就建一个，返回可直接 SetParent 的 Transform。</summary>
    public static Transform Root => Instance.transform;

    public static int BubbleCount => instance != null ? instance.bubbles.Count : 0;

    public static GuestBubbleCanvas Ensure()
    {
        if (instance != null)
        {
            return instance;
        }

        GameObject go = new GameObject("GuestBubbleCanvas", typeof(RectTransform), typeof(Canvas));
        if (Application.isPlaying)
        {
            // 编辑器里跑自检时不加 DontDestroyOnLoad：那会跨场景留一个测试对象
            DontDestroyOnLoad(go);
        }

        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = SortingOrder;
        canvas.overrideSorting = true;

        // 根固定在原点、无缩放：子节点的世界坐标就等于 localPosition，
        // 气泡各自用 0.007 的缩放，不用在这里做单位换算
        go.transform.position = Vector3.zero;
        go.transform.rotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;

        instance = go.AddComponent<GuestBubbleCanvas>();
        return instance;
    }

    public static void Register(GuestBubble bubble)
    {
        if (bubble == null)
        {
            return;
        }

        GuestBubbleCanvas canvas = Ensure();
        if (!canvas.bubbles.Contains(bubble))
        {
            canvas.bubbles.Add(bubble);
        }
    }

    public static void Unregister(GuestBubble bubble)
    {
        if (instance == null || bubble == null)
        {
            return;
        }

        instance.bubbles.Remove(bubble);
    }

    private void LateUpdate()
    {
        if (bubbles.Count == 0)
        {
            return;
        }

        if (cachedCamera == null)
        {
            cachedCamera = Camera.main;
        }

        // 倒序遍历：气泡在 Tick 里可能自毁，正序会跳过下一位
        for (int i = bubbles.Count - 1; i >= 0; i--)
        {
            GuestBubble bubble = bubbles[i];
            if (bubble == null)
            {
                bubbles.RemoveAt(i);
                continue;
            }

            bubble.Tick(cachedCamera);
        }
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
            bubbles.Clear();
        }
    }
}
