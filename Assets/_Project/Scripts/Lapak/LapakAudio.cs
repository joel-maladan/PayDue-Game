using System.Collections.Generic;
using UnityEngine;

namespace PayDue
{
    public enum LapakSfx
    {
        FishGrab,
        FishSplash,
        BaskomReject,
        Tie,
        Release,
        KresekPickup,
        KresekReturn,
        Throw,
        Correct,
        CoinTick,
        QuickTip,
        Streak,
        Wrong,
        Expired,
        RushStart,
        CustomerArrive
    }

    /// <summary>
    /// Satu titik pemutar SFX Lapak (pola sama dengan TrenchAudio). Isi klip di Inspector;
    /// slot kosong memakai bunyi sintetis sementara supaya umpan balik tetap terdengar saat playtest.
    /// Panggil lewat <see cref="Play"/>. Pitch bisa diatur (mis. koin yang makin tinggi berurutan).
    /// </summary>
    public class LapakAudio : MonoBehaviour
    {
        [System.Serializable]
        private class SfxEntry
        {
            public LapakSfx sfx;
            public AudioClip clip;
            [Range(0f, 1f)] public float volume = 0.8f;
        }

        [SerializeField] private List<SfxEntry> clips = new List<SfxEntry>();
        [Tooltip("Kosong = pakai Resources/Lapak/LapakTuning")]
        [SerializeField] private LapakTuning tuning;
        [SerializeField, Min(1)] private int voiceCount = 8;

        private static LapakAudio instance;
        private static readonly Dictionary<LapakSfx, AudioClip> SynthCache = new Dictionary<LapakSfx, AudioClip>();

        private AudioSource[] voices;
        private int nextVoice;

        private LapakTuning Tuning => LapakTuning.Resolve(tuning);

        /// <summary>Pastikan ada satu LapakAudio di scene (dibuat otomatis oleh OrderPopupUI kalau belum ada).</summary>
        public static LapakAudio Ensure(GameObject host)
        {
            if (instance != null) return instance;
            LapakAudio existing = FindAnyObjectByType<LapakAudio>();
            if (existing != null) return existing;
            return host.AddComponent<LapakAudio>();
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(this);
                return;
            }
            instance = this;

            voices = new AudioSource[Mathf.Max(1, voiceCount)];
            for (int i = 0; i < voices.Length; i++)
            {
                AudioSource src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.ignoreListenerPause = true;
                src.spatialBlend = 0f;
                voices[i] = src;
            }
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        public static void Play(LapakSfx sfx, float volumeScale = 1f, float pitch = 1f)
        {
            if (instance == null) return;
            instance.PlayInternal(sfx, volumeScale, pitch);
        }

        private void PlayInternal(LapakSfx sfx, float volumeScale, float pitch)
        {
            float volume = 0.8f;
            AudioClip clip = null;
            for (int i = 0; i < clips.Count; i++)
            {
                if (clips[i] != null && clips[i].sfx == sfx)
                {
                    clip = clips[i].clip;
                    volume = clips[i].volume;
                    break;
                }
            }

            LapakTuning t = Tuning;
            if (clip == null && (t == null || t.synthFallback))
            {
                clip = GetSynth(sfx);
                volume = 0.4f;
            }

            if (clip == null) return;

            AudioSource src = voices[nextVoice];
            nextVoice = (nextVoice + 1) % voices.Length;
            src.pitch = Mathf.Clamp(pitch, 0.25f, 3f);
            src.PlayOneShot(clip, volume * volumeScale * (t != null ? t.sfxVolume : 1f));
        }

        // ─────────────────────── Bunyi sintetis sementara ───────────────────────
        private static AudioClip GetSynth(LapakSfx sfx)
        {
            if (SynthCache.TryGetValue(sfx, out AudioClip c) && c != null) return c;

            switch (sfx)
            {
                case LapakSfx.FishGrab: c = Sweep("grab", 380f, 820f, 0.07f, 0.5f); break;
                case LapakSfx.FishSplash: c = Mix("splash", Noise(0.2f, 0.6f, 900f), SweepData(620f, 210f, 0.16f, 0.45f)); break;
                case LapakSfx.BaskomReject: c = Square("reject", 160f, 0.12f, 0.25f); break;
                case LapakSfx.Tie: c = Mix("tie", Noise(0.09f, 0.55f, 2600f), Concat(new float[Mathf.CeilToInt(0.06f * Rate)], ToneData(520f, 0.09f, 0.6f))); break;
                case LapakSfx.Release: c = Sweep("release", 520f, 190f, 0.22f, 0.45f); break;
                case LapakSfx.KresekPickup: c = Make("pickup", Noise(0.07f, 0.45f, 3200f)); break;
                case LapakSfx.KresekReturn: c = Sweep("return", 600f, 420f, 0.08f, 0.35f); break;
                case LapakSfx.Throw: c = Make("throw", Noise(0.22f, 0.4f, 700f)); break;
                case LapakSfx.Correct: c = Arp("correct", new[] { 784f, 988f, 1319f, 1568f }, 0.07f); break;
                case LapakSfx.CoinTick: c = Ping("coin", 1975f, 0.16f); break;
                case LapakSfx.QuickTip: c = Arp("tip", new[] { 1319f, 1760f }, 0.06f); break;
                case LapakSfx.Streak: c = Arp("streak", new[] { 880f, 1109f, 1319f, 1760f, 2217f }, 0.045f); break;
                case LapakSfx.Wrong: c = Square("wrong", 120f, 0.32f, 0.35f); break;
                case LapakSfx.Expired: c = Sweep("expired", 420f, 140f, 0.4f, 0.45f); break;
                case LapakSfx.RushStart: c = Arp("rush", new[] { 988f, 784f, 988f, 784f }, 0.08f); break;
                case LapakSfx.CustomerArrive: c = Arp("arrive", new[] { 1175f, 1568f }, 0.07f); break;
            }

            SynthCache[sfx] = c;
            return c;
        }

