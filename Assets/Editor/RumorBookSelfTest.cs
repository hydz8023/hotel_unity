using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 风闻簿自检：文案表约束 + 未读计数算法。
/// 菜单：Tools/客栈/自检 风闻簿
///
/// 刻意**不碰 PlayerPrefs**：自检不该顺手把老板的已读记录清掉，
/// 所以未读计数走 `RumorBook.CountUnread(集合)` 这个纯函数版本。
/// </summary>
public static class RumorBookSelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 风闻簿")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        IReadOnlyList<RumorEntry> all = RumorCatalog.All;

        // ── 文案表约束 ──
        // 第 20 周新增「后厨少了东西」预警（night_theft），上限放宽到 20。
        // 钉住下界即可：再加风闻不该把自检改红，但一条不剩必须抓。
        Check("条数在 5–20 条之间", all.Count >= 5 && all.Count <= 20, true);
        Check("被抄菜预警在目录里", RumorCatalog.IndexOf("night_theft") >= 0, true);
        Check("Count 与列表一致", RumorCatalog.Count, all.Count);

        HashSet<string> ids = new HashSet<string>();
        bool allUnique = true;
        bool allFilled = true;
        bool allIdsLegal = true;
        for (int i = 0; i < all.Count; i++)
        {
            RumorEntry e = all[i];
            if (!ids.Add(e.id))
            {
                allUnique = false;
            }

            if (string.IsNullOrWhiteSpace(e.title) || string.IsNullOrWhiteSpace(e.body))
            {
                allFilled = false;
            }

            // id 会写进 PlayerPrefs 用逗号分隔，含逗号会串行
            if (string.IsNullOrWhiteSpace(e.id) || e.id.Contains(","))
            {
                allIdsLegal = false;
            }
        }

        Check("id 唯一", allUnique, true);
        Check("标题与正文都不为空", allFilled, true);
        Check("id 非空且不含逗号（PlayerPrefs 分隔符）", allIdsLegal, true);

        // ── 越界与查找 ──
        Check("越界下标返回兜底条目而不是抛异常", RumorCatalog.Get(-1).title, "风闻已尽");
        Check("超上界同样兜底", RumorCatalog.Get(999).title, "风闻已尽");
        Check("未知 id 的 IndexOf 返回 -1", RumorCatalog.IndexOf("no_such_rumor"), -1);
        Check("空 id 的 IndexOf 返回 -1", RumorCatalog.IndexOf(string.Empty), -1);
        Check("已知 id 能找到自己", RumorCatalog.IndexOf(all[0].id), 0);
        Check("已知 id 的 Get 回到同一条", RumorCatalog.Get(RumorCatalog.IndexOf(all[all.Count - 1].id)).id,
            all[all.Count - 1].id);

        // ── 未读计数（纯函数，不动存档）──
        Check("空集合 → 全部未读", RumorBook.CountUnread(new HashSet<string>()), all.Count);
        Check("null 集合 → 全部未读", RumorBook.CountUnread(null), all.Count);

        HashSet<string> oneRead = new HashSet<string> { all[0].id };
        Check("读掉一条 → 未读少一", RumorBook.CountUnread(oneRead), all.Count - 1);

        HashSet<string> allRead = new HashSet<string>();
        for (int i = 0; i < all.Count; i++)
        {
            allRead.Add(all[i].id);
        }

        Check("全部读过 → 未读为 0", RumorBook.CountUnread(allRead), 0);

        allRead.Add("stale_id_from_old_version");
        Check("残留的旧 id 不影响未读计数", RumorBook.CountUnread(allRead), 0);

        // ── 输出 ──
        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"风闻簿自检：通过 {passed} 项，失败 {failures.Count} 项（共 {all.Count} 条风闻）");
        foreach (string f in failures)
        {
            sb.AppendLine("  ✗ " + f);
        }

        if (failures.Count == 0)
        {
            Debug.Log(sb.ToString());
        }
        else
        {
            Debug.LogError(sb.ToString());
        }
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

    private static void Check(string name, string actual, string expected)
    {
        if (actual == expected)
        {
            passed++;
            return;
        }

        failures.Add($"{name}：期望 \"{expected}\"，实际 \"{actual}\"");
    }
}
