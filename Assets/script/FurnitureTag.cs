/// <summary>
/// 家具的玩法标签，决定它能否满足客人需求。
/// 与分类枚举 FurnitureCategory 语义独立：Category 是编辑器/商店归类，Tag 是玩法判定依据。
/// 一件家具可同时带多个标签。
///
/// **顺序即序列化值**（FurnitureData.providesTags 存的是枚举下标），
/// 新增标签只能追加到末尾 —— 插在中间会让所有已有资产的标签整体错位。
/// </summary>
public enum FurnitureTag
{
    Lodging,    // 住宿：床，所有客人入住的前提
    Quiet,      // 静修：屏风，需配合与入口的距离
    Weapon,     // 兵器：兵器架
    Kitchen,    // 烹饪：灶台，解锁餐饮收入
    Dining,     // 用餐：桌椅，配合灶台产生餐饮收入
    Storage,    // 备料：橱柜/货架，提升餐费单价（见 FurnitureData.mealBonus）

    // ── 第 12 周：房间标签的家具条件 ──
    Rug,        // 地毯：兵器房需要（练武地毯）
    Decor,      // 陈设：花瓶等雅致摆件，雅室需要
    Deluxe      // 高档床榻：雕花床，雅室的房型门槛
}
