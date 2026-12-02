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
    Stove           // 灶台
}