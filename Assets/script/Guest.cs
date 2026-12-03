using UnityEngine;

/// <summary>
/// 一位到店的客人：走到门口等待 → 耐心倒计时 → 需求满足则入住收钱 / 超时按失败策略离场。
/// 需求判定与结算全部委托 InnDirector（由它组装 PlacedFurnitureInfo 快照并调用 NeedMatcher），
/// 本组件只负责状态机与表现，不直接读写 PlayerWallet。
/// </summary>
public class Guest : MonoBehaviour
{
    private enum State
    {
        Walking,
        Waiting,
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

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private InnDirector director;
    private Vector3 spawnPosition;
    private Vector3 waitPosition;
    private float walkElapsed;
    private float walkDuration = 1.2f;
    private float remainingPatience;
    private float nextCheckTime;
    private float bobSeed;
    private float finishElapsed;
    private float finishDuration;
    private float finishRise;
    private float greetingUntil;
    private Vector3 finishStart;
    private State state;
    private Renderer[] renderers;
    private MaterialPropertyBlock propertyBlock;
    private GuestBubble bubble;
    private bool notified;

    /// <summary>该客人的类型配置（纯数据）。</summary>
    public GuestData Data { get; private set; }

    /// <summary>已入住收钱时本次产生的收入，供日结/调试查看。</summary>
    public int ServedIncome { get; private set; }

    public bool IsWaiting => state == State.Waiting;

    public float RemainingPatience => Mathf.Max(0f, remainingPatience);

    /// <summary>耐心剩余比例（0–1），HUD 耐心条使用。</summary>
    public float PatienceNormalized =>
        Data != null && Data.patienceSeconds > 0f
            ? Mathf.Clamp01(remainingPatience / Data.patienceSeconds)
            : 0f;

    /// <summary>由 InnDirector 生成时调用。</summary>
    public void Initialize(GuestData data, InnDirector owner, Vector3 from, Vector3 to)
    {
        Data = data;
        director = owner;
        spawnPosition = from;
        waitPosition = to;
        remainingPatience = data != null ? Mathf.Max(1f, data.patienceSeconds) : 10f;
        bobSeed = Random.Range(0f, Mathf.PI * 2f);
        transform.position = from;
        BuildVisual();
        BuildBubble();
        state = State.Walking;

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
            case State.Finishing:
                UpdateFinishing();
                break;
        }
    }

    private void UpdateWalking()
    {
        walkElapsed += Time.deltaTime;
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

        Vector3 pos = waitPosition;
        pos.y = Mathf.Sin((Time.time + bobSeed) * 2f) * 0.04f;
        transform.position = pos;

        if (Time.time >= nextCheckTime)
        {
            nextCheckTime = Time.time + CheckInterval;
            // 判定需求 + 抢铺位 + 结算收入一次完成：床位有限，不能"先看到再回头占"
            if (director != null && director.TryServeGuest(this, out int income))
            {
                ServedIncome = income;
                if (bubble != null)
                {
                    bubble.SetContent(BubbleHeadline(), $"入住 +{income}", BubbleOkColor);
                }

                BeginFinish(new Color(0.42f, 0.92f, 0.48f), 1.2f, 1.4f);
                return;
            }

            RefreshBubble();
        }

        if (remainingPatience <= 0f)
        {
            Leave();
        }
    }

    private void UpdateFinishing()
    {
        finishElapsed += Time.deltaTime;
        float k = Mathf.Clamp01(finishElapsed / Mathf.Max(0.01f, finishDuration));
        transform.position = finishStart + Vector3.up * (finishRise * k);
        transform.localScale = Vector3.one * Mathf.Lerp(0.25f, 1f, 1f - k);

        if (finishElapsed >= finishDuration)
        {
            Destroy(gameObject);
        }
    }

    private void Leave()
    {
        string reason = director != null ? director.DescribeMissing(Data) : "需求未满足";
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
        int slot = bubbleSlotCursor % 3;
        bubbleSlotCursor = slot + 1;   // 不直接自增，避免 int 溢出后取模变负数
        bubble = GuestBubble.Create(transform, 1.55f + slot * 0.42f);

        GuestFaction f = Data != null ? Data.faction : GuestFaction.None;
        GuestFactionInfo.ColorOf(f, out float r, out float g, out float b);
        bubble.SetHeadlineColor(new Color(r, g, b));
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

        renderers = new Renderer[] { body.GetComponent<Renderer>(), head.GetComponent<Renderer>() };
        propertyBlock = new MaterialPropertyBlock();
        SetBodyColor(StateColor(Data));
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

    /// <summary>按需求标签上色：通衢=浅蓝，静修=青绿，兵器=砖红。</summary>
    private static Color StateColor(GuestData data)
    {
        if (data == null)
        {
            return Color.gray;
        }

        switch (data.requiredTag)
        {
            case FurnitureTag.Quiet: return new Color(0.55f, 0.85f, 0.72f);
            case FurnitureTag.Weapon: return new Color(0.85f, 0.52f, 0.45f);
            default: return new Color(0.62f, 0.74f, 0.92f);
        }
    }
}
