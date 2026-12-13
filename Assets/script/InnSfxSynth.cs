using UnityEngine;

/// <summary>可播放的音效标识。要持久化请用名字，不要存 int（枚举顺序会变）。</summary>
public enum InnSfx
{
    Coin,   // 银两入账：铜钱相击
    Door,   // 客人进门：门轴吱呀 + 门板轻撞
    Bad,    // 客人扫兴离场：下行两个闷音
    Chime,  // 委托完成：宫调三音上行
    Night,  // 打烊：更鼓
    // ── 第 22 周：动作与界面反馈 ──
    Step,   // 客人脚步：轻，带节流，不能盖住开门声
    Sit,    // 落座：木凳闷响
    Eat,    // 吃饭：碗筷轻碰
    Buy,    // 买下家具：一声定音（比铜钱短，和收入区分）
    Click   // 界面按钮：极短木鱼点
}

/// <summary>背景乐分区（第 22 周）。只有两段：白天大堂与夜间；换区只换 Clip，不重算音量。</summary>
public enum InnBgmZone
{
    Hall,   // 大堂：五声拨弦，原第 8 周那段
    Night   // 夜晚：低八度、慢一倍、留白更多，接夜间面板
}

/// <summary>
/// 程序化音频合成（v0.3 第 8 周的氛围层）。
///
/// 为什么不用音频资源：`Assets` 里现在没有一个 .wav，而且本项目的占位美术（客人、乞丐、气泡）
/// 全是运行时拼几何体 —— 声音走同一条路，链路先通，将来换真素材只要改 <see cref="InnAudio"/> 里取 Clip 的那一处。
/// 另一个实际好处是：没有二进制文件进 git，也不会因为 Unity 的导入设置（压缩/采样率）在不同机器上表现不一。
///
/// 合成口径：
/// - 全部单声道 44.1kHz，短音效拿正弦 + 指数衰减拼（<see cref="Pluck"/>），打击类靠音高快速下滑（<see cref="Thump"/>）。
/// - 金属/木质靠**非整数倍泛音**和**低通后的噪声**区分，不用真实采样也能听出材质差别。
/// - 背景乐只用五声音阶（D 宫），随便怎么排都不会走调，符合武侠调性。
///
/// 这些是纯函数，自检（Tools/客栈/自检）可以直接调 <see cref="CreateSfx"/> 检查是否静音。
/// </summary>
public static class InnSfxSynth
{
    public const int SampleRate = 44100;

    private const float TwoPi = Mathf.PI * 2f;

    /// <summary>起音时间。太短会有"啪"的爆音，4ms 是听不出延迟又不炸的下限。</summary>
    private const float AttackSeconds = 0.004f;

    /// <summary>背景乐总长（秒）。取 16 秒是因为它正好 32 拍 × 0.5s，循环点落在小节线上。</summary>
    public const float BgmSeconds = 16f;

    /// <summary>造一个音效 Clip。名字带前缀，方便在 Profiler / Audio 调试面板里认。</summary>
    public static AudioClip CreateSfx(InnSfx sfx)
    {
        switch (sfx)
        {
            case InnSfx.Coin:
                return Build("SFX_Coin", 0.42f, Coin, 0.85f);
            case InnSfx.Door:
                return Build("SFX_Door", 0.95f, Door, 0.80f);
            case InnSfx.Bad:
                return Build("SFX_Bad", 0.95f, Bad, 0.75f);
            case InnSfx.Chime:
                return Build("SFX_Chime", 1.10f, Chime, 0.80f);
            case InnSfx.Night:
                return Build("SFX_Night", 1.30f, Night, 0.85f);
            case InnSfx.Step:
                return Build("SFX_Step", 0.20f, Step, 0.55f);
            case InnSfx.Sit:
                return Build("SFX_Sit", 0.35f, Sit, 0.70f);
            case InnSfx.Eat:
                return Build("SFX_Eat", 0.45f, Eat, 0.62f);
            case InnSfx.Buy:
                return Build("SFX_Buy", 0.55f, Buy, 0.72f);
            case InnSfx.Click:
                return Build("SFX_Click", 0.12f, Click, 0.45f);
            default:
                return null;
        }
    }

