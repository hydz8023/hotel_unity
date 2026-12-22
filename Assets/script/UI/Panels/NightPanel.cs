using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 夜间行动面板（v1.0 第 19 周）。日结关闭后自动弹出，事件选择式，不建夜场场景。
///
/// 面板**只做展示与转发**：成功率、声誉损益、副本菜入菜单全部由
/// <see cref="InnNightSettlement"/> / <see cref="InnDirector"/> 算完；这里不自己判成败。
/// 三段一屏：上半写今夜形势与行动点，中段三种行动按钮，下段是提示与「睡觉」。
/// </summary>
public class NightPanel : UIPanelBase
{
    private static readonly Color WindowColor = new Color(0.10f, 0.10f, 0.15f, 0.98f);
    private static readonly Color TitleColor = new Color(1f, 0.86f, 0.52f);
    private static readonly Color DimColor = new Color(0f, 0f, 0f, 0.66f);

    private const float WindowWidth = 820f;
    private const float WindowHeight = 680f;

    private Text bodyText;
    private Text hintText;
    private Text targetText;
    private readonly List<Button> targetButtons = new List<Button>();
    private int targetIndex;
    private bool built;

    public override void OnShow(object param)
    {
        EnsureBuilt();
        Refresh();
    }

    public override void OnRefresh(object param)
    {
        Refresh();
    }

    private void EnsureBuilt()
    {
        if (built)
        {
            return;
        }
        built = true;

        RectTransform root = transform as RectTransform;
        if (root != null)
        {
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;
        }

        Image dim = MakeImage(transform, "Dim", DimColor);
        Stretch(dim.rectTransform);

        RectTransform window = MakePanel(transform, "Window", WindowWidth, WindowHeight, WindowColor);
        window.anchorMin = new Vector2(0.5f, 0.5f);
        window.anchorMax = new Vector2(0.5f, 0.5f);

        Text title = MakeText(window, "Title", 22, TitleColor, TextAnchor.UpperCenter);
        title.text = "夜 · 街对面的灯还亮着";
        SetRect(title.rectTransform, 0f, -18f, WindowWidth - 40f, 34f, new Vector2(0.5f, 1f));

        bodyText = MakeText(window, "Body", 16, Color.white, TextAnchor.UpperLeft);
        SetRect(bodyText.rectTransform, 26f, -66f, WindowWidth - 52f, WindowHeight - 245f, new Vector2(0.5f, 1f));

        // 第 20 周：三家对手可选，按钮按实际对手数生成，不写死悦来一家。
        targetText = MakeText(window, "Target", 14, TitleColor, TextAnchor.MiddleCenter);
        SetRect(targetText.rectTransform, 26f, 176f, WindowWidth - 52f, 26f, new Vector2(0.5f, 0f));
        targetText.rectTransform.pivot = new Vector2(0.5f, 0f);

        RectTransform targetRow = MakePanel(window, "TargetRow", 660f, 40f, new Color(0.16f, 0.17f, 0.22f, 1f));
        targetRow.anchorMin = new Vector2(0.5f, 0f);
        targetRow.anchorMax = new Vector2(0.5f, 0f);
        targetRow.pivot = new Vector2(0.5f, 0f);
        targetRow.anchoredPosition = new Vector2(0f, 132f);
        for (int i = 0; i < 3; i++)
        {
            int index = i;
            Button button = MakeButton(targetRow, "对手" + (i + 1),
                new Vector2(-220f + i * 220f, 20f), () => Select(index), new Vector2(200f, 34f));
            targetButtons.Add(button);
        }

        // v1.1 方向二：收买是第 4 种行动，四个按钮一排（间距 176，宽 166 留 10 空隙）
        MakeButton(window, "偷菜谱", new Vector2(-264f, 74f), () => Act(InnNightActionType.StealRecipe), new Vector2(166f, 40f));
        MakeButton(window, "说书造谣", new Vector2(-88f, 74f), () => Act(InnNightActionType.SpreadRumor), new Vector2(166f, 40f));
        MakeButton(window, "守夜", new Vector2(88f, 74f), () => Act(InnNightActionType.GuardNight), new Vector2(166f, 40f));
        MakeButton(window, "收买", new Vector2(264f, 74f), () => Act(InnNightActionType.Bribe), new Vector2(166f, 40f));
        MakeButton(window, "睡觉（结束今夜）", new Vector2(0f, 26f), Sleep, new Vector2(240f, 36f));

        hintText = MakeText(window, "Hint", 13, new Color(0.85f, 0.82f, 0.72f), TextAnchor.LowerCenter);
        SetRect(hintText.rectTransform, 26f, 100f, WindowWidth - 52f, 18f, new Vector2(0.5f, 0f));
        hintText.rectTransform.pivot = new Vector2(0.5f, 0f);
    }

