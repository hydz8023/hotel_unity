using UnityEditor;
using UnityEngine;

/// <summary>
/// 生成 demo 的经营数值与五类客人数据。
/// 输出到 Assets/Resources/（InnConfig.asset、Guests/*.asset），InnDirector 运行时自动 Resources.Load，
/// 无需在场景里拖引用。
/// 菜单：客栈/生成客人数据
/// </summary>
public static class GuestGenerator
{
    private const string ResourcesDir = "Assets/Resources";
    private const string GuestDir = "Assets/Resources/Guests";
    private const string ConfigPath = ResourcesDir + "/InnConfig.asset";

    [MenuItem("客栈/生成客人数据")]
    public static void Generate()
    {
        EnsureFolder(ResourcesDir);
        EnsureFolder(GuestDir);

        InnConfig config = EnsureConfig();

        UpsertGuest("traveler", "普通旅人", 1.0f, 30f, RoomTag.None,
            "通衢：任意有床的房间",
            GuestFailBehavior.BadReview, 8f, 0, true,
            GuestFaction.None,
            "连张床都没有，难道睡街上去？");

        UpsertGuest("scholar", "文人", 1.3f, 20f, RoomTag.Quiet,
            $"静修：屏风 + 远离入口（≥{Mathf.Max(1, config.quietDistance)} 格）",
            GuestFailBehavior.LeaveWithPenalty, 10f, 10, true,
            GuestFaction.Orthodox,
            "无屏风遮隔，如何静得下心读书？");

        // 侠客挂邪派（江湖游侠）、商贾挂商帮、官差挂朝廷 —— 五类客人覆盖四条势力，
        // 菜谱「客群偏爱」才不是几个人共用一张表
        UpsertGuest("swordsman", "侠客", 1.4f, 25f, RoomTag.Weapon,
            "兵器：兵器架 + 地毯",
            GuestFailBehavior.CauseTrouble, 12f, 0, true,
            GuestFaction.Evil,
            "连个兵器架都没有，也敢留我这样的江湖人？");

        UpsertGuest("merchant", "商贾", 1.5f, 22f, RoomTag.Elegant,
            "雅室：花瓶 + 雕花床",
            GuestFailBehavior.BadReview, 10f, 0, true,
            GuestFaction.Guild,
            "这屋子粗陋得像柴房，谈生意岂不让人笑话？");

        // 第 14 周补：朝廷原本没有任何客型，好感只能靠事件涨到 +16，
        // 「敬重 +35」永远摸不到 → 朝廷独家菜解锁不了。官差不挑房（通衢即可）、
        // 给钱比旅人多一点、但等不了太久，正好和旅人区分开。
        UpsertGuest("official", "官差", 1.25f, 26f, RoomTag.None,
            "通衢：任意有床的房间",
            GuestFailBehavior.BadReview, 9f, 0, true,
            GuestFaction.Court,
            "公差在身，连间空房都腾不出？");

        // 第 17 周：三类新客。分工不重复 ——
        // 镖师吃兵器房但赔钱风险高、乞丐便宜好伺候但不点餐、密探最挑剔也最来钱。
        UpsertGuest("escort", "镖师", 1.3f, 28f, RoomTag.Weapon,
            "兵器：兵器架 + 地毯",
            GuestFailBehavior.LeaveWithPenalty, 8f, 15, true,
            GuestFaction.Guild,
            "押镖的刀枪都没处搁，这店怎么歇脚？");

        UpsertGuest("beggar", "乞丐", 0.4f, 45f, RoomTag.None,
            "通衢：任意有床的房间",
            GuestFailBehavior.BadReview, 4f, 0, false,
            GuestFaction.None,
            "讨口水喝也行，怎么连门都进不得？");

        UpsertGuest("spy", "密探", 1.8f, 16f, RoomTag.Quiet,
            "静修：屏风 + 远离入口",
            GuestFailBehavior.LeaveWithPenalty, 6f, 20, false,
            GuestFaction.Court,
            "屋外一眼望穿，叫我怎么盯人？");

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[GuestGenerator] 已生成/更新 Assets/Resources/InnConfig.asset 与 8 类客人数据。");
    }

    private static InnConfig EnsureConfig()
    {
        InnConfig config = AssetDatabase.LoadAssetAtPath<InnConfig>(ConfigPath);
        if (config == null)
        {
            config = ScriptableObject.CreateInstance<InnConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
        }

        // 数值来源 doc/demo_tuning.csv；已存在则保持 Inspector 里的调整，只补默认值
        EditorUtility.SetDirty(config);
        return config;
    }

    private static void UpsertGuest(
        string id,
        string displayName,
        float feeMultiplier,
        float patience,
        RoomTag desiredRoomTag,
        string hint,
        GuestFailBehavior failBehavior,
        float failSatisfactionPenalty,
        int failSilverPenalty,
        bool wantsMeal,
        GuestFaction faction,
        string complaintLine)
    {
        string path = $"{GuestDir}/guest_{id}.asset";
        GuestData data = AssetDatabase.LoadAssetAtPath<GuestData>(path);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<GuestData>();
            AssetDatabase.CreateAsset(data, path);
        }

        data.guestTypeId = id;
        data.displayName = displayName;
        data.faction = faction;
        data.complaintLine = complaintLine;
        data.roomFeeMultiplier = feeMultiplier;
        data.wantsMeal = wantsMeal;
        data.desiredRoomTag = desiredRoomTag;
        data.requirementHint = hint;
        data.patienceSeconds = patience;
        data.failBehavior = failBehavior;
        data.failSatisfactionPenalty = failSatisfactionPenalty;
        data.failSilverPenalty = failSilverPenalty;

        EditorUtility.SetDirty(data);
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
        {
            return;
        }

        int slash = path.LastIndexOf('/');
        string parent = slash > 0 ? path.Substring(0, slash) : "Assets";
        string leaf = slash > 0 ? path.Substring(slash + 1) : path;
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }
}
