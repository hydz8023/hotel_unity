using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 菜谱深化自检（第 20 周第 2/3 步）。菜单 Tools/客栈/自检 菜谱研发。
/// 钉死三件事：招牌确实强于抄来的；换季与火候可复现；排行客流与日结同一口径。
/// </summary>
public static class InnRecipeLabSelfTest
{
    [MenuItem("Tools/客栈/自检 菜谱研发")]
    public static void Run()
    {
        int passed = 0;
        List<string> failures = new List<string>();

        void Check(string label, object actual, object expected)
        {
            if (Equals(actual, expected)) { passed++; return; }
            failures.Add($"{label}：期望 {expected}，实际 {actual}");
        }

        void CheckNear(string label, float actual, float expected)
        {
            if (Math.Abs(actual - expected) < 0.0005f) { passed++; return; }
            failures.Add($"{label}：期望 {expected:0.000}，实际 {actual:0.000}");
        }

        // ── 1. 招牌必须强于副本，否则研发线没有意义 ──
        Recipe signature = InnSignatureRecipes.Signature();
        Recipe source = RecipeCatalog.ById(RecipeCatalog.WineChicken);
        InnStolenRecipeBook stolen = new InnStolenRecipeBook();
        stolen.Add(0, source);
        Recipe copy = stolen.Find(InnStolenRecipeBook.IdFor(0));
        Check("招牌有菜", signature != null, true);
        Check("招牌比抄来的贵", signature.price > copy.price, true);
        Check("招牌比抄来的快", signature.cookSeconds < copy.cookSeconds, true);
        Check("招牌售价 21", signature.price, 21);
        Check("招牌非独家", signature.IsExclusive, false);
        CheckNear("招牌出菜 14.4 秒", signature.cookSeconds, 14.4f);
        Check("招牌权重高于副本", InnSignatureRecipes.SignatureWeightFactor > InnNightActionCatalog.StolenRecipeWeightFactor, true);

        // ── 2. 动态层：静态表仍 10 道，招牌/时令只在 ById 多查一层 ──
        InnDynamicRecipeBook book = new InnDynamicRecipeBook();
        Check("招牌能注册", book.Add(signature), true);
        Check("同菜不重复", book.Add(signature), false);
        Check("时令第 1 天荷叶粥", InnSignatureRecipes.SeasonalForDay(1).id, InnSignatureRecipes.SummerId);
        Check("时令第 4 天羊肉汤", InnSignatureRecipes.SeasonalForDay(4).id, InnSignatureRecipes.WinterId);
        Check("时令第 7 天轮回", InnSignatureRecipes.SeasonalForDay(7).id, InnSignatureRecipes.SummerId);
        Check("时令脏值兜底", InnSignatureRecipes.SeasonalForDay(0).id, InnSignatureRecipes.SummerId);
        Check("换季能摘旧菜", book.Add(InnSignatureRecipes.Summer()) && book.Remove(InnSignatureRecipes.SummerId), true);
        Check("招牌导出", book.ExportIds(), InnSignatureRecipes.SignatureId);
        RecipeCatalog.SetDynamicBook(book);
        Check("静态表仍 10 道", RecipeCatalog.Count, 10);
        Check("ById 查到招牌", RecipeCatalog.ById(InnSignatureRecipes.SignatureId) != null, true);
        // 动态簿保留到第 4 节之后：排行评分要能查到招牌菜，跑完再摘掉

        // ── 3. 火候：4 道升 1 级，上限 3 级，只改速度不碰银两 ──
        InnRecipeMastery mastery = new InnRecipeMastery();
        Check("初始 0 级", mastery.LevelOf("x"), 0);
        mastery.AddCook("x"); mastery.AddCook("x"); mastery.AddCook("x");
        Check("3 道没升级", mastery.LevelOf("x"), 0);
        Check("第 4 道升级", mastery.AddCook("x"), true);
        Check("1 级", mastery.LevelOf("x"), 1);
        CheckNear("1 级快 8%", mastery.CookSpeedFactor("x"), 0.92f);
        mastery.Import("x:999|y:-2");
        Check("封顶 3 级", mastery.LevelOf("x"), 3);
        CheckNear("3 级 0.76", mastery.CookSpeedFactor("x"), 0.76f);
        Check("负次数不生效", mastery.LevelOf("y"), 0);

        // ── 4. 排行：开局无加成，招牌带来 +1，与日结读同一个函数 ──
        int baseline = InnDishRanking.FlowBonus(
            new[] { RecipeCatalog.Congee, RecipeCatalog.Greens, RecipeCatalog.Noodle }, null);
        int withSignature = InnDishRanking.FlowBonus(
            new[] { RecipeCatalog.Congee, RecipeCatalog.Greens, InnSignatureRecipes.SignatureId }, null);
        Check("开局三家常无加成", baseline, 0);
        Check("招牌客流 +1", withSignature - baseline, 1);
        Check("招牌分高于副本", InnDishRanking.Score(InnSignatureRecipes.SignatureId, 0) >
                              InnDishRanking.Score(InnStolenRecipeBook.IdFor(0), 0), true);
        Check("火候再提分", InnDishRanking.Score(InnSignatureRecipes.SignatureId, 3) >
                            InnDishRanking.Score(InnSignatureRecipes.SignatureId, 0), true);
        Check("空菜单无加成", InnDishRanking.FlowBonus(new string[0], null), 0);
        Check("加成封顶 2", InnDishRanking.MaxFlowBonus, 2);
        Check("归因文案只对正数", string.IsNullOrEmpty(InnDishRanking.Describe(0)), true);
        RecipeCatalog.SetDynamicBook(null);

        // ── 5. 存档 v10 ──
        Check("存档升到 v12", InnLayoutData.CurrentVersion, 12);
        InnLayoutData fresh = new InnLayoutData();
        Check("新档研发空串", fresh.researchedRecipes, string.Empty);
        Check("新档火候空串", fresh.recipeMastery, string.Empty);

        string report = $"菜谱研发自检：{passed} 条通过，{failures.Count} 条失败";
        if (failures.Count > 0)
        {
            report += "\n" + string.Join("\n", failures);
            Debug.LogError(report);
        }
        else
        {
            Debug.Log(report);
        }
    }
}
