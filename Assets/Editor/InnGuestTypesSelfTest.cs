using UnityEditor;
using UnityEngine;

/// <summary>
/// 新客型自检（第 17 周第 2 步）。菜单 Tools/客栈/自检 新客型。
/// 钉死「三类新客不是换皮」：房费、耐心、点餐、失败后果至少各有两项和老客不同。
/// </summary>
public static class InnGuestTypesSelfTest
{
    [MenuItem("Tools/客栈/自检 新客型")]
    public static void Run()
    {
        int passed = 0;
        System.Collections.Generic.List<string> failures = new System.Collections.Generic.List<string>();

        void Check(string label, object actual, object expected)
        {
            if (Equals(actual, expected)) { passed++; return; }
            failures.Add($"{label}：期望 {expected}，实际 {actual}");
        }

        void CheckNear(string label, float actual, float expected)
        {
            if (Mathf.Abs(actual - expected) < 0.005f) { passed++; return; }
            failures.Add($"{label}：期望 {expected:0.##}，实际 {actual:0.##}");
        }

        GuestData[] all = Resources.LoadAll<GuestData>("Guests");
        GuestData Find(string id)
        {
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].guestTypeId == id)
                {
                    return all[i];
                }
            }

            return null;
        }

        Check("共 8 类客人", all.Length, 8);
        GuestData escort = Find("escort");
        GuestData beggar = Find("beggar");
        GuestData spy = Find("spy");
        Check("镖师资源存在", escort != null, true);
        Check("乞丐资源存在", beggar != null, true);
        Check("密探资源存在", spy != null, true);
        if (escort == null || beggar == null || spy == null)
        {
            Debug.LogError("[自检 新客型] 缺资源，先跑「客栈/生成客人数据」。");
            return;
        }

        // ── 镖师：商帮、要兵器房、房钱比旅人高、走人真扣钱 ──
        Check("镖师势力", escort.faction, GuestFaction.Guild);
        Check("镖师房型", escort.desiredRoomTag, RoomTag.Weapon);
        CheckNear("镖师房费倍率", escort.roomFeeMultiplier, 1.3f);
        Check("镖师点餐", escort.wantsMeal, true);
        Check("镖师失败行为", escort.failBehavior, GuestFailBehavior.LeaveWithPenalty);
        Check("镖师赔偿金", escort.failSilverPenalty, 15);

        // ── 乞丐：无势力、通衢、便宜、最耐等、不点餐 ──
        Check("乞丐势力", beggar.faction, GuestFaction.None);
        Check("乞丐房型", beggar.desiredRoomTag, RoomTag.None);
        CheckNear("乞丐房费倍率", beggar.roomFeeMultiplier, 0.4f);
        Check("乞丐点餐", beggar.wantsMeal, false);
        CheckNear("乞丐耐心", beggar.patienceSeconds, 45f);
        Check("乞丐失败只差评", beggar.failBehavior, GuestFailBehavior.BadReview);

        // ── 密探：朝廷、静修房、房钱最高、耐心最短、不点餐 ──
        Check("密探势力", spy.faction, GuestFaction.Court);
        Check("密探房型", spy.desiredRoomTag, RoomTag.Quiet);
        CheckNear("密探房费倍率", spy.roomFeeMultiplier, 1.8f);
        CheckNear("密探耐心", spy.patienceSeconds, 16f);
        Check("密探不点餐", spy.wantsMeal, false);
        Check("密探失败扣钱", spy.failSilverPenalty, 20);

        // ── 三类之间必须真的不一样 ──
        Check("乞丐房费低于旅人", beggar.roomFeeMultiplier < 1f, true);
        Check("密探房费高于商贾", spy.roomFeeMultiplier > 1.5f, true);
        Check("乞丐耐心最长", beggar.patienceSeconds > escort.patienceSeconds
            && beggar.patienceSeconds > spy.patienceSeconds, true);
        Check("密探耐心最短", spy.patienceSeconds < escort.patienceSeconds, true);
        Check("镖师与乞丐标签不同", escort.desiredRoomTag != beggar.desiredRoomTag, true);
        Check("密探与文人抢同一种房", spy.desiredRoomTag == Find("scholar").desiredRoomTag, true);

        // ── 四股势力都有客人；敌对势力仍能被「硬规则」挡在门外 ──
        int[] factionCount = new int[GuestFactionInfo.Count];
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null)
            {
                factionCount[(int)all[i].faction]++;
            }
        }
        for (int f = 1; f < GuestFactionInfo.Count; f++)
        {
            Check($"{GuestFactionInfo.DisplayName((GuestFaction)f)}有客型", factionCount[f] > 0, true);
        }
        Check("无门无派只有旅人和乞丐", factionCount[0], 2);

        if (failures.Count > 0)
        {
            Debug.LogError($"[自检 新客型] {passed} 通过，{failures.Count} 失败：\n" + string.Join("\n", failures));
        }
        else
        {
            Debug.Log($"[自检 新客型] {passed} 条断言全部通过");
        }
    }
}
