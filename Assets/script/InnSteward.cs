using UnityEngine;

/// <summary>
/// 掌柜（第 12 周，P 键雇/解雇，T 键开客房面板）。
///
/// **职责边界**：掌柜只管「分房」这一件事 ——
/// 有他在，客人按房间标签精挑（匹配才入住、且能收标签溢价）；
/// 没他，客人先到先得住，住得不合心意就掉满意度（但没有溢价）。
/// 判定、占房、结算全部在 <see cref="InnRoomLayout.Plan"/> + InnDirector 里，
/// 这里不判任何需求，避免又出现第二套口径（和 InnWaiter / InnCook 同一条原则）。
///
/// 自举（和 InnWaiter / InnCook / InnAudio 一致）：场景里不用手工挂对象。
/// </summary>
public class InnSteward : MonoBehaviour
{
    public static InnSteward Instance { get; private set; }

    /// <summary>有没有在岗的掌柜。分房与标签溢价都看它。</summary>
    public static bool HasSteward => Instance != null && Instance.onDuty;

    public static string StatusText => HasSteward ? "在岗" : "未雇";

    private bool onDuty;
    private bool initialized;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null)
        {
            return;
        }

        GameObject go = new GameObject("InnSteward");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<InnSteward>();
    }

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
    }

    private void Update()
    {
        EnsureInitialized();

        // T：客房面板（挂牌）。和 J 菜单一样：只在营业中（HUD 开着）响应
        if (Input.GetKeyDown(KeyCode.T))
        {
            UIManager ui = UIManager.Instance;
            if (ui != null && ui.IsOpen<HUDPanel>())
            {
                ToggleRoomPanel();
            }
        }

        if (!GameInputGate.AllowsWorldInput)
        {
            return;
        }

        // P：雇 / 解雇掌柜
        if (Input.GetKeyDown(KeyCode.P))
        {
            ToggleDuty();
        }
    }

    /// <summary>开局读配置决定掌柜是否已在岗。</summary>
    private void EnsureInitialized()
    {
        if (initialized)
        {
            return;
        }

        InnDirector director = InnDirector.Instance;
        if (director == null || director.Config == null)
        {
            return;   // 等 InnDirector 就绪
        }

        onDuty = director.Config.stewardOnDutyAtStart;
        initialized = true;
    }

    /// <summary>雇/解雇（P 键与客房面板的按钮共用这一个入口，免得两处各写一遍提示）。</summary>
    public static void ToggleDuty()
    {
        if (Instance == null)
        {
            return;
        }

        Instance.onDuty = !Instance.onDuty;
        UIToast.Show(Instance.onDuty
            ? "雇了掌柜：按房间标签精挑客人，标签房能收溢价"
            : "解雇了掌柜：客人先到先住，住得不合心意会掉满意度", 4.5f);
    }

    private static void ToggleRoomPanel()
    {
        UIManager ui = UIManager.Instance;
        if (ui == null)
        {
            return;
        }

        if (ui.IsOpen<RoomPanel>())
        {
            ui.Close("Room");
            return;
        }

        UIManager.ShowPanel<RoomPanel>();
    }

    /// <summary>重开一局：回到配置里的初始雇佣状态。</summary>
    public void ResetForNewSession()
    {
        initialized = false;
        onDuty = false;
        EnsureInitialized();
    }
}