    /// <summary>造背景乐，默认大堂（保留第 8 周的无参调用）。</summary>
    public static AudioClip CreateBgm()
    {
        return CreateBgm(InnBgmZone.Hall);
    }

    /// <summary>
    /// 按分区造 16 秒五声循环。两段都留白（旋律表里的 -1），拍子塞满会像练习曲。
    /// 夜曲不是把大堂曲调低音量：低八度、拍子慢一倍、泛音更少 —— 玩家不看面板也能听出"打烊了"。
    /// </summary>
    public static AudioClip CreateBgm(InnBgmZone zone)
    {
        return zone == InnBgmZone.Night ? BuildNightBgm() : BuildHallBgm();
    }

    private static AudioClip BuildHallBgm()
    {
        int total = Mathf.RoundToInt(BgmSeconds * SampleRate);
        float[] buf = new float[total];

        // D 宫五声：D E F# A B（两个八度）。没有半音，怎么跳都不会难听
        float[] scale =
        {
            146.83f, 164.81f, 185.00f, 220.00f, 246.94f,
            293.66f, 329.63f, 369.99f, 440.00f, 493.88f
        };

        // 32 拍 = 16 秒。-1 是休止
        int[] melody =
        {
            5, -1, 7,  6,  8, -1,  7,  5,
            4, -1, 5,  7,  9,  8,  7, -1,
            6,  7, 5,  4,  3, -1,  4,  5,
            7,  6, 8, -1,  7,  5,  4, -1
        };

        const float beat = 0.5f;

        for (int i = 0; i < melody.Length; i++)
        {
            if (melody[i] < 0)
            {
                continue;
            }

            float at = i * beat;
            float freq = scale[melody[i]];

            Pluck(buf, at, 2.2f, freq, 0.26f, 2.6f);
            Pluck(buf, at, 1.2f, freq * 2f, 0.05f, 4.2f);   // 一点点泛音，像拨弦而不是长笛

            // 每四拍落一个低音，撑住底子；没有它旋律会显得飘
            if (i % 8 == 0)
            {
                Pluck(buf, at, 3.2f, scale[0] * 0.5f, 0.24f, 1.7f);
            }
        }

        AddEcho(buf, 0.23f, 0.34f, 3);
        FadeTail(buf, 0.45f);   // 收尾淡出，否则循环点会有"咔"的一声

        return Build("BGM_Tavern", buf, 0.82f);
    }

    private static AudioClip BuildNightBgm()
    {
        int total = Mathf.RoundToInt(BgmSeconds * SampleRate);
        float[] buf = new float[total];

        // 低一个八度的 D 宫，只用到五个音；夜里不炫技
        float[] scale = { 73.42f, 82.41f, 92.50f, 110.00f, 123.47f };

        // 16 拍 × 1 秒 = 16 秒，和大堂曲一样长，切换不会错拍
        int[] melody = { 0, -1, 2, -1, 3, 2, -1, 1, 0, -1, -1, 2, 1, 0, -1, -1 };

        const float beat = 1f;

        for (int i = 0; i < melody.Length; i++)
        {
            if (melody[i] < 0)
            {
                continue;
            }

            float at = i * beat;
            float freq = scale[melody[i]];
            Pluck(buf, at, 3.4f, freq, 0.30f, 1.2f);

            // 每四拍一声更低的底鼓，像更鼓的余韵，不加泛音
            if (i % 4 == 0)
            {
                Pluck(buf, at, 2.6f, scale[0] * 0.5f, 0.16f, 1.0f);
            }
        }

        AddEcho(buf, 0.31f, 0.20f, 2);
        FadeTail(buf, 0.45f);

        return Build("BGM_Night", buf, 0.76f);
    }

    // ── 各个音效 ───────────────────────────────────────────

    /// <summary>铜钱：三个错开的高频脉冲，每个带 2.71 倍非整数泛音 —— 这是金属感的来源。</summary>
    private static void Coin(float[] buf)
    {
        float[] freq = { 1980f, 2640f, 3520f };
        float[] delay = { 0f, 0.048f, 0.104f };
        float[] amp = { 0.52f, 0.40f, 0.30f };

        for (int i = 0; i < freq.Length; i++)
        {
            Pluck(buf, delay[i], 0.30f, freq[i], amp[i], 26f);
            Pluck(buf, delay[i], 0.18f, freq[i] * 2.71f, amp[i] * 0.25f, 38f);
        }
    }

