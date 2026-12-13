/// <summary>
/// 开局剧本（第 21 周）。两个：破败路边店 / 繁华镇店。
///
/// 为什么只改「银两 + 声誉」两个数：开局能改的东西很多（等级、扩建、已摆家具、好感），
/// 但每多动一个数，第 9–17 周那张经济表就要重配一遍。银两决定前期能不能先买床，
/// 声誉决定对街分走多少客 —— 这两个已经足够造出「穷但口碑好 / 有点钱但无人知」的取舍，
/// 不必再引入第二个等级真源。
///
/// 纯 C#，可离线断言。选择与难度叠加规则：剧本给**基准银两与声誉**，难度再乘/加在其上
/// （见 PlayerWallet.ApplyScenario 与 InnDirector 开局声誉初始化）。
/// </summary>
public enum InnScenario
{
    Roadside = 0,   // 破败路边店
    Prosperous = 1  // 繁华镇店
}

public readonly struct InnScenarioInfo
{
    public readonly InnScenario scenario;
    public readonly string name;
    public readonly string summary;
    public readonly int silver;      // 基准开局银两（难度再套系数）
    public readonly float reputation; // 开局声誉

    public InnScenarioInfo(InnScenario scenario, string name, string summary, int silver, float reputation)
    {
        this.scenario = scenario;
        this.name = name;
        this.summary = summary;
        this.silver = silver;
        this.reputation = reputation;
    }
}

public static class InnScenarioTable
{
    /// <summary>PlayerPrefs 键。改键名等于把老玩家的剧本选择清掉。</summary>
    public const string PrefsKey = "hotel.scenario";

    public const int Count = 2;

    private static readonly InnScenarioInfo[] Table =
    {
        new InnScenarioInfo(InnScenario.Roadside, "破败路边店",
            "家底薄、名声也差，从头收拾起", 150, 45f),
        new InnScenarioInfo(InnScenario.Prosperous, "繁华镇店",
            "招牌有点名气，可现银不多、等着你去撑场面", 90, 60f)
    };

    public static InnScenarioInfo Get(InnScenario scenario)
    {
        return Table[ToValue(scenario)];
    }

    public static InnScenarioInfo At(int index)
    {
        int v = index >= 0 && index < Count ? index : 0;
        return Table[v];
    }

    public static int ToValue(InnScenario scenario)
    {
        int v = (int)scenario;
        return v >= 0 && v < Count ? v : 0;
    }

    /// <summary>脏值兜底回破败路边店（默认档），不让一条坏存档把玩家送进繁荣档白拿声誉。</summary>
    public static InnScenario FromValue(int value)
    {
        return value == 1 ? InnScenario.Prosperous : InnScenario.Roadside;
    }

    public static string Label(InnScenario scenario) => Get(scenario).name;
}
