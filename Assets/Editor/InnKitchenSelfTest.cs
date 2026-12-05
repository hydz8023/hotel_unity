using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 菜谱与厨房自检：菜单 **Tools/客栈/自检 菜谱与厨房**。
///
/// 这一周的逻辑全是纯 C#（RecipeCatalog / InnMenu / InnInventory / InnKitchen），
/// 不依赖场景，所以断言可以直接把边界摆出来：
/// - 菜单 3–5 道的硬边界（少一道就关掉了餐饮玩法，多一道就没得选）；
/// - 库存「先校验再扣料」（扣到一半失败会把料吃掉却出不了菜）；
/// - 厨房串行（只推进队首，否则出菜时间等于「最长那道菜」）；
/// - 客群偏好真的影响点单（不然「侠客爱吃肉」只是文案）。
/// </summary>
public static class InnKitchenSelfTest
{
    private static int passed;
    private static readonly List<string> failures = new List<string>();

    [MenuItem("Tools/客栈/自检 菜谱与厨房")]
    public static void Run()
    {
        passed = 0;
        failures.Clear();

        CheckCatalog();
        CheckMenu();
        CheckPickFor();
        CheckInventory();
        CheckKitchen();
        CheckMealValue();
        CheckConfig();

        string summary = $"菜谱与厨房自检：通过 {passed} 项，失败 {failures.Count} 项";
        if (failures.Count == 0)
        {
            Debug.Log(summary);
        }
        else
        {
            Debug.LogError(summary + "\n  ✗ " + string.Join("\n  ✗ ", failures));
        }
    }

    // ── 菜谱表 ─────────────────────────────────────────

    private static void CheckCatalog()
    {
        Check("菜谱 6 道", RecipeCatalog.Count, 6);

        var ids = new HashSet<string>();
        bool namesOk = true;
        bool priceOk = true;
        bool cookOk = true;
        bool ingredientsOk = true;
        bool profitOk = true;
        var usedTypes = new HashSet<IngredientType>();

        for (int i = 0; i < RecipeCatalog.Count; i++)
        {
            Recipe recipe = RecipeCatalog.At(i);
            if (recipe == null)
            {
                continue;
            }

            if (!ids.Add(recipe.id))
            {
                failures.Add($"菜谱 id 重复：{recipe.id}");
            }

            if (string.IsNullOrEmpty(recipe.name) || string.IsNullOrEmpty(recipe.id))
            {
                namesOk = false;
            }

            if (recipe.price <= 0 || recipe.price > 30)
            {
                priceOk = false;
            }

            if (recipe.cookSeconds <= 0f || recipe.cookSeconds > 60f)
            {
                cookOk = false;
            }

            if (recipe.IngredientKinds == 0)
            {
                ingredientsOk = false;
            }

            for (int k = 0; k < recipe.IngredientKinds; k++)
            {
                IngredientType type = recipe.IngredientAt(k);
                if (!IngredientInfo.IsDefined(type) || recipe.CountAt(k) <= 0)
                {
                    ingredientsOk = false;
                }

                usedTypes.Add(type);
            }

            // 卖一道亏一道的菜不该出现在目录里（成本只算食材，不含人工）
            if (recipe.IngredientCost() >= recipe.price)
            {
                profitOk = false;
            }
        }

        Check("菜谱 id 唯一", ids.Count, RecipeCatalog.Count);
        Check("菜名与 id 都不为空", namesOk, true);
        Check("菜价在 1–30 两之间", priceOk, true);
        Check("烹饪时间在 1–60 秒之间", cookOk, true);
        Check("每道菜都有食材且数量为正", ingredientsOk, true);
        Check("食材成本低于售价（不会卖一道亏一道）", profitOk, true);
        Check("4 种食材都被至少一道菜用到", usedTypes.Count, IngredientInfo.Count);
        Check("查不到的 id 返回 null", RecipeCatalog.ById("no_such_dish") == null, true);

        string[] defaults = RecipeCatalog.DefaultServedIds;
        bool defaultsOk = defaults.Length == InnMenu.MinServed;
        for (int i = 0; i < defaults.Length; i++)
        {
            defaultsOk &= RecipeCatalog.ById(defaults[i]) != null;
        }

        Check("默认在售正好 3 道且都在目录里", defaultsOk, true);
    }

    // ── 菜单边界 ───────────────────────────────────────