    private void Refresh()
    {
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            bodyText.text = "（导演未就绪）";
            return;
        }

        int count = director.NightRivalCount;
        targetIndex = count > 0 ? Mathf.Clamp(director.NightRivalIndex, 0, count - 1) : 0;
        // 已关门的目标自动跳过（v1.1）：不让玩家点半天才发现「换一家」
        if (count > 0 && director.IsNightRivalRetired(targetIndex))
        {
            for (int i = 0; i < count; i++)
            {
                if (!director.IsNightRivalRetired(i))
                {
                    director.SelectNightRival(i);
                    targetIndex = i;
                    break;
                }
            }
        }
        for (int i = 0; i < targetButtons.Count; i++)
        {
            targetButtons[i].gameObject.SetActive(i < count);
            if (i < count)
            {
                Text label = targetButtons[i].GetComponentInChildren<Text>();
                bool retired = director.IsNightRivalRetired(i);
                if (label != null)
                {
                    label.text = retired ? director.NightRivalName(i) + "（关门）" : director.NightRivalName(i);
                }
                targetButtons[i].interactable = !retired;
            }
        }
        if (count > 0)
        {
            targetText.text = director.HasOpenNightRival
                ? "今夜目标：" + director.DescribeNightRival(targetIndex)
                : "镇上的对手都关门了 —— 今夜只能睡觉";
        }

        StringBuilder sb = new StringBuilder();
        sb.AppendLine(director.DescribeNight());
        sb.AppendLine();
        sb.AppendLine("今夜能做的事：");
        sb.Append("　偷菜谱　");
        sb.AppendLine(director.DescribeNightAction(InnNightActionType.StealRecipe));
        sb.Append("　说书造谣　");
        sb.AppendLine(director.DescribeNightAction(InnNightActionType.SpreadRumor));
        sb.Append("　守夜　　　");
        sb.AppendLine(director.DescribeNightAction(InnNightActionType.GuardNight));
        sb.Append("　收买　　　");
        sb.AppendLine(director.DescribeNightAction(InnNightActionType.Bribe));
        sb.AppendLine();
        sb.AppendLine("昨夜：" + director.DescribeLastNight());

        bodyText.text = sb.ToString();
        hintText.text = "点一项立刻结算；失败不罚银两，只掉声誉。F10 可再次打开，字母键都留给白天。";
    }

    private void Act(InnNightActionType type)
    {
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return;
        }
        director.SelectNightRival(targetIndex);
        director.TryNightAction(type, targetIndex);
        Refresh();
    }

    private void Select(int index)
    {
        targetIndex = index;
        InnDirector director = InnDirector.Instance;
        if (director != null)
        {
            director.SelectNightRival(index);
        }
        Refresh();
    }

    private void Sleep()
    {
        InnDirector director = InnDirector.Instance;
        if (director != null)
        {
            director.EndNight();
        }
        if (UIManager.Instance != null)
        {
            UIManager.Instance.Close("Night");
        }
    }

    // ── 代码搭 UI 的小工具，与 CodexPanel / StaffPanel 同一套路 ──
    private static Image MakeImage(Transform parent, string name, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.color = color;
        return image;
    }

    private static RectTransform MakePanel(Transform parent, string name, float width, float height, Color color)
    {
        Image image = MakeImage(parent, name, color);
        image.rectTransform.sizeDelta = new Vector2(width, height);
        return image.rectTransform;
    }

    private static Text MakeText(Transform parent, string name, int size, Color color, TextAnchor anchor)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        Text text = go.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = size;
        text.color = color;
        text.alignment = anchor;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.supportRichText = true;
        return text;
    }

    private static Button MakeButton(Transform parent, string label, Vector2 anchoredPos,
                                     Action onClick, Vector2? size = null)
    {
        GameObject go = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.transform as RectTransform;
        rect.anchorMin = new Vector2(0.5f, 0f);
        rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = size ?? new Vector2(170f, 40f);

        Image image = go.GetComponent<Image>();
        image.color = new Color(0.24f, 0.26f, 0.32f, 1f);
        Button button = go.GetComponent<Button>();
        button.onClick.AddListener(() => onClick());

        Text text = MakeText(rect, "Label", 15, Color.white, TextAnchor.MiddleCenter);
        Stretch(text.rectTransform);
        text.text = label;
        return button;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static void SetRect(RectTransform rect, float x, float y, float width, float height, Vector2 anchor)
    {
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
    }
}
