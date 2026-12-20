using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 对手情报面板（第 16 周，V 键）。**只读**：两家对手的声誉、性格、今日分流、成长速度。
///
/// 为什么不做按钮：白日竞争里玩家没有任何主动手段（偷菜谱/造谣是 v1.0 第 19 周的夜间阶段），
/// 放几个点了没反应的按钮只会让人以为坏了。把「你只能看着他长大」这件事写明白，
/// 反而是这一周该传达的压力 —— 想压住对手，得靠自己多接客、把声誉顶上去。
///
/// 整个面板代码搭（无预制体），和 LedgerPanel / StaffPanel 同一套路；
/// 只读 director.Rivals 与 RivalTakenBy，不自己算份额、不碰钱包。
/// </summary>
public class RivalPanel : UIPanelBase
{
    private static readonly Color WindowColor = new Color(0.11f, 0.11f, 0.13f, 0.98f);
    private static readonly Color TitleColor = new Color(1f, 0.87f, 0.55f);
    private static readonly Color SectionColor = new Color(0.92f, 0.8f, 0.58f);
    private static readonly Color BodyColor = new Color(0.84f, 0.86f, 0.9f);
    private static readonly Color HintColor = new Color(0.62f, 0.65f, 0.70f);
    private static readonly Color WarnColor = new Color(1f, 0.68f, 0.40f);

    private const float WindowWidth = 720f;
    private const float WindowHeight = 560f;

    private Text headerText;
    private Text[] nameTexts = new Text[2];
    private Text[] statTexts = new Text[2];
    private Text[] personaTexts = new Text[2];
    private Text footerText;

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
        if (built) return;
        built = true;

        RectTransform root = transform as RectTransform;
        GameObject window = new GameObject("Window", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        window.layer = LayerMask.NameToLayer("UI");
        window.transform.SetParent(root, false);
        Image windowImage = window.GetComponent<Image>();
        windowImage.color = WindowColor;
        RectTransform win = window.GetComponent<RectTransform>();
        win.anchorMin = new Vector2(0.5f, 0.5f);
        win.anchorMax = new Vector2(0.5f, 0.5f);
        win.sizeDelta = new Vector2(WindowWidth, WindowHeight);
        win.anchoredPosition = Vector2.zero;

        Text title = CreateText(win, "Title", "对街动静", TextAnchor.MiddleLeft, 24);
        title.color = TitleColor;
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(24f, -56f), new Vector2(-24f, -18f));

        headerText = CreateText(win, "Header", string.Empty, TextAnchor.MiddleLeft, 16);
        headerText.color = HintColor;
        Place(headerText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(24f, -88f), new Vector2(-24f, -60f));

        for (int i = 0; i < 2; i++)
        {
            float top = -110f - i * 160f;

            Text section = CreateText(win, "Section" + i,
                i == 0 ? "老店 · 悦来" : "新秀 · 醉仙楼", TextAnchor.MiddleLeft, 19);
            section.color = SectionColor;
            Place(section.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(24f, top - 30f), new Vector2(-24f, top));

            nameTexts[i] = CreateText(win, "Name" + i, string.Empty, TextAnchor.MiddleLeft, 17);
            nameTexts[i].color = BodyColor;
            Place(nameTexts[i].rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(24f, top - 62f), new Vector2(-24f, top - 34f));

            statTexts[i] = CreateText(win, "Stat" + i, string.Empty, TextAnchor.UpperLeft, 15);
            statTexts[i].color = BodyColor;
            Place(statTexts[i].rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(24f, top - 122f), new Vector2(-24f, top - 64f));

            personaTexts[i] = CreateText(win, "Persona" + i, string.Empty, TextAnchor.UpperLeft, 15);
            personaTexts[i].color = HintColor;
            Place(personaTexts[i].rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(24f, top - 154f), new Vector2(-24f, top - 124f));
        }

        footerText = CreateText(win, "Footer", string.Empty, TextAnchor.UpperLeft, 15);
        footerText.color = WarnColor;
        Place(footerText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(24f, -546f), new Vector2(-24f, -432f));

