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
    private Vector3 finishStart;
    private State state;
    private Renderer[] renderers;
    private MaterialPropertyBlock propertyBlock;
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
        state = State.Walking;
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
        }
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
            if (director != null && director.IsSatisfied(Data))
            {
                Serve();
                return;
            }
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

    private void Serve()
    {
        ServedIncome = director != null ? director.CalculateIncome(Data) : 0;
        if (director != null)
        {
            director.OnGuestServed(this, ServedIncome);
        }

        BeginFinish(new Color(0.42f, 0.92f, 0.48f), 1.2f, 0.9f);
    }

    private void Leave()
    {
        string reason = director != null ? director.DescribeMissing(Data) : "需求未满足";
        if (director != null)
        {
            director.OnGuestLeft(this, reason);
        }

        BeginFinish(new Color(0.42f, 0.42f, 0.42f), -0.3f, 0.7f);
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
