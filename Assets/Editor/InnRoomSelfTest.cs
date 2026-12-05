using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 客房与挂牌自检（第 12 周）。项目未引入 Unity Test Framework，这里用菜单项跑纯逻辑断言。
/// 菜单：Tools/客栈/自检 客房与挂牌
///
/// 覆盖：房间聚类（半径/最近床）、标签检测（静修/兵器/雅室）、挂牌（自动/多选/失效）、
/// 分房（通衢优先普通房、有掌柜不将就、没掌柜先到先住）、客房账本、挂牌存档往返。
/// </summary>
public static class InnRoomSelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 客房与挂牌")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;
        InnRoomBook.Clear();

        CheckRoomBuilding();
        CheckTagDetection();
        CheckHanging();
        CheckPlanning();
        CheckLedger();
        CheckPersistence();
        CheckGuestWishes();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"客房与挂牌自检：通过 {passed} 项，失败 {failures.Count} 项");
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

    // ── 房间聚类 ───────────────────────────────────────

    private static void CheckRoomBuilding()
    {
        Check("空布置 → 0 间房", Rooms().Count, 0);
        Check("只有屏风没有床 → 0 间房", Rooms(F(2, 2, 2, 1, 5, FurnitureTag.Quiet)).Count, 0);

        List<RoomInfo> one = Rooms(F(0, 0, 1, 2, 4, FurnitureTag.Lodging));
        Check("1 张木床 → 1 间房", one.Count, 1);
        Check("木床是通铺", one[0].type, RoomType.Common);
        Check("通铺没家具也能住（通衢）", one[0].effective, RoomTag.None);

        List<RoomInfo> deluxe = Rooms(F(0, 0, 1, 2, 4, FurnitureTag.Lodging, FurnitureTag.Deluxe));
        Check("雕花床是地字房", deluxe[0].type, RoomType.Standard);

        // 两床一间屏风：屏风只归最近的那张，不能一间房吃两家
        List<RoomInfo> split = Rooms(
            F(0, 0, 1, 2, 4, FurnitureTag.Lodging),
            F(6, 0, 1, 2, 4, FurnitureTag.Lodging),
            F(1, 0, 2, 1, 4, FurnitureTag.Quiet));
        Check("两床 → 两间房", split.Count, 2);
        Check("屏风只归最近的一间", split[0].furnitureCount + split[1].furnitureCount, 1);
        Check("屏风归的是 1 号房（更近）", split[0].furnitureCount, 1);

        // 房间号按格子排序：z 小的在前
        List<RoomInfo> order = Rooms(
            F(4, 6, 1, 2, 4, FurnitureTag.Lodging),
            F(0, 0, 1, 2, 4, FurnitureTag.Lodging));
        Check("房间按 z 排序（0 号是最靠后的床）", order[0].gridZ, 0);
        Check("房间 key 是格坐标", order[0].key, "0_0");
        Check("RoomKey 格式", InnRoomLayout.RoomKey(3, 7), "3_7");
    }

    // ── 标签检测 ───────────────────────────────────────

    private static void CheckTagDetection()
    {
        // 静修：屏风紧邻 + 床离入口 ≥4 + 无桌椅
        List<RoomInfo> quiet = Rooms(
            F(0, 0, 1, 2, 4, FurnitureTag.Lodging),
            F(1, 0, 2, 1, 4, FurnitureTag.Quiet));
        Check("屏风紧邻 + 离入口 4 → 静修", Has(quiet[0].detected, RoomTag.Quiet), true);

        List<RoomInfo> tooNearEntry = Rooms(
            F(0, 0, 1, 2, 3, FurnitureTag.Lodging),
            F(1, 0, 2, 1, 3, FurnitureTag.Quiet));
        Check("床离入口只有 3 格 → 不算静修", Has(tooNearEntry[0].detected, RoomTag.Quiet), false);

        List<RoomInfo> tooFar = Rooms(
            F(0, 0, 1, 2, 4, FurnitureTag.Lodging),
            F(4, 0, 2, 1, 4, FurnitureTag.Quiet));
        Check("屏风离床 3 格（超半径 2）→ 不算静修", Has(tooFar[0].detected, RoomTag.Quiet), false);

        List<RoomInfo> noisy = Rooms(
            F(0, 0, 1, 2, 4, FurnitureTag.Lodging),
            F(1, 0, 2, 1, 4, FurnitureTag.Quiet),
            F(1, 2, 2, 2, 4, FurnitureTag.Dining));
        Check("房里有桌椅 → 静修失效", Has(noisy[0].detected, RoomTag.Quiet), false);

        // 兵器：兵器架 + 地毯
        List<RoomInfo> weapon = Rooms(
            F(0, 0, 1, 2, 4, FurnitureTag.Lodging),
            F(1, 0, 1, 2, 4, FurnitureTag.Weapon),
            F(2, 0, 2, 2, 4, FurnitureTag.Rug));
        Check("兵器架 + 地毯 → 兵器", Has(weapon[0].detected, RoomTag.Weapon), true);

        List<RoomInfo> rackOnly = Rooms(
            F(0, 0, 1, 2, 4, FurnitureTag.Lodging),
            F(1, 0, 1, 2, 4, FurnitureTag.Weapon));
        Check("只有兵器架没地毯 → 不算兵器", Has(rackOnly[0].detected, RoomTag.Weapon), false);

        // 雅室：花瓶 + 雕花床
        List<RoomInfo> elegant = Rooms(
            F(0, 0, 1, 2, 4, FurnitureTag.Lodging, FurnitureTag.Deluxe),
            F(1, 0, 1, 1, 4, FurnitureTag.Decor));
        Check("花瓶 + 雕花床 → 雅室", Has(elegant[0].detected, RoomTag.Elegant), true);

        List<RoomInfo> plainBed = Rooms(
            F(0, 0, 1, 2, 4, FurnitureTag.Lodging),
            F(1, 0, 1, 1, 4, FurnitureTag.Decor));
        Check("花瓶 + 木床 → 不算雅室", Has(plainBed[0].detected, RoomTag.Elegant), false);

        // 一房多标签：屏风 + 兵器架 + 地毯（都紧邻）
        List<RoomInfo> multi = Rooms(
            F(0, 0, 1, 2, 4, FurnitureTag.Lodging),
            F(1, 0, 2, 1, 4, FurnitureTag.Quiet),
            F(1, 1, 1, 2, 4, FurnitureTag.Weapon),
            F(2, 1, 2, 2, 4, FurnitureTag.Rug));
        Check("静修 + 兵器可同时检测到", Has(multi[0].detected, RoomTag.Quiet) && Has(multi[0].detected, RoomTag.Weapon), true);
        Check("多标签时不会自动挂牌（要玩家选）", multi[0].effective, RoomTag.None);
    }

    // ── 挂牌 ───────────────────────────────────────────

    private static void CheckHanging()
    {
        InnRoomBook.Clear();
        List<PlacedFurnitureInfo> one = L(
            F(0, 0, 1, 2, 4, FurnitureTag.Lodging),
            F(1, 0, 2, 1, 4, FurnitureTag.Quiet));

        List<RoomInfo> auto = InnRoomLayout.Build(one, 4, InnRoomBook.Entries);
        Check("只检测出一个标签 → 自动挂牌", auto[0].effective, RoomTag.Quiet);

        InnRoomBook.Set("0_0", RoomTag.Weapon);
        List<RoomInfo> invalid = InnRoomLayout.Build(one, 4, InnRoomBook.Entries);
        Check("挂了检测不到的标签 → 失效", invalid[0].effective, RoomTag.None);
        Check("失效要标记出来（面板提示重挂）", invalid[0].hangInvalid, true);

        InnRoomBook.Set("0_0", RoomTag.None);
        List<RoomInfo> removed = InnRoomLayout.Build(one, 4, InnRoomBook.Entries);
        Check("摘牌后回到自动检测", removed[0].effective, RoomTag.Quiet);
        Check("摘牌不算失效", removed[0].hangInvalid, false);

        // 多标签时手动选一个
        InnRoomBook.Clear();
        List<PlacedFurnitureInfo> multi = L(
            F(0, 0, 1, 2, 4, FurnitureTag.Lodging),
            F(1, 0, 2, 1, 4, FurnitureTag.Quiet),
            F(1, 1, 1, 2, 4, FurnitureTag.Weapon),
            F(2, 1, 2, 2, 4, FurnitureTag.Rug));
        InnRoomBook.Set("0_0", RoomTag.Weapon);
        List<RoomInfo> chosen = InnRoomLayout.Build(multi, 4, InnRoomBook.Entries);
        Check("多标签时挂牌选定兵器", chosen[0].effective, RoomTag.Weapon);
        Check("挂牌后另一标签不再出售", chosen[0].effective == RoomTag.Quiet, false);
    }

    // ── 分房 ───────────────────────────────────────────

    private static void CheckPlanning()
    {
        InnRoomBook.Clear();

        // 没床
        RoomDecision noBed = InnRoomLayout.Plan(new List<RoomInfo>(), new InnRoomLedger(), RoomTag.Quiet, true);
        Check("没床 → 接不了", noBed.canServe, false);
        Check("没床的原因", noBed.reason, InnRoomLayout.NoBedReason);

        // 有房但满
        List<PlacedFurnitureInfo> twoBeds = L(
            F(0, 0, 1, 2, 4, FurnitureTag.Lodging),
            F(4, 0, 1, 2, 4, FurnitureTag.Lodging));
        List<RoomInfo> rooms = InnRoomLayout.Build(twoBeds, 4, InnRoomBook.Entries);
        InnRoomLedger full = new InnRoomLedger();
        full.Configure(rooms);
        full.TryOccupy(rooms[0].key);
        full.TryOccupy(rooms[1].key);
        RoomDecision fullDecision = InnRoomLayout.Plan(rooms, full, RoomTag.None, true);
        Check("房满 → 接不了", fullDecision.canServe, false);
        Check("房满的原因", fullDecision.reason, InnRoomLayout.FullReason);

        // 通衢客人优先住没挂牌的房（把标签房留给识货的）
        InnRoomBook.Set(rooms[0].key, RoomTag.Quiet);
        List<RoomInfo> withQuiet = InnRoomLayout.Build(
            L(F(0, 0, 1, 2, 4, FurnitureTag.Lodging),
              F(1, 0, 2, 1, 4, FurnitureTag.Quiet),
              F(8, 0, 1, 2, 4, FurnitureTag.Lodging)),
            4, InnRoomBook.Entries);
        InnRoomLedger empty = new InnRoomLedger();
        empty.Configure(withQuiet);
        RoomDecision plain = InnRoomLayout.Plan(withQuiet, empty, RoomTag.None, true);
        Check("通衢客人挑到的是普通房", plain.roomIndex, 1);
        Check("通衢客人也算匹配（他本来就不挑）", plain.matched, true);

        // 有掌柜、没有静修房 → 不将就
        List<RoomInfo> noQuiet = InnRoomLayout.Build(twoBeds, 4, InnRoomBook.Entries);
        InnRoomLedger ledger = new InnRoomLedger();
        ledger.Configure(noQuiet);
        RoomDecision picky = InnRoomLayout.Plan(noQuiet, ledger, RoomTag.Quiet, true);
        Check("有掌柜 + 没有静修房 → 客人走", picky.canServe, false);
        Check("原因写明缺哪种房", picky.reason, "没有静修房");

        // 没掌柜 → 先到先住，不匹配
        RoomDecision easy = InnRoomLayout.Plan(noQuiet, ledger, RoomTag.Quiet, false);
        Check("没掌柜 → 先到先住", easy.canServe, true);
        Check("没掌柜时不算匹配（掉满意度、无溢价）", easy.matched, false);
        Check("没掌柜也会给一间真房间", easy.roomIndex, 0);

        // 有匹配房 → 匹配
        InnRoomBook.Clear();
        InnRoomBook.Set(InnRoomLayout.RoomKey(0, 0), RoomTag.Quiet);
        List<RoomInfo> quietReady = InnRoomLayout.Build(
            L(F(0, 0, 1, 2, 4, FurnitureTag.Lodging),
              F(1, 0, 2, 1, 4, FurnitureTag.Quiet)),
            4, InnRoomBook.Entries);
        InnRoomLedger one = new InnRoomLedger();
        one.Configure(quietReady);
        RoomDecision matched = InnRoomLayout.Plan(quietReady, one, RoomTag.Quiet, true);
        Check("有静修房 → 入住", matched.canServe, true);
        Check("有静修房 → 算匹配", matched.matched, true);
        Check("住的就是静修房", matched.servedTag, RoomTag.Quiet);

        // 一间被占，只能分另一间
        List<RoomInfo> pair = InnRoomLayout.Build(twoBeds, 4, InnRoomBook.Entries);
        InnRoomLedger half = new InnRoomLedger();
        half.Configure(pair);
        half.TryOccupy(pair[0].key);
        RoomDecision rest = InnRoomLayout.Plan(pair, half, RoomTag.None, true);
        Check("第一间被占 → 分第二间", rest.roomIndex, 1);

        // 房型/标签文案
        Check("静修房数统计", InnRoomLayout.CountTagged(quietReady), 1);
        Check("标签摘要含静修 1", InnRoomLayout.DescribeTags(quietReady).Contains("静修 1"), true);
        Check("空房标签摘要是「无」", RoomTagInfo.Describe(RoomTag.None), "无");
        Check("多标签摘要用间隔号", RoomTagInfo.Describe(RoomTag.Quiet | RoomTag.Weapon), "静修·兵器");
    }

    // ── 客房账本 ───────────────────────────────────────

    private static void CheckLedger()
    {
        // 三张床相隔 3 格（> 半径 2）→ 三间独立房，key 依次 0_0 / 4_0 / 8_0
        List<RoomInfo> three = InnRoomLayout.Build(
            L(F(0, 0, 1, 2, 4, FurnitureTag.Lodging),
              F(4, 0, 1, 2, 4, FurnitureTag.Lodging),
              F(8, 0, 1, 2, 4, FurnitureTag.Lodging)),
            4, InnRoomBook.Entries);

        InnRoomLedger ledger = new InnRoomLedger();
        ledger.Configure(three);
        Check("3 间房初始空闲", ledger.Used, 0);
        Check("占 0_0", ledger.TryOccupy("0_0"), true);
        Check("占 8_0", ledger.TryOccupy("8_0"), true);
        Check("重复占 0_0 被拒", ledger.TryOccupy("0_0"), false);
        Check("空 key 被拒", ledger.TryOccupy(string.Empty), false);
        Check("已占 2 间", ledger.Used, 2);
        Check("剩余 1 间", ledger.Free, 1);
        Check("第一间空房是 4_0（下标 1）", ledger.FirstFree(three), 1);
        ledger.Release("0_0");
        Check("退房后剩 2 间", ledger.Free, 2);
        ledger.Release("0_0");
        Check("重复退房不重复计数", ledger.Used, 1);

        ledger.ResetUsage();
        Check("次日房间清零", ledger.Used, 0);
        Check("新一天不改变房间数", ledger.Capacity, 3);

        // 关键：在更低 z 处插一张新床，房间列表会整体后移，但占用必须还跟着原来那间房
        ledger.ResetUsage();
        ledger.Configure(three);
        ledger.TryOccupy("4_0");
        List<RoomInfo> inserted = InnRoomLayout.Build(
            L(F(0, -4, 1, 2, 4, FurnitureTag.Lodging),
              F(0, 0, 1, 2, 4, FurnitureTag.Lodging),
              F(4, 0, 1, 2, 4, FurnitureTag.Lodging),
              F(8, 0, 1, 2, 4, FurnitureTag.Lodging)),
            4, InnRoomBook.Entries);
        ledger.Configure(inserted);
        Check("插床后房间数变 4", ledger.Capacity, 4);
        Check("插床后占用仍跟着原房间", ledger.IsOccupied("4_0"), true);
        Check("插床后没有凭空多出占用", ledger.Used, 1);

        // 撤床：占用跟着房间一起清掉，不会把名额白占着
        ledger.Configure(InnRoomLayout.Build(
            L(F(0, 0, 1, 2, 4, FurnitureTag.Lodging)), 4, InnRoomBook.Entries));
        Check("撤床后旧房间占用被清掉", ledger.Used, 0);
        Check("撤床后容量变 1", ledger.Capacity, 1);

        ledger.Configure(0);
        Check("没有房间就接不了客", ledger.IsFull, true);
        Check("没有房间时占房被拒", ledger.TryOccupy("0_0"), false);
    }

    // ── 挂牌存档 ───────────────────────────────────────

    private static void CheckPersistence()
    {
        InnRoomBook.Clear();
        List<RoomInfo> rooms = InnRoomLayout.Build(
            L(F(0, 0, 1, 2, 4, FurnitureTag.Lodging),
              F(1, 0, 2, 1, 4, FurnitureTag.Quiet),
              F(6, 0, 1, 2, 4, FurnitureTag.Lodging)),
            4, InnRoomBook.Entries);
        InnRoomBook.Set(rooms[0].key, RoomTag.Quiet);

        List<RoomRecord> records = InnRoomBook.Export(rooms);
        Check("导出 1 条挂牌", records.Count, 1);
        Check("记录里存的是格坐标", records[0].gridX, 0);
        Check("记录里存的是标签", records[0].tag, RoomTag.Quiet);

        // 只导出还活着的房间：把床搬走（房间列表里没有 0_0 了）
        List<RoomRecord> orphans = InnRoomBook.Export(
            InnRoomLayout.Build(L(F(6, 0, 1, 2, 4, FurnitureTag.Lodging)), 4, InnRoomBook.Entries));
        Check("床搬走后不导出旧挂牌", orphans.Count, 0);

        InnRoomBook.Clear();
        InnRoomBook.Import(records);
        Check("导入后按 key 恢复", InnRoomBook.Get("0_0"), RoomTag.Quiet);

        InnRoomBook.Clear();
        List<RoomRecord> dirty = new List<RoomRecord>
        {
            new RoomRecord { gridX = 1, gridZ = 1, tag = (RoomTag)64 },
            new RoomRecord { gridX = 3, gridZ = 3, tag = RoomTag.Quiet | RoomTag.Weapon },
            null,
            new RoomRecord { gridX = 2, gridZ = 2, tag = RoomTag.None }
        };
        InnRoomBook.Import(dirty);
        Check("脏存档（越界/组合标签/空记录/摘牌）全部忽略", InnRoomBook.Count, 0);

        InnRoomBook.Clear();
        InnRoomBook.Set("9_9", RoomTag.Weapon);
        int pruned = InnRoomBook.Prune(rooms);
        Check("清理不存在的房间挂牌", pruned, 1);
        Check("清理后表为空", InnRoomBook.Count, 0);
    }

    // ── 客人愿望与数据完整性 ───────────────────────────

    private static void CheckGuestWishes()
    {
        // 四个标签的显示名必须互不相同（否则面板里两个"静修"没法区分）
        HashSet<string> names = new HashSet<string>();
        for (int i = 0; i < RoomTagInfo.Count; i++)
        {
            names.Add(RoomTagInfo.DisplayName(RoomTagInfo.At(i)));
        }

        Check("三个可挂牌标签显示名互不相同", names.Count, 3);
        Check("通衢的显示名", RoomTagInfo.DisplayName(RoomTag.None), "通衢");
        Check("静修的条件文案非空", string.IsNullOrEmpty(RoomTagInfo.Requirement(RoomTag.Quiet)), false);
        Check("房型文案", RoomTagInfo.DisplayName(RoomType.Standard), "地字房");
        Check("客人愿望文案", RoomTagInfo.Wish(RoomTag.Weapon), "要兵器房");

        // 客人资产：每个想要的标签都得有家具组合能达成（和 DataIntegrityCheck 同一口径）
        GuestData[] guests = Resources.LoadAll<GuestData>("Guests");
        Check("至少有 4 类客人", guests.Length >= 4, true);

        bool allReachable = true;
        string missing = null;
        for (int i = 0; i < guests.Length; i++)
        {
            if (!WishReachable(guests[i].desiredRoomTag))
            {
                allReachable = false;
                missing = guests[i].displayName;
                break;
            }
        }

        Check("每类客人想要的房都能靠家具做出来" + (missing != null ? $"（{missing}）" : ""), allReachable, true);

        bool hasElegant = false;
        bool hasWeapon = false;
        bool hasQuiet = false;
        for (int i = 0; i < guests.Length; i++)
        {
            hasElegant |= guests[i].desiredRoomTag == RoomTag.Elegant;
            hasWeapon |= guests[i].desiredRoomTag == RoomTag.Weapon;
            hasQuiet |= guests[i].desiredRoomTag == RoomTag.Quiet;
        }

        Check("有客人要雅室（否则雅室标签白做）", hasElegant, true);
        Check("有客人要兵器房", hasWeapon, true);
        Check("有客人要静修房", hasQuiet, true);
    }

    /// <summary>
    /// 用真实家具资产验证「这个标签做不做得出来」（比写死家具名更抗改名）。
    /// 家具资产在 Assets/Data 而不是 Resources，所以走 AssetDatabase 而不是 Resources.LoadAll。
    /// </summary>
    private static bool WishReachable(RoomTag tag)
    {
        string[] guids = AssetDatabase.FindAssets("t:FurnitureData");
        List<FurnitureData> all = new List<FurnitureData>(guids.Length);
        for (int i = 0; i < guids.Length; i++)
        {
            FurnitureData data = AssetDatabase.LoadAssetAtPath<FurnitureData>(
                AssetDatabase.GUIDToAssetPath(guids[i]));
            if (data != null)
            {
                all.Add(data);
            }
        }

        bool Has(FurnitureTag t)
        {
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].providesTags != null && all[i].providesTags.Contains(t))
                {
                    return true;
                }
            }

            return false;
        }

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

    // ── 工具 ───────────────────────────────────────────

    /// <summary>把一组家具直接聚成房间（静修门槛固定 4 格，与 InnConfig 默认值一致）。</summary>
    private static List<RoomInfo> Rooms(params PlacedFurnitureInfo[] items)
    {
        return InnRoomLayout.Build(new List<PlacedFurnitureInfo>(items), 4, InnRoomBook.Entries);
    }

    private static List<PlacedFurnitureInfo> L(params PlacedFurnitureInfo[] items)
    {
        return new List<PlacedFurnitureInfo>(items);
    }

    /// <summary>带占地格的家具：格坐标 + 尺寸 + 到入口距离 + 标签。</summary>
    private static PlacedFurnitureInfo F(int x, int z, int sx, int sz, int distance, params FurnitureTag[] tags)
    {
        return new PlacedFurnitureInfo(tags, distance, 0, 0, 0, x, z, sx, sz);
    }

    private static bool Has(RoomTag mask, RoomTag tag)
    {
        return (mask & tag) != 0;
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
