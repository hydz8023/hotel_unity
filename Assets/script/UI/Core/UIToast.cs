using System;

/// <summary>
/// 跨面板的轻量提示通道：任意逻辑调用 Show，由 HUD 负责显示。
/// 不持有 MonoBehaviour，避免在没有 HUD 的场景里报错；HUD 未打开时调用无副作用。
/// </summary>
public static class UIToast
{
    /// <summary>参数：文案、持续秒数、是否为警告（warn 用醒目色）。</summary>
    public static event Action<string, float, bool> Requested;

    public static void Show(string message, float seconds = 3f)
    {
        Show(message, seconds, false);
    }

    public static void ShowWarning(string message, float seconds = 3.5f)
    {
        Show(message, seconds, true);
    }

    public static void Show(string message, float seconds, bool isWarning)
    {
        if (string.IsNullOrEmpty(message))
        {
            return;
        }

        Requested?.Invoke(message, Math.Max(0.5f, seconds), isWarning);
    }
}
