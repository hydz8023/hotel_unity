using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 客人头顶的需求气泡（始终正对相机）。
/// 为什么要有它：v0.3 的目标是「一眼看出这位客人要什么」——HUD 只有一行字说的是"最急的那位"，
/// 玩家没法把需求和门口的人对上号，也就看不出自己摆的家具到底算不算数。
///
/// 设计约束：
/// - **独立根对象**，不挂在客人下面：客人入住/离场时会缩小上升，气泡不能跟着变形。
/// - **只做展示**：文本与颜色由 <see cref="Guest"/> 传入，本类不读任何玩法数据（不碰 GridSystem / InnDirector）。
/// - **不加 GraphicRaycaster**：气泡不拦射线，否则会挡住选家具；挂在 Ignore Raycast 层同理。
/// - **共用 Canvas**（第 23 周）：不再各自 AddComponent&lt;Canvas&gt;，全部挂到
///   <see cref="GuestBubbleCanvas"/> 下，由它统一驱动位置与朝向。合批以 Canvas 为单位，
///   20 个独立 Canvas 等于 20 次绘制；合成一个之后这批 Image/Text 才有机会并批。
/// - 尺寸/字号全在下面的常量里；真机或项目切换成正交相机后看不清，优先调这几个数。
/// </summary>
public class GuestBubble : MonoBehaviour
{
    /// <summary>画布像素 → 世界单位的缩放。420×150 的画布 × 0.007 ≈ 2.9×1.05 世界单位。</summary>
    private const float BubbleScale = 0.007f;

    private const float BubbleWidth = 420f;
    private const float BubbleHeight = 150f;
    private const int NameFontSize = 26;
    private const int NeedFontSize = 34;

    /// <summary>长文案（如「屏风离入口太近（需≥4格）」）降到的字号，避免换行溢出盖住第一行。</summary>
    private const int LongDetailFontSize = 24;

    /// <summary>Ignore Raycast 层，与客人本体一致。</summary>
    private const int IgnoreRaycastLayer = 2;

    private static readonly Color BackgroundColor = new Color(0.07f, 0.08f, 0.11f, 0.86f);

    private Transform owner;
    private float height;
    private Text nameText;
    private Text needText;
    private bool visible;
    private bool zoneHidden;   // Phase 4：客人不在当前查看的分区时，把气泡也藏掉（避免悬浮在别层）
    private bool built;

    /// <summary>
    /// 为一位客人创建气泡。worldHeight 是气泡底边相对客人脚底的竖直偏移，
    /// 多位客人同时排队时用不同高度错开，避免气泡叠成一坨。
    /// </summary>
    public static GuestBubble Create(Transform owner, float worldHeight)
    {
        GameObject go = new GameObject("GuestBubble", typeof(RectTransform));
        // 先在共享 Canvas 下落位，再建子节点：UGUI 只在有父 Canvas 时才走合批
        go.transform.SetParent(GuestBubbleCanvas.Root, false);
        GuestBubble bubble = go.AddComponent<GuestBubble>();
        bubble.owner = owner;
        bubble.height = worldHeight;
        bubble.Build();
        bubble.SetVisible(false);   // 走在路上先不显示，站定等房时才冒出来
        return bubble;
    }

    /// <summary>
    /// 回收复用：客人池化后气泡跟着复用，不再重建 4 个 GameObject。
    /// 文本与颜色必须在之后由 SetContent 覆盖，这里只把归属与可见性重置干净。
    /// </summary>
    public void Rebind(Transform newOwner, float worldHeight)
    {
        EnsureBuilt();
        owner = newOwner;
        height = worldHeight;
        if (nameText != null)
        {
            nameText.text = string.Empty;
        }
        if (needText != null)
        {
            needText.text = string.Empty;
        }

        SetVisible(false);
    }

    /// <summary>正常状态：第一行「名字 · 势力」，第二行需求/缺失原因，颜色由调用方按状态给。</summary>
    public void SetContent(string headline, string detail, Color detailColor)
    {
        EnsureBuilt();
        if (nameText != null)
        {
            nameText.text = headline ?? string.Empty;
        }

        if (needText != null)
        {
            needText.text = detail ?? string.Empty;
            needText.color = detailColor;
            // 长文案自动降字号（不用 resizeTextForBestFit：那会在每次 rebuild 时反复测量，7 个气泡不值当）
            needText.fontSize = detail != null && detail.Length > 12 ? LongDetailFontSize : NeedFontSize;
        }

        SetVisible(true);
    }

    /// <summary>第一行单独改色（用来标势力）。</summary>
    public void SetHeadlineColor(Color color)
    {
        if (nameText != null)
        {
            nameText.color = color;
        }
    }

    /// <summary>离开时的抱怨台词：第二行放大成一句牢骚，颜色由调用方给（通常红/橙）。</summary>
    public void ShowComplaint(string line, Color color)
    {
        SetContent(nameText != null ? nameText.text : string.Empty, line, color);
    }