    /// <summary>开门：门轴摩擦（闷噪声 + 一顿一顿的颤动）叠一下门板的闷响。</summary>
    private static void Door(float[] buf)
    {
        Creak(buf, 0f, 0.55f, 0.42f);
        Thump(buf, 0.30f, 0.45f, 92f, 0.34f);
    }

    /// <summary>扫兴离场：下行两个音，第二个故意微失谐，听感是"扫兴"而不是一段旋律。</summary>
    private static void Bad(float[] buf)
    {
        Pluck(buf, 0f, 0.35f, 330f, 0.30f, 4.5f);
        Pluck(buf, 0.14f, 0.50f, 247f, 0.32f, 4.0f);
        Pluck(buf, 0.14f, 0.50f, 233f, 0.16f, 4.0f);
    }

    /// <summary>委托完成：C5 E5 G5 上行，报喜不刺耳。</summary>
    private static void Chime(float[] buf)
    {
        float[] notes = { 523.25f, 659.25f, 783.99f };
        for (int i = 0; i < notes.Length; i++)
        {
            Pluck(buf, i * 0.085f, 0.90f, notes[i], 0.32f, 4.2f);
            Pluck(buf, i * 0.085f, 0.50f, notes[i] * 2f, 0.10f, 7f);
        }
    }

    /// <summary>更鼓：低频鼓点，加一点噪声做余韵。</summary>
    private static void Night(float[] buf)
    {
        Thump(buf, 0f, 1.10f, 78f, 0.62f);
        Thump(buf, 0.02f, 0.50f, 156f, 0.18f);
        Creak(buf, 0.05f, 0.90f, 0.06f);
    }

    /// <summary>脚步：软底鞋踩地板，闷而短。全局有节流，多人同时走路不会变成鼓点。</summary>
    private static void Step(float[] buf)
    {
        Thump(buf, 0f, 0.16f, 118f, 0.42f);
        Creak(buf, 0f, 0.08f, 0.10f);
    }

    /// <summary>落座：板凳吃重的一声闷响。</summary>
    private static void Sit(float[] buf)
    {
        Thump(buf, 0f, 0.28f, 96f, 0.55f);
        Pluck(buf, 0.02f, 0.12f, 240f, 0.10f, 18f);
    }

    /// <summary>吃饭：两只碗轻碰两下，间隔 0.13 秒。</summary>
    private static void Eat(float[] buf)
    {
        Pluck(buf, 0f, 0.22f, 1180f, 0.26f, 22f);
        Pluck(buf, 0f, 0.14f, 1180f * 2.37f, 0.09f, 30f);
        Pluck(buf, 0.13f, 0.20f, 990f, 0.20f, 24f);
    }

    /// <summary>买家具：一记短促的木鱼定音，和"收钱"的铜钱声区分开。</summary>
    private static void Buy(float[] buf)
    {
        Thump(buf, 0f, 0.18f, 210f, 0.40f);
        Pluck(buf, 0.03f, 0.42f, 523.25f, 0.24f, 6f);
    }

    /// <summary>界面按钮：极短的一点，不能连点时烦人。</summary>
    private static void Click(float[] buf)
    {
        Pluck(buf, 0f, 0.10f, 680f, 0.34f, 38f);
    }

    // ── 合成原语 ───────────────────────────────────────────

    /// <summary>拨弦/敲击：正弦 × 指数衰减。</summary>
    private static void Pluck(float[] buf, float start, float duration, float freq, float amp, float decay)
    {
        int offset = Mathf.RoundToInt(start * SampleRate);
        int count = Mathf.RoundToInt(duration * SampleRate);

        for (int i = 0; i < count; i++)
        {
            int index = offset + i;
            if (index < 0 || index >= buf.Length)
            {
                break;
            }

            float t = i / (float)SampleRate;
            buf[index] += Mathf.Sin(TwoPi * freq * t) * amp * Envelope(t, decay);
        }
    }

