using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;

/// <summary>
/// 一位到店的客人：走到门口等待 → 耐心倒计时 → 需求满足后等接待 → 入住收钱 / 超时按失败策略离场。
/// 需求判定与结算全部委托 InnDirector（由它组装 PlacedFurnitureInfo 快照并调用 NeedMatcher），
/// 本组件只负责状态机与表现，不直接读写 PlayerWallet。
///
/// 第 9 周起多了一个 <see cref="State.Ready"/>：需求满足不再等于"立刻进屋"，
/// 而是「等人来接」—— 店小二会走过来，或者玩家直接点他。没雇小二时当场自助入住，
/// 与 v0.2 行为一致，所以这条改动对"不雇人"的玩家是完全无感的。
/// </summary>
public class Guest : MonoBehaviour
{
    private enum State
    {
        Walking,
        Waiting,
        Ready,
        Entering,    // v1.1 方向九：接待完成后走进屋，到座位 / 床边再演吃饭
        Eating,      // 第 22 周：结算完成后的一小段吃饭表现，不延长结算
        Leaving,     // v1.1 方向九第二段：吃完从座位 / 床边走回门口再回收
        Finishing
    }

    private const float CheckInterval = 0.4f;   // 等待中重新判定需求的间隔，让"玩家临时补家具"能救回客人

    /// <summary>站定后先打招呼的时长。太短读不到，太长会推迟"我缺什么"这个关键信息的出现。</summary>
    private const float GreetingSeconds = 1.4f;

    /// <summary>气泡状态色：满足=绿、缺件=红、床位满=橙。日结里也是同一套语义。</summary>
    private static readonly Color BubbleOkColor = new Color(0.55f, 0.95f, 0.62f);
    private static readonly Color BubbleMissingColor = new Color(1f, 0.55f, 0.45f);
    private static readonly Color BubbleBedFullColor = new Color(1f, 0.78f, 0.38f);

    /// <summary>招呼语用偏中性的米色，不能和上面三色撞 —— 撞了玩家会以为"米色"是第四种状态。</summary>
    private static readonly Color BubbleGreetingColor = new Color(0.90f, 0.86f, 0.74f);

    /// <summary>同屏多位客人排队时轮流抬高气泡，否则全叠在门口同一点上。</summary>
    private static int bubbleSlotCursor;

    /// <summary>脚步声全局节流：三位客人一起走不能变成鼓点（各人自己的步数计数仍独立）。</summary>
    private static float lastStepSoundAt;

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private InnDirector director;
    private Vector3 spawnPosition;
    private Vector3 waitPosition;
    private float walkElapsed;
    private float walkDuration = 1.2f;
    private float remainingPatience;
    private float initialPatience;
    private float nextCheckTime;
    private float bobSeed;
    private float finishElapsed;
    private float finishDuration;
    private float finishRise;
    private float greetingUntil;
    private float readySince;
    private Vector3 finishStart;
    private State state;
    private Renderer[] renderers;
    private MaterialPropertyBlock propertyBlock;
    private GuestBubble bubble;
    private bool notified;

    /// <summary>已还给对象池，不能再被 Update / 结算碰到。重新 Initialize 时清掉。</summary>
    private bool recycled;

    // ── v1.1 方向九：进屋那步（走到座位 / 床边再演吃饭）──
    /// <summary>只在 Entering / Leaving 期间启用的寻路组件；等待 / 吃饭时禁用，免得和手写的站位代码抢 transform。</summary>
    private NavMeshAgent agent;
    private float enterElapsed;
    private float enterNoMoveSeconds;
    private float enterCheckTimer;
    private Vector3 enterLastPos;

    // ── v1.1 方向九第二段：贴家具（坐/躺）与离场走回门口 ──
    private InnIndoorSpot indoorSpot;      // 这次进屋挑到的落脚点（到点后挪上家具的锚点/朝向都在这）
    private bool insideHouse;              // 真走到了屋内落脚点（离场要走回门口；就地开吃的直接原地收尾）
    private bool settlingIndoor;           // 到位后正从落脚点挪上家具（0.25 秒）
    private float settleElapsed;
    private Vector3 settleFrom;
    private Vector3 settleTo;
    private Quaternion settleFromRot;
    private Quaternion settleToRot;
    private InnGuestPose eatPose = InnGuestPose.Eat;
    private int leavePhase;                // 0 = 从家具上下来，1 = 沿 NavMesh 走回门口
    private float leaveElapsed;
    private float leaveNoMoveSeconds;
    private float leaveCheckTimer;
    private float leaveSettleElapsed;
    private Vector3 leaveLastPos;
    private Vector3 leaveSettleFrom;
    private Vector3 leaveSettleTo;
    private bool lyingVisual;

    // ── 第 22 周：程序化动作（四肢 + 姿态计时）──
    private Transform bodyTransform;
    private Transform headTransform;
    private Transform armLeft;
    private Transform armRight;
    private Transform legLeft;
    private Transform legRight;
    private float stateElapsed;
    private int lastStepCount;
    private bool seated;

    /// <summary>客人所在层（Ignore Raycast）。点击检测必须显式用这个 mask，否则射线打不中他。</summary>
    private const int GuestLayer = 2;
    private static readonly int GuestClickMask = 1 << GuestLayer;

    // ── Phase 4：上下楼与跨区显隐 ──
    /// <summary>当前所在分区（InnZoneId；0 大堂 / 1 二楼）。上楼传送后改，跨区显隐按它判。</summary>
    private int zone;
    /// <summary>进屋分段：0 = 当前区（大堂）走向座位/楼梯口；1 = 二楼走向床边。</summary>
    private int enterPhase;
    /// <summary>这次进屋要不要先走到大堂楼梯口再传送到二楼（落脚点在二楼时为 true）。</summary>
    private bool enterViaStairs;
    private int shownZone = -1;
    private int shownViewedZone = -1;
    private Collider[] colliders;

    /// <summary>该客人的类型配置（纯数据）。</summary>
    public GuestData Data { get; private set; }

    /// <summary>已入住收钱时本次产生的收入，供日结/调试查看。</summary>
    public int ServedIncome { get; private set; }

    public bool IsWaiting => state == State.Waiting;

    /// <summary>需求已满足、正等着被领进屋。跑堂与玩家点击都只认这个状态。</summary>
    public bool IsReady => state == State.Ready;

    /// <summary>还在门口没走（等待中或等接待）。HUD 用它挑"该显示哪一位"。</summary>
    public bool IsAtDoor => state == State.Waiting || state == State.Ready;

    /// <summary>已经接待过了（进屋 / 吃饭 / 离场表现里）。接待入口必须先用它拦住重复结算。</summary>
    public bool IsServed =>
        state == State.Entering || state == State.Eating
        || state == State.Leaving || state == State.Finishing;

