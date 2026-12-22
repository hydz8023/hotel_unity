using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 数据完整性自检：确认家具标签、客人需求、经营配置三者能对上。
/// 重点是「标签是否真的反序列化出来了」——资产被手改过格式时，Unity 会静默丢掉 List 内容，
/// 表现是游戏能跑但所有客人必然流失，很难从画面上看出来。
/// </summary>
public class DataIntegrityWindow : EditorWindow
{
    private string report = string.Empty;
    private Vector2 scroll;

    [MenuItem("Tools/客栈/自检 数据完整性")]
    public static void Open()
    {
        DataIntegrityWindow window = GetWindow<DataIntegrityWindow>("数据自检");
        window.minSize = new Vector2(560, 460);
        window.report = BuildReport();
        window.Show();
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("家具标签 → 客人需求 → 经济配置 的一致性检查（只读）", EditorStyles.boldLabel);
        EditorGUILayout.Space(4);

        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.TextArea(report, GUILayout.ExpandHeight(true));
        EditorGUILayout.EndScrollView();

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("重新检查"))
        {
            report = BuildReport();
        }

        if (GUILayout.Button("复制到剪贴板"))
        {
            EditorGUIUtility.systemCopyBuffer = report;
        }

        EditorGUILayout.EndHorizontal();
    }

    private static string BuildReport()
    {
        StringBuilder sb = new StringBuilder();
        List<string> errors = new List<string>();
        List<string> warnings = new List<string>();

        sb.AppendLine("=== 数据完整性自检 ===");
        sb.AppendLine($"时间 {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine();

        // ── 家具标签 ──
        List<FurnitureData> furnitures = LoadAll<FurnitureData>();
        HashSet<string> furnitureIds = new HashSet<string>();
        for (int i = 0; i < furnitures.Count; i++)
        {
            if (!string.IsNullOrEmpty(furnitures[i].furnitureId))
            {
                furnitureIds.Add(furnitures[i].furnitureId);
            }
        }

        sb.AppendLine($"--- 家具（{furnitures.Count} 件）---");
        if (furnitures.Count == 0)
        {
            errors.Add("没有找到任何 FurnitureData 资产，商店会是空的");
        }

        // 每一类标签谁能提供
        Dictionary<FurnitureTag, List<string>> providers = new Dictionary<FurnitureTag, List<string>>();
        foreach (FurnitureTag tag in System.Enum.GetValues(typeof(FurnitureTag)))
        {
            providers[tag] = new List<string>();
        }

        for (int i = 0; i < furnitures.Count; i++)
        {
            FurnitureData f = furnitures[i];
            List<FurnitureTag> tags = f.providesTags;

            if (tags == null)
            {
                errors.Add($"{f.furnitureId}：providesTags 为 null（资产字段可能被破坏）");
                sb.AppendLine($"  {f.furnitureId,-16} {f.price,4} 两  ⚠ 标签读取失败");
                continue;
            }

            string tagText;
            if (tags.Count == 0)
            {
                tagText = "—（纯装饰）";
            }
            else
            {
                string[] names = new string[tags.Count];
                for (int t = 0; t < tags.Count; t++)
                {
                    names[t] = tags[t].ToString();
                    if (!providers[tags[t]].Contains(f.furnitureId))
                    {
                        providers[tags[t]].Add(f.furnitureId);
                    }
                }

                tagText = string.Join("/", names);
            }

            sb.AppendLine($"  {f.furnitureId,-16} {f.price,4} 两  [{tagText}]  {f.gridSize.x}×{f.gridSize.y}  {InnFurnitureInfo.FunctionText(f)}");

            // 功能数值必须挂在对的标签上：错挂的话商店会写出「餐位 4」但餐饮根本不生效
            bool hasDining = tags.Contains(FurnitureTag.Dining);
            bool hasLodging = tags.Contains(FurnitureTag.Lodging);
            bool hasStorage = tags.Contains(FurnitureTag.Storage);

            if (f.diningSeats > 0 && !hasDining)
            {
                errors.Add($"{f.furnitureId}：有餐位 {f.diningSeats} 但没有 Dining 标签，餐位不生效");
            }

            if (f.diningSeats < 0 || f.roomFeeBonus < 0 || f.mealBonus < 0)
            {
                errors.Add($"{f.furnitureId}：功能数值出现负数（餐位/房费加成/备料加成）");
            }

            if (f.roomFeeBonus > 0 && !hasLodging)
            {
                errors.Add($"{f.furnitureId}：有房费加成 {f.roomFeeBonus} 但不是床（Lodging），加成会被忽略");
            }

            if (f.mealBonus > 0 && !hasStorage)
            {
                errors.Add($"{f.furnitureId}：有备料加成 {f.mealBonus} 但没有 Storage 标签，加成不生效");
            }

            if (hasDining && f.diningSeats <= 0)
            {
                warnings.Add($"{f.furnitureId}：是餐饮家具但餐位为 0，买了不提升餐饮收入");
            }

            // Phase 2：分区掩码只能取 0（不限）或 1/2/4 的组合
            if ((f.allowedZoneMask & ~FurnitureData.ZoneMaskAll) != 0)
            {
                errors.Add($"{f.furnitureId}：allowedZoneMask 有非法位 {f.allowedZoneMask}（只能是 1 大堂 / 2 二楼 / 4 后院，或 0 不限）");
            }

            if (f.price <= 0)
            {
                warnings.Add($"{f.furnitureId}：价格为 {f.price}，商店会白送");
            }
        }

        // 商店分类页必须覆盖所有分类，且每个分类只能落在一个页签里
        Dictionary<FurnitureCategory, int> tabHits = new Dictionary<FurnitureCategory, int>();
        foreach (FurnitureCategory category in System.Enum.GetValues(typeof(FurnitureCategory)))
        {
            tabHits[category] = 0;
        }

        for (int i = 0; i < InnFurnitureInfo.ShopTabs.Length; i++)
        {
            ShopCategoryTab tab = InnFurnitureInfo.ShopTabs[i];
            if (tab.categories == null)
            {
                continue;
            }

            for (int c = 0; c < tab.categories.Length; c++)
            {
                if (tabHits.ContainsKey(tab.categories[c]))
                {
                    tabHits[tab.categories[c]]++;
                }
                else
                {
                    errors.Add($"商店页签「{tab.label}」引用了不存在的分类 {tab.categories[c]}");
                }
            }
        }

        foreach (KeyValuePair<FurnitureCategory, int> pair in tabHits)
        {
            if (pair.Value == 0)
            {
                errors.Add($"商店分类 {pair.Key} 没有任何页签收录，这类家具在商店里买不到");
            }
            else if (pair.Value > 1)
            {
                warnings.Add($"商店分类 {pair.Key} 同时落在 {pair.Value} 个页签里，会重复出现");
            }
        }

        sb.AppendLine($"  商店页签：{string.Join(" / ", System.Array.ConvertAll(InnFurnitureInfo.ShopTabs, t => t.label))}");
        sb.AppendLine();
        sb.AppendLine("--- 标签供给 ---");
        foreach (KeyValuePair<FurnitureTag, List<string>> pair in providers)
        {
            string who = pair.Value.Count == 0 ? "无" : string.Join(", ", pair.Value);
            sb.AppendLine($"  {pair.Key,-8} ← {who}");

            if (pair.Value.Count == 0)
            {
                if (pair.Key == FurnitureTag.Lodging)
                {
                    errors.Add("没有任何家具提供 Lodging（床），所有客人都会因「没有床」离场");
                }
                else if (pair.Key == FurnitureTag.Kitchen || pair.Key == FurnitureTag.Dining)
                {
                    warnings.Add($"没有家具提供 {pair.Key}，餐饮收入永远不会产生");
                }
                else if (pair.Key == FurnitureTag.Rug || pair.Key == FurnitureTag.Decor || pair.Key == FurnitureTag.Deluxe)
                {
                    // 第 12 周：这三个是房间标签的条件，缺了只是对应房型做不出来
                    warnings.Add($"没有家具提供 {pair.Key}，对应的房间标签无法成立（见 RoomTagInfo.Requirement）");
                }
                else
                {
                    errors.Add($"没有家具提供 {pair.Key}，需要该标签的客人必然流失");
                }
            }
        }

        sb.AppendLine();

        // ── 客人 ──
        List<GuestData> guests = LoadAll<GuestData>();
        sb.AppendLine($"--- 客人（{guests.Count} 型）---");
        if (guests.Count == 0)
        {
            warnings.Add("没有 GuestData 资产，运行时会用 InnDirector 内置默认五型");
        }

        for (int i = 0; i < guests.Count; i++)
        {
            GuestData g = guests[i];
            string need = RoomTagInfo.DisplayName(g.desiredRoomTag);
            bool reachable = RoomTagReachable(g.desiredRoomTag, providers);
            string faction = GuestFactionInfo.HasFaction(g.faction)
                ? GuestFactionInfo.DisplayName(g.faction)
                : "无门无派";

            sb.AppendLine($"  {g.displayName,-6} [{faction}] 倍率 {g.roomFeeMultiplier:0.0}  耐心 {g.patienceSeconds:0}s  " +
                          $"要 {need} 房（{RoomTagInfo.Requirement(g.desiredRoomTag)}）" +
                          $"  失败 {g.failBehavior}");

            if (!GuestFactionInfo.IsDefined(g.faction))
            {
                errors.Add($"{g.displayName}：faction={(int)g.faction} 不是合法势力值（手改资产塞了越界整数）");
            }

            if (string.IsNullOrWhiteSpace(g.complaintLine))
            {
                warnings.Add($"{g.displayName}：complaintLine 为空，缺需求时气泡只会显示原因，少了江湖味");
            }

            if (g.patienceSeconds <= 1f)
            {
                errors.Add($"{g.displayName}：耐心 {g.patienceSeconds}s 太短，玩家来不及反应");
            }

            if (!reachable)
            {
                errors.Add($"{g.displayName}：想要{need}房，但没有任何家具组合能满足，该客人永远无法被满足");
            }
        }

        // 第 14 周：四条势力必须各有客型。少一路的话，该势力的好感只能靠事件涨 ——
        // 四个事件加起来最多 +16，摸不到「敬重 +35」，它的独家菜就成了永远解不开的死代码。
        // 朝廷原本就是这种状态（只有正派/邪派/商帮有客人），补了「官差」才补齐。
        if (guests.Count > 0)
        {
            for (int i = 0; i < InnFavor.Factions.Length; i++)
            {
                GuestFaction faction = InnFavor.Factions[i];
                bool covered = false;
                for (int j = 0; j < guests.Count; j++)
                {
                    if (guests[j].faction == faction)
                    {
                        covered = true;
                        break;
                    }
                }

                if (!covered)
                {
                    errors.Add($"{GuestFactionInfo.DisplayName(faction)} 没有任何客型：" +
                               "该势力好感只能靠事件涨，到不了「敬重」，独家菜永远解锁不了");
                }
            }
        }

        sb.AppendLine();

        // ── 配置 ──
        InnConfig config = AssetDatabase.LoadAssetAtPath<InnConfig>("Assets/Resources/InnConfig.asset");
        sb.AppendLine("--- 经营配置 ---");
        if (config == null)
        {
            warnings.Add("Assets/Resources/InnConfig.asset 不存在，运行时会用代码默认值（无法在 Inspector 调参）");
            sb.AppendLine("  未找到资产，使用代码默认值");
        }
        else
        {
            sb.AppendLine($"  房费基准 {config.baseRoomFee} ｜ 餐饮 {config.mealPrice} ｜ 客流 {config.guestsPerDayMin}–{config.guestsPerDayMax}");
            sb.AppendLine($"  到达间隔 {config.spawnIntervalMin:0}–{config.spawnIntervalMax:0}s ｜ 网格基准 {config.gridSize.x}×{config.gridSize.y}");
            sb.AppendLine($"  扩建 {config.expandCost} 起 / 每次 +{config.expandCostGrowth} / 上限 {config.expandMaxTimes} 次 ｜ 静修距离 {config.quietDistance}");

            if (config.baseRoomFee <= 0)
            {
                errors.Add("baseRoomFee ≤ 0，客人入住不产生收入");
            }

            if (config.guestsPerDayMin > config.guestsPerDayMax)
            {
                errors.Add("guestsPerDayMin > guestsPerDayMax，Random.Range 会得到区间外的值");
            }

            if (config.spawnIntervalMin > config.spawnIntervalMax)
            {
                errors.Add("spawnIntervalMin > spawnIntervalMax，到达间隔不可控");
            }

            sb.AppendLine($"  对街「{config.rivalName}」声誉 {config.rivalReputation:0} / 日涨 {config.rivalDailyGrowth:0.0}" +
                          $" / 基准份额 {config.rivalStealBase * 100f:0.#}% / 每点声誉差 {config.rivalStealPerPoint * 100f:0.##}%");

            if (config.rivalReputation < 0f || config.rivalReputation > 100f)
            {
                errors.Add($"rivalReputation={config.rivalReputation} 超出 0–100，分流公式会被 clamp 吃掉设定");
            }

            if (config.rivalStealBase < 0f || config.rivalStealBase > 0.9f)
            {
                errors.Add($"rivalStealBase={config.rivalStealBase} 不合理（应为 0–0.9 的比例）");
            }

            if (config.rivalDailyGrowth < 0f)
            {
                errors.Add("rivalDailyGrowth < 0，对街会比开局更弱，声誉机制会反过来");
            }

            if (config.guestsPerDayMin <= InnRival.MinStealRate * 10f)
            {
                warnings.Add("本镇客流很低，对街分走 1 位后玩家可能只剩 1–2 位客人，节奏会很拖");
            }
        }

        sb.AppendLine();

        // ── 委托 ──
        sb.AppendLine("--- 委托 ---");
        List<InnQuest> quests = InnQuestCatalog.BuildAll();
        // 第 18 周起是「主线 8 + 支线 7」，不再是 v0.3 的 3–5 条；
        // 数量本身不是问题，问题是没有主线（玩家不知道该往哪走）或支线少于 5 条（内容太薄）。
        int mainQuests = 0;
        int sideQuests = 0;
        for (int i = 0; i < quests.Count; i++)
        {
            if (quests[i].IsMain) mainQuests++; else sideQuests++;
        }

        sb.AppendLine($"  共 {quests.Count} 条（主线 {mainQuests} / 支线 {sideQuests}）");
        if (mainQuests == 0)
        {
            warnings.Add("委托表里没有主线条目 —— 玩家会不知道该往哪走");
        }

        if (sideQuests < 5)
        {
            warnings.Add($"支线只有 {sideQuests} 条，低于排期口径的 5 条");
        }

        HashSet<string> questIds = new HashSet<string>();
        int silverTotal = 0;
        for (int i = 0; i < quests.Count; i++)
        {
            InnQuest q = quests[i];
            sb.AppendLine($"  {q.id,-16} {q.title}　{q.description}　奖 {q.RewardText}");
            silverTotal += q.rewardSilver;

            if (!questIds.Add(q.id))
            {
                errors.Add($"委托 id 重复：{q.id}");
            }

            if (q.target <= 0)
            {
                errors.Add($"委托 {q.id} 的目标值 {q.target} ≤ 0，永远无法完成");
            }

            if (q.chapter < 0 || q.chapter > InnStory.ChapterCount)
            {
                errors.Add($"委托 {q.id} 的章号 {q.chapter} 越界（0 = 支线，1–{InnStory.ChapterCount} = 主线）");
            }

            if (q.HasRequirement && quests.FindIndex(x => x.id == q.requiresId) < 0)
            {
                errors.Add($"委托 {q.id} 的前置 {q.requiresId} 不存在，这条永远解不开");
            }

            if (q.goal == InnQuestGoal.ServeGuestType)
            {
                bool found = false;
                for (int g = 0; g < guests.Count; g++)
                {
                    if (guests[g].guestTypeId == q.guestTypeId)
                    {
                        found = true;
                        break;
                    }
                }

                if (!found && guests.Count > 0)
                {
                    errors.Add($"委托 {q.id} 要求接待 {q.guestTypeId}，但没有任何这种客人，永远完不成");
                }
            }

            if (q.GrantsFurniture && furnitureIds.Count > 0 && !furnitureIds.Contains(q.rewardFurnitureId))
            {
                errors.Add($"委托 {q.id} 奖励家具 {q.rewardFurnitureId} 不在家具数据库里，领奖时会作废");
            }
        }

        sb.AppendLine($"  银两奖励合计 {silverTotal} 两（一次性，不应接近一日收入，否则「钱稀缺」会被抹平）");
        sb.AppendLine();

        // ── 成就（第 18 周）──
        sb.AppendLine($"--- 成就（{InnAchievementCatalog.Count} 条）---");
        HashSet<string> achievementIds = new HashSet<string>();
        for (int i = 0; i < InnAchievementCatalog.Count; i++)
        {
            InnAchievement achievement = InnAchievementCatalog.At(i);
            sb.AppendLine($"  {achievement.id,-22} {achievement.title}　{achievement.description}");

            if (!achievementIds.Add(achievement.id))
            {
                errors.Add($"成就 id 重复：{achievement.id}");
            }

            if (achievement.met == null)
            {
                errors.Add($"成就 {achievement.id} 没有判定条件，永远解不开");
            }

            if (achievement.GrantsFurniture && furnitureIds.Count > 0 &&
                !furnitureIds.Contains(achievement.rewardFurnitureId))
            {
                errors.Add($"成就 {achievement.id} 奖励家具 {achievement.rewardFurnitureId} 不在家具数据库里");
            }
        }

        sb.AppendLine();

        // ── 结论 ──
        sb.AppendLine("--- 结论 ---");
        if (errors.Count == 0 && warnings.Count == 0)
        {
            sb.AppendLine("  ✓ 全部通过");
        }

        for (int i = 0; i < errors.Count; i++)
        {
            sb.AppendLine($"  ✗ {errors[i]}");
        }

        for (int i = 0; i < warnings.Count; i++)
        {
            sb.AppendLine($"  ! {warnings[i]}");
        }

        if (errors.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("修复：菜单「客栈/重置基础家具（重建资产）」+「客栈/生成客人数据」重建数据资产。");
        }

        return sb.ToString();
    }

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

    /// <summary>
    /// 这个房间标签能不能靠现有家具做出来。
    /// 与 <see cref="InnRoomLayout.Build"/> 的检测规则一一对应 ——
    /// 那边改条件，这里必须同步，否则自检会说"能达成"而实际做不出来。
    /// </summary>
    private static bool RoomTagReachable(RoomTag tag, Dictionary<FurnitureTag, List<string>> providers)
    {
        bool Has(FurnitureTag t) => providers.TryGetValue(t, out List<string> who) && who.Count > 0;

        if (!Has(FurnitureTag.Lodging))
        {
            return false;
        }

        switch (tag)
        {
            case RoomTag.Quiet: return Has(FurnitureTag.Quiet);
            case RoomTag.Weapon: return Has(FurnitureTag.Weapon) && Has(FurnitureTag.Rug);
            case RoomTag.Elegant: return Has(FurnitureTag.Decor) && Has(FurnitureTag.Deluxe);
            default: return true;
        }
    }
}
