/// <summary>
/// 家具的玩法标签，决定它能否满足客人需求。
/// 与分类枚举 FurnitureCategory 语义独立：Category 是编辑器/商店归类，Tag 是玩法判定依据。
/// 一件家具可同时带多个标签。
/// </summary>
public enum FurnitureTag
{
    Lodging,    // 住宿：床，所有客人入住的前提
    Quiet,      // 静修：屏风，需配合与入口的距离
    Weapon,     // 兵器：兵器架
    Kitchen,    // 烹饪：灶台，解锁餐饮收入
    Dining,     // 用餐：桌椅，配合灶台产生餐饮收入
    Storage     // 备料：橱柜/货架，提升餐费单价（见 FurnitureData.mealBonus）
}