    /// <summary>正往座位 / 床边走（跑堂领进屋时跟着同路用）。</summary>
    public bool IsEntering => state == State.Entering;

    /// <summary>已经上到二楼（Phase 4）：跑堂只送到大堂楼梯口，到这儿就不再跟了。</summary>
    public bool IsUpstairs => zone == (int)InnZoneId.SecondFloor;

    public float RemainingPatience => Mathf.Max(0f, remainingPatience);

    /// <summary>耐心剩余比例（0–1），HUD 耐心条使用。</summary>
    public float PatienceNormalized =>
        initialPatience > 0f
            ? Mathf.Clamp01(remainingPatience / initialPatience)
            : 0f;

    /// <summary>由 InnDirector 生成时调用。</summary>
    public void Initialize(GuestData data, InnDirector owner, Vector3 from, Vector3 to)
    {
        Data = data;
        director = owner;

        // 图鉴按「来过店里」记，不按「住下」记 —— 被拒之门外的客人也是见过的，
        // 否则玩家越想集齐图鉴，越得故意把客人赶出去，方向反了。
        if (data != null)
        {
            InnCodexBook.MarkGuestMet(data.guestTypeId);
        }
        spawnPosition = from;
        waitPosition = to;
        float basePatience = data != null ? Mathf.Max(1f, data.patienceSeconds) : 10f;
        InnDifficultyTier tier = owner != null
            ? owner.DifficultyTier
            : InnDifficultyTable.Get(InnDifficultyLevel.Normal);
        initialPatience = InnDifficultyTable.Patience(basePatience, tier);
        remainingPatience = initialPatience;
        bobSeed = Random.Range(0f, Mathf.PI * 2f);
        transform.position = from;
        transform.localScale = Vector3.one;      // 上一次离场缩到 0.25，复用前必须还原

        // 池化后这几个标记属于「上一位客人」，不复位会把新人当成已结算/已通知
        notified = false;
        recycled = false;
        ServedIncome = 0;
        finishElapsed = 0f;
        greetingUntil = 0f;
        readySince = 0f;
        nextCheckTime = 0f;
        enterElapsed = 0f;
        enterNoMoveSeconds = 0f;
        enterCheckTimer = 0f;
        indoorSpot = default;
        insideHouse = false;
        settlingIndoor = false;
        settleElapsed = 0f;
        eatPose = InnGuestPose.Eat;
        leavePhase = 0;
        zone = (int)InnZoneId.Hall;
        enterPhase = 0;
        enterViaStairs = false;
        leaveElapsed = 0f;
        leaveNoMoveSeconds = 0f;
        leaveCheckTimer = 0f;
        leaveSettleElapsed = 0f;
        if (agent != null)
        {
            agent.enabled = false;   // 上一位可能没走到位就被回收，禁用后不抢 transform
        }
        gameObject.name = data != null ? $"Guest_{data.guestTypeId}" : "Guest";

        // 几何只在第一次生成；复用只换颜色，省掉 6 次 CreatePrimitive
        if (renderers == null)
        {
            BuildVisual();
        }
        else
        {
            SetBodyColor(StateColor(data));
        }

        BuildBubble();
        RefreshZoneVisibility(true);
        state = State.Walking;
        stateElapsed = 0f;
        lastStepCount = 0;
        seated = false;
        if (lyingVisual)
        {
            RestoreUprightVisual();   // 上一位可能躺到一半就被回收（重开清场），复用前还原站姿几何
        }

        // 门轴声跟着"谁进来了"走：玩家不用抬头看也知道又来一位客
        InnAudio.Play(InnSfx.Door);
    }

    private void Update()
    {
        if (Data == null)
        {
            return;
        }

        // Phase 4：切到别的分区时把不在当前层的客人（连同气泡）藏起来，切回来原样恢复
        RefreshZoneVisibility();

        switch (state)
        {
            case State.Walking:
                UpdateWalking();
                break;
            case State.Waiting:
                UpdateWaiting();
                break;
            case State.Ready:
                UpdateReady();
                break;
            case State.Entering:
                UpdateEntering();
                break;
            case State.Eating:
                UpdateEating();
                break;
            case State.Leaving:
                UpdateLeaving();
                break;
            case State.Finishing:
                UpdateFinishing();
                break;
        }
    }

    private void UpdateWalking()
    {
        walkElapsed += Time.deltaTime;
        stateElapsed += Time.deltaTime;
        ApplyPose(InnGuestPose.Walk, stateElapsed);
        PlayFootsteps();

        float t = Mathf.Clamp01(walkElapsed / walkDuration);
        float eased = t * t * (3f - 2f * t);
        Vector3 pos = Vector3.Lerp(spawnPosition, waitPosition, eased);
        pos.y = Mathf.Abs(Mathf.Sin((walkElapsed + bobSeed) * 8f)) * 0.08f;
        transform.position = pos;

        if (t >= 1f)
        {
            state = State.Waiting;
            nextCheckTime = 0f;
            // 站定了才冒气泡：走路时冒会跟客人一起飘，反而看不清
            ShowGreeting();
        }
    }

    /// <summary>脚步声：按走过的步数触发，同屏多人再用一个全局的最小间隔兜底。</summary>
    private void PlayFootsteps()
    {
        // 门外走来（stateElapsed 与 walkElapsed 同步涨）和屋里走（只涨 stateElapsed）共用这一份节拍
        int steps = InnGuestMotion.StepCount(stateElapsed);
        if (steps <= lastStepCount)
        {
            return;
        }

        lastStepCount = steps;
        if (Time.time - lastStepSoundAt < 0.16f)
        {
            return;
        }

        lastStepSoundAt = Time.time;
        InnAudio.Play(InnSfx.Step);
    }

    /// <summary>等待期间：有餐位且站够久就坐下。坐下只改姿态，不改需求判定与耐心。</summary>
    private void UpdateSeatedPose()
    {
        stateElapsed += Time.deltaTime;

        bool hasSeat = director != null && director.TeaSeats > 0;
        bool sit = InnGuestMotion.ShouldSit(stateElapsed, hasSeat);
        if (sit && !seated)
        {
            InnAudio.Play(InnSfx.Sit);
        }
        seated = sit;

        ApplyPose(sit ? InnGuestPose.Sit : InnGuestPose.Stand,
            sit ? Mathf.Max(0f, stateElapsed - InnGuestMotion.SitAfterSeconds) : stateElapsed);
    }

