using UnityEngine;

/// <summary>人物骨骼动画的动作（对应 Animator 的 Action 整数参数，枚举值发布后不要改）。</summary>
public enum CharacterAction
{
    Idle = 0,     // 站姿呼吸（默认 / 员工待岗）
    Walk = 1,     // 走路（客人进门 / 离场 / 跑堂空手）
    Climb = 2,    // 上楼（高抬腿、身体前倾）
    Carry = 3,    // 小二端托盘走路
    Serve = 4,    // 小二上菜（前倾递盘）
    Cook = 5,     // 厨子颠勺翻炒
    Sit = 6,      // 客人坐下等待
    SitEat = 7,   // 客人坐着吃饭
    PourTea = 8,  // 倒茶（右手提壶至胸前、前倾斟茶轻抖）
    PourWater = 9,// 倒水（双手提桶、俯身翻倒）
    Bow = 10,     // 作揖（拱手到胸前、鞠躬）
    Wipe = 11     // 擦桌（俯身左手撑桌、右手来回抹）
}

/// <summary>
/// 人物骨骼动画播放器（2026-12-30）：挂在人物模型实例根上。
/// 模型由 Blender 带 13 根骨骼导出（Rig/Hips/Spine/Head/Arm.L/R/Forearm.L/R/Leg.L/R/Shin.L/R/Foot.L/R），
/// 共享 Resources/CharacterLocomotion.controller：整数参数 Action 切动作（见 <see cref="CharacterAction"/>），
/// 浮点参数 Speed 是小二 / 走路的步频倍速（1 = 0.8 秒一个步态周期）。
/// 无骨骼（胶囊占位 / 缺 controller）时 HasSkeleton=false，调用方退回整件位移的老表现。
/// </summary>
public class CharacterAnim : MonoBehaviour
{
    public const string ControllerResource = "CharacterLocomotion";
    private static readonly int SpeedId = Animator.StringToHash("Speed");
    private static readonly int ActionId = Animator.StringToHash("Action");

    private Animator animator;
    private SkinnedMeshRenderer skinned;
    private bool ready;
    private CharacterAction action = CharacterAction.Idle;

    /// <summary>当前请求的动作（最近一次 SetAction / SetMoving 的值）。</summary>
    public CharacterAction Action
    {
        get { return action; }
    }

    /// <summary>这套视觉是否真的带骨骼在播动画（胶囊占位 / 缺 controller 为 false）。</summary>
    public bool HasSkeleton
    {
        get
        {
            Ensure();
            return animator != null && animator.runtimeAnimatorController != null && skinned != null;
        }
    }

    public void Ensure()
    {
        if (ready)
        {
            return;
        }

        ready = true;
        animator = GetComponent<Animator>();
        if (animator == null)
        {
            animator = gameObject.AddComponent<Animator>();
        }

        if (animator.runtimeAnimatorController == null)
        {
            animator.runtimeAnimatorController = Resources.Load<RuntimeAnimatorController>(ControllerResource);
        }

        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        skinned = GetComponentInChildren<SkinnedMeshRenderer>(true);
        if (animator.runtimeAnimatorController != null)
        {
            animator.SetInteger(ActionId, (int)action);
            animator.SetFloat(SpeedId, 1f);
        }
    }

    private void Awake()
    {
        Ensure();
    }

    /// <summary>切到指定动作。speed 只对 Walk / Carry 生效（步频倍速，1 = 0.8 秒一个步态周期），其余动作按原速循环。</summary>
    public void SetAction(CharacterAction value, float speed = 1f)
    {
        action = value;
        Ensure();
        if (animator == null || animator.runtimeAnimatorController == null || !animator.isActiveAndEnabled)
        {
            return;
        }

        animator.SetInteger(ActionId, (int)value);
        animator.SetFloat(SpeedId, Mathf.Max(0.05f, speed));
    }

    /// <summary>走路 / 待机切换（老接口，等价于 SetAction(Walk / Idle)）。</summary>
    public void SetMoving(bool moving, float speed = 1f)
    {
        SetAction(moving ? CharacterAction.Walk : CharacterAction.Idle, speed);
    }
}
