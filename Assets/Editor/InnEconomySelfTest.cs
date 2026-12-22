using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 经济与升级自检（第 13 周）。项目未引入 Unity Test Framework，这里用菜单项跑纯逻辑断言。
/// 菜单：Tools/客栈/自检 经济与升级
///
/// 覆盖：等级表（钳制/单调性/文案）、升级门槛（扩建/客房/银两/满级）、
/// 钱庄（额度/借还/日息取整/滚息/重置）、家具解锁（每级都有货、关键件不被卡）、
/// 存档字段（version 4 + innRank 往返）。
/// </summary>
public static class InnEconomySelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 经济与升级")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckRankTable();
        CheckUpgradeGates();
        CheckBank();
        CheckFurnitureUnlocks();
        CheckLayoutData();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"经济与升级自检：通过 {passed} 项，失败 {failures.Count} 项");
        if (failures.Count > 0)
        {
            for (int i = 0; i < failures.Count; i++)
            {
                sb.AppendLine($"  ✗ {failures[i]}");
            }

            Debug.LogError(sb.ToString());
        }
        else
        {
            Debug.Log(sb.ToString());
        }
    }

    // ── 等级表 ─────────────────────────────────────────

    private static void CheckRankTable()
    {
        Check("1 级叫破店", InnRank.Of(1).name, "破店");
        Check("2 级叫小店", InnRank.Of(2).name, "小店");
        Check("3 级叫中级客栈", InnRank.Of(3).name, "中级客栈");
        Check("4 级叫名号客栈", InnRank.Of(4).name, "名号客栈");

        // 钳制：读档字段可能被手改成 0 或 99，不能让 Of 抛越界
        Check("等级 0 钳到 1 级", InnRank.Clamp(0), 1);
        Check("等级 -5 钳到 1 级", InnRank.Clamp(-5), 1);
        Check("等级 99 钳到 4 级", InnRank.Clamp(99), 4);
        Check("Of(99) 取到 4 级", InnRank.Of(99).level, 4);
        Check("Of(0) 取到 1 级", InnRank.Of(0).level, 1);

        Check("4 级是满级", InnRank.IsMax(4), true);
        Check("3 级不是满级", InnRank.IsMax(3), false);
        Check("满级的下一级是自己", InnRank.Next(4).level, 4);
        Check("1 级的下一级是 2", InnRank.Next(1).level, 2);

        Check("HUD 标签写法", InnRank.Label(2), "小店 Lv2");

        // 单调性：等级越高，代价越大、回报越高。写死的话以后调数值要同步改这里，
        // 所以只判方向不判具体数字 —— 数值粗调时这条不会误报。
        for (int level = 2; level <= InnRank.MaxLevel; level++)
        {
            InnRankInfo prev = InnRank.Of(level - 1);
            InnRankInfo cur = InnRank.Of(level);
            Check($"{level} 级升级费高于 {level - 1} 级", cur.upgradeCost > prev.upgradeCost, true);
            Check($"{level} 级客流加成不降", cur.guestBonus >= prev.guestBonus, true);
            Check($"{level} 级房费加成不降", cur.roomFeeBonus >= prev.roomFeeBonus, true);
            Check($"{level} 级钱庄额度不降", cur.loanLimit >= prev.loanLimit, true);
            Check($"{level} 级房间门槛不降", cur.minRooms >= prev.minRooms, true);
            Check($"{level} 级扩建门槛不降", cur.minExpand >= prev.minExpand, true);
            Check($"{level} 级有解锁文案", string.IsNullOrEmpty(cur.unlockText), false);
        }

        Check("1 级没有加成（破店不该白拿）", InnRank.Of(1).guestBonus + InnRank.Of(1).roomFeeBonus, 0);
        Check("1 级升级费为 0（1 级是起点不是目标）", InnRank.Of(1).upgradeCost, 0);
    }

    // ── 升级门槛 ───────────────────────────────────────

    private static void CheckUpgradeGates()
    {
        InnRankInfo lv2 = InnRank.Of(2);

        // 三条门槛要能分别拦住人，且理由说得清楚
        Check("扩建不够 → 不能升",
            InnRank.CanUpgrade(1, lv2.minExpand - 1, lv2.minRooms, 99999, out string r1), false);
        Check("扩建不够的理由提到扩建", r1.Contains("扩建"), true);

        Check("客房不够 → 不能升",
            InnRank.CanUpgrade(1, lv2.minExpand, lv2.minRooms - 1, 99999, out string r2), false);
        Check("客房不够的理由提到客房", r2.Contains("客房"), true);

        Check("钱不够 → 不能升",
            InnRank.CanUpgrade(1, lv2.minExpand, lv2.minRooms, lv2.upgradeCost - 1, out string r3), false);
        Check("钱不够的理由提到银两", r3.Contains("银两"), true);

        Check("三条都够 → 能升",
            InnRank.CanUpgrade(1, lv2.minExpand, lv2.minRooms, lv2.upgradeCost, out string r4), true);
        Check("能升时不给理由", r4, null);

        Check("满级 → 不能升", InnRank.CanUpgrade(4, 99, 99, 999999, out string r5), false);
        Check("满级的理由说明已到顶", r5.Contains("名号客栈"), true);

        // 等级越界也要能安全判定（读档被改坏的情况）
        Check("等级 0 按 1 级判", InnRank.CanUpgrade(0, lv2.minExpand, lv2.minRooms, lv2.upgradeCost, out _), true);

        Check("满级的需求文案", InnRank.RequirementText(4, 9, 9, 9999), "已到顶：名号客栈");
        Check("未满级的需求文案含扩建进度",
            InnRank.RequirementText(1, 0, 1, 150).Contains("扩建 0/"), true);
        Check("未满级的需求文案含客房进度",
            InnRank.RequirementText(1, 0, 1, 150).Contains("客房 1/"), true);
    }

    // ── 钱庄 ───────────────────────────────────────────

    private static void CheckBank()
    {
        InnBank bank = new InnBank { DailyRate = 0.02f };
        const int limit = 200;

        Check("新账本没有欠款", bank.Principal, 0);
        Check("没有欠款就没有利息", bank.InterestDue, 0);
        Check("新账本额度全可用", bank.Available(limit), 200);

        Check("借 200 → 成功", bank.TryBorrow(200, limit), true);
        Check("借完欠 200", bank.Principal, 200);
        Check("借满后额度为 0", bank.Available(limit), 0);
        Check("额度满了不能再借", bank.TryBorrow(1, limit), false);
        Check("借 0 → 拒绝", bank.TryBorrow(0, limit), false);
        Check("借负数 → 拒绝", bank.TryBorrow(-50, limit), false);
        Check("被拒的借款不改账本", bank.Principal, 200);

        Check("欠 200、日息 2% → 4 两", bank.InterestDue, 4);

        Check("还 50 → 返回 50", bank.Repay(50), 50);
        Check("还完剩 150", bank.Principal, 150);
        Check("还 0 → 返回 0", bank.Repay(0), 0);
        Check("还超过欠款 → 按欠款封顶", bank.Repay(9999), 150);
        Check("还清后欠款为 0", bank.Principal, 0);
        Check("没有欠款时还款返回 0", bank.Repay(100), 0);

        // 小数额不能被「向上取整」吃掉：欠 1 两也要有 1 两利息，否则永远还不完
        InnBank tiny = new InnBank { DailyRate = 0.02f };
        tiny.TryBorrow(10, 100);
        Check("欠 10 两、2% 也要收 1 两（向上取整）", tiny.InterestDue, 1);

        // 付不出利息 → 滚进本金
        tiny.RollInterest(tiny.InterestDue);
        Check("滚息后本金变大", tiny.Principal, 11);
        Check("滚息后利息跟着涨", tiny.InterestDue >= 1, true);

        Check("无欠款时描述写「无欠款」", bank.Describe(limit).Contains("无欠款"), true);
        Check("有欠款时描述写欠多少", tiny.Describe(100).Contains("欠 11"), true);

        bank.Reset();
        Check("重置后没有欠款", bank.Principal, 0);

        // 日息为 0 时不该凭空生利息（配置里调成 0 就是「免息」）
        InnBank free = new InnBank { DailyRate = 0f };
        free.TryBorrow(100, 200);
        Check("免息钱庄不收利息", free.InterestDue, 0);
    }

    // ── 家具解锁 ───────────────────────────────────────

    private static void CheckFurnitureUnlocks()
    {
        List<FurnitureData> all = LoadAll<FurnitureData>();
        if (all.Count == 0)
        {
            failures.Add("找不到任何 FurnitureData（家具资产没生成？）");
            return;
        }

        Dictionary<int, int> countByRank = new Dictionary<int, int>();
        for (int i = 0; i < all.Count; i++)
        {
            FurnitureData f = all[i];
            Check($"{f.furnitureId} 的 requiredRank 在 1–{InnRank.MaxLevel}",
                f.requiredRank >= 1 && f.requiredRank <= InnRank.MaxLevel, true);

            countByRank.TryGetValue(f.requiredRank, out int n);
            countByRank[f.requiredRank] = n + 1;
        }

        // 每一级都得有新货，否则「升级」只是一个数字
        for (int level = 1; level <= InnRank.MaxLevel; level++)
        {
            countByRank.TryGetValue(level, out int n);
            Check($"{level} 级至少有 1 件新家具", n > 0, true);
        }

        // 关键件必须开局就能买 —— 否则第 12 周的三条客源线在第 1 天全断
        CheckNotLocked(all, "bed_01", "木床");
        CheckNotLocked(all, "screen_01", "屏风");
        CheckNotLocked(all, "weapon_rack_01", "兵器架");
        CheckNotLocked(all, "rug_01", "地毯");
        CheckNotLocked(all, "vase_01", "花瓶");

        // 雅室 = 花瓶 + 雕花床：雕花床锁在 2 级是**故意**的，
        // 它让「升一级」第一次有了明确的内容回报。这里断言这个设计不被误改。
        FurnitureData deluxe = Find(all, "bed_02");
        Check("雕花床是 2 级货（雅室的第一道门槛）", deluxe != null ? deluxe.requiredRank : -1, 2);

        // Phase 2：柜台降为 1 级「掌柜工位」，4 级的新货位交给刀枪架（否则满级升级无新内容）
        FurnitureData rack = Find(all, "weapon_rack_02");
        Check("柜台是 1 级货（Phase 2 掌柜工位）", Find(all, "counter_01") != null ? Find(all, "counter_01").requiredRank : -1, 1);
        Check("刀枪架是 4 级货（满级的新货）", rack != null ? rack.requiredRank : -1, 4);
        Check("4 级解锁文案含刀枪架", InnRank.Of(4).unlockText.Contains("刀枪架"), true);

        // 1 级能买到的家具总价不能高到「首日买不起任何组合」
        int cheapestBed = int.MaxValue;
        for (int i = 0; i < all.Count; i++)
        {
            FurnitureData f = all[i];
            if (f.requiredRank == 1 && f.providesTags != null && f.providesTags.Contains(FurnitureTag.Lodging))
            {
                cheapestBed = Mathf.Min(cheapestBed, f.price);
            }
        }

        Check("1 级有买得起的床", cheapestBed < 150, true);
    }

    private static void CheckNotLocked(List<FurnitureData> all, string id, string name)
    {
        FurnitureData f = Find(all, id);
        Check($"{name}（{id}）开局就能买", f != null ? f.requiredRank : -1, 1);
    }

    private static FurnitureData Find(List<FurnitureData> all, string id)
    {
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].furnitureId == id)
            {
                return all[i];
            }
        }

        return null;
    }

    // ── 存档字段 ───────────────────────────────────────

    private static void CheckLayoutData()
    {
        Check("存档版本 ≥8（至少含第 17 周正邪秤）", InnLayoutData.CurrentVersion >= 8, true);
        Check("新存档默认 1 级", new InnLayoutData().innRank, 1);

        InnLayoutData data = new InnLayoutData { innRank = 3 };
        string json = JsonUtility.ToJson(data);
        InnLayoutData back = JsonUtility.FromJson<InnLayoutData>(json);
        Check("等级能存进 JSON 再读回来", back != null ? back.innRank : -1, 3);
        Check("JSON 里带着 innRank 字段", json.Contains("innRank"), true);

        // 旧档（version 3）没有这个字段 → 反序列化走字段初始值 1（兜底后也是 1 级）
        InnLayoutData legacy = JsonUtility.FromJson<InnLayoutData>("{\"version\":3,\"furnitures\":[]}");
        Check("旧存档读出来等级是 1（字段默认兜底）", legacy != null ? legacy.innRank : -1, 1);
        Check("旧存档经 Clamp 仍是 1 级", InnRank.Clamp(legacy != null ? legacy.innRank : 0), 1);
    }

    // ── 辅助 ───────────────────────────────────────────

    private static List<T> LoadAll<T>() where T : Object
    {
        List<T> result = new List<T>();
        string[] guids = AssetDatabase.FindAssets($"t:{typeof(T).Name}");
        for (int i = 0; i < guids.Length; i++)
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guids[i]));
            if (asset != null)
            {
                result.Add(asset);
            }
        }

        return result;
    }

    private static void Check(string label, object actual, object expected)
    {
        bool ok = Equals(actual, expected);
        if (ok)
        {
            passed++;
            return;
        }

        failures.Add($"{label}：期望 {expected}，实际 {actual}");
    }
}
