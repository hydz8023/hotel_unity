using UnityEngine;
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
        Eating,      // 第 22 周：结算完成后的一小段吃饭表现，不延长结算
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

    /// <summary>该客人的类型配置（纯数据）。</summary>
    public GuestData Data { get; private set; }

    /// <summary>已入住收钱时本次产生的收入，供日结/调试查看。</summary>
    public int ServedIncome { get; private set; }

    public bool IsWaiting => state == State.Waiting;

    /// <summary>需求已满足、正等着被领进屋。跑堂与玩家点击都只认这个状态。</summary>
    public bool IsReady => state == State.Ready;

    /// <summary>还在门口没走（等待中或等接待）。HUD 用它挑"该显示哪一位"。</summary>
    public bool IsAtDoor => state == State.Waiting || state == State.Ready;

    /// <summary>已经接待过了（吃饭或离场表现里）。接待入口必须先用它拦住重复结算。</summary>
    public bool IsServed => state == State.Eating || state == State.Finishing;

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
        state = State.Walking;
        stateElapsed = 0f;
        lastStepCount = 0;
        seated = false;

        // 门轴声跟着"谁进来了"走：玩家不用抬头看也知道又来一位客
        InnAudio.Play(InnSfx.Door);
    }

    private void Update()
    {
        if (Data == null)
        {
            return;
        }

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
            case State.Eating:
                UpdateEating();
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
        int steps = InnGuestMotion.StepCount(walkElapsed);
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

    private void UpdateEating()
    {
        stateElapsed += Time.deltaTime;
        ApplyPose(InnGuestPose.Eat, stateElapsed);

        // 结算早在 MarkServed 就完成了；这段只是让玩家看见"吃上了"，不推迟收钱
        if (stateElapsed >= InnGuestMotion.EatSeconds)
        {
            BeginFinish(new Color(0.42f, 0.92f, 0.48f), 1.2f, 1.4f);
        }
    }

    /// <summary>把纯函数姿态换算成四肢旋转与身体高度（占位几何，无 Animator/资源文件）。</summary>
    private void ApplyPose(InnGuestPose pose, float elapsed)
    {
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
        if (!Physics.Raycast(ray, out RaycastHit hit, 200f, GuestClickMask))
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
    /// </summary>
    public void MarkServed(int income)
    {
        if (state == State.Eating || state == State.Finishing)
        {
            return;
        }

        ServedIncome = income;
        if (bubble != null)
        {
            bubble.SetContent(BubbleHeadline(), $"入住 +{income}", BubbleOkColor);
        }

        // 先告诉导演"这位结束了"，再演 1 秒吃饭：结算不等动画，日结也不会被拖住
        NotifyFinished();
        state = State.Eating;
        stateElapsed = 0f;
        ApplyPose(InnGuestPose.Eat, 0f);
        InnAudio.Play(InnSfx.Eat);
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
