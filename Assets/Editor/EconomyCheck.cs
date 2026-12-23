using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 经济速率体检：用当前 InnConfig / GuestData / 家具价格，推算每日收支速率，
/// 在真跑 playtest 之前先暴露"钱太多（失败信号 B）"或"卡死翻不了盘"的量级问题。
/// 只读资产，不改任何数据。
/// </summary>
public class EconomyCheckWindow : EditorWindow
{
    private const string ConfigPath = "Assets/Resources/InnConfig.asset";

    private string report = string.Empty;
    private Vector2 scroll;

    [MenuItem("Tools/客栈/经济速率体检")]
    public static void Open()
    {
        EconomyCheckWindow window = GetWindow<EconomyCheckWindow>("经济体检");
        window.minSize = new Vector2(560, 460);
        window.report = BuildReport();
        window.Show();
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("按当前配置推算的收支速率（只读，不改任何资产）", EditorStyles.boldLabel);
        EditorGUILayout.Space(4);

        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.TextArea(report, GUILayout.ExpandHeight(true));
        EditorGUILayout.EndScrollView();

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("重新计算"))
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

        InnConfig config = AssetDatabase.LoadAssetAtPath<InnConfig>(ConfigPath);
        bool configFromAsset = config != null;
        if (config == null)
        {
            config = ScriptableObject.CreateInstance<InnConfig>();
        }

