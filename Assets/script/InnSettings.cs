using System;
using System.Collections.Generic;

/// <summary>画质三档（第 22 周）。只调渲染参数，不碰任何经营数值。</summary>
public enum InnQualityLevel
{
    Low = 0,
    Medium = 1,
    High = 2
}

/// <summary>可重绑的功能键。相机/玩法键（WASD、B~T 等）不在表里，不能改。</summary>
public enum InnKeyAction
{
    Shop,
    Quest,
    Ledger,
    Rival,
    Codex,
    Staff,
    Settings,
    Mute
}

public readonly struct InnQualityPreset
{
    public readonly string name;
    public readonly int antiAliasing;
    public readonly int pixelLights;
    public readonly float shadowDistance;
    public readonly int shadows;   // 0=Disable 1=Hard 2=Soft（与 UnityEngine.ShadowQuality 对齐）

    public InnQualityPreset(string name, int antiAliasing, int pixelLights, float shadowDistance, int shadows)
    {
        this.name = name;
        this.antiAliasing = antiAliasing;
        this.pixelLights = pixelLights;
        this.shadowDistance = shadowDistance;
        this.shadows = shadows;
    }
}

/// <summary>
/// 设置的纯规则层（v1.0 第 22 周）：音量档位、画质档位、键位映射与冲突判定。
/// 不引用 UnityEngine、不碰 PlayerPrefs —— 自检可以脱离编辑器与存档直接跑。
/// 落盘与应用渲染参数分别在 <c>InnSettingsStore</c>。
/// </summary>
public static class InnSettings
{
    /// <summary>音量 5 档：0 / 25 / 50 / 75 / 100%。</summary>
    public const int VolumeSteps = 4;

    public static float VolumeAt(int step)
    {
        int clamped = step < 0 ? 0 : (step > VolumeSteps ? VolumeSteps : step);
        return clamped / (float)VolumeSteps;
    }

    public static int VolumeStep(float value)
    {
        float v = value < 0f ? 0f : (value > 1f ? 1f : value);
        return MathfRound(v * VolumeSteps);
    }

    private static int MathfRound(float value)
    {
        return (int)Math.Round(value, MidpointRounding.AwayFromZero);
    }

    private static readonly InnQualityPreset[] QualityPresets =
    {
        new InnQualityPreset("流畅", 0, 1, 20f, 0),
        new InnQualityPreset("标准", 2, 2, 40f, 1),
        new InnQualityPreset("精细", 4, 4, 80f, 2)
    };

    public static int QualityCount => QualityPresets.Length;

    public static InnQualityPreset QualityAt(int level)
    {
        int clamped = level < 0 ? 0 : (level >= QualityPresets.Length ? QualityPresets.Length - 1 : level);
        return QualityPresets[clamped];
    }

    /// <summary>相机与玩法键不开放重绑；只让大写单字母里的"空闲字母"可绑。</summary>
    private const string ReservedLetters = "WASDQERGHCPJKTZ";

    public static bool IsRebindable(string key)
    {
        if (string.IsNullOrEmpty(key) || key.Length != 1)
        {
            return false;
        }

        char c = key[0];
        return c >= 'A' && c <= 'Z' && ReservedLetters.IndexOf(c) < 0;
    }

    private static readonly string[] DefaultKeys = { "B", "L", "Y", "V", "I", "N", "O", "M" };

    private static readonly string[] CurrentKeys = (string[])DefaultKeys.Clone();

    public static int KeyActionCount => DefaultKeys.Length;

    public static string DefaultKeyOf(InnKeyAction action)
    {
        int i = (int)action;
        return i >= 0 && i < DefaultKeys.Length ? DefaultKeys[i] : string.Empty;
    }

    public static string GetKey(InnKeyAction action)
    {
        int i = (int)action;
        return i >= 0 && i < CurrentKeys.Length ? CurrentKeys[i] : string.Empty;
    }

    public static string NameOf(InnKeyAction action)
    {
        switch (action)
        {
            case InnKeyAction.Shop: return "家具商店";
            case InnKeyAction.Quest: return "委托面板";
            case InnKeyAction.Ledger: return "账房";
            case InnKeyAction.Rival: return "对街情报";
            case InnKeyAction.Codex: return "图鉴成就";
            case InnKeyAction.Staff: return "伙计面板";
            case InnKeyAction.Settings: return "设置面板";
            case InnKeyAction.Mute: return "静音";
            default: return action.ToString();
        }
    }

    /// <summary>改键：保留键与已被占用的键都拒绝，绝不静默把别人顶掉。</summary>
    public static bool TrySetKey(InnKeyAction action, string key, out string reason)
    {
        int index = (int)action;
        reason = string.Empty;
        if (index < 0 || index >= CurrentKeys.Length)
        {
            reason = "没有这个功能键";
            return false;
        }
        if (!IsRebindable(key))
        {
            reason = "该键属于相机或玩法操作，不能占用";
            return false;
        }

        for (int i = 0; i < CurrentKeys.Length; i++)
        {
            if (i != index && CurrentKeys[i] == key)
            {
                reason = $"已被「{NameOf((InnKeyAction)i)}」占用";
                return false;
            }
        }

        CurrentKeys[index] = key;
        return true;
    }

    public static void ResetKeys()
    {
        for (int i = 0; i < CurrentKeys.Length; i++)
        {
            CurrentKeys[i] = DefaultKeys[i];
        }
    }

    /// <summary>按功能键找动作，找不到返回 Settings（调用方据此忽略）。</summary>
    public static InnKeyAction ActionFor(string key)
    {
        for (int i = 0; i < CurrentKeys.Length; i++)
        {
            if (CurrentKeys[i] == key)
            {
                return (InnKeyAction)i;
            }
        }

        return InnKeyAction.Settings;
    }

    /// <summary>序列化成 "Shop=B;Quest=L;..."。存字符串不存枚举序号，改枚举顺序不会串键。</summary>
    public static string SerializeKeys()
    {
        List<string> parts = new List<string>();
        for (int i = 0; i < CurrentKeys.Length; i++)
        {
            parts.Add($"{((InnKeyAction)i).ToString()}={CurrentKeys[i]}");
        }

        return string.Join(";", parts);
    }

    /// <summary>读档：任何一条非法/冲突就整份回退默认，绝不留半套映射。</summary>
    public static bool TryLoadKeys(string raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            ResetKeys();
            return false;
        }

        string[] saved = (string[])DefaultKeys.Clone();
        string[] parts = raw.Split(';');
        for (int i = 0; i < parts.Length; i++)
        {
            string[] pair = parts[i].Split('=');
            if (pair.Length != 2)
            {
                ResetKeys();
                return false;
            }

            InnKeyAction action;
            if (!Enum.TryParse(pair[0], out action) || (int)action < 0 || (int)action >= saved.Length)
            {
                ResetKeys();
                return false;
            }

            string key = pair[1].Trim();
            if (!IsRebindable(key))
            {
                ResetKeys();
                return false;
            }
            saved[(int)action] = key;
        }

        for (int i = 0; i < saved.Length; i++)
        {
            for (int j = i + 1; j < saved.Length; j++)
            {
                if (saved[i] == saved[j])
                {
                    ResetKeys();
                    return false;
                }
            }
        }

        for (int i = 0; i < saved.Length; i++)
        {
            CurrentKeys[i] = saved[i];
        }
        return true;
    }
}