        Button closeButton = CreateButton(win, "CloseButton", "收起", new Color(0.34f, 0.28f, 0.22f));
        Place(closeButton.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f),
            new Vector2(24f, 16f), new Vector2(-24f, 58f));
        closeButton.onClick.AddListener(RequestClose);
    }

    private void Refresh()
    {
        InnDirector director = InnDirector.Instance;
        if (director == null || director.Rivals == null)
        {
            headerText.text = "（对街还没开门）";
            return;
        }

        int playerRep = Mathf.RoundToInt(director.ReputationValue);
        headerText.text = $"玩家声誉 {playerRep}　·　本镇今日来客 {director.TownFlowToday} 位　·　对街共分走 {director.StolenToday} 位";

        IReadOnlyList<InnRival> rivals = director.Rivals;
        for (int i = 0; i < nameTexts.Length; i++)
        {
            if (i >= rivals.Count)
            {
                nameTexts[i].text = string.Empty;
                statTexts[i].text = string.Empty;
                personaTexts[i].text = string.Empty;
                continue;
            }

            InnRival r = rivals[i];
            int taken = director.RivalTakenBy(i);
            int rep = Mathf.RoundToInt(r.Reputation);
            int gap = rep - playerRep;
            string lead = gap > 0 ? $"高你 {gap} 点，多抢" : gap < 0 ? $"低你 {-gap} 点，少抢" : "与你持平";

            nameTexts[i].text = $"{r.Name}　声誉 {rep}（{lead}）";
            string moodNote = r.Mood == InnRivalMood.Desperate
                ? $"拼命（夜袭 {r.EffectiveCounterChance * 100f:0}%）"
                : r.MoodName;
            statTexts[i].text =
                $"今日分走 {taken} 位　·　每天声誉 +{r.DailyGrowth:0.#}　·　{moodNote}\n" +
                $"基准份额 {r.EffectiveStealBase * 100f:0.#}%　·　每点声誉差 {r.StealPerPoint * 100f:0.#}%";

            // 性格解读只讲数值后果，不编剧情：玩家要能据此决定「要不要顶声誉」
            personaTexts[i].text = i == 0
                ? "老店坐地：起手声誉高、基准份额厚，但长得慢。开局被它抢得多。"
                : "新秀追赶：起点低、基准薄，可声誉每差一点它抢得更凶、每天还涨得快。放着不管会被反超。";
        }

        footerText.text =
            "白日里你只能看着：没有挖角、压价、偷菜谱的手段（那些是 v1.0 夜间的活）。\n" +
            "现在唯一能压住它们的，是让声誉追上去 —— 声誉越高，分走的越少。";
    }

    // ── 代码搭 UI 的小工具（与 LedgerPanel 同套路）──────

    private static Text CreateText(Transform parent, string name, string content, TextAnchor anchor, int size)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        obj.layer = LayerMask.NameToLayer("UI");
        obj.transform.SetParent(parent, false);
        Text text = obj.GetComponent<Text>();
        Font font = UIFontFallback.Resolve();
        text.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = size;
        text.alignment = anchor;
        text.color = Color.white;
        text.text = content;
        text.raycastTarget = false;
        return text;
    }

    private static Button CreateButton(Transform parent, string name, string label, Color color)
    {
        GameObject obj = new GameObject(name,
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        obj.layer = LayerMask.NameToLayer("UI");
        obj.transform.SetParent(parent, false);
        Image bg = obj.GetComponent<Image>();
        bg.color = color;
        Button button = obj.GetComponent<Button>();
        button.targetGraphic = bg;
        button.transition = Selectable.Transition.None;
        Text text = CreateText(obj.transform, "Label", label, TextAnchor.MiddleCenter, 18);
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = Vector2.zero;
        text.rectTransform.offsetMax = Vector2.zero;
        return button;
    }

    private static void Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax,
                              Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }
}
