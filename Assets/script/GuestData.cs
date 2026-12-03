using UnityEngine;

/// <summary>需求未被满足时客人的反应。</summary>
public enum GuestFailBehavior
{
    BadReview,          // 差评：只扣满意度
    LeaveWithPenalty,   // 离场并扣银两
    CauseTrouble        // 闹事：扣满意度更多
}

/// <summary>
/// 客人类型配置（纯数据，无场景态）。
/// 需求判定见 NeedMatcher：所有客人都需要床，requiredTag 是床之外的必要条件。
/// </summary>
[CreateAssetMenu(fileName = "New Guest", menuName = "客栈/客人数据")]
public class GuestData : ScriptableObject
{
    [Header("标识")]
    public string guestTypeId;
    public string displayName;

    [Header("江湖")]
    [Tooltip("所属势力。v0.3 阶段一只做展示（气泡 / HUD / 日结），不参与任何数值判定；好感度联动留到 v0.5")]
    public GuestFaction faction = GuestFaction.None;
    [Tooltip("缺需求时头顶冒的抱怨台词；留空则只显示缺失原因")]
    public string complaintLine = "这地方住不得。";

    [Header("经济")]
    [Tooltip("房费 = 房费基准 × 该倍率")]
    public float roomFeeMultiplier = 1f;
    [Tooltip("是否会在有灶台+桌椅时点餐，产生餐饮收入")]
    public bool wantsMeal = true;

    [Header("需求")]
    [Tooltip("床之外的必要标签；设为 Lodging 表示只要床（通衢）")]
    public FurnitureTag requiredTag = FurnitureTag.Lodging;
    [Tooltip("requiredTag 对应家具到入口的最小曼哈顿距离（格）；0 表示不限")]
    public int minDistanceToEntry;
    [Tooltip("HUD 上显示的需求描述")]
    public string requirementHint;

    [Header("耐心与失败")]
    public float patienceSeconds = 30f;
    public GuestFailBehavior failBehavior = GuestFailBehavior.BadReview;
    [Tooltip("失败时扣减的银两（LeaveWithPenalty 生效）")]
    public int failSilverPenalty;
    [Tooltip("失败时扣减的满意度（BadReview / CauseTrouble 生效）")]
    public float failSatisfactionPenalty = 10f;
}
