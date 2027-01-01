using System;
using UnityEngine;

/// <summary>
/// Procedural sound effects + a procedurally synthesised pastel BGM loop (no audio files needed).
/// SFX and BGM are independent (SettingsStore: BGM/SFX toggles + volumes, seq 645 #8).
/// Device silent / vibrate ringer modes damp or mute playback unless a headset is connected
/// (seq 645 / §B-8 safe best-effort via Android AudioManager, wrapped in try/catch).
/// </summary>
public class SoundFx : MonoBehaviour
{
    [SerializeField] private float masterVolume = 0.8f;
    [SerializeField] private float bgmMasterVolume = 0.55f;

    private AudioSource sfxSource;
    private AudioSource bgmSource;
    private AudioClip coinClip;
    private AudioClip buttonClip;
    private AudioClip crashClip;
    private AudioClip heartClip;
    private AudioClip jumpClip;
    private AudioClip feverClip;
    private AudioClip bgmClip;

    private float deviceScale = 1f;
    private float deviceCheckTimer;
    private int lastRinger = 2;
    private bool lastHeadset;
    private string lastAudioLogLine = "";

    private void Awake()
    {
        sfxSource = GetComponent<AudioSource>();
        if (sfxSource == null)
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
        }
        sfxSource.playOnAwake = false;
        sfxSource.loop = false;
        sfxSource.spatialBlend = 0f;
        sfxSource.volume = 1f;
        sfxSource.ignoreListenerPause = true;

        bgmSource = gameObject.AddComponent<AudioSource>();
        bgmSource.playOnAwake = false;
        bgmSource.loop = true;
        bgmSource.spatialBlend = 0f;
        bgmSource.volume = 0f;
        bgmSource.ignoreListenerPause = true;
        bgmSource.priority = 64;

        // Coin: bright rising "ding" (587 Hz -> 1175 Hz).
        coinClip = Synthesize("SfxCoinDing", 0.30f, 587.33f, 1174.66f, 0.55f, 0.004f, 14f, 0.5f);
        // Button: short cute "pop" (660 Hz -> 990 Hz).
        buttonClip = Synthesize("SfxButtonPop", 0.14f, 660f, 990f, 0.42f, 0.003f, 26f, 0.65f);
        // Crash: low descending "bonk" (220 Hz -> 70 Hz).
        crashClip = Synthesize("SfxCrashBonk", 0.42f, 220f, 70f, 0.70f, 0.006f, 9f, 0.85f);
        // Heart loss: descending chirp (440 Hz -> 260 Hz).
        heartClip = Synthesize("SfxHeartLoss", 0.22f, 440f, 260f, 0.5f, 0.004f, 13f, 0.25f);
        // Jump: quick rising "boing" (480 Hz -> 920 Hz).
        jumpClip = Synthesize("SfxJumpBoing", 0.16f, 480f, 920f, 0.45f, 0.004f, 16f, 0.22f);
        // Fever start: sparkly rising fanfare (660 Hz -> 1320 Hz).
        feverClip = Synthesize("SfxFeverStart", 0.46f, 660f, 1320f, 0.50f, 0.005f, 5f, 0.35f);

        bgmClip = SynthesizePastelBgm();
        if (bgmSource != null)
        {
            bgmSource.clip = bgmClip;
        }