    public void SetVisible(bool value)
    {
        EnsureBuilt();
        visible = value;
        ApplyActive();
    }

    /// <summary>
    /// 按分区显隐（Phase 4）：客人被切到别的分区时，逻辑上的 visible 不能丢
    /// （切回来还要接着显示「入住 +N」或抱怨），只叠一层「当前不该画」。
    /// </summary>
    public void SetZoneHidden(bool hidden)
    {
        if (zoneHidden == hidden)
        {
            return;
        }

        EnsureBuilt();
        zoneHidden = hidden;
        ApplyActive();
    }

    private void ApplyActive()
    {
        bool active = visible && !zoneHidden;

        // 没有自己的 Canvas 了，隐藏靠 SetActive：Graphic 仍会渲染 inactive 的父节点下？
        // 不会 —— 未激活的 GameObject 整棵子树都不参与 UGUI 重建与绘制
        if (gameObject.activeSelf != active)
        {
            gameObject.SetActive(active);
        }

        if (active)
        {
            GuestBubbleCanvas.Register(this);
        }
        else
        {
            GuestBubbleCanvas.Unregister(this);
        }
    }

    public void Dispose()
    {
        if (this == null)
        {
            return;
        }

        GuestBubbleCanvas.Unregister(this);
        // 编辑器自检在 edit mode 下调 Dispose：那里 Destroy 会报错且不生效
        if (Application.isPlaying)
        {
            Destroy(gameObject);
        }
        else
        {
            DestroyImmediate(gameObject);
        }
    }

    /// <summary>
    /// 由 <see cref="GuestBubbleCanvas"/> 统一驱动：全场景只取一次相机，
    /// 定位与朝向在这里做，不再让每个气泡各开一个 LateUpdate。
    /// </summary>
    public void Tick(Camera cam)
    {
        if (!visible || zoneHidden || owner == null)
        {
            return;
        }

        transform.position = owner.position + Vector3.up * height;
        if (cam != null)
        {
            // 只对齐相机的朝向：相机没有 roll，所以文字不会歪
            transform.rotation = cam.transform.rotation;
        }
    }

    private void EnsureBuilt()
    {
        if (!built)
        {
            Build();
        }
    }

    private void Build()
    {
        if (built)
        {
            return;
        }

        built = true;
        gameObject.layer = IgnoreRaycastLayer;

        RectTransform root = transform as RectTransform;
        if (root == null)
        {
            return;
        }

        root.sizeDelta = new Vector2(BubbleWidth, BubbleHeight);
        root.pivot = new Vector2(0.5f, 0f);      // 底边贴住锚点，气泡从客人头顶往上长
        root.localScale = Vector3.one * BubbleScale;

        // 背景板
        GameObject bgGo = new GameObject("Bg", typeof(RectTransform), typeof(Image));
        bgGo.layer = IgnoreRaycastLayer;
        bgGo.transform.SetParent(transform, false);
        RectTransform bgRect = (RectTransform)bgGo.transform;
        Stretch(bgRect);
        Image bg = bgGo.GetComponent<Image>();
        bg.color = BackgroundColor;
        bg.raycastTarget = false;

        Font font = ResolveFont();

        nameText = CreateText("Name", font,
            new Vector2(0f, 0.5f), new Vector2(1f, 1f),
            new Vector2(14f, 0f), new Vector2(-14f, -8f),
            NameFontSize, TextAnchor.MiddleCenter,
            new Color(0.86f, 0.90f, 0.96f));

        needText = CreateText("Need", font,
            new Vector2(0f, 0f), new Vector2(1f, 0.5f),
            new Vector2(14f, 8f), new Vector2(-14f, 0f),
            NeedFontSize, TextAnchor.MiddleCenter,
            new Color(1f, 0.93f, 0.75f));

        // 面板走 UIManager 时由 UIManager 统一换字体；气泡是运行时自建的，这里自己兜一次
        UIFontFallback.Apply(gameObject);
    }

    private Text CreateText(
        string name,
        Font font,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 offsetMin,
        Vector2 offsetMax,
        int fontSize,
        TextAnchor alignment,
        Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.layer = IgnoreRaycastLayer;
        go.transform.SetParent(transform, false);

        RectTransform rect = (RectTransform)go.transform;
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;

        Text text = go.GetComponent<Text>();
        text.font = font;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.supportRichText = false;
        text.raycastTarget = false;
        return text;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    /// <summary>
    /// 中文字体：优先内置 Noto Sans CJK（真机可用），取不到再退内置 Arial
    /// （至少数字/西文能显示，中文会是方块，日志里 UIFontFallback 已经报过警）。
    /// </summary>
    private static Font ResolveFont()
    {
        Font font = UIFontFallback.Resolve();
        if (font != null)
        {
            return font;
        }

        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null)
        {
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        }

        return font;
    }
}