        private const int Rate = 22050;

        private static AudioClip Make(string name, float[] data)
        {
            AudioClip clip = AudioClip.Create("lapak_synth_" + name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static float[] ToneData(float freq, float dur, float amp)
        {
            int n = Mathf.CeilToInt(dur * Rate);
            float[] d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float env = 1f - (float)i / n;
                d[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * env * amp;
            }
            return d;
        }

        private static AudioClip Ping(string name, float freq, float dur)
        {
            int n = Mathf.CeilToInt(dur * Rate);
            float[] d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float env = Mathf.Exp(-t * 22f) * Mathf.Clamp01(t * 400f);
                d[i] = (Mathf.Sin(2f * Mathf.PI * freq * t) + 0.35f * Mathf.Sin(2f * Mathf.PI * freq * 2.76f * t)) * env * 0.55f;
            }
            return Make(name, d);
        }

        private static float[] SweepData(float from, float to, float dur, float amp)
        {
            int n = Mathf.CeilToInt(dur * Rate);
            float[] d = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float k = (float)i / n;
                phase += 2f * Mathf.PI * Mathf.Lerp(from, to, k) / Rate;
                d[i] = Mathf.Sin(phase) * (1f - k) * amp;
            }
            return d;
        }

        private static AudioClip Sweep(string name, float from, float to, float dur, float amp)
        {
            return Make(name, SweepData(from, to, dur, amp));
        }

        private static AudioClip Square(string name, float freq, float dur, float amp)
        {
            int n = Mathf.CeilToInt(dur * Rate);
            float[] d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float env = 1f - (float)i / n;
                float s = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * freq * t)) + 0.5f * Mathf.Sign(Mathf.Sin(2f * Mathf.PI * freq * 1.5f * t));
                d[i] = s * env * amp * 0.6f;
            }
            return Make(name, d);
        }

        private static float[] Noise(float dur, float amp, float lowpassHz)
        {
            int n = Mathf.CeilToInt(dur * Rate);
            float[] d = new float[n];
            float y = 0f;
            float a = Mathf.Clamp01(2f * Mathf.PI * lowpassHz / Rate);
            for (int i = 0; i < n; i++)
            {
                float env = Mathf.Pow(1f - (float)i / n, 1.8f);
                y += a * ((Random.value * 2f - 1f) - y);
                d[i] = Mathf.Clamp(y * 2.5f, -1f, 1f) * env * amp;
            }
            return d;
        }

        private static float[] Concat(float[] a, float[] b)
        {
            float[] d = new float[a.Length + b.Length];
            a.CopyTo(d, 0);
            b.CopyTo(d, a.Length);
            return d;
        }

        private static AudioClip Mix(string name, float[] a, float[] b)
        {
            int n = Mathf.Max(a.Length, b.Length);
            float[] d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float v = (i < a.Length ? a[i] : 0f) + (i < b.Length ? b[i] : 0f);
                d[i] = Mathf.Clamp(v, -1f, 1f);
            }
            return Make(name, d);
        }

        private static AudioClip Arp(string name, float[] freqs, float stepDur)
        {
            int step = Mathf.CeilToInt(stepDur * Rate);
            float[] d = new float[step * freqs.Length];
            for (int s = 0; s < freqs.Length; s++)
            {
                for (int i = 0; i < step; i++)
                {
                    float t = (float)i / Rate;
                    float env = 1f - (float)i / step;
                    d[s * step + i] = Mathf.Sin(2f * Mathf.PI * freqs[s] * t) * env * 0.5f;
                }
            }
            return Make(name, d);
        }
    }
}
