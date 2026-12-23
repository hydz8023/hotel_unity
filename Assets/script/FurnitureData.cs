using System.Collections.Generic;
using UnityEngine;

//家具基础数据
[CreateAssetMenu(fileName = "New Furniture", menuName = "客栈/家具数据")]
public class FurnitureData : ScriptableObject
{
    public string furnitureId;      // 唯一ID
    public string furnitureName;    // 显示名称
    public GameObject prefab;       // 预制体
    public Vector2 gridSize = Vector2.one;  // 占用格子大小 (宽, 深)
    public int price;               // 购买价格
    public FurnitureCategory category;
    public Sprite icon;             // UI图标

    [Header("玩法标签")]
    [Tooltip("决定能满足哪类客人需求；与分类 category 无关")]
    public List<FurnitureTag> providesTags = new List<FurnitureTag>();

    [Header("功能数值")]
    [Tooltip("餐位：仅 Dining 类有意义。全店餐位之和决定餐饮翻台加成，见 NeedMatcher.MealValue")]
    public int diningSeats;

    [Tooltip("房费加成（两）：仅 Lodging 类有意义。取全场最好的那张床，不追踪客人实际住哪张")]
    public int roomFeeBonus;

    [Tooltip("餐费加成（两）：仅 Storage 类有意义。多件累加，受 InnConfig.mealCabinetBonusMax 封顶")]
    public int mealBonus;

    [Header("解锁（第 13 周）")]
    [Tooltip("需要几级客栈才买得到。1 = 开局即可买；商店里未达等级的家具会灰掉并写明要求")]
    public int requiredRank = 1;

    // ── 分区限制（Phase 2）──
    // 位掩码，与 InnZoneId 的整数值一一对应：1 大堂 / 2 二楼 / 4 后院。
    // **0 = 不限分区（旧行为）**：所有老资产不加这个字段都能放在任意区，兼容旧数据。
    public const int ZoneMaskHall = 1 << 0;
    public const int ZoneMaskSecondFloor = 1 << 1;
    public const int ZoneMaskCourtyard = 1 << 2;
    public const int ZoneMaskAll = ZoneMaskHall | ZoneMaskSecondFloor | ZoneMaskCourtyard;

    [Header("摆放分区（Phase 2）")]
    [Tooltip("允许摆放的分区位掩码：1 大堂 / 2 二楼 / 4 后院。0 = 不限（兼容老资产）")]
    public int allowedZoneMask;

    [Header("后厨设备（Phase 5）")]
    [Tooltip("这台设备算哪种后厨工位：0 无 / 1 土灶 / 2 大灶 / 3 蒸笼 / 4 烤炉。只认后院里的设备")]
    public KitchenStation kitchenStation;

    [Tooltip("夜里看家加成（百分点）：只认后院里的家具。多件累加，封顶见 InnNightActionRules.YardGuardMaxBonus")]
    public int nightGuardBonus;

    /// <summary>这件家具能否摆在指定分区（InnZoneId 整数值）。掩码为 0 或覆盖全部三区时任何区都能摆。</summary>
    public bool AllowsZone(int zoneIndex)
    {
        if (allowedZoneMask == 0 || (allowedZoneMask & ZoneMaskAll) == ZoneMaskAll)
        {
            return true;
        }

        if (zoneIndex < 0 || zoneIndex > (int)InnZoneId.Courtyard)
        {
            return false;
        }

        return (allowedZoneMask & (1 << zoneIndex)) != 0;
    }

    /// <summary>是否有分区限制（true 时商店/建造文案会写「仅可摆：XX」）。</summary>
    public bool HasZoneRestriction =>
        allowedZoneMask != 0 && (allowedZoneMask & ZoneMaskAll) != ZoneMaskAll;

    /// <summary>第一个允许摆的分区（用于委托奖励等自动切区）；不受限或非法返回 -1。</summary>
    public int FirstAllowedZone()
    {
        if (!HasZoneRestriction)
        {
            return -1;
        }

        for (int zone = 0; zone <= (int)InnZoneId.Courtyard; zone++)
        {
            if ((allowedZoneMask & (1 << zone)) != 0)
            {
                return zone;
            }
        }

        return -1;
    }

    /// <summary>允许摆的分区名（「大堂 / 二楼」）；不限分区返回空串。</summary>
    public string AllowedZoneText()
    {
        if (!HasZoneRestriction)
        {
            return string.Empty;
        }

        List<string> names = new List<string>(3);
        for (int zone = 0; zone <= (int)InnZoneId.Courtyard; zone++)
        {
            if ((allowedZoneMask & (1 << zone)) != 0)
            {
                names.Add(InnZones.Label(zone));
            }
        }

        return string.Join(" / ", names.ToArray());
    }

    /// <summary>
    /// gridSize 的整数格版本。footprint 一律从这里取，避免各处自己 (int) 强转。
    /// </summary>
    public Vector2Int GridSizeInt => new Vector2Int(Mathf.RoundToInt(gridSize.x), Mathf.RoundToInt(gridSize.y));
}

// 索引顺序即序列化值，新增分类只能追加到末尾，不可插入或调整顺序
public enum FurnitureCategory
{
    TableAndChair,  // 桌椅
    Counter,        // 柜台
    Screen,         // 屏风
    Decoration,     // 装饰
    Lighting,       // 照明
    Bed,            // 床
    WeaponRack,     // 兵器架
    Stove,          // 灶台
    Cabinet,        // 柜架（橱柜/货架，备料用；追加于末尾以保住已有资产的序列化值）
    KitchenGear     // 厨具（Phase 5：蒸笼/烤炉等非灶台设备；追加于末尾以保住已有资产的序列化值）
}