    /// <summary>鼓/闷响：音高从 freq 快速滑到 freq 附近，这是"打击"听感的来源。</summary>
    private static void Thump(float[] buf, float start, float duration, float freq, float amp)
    {
        int offset = Mathf.RoundToInt(start * SampleRate);
        int count = Mathf.RoundToInt(duration * SampleRate);

        for (int i = 0; i < count; i++)
        {
            int index = offset + i;
            if (index < 0 || index >= buf.Length)
            {
                break;
            }

            float t = i / (float)SampleRate;
            float pitch = freq * (1f + 1.2f * Mathf.Exp(-18f * t));
            buf[index] += Mathf.Sin(TwoPi * pitch * t) * amp * Envelope(t, 7f);
        }
    }

    /// <summary>木头/门轴的摩擦：低通噪声 + 7.5Hz 的幅度颤动（门轴推开时是一顿一顿的）。</summary>
    private static void Creak(float[] buf, float start, float duration, float amp)
    {
        uint seed = 0x5EED2026u;
        float lowPass = 0f;

        int offset = Mathf.RoundToInt(start * SampleRate);
        int count = Mathf.RoundToInt(duration * SampleRate);

        for (int i = 0; i < count; i++)
        {
            int index = offset + i;
            if (index < 0 || index >= buf.Length)
            {
                break;
            }

            float t = i / (float)SampleRate;
            lowPass += (NextNoise(ref seed) - lowPass) * 0.06f;   // 一阶低通：噪声变闷，才像木头不像"嘶"
            float wobble = 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(TwoPi * 7.5f * t));

            buf[index] += lowPass * amp * wobble * Mathf.Min(1f, t / 0.05f) * Mathf.Exp(-3.2f * t);
        }
    }

    /// <summary>反馈延迟：将就着当混响用，给背景乐一点空间。</summary>
    private static void AddEcho(float[] buf, float delaySeconds, float feedback, int taps)
    {
        int delay = Mathf.RoundToInt(delaySeconds * SampleRate);
        if (delay <= 0)
        {
            return;
        }

        for (int tap = 1; tap <= taps; tap++)
        {
            int offset = delay * tap;
            float gain = Mathf.Pow(feedback, tap);

            // 往后写、往前读，所以读到的永远是尚未被本次叠加污染的原信号
            for (int i = 0; i + offset < buf.Length; i++)
            {
                buf[i + offset] += buf[i] * gain;
            }
        }
    }

    /// <summary>尾部淡出，让循环点不"咔"。</summary>
    private static void FadeTail(float[] buf, float seconds)
    {
        int count = Mathf.RoundToInt(seconds * SampleRate);
        int start = buf.Length - count;
        if (start < 0)
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            float k = 1f - i / (float)count;
            buf[start + i] *= k * k;
        }
    }

    /// <summary>起音 4ms 淡入 + 指数衰减。</summary>
    private static float Envelope(float t, float decay)
    {
        return Mathf.Exp(-decay * t) * Mathf.Min(1f, t / AttackSeconds);
    }

    /// <summary>xorshift，避免用 UnityEngine.Random 影响全局种子（那会让仿真和玩法表现不可复现）。</summary>
    private static float NextNoise(ref uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return (state & 0xFFFFFF) / (float)0x7FFFFF - 1f;
    }

    private static AudioClip Build(string name, float seconds, System.Action<float[]> fill, float peak)
    {
        int count = Mathf.Max(1, Mathf.RoundToInt(seconds * SampleRate));
        float[] buf = new float[count];
        fill(buf);
        return Build(name, buf, peak);
    }

    private static AudioClip Build(string name, float[] buf, float peak)
    {
        Normalize(buf, peak);

        AudioClip clip = AudioClip.Create(name, buf.Length, 1, SampleRate, false);
        clip.SetData(buf, 0);
        return clip;
    }

    /// <summary>峰值归一到 peak。合成时各层的振幅是拍脑袋写的，不归一会有时响有时轻。</summary>
    private static void Normalize(float[] buf, float peak)
    {
        float max = 0f;
        for (int i = 0; i < buf.Length; i++)
        {
            float abs = buf[i] < 0f ? -buf[i] : buf[i];
            if (abs > max)
            {
                max = abs;
            }
        }

        if (max <= 1e-5f)
        {
            return;   // 全静音就别放大了，否则只是把噪声抬起来
        }

        float gain = peak / max;
        for (int i = 0; i < buf.Length; i++)
        {
            buf[i] *= gain;
        }
    }
}