        RefreshDeviceAudioMode();
        ApplyVolumes();
    }

    private void Start()
    {
        EnsureBgmPlaying();
        ApplyVolumes();
        LogAudioStateIfChanged();
    }

    private void Update()
    {
        deviceCheckTimer -= Time.unscaledDeltaTime;
        if (deviceCheckTimer <= 0f)
        {
            deviceCheckTimer = 1f;
            RefreshDeviceAudioMode();
            // v1.1.2 #11: if the OS/another app stopped BGM while the ringer/notification bar changed,
            // restart it on the next tick instead of leaving the game silent until relaunch.
            EnsureBgmPlaying();
            LogAudioStateIfChanged();
        }
        ApplyVolumes();
    }

    // v1.1.2 #11: phone notification-bar silent-mode off / returning from background restores audio.
    private void OnApplicationPause(bool paused)
    {
        if (!paused)
        {
            RefreshAudioNow();
        }
    }

    private void OnApplicationFocus(bool focus)
    {
        if (focus)
        {
            RefreshAudioNow();
        }
    }

    /// <summary>Starts the BGM loop again whenever it has been stopped (audio focus loss, ringer change, etc.).</summary>
    public void EnsureBgmPlaying()
    {
        if (bgmSource != null && bgmSource.clip != null && !bgmSource.isPlaying)
        {
            bgmSource.Play();
        }
    }

    /// <summary>Immediately re-reads the device ringer/headset state, applies volumes and restarts BGM if needed.
    /// Called on app resume/focus, the pause-menu resume button and the BGM/SFX setting toggles (v1.1.2 #11).</summary>
    public void RefreshAudioNow()
    {
        RefreshDeviceAudioMode();
        ApplyVolumes();
        EnsureBgmPlaying();
        LogAudioStateIfChanged();
    }

    /// <summary>One-line diagnostic whenever the ringer/headset/device scale/BGM playing state changes.</summary>
    private void LogAudioStateIfChanged()
    {
        if (bgmSource == null)
        {
            return;
        }
        string line = $"[SoundFx] ringer={lastRinger} headset={lastHeadset} scale={deviceScale:F2} bgmOn={SettingsStore.BgmOn} bgmPlaying={bgmSource.isPlaying} vol={bgmSource.volume:F2}";
        if (line != lastAudioLogLine)
        {
            lastAudioLogLine = line;
            Debug.Log(line);
        }
    }

    /// <summary>Applies the BGM toggle/volume (SFX volume is applied per PlayOneShot).</summary>
    public void ApplyVolumes()
    {
        if (bgmSource == null)
        {
            return;
        }
        float bgmVol = SettingsStore.BgmOn
            ? SettingsStore.BgmVolume * masterVolume * bgmMasterVolume * deviceScale
            : 0f;
        bgmSource.volume = Mathf.Clamp01(bgmVol);
    }

    private static AudioClip Synthesize(string name, float duration, float startHz, float endHz, float amplitude, float attack, float decay, float squareMix)
    {
        const int sampleRate = 44100;
        int sampleCount = Mathf.Max(1, Mathf.CeilToInt(sampleRate * duration));
        float[] samples = new float[sampleCount];
        double phase = 0d;

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / sampleRate;
            float u = Mathf.Clamp01(t / duration);
            float frequency = Mathf.Lerp(startHz, endHz, u);
            phase += 2d * System.Math.PI * frequency / sampleRate;

            float sine = Mathf.Sin((float)phase);
            float square = Mathf.Sign(sine);
            // Soft second harmonic gives the "ding" a sparkle.
            float harmonic = Mathf.Sin((float)phase * 2f) * 0.18f * (1f - u);
            float wave = sine * (1f - squareMix) + square * squareMix * 0.55f + harmonic;

            float envelope = Mathf.Min(1f, t / Mathf.Max(0.0005f, attack)) * Mathf.Exp(-decay * t);
            // Tiny fade-out at the end to avoid clicks.
            float tail = Mathf.Clamp01((duration - t) / 0.012f);
            samples[i] = Mathf.Clamp(wave * envelope * tail * amplitude, -1f, 1f);
        }

        AudioClip clip = AudioClip.Create(name, sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static void AddTone(float[] buffer, int sampleRate, float startTime, float duration, float freq, float amplitude, float decay, float harmonic)
    {
        int start = Mathf.Max(0, Mathf.RoundToInt(startTime * sampleRate));
        int count = Mathf.RoundToInt(duration * sampleRate);
        double phase = 0d;
        for (int i = 0; i < count; i++)
        {
            int idx = start + i;
            if (idx >= buffer.Length)
            {
                break;
            }
            float t = (float)i / sampleRate;
            phase += 2d * System.Math.PI * freq / sampleRate;
            float sine = Mathf.Sin((float)phase);
            float h2 = Mathf.Sin((float)phase * 2f) * 0.22f * harmonic;
            float h3 = Mathf.Sin((float)phase * 3f) * 0.10f * harmonic;
            float attack = Mathf.Min(1f, t / 0.012f);
            float tail = Mathf.Clamp01((duration - t) / 0.03f);
            float env = attack * tail * Mathf.Exp(-decay * t);
            buffer[idx] += (sine + h2 + h3) * env * amplitude;
        }
    }

    /// <summary>Lightweight pastel chiptune loop (C-G-Am-F, 112 bpm, 8 bars) synthesised at runtime — no license needed.</summary>
    private static AudioClip SynthesizePastelBgm()
    {
        const int sampleRate = 44100;
        const float bpm = 112f;
        float beat = 60f / bpm;
        const int totalBeats = 32;
        float duration = beat * totalBeats;
        int sampleCount = Mathf.Max(1, Mathf.CeilToInt(sampleRate * duration));
        float[] samples = new float[sampleCount];

        // Bar roots (Hz): C4, G3, A3, F3 -> 8 bars (2 rounds) with triads.
        float[] roots = new float[] { 261.63f, 196.00f, 220.00f, 174.61f };
        int[][] chords = new int[][]
        {
            new int[] { 0, 4, 7 },
            new int[] { 0, 4, 7 },
            new int[] { 0, 3, 7 },
            new int[] { 0, 4, 7 }
        };
        // C major pentatonic melody in eighth notes (semitone offsets from C5, -1 = rest), 8 bars x 8 steps.
        int[] melody =
        {
            0, -1, 2, 4, 7, -1, 4, 2,
            0, -1, 2, 4, 9, -1, 7, 4,
            2, -1, 4, 7, 9, -1, 7, 4,
            0, 2, 4, -1, 2, 0, -1, -1,
            0, -1, 2, 4, 7, -1, 9, 7,
            4, -1, 7, 9, 12, -1, 9, 7,
            7, 4, 2, -1, 4, 2, 0, -1,
            2, 4, 7, 9, 12, 9, 7, 0
        };

        for (int bar = 0; bar < 8; bar++)
        {
            float root = roots[bar % 4];
            int[] chord = chords[bar % 4];
            float barStart = bar * 4f * beat;

            // Bass on beats 1 and 3 (soft sine, one octave below the root).
            AddTone(samples, sampleRate, barStart, beat * 1.8f, root * 0.5f, 0.16f, 2.2f, 0.15f);
            AddTone(samples, sampleRate, barStart + beat * 2f, beat * 1.8f, root * 0.5f, 0.13f, 2.2f, 0.15f);

            // Arpeggio on eighth notes (soft triangle-ish via low harmonic mix).
            for (int e = 0; e < 8; e++)
            {
                int tone = chord[e % chord.Length];
                float freq = root * Mathf.Pow(2f, tone / 12f) * (e % 4 == 3 ? 2f : 1f);
                AddTone(samples, sampleRate, barStart + e * beat * 0.5f, beat * 0.55f, freq, 0.080f, 6.5f, 0.35f);
            }

            // Melody (C5 pentatonic).
            for (int e = 0; e < 8; e++)
            {
                int semis = melody[bar * 8 + e];
                if (semis < 0)
                {
                    continue;
                }
                float freq = 523.25f * Mathf.Pow(2f, semis / 12f);
                AddTone(samples, sampleRate, barStart + e * beat * 0.5f, beat * 0.75f, freq, 0.115f, 4.2f, 0.45f);
            }
        }

        for (int i = 0; i < sampleCount; i++)
        {
            samples[i] = Mathf.Clamp(samples[i], -1f, 1f);
        }
        // Smooth the loop seam so the wrapped playback does not click.
        int fade = sampleRate / 50;
        for (int i = 0; i < fade && i < sampleCount; i++)
        {
            float k = i / (float)fade;
            samples[i] *= k;
            samples[sampleCount - 1 - i] *= k;
        }

        AudioClip clip = AudioClip.Create("BgmPastelLoop", sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    /// <summary>
    /// Android ringer mode check: silent -> mute, vibrate -> dampen (35%), normal -> full.
    /// A connected wired/BT headset keeps full volume. Any failure falls back to full volume.
    /// </summary>
    private void RefreshDeviceAudioMode()
    {
        if (Application.platform != RuntimePlatform.Android)
        {
            lastRinger = 2;
            lastHeadset = false;
            deviceScale = 1f;
            return;
        }
        try
        {
            using (AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
            using (AndroidJavaObject audio = activity.Call<AndroidJavaObject>("getSystemService", "audio"))
            {
                if (audio == null)
                {
                    lastRinger = 2;
                    lastHeadset = false;
                    deviceScale = 1f;
                    return;
                }
                int ringer = audio.Call<int>("getRingerMode"); // 0 = silent, 1 = vibrate, 2 = normal
                bool headset = false;
                try
                {
                    headset = audio.Call<bool>("isWiredHeadsetOn") || audio.Call<bool>("isBluetoothA2dpOn");
                }
                catch (Exception)
                {
                    headset = false;
                }
                lastRinger = ringer;
                lastHeadset = headset;
                if (headset)
                {
                    deviceScale = 1f;
                }
                else if (ringer == 0)
                {
                    deviceScale = 0f;
                }
                else if (ringer == 1)
                {
                    deviceScale = 0.35f;
                }
                else
                {
                    deviceScale = 1f;
                }
            }
        }
        catch (Exception e)
        {
            deviceScale = 1f;
            Debug.LogWarning("[SoundFx] ringer mode check skipped: " + e.Message);
        }
    }

    public void PlayCoin()
    {
        Play(coinClip, 0.80f);
    }

    public void PlayButton()
    {
        Play(buttonClip, 0.75f);
    }

    public void PlayCrash()
    {
        Play(crashClip, 0.95f);
    }

    public void PlayHeartLoss()
    {
        Play(heartClip, 0.75f);
    }

    public void PlayJump()
    {
        Play(jumpClip, 0.70f);
    }

    public void PlayFever()
    {
        Play(feverClip, 0.90f);
    }

    private void Play(AudioClip clip, float scale)
    {
        if (sfxSource == null || clip == null)
        {
            return;
        }
        if (!SettingsStore.SfxOn)
        {
            return;
        }
        float vol = Mathf.Clamp01(scale * masterVolume * SettingsStore.SfxVolume * deviceScale);
        if (vol <= 0.0001f)
        {
            return;
        }
        sfxSource.PlayOneShot(clip, vol);
    }
}
