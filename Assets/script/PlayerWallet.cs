using UnityEngine;

/// <summary>
/// 玩家钱包：集中管理银两。
/// 商店扣款、HUD 显示、日结结算均通过本组件。
/// </summary>
public class PlayerWallet : MonoBehaviour
{
    public static PlayerWallet Instance { get; private set; }

    [SerializeField] private int initialSilver = 150;
    [SerializeField] private int silver;

    /// <summary>
    /// 开档难度（第 17 周）。真源在主界面选择时写进 PlayerPrefs，钱包在 Awake / ResetToInitial 时读。
    /// 不在 Inspector 里改：难度是「一局开始就定死」的口径，和布局存档无关。
    /// </summary>
    private InnDifficultyLevel difficulty = InnDifficultyLevel.Normal;

    /// <summary>
    /// 开局剧本给的基准银两（第 21 周）。-1 = 没选剧本，用 Inspector 的 initialSilver。
    /// 不直接改 initialSilver：那是难度面板展示的基准，改了会让「难度开局多少两」跟着剧本乱跳。
    /// </summary>
    private int scenarioSilverOverride = -1;

    public int Silver => silver;

    /// <summary>未乘难度系数的基准开局银两（面板展示「这一档开局多少两」用）。</summary>
    public int BaseInitialSilver => scenarioSilverOverride >= 0 ? scenarioSilverOverride : initialSilver;

    public InnDifficultyLevel Difficulty => difficulty;

    public InnDifficultyTier DifficultyTier => InnDifficultyTable.Get(difficulty);

    /// <summary>银两变化时触发（参数为最新银两）。</summary>
    public System.Action<int> OnSilverChanged;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        ApplyDifficulty(InnDifficultyTable.FromValue(PlayerPrefs.GetInt(InnDifficultyTable.PrefsKey, 1)));
    }

    /// <summary>
    /// 主界面选档后调用：重新按难度算开局银两。
    /// 只有「还没开工」时才有意义 —— 开局后调用等于白送钱/白扣钱，所以 MainScreenPanel 之外不要调。
    /// </summary>
    public void ApplyDifficulty(InnDifficultyLevel level)
    {
        difficulty = InnDifficultyTable.Get(level).level;
        ResetToInitial();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>尝试花费指定数量的银两。余额不足返回 false。</summary>
    public bool TrySpend(int amount)
    {
        if (amount <= 0)
        {
            return false;
        }

        if (silver < amount)
        {
            return false;
        }

        silver -= amount;
        OnSilverChanged?.Invoke(silver);
        return true;
    }

    /// <summary>增加银两（收入结算等）。</summary>
    public void Add(int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        silver += amount;
        OnSilverChanged?.Invoke(silver);
    }

    /// <summary>
    /// 主界面选剧本后调用：记下剧本给的基准银两并重算开局银两。
    /// 剧本先给基准、难度再套系数，两个数不互相覆盖 ——
    /// 「繁华镇店 + 龙门档」应该是 90×难度系数，不是 150×系数。
    /// </summary>
    public void ApplyScenario(InnScenario scenario)
    {
        scenarioSilverOverride = InnScenarioTable.Get(scenario).silver;
        ResetToInitial();
    }

    /// <summary>重置到起始银两（playtest 重开一局用）。</summary>
    public void ResetToInitial()
    {
        silver = InnDifficultyTable.StartingSilver(BaseInitialSilver, DifficultyTier);
        OnSilverChanged?.Invoke(silver);
    }
}