    private static void CheckMenu()
    {
        InnMenu menu = new InnMenu();
        Check("开局在售 = 下限 3 道", menu.ServedCount, InnMenu.MinServed);

        // 停售到 3 道以下必须被拒绝
        string firstServed = menu.ServedIds[0];
        bool removed = menu.Toggle(firstServed, out string message);
        Check("只剩 3 道时停售被拒", removed, false);
        Check("拒绝时给出原因", string.IsNullOrEmpty(message), false);
        Check("被拒后数量不变", menu.ServedCount, InnMenu.MinServed);

        // 一路加到 5 道
        int added = 0;
        for (int i = 0; i < RecipeCatalog.Count && menu.ServedCount < InnMenu.MaxServed; i++)
        {
            if (menu.Toggle(RecipeCatalog.At(i).id, out _))
            {
                added++;
            }
        }

        Check("能加到上限 5 道", menu.ServedCount, InnMenu.MaxServed);
        Check("加了两道（3 → 5）", added, 2);

        // 第 6 道被拒
        string extra = null;
        for (int i = 0; i < RecipeCatalog.Count; i++)
        {
            if (!menu.IsServed(RecipeCatalog.At(i).id))
            {
                extra = RecipeCatalog.At(i).id;
                break;
            }
        }

        Check("满 5 道后再加被拒", menu.Toggle(extra, out string fullMessage), false);
        Check("满 5 道时给出原因", string.IsNullOrEmpty(fullMessage), false);
        Check("满 5 道后数量不变", menu.ServedCount, InnMenu.MaxServed);

        // 停一道后可以换另一道
        string drop = menu.ServedIds[0];
        Check("满 5 道时能停一道", menu.Toggle(drop, out _), true);
        Check("停一道后能换一道", menu.Toggle(extra, out _), true);
        Check("换完之后仍是 5 道", menu.ServedCount, InnMenu.MaxServed);

        // 未知 id
        Check("切换不存在的菜返回 false", menu.Toggle("ghost_dish", out _), false);

        // EnsureValid：幽灵菜被清掉
        InnMenu dirty = new InnMenu();
        dirty.Toggle("ghost_dish", out _);
        dirty.EnsureValid();
        Check("EnsureValid 之后没有不存在的菜", ContainsGhost(dirty), false);
        Check("EnsureValid 之后至少 3 道", dirty.ServedCount >= InnMenu.MinServed, true);

        // EnsureValid：数量不足时补足
        InnMenu shortMenu = new InnMenu();
        shortMenu.ResetToDefault();
        Check("ResetToDefault 回到 3 道", shortMenu.ServedCount, InnMenu.MinServed);
    }

    private static bool ContainsGhost(InnMenu menu)
    {
        for (int i = 0; i < menu.ServedIds.Count; i++)
        {
            if (RecipeCatalog.ById(menu.ServedIds[i]) == null)
            {
                return true;
            }
        }

        return false;
    }

    // ── 点单 ───────────────────────────────────────────

    private static void CheckPickFor()
    {
        InnMenu menu = new InnMenu();
        InnInventory inventory = new InnInventory();

        // 一点料都没有：谁都点不了
        const GuestFaction guest = GuestFaction.Evil;
        Check("没料时点不出菜", menu.PickFor(guest, inventory.CanCook, new System.Random(1)) == null, true);

        // 料备足
        inventory.Add(IngredientType.Rice, 20);
        inventory.Add(IngredientType.Vegetable, 20);
        inventory.Add(IngredientType.Meat, 20);
        inventory.Add(IngredientType.Wine, 20);

        bool onlyServed = true;
        System.Random rng = new System.Random(7);
        for (int i = 0; i < 200; i++)
        {
            Recipe picked = menu.PickFor(guest, inventory.CanCook, rng);
            if (picked == null || !menu.IsServed(picked.id))
            {
                onlyServed = false;
                break;
            }
        }

        Check("只会点菜单上的菜", onlyServed, true);

        // 客群偏好：把邪派爱吃的红烧肉加进菜单，统计它被点中的比例
        menu.Toggle(RecipeCatalog.Pork, out _);
        int hits = 0;
        const int trials = 3000;
        System.Random stat = new System.Random(2026);
        for (int i = 0; i < trials; i++)
        {
            Recipe picked = menu.PickFor(guest, inventory.CanCook, stat);
            if (picked != null && picked.id == RecipeCatalog.Pork)
            {
                hits++;
            }
        }

        float rate = hits / (float)trials;
        float uniform = 1f / menu.ServedCount;
        Check($"客群匹配的菜被点率高于平均（{rate:P0} > {uniform:P0}）", rate > uniform + 0.05f, true);

        // 有菜但在售的全缺料 → null
        InnMenu meatOnly = new InnMenu();
        meatOnly.Toggle(RecipeCatalog.Pork, out _);
        meatOnly.Toggle(RecipeCatalog.WineChicken, out _);
        InnInventory empty = new InnInventory();
        Check("在售菜全都缺料时返回 null", meatOnly.PickFor(guest, empty.CanCook, new System.Random(3)) == null, true);
    }


