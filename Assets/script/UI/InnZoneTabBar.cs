using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD 上的区域页签（大堂 / 二楼 / 后院）：切区入口之一（另一个是数字键 1/2/3，见 <see cref="InnZoneManager"/>）。
/// HUD 预制体里没有这三个按钮，由 <see cref="HUDPanel"/> 在 Awake 时用代码挂在 HUD 层（全屏）顶部居中；
/// 按钮只调 <see cref="InnZoneManager.Switch(InnZoneId)"/>，当前区高亮跟随 OnZoneChanged。
/// </summary>
public class InnZoneTabBar : MonoBehaviour
{
    private static readonly Color ActiveColor = new Color(0.72f, 0.52f, 0.24f, 0.95f);
    private static readonly Color IdleColor = new Color(0.16f, 0.14f, 0.12f, 0.85f);
    private static readonly Color ActiveTextColor = new Color(1f, 0.95f, 0.78f);
    private static readonly Color IdleTextColor = new Color(0.78f, 0.74f, 0.66f);

    private const float ButtonWidth = 96f;
    private const float ButtonHeight = 34f;
    private const float ButtonGap = 8f;

    private static readonly InnZoneId[] TabZones = { InnZoneId.Hall, InnZoneId.SecondFloor, InnZoneId.Courtyard };
    private static readonly string[] TabLabels = { "1 大堂", "2 二楼", "3 后院" };

    private readonly List<Image> backgrounds = new List<Image>();
    private readonly List<Text> labels = new List<Text>();
    private InnZoneManager zones;
    private bool built;

    /// <summary>在 HUD 根节点下搭出页签条并挂好事件；没有 <see cref="InnZoneManager"/> 时不建。</summary>
    public static InnZoneTabBar Attach(Transform hudRoot, InnZoneManager zoneManager)
    {
        if (hudRoot == null || zoneManager == null)
        {
            return null;
        }

        Transform existing = hudRoot.Find("ZoneTabBar");
        if (existing != null)
        {
            return existing.GetComponent<InnZoneTabBar>();
        }

        GameObject root = new GameObject("ZoneTabBar", typeof(RectTransform), typeof(InnZoneTabBar));
        root.layer = LayerMask.NameToLayer("UI");
        root.transform.SetParent(hudRoot, false);

        // 挂在 HUD 层（全屏）顶部居中；别挂进 HUD 面板卡片（左上 480×240），会压住银两与日阶段
        RectTransform rect = (RectTransform)root.transform;
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -14f);
        float totalWidth = TabZones.Length * ButtonWidth + (TabZones.Length - 1) * ButtonGap;
        rect.sizeDelta = new Vector2(totalWidth, ButtonHeight);

        InnZoneTabBar bar = root.GetComponent<InnZoneTabBar>();
        bar.zones = zoneManager;
        bar.BuildButtons(rect, totalWidth);
        bar.Subscribe();
        bar.Refresh(zoneManager.CurrentZoneId);
        return bar;
    }

    private void BuildButtons(RectTransform root, float totalWidth)
    {
        Font font = UIFontFallback.Resolve();
        if (font == null)
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        for (int i = 0; i < TabZones.Length; i++)
        {
            GameObject go = new GameObject("Tab_" + TabZones[i],
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(root, false);

            RectTransform rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(i * (ButtonWidth + ButtonGap), 0f);
            rect.sizeDelta = new Vector2(ButtonWidth, ButtonHeight);

            Image bg = go.GetComponent<Image>();
            bg.color = IdleColor;
            Button button = go.GetComponent<Button>();
            button.targetGraphic = bg;
            button.transition = Selectable.Transition.None;

            GameObject labelGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            labelGo.layer = LayerMask.NameToLayer("UI");
            labelGo.transform.SetParent(go.transform, false);
            RectTransform labelRect = (RectTransform)labelGo.transform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;

            Text text = labelGo.GetComponent<Text>();
            text.font = font;
            text.fontSize = 16;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = IdleTextColor;
            text.text = TabLabels[i];
            text.raycastTarget = false;

            InnZoneId target = TabZones[i];
            button.onClick.AddListener(() => OnTabClicked(target));

            backgrounds.Add(bg);
            labels.Add(text);
        }

        built = true;
    }

    private void OnEnable()
    {
        Subscribe();
        if (built && zones != null)
        {
            Refresh(zones.CurrentZoneId);
        }
    }

    private void OnDisable()
    {
        Unsubscribe();
    }

    private void OnDestroy()
    {
        Unsubscribe();
    }

    private void Subscribe()
    {
        if (zones == null)
        {
            zones = InnZoneManager.Instance != null ? InnZoneManager.Instance : FindObjectOfType<InnZoneManager>();
        }

        if (zones == null)
        {
            return;
        }

        zones.OnZoneChanged -= HandleZoneChanged;
        zones.OnZoneChanged += HandleZoneChanged;
    }

    private void Unsubscribe()
    {
        if (zones != null)
        {
            zones.OnZoneChanged -= HandleZoneChanged;
        }
    }

    private void HandleZoneChanged(InnZone zone)
    {
        Refresh(zone != null ? zone.zoneId : InnZoneId.Hall);
    }

    private void OnTabClicked(InnZoneId id)
    {
        if (zones != null)
        {
            zones.Switch(id);
        }
    }

    /// <summary>按当前区重刷三个按钮的高亮（只改颜色，不重建对象）。</summary>
    public void Refresh(InnZoneId active)
    {
        for (int i = 0; i < TabZones.Length; i++)
        {
            bool on = TabZones[i] == active;
            if (i < backgrounds.Count && backgrounds[i] != null)
            {
                backgrounds[i].color = on ? ActiveColor : IdleColor;
            }
            if (i < labels.Count && labels[i] != null)
            {
                labels[i].color = on ? ActiveTextColor : IdleTextColor;
            }
        }
    }
}
