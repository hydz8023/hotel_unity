using UnityEngine;

/// <summary>
/// 设置的落盘与渲染应用（第 22 周）。规则全在 <see cref="InnSettings"/>，这里只做两件脏活：
/// 从 PlayerPrefs 读写、把画质档位打到 UnityEngine.QualitySettings。
/// 音量走 <see cref="InnAudio.SetVolumes"/>（同一份 PlayerPrefs 键），不在这里重复存。
/// </summary>
public static class InnSettingsStore
{
    private const string KeysPref = "inn_settings_keys";
    private const string QualityPref = "inn_settings_quality";
    private const string VSyncPref = "inn_settings_vsync";

    private static bool loaded;

    /// <summary>开局自动应用画质；键位读到内存里，键位改动由 UIDemoController 查询。</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    public static void Bootstrap()
    {
        EnsureLoaded();
        ApplyQuality();
    }

    public static void EnsureLoaded()
    {
        if (loaded)
        {
            return;
        }

        loaded = true;
        if (PlayerPrefs.HasKey(KeysPref))
        {
            InnSettings.TryLoadKeys(PlayerPrefs.GetString(KeysPref, string.Empty));
        }
    }

    public static int CurrentQuality
    {
        get
        {
            EnsureLoaded();
            int value = PlayerPrefs.GetInt(QualityPref, 1);
            return value < 0 || value >= InnSettings.QualityCount ? 1 : value;
        }
    }

    public static void SetQuality(int level)
    {
        int clamped = level < 0 ? 0 : (level >= InnSettings.QualityCount ? InnSettings.QualityCount - 1 : level);
        PlayerPrefs.SetInt(QualityPref, clamped);
        PlayerPrefs.Save();
        ApplyQuality();
    }

    /// <summary>
    /// 垂直同步（第 23 周）。默认开：桌面端不锁帧会空烧显卡，笔记本掉电也快。
    /// 关掉是为了**测真实上限** —— 开着 vsync 永远看不到 60 以上，也分不清
    /// 「掉到 45」是渲染太重还是显示器刷新。
    /// </summary>
    public static bool VSyncEnabled => PlayerPrefs.GetInt(VSyncPref, 1) == 1;

    public static void SetVSync(bool enabled)
    {
        PlayerPrefs.SetInt(VSyncPref, enabled ? 1 : 0);
        PlayerPrefs.Save();
        ApplyQuality();
    }

    public static void SaveKeys()
    {
        EnsureLoaded();
        PlayerPrefs.SetString(KeysPref, InnSettings.SerializeKeys());
        PlayerPrefs.Save();
    }

    public static void ResetKeys()
    {
        InnSettings.ResetKeys();
        SaveKeys();
    }

    public static void ApplyQuality()
    {
        InnQualityPreset preset = InnSettings.QualityAt(CurrentQuality);
        QualitySettings.antiAliasing = preset.antiAliasing;
        QualitySettings.pixelLightCount = preset.pixelLights;
        QualitySettings.shadowDistance = preset.shadowDistance;
        QualitySettings.shadows = (ShadowQuality)preset.shadows;

        // 关 vsync 时补一个 120 的软上限：完全不限帧会让调试浮层自己的采样
        // 变成"跑分模式"，跟玩家实际体验不是一回事
        bool vsync = VSyncEnabled;
        QualitySettings.vSyncCount = vsync ? 1 : 0;
        Application.targetFrameRate = vsync ? -1 : 120;
    }
}