    /// <summary>把纯函数姿态换算成四肢旋转与身体高度（占位几何，无 Animator/资源文件）。</summary>
    private void ApplyPose(InnGuestPose pose, float elapsed)
    {
        if (pose == InnGuestPose.Lie)
        {
            ApplyLyingVisual();
            return;
        }

        if (lyingVisual)
        {
            RestoreUprightVisual();
        }

        InnGuestPoseSample sample = InnGuestMotion.Sample(pose, elapsed);

        if (armLeft != null)
        {
            armLeft.localRotation = Quaternion.Euler(0f, 0f, sample.armSwing * 38f);
        }
        if (armRight != null)
        {
            armRight.localRotation = Quaternion.Euler(0f, 0f, -sample.armSwing * 38f);
        }
        if (legLeft != null)
        {
            legLeft.localRotation = Quaternion.Euler(sample.legSwing * 34f, 0f, 0f);
        }
        if (legRight != null)
        {
            legRight.localRotation = Quaternion.Euler(-sample.legSwing * 34f, 0f, 0f);
        }
        if (bodyTransform != null)
        {
            bodyTransform.localPosition = new Vector3(0f,
                0.46f - sample.bodyDrop * 0.12f,
                sample.bodyDrop * 0.08f + sample.chew * 0.015f);
        }
        if (headTransform != null)
        {
            headTransform.localPosition = new Vector3(0f,
                1f - sample.bodyDrop * 0.13f + sample.chew * 0.03f,
                sample.bodyDrop * 0.06f);
        }
    }

    /// <summary>
    /// 躺姿（v1.1 方向九）：把占位几何放平 —— 身体绕 X 转 82° 沿朝向躺下、头在前端、四肢贴在身侧。
    /// 只在床上有意义，下一次切回别的姿态时由 <see cref="RestoreUprightVisual"/> 还原。
    /// </summary>
    private void ApplyLyingVisual()
    {
        lyingVisual = true;
        if (bodyTransform != null)
        {
            bodyTransform.localPosition = new Vector3(0f, 0.24f, 0.12f);
            bodyTransform.localRotation = Quaternion.Euler(82f, 0f, 0f);
        }
        if (headTransform != null)
        {
            headTransform.localPosition = new Vector3(0f, 0.32f, 0.62f);
        }
        if (armLeft != null)
        {
            armLeft.localPosition = new Vector3(-0.24f, 0.24f, 0.16f);
            armLeft.localRotation = Quaternion.Euler(85f, 0f, 0f);
        }
        if (armRight != null)
        {
            armRight.localPosition = new Vector3(0.24f, 0.24f, 0.16f);
            armRight.localRotation = Quaternion.Euler(85f, 0f, 0f);
        }
        if (legLeft != null)
        {
            legLeft.localPosition = new Vector3(-0.11f, 0.24f, -0.48f);
            legLeft.localRotation = Quaternion.Euler(88f, 0f, 0f);
        }
        if (legRight != null)
        {
            legRight.localPosition = new Vector3(0.11f, 0.24f, -0.48f);
            legRight.localRotation = Quaternion.Euler(88f, 0f, 0f);
        }
    }

    /// <summary>把躺姿改过的部位还原成站姿几何（BuildVisual 里的初始位置）。</summary>
    private void RestoreUprightVisual()
    {
        lyingVisual = false;
        if (bodyTransform != null)
        {
            bodyTransform.localPosition = new Vector3(0f, 0.46f, 0f);
            bodyTransform.localRotation = Quaternion.identity;
        }
        if (headTransform != null)
        {
            headTransform.localPosition = new Vector3(0f, 1f, 0f);
        }
        if (armLeft != null)
        {
            armLeft.localPosition = new Vector3(-0.29f, 0.56f, 0f);
        }
        if (armRight != null)
        {
            armRight.localPosition = new Vector3(0.29f, 0.56f, 0f);
        }
        if (legLeft != null)
        {
            legLeft.localPosition = new Vector3(-0.13f, 0.12f, 0f);
        }
        if (legRight != null)
        {
            legRight.localPosition = new Vector3(0.13f, 0.12f, 0f);
        }
    }

    /// <summary>
    /// 先让客人开口，再谈需求。一见面就写「缺少屏风」等于把人当成提示牌，
    /// 而这一句招呼是玩家判断"来的是文人还是侠客"最自然的入口。
    /// </summary>
    private void ShowGreeting()
    {
        greetingUntil = Time.time + GreetingSeconds;

        if (bubble == null)
        {
            return;
        }

        string typeId = Data != null ? Data.guestTypeId : null;
        bubble.SetContent(BubbleHeadline(), InnDialogue.Greeting(typeId), BubbleGreetingColor);
    }

    private void UpdateWaiting()
    {
        remainingPatience -= Time.deltaTime;
        UpdateSeatedPose();

        Vector3 pos = waitPosition;
        pos.y = Mathf.Sin((Time.time + bobSeed) * 2f) * 0.04f;
        transform.position = pos;

        if (Time.time >= nextCheckTime)
        {
            nextCheckTime = Time.time + CheckInterval;

            // 这里用只读的 IsSatisfied 而不是 TryServeGuest：判定成立后要先进 Ready，
            // 让跑堂把"接人"这个动作演出来。真正占铺位/结算仍然只有 TryServeGuest 一个入口。
            if (director != null && director.IsSatisfied(Data))
            {
                EnterReady();
                return;
            }

            RefreshBubble();
        }

        if (remainingPatience <= 0f)
        {
            Leave();
        }
    }

    /// <summary>
    /// 需求满足，等接待。没有跑堂在岗就当场自助入住 —— 这是 v0.2 的原行为，
    /// 保证「忘记雇人」不会让整局卡死。
    /// </summary>
    private void EnterReady()
    {
        state = State.Ready;
        readySince = Time.time;
        stateElapsed = 0f;
        seated = false;
        nextCheckTime = 0f;

        if (bubble != null)
        {
            bubble.SetContent(BubbleHeadline(), "等着呢，小二引路", BubbleOkColor);
        }

        if (!InnWaiter.HasOnDuty)
        {
            ServeNow(InnServeSource.Self);
        }
    }

    private void UpdateReady()
    {
        // Ready 期间耐心照常消耗：跑堂跑不过来时客人照样会走，
        // 「雇了人但布局堵死了路」才有代价。不扣的话雇跑堂就是纯白赚。
        remainingPatience -= Time.deltaTime;
        UpdateSeatedPose();

        Vector3 pos = waitPosition;
        pos.y = Mathf.Sin((Time.time + bobSeed) * 2f) * 0.04f;
        transform.position = pos;

        HandleReadyClick();

        if (state != State.Ready)
        {
            return;   // 刚被点掉了
        }

        if (Time.time >= nextCheckTime)
        {
            nextCheckTime = Time.time + CheckInterval;

            // 布置被玩家撤了（把屏风拖走），或者床位被别人先占了 → 退回等待，气泡重新变红
            if (director != null && !director.IsSatisfied(Data))
            {
                state = State.Waiting;
                stateElapsed = 0f;
                seated = false;
                RefreshBubble();
                return;
            }
        }

        // 兜底：跑堂被堵在路上一动不动，不能让客人陪着一起枯等
        float grace = director != null && director.Config != null
            ? Mathf.Max(1f, director.Config.waiterGraceSeconds)
            : 6f;

        if (Time.time - readySince >= grace)
        {
            ServeNow(InnServeSource.Self);
            return;
        }

        if (remainingPatience <= 0f)
        {
            // 需求其实已经满足，只是没人来接：不能按「缺家具」归因，
            // 否则日结里会出现「文人：缺少屏风」而玩家明明摆全了
            Leave("等着没人接");
        }
    }

