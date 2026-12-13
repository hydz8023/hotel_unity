using UnityEngine;

/// <summary>
/// 前 30 分钟引导的运行时出口（v1.0 第 22 周）。自举、无场景依赖，和 InnProgressBoard 同一套路。
///
/// 每 0.5 秒只看三个已经存在的数：累计接待（导演）、摆在家里的家具数（placer）、
/// 已完成委托数（委托板）。判定全交给 <see cref="InnOnboardingRules"/>，本类只负责弹提示。
/// 做完一次就写 PlayerPrefs，老玩家开新局不会被新手提示追着跑。
/// </summary>
public class InnTutorialBoard : MonoBehaviour
{
    private const float PollInterval = 0.5f;
    private const string DoneKey = "inn_onboarding_done";

    public static InnTutorialBoard Instance { get; private set; }

    /// <summary>当前步骤（0–2），3 = 已完成。面板据此显示"回看"文案。</summary>
    public static int LastStep { get; private set; }

    public static bool Finished => PlayerPrefs.GetInt(DoneKey, 0) == 1;

    private FurniturePlacer placer;
    private int baselineFurniture = -1;
    private int announcedStep = -1;
    private float nextPollTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null)
        {
            return;
        }

        GameObject go = new GameObject("[InnTutorialBoard]");
        DontDestroyOnLoad(go);
        go.AddComponent<InnTutorialBoard>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        LastStep = Finished ? InnOnboardingCatalog.Count : 0;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (Finished || Time.time < nextPollTime)
        {
            return;
        }

        nextPollTime = Time.time + PollInterval;

        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            return;
        }

        if (placer == null)
        {
            placer = FindObjectOfType<FurniturePlacer>();
        }

        int placed = placer != null ? placer.PlacedObjects.Count : 0;
        if (baselineFurniture < 0 || placed < baselineFurniture)
        {
            // 第一次采样记基线；F8 重开后家具数量掉回去，重新记，避免"上一局摆过"算进本局
            baselineFurniture = placed;
        }
        int bought = placed - baselineFurniture;

        InnQuestBoard board = InnQuestBoard.Instance;
        int questsDone = board != null && board.Log != null ? board.Log.CompletedCount : 0;

        int step = InnOnboardingRules.CurrentStep(director.ServedTotal, bought, questsDone);
        LastStep = step;

        if (step >= InnOnboardingCatalog.Count)
        {
            PlayerPrefs.SetInt(DoneKey, 1);
            PlayerPrefs.Save();
            UIToast.Show(InnOnboardingCatalog.FollowUpHint, 8f);
            Debug.Log("[InnTutorialBoard] 新手引导三步完成，后续交给乞儿入行链。");
            return;
        }

        if (step == announcedStep)
        {
            return;
        }

        announcedStep = step;
        InnOnboardingStep info = InnOnboardingCatalog.Get(step);
        UIToast.Show($"{info.title}\n{info.hint}", 7f);
        Debug.Log($"[InnTutorialBoard] 引导 {step + 1}/{InnOnboardingCatalog.Count}：{info.title}");
    }
}
