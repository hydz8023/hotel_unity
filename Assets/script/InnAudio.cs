using UnityEngine;

/// <summary>
/// 氛围音效（v0.3 第 8 周）：银两 / 开门 / 扫兴离场 / 委托完成 / 打烊更鼓，外加一段循环背景乐。
///
/// 几个刻意的选择：
/// - **自举**：`AfterSceneLoad` 自建对象 + `DontDestroyOnLoad`，不用改场景 YAML，也不会因为场景里忘了挂而静默没声音
///   （同 <see cref="InnPlaytestLog"/> / <see cref="InnQuestBoard"/>）。
/// - **音频池**：一天会有七八次铜钱声，单个 AudioSource 会被后一声打断；池子按轮转取，尽量不抢正在响的那一路。
/// - **没有音频资源**：Clip 全部由 <see cref="InnSfxSynth"/> 现算，替换成真素材时只要改 <see cref="ClipFor"/>。
/// - **不参与玩法**：这里出错最多是没声音，绝不抛异常打断日循环 —— 所以所有入口都做了空判断。
/// </summary>
public class InnAudio : MonoBehaviour
{
    /// <summary>同时可播放的音效上限。6 路够用：最密的情况是日结那一下（更鼓 + 铜钱 + 委托铃声）。</summary>
    private const int PoolSize = 6;

    private const string MutedKey = "inn_audio_muted";

    private const KeyCode MuteKey = KeyCode.M;   // 其余键位见 doc/playtest.md：WASD/QE 相机、R 旋转、B 商店、L 委托、G 领奖、F3–F8 调试

    private static InnAudio instance;

    private readonly AudioSource[] pool = new AudioSource[PoolSize];
    private readonly AudioClip[] clips = new AudioClip[5];

    private AudioSource bgmSource;
    private InnDirector director;
    private int cursor;
    private bool muted;
    private bool bgmStarted;
    private bool bgmWanted;
    private bool configApplied;
    private float bgmStartAt;
    private float sfxVolume = 0.85f;
    private float bgmVolume = 0.28f;

