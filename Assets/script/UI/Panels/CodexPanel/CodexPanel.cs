using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 图鉴与成就面板（第 18 周，`I` 键）。三段：**成就 / 客人图鉴 / 家具图鉴**。
///
/// 为什么合成一个面板：它们回答同一个问题 ——「我这一路都见过什么、还差什么」。
/// 成就差一条、图鉴差一位客人，是同一类「收集感」，拆两个键反而要来回对。
///
/// **整个面板是代码搭的**（没有预制体），和 MenuPanel / LedgerPanel / RivalPanel 同一套路。
/// 面板只读：成就读 <see cref="InnAchievementBook"/>，客人读 <see cref="InnCodexBook"/> + 客池，
/// 家具读 <see cref="InnCodexBook"/> + 家具库 —— 自己不判「算不算解锁」。
/// </summary>
public class CodexPanel : UIPanelBase
{
    private static readonly Color WindowColor = new Color(0.11f, 0.11f, 0.13f, 0.98f);
    private static readonly Color TitleColor = new Color(1f, 0.87f, 0.55f);

    private const float WindowWidth = 900f;
    private const float WindowHeight = 800f;

    private Text bodyText;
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

        Image dim = CreateImage(transform, "Dim", new Color(0f, 0f, 0f, 0.62f));
        Stretch(dim.rectTransform);

        RectTransform window = CreatePanel(transform, "Window", WindowWidth, WindowHeight, WindowColor);
        window.anchorMin = new Vector2(0.5f, 0.5f);
        window.anchorMax = new Vector2(0.5f, 0.5f);
        window.pivot = new Vector2(0.5f, 0.5f);
        window.anchoredPosition = Vector2.zero;

