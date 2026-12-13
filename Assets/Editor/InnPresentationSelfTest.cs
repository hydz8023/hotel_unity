using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 视听与引导自检（v1.0 第 22 周）。菜单：Tools/客栈/自检 视听与引导。
///
/// 这一周全是"改坏也不报错"的东西：音效包络写成 0 只是没声、夜曲和白天曲做成同一段玩家听不出、
/// 改键冲突会把两个功能顶到一个键上。所以断言分三组：
/// 1) 音频 Clip 的采样真的有声音、两段 BGM 真的不同；
/// 2) 姿态纯函数与引导步骤的判定口径；
/// 3) 设置档位、键位冲突与序列化往返。
/// 所有断言都不改玩家存档（键位只在内存里试，最后 ResetKeys）。
/// </summary>
public static class InnPresentationSelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 视听与引导")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckAudio();
        CheckMotion();
        CheckOnboarding();
        CheckSettings();
        InnSettings.ResetKeys();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== 视听与引导自检 ===");
        sb.AppendLine($"通过 {passed}，失败 {failures.Count}");
        if (failures.Count > 0)
        {
            for (int i = 0; i < failures.Count; i++)
            {
                sb.AppendLine("  ✗ " + failures[i]);
            }
            Debug.LogError(sb.ToString());
        }
        else
        {
            Debug.Log(sb.ToString());
        }
    }

    private static void CheckAudio()
    {
        System.Array values = System.Enum.GetValues(typeof(InnSfx));
        Check("音效枚举 = 10", values.Length, 10);

        for (int i = 0; i < values.Length; i++)
        {
            InnSfx sfx = (InnSfx)values.GetValue(i);
            AudioClip clip = InnSfxSynth.CreateSfx(sfx);
            Check($"{sfx} 有 Clip", clip != null, true);
            if (clip == null)
            {
                continue;
            }
            Check($"{sfx} 有采样", clip.samples > 0, true);
            Check($"{sfx} 不是静音", PeakOf(clip) > 0.1f, true);
        }

        AudioClip hall = InnSfxSynth.CreateBgm(InnBgmZone.Hall);
        AudioClip night = InnSfxSynth.CreateBgm(InnBgmZone.Night);
        Check("大堂曲有 Clip", hall != null, true);
        Check("夜曲有 Clip", night != null, true);
        if (hall == null || night == null)
        {
            return;
        }

        int expected = Mathf.RoundToInt(InnSfxSynth.BgmSeconds * InnSfxSynth.SampleRate);
        Check("大堂曲 16 秒", hall.samples, expected);
        Check("夜曲 16 秒", night.samples, expected);
        Check("大堂曲不是静音", PeakOf(hall) > 0.1f, true);
        Check("夜曲不是静音", PeakOf(night) > 0.1f, true);
        Check("大堂曲尾部淡出", TailPeakOf(hall) < 0.08f, true);
        Check("夜曲尾部淡出", TailPeakOf(night) < 0.08f, true);
        Check("夜曲不是大堂曲换个名字", Difference(hall, night) > 1f, true);
        Check("无参 CreateBgm 仍是大堂曲", InnSfxSynth.CreateBgm().name, hall.name);
    }

    private static void CheckMotion()
    {
        InnGuestPoseSample stand = InnGuestMotion.Sample(InnGuestPose.Stand, 0f);
        Check("站姿不摆臂", Mathf.Abs(stand.armSwing) < 0.01f, true);
        Check("站姿不下沉", stand.bodyDrop, 0f);

        InnGuestPoseSample walk = InnGuestMotion.Sample(InnGuestPose.Walk,
            InnGuestMotion.WalkCycleSeconds * 0.25f);
        Check("走路摆臂够明显", walk.armSwing > 0.5f, true);
        Check("手脚反相", walk.legSwing < -0.5f, true);

        InnGuestPoseSample sit = InnGuestMotion.Sample(InnGuestPose.Sit, 3f);
        Check("坐姿身体下沉", sit.bodyDrop, 1f);
        Check("坐姿腿前伸", sit.legSwing > 0.5f, true);

        InnGuestPoseSample eat = InnGuestMotion.Sample(InnGuestPose.Eat, 0.08f);
        Check("吃饭有咀嚼", eat.chew > 0.1f, true);
        Check("吃饭时坐着的", eat.bodyDrop > 0f, true);

        Check("没餐位不坐下", InnGuestMotion.ShouldSit(10f, false), false);
        Check("站够久才坐下", InnGuestMotion.ShouldSit(InnGuestMotion.SitAfterSeconds - 0.1f, true), false);
        Check("到点坐下", InnGuestMotion.ShouldSit(InnGuestMotion.SitAfterSeconds, true), true);
        Check("脚步从 0 开始", InnGuestMotion.StepCount(0.1f), 0);
        Check("走 1 秒响 2 声", InnGuestMotion.StepCount(1f), 2);
    }

    private static void CheckOnboarding()
    {
        Check("引导恰好三步", InnOnboardingCatalog.Count, 3);

        HashSet<string> ids = new HashSet<string>();
        HashSet<InnOnboardingGoal> goals = new HashSet<InnOnboardingGoal>();
        for (int i = 0; i < InnOnboardingCatalog.Count; i++)
        {
            InnOnboardingStep step = InnOnboardingCatalog.Get(i);
            Check($"第 {i + 1} 步 id 不重复", ids.Add(step.id), true);
            Check($"第 {i + 1} 步目标不重复", goals.Add(step.goal), true);
            Check($"第 {i + 1} 步有文案", !string.IsNullOrWhiteSpace(step.hint), true);
            if (!string.IsNullOrEmpty(step.rumorId))
            {
                Check($"第 {i + 1} 步指向真风闻", RumorCatalog.IndexOf(step.rumorId) >= 0, true);
            }
        }

        Check("第一步挂在主线委托上", QuestHasId(InnOnboardingCatalog.Get(0).questId), true);
        Check("收尾委托是真委托", QuestHasId(InnOnboardingCatalog.FollowUpQuestId), true);
        Check("引导完成后有交付文案", !string.IsNullOrWhiteSpace(InnOnboardingCatalog.FollowUpHint), true);

        Check("开局在第 1 步", InnOnboardingRules.CurrentStep(0, 0, 0), 0);
        Check("接了客进第 2 步", InnOnboardingRules.CurrentStep(1, 0, 0), 1);
        Check("买了家具进第 3 步", InnOnboardingRules.CurrentStep(1, 1, 0), 2);
        Check("完成委托后引导结束", InnOnboardingRules.CurrentStep(1, 1, 1), 3);
        Check("结束后的提示是交付语", InnOnboardingRules.HintFor(3), InnOnboardingCatalog.FollowUpHint);
        Check("非法下标不崩", !string.IsNullOrWhiteSpace(InnOnboardingRules.HintFor(99)), true);
    }

    private static void CheckSettings()
    {
        InnSettings.ResetKeys();

        Check("音量 0 档静音", InnSettings.VolumeAt(0), 0f);
        Check("音量 4 档满格", InnSettings.VolumeAt(4), 1f);
        Check("音量越界夹住", InnSettings.VolumeAt(-5), 0f);
        Check("音量档位往返", InnSettings.VolumeStep(InnSettings.VolumeAt(3)), 3);

        InnQualityPreset low = InnSettings.QualityAt(0);
        InnQualityPreset high = InnSettings.QualityAt(2);
        Check("低画质抗锯齿最低", low.antiAliasing, 0);
        Check("高画质抗锯齿更高", high.antiAliasing > low.antiAliasing, true);
        Check("高画质阴影距离更远", high.shadowDistance > low.shadowDistance, true);
        Check("画质越界夹住", InnSettings.QualityAt(99).name, high.name);

        Check("W 是相机保留键", InnSettings.IsRebindable("W"), false);
        Check("F1 不能绑", InnSettings.IsRebindable("F1"), false);
        Check("组合键不能绑", InnSettings.IsRebindable("Ctrl"), false);
        Check("X 可以绑", InnSettings.IsRebindable("X"), true);

        string reason;
        Check("不能占用保留键", InnSettings.TrySetKey(InnKeyAction.Shop, "W", out reason), false);
        Check("不能顶掉别的键", InnSettings.TrySetKey(InnKeyAction.Shop, "L", out reason), false);
        Check("可以改到空键", InnSettings.TrySetKey(InnKeyAction.Shop, "X", out reason), true);
        Check("改键生效", InnSettings.GetKey(InnKeyAction.Shop), "X");
        Check("能按新键找到功能", InnSettings.ActionFor("X") == InnKeyAction.Shop, true);

        string saved = InnSettings.SerializeKeys();
        InnSettings.ResetKeys();
        Check("默认键恢复", InnSettings.GetKey(InnKeyAction.Shop), "B");
        Check("序列化能读回", InnSettings.TryLoadKeys(saved), true);
        Check("读回后改键还在", InnSettings.GetKey(InnKeyAction.Shop), "X");
        Check("冲突存档被拒", InnSettings.TryLoadKeys("Shop=X;Quest=X"), false);
        Check("坏档回退默认", InnSettings.GetKey(InnKeyAction.Shop), "B");
    }

    private static bool QuestHasId(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return false;
        }

        List<InnQuest> quests = InnQuestCatalog.BuildAll();
        for (int i = 0; i < quests.Count; i++)
        {
            if (quests[i].id == id)
            {
                return true;
            }
        }

        return false;
    }

    private static float PeakOf(AudioClip clip)
    {
        float[] data = new float[clip.samples * clip.channels];
        clip.GetData(data, 0);
        float peak = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float abs = data[i] < 0f ? -data[i] : data[i];
            if (abs > peak)
            {
                peak = abs;
            }
        }
        return peak;
    }

    private static float TailPeakOf(AudioClip clip)
    {
        int tail = Mathf.Min(clip.samples, Mathf.RoundToInt(0.2f * clip.frequency));
        int start = clip.samples - tail;
        float[] data = new float[tail * clip.channels];
        clip.GetData(data, start);

        float peak = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float abs = data[i] < 0f ? -data[i] : data[i];
            if (abs > peak)
            {
                peak = abs;
            }
        }
        return peak;
    }

    private static float Difference(AudioClip a, AudioClip b)
    {
        int count = Mathf.Min(a.samples, b.samples);
        float[] left = new float[count];
        float[] right = new float[count];
        a.GetData(left, 0);
        b.GetData(right, 0);

        float sum = 0f;
        for (int i = 0; i < count; i++)
        {
            sum += Mathf.Abs(left[i] - right[i]);
        }
        return sum;
    }

    private static void Check(string name, bool actual, bool expected)
    {
        if (actual == expected)
        {
            passed++;
            return;
        }
        failures.Add($"{name}：期望 {expected}，实际 {actual}");
    }

    private static void Check(string name, int actual, int expected)
    {
        if (actual == expected)
        {
            passed++;
            return;
        }
        failures.Add($"{name}：期望 {expected}，实际 {actual}");
    }

    private static void Check(string name, float actual, float expected)
    {
        if (Mathf.Approximately(actual, expected))
        {
            passed++;
            return;
        }
        failures.Add($"{name}：期望 {expected}，实际 {actual}");
    }

    private static void Check(string name, string actual, string expected)
    {
        if (actual == expected)
        {
            passed++;
            return;
        }
        failures.Add($"{name}：期望 {expected}，实际 {actual}");
    }
}