    // ── 库存 ───────────────────────────────────────────

    private static void CheckInventory()
    {
        InnInventory inventory = new InnInventory();
        Check("初始库存为空", inventory.TotalStock, 0);

        int quoted = inventory.RestockCost();
        int charged = inventory.RestockDaily();
        Check("报价与实际扣费一致", charged, quoted);
        Check("进货后总库存 = 各食材每日到货之和",
            inventory.TotalStock,
            IngredientInfo.DailyRestock(IngredientType.Rice) + IngredientInfo.DailyRestock(IngredientType.Vegetable)
            + IngredientInfo.DailyRestock(IngredientType.Meat) + IngredientInfo.DailyRestock(IngredientType.Wine));

        // 满仓之后再进货不花钱
        for (int i = 0; i < IngredientInfo.Count; i++)
        {
            inventory.Add((IngredientType)i, 999);
        }

        Check("满了之后报价为 0", inventory.RestockCost(), 0);
        Check("满了之后实际进货花费为 0", inventory.RestockDaily(), 0);
        Check("库存不超过上限", inventory.Get(IngredientType.Rice) <= inventory.Capacity, true);

        // 上限跟橱柜走
        inventory.SetCapacityByCabinets(2);
        Check("两件橱柜 = 基础 + 2×每柜", inventory.Capacity, InnInventory.BaseCapacity + 2 * InnInventory.CapPerCabinet);
        Check("调低上限会截断库存", inventory.Get(IngredientType.Rice) <= inventory.Capacity, true);

        // 买货受上限截断
        InnInventory small = new InnInventory();
        small.Buy(IngredientType.Meat, 999, out int got);
        Check("买货被上限截断", got, small.Capacity);
        Check("截断后花费按实际到手算", small.Get(IngredientType.Meat), small.Capacity);

        // 先校验再扣料：缺一样时一点都不扣
        InnInventory partial = new InnInventory();
        partial.Add(IngredientType.Meat, 5);
        Recipe pork = RecipeCatalog.ById(RecipeCatalog.Pork);
        Check("缺一样料时做不了", partial.CanCook(pork), false);
        Check("缺料时不扣任何料", partial.TryConsume(pork), false);
        Check("缺料失败后肉没被吃掉", partial.Get(IngredientType.Meat), 5);
        Check("能说出缺的是哪一样", string.IsNullOrEmpty(partial.MissingIngredient(pork)), false);

        partial.Add(IngredientType.Vegetable, 5);
        Check("料齐了就能做", partial.CanCook(pork), true);
        Check("扣料成功", partial.TryConsume(pork), true);
        Check("肉按配方扣 2", partial.Get(IngredientType.Meat), 3);
        Check("菜按配方扣 1", partial.Get(IngredientType.Vegetable), 4);
    }

    // ── 厨房队列 ───────────────────────────────────────