        try
        {
            List<GuestData> guests = LoadAll<GuestData>();
            List<FurnitureData> furnitures = LoadAll<FurnitureData>();

            sb.AppendLine("=== 经济速率体检 ===");
            sb.AppendLine(configFromAsset
                ? $"配置来源：{ConfigPath}"
                : $"⚠ 未找到 {ConfigPath}，以下按 InnConfig 代码默认值计算（跑一次「客栈/生成客人数据」可生成资产）");
            float startRep = InnScenarioTable.Get(InnScenario.Roadside).reputation;
            sb.AppendLine($"基准房费 {config.baseRoomFee} / 餐饮单价 {config.mealPrice} / 本镇客流 {config.guestsPerDayMin}–{config.guestsPerDayMax} 人每天" +
                          $"（默认剧本「{InnScenarioTable.Label(InnScenario.Roadside)}」：起始 {InnScenarioTable.Get(InnScenario.Roadside).silver} 两、声誉 {startRep:0}）");
            sb.AppendLine($"到达间隔 {config.spawnIntervalMin:0}–{config.spawnIntervalMax:0} 秒 · 基准网格 大堂 {config.gridSize.x}×{config.gridSize.y} / 二楼·后院 {config.secondFloorGridSize.x}×{config.secondFloorGridSize.y}（按区独立）· 扩建 {config.expandCost} 起，每次 +{config.expandCostGrowth}，每区最多 {config.expandMaxTimes} 次（Phase 6 按区扩建）");
            sb.AppendLine($"接待能力：每张床每天 {Mathf.Max(1, config.bedCapacityPerDay)} 位 → 接客上限 = 床数（有床不等于接得下）");
            sb.AppendLine("开局自带（免费）：大堂 1 木桌 + 4 板凳 + 1 柜台（5 餐位）+ 后院 1 口土灶（只能开 3 道土灶档菜）");

            // 对街分流：三家（Phase 1 后的常态）各按总客流算份额、串行发额度，与 InnRivals.TakeGuests 同一算法。
            // 开局声誉取默认剧本「破败路边店」的 45（不再用 InnReputation.Initial 的 50）。
            int stolenMin = Mathf.RoundToInt(AverageStolen(config, config.guestsPerDayMin, startRep));
            int stolenMax = Mathf.RoundToInt(AverageStolen(config, config.guestsPerDayMax, startRep));
            int effMin = Mathf.Max(1, config.guestsPerDayMin - stolenMin);
            int effMax = Mathf.Max(1, config.guestsPerDayMax - stolenMax);
            sb.AppendLine($"对街三家：{config.rivalName}（{config.rivalReputation:0}）/ {config.rival2Name}（{config.rival2Reputation:0}）/ {config.rival3Name}（{config.rival3Reputation:0}），" +
                          $"开局按声誉 {startRep:0} 算：本镇 {config.guestsPerDayMin} 位分走 {stolenMin}、{config.guestsPerDayMax} 位分走 {stolenMax}");
            sb.AppendLine($"  → 玩家实际到手约 {effMin}–{effMax} 位（声誉涨上去会少分、掉下来会多分；对街每天都在涨）");
            if (config.expandGuestBonus > 0)
            {
                sb.AppendLine($"  扩建有产出：每次 +{config.expandGuestBonus} 客流/日（上面按未扩建计算，实际会更高）");
            }
            else
            {
                sb.AppendLine("  ⚠ expandGuestBonus = 0：扩建只给格子不给产出，对玩家是纯负收益");
            }
            sb.AppendLine();

            // ── 家具成本 ──
            // 只把「带玩法标签」的家具算进回本周期：纯装饰玩家可以不买，计入会高估所需资金
            int furnitureTotal = 0;
            int decorTotal = 0;
            int playableCount = 0;
            int starterFree = 0;
            sb.AppendLine("--- 家具（价格 / 提供标签）---");
            if (furnitures.Count == 0)
            {
                sb.AppendLine("  未找到 FurnitureData 资产，跳过家具成本统计");
            }
            else
            {
                // Phase 5：后厨设备（kitchenStation）与院子守夜件（nightGuardBonus）也是玩法件 ——
                // 没有标签不等于纯装饰（蒸笼/烤炉/狗窝/灯笼都靠这两个字段吃饭）
                Dictionary<string, FurnitureData> byId = new Dictionary<string, FurnitureData>();
                for (int i = 0; i < furnitures.Count; i++)
                {
                    FurnitureData f = furnitures[i];
                    byId[f.furnitureId] = f;
                    bool playable = IsPlayable(f);
                    if (playable)
                    {
                        furnitureTotal += f.price;
                        playableCount++;
                    }
                    else
                    {
                        decorTotal += f.price;
                    }

                    string extra = f.kitchenStation != KitchenStation.None
                        ? $" 工位:{KitchenStationRules.Name(f.kitchenStation)}"
                        : (f.nightGuardBonus > 0 ? $" 夜防:{f.nightGuardBonus}" : string.Empty);
                    sb.AppendLine($"  {f.furnitureId,-16} {f.price,4} 两  [{TagList(f.providesTags)}]{extra}  {f.gridSize.x}×{f.gridSize.y}");
                }

                // Phase 2/5：开局自带的桌椅/柜台/土灶免费送，不能算进「要攒多少钱」——
                // 按 starter 里的 id 扣掉清单里的那一件（同 id 只算一件，板凳 4 张只抵 1 张，其余本来就 0 元）
                List<string> countedStarter = new List<string>();
                for (int i = 0; i < InnStarterLayout.Items.Length; i++)
                {
                    string id = InnStarterLayout.Items[i].furnitureId;
                    if (countedStarter.Contains(id))
                    {
                        continue;
                    }

                    if (byId.TryGetValue(id, out FurnitureData starterData) && IsPlayable(starterData))
                    {
                        starterFree += starterData.price;
                        countedStarter.Add(id);
                    }
                }

                furnitureTotal -= starterFree;

                // 床位是「可重复购买」的量投入：一晚接满 guestsPerDayMax 位需要若干张床，
                // 上面只按"每种一件"计了 1 张床，这里补齐差额，否则会把满配成本低估一半以上。
                int perBed = Mathf.Max(1, config.bedCapacityPerDay);
                int bedsNeeded = Mathf.CeilToInt(config.guestsPerDayMax / (float)perBed);
                int bedUnitPrice = PriceOf(furnitures, "bed_01", 25);
                int extraBeds = Mathf.Max(0, bedsNeeded - 1);
                furnitureTotal += extraBeds * bedUnitPrice;

                sb.AppendLine($"  玩法家具 {playableCount} 件（每件一件，含后厨设备与守夜件）= {furnitureTotal - extraBeds * bedUnitPrice + starterFree} 两");
                sb.AppendLine($"  减开局自带（免费）：{-starterFree} 两（木桌/板凳/土灶等，见 InnStarterLayout）");
                sb.AppendLine($"  床位需求：一晚接满 {config.guestsPerDayMax} 位 → {bedsNeeded} 张床，补齐 {extraBeds} 张 × {bedUnitPrice} = {extraBeds * bedUnitPrice} 两");
                sb.AppendLine($"  全部玩法件总价 {furnitureTotal} 两（把玩法内容买全是收集向长线，不参与下面的判定）");
                sb.AppendLine($"  纯装饰另计 {decorTotal} 两（玩家可以不买）");
            }

            sb.AppendLine();

            // ── 单人收入 ──
            // 餐饮不再是固定单价：餐位越多越贵。这里按「开局布局」（1 木桌 4 席 + 1 木椅 1 席 = 5 餐位）
            // 算一个基准值，满配能到多少另在下面的阶梯表里给出。
            int startSeats = 5;
            int mealAtStart = NeedMatcher.MealValue(
                new List<PlacedFurnitureInfo> { new PlacedFurnitureInfo(null, 0, startSeats, 0, 0) },
                config.mealPrice,
                config.mealSeatsPerBonus,
                config.mealSeatBonusMax,
                config.mealCabinetBonusMax);

            sb.AppendLine($"--- 餐饮阶梯（基准 {config.mealPrice} 两，每 {config.mealSeatsPerBonus} 餐位 +1，翻台上限 +{config.mealSeatBonusMax}，备料上限 +{config.mealCabinetBonusMax}）---");
            for (int seats = 1; seats <= 24; seats += 1)
            {
                if (seats != 1 && seats % 3 != 0 && seats != 4 && seats != 5 && seats != startSeats)
                {
                    continue;
                }

                int v = NeedMatcher.MealValue(
                    new List<PlacedFurnitureInfo> { new PlacedFurnitureInfo(null, 0, seats, 0, 0) },
                    config.mealPrice, config.mealSeatsPerBonus, config.mealSeatBonusMax, config.mealCabinetBonusMax);
                sb.AppendLine($"  {seats,2} 餐位 → {v,2} 两");
            }
            sb.AppendLine($"  开局布局按 {startSeats} 餐位算，单人餐饮 {mealAtStart} 两");
            sb.AppendLine();

            sb.AppendLine("--- 单人收入（含餐饮，需灶台+桌椅）---");
            float avgGuestIncome = 0f;
            float sumMultiplier = 0f;
            float sumMeal = 0f;
            if (guests.Count == 0)
            {
                // Symbols 与 InnDirector.CreateDefaultGuests 一致
                sb.AppendLine("  未找到 GuestData 资产，按内置默认五型计算");
                float[] multipliers = { 1.0f, 1.3f, 1.4f };
                string[] names = { "普通旅人", "文人", "侠客" };
                for (int i = 0; i < names.Length; i++)
                {
                    int income = Mathf.RoundToInt(config.baseRoomFee * multipliers[i]) + mealAtStart;
                    avgGuestIncome += income;
                    sumMultiplier += multipliers[i];
                    sumMeal += mealAtStart;
                    sb.AppendLine($"  {names[i],-6} 房费 {Mathf.RoundToInt(config.baseRoomFee * multipliers[i]),3} + 餐饮 {mealAtStart,2} = {income,3} 两");
                }

                avgGuestIncome /= names.Length;
            }
            else
            {
                for (int i = 0; i < guests.Count; i++)
                {
                    GuestData g = guests[i];
                    int room = Mathf.RoundToInt(config.baseRoomFee * g.roomFeeMultiplier);
                    int meal = g.wantsMeal ? mealAtStart : 0;
                    int income = room + meal;
                    avgGuestIncome += income;
                    sumMultiplier += g.roomFeeMultiplier;
                    sumMeal += meal;
                    sb.AppendLine($"  {g.displayName,-6} 房费 {room,3} + 餐饮 {meal,2} = {income,3} 两  要 {RoomTagInfo.DisplayName(g.desiredRoomTag)} 房");
                }

                avgGuestIncome /= guests.Count;
            }

            float avgMultiplier = sumMultiplier / Mathf.Max(1, guests.Count == 0 ? 3 : guests.Count);
            float avgMeal = sumMeal / Mathf.Max(1, guests.Count == 0 ? 3 : guests.Count);

            sb.AppendLine($"  平均单人 {avgGuestIncome:0.0} 两（房费 {avgGuestIncome - avgMeal:0.0} + 餐饮 {avgMeal:0.0}）");
            sb.AppendLine();

            // ── 日收入估算 ──
            // 用「玩家实际到手客流」而不是本镇客流：被对街分走的那几位不会进生成队列，
            // 用镇级数字会把日收入高估一成以上，判定跟着失真。
            float dayMin = avgGuestIncome * effMin;
            float dayMax = avgGuestIncome * effMax;
            float dayAvg = (dayMin + dayMax) * 0.5f;

            // dayAvg 是「一开始就全套家具、且零流失」的上限。真实前几天只买得起一部分家具。
            // Phase 2/5 开局自带 1 桌 4 凳 1 柜台 + 后院土灶后，前几天已接近满配（餐位与菜都齐了，只差床），
            // 按 Tools/playtest_sim.py 第 3a 轮实测（三家对手口径：第 1 天 110 → 第 4 天 150 两毛收入）折算系数取 0.85。
            const float earlyFactor = 0.85f;
            float effectiveDayAvg = dayAvg * earlyFactor;

            // 每天还要付的固定开销：在岗的跑堂 + 厨子工钱，外加米/菜每日自动到货
            int dailyWage = config.waiterDailyWage + config.cookDailyWage;
            int restockCost = 0;
            for (int i = 0; i < IngredientInfo.Count; i++)
            {
                IngredientType type = (IngredientType)i;
                restockCost += IngredientInfo.DailyRestock(type) * IngredientInfo.UnitPrice(type);
            }

            float netDayAvg = Mathf.Max(1f, effectiveDayAvg - dailyWage - restockCost);

            sb.AppendLine("--- 日毛收入（全部客人都被满足的理论上限，已扣对街分流）---");
            sb.AppendLine($"  {effMin} 人 = {dayMin:0} 两 ｜ {effMax} 人 = {dayMax:0} 两 ｜ 平均 {dayAvg:0} 两");
            sb.AppendLine($"  实际前几天只买得起部分家具，按仿真实测日均约 {effectiveDayAvg:0} 两（满配的 {earlyFactor * 100f:0}%）");
            sb.AppendLine($"  再扣每天固定开销：工钱 {dailyWage} 两（跑堂 {config.waiterDailyWage} + 厨子 {config.cookDailyWage}）+ 食材自动到货 {restockCost} 两 = 净日均 {netDayAvg:0} 两");
            sb.AppendLine($"  一天理论耗时 ≈ {(effMin - 1) * config.spawnIntervalMin / 60f:0.0}–{(effMax - 1) * config.spawnIntervalMax / 60f:0.0} 分钟（按到达间隔下限/上限）");
            sb.AppendLine();
            sb.AppendLine("--- 委托奖励（一次性，不计入上面的日速率）---");
            sb.AppendLine($"  {InnQuestCatalog.BuildAll().Count} 条委托合计：{QuestRewardSummary()}（家具奖励按单件计，不算进货价）");
            sb.AppendLine();

            // ── 判定 ──
            // ── 判定口径（Phase 6 重定标）──
            // 「全部玩法件买全」在 12 道菜 + 三区后是收集向长线（约 1100 两），拿它当「几天买齐」的标尺
            // 会把正常经济判成翻不了盘。真正的标尺是**核心套件**：仿真 wishlist 那份
            // 「8 张床 + 屏风 + 兵器架 + 1 张椅」= 300 两（桌椅/土灶开局自带），也就是「8 位客人都能接住」。
            int coreTotal = PriceOf(furnitures, "bed_01", 25) * 8
                            + PriceOf(furnitures, "screen_01", 40)
                            + PriceOf(furnitures, "weapon_rack_01", 40)
                            + PriceOf(furnitures, "chair_01", 20);
            sb.AppendLine("--- 判定 ---");
            if (coreTotal > 0)
            {
                float coreDays = coreTotal / Mathf.Max(1f, netDayAvg);
                float allDays = furnitureTotal / Mathf.Max(1f, netDayAvg);
                sb.AppendLine($"  核心套件（8 床 + 屏风 + 兵器架 + 1 椅，桌椅/土灶开局自带）= {coreTotal} 两 → 按净日均 {netDayAvg:0} 两 = {coreDays:0.0} 天买齐");
                sb.AppendLine($"  全部玩法件（含设备/升级件/守夜件）= {furnitureTotal} 两 → 收集向约 {allDays:0.0} 天（长线 15 天局内合理）");

                if (dayAvg >= coreTotal)
                {
                    sb.AppendLine($"  ⚠ 风险 B（不稀缺）：日毛收入 {dayAvg:0} ≥ 核心套件 {coreTotal}，第 2 天就能凑齐，");
                    sb.AppendLine("    之后没有花钱出口，权衡消失。建议：降 baseRoomFee 或减少 guestsPerDay。");
                }
                else if (coreDays > 8f)
                {
                    sb.AppendLine($"  ⚠ 风险 B（翻不了盘）：攒齐核心套件要 {coreDays:0.0} 天（>8），玩家看不到成长。");
                    sb.AppendLine("    建议提高日收入或下调家具价格。");
                }
                else if (coreDays < 2f)
                {
                    sb.AppendLine($"  ⚠ 风险 B（不稀缺）：净日均 {netDayAvg:0} 两，{coreDays:0.0} 天就凑齐核心套件 —— 花钱出口太少。");
                }
                else
                {
                    sb.AppendLine($"  ✓ 量级合理：约 {coreDays:0.0} 天凑齐核心套件（目标 4 天左右，区间 2–8 天），前 3 天处在「还要取舍」的区间。");
                }

                // ── 具体调参建议 ──
                // 目标：4 天凑齐核心套件（与仿真 3a 轮「第 3–4 天补齐」对齐）。
                const int targetDays = 4;
                float targetDayAvg = coreTotal / (float)targetDays;
                float avgGuestCount = (config.guestsPerDayMin + config.guestsPerDayMax) * 0.5f;
                float targetPerGuest = targetDayAvg / Mathf.Max(1f, avgGuestCount);

                if (netDayAvg > targetDayAvg * 1.15f)
                {
                    sb.AppendLine();
                    sb.AppendLine($"--- 调参建议（目标：{targetDays} 天凑齐核心套件 {coreTotal} 两 → 净日均 {targetDayAvg:0} 两，单人 {targetPerGuest:0.0} 两）---");
                    sb.AppendLine($"  上面的日收入是「全部客人都被满足」的上限；实际前几天只有部分家具，实测净日均约 {netDayAvg:0} 两。");

                    float roomBudget = targetPerGuest - avgMeal;
                    if (roomBudget < 3f)
                    {
                        int suggestedMeal = Mathf.Max(1, Mathf.RoundToInt(targetPerGuest * 0.35f));
                        sb.AppendLine($"  ⚠ 餐饮已占单人收入 {avgMeal:0.0} 两，只降房费到不了目标。");
                        sb.AppendLine($"     A. 降餐饮：mealPrice {config.mealPrice} → {suggestedMeal}（压到单人收入的 ~35%），房费保持 {config.baseRoomFee}");
                    }
                    else
                    {
                        int suggestedFee = Mathf.Max(3, Mathf.RoundToInt(roomBudget / Mathf.Max(0.01f, avgMultiplier) / 2f) * 2);
                        sb.AppendLine($"  A. 降房费：baseRoomFee {config.baseRoomFee} → {suggestedFee}（客流 {config.guestsPerDayMin}–{config.guestsPerDayMax} 不变）");
                    }

                    float suggestedGuests = targetDayAvg / Mathf.Max(1f, avgGuestIncome);
                    int gMin = Mathf.Max(1, Mathf.FloorToInt(suggestedGuests * 0.75f));
                    int gMax = Mathf.Max(gMin + 1, Mathf.RoundToInt(suggestedGuests * 1.25f));
                    sb.AppendLine($"  B. 减客流：guestsPerDay {config.guestsPerDayMin}–{config.guestsPerDayMax} → {gMin}–{gMax}（单价不变）");
                    sb.AppendLine("  两项都只改 Assets/Resources/InnConfig.asset，不动代码。改完点「重新计算」复核。");
                }
            }
            // ── 起始银两能不能凑出关键组合 ──
            // 兜底值必须与 Assets/Data/*.asset 及 FurnitureGenerator.GetSpec 保持一致
            // 兜底值必须与 Assets/Data/*.asset 及 FurnitureGenerator.GetSpec 保持一致
            int bedPrice = PriceOf(furnitures, "bed_01", 25);
            int screenPrice = PriceOf(furnitures, "screen_01", 40);
            int weaponPrice = PriceOf(furnitures, "weapon_rack_01", 40);
            int rugPrice = PriceOf(furnitures, "rug_01", 35);
            int stovePrice = PriceOf(furnitures, "stove_01", 40);
            int tablePrice = PriceOf(furnitures, "table_01", 20);
            int startSilver = InnScenarioTable.Get(InnScenario.Roadside).silver;

            // Phase 4/5：兵器房要「兵器架 + 地毯」同房、餐位与土灶开局自带
            int travelerKit = bedPrice;
            int scholarKit = bedPrice + screenPrice;
            int swordsmanKit = bedPrice + weaponPrice + rugPrice;
            int fullKit = bedPrice * 4 + screenPrice + weaponPrice + rugPrice;

            sb.AppendLine();
            sb.AppendLine($"--- 起始 {startSilver} 两的可行性（家具价格合计；桌椅/土灶开局自带）---");
            sb.AppendLine($"  只接普通旅人：床 = {travelerKit}");
            sb.AppendLine($"  加接文人：床+屏风 = {scholarKit}");
            sb.AppendLine($"  加接侠客：床+兵器架+地毯 = {swordsmanKit}");
            sb.AppendLine($"  4 床三类全接：4 床+屏风+兵器架+地毯 = {fullKit}");

            if (fullKit > startSilver)
            {
                sb.AppendLine("  ✓ 首日必须取舍（凑不齐 4 床全套），符合「布置即决策」");
            }
            else
            {
                sb.AppendLine("  ⚠ 起始银两能一次凑齐全套需求，首日没有取舍压力，建议下调起始银两或上调家具价格");
            }

            int afterScholar = startSilver - scholarKit;
            if (afterScholar < config.expandCost)
            {
                sb.AppendLine($"  ✓ 接文人后只剩 {afterScholar} 两，不够首扩 {config.expandCost} 两 → 「先摆还是先阔」的冲突成立");
            }

            AppendRankCurve(sb, config, bedPrice, netDayAvg, effMin, effMax);

            return sb.ToString();
        }
        finally
        {
            if (!configFromAsset && config != null)
            {
                DestroyImmediate(config);
            }
        }
    }

    /// <summary>
    /// 等级曲线（第 13 周）：把「升到第 N 级最少要花多少钱」换算成天数和累计游戏时长，
    /// 判断「1 小时能到中级客栈」这条里程碑是否成立。
    ///
    /// 算法是**下界**：只算扩建、升级费、床位，不含屏风/灶台/柜子这些别的东西。
    /// 所以真实到达时间只会比这里更晚 —— 这里报「已经超了」就是真的超了。
    /// </summary>
    /// <summary>
    /// 等级曲线（第 13 周）：把「升到第 N 级最少要花多少钱」换算成天数和累计游戏时长，
    /// 判断「1 小时能到中级客栈」这条里程碑是否成立。
    ///
    /// 算法是**下界**：只算扩建、升级费、床位，不含屏风/灶台/柜子这些别的东西。
    /// 所以真实到达时间只会比这里更晚 —— 这里报「已经超了」就是真的超了。
    /// </summary>
    private static void AppendRankCurve(
        StringBuilder sb, InnConfig config, int bedPrice,
        float netDayAvg, int effMin, int effMax)
    {
        // Phase 6：netDayAvg 已在外面扣过工钱与食材自动到货（毛 × 0.85 − 工钱 − 食材），这里直接用作净日收入。
        float netDaily = Mathf.Max(1f, netDayAvg);

        // 一天实际多长：客人一位一位来，最后一位到店后还要等它做决定
        float avgInterval = (config.spawnIntervalMin + config.spawnIntervalMax) * 0.5f;
        float avgGuests = (effMin + effMax) * 0.5f;
        float minutesPerDay = Mathf.Max(0.5f, (avgGuests - 1f) * avgInterval / 60f + 0.5f);

        sb.AppendLine();
        sb.AppendLine("--- 等级曲线（第 13 周：1 小时能不能到中级客栈）---");
        sb.AppendLine($"  净日收入估算：{netDaily:0} 两/天（毛 × 0.85 − 工钱 − 食材）");
        sb.AppendLine($"  一天约 {minutesPerDay:0.0} 分钟（{avgGuests:0.#} 位客人 × 平均间隔 {avgInterval:0}s）");
        sb.AppendLine("  累计投入只算扩建 + 升级费 + 床位，是下界（不含屏风/灶台/柜子）");

        int expandTimes = 0;
        int expandSpent = 0;
        int upgradeSpent = 0;
        float midMinutes = 0f;
        int midCost = 0;

        for (int level = 2; level <= InnRank.MaxLevel; level++)
        {
            InnRankInfo info = InnRank.Of(level);

            // 扩到这个等级要求的次数（逐次累加，价格每次涨 expandCostGrowth）
            while (expandTimes < info.minExpand)
            {
                expandSpent += Mathf.Max(0, config.expandCost + expandTimes * config.expandCostGrowth);
                expandTimes++;
            }

            upgradeSpent += info.upgradeCost;
            int bedsCost = info.minRooms * bedPrice;
            int cumulative = expandSpent + upgradeSpent + bedsCost;

            float days = cumulative / netDaily;
            float minutes = days * minutesPerDay;

            sb.AppendLine();
            sb.AppendLine($"  {InnRank.Label(level)}：三区累计扩建 {info.minExpand} 次（{expandSpent} 两）" +
                          $" + 升级费 {upgradeSpent} 两 + {info.minRooms} 张床（{bedsCost} 两）" +
                          $" = 约 {cumulative} 两");
            sb.AppendLine($"    客流 +{info.guestBonus}/日、房费 +{info.roomFeeBonus} 两、钱庄额度 {info.loanLimit} 两");
            sb.AppendLine($"    → 约第 {days:0} 天，累计 {minutes:0} 分钟（{minutes / 60f:0.0} 小时）");

            if (level == 3)
            {
                midMinutes = minutes;
                midCost = cumulative;
            }
        }

        sb.AppendLine();
        if (midMinutes <= 70f)
        {
            sb.AppendLine($"  ✓ 「中级客栈」约 {midCost} 两 / {midMinutes:0} 分钟可达（目标：1 小时内），数值成立");
        }
        else
        {
            sb.AppendLine($"  ⚠ 「中级客栈」要 {midCost} 两 / {midMinutes:0} 分钟（>70），1 小时里程碑达不成。");
            sb.AppendLine("    可选：下调 InnRank 里 3 级的 upgradeCost / minRooms，或抬 baseRoomFee。");
        }

        // 贷款：额度上限时的利息占净日收入多少 —— 超过 30% 就是「借了就翻不了身」
        InnBank debt = new InnBank { DailyRate = Mathf.Max(0f, config.loanDailyRate) };
        int maxLoan = InnRank.Of(3).loanLimit;
        debt.TryBorrow(maxLoan, maxLoan);
        float interestShare = debt.InterestDue / netDaily * 100f;
        sb.AppendLine($"  钱庄：{InnRank.Label(3)} 满额借 {maxLoan} 两 → 每天利息 {debt.InterestDue} 两" +
                      $"（净日收入的 {interestShare:0.#}%）" +
                      (interestShare > 30f ? " ⚠ 太重，借了就还不上了" : ""));
    }


    private static List<T> LoadAll<T>() where T : Object
    {
        List<T> result = new List<T>();
        string[] guids = AssetDatabase.FindAssets($"t:{typeof(T).Name}");
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
            {
                result.Add(asset);
            }
        }

        return result;
    }

    /// <summary>
    /// 对街三家在「给定客流的稳态」下平均每天分走几位。
    /// 不能只算一天：InnRival.TakeGuests 是 floor + 跨天 carry 池，6 位客人时三家份额
    /// （约 1.9 位）单日 floor 全是 0，会算出「6 位分走 0、8 位分走 3」这种倒挂。
    /// </summary>
    private static float AverageStolen(InnConfig config, int guestsPerDay, float reputation, int days = 10)
    {
        InnRivals rivals = new InnRivals(
            new InnRival(config.rivalName, config.rivalReputation, config.rivalDailyGrowth,
                config.rivalStealBase, config.rivalStealPerPoint, config.rivalGrudge, config.rivalCounterChance),
            new InnRival(config.rival2Name, config.rival2Reputation, config.rival2DailyGrowth,
                config.rival2StealBase, config.rival2StealPerPoint, config.rival2Grudge, config.rival2CounterChance),
            new InnRival(config.rival3Name, config.rival3Reputation, config.rival3DailyGrowth,
                config.rival3StealBase, config.rival3StealPerPoint, config.rival3Grudge, config.rival3CounterChance));
        int total = 0;
        for (int d = 0; d < days; d++)
        {
            total += rivals.TakeGuests(guestsPerDay, reputation);
        }

        return total / (float)days;
    }

    /// <summary>
    /// 这件家具算不算「玩法件」：带玩法标签，或者能当后厨设备（kitchenStation）/
    /// 提供院子夜防（nightGuardBonus）。蒸笼、烤炉、狗窝、灯笼都没有标签，但都要花钱买到。
    /// </summary>
    private static bool IsPlayable(FurnitureData f)
    {
        if (f == null)
        {
            return false;
        }

        if (f.providesTags != null && f.providesTags.Count > 0)
        {
            return true;
        }

        return f.kitchenStation != KitchenStation.None || f.nightGuardBonus > 0;
    }

    private static int PriceOf(List<FurnitureData> furnitures, string id, int fallback)
    {
        for (int i = 0; i < furnitures.Count; i++)
        {
            if (furnitures[i].furnitureId == id)
            {
                return furnitures[i].price;
            }
        }

        return fallback;
    }

    private static string TagList(List<FurnitureTag> tags)
    {
        if (tags == null || tags.Count == 0)
        {
            return "无玩法标签";
        }

        string[] names = new string[tags.Count];
        for (int i = 0; i < tags.Count; i++)
        {
            names[i] = tags[i].ToString();
        }

        return string.Join("/", names);
    }

    /// <summary>委托奖励合计：银两总额 + 声誉 + 几件家具。一次性收入，判断钱流速率时要单独看。</summary>
    private static string QuestRewardSummary()
    {
        List<InnQuest> quests = InnQuestCatalog.BuildAll();
        int silver = 0;
        float reputation = 0f;
        int furniture = 0;
        for (int i = 0; i < quests.Count; i++)
        {
            silver += quests[i].rewardSilver;
            reputation += quests[i].rewardReputation;
            if (quests[i].GrantsFurniture)
            {
                furniture++;
            }
        }

        string rep = reputation > 0.05f ? $"、声誉 +{reputation:0.#}" : string.Empty;
        string furn = furniture > 0 ? $"、{furniture} 件家具" : string.Empty;
        return $"{silver} 两{rep}{furn}";
    }
}
