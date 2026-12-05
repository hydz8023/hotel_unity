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
///
/// 第 12 周起，「客人要什么」从「店里有没有某件家具」升级成「有没有一间挂了这个标签的房」：
/// <see cref="desiredRoomTag"/> 是愿望，能不能满足由 <see cref="InnRoomLayout.Plan"/> 判
/// （房间 = 床 + 周围家具，标签 = 家具组合检测 + 玩家挂牌）。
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

    [Header("需求（第 12 周：房间标签）")]
    [Tooltip("想要的房间标签。None = 通衢（有床就行）。房间能不能满足由家具组合 + 挂牌决定")]
    public RoomTag desiredRoomTag = RoomTag.None;
    [Tooltip("HUD 上显示的需求描述（建议写成「静修：屏风 + 远离入口」这种，玩家才知道要摆什么）")]
    public string requirementHint;

    [Header("耐心与失败")]
    public float patienceSeconds = 30f;
    public GuestFailBehavior failBehavior = GuestFailBehavior.BadReview;
    [Tooltip("失败时扣减的银两（LeaveWithPenalty 生效）")]
    public int failSilverPenalty;
    [Tooltip("失败时扣减的满意度（BadReview / CauseTrouble 生效）")]
    public float failSatisfactionPenalty = 10f;
}