    private static void CheckKitchen()
    {
        InnKitchen kitchen = new InnKitchen();
        Check("空队列不崩", kitchen.PendingCount, 0);
        kitchen.Tick(1f);
        Check("空队列 Tick 后仍为空", kitchen.PendingCount, 0);
        Check("空队列取不到单", kitchen.TakeReady() == null, true);

        Recipe congee = RecipeCatalog.ById(RecipeCatalog.Congee);     // 6s
        Recipe pork = RecipeCatalog.ById(RecipeCatalog.Pork);         // 14s
        kitchen.Enqueue(congee, "甲", 10);
        kitchen.Enqueue(pork, "乙", 20);
        Check("两张单", kitchen.PendingCount, 2);
        Check("队首是先下的那单", kitchen.Front.recipeName, congee.name);

        kitchen.Tick(3f);
        Check("推进 3s 后队首还剩 3s", Mathf.RoundToInt(kitchen.Front.remaining), 3);
        Check("第二单原地不动（串行）", Mathf.RoundToInt(kitchen.Orders[1].remaining), 14);
        Check("还没好时取不到", kitchen.TakeReady() == null, true);

        kitchen.Tick(3f);
        KitchenOrder first = kitchen.TakeReady();
        Check("队首出锅", first != null, true);
        Check("出锅的是白粥", first != null ? first.recipeName : null, congee.name);
        Check("出锅后队列剩 1", kitchen.PendingCount, 1);

        // 速度倍率
        InnKitchen fast = new InnKitchen { Speed = 2f };
        fast.Enqueue(pork, "丙", 20);
        fast.Tick(7f);
        Check("2 倍速 7s = 正常 14s，正好出锅", fast.TakeReady() != null, true);

        // 玩家手动出菜
        InnKitchen manual = new InnKitchen();
        manual.Enqueue(pork, "丁", 20);
        KitchenOrder cooked = manual.CompleteFront();
        Check("手动出菜立刻出锅", cooked != null, true);
        Check("手动出菜后队列空", manual.PendingCount, 0);
        Check("空队列手动出菜返回 null", manual.CompleteFront() == null, true);

        // 打烊清算
        InnKitchen flush = new InnKitchen();
        flush.Enqueue(congee, "戊", 10);
        flush.Enqueue(pork, "己", 20);
        List<KitchenOrder> rest = flush.DrainAll();
        Check("清算交出剩余全部单", rest.Count, 2);
        Check("清算后队列空", flush.PendingCount, 0);
        Check("清算的单都标成已出锅", rest[0].ready && rest[1].ready, true);
    }

    // ── 餐价公式 ───────────────────────────────────────

    private static void CheckMealValue()
    {
        List<PlacedFurnitureInfo> placed = new List<PlacedFurnitureInfo>
        {
            new PlacedFurnitureInfo(new[] { FurnitureTag.Dining }, 0, 4, 0, 0),
            new PlacedFurnitureInfo(new[] { FurnitureTag.Storage }, 0, 0, 0, 2)
        };

        // 4 餐位 → +1（(4-1)/3），备料 +2
        Check("菜价 6 + 餐位 1 + 备料 2 = 9", NeedMatcher.MealValueFor(6, placed, 3, 4, 3), 9);
        Check("旧接口 MealValue 与新接口同源", NeedMatcher.MealValue(placed, 6, 3, 4, 3), 9);

        List<PlacedFurnitureInfo> huge = new List<PlacedFurnitureInfo>
        {
            new PlacedFurnitureInfo(new[] { FurnitureTag.Dining }, 0, 99, 0, 0),
            new PlacedFurnitureInfo(new[] { FurnitureTag.Storage }, 0, 0, 0, 99)
        };
        Check("加成封顶 4 + 3", NeedMatcher.MealValueFor(6, huge, 3, 4, 3), 6 + 4 + 3);
        Check("没有餐位时不出现负加成", NeedMatcher.MealValueFor(6, null, 3, 4, 3), 6);
    }

    // ── 配置 ───────────────────────────────────────────

    private static void CheckConfig()
    {
        InnConfig config = Resources.Load<InnConfig>("InnConfig");
        if (config == null)
        {
            config = ScriptableObject.CreateInstance<InnConfig>();
        }

        Check("缺料有满意度惩罚（> 0）", config.outOfStockPenalty > 0f, true);
        Check("采买批量 > 0", config.ingredientBuyBatch > 0, true);
        Check("开局默认雇了厨子（否则厨房不动）", config.cookOnDutyAtStart, true);
    }

    private static void Check(string label, int actual, int expected)
    {
        if (actual == expected)
        {
            passed++;
        }
        else
        {
            failures.Add($"{label}：期望 {expected}，实际 {actual}");
        }
    }

    private static void Check(string label, bool actual, bool expected)
    {
        if (actual == expected)
        {
            passed++;
        }
        else
        {
            failures.Add($"{label}：期望 {expected}，实际 {actual}");
        }
    }

    private static void Check(string label, string actual, string expected)
    {
        if (actual == expected)
        {
            passed++;
        }
        else
        {
            failures.Add($"{label}：期望 {expected}，实际 {actual}");
        }
    }
}
