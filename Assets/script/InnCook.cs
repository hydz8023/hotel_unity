using UnityEngine;

/// <summary>
/// 厨子（第 11 周）。
///
/// **职责边界**：厨子只管「厨房会不会自己转」——有他在，<see cref="InnKitchen"/> 每帧推进；
/// 没他，菜只能玩家按 K 手动做。点单、扣料、结算全部在 InnDirector 里，
/// 这里不判任何需求，避免又出现第二套口径。
///
/// 自举（和 InnWaiter / InnAudio / InnQuestBoard 一致）：场景里不用手工挂对象。
/// 第 11 周不做厨房动线（厨子不走路、不建模），等第 13 周升级时再补实体。
/// </summary>
public class InnCook : MonoBehaviour
{
    public static InnCook Instance { get; private set; }

    /// <summary>有没有在岗的厨子。InnDirector 用它决定厨房是否自动推进。</summary>
    public static bool HasCook => Instance != null && Instance.onDuty;

    public static string StatusText
    {
        get
        {
            if (Instance == null || !Instance.onDuty)
            {
                return "未雇（按 K 自己做菜）";
            }

            InnDirector director = InnDirector.Instance;
            return director != null ? director.Kitchen.Describe() : "在岗";
        }
    }

    private bool onDuty;
    private bool initialized;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null)
        {
            return;
        }

        GameObject go = new GameObject("InnCook");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<InnCook>();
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

        // J：今日菜单（配在售菜 + 采买食材）。面板开着时也能按 J 关掉 —— 此时玩法输入是关的。
        // 主界面还没点「开始经营」时不响应，免得菜单盖在主界面上
        if (Input.GetKeyDown(KeyCode.J))
        {
            UIManager ui = UIManager.Instance;
            if (ui != null && ui.IsOpen<HUDPanel>())
            {
                ToggleMenuPanel();
            }
        }

        if (!GameInputGate.AllowsWorldInput)
        {
            return;
        }

        // C：雇 / 解雇厨子。和 H 雇店小二对称
        if (Input.GetKeyDown(KeyCode.C))
        {
            ToggleDuty();
        }

        // K：玩家亲自下厨，队首立刻出锅
        if (Input.GetKeyDown(KeyCode.K))
        {
            InnDirector director = InnDirector.Instance;
            if (director == null)
            {
                return;
            }

            if (director.Kitchen.IsEmpty)
            {
                UIToast.ShowWarning("厨房没有待做的菜");
            }
            else
            {
                director.CookFrontManually();
            }
        }
    }

    /// <summary>
    /// 雇 / 解雇厨子（C 键与以后的面板按钮共用这一个入口，免得两处各写一遍提示）。
    /// 第 15 周：扣钱与「雇不起」的提示都在 <see cref="InnDirector.TryHire"/> 里。
    /// </summary>
    public static void ToggleDuty()
    {
        if (Instance == null)
        {
            return;
        }

        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return;
        }

        if (Instance.onDuty)
        {
            director.Fire(InnStaffRole.Cook);
            UIToast.Show("解雇了厨子：菜得自己按 K 做", 4f);
            return;
        }

        if (director.TryHire(InnStaffRole.Cook))
        {
            UIToast.Show("雇了厨子：厨房自动出菜", 4f);
        }
    }

    /// <summary>
    /// 切在岗状态。**只由 InnDirector.SetStaffOnDuty 调用** ——
    /// 第 15 周起雇人是要扣钱的，绕开导演直接改这里就会出现「人在岗但没扣钱」。
    /// </summary>
    public void SetOnDuty(bool value)
    {
        onDuty = value;
    }

    /// <summary>开局读配置决定厨子是否已在岗（默认在岗，否则玩家一开局就会卡在"菜做不出来"）。</summary>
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

        onDuty = director.Config.cookOnDutyAtStart;
        initialized = true;
    }

    private static void ToggleMenuPanel()
    {
        UIManager ui = UIManager.Instance;
        if (ui == null)
        {
            return;
        }

        if (ui.IsOpen<MenuPanel>())
        {
            ui.Close("Menu");
            return;
        }

        UIManager.ShowPanel<MenuPanel>();
    }

    /// <summary>重开一局：回到配置里的初始雇佣状态。</summary>
    public void ResetForNewSession()
    {
        initialized = false;
        onDuty = false;
        EnsureInitialized();
    }
}
