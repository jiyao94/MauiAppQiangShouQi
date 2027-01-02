#if ANDROID
using Android.Content;
using Android.Content.Res;
using Android.Media;
using Android.OS;
#endif

namespace MauiAppQiangShouQi.Services;

public enum GameSound { Step, Buy, Build, Card, Station, Tax, Jail, Rest, SpyEnter, SpyExit, Bankrupt, Rent, Coin, Win }

/// <summary>
/// 背景音乐、音效与点击震动的统一入口。Android 上使用 MediaPlayer / SoundPool / Vibrator，
/// 其他平台保留空实现，避免影响现有构建目标。
/// </summary>
public static class GameAudio
{
    public static bool MusicEnabled { get; private set; } = true;
    public static bool SoundEnabled { get; private set; } = true;
    public static bool VibrationEnabled { get; private set; } = true;

#if ANDROID
    private static readonly object Sync = new();
    private static readonly Dictionary<GameSound, string> SoundFiles = new()
    {
        [GameSound.Step] = "sfx_step.ogg",
        [GameSound.Buy] = "sfx_buy.ogg",
        [GameSound.Build] = "sfx_build.ogg",
        [GameSound.Card] = "sfx_card.ogg",
        [GameSound.Station] = "sfx_station.ogg",
        [GameSound.Tax] = "sfx_tax.ogg",
        [GameSound.Jail] = "sfx_jail.ogg",
        [GameSound.Rest] = "sfx_rest.ogg",
        [GameSound.SpyEnter] = "sfx_spy_enter.ogg",
        [GameSound.SpyExit] = "sfx_spy_exit.ogg",
        [GameSound.Bankrupt] = "sfx_bankrupt.ogg",
        [GameSound.Rent] = "sfx_rent.ogg",
        [GameSound.Coin] = "sfx_coin.ogg",
        [GameSound.Win] = "sfx_win.ogg"
    };
    private static readonly Dictionary<GameSound, int> SoundIds = new();
    private static readonly List<AssetFileDescriptor> OpenDescriptors = new();
    private static MediaPlayer? musicPlayer;
    private static SoundPool? soundPool;
    private static bool pausedForBackground;
    private static bool initialized;
#endif

    public static void Initialize(bool music, bool sound, bool vibration)
    {
        MusicEnabled = music;
        SoundEnabled = sound;
        VibrationEnabled = vibration;
#if ANDROID
        initialized = true;
        if (SoundEnabled)
            EnsureSoundPool();
        if (MusicEnabled)
        {
            if (!pausedForBackground)
                StartMusic();
        }
        else
        {
            PauseMusic();
        }
#endif
    }

    public static void SetMusicEnabled(bool enabled)
    {
        MusicEnabled = enabled;
#if ANDROID
        if (enabled)
        {
            if (!pausedForBackground)
                StartMusic();
        }
        else
        {
            PauseMusic();
        }
#endif
    }

    public static void SetSoundEnabled(bool enabled)
    {
        SoundEnabled = enabled;
#if ANDROID
        if (enabled)
            EnsureSoundPool();
#endif
    }

    public static void SetVibrationEnabled(bool enabled) => VibrationEnabled = enabled;

    public static void Play(GameSound sound)
    {
        if (!SoundEnabled)
            return;
#if ANDROID
        try
        {
            lock (Sync)
            {
                EnsureSoundPool();
                if (soundPool == null || !SoundIds.TryGetValue(sound, out var id))
                    return;
                soundPool.Play(id, 0.85f, 0.85f, 1, 0, 1f);
            }
        }
        catch
        {
            // 音频失败不应影响游戏进行
        }
#endif
    }

    public static void PauseForBackground()
    {
#if ANDROID
        pausedForBackground = true;
        PauseMusic();
#endif
    }

    public static void ResumeForBackground()
    {
#if ANDROID
        pausedForBackground = false;
        if (initialized && MusicEnabled)
            StartMusic();
#endif
    }

    public static void VibrateClick()
    {
        if (!VibrationEnabled)
            return;
#if ANDROID
        try
        {
            var context = Android.App.Application.Context;
            if (context?.GetSystemService(Context.VibratorService) is not Vibrator vibrator)
                return;
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
                vibrator.Vibrate(VibrationEffect.CreateOneShot(18, 140));
            else
#pragma warning disable CA1422
                vibrator.Vibrate(18);
#pragma warning restore CA1422
        }
        catch
        {
            // 没有震动马达或权限时忽略
        }
#endif
    }

#if ANDROID
    private static void EnsureSoundPool()
    {
        if (soundPool != null)
            return;

        try
        {
            var context = Android.App.Application.Context;
            var assets = context?.Assets;
            if (assets == null)
                return;

            var attributes = new AudioAttributes.Builder()
                .SetUsage(AudioUsageKind.Game)
                .SetContentType(AudioContentType.Sonification)
                .Build();
            var pool = new SoundPool.Builder()
                .SetMaxStreams(6)
                .SetAudioAttributes(attributes)
                .Build();
            if (pool == null)
                return;

            soundPool = pool;
            foreach (var pair in SoundFiles)
            {
                try
                {
                    var descriptor = assets.OpenFd(pair.Value);
                    var id = soundPool.Load(descriptor, 1);
                    if (id > 0)
                        SoundIds[pair.Key] = id;
                    OpenDescriptors.Add(descriptor);
                }
                catch
                {
                    // 单个音效缺失时跳过
                }
            }
        }
        catch
        {
            soundPool = null;
        }
    }

    private static void StartMusic()
    {
        lock (Sync)
        {
            try
            {
                if (musicPlayer != null)
                {
                    if (!musicPlayer.IsPlaying)
                        musicPlayer.Start();
                    return;
                }

                var context = Android.App.Application.Context;
                var assets = context?.Assets;
                if (assets == null)
                    return;

                var descriptor = assets.OpenFd("bgm.ogg");
                MediaPlayer? player = null;
                try
                {
                    player = new MediaPlayer();
                    var attributes = new AudioAttributes.Builder()
                        .SetUsage(AudioUsageKind.Game)
                        .SetContentType(AudioContentType.Music)
                        .Build();
                    player.SetAudioAttributes(attributes);
                    player.SetDataSource(descriptor.FileDescriptor, descriptor.StartOffset, descriptor.Length);
                    player.Looping = true;
                    player.SetVolume(0.52f, 0.52f);
                    player.Prepare();
                    descriptor.Dispose();
                    player.Start();
                    musicPlayer = player;
                }
                catch
                {
                    player?.Release();
                    player?.Dispose();
                    descriptor.Dispose();
                    musicPlayer = null;
                }
            }
            catch
            {
                // 背景音乐失败时保持静音
            }
        }
    }

    private static void PauseMusic()
    {
        lock (Sync)
        {
            try
            {
                if (musicPlayer != null && musicPlayer.IsPlaying)
                    musicPlayer.Pause();
            }
            catch
            {
                // 忽略
            }
        }
    }
#endif
}
