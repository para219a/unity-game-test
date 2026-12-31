using UnityEngine;

/// <summary>
/// Procedural sound effects synthesized at runtime (no audio files needed).
/// Wired through a single AudioSource with PlayOneShot.
/// </summary>
public class SoundFx : MonoBehaviour
{
    [SerializeField] private float masterVolume = 0.8f;

    private AudioSource source;
    private AudioClip coinClip;
    private AudioClip buttonClip;
    private AudioClip crashClip;
    private AudioClip heartClip;

    private void Awake()
    {
        source = GetComponent<AudioSource>();
        if (source == null)
        {
            source = gameObject.AddComponent<AudioSource>();
        }

        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;
        source.volume = 1f;
        source.ignoreListenerPause = true;

        // Coin: bright rising "ding" (587 Hz -> 1175 Hz).
        coinClip = Synthesize("SfxCoinDing", 0.30f, 587.33f, 1174.66f, 0.55f, 0.004f, 14f, 0.5f);
        // Button: short cute "pop" (660 Hz -> 990 Hz).
        buttonClip = Synthesize("SfxButtonPop", 0.14f, 660f, 990f, 0.42f, 0.003f, 26f, 0.65f);
        // Crash: low descending "bonk" (220 Hz -> 70 Hz).
        crashClip = Synthesize("SfxCrashBonk", 0.42f, 220f, 70f, 0.70f, 0.006f, 9f, 0.85f);
        // Heart loss: descending chirp (440 Hz -> 260 Hz).
        heartClip = Synthesize("SfxHeartLoss", 0.22f, 440f, 260f, 0.5f, 0.004f, 13f, 0.25f);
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

    private void Play(AudioClip clip, float scale)
    {
        if (source == null || clip == null)
        {
            return;
        }
        source.PlayOneShot(clip, Mathf.Clamp01(scale * masterVolume));
    }
}