    /// <summary>
    /// 玩家直接点客人 = 手动回退。不雇跑堂的人也可以靠这个把客人接进去，
    /// 只是要自己盯一下谁在等。
    /// </summary>
    private void HandleReadyClick()
    {
        if (!Input.GetMouseButtonDown(0) || !GameInputGate.AllowsWorldInput)
        {
            return;
        }

        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
        {
            return;
        }

        Camera cam = Camera.main;
        if (cam == null)
        {
            return;
        }

        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        // 客人放在 Ignore Raycast 层，必须显式指定 mask，否则这条射线什么也打不中
        if (!Physics.Raycast(ray, out RaycastHit hit, 200f, GuestClickMask, QueryTriggerInteraction.Ignore))
        {
            return;
        }

        Transform hitTransform = hit.collider != null ? hit.collider.transform : null;
        if (hitTransform == null || (hitTransform != transform && !hitTransform.IsChildOf(transform)))
        {
            return;   // 点到的是另一位客人或跑堂
        }

        ServeNow(InnServeSource.Player);
    }

    /// <summary>
    /// 真正入住。跑堂、玩家点击、无跑堂兜底三条路都走这里，
    /// 抢铺位失败（被别人先占）就退回 Waiting，绝不卡在 Ready。
    /// </summary>
    private void ServeNow(InnServeSource source)
    {
        if (director != null && director.TryServeGuest(this, source, out _))
        {
            return;   // 成功时 TryServeGuest 会回调 MarkServed 收尾，这里不用再写一遍
        }

        state = State.Waiting;
        stateElapsed = 0f;
        seated = false;
        nextCheckTime = 0f;
        RefreshBubble();
    }

    /// <summary>
    /// 被接待成功（由 InnDirector.TryServeGuest 回调）。
    ///
    /// **这个回调不能省**：跑堂是「外部」把客人接进去的，客人的状态机自己不知道，
    /// 不通知的话它下一帧还会判定 `IsSatisfied` 成立、继续等 —— 然后超时兜底时**再收一次钱**。
    /// 三条路径（跑堂 / 玩家点击 / 兜底自助）都汇到这里，所以收尾只会发生一次。
    ///
    /// v1.1 方向九：结算照旧立刻完成，之后**先走进屋**（点到座位 / 回房到床边），
    /// 走到了再演吃饭；没 NavMesh、没落脚点或走不到就留在原地开吃，和旧行为一致。
    /// </summary>
    /// <param name="gotMeal">这位客人有没有点上菜（决定了去座位还是回房）。</param>
    public void MarkServed(int income, bool gotMeal = false)
    {
        if (IsServed)
        {
            return;
        }

        ServedIncome = income;
        if (bubble != null)
        {
            bubble.SetContent(BubbleHeadline(), $"入住 +{income}", BubbleOkColor);
        }

        // 先告诉导演"这位结束了"，再演进屋/吃饭：结算不等动画，日结也不会被拖住
        NotifyFinished();

        // 走到座位 / 床边。落脚点由导演给（座位先占先得、房间是接待时分的）；
        // 拿不到或起不了步就把预留的座位还回去，就地开吃
        indoorSpot = default;
        insideHouse = false;
        if (director != null
            && InnNavMesh.IsReady
            && director.TryPickIndoorSpot(this, gotMeal, out InnIndoorSpot spot)
            && TryStartEntering(spot))
        {
            return;
        }

        if (director != null)
        {
            director.ReleaseIndoorSpot(this);
        }

        BeginEating(false);
    }

    /// <summary>
    /// 起步进屋：在当前位置建 / 启用 NavMeshAgent 并设目的地。
    /// 返回 false 表示起不了步（当前位置不在 NavMesh 附近），调用方退回原地开吃。
    /// </summary>
    private bool TryStartEntering(InnIndoorSpot spot)
    {
        if (!spot.IsValid || !InnNavMesh.IsReady)
        {
            return false;
        }

        // Phase 4：落脚点在二楼（客房床边）→ 先去大堂楼梯口；先确认楼梯点在再去动 agent
        bool viaStairs = spot.IsUpstairs;
        Vector3 destination;
        if (viaStairs)
        {
            if (director == null
                || !director.TryGetStairWorldPosition(InnZoneId.Hall, out destination))
            {
                return false;
            }
        }
        else
        {
            destination = new Vector3(spot.x, transform.position.y, spot.z);
        }

        // 等待位带 ±0.45 格抖动，可能落在 NavMesh 边上：先吸到最近的可走点再启用 agent，
        // 否则 Unity 会刷 "Failed to create agent because it is not close enough to the NavMesh"
        if (!EnsureAgentAt(transform.position))
        {
            return false;
        }

        agent.isStopped = false;
        agent.SetDestination(destination);

        indoorSpot = spot;
        enterViaStairs = viaStairs;
        enterPhase = 0;
        enterElapsed = 0f;
        enterNoMoveSeconds = 0f;
        enterCheckTimer = InnGuestIndoorRules.ProgressCheckSeconds;
        enterLastPos = transform.position;
        state = State.Entering;
        stateElapsed = 0f;
        lastStepCount = 0;
        seated = false;
        return true;
    }

    /// <summary>
    /// 楼梯口上二楼（Phase 4）：关掉 agent，把位置挪到二楼到达点，换区并重设到床边的目标。
    /// 返回 false 表示二楼走不了（没烘二楼 NavMesh / 采样失败），调用方退化处理。
    /// </summary>
    private bool ClimbStairsToSecondFloor()
    {
        if (director == null
            || !director.TryGetStairWorldPosition(InnZoneId.SecondFloor, out Vector3 arrival))
        {
            return false;
        }

        StopAgent();
        transform.position = arrival;
        zone = (int)InnZoneId.SecondFloor;
        RefreshZoneVisibility(true);

        if (!InnNavMesh.IsSecondFloorReady || !indoorSpot.IsValid || !EnsureAgentAt(arrival))
        {
            return false;
        }

        agent.isStopped = false;
        agent.SetDestination(new Vector3(indoorSpot.x, arrival.y, indoorSpot.z));
        return true;
    }

    /// <summary>
    /// 二楼没烘 NavMesh 时的退化：直接落到床边落脚点（随后 settle 从落脚点挪上床）。
    /// 只允许已经换到二楼时调用，否则会把客人拽到一楼同格坐标上。
    /// </summary>
    private bool WarpToBedspotDirect()
    {
        if (!indoorSpot.IsValid || zone != (int)InnZoneId.SecondFloor)
        {
            return false;
        }

        transform.position = new Vector3(indoorSpot.x, transform.position.y, indoorSpot.z);
        return true;
    }