    /// <summary>当前是否静音（HUD 或其他系统想知道时用）。</summary>
    public static bool Muted => instance != null && instance.muted;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null)
        {
            return;
        }

        GameObject go = new GameObject("[InnAudio]");
        DontDestroyOnLoad(go);
        go.AddComponent<InnAudio>();
    }

    /// <summary>播一个音效。没有实例（例如自检环境）就什么都不做 —— 调用方不用判空。</summary>
    public static void Play(InnSfx sfx)
    {
        InnAudio audio = instance;
        if (audio == null || audio.muted)
        {
            return;
        }

        audio.PlayInternal(sfx);
    }

    public static void ToggleMute()
    {
        InnAudio audio = instance;
        if (audio == null)
        {
            return;
        }

        audio.muted = !audio.muted;
        PlayerPrefs.SetInt(MutedKey, audio.muted ? 1 : 0);
        PlayerPrefs.Save();
        audio.ApplyVolume();

        if (audio.muted)
        {
            audio.StopBgm();
        }
        else
        {
            audio.StartBgm();
        }

        UIToast.Show(audio.muted ? "已静音（按 M 开声）" : "已开声（按 M 静音）", 2f);
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        muted = PlayerPrefs.GetInt(MutedKey, 0) == 1;

        BuildPool();
        BuildClips();
    }

    private void Update()
    {
        // 导演可能在场景加载后才出现/被替换，惰性重订阅（同 InnPlaytestLog）
        InnDirector current = InnDirector.Instance;
        if (current != director)
        {
            if (director != null)
            {
                director.GuestServed -= HandleGuestServed;
                director.OnDaySettled -= HandleDaySettled;
            }

            director = current;

            if (director != null)
            {
                director.GuestServed += HandleGuestServed;
                director.OnDaySettled += HandleDaySettled;
            }
        }

        if (!configApplied && director != null && director.Config != null)
        {
            ApplyConfig(director.Config);
        }

        // 静音键不受 GameInputGate 管：面板开着也要能关声音
        if (Input.GetKeyDown(MuteKey))
        {
            ToggleMute();
        }

        if (bgmWanted && !bgmStarted && Time.time >= bgmStartAt)
        {
            bgmWanted = false;
            StartBgm();
        }
    }

    private void OnDestroy()
    {
        if (director != null)
        {
            director.GuestServed -= HandleGuestServed;
            director.OnDaySettled -= HandleDaySettled;
        }

        if (instance == this)
        {
            instance = null;
        }
    }

    /// <summary>音量与开局是否放背景乐都从 InnConfig 读，方便 playtest 现场调。</summary>
    private void ApplyConfig(InnConfig config)
    {
        configApplied = true;
        sfxVolume = Mathf.Clamp01(config.sfxVolume);
        bgmVolume = Mathf.Clamp01(config.bgmVolume);
        ApplyVolume();

        if (config.playBgm)
        {
            // 推迟一点再起：16 秒背景乐要算七百万次采样（约几十毫秒），
            // 落在主界面第一帧会明显顿一下，隔 1.5 秒刚好在玩家还没注意的时候
            bgmWanted = true;
            bgmStartAt = Time.time + 1.5f;
        }
    }

    private void ApplyVolume()
    {
        if (bgmSource != null)
        {
            bgmSource.volume = muted ? 0f : bgmVolume;
        }
    }

    private void HandleGuestServed(GuestData data)
    {
        PlayInternal(InnSfx.Coin);
    }

    private void HandleDaySettled(InnDayReport report)
    {
        PlayInternal(InnSfx.Night);
    }

    private void PlayInternal(InnSfx sfx)
    {
        if (muted)
        {
            return;
        }

        AudioClip clip = ClipFor(sfx);
        AudioSource source = NextSource();
        if (clip == null || source == null)
        {
            return;
        }

        source.volume = sfxVolume;
        source.PlayOneShot(clip);
    }

    /// <summary>轮转取一路，优先挑空闲的；全在响就用最早那路（总比没声好）。</summary>
    private AudioSource NextSource()
    {
        for (int i = 0; i < pool.Length; i++)
        {
            int index = (cursor + i) % pool.Length;
            if (pool[index] != null && !pool[index].isPlaying)
            {
                cursor = (index + 1) % pool.Length;
                return pool[index];
            }
        }

        AudioSource fallback = pool[cursor];
        cursor = (cursor + 1) % pool.Length;
        return fallback;
    }

    /// <summary>取（必要时现造）Clip。懒造是为了不让开局承担背景乐那 16 秒采样的计算。</summary>
    private AudioClip ClipFor(InnSfx sfx)
    {
        int index = (int)sfx;
        if (index < 0 || index >= clips.Length)
        {
            return null;
        }

        if (clips[index] == null)
        {
            clips[index] = InnSfxSynth.CreateSfx(sfx);
        }

        return clips[index];
    }

    private void StartBgm()
    {
        if (muted || bgmStarted || bgmSource == null)
        {
            return;
        }

        if (bgmSource.clip == null)
        {
            bgmSource.clip = InnSfxSynth.CreateBgm();
        }

        if (bgmSource.clip == null)
        {
            return;
        }

        bgmStarted = true;
        bgmWanted = false;
        bgmSource.loop = true;
        bgmSource.volume = bgmVolume;
        bgmSource.Play();
    }

    private void StopBgm()
    {
        if (bgmSource != null)
        {
            bgmSource.Stop();
        }
    }

    private void BuildPool()
    {
        for (int i = 0; i < PoolSize; i++)
        {
            GameObject go = new GameObject($"Sfx{i}");
            go.transform.SetParent(transform, false);

            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;        // 全 2D：俯视视角下没有"从哪个方向来"的概念
            source.volume = sfxVolume;
            pool[i] = source;
        }

        GameObject bgmGo = new GameObject("Bgm");
        bgmGo.transform.SetParent(transform, false);

        bgmSource = bgmGo.AddComponent<AudioSource>();
        bgmSource.playOnAwake = false;
        bgmSource.loop = true;
        bgmSource.spatialBlend = 0f;
        bgmSource.volume = bgmVolume;
    }

    private void BuildClips()
    {
        // 音效都很短（<1.4 秒），开局一次性算完，避免第一次听到时卡一下
        for (int i = 0; i < clips.Length; i++)
        {
            clips[i] = InnSfxSynth.CreateSfx((InnSfx)i);
        }
    }
}
