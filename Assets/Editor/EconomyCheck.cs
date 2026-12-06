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
            sb.AppendLine($"基准房费 {config.baseRoomFee} / 餐饮单价 {config.mealPrice} / 本镇客流 {config.guestsPerDayMin}–{config.guestsPerDayMax} 人每天（起始银两 150，见场景 PlayerWallet）");
            sb.AppendLine($"到达间隔 {config.spawnIntervalMin:0}–{config.spawnIntervalMax:0} 秒 · 基准网格 {config.gridSize.x}×{config.gridSize.y} · 扩建 {config.expandCost} 起，每次 +{config.expandCostGrowth}，上限 {config.expandMaxTimes} 次");
            sb.AppendLine($"接待能力：每张床每天 {Mathf.Max(1, config.bedCapacityPerDay)} 位 → 接客上限 = 床数（有床不等于接得下）");

            // 对街分流：与 InnRival.StealRate 同一公式，按「开局声誉」估算玩家实际到手客流
            InnRival rival = new InnRival(config.rivalName, config.rivalReputation,
                config.rivalDailyGrowth, config.rivalStealBase, config.rivalStealPerPoint);
            float stealRate = rival.StealRate(InnReputation.Initial);
            int stolenMin = Mathf.RoundToInt(config.guestsPerDayMin * stealRate);
            int stolenMax = Mathf.RoundToInt(config.guestsPerDayMax * stealRate);
            int effMin = Mathf.Max(1, config.guestsPerDayMin - stolenMin);
            int effMax = Mathf.Max(1, config.guestsPerDayMax - stolenMax);
            sb.AppendLine($"对街对手：「{rival.Name}」声誉 {config.rivalReputation:0}（每天 +{config.rivalDailyGrowth:0.0}），" +
                          $"开局按声誉 {InnReputation.Initial:0} 算分走 {stealRate * 100f:0.#}%");
            sb.AppendLine($"  → 本镇 {config.guestsPerDayMin}–{config.guestsPerDayMax} 位里，玩家实际到手约 {effMin}–{effMax} 位" +
                          $"（声誉涨上去会少分、掉下来会多分；对街每天都在涨）");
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
            sb.AppendLine("--- 家具（价格 / 提供标签）---");
            if (furnitures.Count == 0)
            {
                sb.AppendLine("  未找到 FurnitureData 资产，跳过家具成本统计");
            }
            else
            {
                for (int i = 0; i < furnitures.Count; i++)
                {
                    FurnitureData f = furnitures[i];
                    bool playable = f.providesTags != null && f.providesTags.Count > 0;
                    if (playable)
                    {
                        furnitureTotal += f.price;
                        playableCount++;
                    }
                    else
                    {
                        decorTotal += f.price;
                    }

                    sb.AppendLine($"  {f.furnitureId,-16} {f.price,4} 两  [{TagList(f.providesTags)}]  {f.gridSize.x}×{f.gridSize.y}");
                }

                // 床位是「可重复购买」的量投入：一晚接满 guestsPerDayMax 位需要若干张床，
                // 上面只按"每种一件"计了 1 张床，这里补齐差额，否则会把满配成本低估一半以上。
                int perBed = Mathf.Max(1, config.bedCapacityPerDay);
                int bedsNeeded = Mathf.CeilToInt(config.guestsPerDayMax / (float)perBed);
                int bedUnitPrice = PriceOf(furnitures, "bed_01", 25);
                int extraBeds = Mathf.Max(0, bedsNeeded - 1);
                furnitureTotal += extraBeds * bedUnitPrice;

                sb.AppendLine($"  玩法家具 {playableCount} 件（每件一件）= {furnitureTotal - extraBeds * bedUnitPrice} 两");
                sb.AppendLine($"  床位需求：一晚接满 {config.guestsPerDayMax} 位 → {bedsNeeded} 张床，补齐 {extraBeds} 张 × {bedUnitPrice} = {extraBeds * bedUnitPrice} 两");
                sb.AppendLine($"  满配总价 {furnitureTotal} 两（回本周期按这个算）");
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
                sb.AppendLine("  未找到 GuestData 资产，按内置默认三型计算");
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

            // dayAvg 是「一开始就全套家具、且零流失」的上限。真实前几天只买得起一部分家具，
            // 按 500 次仿真的实测（Tools/playtest_sim.py）折算系数约 0.55，用于后面判断「几天买齐」。
            float effectiveDayAvg = dayAvg * 0.55f;

            sb.AppendLine("--- 日毛收入（全部客人都被满足的理论上限，已扣对街分流）---");
            sb.AppendLine($"  {effMin} 人 = {dayMin:0} 两 ｜ {effMax} 人 = {dayMax:0} 两 ｜ 平均 {dayAvg:0} 两");
            sb.AppendLine($"  实际前几天只买得起部分家具，按仿真实测日均约 {effectiveDayAvg:0} 两（满配的 55%）");
            sb.AppendLine($"  一天理论耗时 ≈ {(effMin - 1) * config.spawnIntervalMin / 60f:0.0}–{(effMax - 1) * config.spawnIntervalMax / 60f:0.0} 分钟（按到达间隔下限/上限）");
            sb.AppendLine();
            sb.AppendLine("--- 委托奖励（一次性，不计入上面的日速率）---");
            sb.AppendLine($"  {InnQuestCatalog.BuildAll().Count} 条委托合计：{QuestRewardSummary()}（家具奖励按单件计，不算进货价）");
            sb.AppendLine();

            // ── 判定 ──
            sb.AppendLine("--- 判定 ---");
            if (furnitureTotal > 0)
            {
                float daysToBuyAll = furnitureTotal / Mathf.Max(1f, effectiveDayAvg);
                sb.AppendLine($"  买齐全部家具需 {furnitureTotal} 两 → 按日均 {daysToBuyAll:0.0} 天可买完");

                if (dayAvg >= furnitureTotal)
                {
                    sb.AppendLine($"  ⚠ 风险 B（不稀缺）：日毛收入 {dayAvg:0} ≥ 家具总价 {furnitureTotal}，第 2 天就能买齐全部家具，");
                    sb.AppendLine("    之后没有花钱出口，权衡消失。建议：降 baseRoomFee 或减少 guestsPerDay，");
                    sb.AppendLine($"    让「一天净收入 ≈ 1 件家具」——目标日均 30–70 两（当前 {dayAvg:0}）。");
                }
                else if (daysToBuyAll > 8f)
                {
                    sb.AppendLine($"  ⚠ 风险 B（翻不了盘）：攒齐全部家具要 {daysToBuyAll:0.0} 天，demo 只有 2–3 天，玩家看不到成长。");
                    sb.AppendLine("    建议提高日收入或下调家具价格。");
                }
                else
                {
                    sb.AppendLine($"  ✓ 量级合理：约 {daysToBuyAll:0.0} 天买齐全部家具，前 3 天处在「还要取舍」的区间。");
                }

                // ── 具体调参建议 ──
                // 目标：第 4 天凑齐「全部玩法家具」。定 4 而不是 3，是因为家具涨价后第 1 天只够买 2 件，
                // 3 天齐会逼着玩家跳过取舍直接攒钱（仿真里 3 天只到 5/6 件，实际手感最好）。
                const int targetDays = 4;
                float targetDayAvg = furnitureTotal / (float)targetDays;
                float avgGuestCount = (config.guestsPerDayMin + config.guestsPerDayMax) * 0.5f;
                float targetPerGuest = targetDayAvg / Mathf.Max(1f, avgGuestCount);

                if (effectiveDayAvg > targetDayAvg * 1.15f)
                {
                    sb.AppendLine();
                    sb.AppendLine($"--- 调参建议（目标：{targetDays} 天买齐 {furnitureTotal} 两 → 日均 {targetDayAvg:0} 两，单人 {targetPerGuest:0.0} 两）---");
                    sb.AppendLine($"  上面的日收入是「全部客人都被满足」的上限；实际前几天只有部分家具，实测日均约 {effectiveDayAvg:0} 两。");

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
            int stovePrice = PriceOf(furnitures, "stove_01", 40);
            int tablePrice = PriceOf(furnitures, "table_01", 20);

            int travelerKit = bedPrice;
            int scholarKit = bedPrice + screenPrice;
            int swordsmanKit = bedPrice + weaponPrice;
            int fullKit = bedPrice + screenPrice + weaponPrice + stovePrice + tablePrice;

            sb.AppendLine();
            sb.AppendLine("--- 起始 150 两的可行性（家具价格合计）---");
            sb.AppendLine($"  只接普通旅人：床 = {travelerKit}");
            sb.AppendLine($"  加接文人：床+屏风 = {scholarKit}");
            sb.AppendLine($"  加接侠客：床+兵器架 = {swordsmanKit}");
            sb.AppendLine($"  三类全接 + 餐饮：床+屏风+兵器架+灶台+桌椅 = {fullKit}");

            if (fullKit > 150)
            {
                sb.AppendLine("  ✓ 首日必须取舍（凑不齐全套），符合「布置即决策」");
            }
            else
            {
                sb.AppendLine("  ⚠ 起始银两能一次凑齐全套需求，首日没有取舍压力，建议下调起始银两或上调家具价格");
            }

            int afterScholar = 150 - scholarKit;
            if (afterScholar < config.expandCost)
            {
                sb.AppendLine($"  ✓ 接文人后只剩 {afterScholar} 两，不够首扩 {config.expandCost} 两 → 「先摆还是先阔」的冲突成立");
            }

            AppendRankCurve(sb, config, bedPrice, effectiveDayAvg, effMin, effMax);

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
        float effectiveDayAvg, int effMin, int effMax)
    {
        // 每天净收入 = 毛收入（已按 55% 折算）− 自动到货的食材钱。
        // 自动到货只有米和菜：米 10 份 ×1 + 菜 8 份 ×1，见 IngredientInfo.DailyRestock。
        int restockCost = 0;
        for (int i = 0; i < IngredientInfo.Count; i++)
        {
            IngredientType type = (IngredientType)i;
            restockCost += IngredientInfo.DailyRestock(type) * IngredientInfo.UnitPrice(type);
        }

        float netDaily = Mathf.Max(1f, effectiveDayAvg - restockCost);

        // 一天实际多长：客人一位一位来，最后一位到店后还要等它做决定
        float avgInterval = (config.spawnIntervalMin + config.spawnIntervalMax) * 0.5f;
        float avgGuests = (effMin + effMax) * 0.5f;
        float minutesPerDay = Mathf.Max(0.5f, (avgGuests - 1f) * avgInterval / 60f + 0.5f);

        sb.AppendLine();
        sb.AppendLine("--- 等级曲线（第 13 周：1 小时能不能到中级客栈）---");
        sb.AppendLine($"  净日收入估算：毛 {effectiveDayAvg:0} 两 − 自动到货 {restockCost} 两 = {netDaily:0} 两/天");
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
            sb.AppendLine($"  {InnRank.Label(level)}：扩建 {info.minExpand} 次（{expandSpent} 两）" +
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
