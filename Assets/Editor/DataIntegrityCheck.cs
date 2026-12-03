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

            sb.AppendLine($"  {f.furnitureId,-16} {f.price,4} 两  [{tagText}]  {f.gridSize.x}×{f.gridSize.y}");
        }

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
            warnings.Add("没有 GuestData 资产，运行时会用 InnDirector 内置默认三型");
        }

        for (int i = 0; i < guests.Count; i++)
        {
            GuestData g = guests[i];
            string need = g.requiredTag.ToString();
            bool reachable = providers.TryGetValue(g.requiredTag, out List<string> who) && who.Count > 0;
            string faction = GuestFactionInfo.HasFaction(g.faction)
                ? GuestFactionInfo.DisplayName(g.faction)
                : "无门无派";

            sb.AppendLine($"  {g.displayName,-6} [{faction}] 倍率 {g.roomFeeMultiplier:0.0}  耐心 {g.patienceSeconds:0}s  " +
                          $"需求 {need}" +
                          (g.requiredTag == FurnitureTag.Lodging ? "（仅需床）" : $"（且距入口≥{g.minDistanceToEntry}格）") +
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
                errors.Add($"{g.displayName}：需求 {need} 没有任何家具能提供，该客人永远无法被满足");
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
}