    /// <summary>
    /// 在当前位置附近建 / 启用 NavMeshAgent：先采样把位置吸到可走面，再建 agent；
    /// 采样失败返回 false（调用方退回原地表现，不硬加 agent 免得 Unity 刷警告）。
    /// </summary>
    private bool EnsureAgentAt(Vector3 position)
    {
        if (!NavMesh.SamplePosition(position, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
        {
            return false;
        }

        transform.position = hit.position;

        if (agent == null)
        {
            agent = gameObject.AddComponent<NavMeshAgent>();
            agent.radius = 0.26f;
            agent.height = 1.55f;
            agent.baseOffset = 0f;
            agent.speed = InnGuestIndoorRules.WalkSpeed;
            agent.acceleration = 12f;
            agent.angularSpeed = 720f;
            agent.stoppingDistance = InnGuestIndoorRules.StoppingDistance;
            agent.autoBraking = true;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
        }
        else
        {
            agent.enabled = true;
        }

        if (!agent.isOnNavMesh)
        {
            agent.Warp(hit.position);
        }

        return true;
    }

    private void UpdateEntering()
    {
        float dt = Time.deltaTime;
        enterElapsed += dt;
        stateElapsed += dt;
        ApplyPose(InnGuestPose.Walk, stateElapsed);
        PlayFootsteps();

        // 朝向交给 NavMeshAgent（updateRotation 默认开），这里只按节拍看有没有在挪
        enterCheckTimer -= dt;
        if (enterCheckTimer <= 0f)
        {
            enterCheckTimer = InnGuestIndoorRules.ProgressCheckSeconds;
            Vector3 delta = transform.position - enterLastPos;
            enterLastPos = transform.position;
            if (InnGuestIndoorRules.CountsAsMove(delta.x, delta.z))
            {
                enterNoMoveSeconds = 0f;
            }
            else
            {
                enterNoMoveSeconds += InnGuestIndoorRules.ProgressCheckSeconds;
            }
        }

        if (!enterViaStairs)
        {
            if (AgentArrived(enterElapsed))
            {
                BeginEating(true);
                return;
            }
        }
        else if (enterPhase == 0)
        {
            // Phase 4：大堂这一段走的是「到楼梯口」；到了就传送到二楼接着走向床边
            if (AgentArrived(enterElapsed))
            {
                if (ClimbStairsToSecondFloor())
                {
                    enterPhase = 1;
                    enterElapsed = 0f;
                    enterNoMoveSeconds = 0f;
                    enterCheckTimer = InnGuestIndoorRules.ProgressCheckSeconds;
                    enterLastPos = transform.position;
                    lastStepCount = 0;
                    return;
                }

                // 二楼走不了：退化为直接落到床边开演；落不了就按「走不到」原地开吃
                if (WarpToBedspotDirect())
                {
                    BeginEating(true);
                }
                else
                {
                    GiveUpIndoorWalk();
                    BeginEating(false);
                }

                return;
            }
        }
        else if (AgentArrived(enterElapsed))
        {
            BeginEating(true);
            return;
        }

        // 没路径 / 路径作废 / 卡住 / 超时：走不到就留在原地开吃，并归还占着的座位
        if (AgentUnavailable() || InnGuestIndoorRules.ShouldGiveUp(enterElapsed, enterNoMoveSeconds))
        {
            GiveUpIndoorWalk();
            BeginEating(false);
        }
    }

    /// <summary>走不到座位 / 床边：把占着的座位还回去，落脚点作废（之后按原地开吃处理）。</summary>
    private void GiveUpIndoorWalk()
    {
        indoorSpot = default;
        insideHouse = false;
        if (director != null)
        {
            director.ReleaseIndoorSpot(this);
        }
    }

    /// <summary>真的到了：没路径 / 路径作废 / 刚起步不算到（交给 <see cref="AgentUnavailable"/> 判放弃）。</summary>
    private bool AgentArrived(float elapsed)
    {
        // 刚 SetDestination 的头几帧 pathPending / remainingDistance 还不稳，
        // 不挡一下会把「还没开始走」误判成「已经到了」，客人就在门口开吃了
        if (elapsed < 0.1f)
        {
            return false;
        }

        if (agent == null || !agent.enabled || !agent.isOnNavMesh || agent.pathPending)
        {
            return false;
        }

        if (!agent.hasPath)
        {
            return false;
        }

        return InnGuestIndoorRules.Arrived(agent.remainingDistance, agent.stoppingDistance);
    }

    /// <summary>寻路不可用（没 agent / 不在 NavMesh 上 / 路径作废）：不该无限等，直接放弃。</summary>
    private bool AgentUnavailable()
    {
        if (enterElapsed < 0.1f && leavePhase == 0)
        {
            return false;   // 同 AgentArrived：起步头几帧不判
        }

        if (agent == null || !agent.enabled || !agent.isOnNavMesh)
        {
            return true;
        }

        return !agent.pathPending && !agent.hasPath;
    }

    /// <summary>
    /// 到位后开吃（或躺下）：v1.1 方向九第二段起，真走到了落脚点就先挪上家具
    /// （椅子坐下、床躺下，0.25 秒过渡）再演；就地开吃的保持旧行为。
    /// </summary>
    private void BeginEating(bool arrivedAtSpot)
    {
        StopAgent();
        state = State.Eating;
        stateElapsed = 0f;
        settlingIndoor = false;

        if (arrivedAtSpot && indoorSpot.IsValid)
        {
            settlingIndoor = true;
            settleElapsed = 0f;
            settleFrom = transform.position;
            settleTo = new Vector3(indoorSpot.anchorX, transform.position.y, indoorSpot.anchorZ);
            settleFromRot = transform.rotation;
            settleToRot = indoorSpot.HasFacing
                ? Quaternion.LookRotation(new Vector3(indoorSpot.faceX, 0f, indoorSpot.faceZ), Vector3.up)
                : settleFromRot;
            eatPose = InnGuestIndoorRules.ArrivalPose(indoorSpot);
            insideHouse = true;
            InnAudio.Play(InnSfx.Sit);
        }
        else
        {
            eatPose = InnGuestPose.Eat;
        }

        ApplyPose(eatPose, 0f);
        InnAudio.Play(InnSfx.Eat);
    }

    private void UpdateEating()
    {
        float dt = Time.deltaTime;
        stateElapsed += dt;

        if (settlingIndoor)
        {
            settleElapsed += dt;
            float k = Mathf.Clamp01(settleElapsed / InnGuestIndoorRules.SettleSeconds);
            float eased = k * k * (3f - 2f * k);
            transform.position = Vector3.Lerp(settleFrom, settleTo, eased);
            transform.rotation = Quaternion.Slerp(settleFromRot, settleToRot, eased);
            if (k >= 1f)
            {
                settlingIndoor = false;
            }
        }

        ApplyPose(eatPose, stateElapsed);

        // 结算早在 MarkServed 就完成了；这段只是让玩家看见"吃上了"，不推迟收钱
        if (stateElapsed >= InnGuestMotion.EatSeconds)
        {
            if (insideHouse)
            {
                // Phase 4：在座位吃完 → 起身走楼梯上二楼回房躺下，再下楼离店；
                // 已经在床边躺完的、没分到房的不再转场
                if (TryHeadToRoomAfterMeal())
                {
                    return;
                }

                BeginLeaving();
            }
            else
            {
                BeginFinish(new Color(0.42f, 0.92f, 0.48f), 1.2f, 1.4f);
            }
        }
    }

    /// <summary>
    /// 吃完饭从大堂座位起身去二楼客房（Phase 4）。只有「这次是坐在大堂座位上吃」才转场；
    /// 已经在床边躺完的不再回房；没分到房 / 找不到床边 → false，调用方照旧走回门口。
    /// </summary>
    private bool TryHeadToRoomAfterMeal()
    {
        if (director == null || indoorSpot.kind != InnIndoorSpotKind.DiningSeat)
        {
            return false;
        }

        // 先把座位还回去：人都起身了，后来的客人该能坐
        director.ReleaseSeatOnly(this);

        if (!director.TryPickIndoorSpot(this, false, out InnIndoorSpot bedSpot)
            || bedSpot.kind != InnIndoorSpotKind.Bedside)
        {
            return false;
        }

        return TryStartEntering(bedSpot);
    }

    // ── v1.1 方向九第二段：离场走回门口 ──────────────────

    /// <summary>吃完从家具上下来，沿 NavMesh 走回门口再收尾；走不了就退回旧的原地收尾。</summary>
    private void BeginLeaving()
    {
        GridSystem grid = director != null ? director.Grid : null;
        if (!InnNavMesh.IsReady || grid == null || !indoorSpot.IsValid)
        {
            BeginFinish(new Color(0.42f, 0.92f, 0.48f), 1.2f, 1.4f);
            return;
        }

        state = State.Leaving;
        stateElapsed = 0f;
        leavePhase = 0;
        leaveSettleElapsed = 0f;
        leaveSettleFrom = transform.position;
        leaveSettleTo = new Vector3(indoorSpot.x, transform.position.y, indoorSpot.z);
        ApplyPose(InnGuestPose.Stand, 0f);
    }

    private void UpdateLeaving()
    {
        float dt = Time.deltaTime;
        stateElapsed += dt;

        if (leavePhase == 0)
        {
            // 先从椅子 / 床上下来回到落脚点（家具格被 NavMeshObstacle 挖空，不能在障碍里启 agent）
            leaveSettleElapsed += dt;
            float k = Mathf.Clamp01(leaveSettleElapsed / InnGuestIndoorRules.SettleSeconds);
            transform.position = Vector3.Lerp(leaveSettleFrom, leaveSettleTo, k);
            ApplyPose(InnGuestPose.Walk, stateElapsed);
            if (k >= 1f)
            {
                transform.position = leaveSettleTo;
                if (!StartExitWalk())
                {
                    BeginFinish(new Color(0.42f, 0.92f, 0.48f), 1.2f, 1.4f);
                }
            }

            return;
        }

        ApplyPose(InnGuestPose.Walk, stateElapsed);
        PlayFootsteps();

        leaveCheckTimer -= dt;
        if (leaveCheckTimer <= 0f)
        {
            leaveCheckTimer = InnGuestIndoorRules.ProgressCheckSeconds;
            Vector3 delta = transform.position - leaveLastPos;
            leaveLastPos = transform.position;
            if (InnGuestIndoorRules.CountsAsMove(delta.x, delta.z))
            {
                leaveNoMoveSeconds = 0f;
            }
            else
            {
                leaveNoMoveSeconds += InnGuestIndoorRules.ProgressCheckSeconds;
            }
        }

        if (leavePhase == 1)
        {
            // Phase 4：在二楼走到楼梯口 → 传送到大堂楼梯口 → 接着走回门口
            if (AgentArrived(leaveElapsed)
                || AgentUnavailable()
                || InnGuestIndoorRules.ShouldGiveUp(leaveElapsed, leaveNoMoveSeconds))
            {
                if (!DescendStairsToHall())
                {
                    BeginFinish(new Color(0.42f, 0.92f, 0.48f), 0.1f, 0.6f);
                }
            }

            return;
        }

        if (AgentArrived(leaveElapsed)
            || AgentUnavailable()
            || InnGuestIndoorRules.ShouldGiveUp(leaveElapsed, leaveNoMoveSeconds))
        {
            BeginFinish(new Color(0.42f, 0.92f, 0.48f), 0.1f, 0.6f);
        }
    }

    /// <summary>从落脚点起步走向门口（在二楼则先走向二楼楼梯口）。返回 false 表示走不了（退回原地收尾）。</summary>
    private bool StartExitWalk()
    {
        GridSystem grid = director != null ? director.Grid : null;
        if (grid == null || !InnNavMesh.IsReady)
        {
            return false;
        }

        if (zone == (int)InnZoneId.SecondFloor)
        {
            if (InnNavMesh.IsSecondFloorReady
                && director.TryGetStairWorldPosition(InnZoneId.SecondFloor, out Vector3 upstairsStair)
                && EnsureAgentAt(transform.position))
            {
                agent.isStopped = false;
                agent.SetDestination(upstairsStair);
                enterExitTimerReset();
                leavePhase = 1;
                return true;
            }

            // 二楼没烘 NavMesh / 采样失败：直接落到大堂楼梯口再走回门口
            if (!director.TryGetStairWorldPosition(InnZoneId.Hall, out Vector3 hallStair))
            {
                return false;
            }

            StopAgent();
            transform.position = hallStair;
            zone = (int)InnZoneId.Hall;
            RefreshZoneVisibility(true);
        }

        return StartExitWalkInHall(grid);
    }

    /// <summary>大堂里从当前位置走回门口。成功返回 true 并进入 leavePhase = 2。</summary>
    private bool StartExitWalkInHall(GridSystem grid)
    {
        if (grid == null || !InnNavMesh.IsReady)
        {
            return false;
        }

        Vector3 entry = grid.EntryWorldPosition;
        InnGuestIndoorRules.DoorPoint(entry.x, entry.z, grid.cellSize, out float doorX, out float doorZ);
        if (!NavMesh.SamplePosition(
                new Vector3(doorX, transform.position.y, doorZ),
                out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
        {
            return false;
        }

        if (!EnsureAgentAt(transform.position))
        {
            return false;
        }

        agent.isStopped = false;
        agent.SetDestination(hit.position);

        enterExitTimerReset();
        leavePhase = 2;
        return true;
    }

    /// <summary>
    /// 从二楼楼梯口传送到大堂楼梯口，接上走回门口的寻路（Phase 4）。
    /// 返回 false 表示传送后走不了（调用方直接收尾）。
    /// </summary>
    private bool DescendStairsToHall()
    {
        if (director == null || !director.TryGetStairWorldPosition(InnZoneId.Hall, out Vector3 hallStair))
        {
            return false;
        }

        StopAgent();
        transform.position = hallStair;
        zone = (int)InnZoneId.Hall;
        RefreshZoneVisibility(true);

        GridSystem grid = director.Grid;
        if (grid == null || !InnNavMesh.IsReady)
        {
            return false;
        }

        Vector3 entry = grid.EntryWorldPosition;
        InnGuestIndoorRules.DoorPoint(entry.x, entry.z, grid.cellSize, out float doorX, out float doorZ);
        if (!NavMesh.SamplePosition(
                new Vector3(doorX, hallStair.y, doorZ),
                out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
        {
            return false;
        }

        if (!EnsureAgentAt(hallStair))
        {
            return false;
        }

        agent.isStopped = false;
        agent.SetDestination(hit.position);

        enterExitTimerReset();
        leavePhase = 2;
        return true;
    }

    /// <summary>离场/进屋走路的进度检测计时器归零（每换一段路都重新算，别被上一段的卡住计时拖累）。</summary>
    private void enterExitTimerReset()
    {
        leaveElapsed = 0f;
        leaveNoMoveSeconds = 0f;
        leaveCheckTimer = InnGuestIndoorRules.ProgressCheckSeconds;
        leaveLastPos = transform.position;
        lastStepCount = 0;
        stateElapsed = 0f;
    }

    /// <summary>关掉寻路组件：停住、清路径、禁用。等待 / 吃饭 / 离场 / 回收都靠它让出手动站位。</summary>
    private void StopAgent()
    {
        if (agent == null)
        {
            return;
        }

        if (agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }

        agent.enabled = false;
    }

    private void UpdateFinishing()
    {
        stateElapsed += Time.deltaTime;
        ApplyPose(InnGuestPose.Leave, stateElapsed);

        finishElapsed += Time.deltaTime;
        float k = Mathf.Clamp01(finishElapsed / Mathf.Max(0.01f, finishDuration));
        transform.position = finishStart + Vector3.up * (finishRise * k);
        transform.localScale = Vector3.one * Mathf.Lerp(0.25f, 1f, 1f - k);

        if (finishElapsed >= finishDuration)
        {
            Recycle();
        }
    }

    /// <param name="reasonOverride">非空时用它作为流失原因（例如「等着没人接」），不再反查布置。</param>
    private void Leave(string reasonOverride = null)
    {
        string reason = !string.IsNullOrEmpty(reasonOverride)
            ? reasonOverride
            : (director != null ? director.DescribeMissing(Data) : "需求未满足");
        bool bedFull = reason == InnDirector.BedFullReason;

        if (director != null)
        {
            director.OnGuestLeft(this, reason);
        }

        InnAudio.Play(InnSfx.Bad);

        if (bubble != null)
        {
            // 抱怨台词按「客型 + 是不是没床」挑，同一处失败也有四五种说法才会被读完；
            // 落不到池子时（新加客型还没写台词）退回 GuestData.complaintLine，再退回原因本身
            string line = InnDialogue.Complaint(
                Data != null ? Data.guestTypeId : null,
                bedFull,
                Data != null ? Data.complaintLine : null);
            bubble.ShowComplaint(line, BubbleMissingColor);
        }

        // 离场动画拉到 1.8s：0.7s 的上升+缩小里，玩家根本读不完一句抱怨
        BeginFinish(new Color(0.42f, 0.42f, 0.42f), -0.3f, 1.8f);
    }

    /// <summary>
    /// 把「这位客人还缺什么」写到头顶气泡上。判定走 InnDirector.DescribeMissing（唯一真源），
    /// 本方法只负责挑文案和上色，不自己判断布置。
    /// </summary>
    private void RefreshBubble()
    {
        if (bubble == null || Data == null)
        {
            return;
        }

        // 招呼还没说完就别抢话：这里盖掉会把「客人开口」这一层完全抹掉，等于白做
        if (Time.time < greetingUntil)
        {
            return;
        }

        if (director == null)
        {
            string hint = string.IsNullOrEmpty(Data.requirementHint) ? "需求未满足" : Data.requirementHint;
            bubble.SetContent(BubbleHeadline(), hint, BubbleMissingColor);
            return;
        }

        string missing = director.DescribeMissing(Data);

        Color color;
        if (missing == NeedMatcher.SatisfiedText)
        {
            color = BubbleOkColor;
        }
        else if (missing == InnDirector.BedFullReason)
        {
            // 布置已经够了，卡在床位：必须和「缺家具」分开色，
            // 否则玩家会以为还得再买个屏风，实际该做的是加床。
            color = BubbleBedFullColor;
        }
        else
        {
            color = BubbleMissingColor;
        }

        bubble.SetContent(BubbleHeadline(), missing, color);
    }

    /// <summary>「文人 · 正派」；无门无派就不加后缀。</summary>
    private string BubbleHeadline()
    {
        if (Data == null)
        {
            return string.Empty;
        }

        return GuestFactionInfo.HasFaction(Data.faction)
            ? $"{Data.displayName} · {GuestFactionInfo.DisplayName(Data.faction)}"
            : Data.displayName;
    }

    /// <summary>建头顶气泡；多人同时排队时用不同高度错开，否则在门口叠成一坨。</summary>
    private void BuildBubble()
    {
        float height = 1.55f + NextBubbleSlot() * 0.42f;

        if (bubble == null)
        {
            bubble = GuestBubble.Create(transform, height);
        }
        else
        {
            // 池化复用：气泡跟客人一起还回来，重新挂到新位置上，不重建 UGUI 节点
            bubble.Rebind(transform, height);
        }

        GuestFaction f = Data != null ? Data.faction : GuestFaction.None;
        GuestFactionInfo.ColorOf(f, out float r, out float g, out float b);
        bubble.SetHeadlineColor(new Color(r, g, b));
    }

    /// <summary>同屏三位一轮，轮流抬高气泡。</summary>
    private static int NextBubbleSlot()
    {
        int slot = bubbleSlotCursor % 3;
        bubbleSlotCursor = slot + 1;   // 不直接自增，避免 int 溢出后取模变负数
        return slot;
    }

    /// <summary>
    /// 离场表现结束：还给对象池，不再 Destroy。
    /// 必须先把「这一位结束了」通知出去，否则导演的 activeGuests 会一直挂着一个不动的引用。
    /// </summary>
    private void Recycle()
    {
        if (recycled)
        {
            return;
        }

        recycled = true;
        NotifyFinished();
        StopAgent();
        if (director != null)
        {
            director.ReleaseIndoorSpot(this);   // 座位 / 房间落脚点随客人一起归还
        }
        InnWaiter.ForgetGuest(this);   // 别让复用的对象继承上一位的封锁冷却

        if (bubble != null)
        {
            bubble.SetVisible(false);
        }

        state = State.Finishing;   // 归还到下一帧 SetActive(false) 之间，别让 Update 再推进状态机
        InnGuestPool.Return(this);
    }

    /// <summary>重开一局/清场：不等离场动画，立刻归还对象池。</summary>
    public void RecycleNow()
    {
        Recycle();
    }

    /// <summary>调试或打烊：直接离场，不产生任何惩罚。</summary>
    public void ForceDismiss()
    {
        if (state == State.Finishing)
        {
            return;
        }

        BeginFinish(new Color(0.42f, 0.42f, 0.42f), -0.3f, 0.35f);
    }

    private void BeginFinish(Color color, float rise, float duration)
    {
        if (state == State.Finishing)
        {
            return;
        }

        StopAgent();   // 还在进屋路上就被打烊 / 调试清场：先停住，别让 agent 拖着走
        state = State.Finishing;
        stateElapsed = 0f;
        finishElapsed = 0f;
        finishDuration = duration;
        finishRise = rise;
        finishStart = transform.position;
        SetBodyColor(color);
        NotifyFinished();
    }

    /// <summary>立刻告知导演"这位客人结束了"，避免日结等一段离场动画。</summary>
    private void NotifyFinished()
    {
        if (notified)
        {
            return;
        }

        notified = true;
        if (director != null)
        {
            director.NotifyGuestFinished(this);
        }
    }

    private void OnDestroy()
    {
        // 兜底：被外部销毁时也要从导演的活跃列表里摘掉
        if (director != null)
        {
            director.NotifyGuestFinished(this);
        }

        // 气泡是独立根对象，不会随客人一起销毁
        if (bubble != null)
        {
            bubble.Dispose();
            bubble = null;
        }
    }

    /// <summary>
    /// 跨区显隐（Phase 4）：只显示「当前查看分区」里的客人，连带气泡一起藏；
    /// 客人上了二楼而玩家还在一楼时，不能让他悬在楼板上方。两帧之间状态没变就直接返回。
    /// </summary>
    private void RefreshZoneVisibility(bool force = false)
    {
        int viewed = InnZoneManager.Instance != null
            ? (int)InnZoneManager.Instance.CurrentZoneId
            : (int)InnZoneId.Hall;

        if (!force && viewed == shownViewedZone && zone == shownZone)
        {
            return;
        }

        shownViewedZone = viewed;
        shownZone = zone;
        bool visible = zone == viewed;

        if (renderers != null)
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    renderers[i].enabled = visible;
                }
            }
        }

        if (colliders != null)
        {
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null)
                {
                    colliders[i].enabled = visible;
                }
            }
        }

        if (bubble != null)
        {
            bubble.SetZoneHidden(!visible);
        }
    }

    /// <summary>运行时拼一个占位小人（胶囊身体 + 球形头），颜色按需求标签区分。</summary>
    private void BuildVisual()
    {
        // 放到 Ignore Raycast 层：家具层掩码为 Default，客人不能挡住选家具的射线
        const int ignoreRaycastLayer = 2;
        gameObject.layer = ignoreRaycastLayer;

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "Body";
        body.layer = ignoreRaycastLayer;
        body.transform.SetParent(transform, false);
        body.transform.localScale = new Vector3(0.34f, 0.44f, 0.34f);
        body.transform.localPosition = new Vector3(0f, 0.46f, 0f);

        GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        head.name = "Head";
        head.layer = ignoreRaycastLayer;
        head.transform.SetParent(transform, false);
        head.transform.localScale = Vector3.one * 0.32f;
        head.transform.localPosition = new Vector3(0f, 1.0f, 0f);

        // 四肢是第 22 周的动作载体。仍是无 Animator/无资源文件的占位几何：
        //  rotations 由 InnGuestMotion 的纯函数给，换真模型只要把这几个引用改挂到骨骼上。
        armLeft = CreateLimb("ArmL", ignoreRaycastLayer, -0.29f, 0.56f);
        armRight = CreateLimb("ArmR", ignoreRaycastLayer, 0.29f, 0.56f);
        legLeft = CreateLimb("LegL", ignoreRaycastLayer, -0.13f, 0.12f);
        legRight = CreateLimb("LegR", ignoreRaycastLayer, 0.13f, 0.12f);
        bodyTransform = body.transform;
        headTransform = head.transform;

        renderers = new Renderer[]
        {
            body.GetComponent<Renderer>(), head.GetComponent<Renderer>(),
            armLeft.GetComponent<Renderer>(), armRight.GetComponent<Renderer>(),
            legLeft.GetComponent<Renderer>(), legRight.GetComponent<Renderer>()
        };
        propertyBlock = new MaterialPropertyBlock();
        colliders = new Collider[]
        {
            body.GetComponent<Collider>(), head.GetComponent<Collider>()
        };
        SetBodyColor(StateColor(Data));
    }

    private Transform CreateLimb(string name, int layer, float x, float y)
    {
        GameObject limb = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        limb.name = name;
        limb.layer = layer;
        limb.transform.SetParent(transform, false);
        limb.transform.localScale = new Vector3(0.09f, 0.16f, 0.09f);
        limb.transform.localPosition = new Vector3(x, y, 0f);
        Collider col = limb.GetComponent<Collider>();
        if (col != null)
        {
            Destroy(col);   // 纯表现，不能挡住点客人/点家具的射线
        }

        return limb.transform;
    }

    private void SetBodyColor(Color color)
    {
        if (renderers == null)
        {
            return;
        }

        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null)
            {
                continue;
            }

            renderers[i].GetPropertyBlock(propertyBlock);
            propertyBlock.SetColor(ColorId, color);
            propertyBlock.SetColor(BaseColorId, color);   // 兼容 URP/Lit
            renderers[i].SetPropertyBlock(propertyBlock);
        }
    }

    /// <summary>按想要的房间标签上色：通衢=浅蓝，静修=青绿，兵器=砖红，雅室=淡金。</summary>
    private static Color StateColor(GuestData data)
    {
        if (data == null)
        {
            return Color.gray;
        }

        switch (data.desiredRoomTag)
        {
            case RoomTag.Quiet: return new Color(0.55f, 0.85f, 0.72f);
            case RoomTag.Weapon: return new Color(0.85f, 0.52f, 0.45f);
            case RoomTag.Elegant: return new Color(0.92f, 0.82f, 0.55f);
            default: return new Color(0.62f, 0.74f, 0.92f);
        }
    }
}
