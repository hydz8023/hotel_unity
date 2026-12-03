using UnityEngine;

/// <summary>
/// demo 经营数值集中配置（纯数据）。
/// 对应 doc/demo_tuning.csv，playtest 只改这里或 Inspector，不改代码。
/// </summary>
[CreateAssetMenu(fileName = "InnConfig", menuName = "客栈/经营配置")]
public class InnConfig : ScriptableObject
{
    [Header("经济")]
    [Tooltip("房费基准，实际房费 = 该值 × GuestData.roomFeeMultiplier")]
    public int baseRoomFee = 15;
    [Tooltip("单客餐饮单价，需同时具备灶台与桌椅")]
    public int mealPrice = 8;
    [Tooltip("首次扩建的花费")]
    public int expandCost = 80;
    [Tooltip("每扩建一次，下次价格增加多少（0 = 固定价）")]
    public int expandCostGrowth = 40;
    [Tooltip("最多扩建几次（5×5 起、每次 +1 时，4 次到 9×9）")]
    public int expandMaxTimes = 4;
    [Tooltip("每扩建一次，每日客流上下限各增加多少位。扩建同时给格子与客流，才有正回报")]
    public int expandGuestBonus = 2;

    [Header("空间")]
    [Tooltip("初始网格尺寸，tuning 为 5×5；仅作扩建次数的计算基准，实际尺寸看场景 GridSystem")]
    public Vector2Int gridSize = new Vector2Int(5, 5);
    [Tooltip("每次扩建在 X/Z 方向各增加的格数")]
    public int expandStep = 1;

    [Header("客人节奏")]
    public int guestsPerDayMin = 5;
    public int guestsPerDayMax = 7;
    [Tooltip("相邻两位客人到达的间隔区间（秒），用于错峰")]
    public float spawnIntervalMin = 20f;
    public float spawnIntervalMax = 35f;

    [Header("接待能力")]
    [Tooltip("一张床每天最多接待几位客人。1 = 一床一人（推荐）：这样\"能接几位\"由床的数量决定，空间与钱才真正稀缺")]
    public int bedCapacityPerDay = 1;

    [Header("需求")]
    [Tooltip("静修要求家具距入口的最小格数，tuning 标 [PLACEHOLDER]")]
    public int quietDistance = 4;
}
