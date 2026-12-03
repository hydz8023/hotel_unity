using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 中文字体兜底：Unity 内置 Arial（LiberationSans）不含中文字形，
/// 面板由 UIManager 实例化后统一检查 Text 组件，缺字形时换字体。
/// 优先用项目内置的 Noto Sans CJK SC（`Assets/Resources/Fonts/`，SIL OFL 1.1，可随包分发）；
/// 内置字体未导入/导入失败时再退到系统字体（仅编辑器与 PC 有效，Android/iOS 无此兜底）。
/// </summary>
public static class UIFontFallback
{
    private const char SampleChar = '客';

    /// <summary>Resources 下的相对路径（不含扩展名）</summary>
    private const string BundledFontPath = "Fonts/NotoSansCJKsc-Regular";

    private static readonly string[] OsFontNames =
    {
        "Microsoft YaHei", "SimHei", "PingFang SC",
        "Noto Sans CJK SC", "Noto Sans SC", "Arial Unicode MS"
    };

    private static Font cachedFont;
    private static bool warned;

    /// <summary>为面板下所有缺中文字形的 Text 换上可用字体；已具备字形的不动。</summary>
    public static void Apply(GameObject panelRoot)
    {
        if (panelRoot == null)
        {
            return;
        }

        Text[] texts = panelRoot.GetComponentsInChildren<Text>(true);
        if (texts.Length == 0)
        {
            return;
        }

        bool needFix = false;
        for (int i = 0; i < texts.Length; i++)
        {
            if (!SupportsChinese(texts[i].font))
            {
                needFix = true;
                break;
            }
        }

        if (!needFix)
        {
            return;
        }

        Font font = ResolveFont();
        if (font == null)
        {
            return;
        }

        for (int i = 0; i < texts.Length; i++)
        {
            if (!SupportsChinese(texts[i].font))
            {
                texts[i].font = font;
            }
        }
    }

    private static bool SupportsChinese(Font font)
    {
        return font != null && font.HasCharacter(SampleChar);
    }

    /// <summary>
    /// 解析一个含中文字形的字体。面板走 <see cref="Apply"/> 即可；
    /// 运行时手工创建 Text（如世界空间气泡）时用本方法显式取字体 —— AddComponent&lt;Text&gt; 不经过 Reset，
    /// font 为 null 时什么都不渲染。
    /// </summary>
    public static Font Resolve()
    {
        return ResolveFont();
    }

    private static Font ResolveFont()
    {
        // 只缓存「解析成功」的结果：失败时不落缓存，下次开面板会再试一次
        if (SupportsChinese(cachedFont))
        {
            return cachedFont;
        }

        // 1) 内置字体：随包分发，真机可用
        Font bundled = Resources.Load<Font>(BundledFontPath);
        if (SupportsChinese(bundled))
        {
            cachedFont = bundled;
            return cachedFont;
        }

        // 2) 系统字体：编辑器与 PC 兜底。CreateDynamicFontFromOSFont 找不到时仍返回 Arial，
        //    所以这里必须按字形再判一次，不能只看是否为 null。
        Font os = Font.CreateDynamicFontFromOSFont(OsFontNames, 16);
        if (SupportsChinese(os))
        {
            cachedFont = os;
            return cachedFont;
        }

        if (!warned)
        {
            warned = true;
            Debug.LogWarning($"[UIFontFallback] 内置字体 Resources/{BundledFontPath} 不可用，系统字体也无中文字形，UI 中文会显示为方块。");
        }

        return null;
    }
}