        Text title = CreateText(window, "Title", "图鉴与成就", TextAnchor.MiddleLeft, 30);
        title.color = TitleColor;
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -64f), new Vector2(-28f, -12f));

        Text closeLabel = CreateText(window, "CloseLabel", "关闭（Esc）", TextAnchor.MiddleRight, 15);
        closeLabel.color = new Color(0.6f, 0.63f, 0.68f);
        Place(closeLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(28f, -58f), new Vector2(-28f, -20f));

        bodyText = CreateText(window, "Body", string.Empty, TextAnchor.UpperLeft, 16);
        bodyText.color = new Color(0.84f, 0.86f, 0.9f);
        bodyText.lineSpacing = 1.12f;
        Place(bodyText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f),
            new Vector2(28f, 26f), new Vector2(-28f, -76f));
    }

    private void Refresh()
    {
        if (bodyText == null)
        {
            return;
        }

        bodyText.text = BuildText();
    }

    private static string BuildText()
    {
        StringBuilder sb = new StringBuilder();

        int guestsMet = InnCodexBook.MetGuestCount;
        int furnitureOwned = InnCodexBook.OwnedFurnitureCount;

        InnDirector director = InnDirector.Instance;
        int guestsTotal = director != null ? director.GuestTypeCount : 0;
        int furnitureTotal = FurnitureTotal();

        sb.Append($"<color=#E8C070>成就 {InnAchievementBook.UnlockedCount}/{InnAchievementCatalog.Count}</color>");
        sb.Append($"　<color=#E8C070>客人图鉴 {guestsMet}/{guestsTotal}</color>");
        sb.Append($"　<color=#E8C070>家具图鉴 {furnitureOwned}/{furnitureTotal}</color>\n");

        string awards = InnAchievementBook.TitleAwards();
        sb.Append(string.IsNullOrEmpty(awards)
            ? "<color=#7A7F86>称号：还没有（拿成就换）</color>\n"
            : $"<color=#D8C49A>称号：{awards}</color>\n");

        // ── 成就 ──
        sb.Append('\n').Append("<color=#D8C49A>—— 成就 ——</color>\n");
        for (int i = 0; i < InnAchievementCatalog.Count; i++)
        {
            InnAchievement achievement = InnAchievementCatalog.At(i);
            bool unlocked = InnAchievementBook.IsUnlocked(achievement.id);
            if (unlocked)
            {
                sb.Append($"<color=#8FB894>✔ {achievement.title}</color>");
                sb.Append($"　<color=#8A8F96>{achievement.description}　奖 {achievement.RewardText}</color>\n");
            }
            else
            {
                sb.Append($"<color=#6E737A>○ {achievement.title}　{achievement.description}</color>");
                sb.Append($"　<color=#6E737A>奖 {achievement.RewardText}</color>\n");
            }
        }

        // ── 客人图鉴 ──
        sb.Append('\n').Append("<color=#D8C49A>—— 客人图鉴 ——</color>\n");
        AppendGuests(sb, director);

        // ── 家具图鉴 ──
        sb.Append('\n').Append("<color=#D8C49A>—— 家具图鉴 ——</color>\n");
        AppendFurniture(sb);

        return sb.ToString();
    }

    private static void AppendGuests(StringBuilder sb, InnDirector director)
    {
        if (director == null || director.GuestTypes == null)
        {
            sb.Append("<color=#7A7F86>（场景里没有 InnDirector，读不到客池）</color>\n");
            return;
        }

        System.Collections.Generic.IReadOnlyList<GuestData> pool = director.GuestTypes;
        for (int i = 0; i < pool.Count; i++)
        {
            GuestData data = pool[i];
            if (data == null)
            {
                continue;
            }

            if (!InnCodexBook.GuestMet(data.guestTypeId))
            {
                sb.Append("<color=#6E737A>？？？　还没来过</color>\n");
                continue;
            }

            string faction = GuestFactionInfo.DisplayName(data.faction);
            string want = string.IsNullOrEmpty(data.requirementHint)
                ? "通衢：有床就住"
                : data.requirementHint;
            sb.Append($"<color=#E8C070>{data.displayName}</color>　<color=#A9B0B8>{faction}</color>");
            sb.Append($"　<color=#8A8F96>{want}</color>\n");
        }
    }

    private static void AppendFurniture(StringBuilder sb)
    {
        FurnitureDatabase db = FindDatabase();
        if (db == null || db.allFurniture == null)
        {
            sb.Append("<color=#7A7F86>（找不到家具库）</color>\n");
            return;
        }

        StringBuilder owned = new StringBuilder();
        StringBuilder missing = new StringBuilder();
        for (int i = 0; i < db.allFurniture.Count; i++)
        {
            FurnitureData data = db.allFurniture[i];
            if (data == null)
            {
                continue;
            }

            bool got = InnCodexBook.FurnitureOwned(data.furnitureId);
            StringBuilder target = got ? owned : missing;
            if (target.Length > 0) target.Append('、');
            target.Append(data.furnitureName);
        }

        sb.Append("<color=#8FB894>已摆过：</color>");
        sb.Append(owned.Length > 0 ? owned.ToString() : "<color=#6E737A>还没有</color>");
        sb.Append('\n');
        sb.Append("<color=#6E737A>未解锁：");
        sb.Append(missing.Length > 0 ? missing.ToString() : "全齐了");
        sb.Append("</color>\n");
    }

    private static int FurnitureTotal()
    {
        FurnitureDatabase db = FindDatabase();
        return db != null && db.allFurniture != null ? db.allFurniture.Count : 0;
    }

    private static FurnitureDatabase FindDatabase()
    {
        UIManager ui = UIManager.Instance;
        FurnitureDatabase db = ui != null ? ui.furnitureDatabase : null;
        if (db != null)
        {
            return db;
        }

        FurnitureDatabase[] found = Resources.FindObjectsOfTypeAll<FurnitureDatabase>();
        return found != null && found.Length > 0 ? found[0] : null;
    }

    // ── 造控件 ─────────────────────────────────────────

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
        text.supportRichText = true;
        return text;
    }

    private static Image CreateImage(Transform parent, string name, Color color)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        obj.layer = LayerMask.NameToLayer("UI");
        obj.transform.SetParent(parent, false);

        Image image = obj.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = true;
        return image;
    }

    private static RectTransform CreatePanel(Transform parent, string name, float width, float height, Color color)
    {
        Image image = CreateImage(parent, name, color);
        RectTransform rect = image.rectTransform;
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    private static void Stretch(RectTransform rect, float padX = 0f, float padY = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(padX, padY);
        rect.offsetMax = new Vector2(-padX, -padY);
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
