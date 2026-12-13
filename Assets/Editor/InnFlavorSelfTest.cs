using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 台词与音效自检（v0.3 第 8 周的氛围层）。
/// 菜单：Tools/客栈/自检 台词与音效
///
/// 能在这里断言，是因为这一层是「纯数据 + 纯函数」：
/// - <see cref="InnDialogue"/> 只是三张字符串表，可以直接数每个客型有几句话、有没有重复；
/// - <see cref="InnSfxSynth"/> 直接返回 AudioClip，可以取回采样检查「是不是一段全零的静音」。
/// 合成参数调坏（比如包络时间写成 0、增益写成 0）不会报错，只会没声音，这种错必须靠断言抓。
/// </summary>
public static class InnFlavorSelfTest
{
    /// <summary>一个有台词可说的客型至少要有这么多句抱怨，否则第二局就背下来了。</summary>
    private const int MinComplaintsPerType = 4;

    /// <summary>故意用一个没登记的客型，验证"新客型忘了写台词"时不会变成哑巴。</summary>
    private const string UnknownGuestTypeId = "assassin";

    private static readonly List<string> failures = new List<string>();
    private static int passed;

    [MenuItem("Tools/客栈/自检 台词与音效")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CheckDialogue();
        CheckBeggar();
        CheckAudio();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== 台词与音效自检 ===");
        sb.AppendLine($"通过 {passed}，失败 {failures.Count}");
        if (failures.Count > 0)
        {
            sb.AppendLine();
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

    // ── 台词 ────────────────────────────────────────────
    private static void CheckDialogue()
    {
        string[] types =
        {
            InnDialogue.ScholarId, InnDialogue.SwordsmanId,
            InnDialogue.TravelerId, InnDialogue.OfficialId
        };

        for (int t = 0; t < types.Length; t++)
        {
            string type = types[t];

            int count = InnDialogue.ComplaintCount(type, false);
            Check($"{type} 缺家具台词 >= {MinComplaintsPerType} 句", count >= MinComplaintsPerType, true);

            // 重复的台词等于少一句，会让人更早觉得"又是这句"
            HashSet<string> seen = new HashSet<string>();
            bool unique = true;
            bool nonEmpty = true;
            for (int i = 0; i < count; i++)
            {
                string line = InnDialogue.ComplaintAt(type, false, i);
                if (string.IsNullOrWhiteSpace(line))
                {
                    nonEmpty = false;
                }

                if (!seen.Add(line))
                {
                    unique = false;
                }
            }

            Check($"{type} 台词没有空句", nonEmpty, true);
            Check($"{type} 台词互不重复", unique, true);
            Check($"{type} 有专门的一两句『没床位』台词", InnDialogue.ComplaintCount(type, true) >= 1, true);
            Check($"{type} 招呼语 >= 2 句", InnDialogue.GreetingCount(type) >= 2, true);

            string greeting = InnDialogue.Greeting(type);
            Check($"{type} 招呼语非空", !string.IsNullOrWhiteSpace(greeting), true);
        }

        // 没登记的客型不能变成"哑巴"：新加客型时忘了写台词，落到通用池也要能说话
        Check("未知客型落到通用池", InnDialogue.ComplaintCount(UnknownGuestTypeId, false) > 0, true);
        Check("未知客型有招呼语", InnDialogue.GreetingCount(UnknownGuestTypeId) > 0, true);
        Check("未知客型抱怨非空", !string.IsNullOrWhiteSpace(InnDialogue.Complaint(UnknownGuestTypeId, false, null)), true);

        // 池子取不到时才该退回调用方给的兜底（GuestData.complaintLine）
        Check("有池子时不使用兜底", InnDialogue.Complaint(InnDialogue.ScholarId, false, "兜底") == "兜底", false);
        Check("越界取台词返回空串", InnDialogue.ComplaintAt(InnDialogue.ScholarId, false, 99), string.Empty);
    }


    private static void CheckBeggar()
    {
        for (int unread = 1; unread <= 3; unread++)
        {
            string line = InnDialogue.BeggarLine(unread);
            // 未读数是玩家"该去问一句"的唯一提示，丢了就等于角标失效
            Check($"未读 {unread} 条的招呼里带条数", line.Contains(unread.ToString()), true);
        }

        for (int i = 0; i < 4; i++)
        {
            string line = InnDialogue.BeggarLine(0);
            Check("全部读完后仍有话可说", !string.IsNullOrWhiteSpace(line), true);
        }
    }

    // ── 音效 ────────────────────────────────────────────
    private static void CheckAudio()
    {
        System.Array values = System.Enum.GetValues(typeof(InnSfx));
        // 第 22 周补了脚步/落座/吃饭/购买/按钮，循环会逐个验新音效不是静音
        Check("音效枚举数量 = 10", values.Length, 10);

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

            // 合成最常见的失败是"包络乘成 0"或"音高超出奈奎斯特"—— Clip 建得出来，但是全静音
            float peak = PeakOf(clip);
            Check($"{sfx} 不是静音", peak > 0.1f, true);
        }

        AudioClip bgm = InnSfxSynth.CreateBgm();
        Check("背景乐有 Clip", bgm != null, true);
        if (bgm != null)
        {
            int expected = Mathf.RoundToInt(InnSfxSynth.BgmSeconds * InnSfxSynth.SampleRate);
            Check("背景乐长度 = 16 秒", bgm.samples, expected);
            Check("背景乐不是静音", PeakOf(bgm) > 0.1f, true);

            // 循环点必须落回近零，否则每 16 秒会"咔"一下
            Check("背景乐尾部已淡出", TailPeakOf(bgm) < 0.08f, true);
        }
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

    /// <summary>最后 0.2 秒的峰值，用来确认淡出真的做了。</summary>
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

    private static void Check(string name, string actual, string expected)
    {
        if (actual == expected)
        {
            passed++;
            return;
        }

        failures.Add($"{name}：期望 \"{expected}\"，实际 \"{actual}\"");
    }
}
