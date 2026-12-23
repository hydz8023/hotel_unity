using System;
using System.Collections.Generic;
using UnityEngine;
//客栈布局数据
[Serializable]
public class InnLayoutData
{
    /// <summary>当前存档格式版本；Load 时校验，新增字段或改语义时递增。</summary>
    public const int CurrentVersion = 14;

    public List<PlacedFurniture> furnitures = new List<PlacedFurniture>();
    public string innId; //客栈ID

    /// <summary>大堂扩建后的网格尺寸（0 表示旧存档没有该字段，加载时保持场景当前尺寸）。</summary>
    public int gridWidth;
    public int gridHeight;

    /// <summary>
    /// 二楼 / 后院扩建后的网格尺寸（Phase 6 按区扩建，version 14 起）。
    /// 0 = 旧档没有该字段 → 保持场景当前尺寸（5×5）。大堂仍用上面的 gridWidth/gridHeight。
    /// </summary>
    public int secondFloorGridWidth;
    public int secondFloorGridHeight;
    public int courtyardGridWidth;
    public int courtyardGridHeight;

    /// <summary>客房挂牌（第 12 周，version 3 起）。旧存档没有该字段，读出来是空表。</summary>
    public List<RoomRecord> rooms = new List<RoomRecord>();

    /// <summary>
    /// 客栈等级（第 13 周，version 4 起）。旧存档没有该字段 → 0，
    /// 读档时统一按 1 级兜底（见 InnDirector.SetRankFromSave 里的 Clamp）。
    /// 等级存布局档而不是另开一份：它决定哪些家具买得到，跟布局是同一件事。
    /// </summary>
    public int innRank = 1;

    /// <summary>
    /// 四势力好感（第 14 周，version 5 起）。旧存档没有这几个字段 → 0，即「四面中立」。
    /// 分成四个 int 而不是数组：JsonUtility 对数组支持没问题，但四个具名字段
    /// 出问题时一眼能看出是哪一路坏了，手改存档也不用数下标。
    /// </summary>
    public int favorOrthodox;
    public int favorEvil;
    public int favorCourt;
    public int favorGuild;

    /// <summary>
    /// 势力事件的冷却记录（第 14 周，version 5 起）。旧存档为空 → 八条都还没演过。
    /// 每项格式 **`事件id:最近一次演出的天数`**（version 6 起带天数；
    /// version 5 只存裸 id，读档时当成「很久以前」立即可以再演，见 FactionEventBook.Import）。
    /// 存 id 不存下标：事件表以后插一条新事件，下标会整体后移，旧存档就会「多演一次」。
    /// </summary>
    public List<string> favorEventsSeen = new List<string>();

    /// <summary>
    /// 武功词条等级（第 15 周，version 7 起）。0 = 未学、1 = 入门、2 = 精通。
    /// 旧存档没有这两个字段 → 0，即「都还没教过」，正是新开一局的状态。
    /// 存等级不存「学过的词条集合」：词条一共两条、等级只有三档，一个 int 说得完。
    /// </summary>
    public int skillWaiter;
    public int skillCook;

    /// <summary>
    /// 正邪秤（第 17 周，version 8 起）。−100 ~ +100，旧档读出 0 = 不偏不倚。
    /// 只由经营事件选项改，和四势力好感是两本账。
    /// </summary>
    public int alignment;

    /// <summary>
    /// 经营事件冷却记录（第 17 周，version 8 起），格式与 favorEventsSeen 相同：事件id:天数。
    /// 十条表和八条势力表各自记各自的 —— 共用会让「刚演完查案」把踢馆一起挡掉。
    /// </summary>
    public List<string> eventSeen = new List<string>();

    /// <summary>
    /// 夜间对手警觉记录（第 19 周，version 9 起），格式 `对手序号:被抓天数`，"|" 分隔。
    /// 旧档读出空串 = 从没在夜里动过手，正是新局状态。
    /// </summary>
    public string nightAlert = string.Empty;

    /// <summary>
    /// 偷到的副本菜 id（第 19 周，version 9 起），"|" 分隔。读档时在菜单链路里重建。
    /// 存 id 不存整道菜：价格/食材由 Rice 菜谱+系数算出来，避免存档里塞一份可能过期的副本。
    /// </summary>
    public string nightStolenRecipes = string.Empty;

    /// <summary>研发出的招牌菜 id（第 20 周，version 10 起），"|" 分隔。时令菜按天重算，不落盘。</summary>
    public string researchedRecipes = string.Empty;

    /// <summary>每道菜的出锅次数（第 20 周，version 10 起），格式 `菜id:次数`，"|" 分隔。</summary>
    public string recipeMastery = string.Empty;

    /// <summary>包打听是否入职（第 21 周，version 11 起）。格式 `1:入职天数`，空串=没雇。</summary>
    public string analystState = string.Empty;

    /// <summary>开局剧本 id（第 21 周，version 11 起）。空串=默认「破败老店」。</summary>
    public string scenarioId = string.Empty;

    /// <summary>主线已达成的结局 id（第 21 周，version 11 起）。空串=还没走到结局。</summary>
    public string endingId = string.Empty;

    /// <summary>本局累计收到的昨夜动向份数（第 21 周，version 11 起），第 4 章主线目标。</summary>
    public int nightIntelCount;

    public int version = CurrentVersion;
}

/// <summary>
/// 一间房的挂牌记录。房间用**床的占地格**标识 —— 不存世界坐标，
/// 浮点数不该参与存档对齐（移动一格就必须算另一间房）。
/// </summary>
[Serializable]
public class RoomRecord
{
    public int gridX;
    public int gridZ;

    /// <summary>
    /// 房间所在分区（<see cref="InnZoneId"/>，version 13 起）。旧档缺省 0 = 大堂；
    /// 读 v13 之前的档时由 FurniturePlacer 把旧挂牌迁到二楼（旧版的床都在大堂）。
    /// </summary>
    public int zone;

    /// <summary>挂牌标签（<see cref="RoomTag"/> 的位值）。</summary>
    public RoomTag tag;
}

//放置的家具数据
[Serializable]
public class PlacedFurniture
{
    public string furnitureId; //家具ID
    public float x, z;          // 位置
    public float y;             // 地面高度（version 12 起：二楼家具 y=3.2；旧档缺省 0 = 大堂）
    public float rotationY;     // 旋转角度
    /// <summary>所属分区（InnZoneId：0 大堂 / 1 二楼 / 2 后院）。version 12 起；旧档缺省 0。</summary>
    public int zone;

    public PlacedFurniture(string id, Vector3 pos, float rot) : this(id, pos, rot, 0)
    {
    }

    public PlacedFurniture(string id, Vector3 pos, float rot, int zoneIndex)
    {
        furnitureId = id;
        x = pos.x;
        y = pos.y;
        z = pos.z;
        rotationY = rot;
        zone = zoneIndex;
    }

    public Vector3 GetPosition() => new Vector3(x, y, z);
}