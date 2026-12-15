using System.Collections.Generic;
using UnityEngine;

namespace PayDue
{
    public enum TrenchSfx
    {
        Boost,
        Crash,
        Bump,
        MineExplode,
        SensorBlink,
        SonarPing,
        KeyPickup,
        PuzzleClick,
        PuzzleTok,
        DoorExplode,
        ChainBreak,
        FishCatch,
        HullDestroyed
    }

    /// <summary>
    /// Satu titik pemutar SFX dan musik The Trench. Isi klip di Inspector (May kumpulkan, Radja pasang);
    /// slot yang kosong memakai bunyi sintetis sementara supaya umpan balik tetap terdengar saat playtest.
    /// Panggil lewat <see cref="Play"/> dari komponen mana pun.
    /// </summary>
    public class TrenchAudio : MonoBehaviour
    {
        [System.Serializable]
        private class SfxEntry
        {
            public TrenchSfx sfx;
            public AudioClip clip;
            [Range(0f, 1f)] public float volume = 0.8f;
        }

        [SerializeField] private List<SfxEntry> clips = new List<SfxEntry>();
        [Tooltip("Musik latar The Trench (kosong = tanpa musik).")]
        [SerializeField] private AudioClip music;
        [SerializeField, Range(0f, 1f)] private float musicVolume = 0.5f;
        [Tooltip("Pakai bunyi sintetis untuk slot SFX yang kosong.")]
        [SerializeField] private bool synthFallback = true;

        private static TrenchAudio instance;
        private static readonly Dictionary<TrenchSfx, AudioClip> SynthCache = new Dictionary<TrenchSfx, AudioClip>();

        private AudioSource sfxSource;
        private AudioSource musicSource;

        private void Awake()
        {
            instance = this;
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.ignoreListenerPause = true;

            if (music != null)
            {
                musicSource = gameObject.AddComponent<AudioSource>();
                musicSource.clip = music;
                musicSource.loop = true;
                musicSource.volume = musicVolume;
                musicSource.Play();
            }
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        public static void Play(TrenchSfx sfx, float volumeScale = 1f)
        {
            if (instance == null) return;
            instance.PlayInternal(sfx, volumeScale);
        }

        private void PlayInternal(TrenchSfx sfx, float volumeScale)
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

            if (clip == null && synthFallback)
            {
                clip = GetSynth(sfx);
                volume = 0.35f;
            }

            if (clip != null) sfxSource.PlayOneShot(clip, volume * volumeScale);
        }

        // ─────────────────────── Bunyi sintetis sementara ───────────────────────
        private static AudioClip GetSynth(TrenchSfx sfx)
        {
            if (SynthCache.TryGetValue(sfx, out AudioClip c) && c != null) return c;

            switch (sfx)
            {
                case TrenchSfx.Boost: c = Sweep("boost", 220f, 520f, 0.22f, 0.25f); break;
                case TrenchSfx.Crash: c = Noise("crash", 0.35f, 0.9f, 90f); break;
                case TrenchSfx.Bump: c = Tone("bump", 110f, 0.09f, 0.5f); break;
                case TrenchSfx.MineExplode: c = Noise("mine", 0.6f, 1f, 60f); break;
                case TrenchSfx.SensorBlink: c = Tone("blink", 1320f, 0.06f, 0.4f); break;
                case TrenchSfx.SonarPing: c = Ping("ping", 980f, 0.9f); break;
                case TrenchSfx.KeyPickup: c = Arp("key", new[] { 660f, 880f, 1320f }, 0.09f); break;
                case TrenchSfx.PuzzleClick: c = Tone("klik", 1800f, 0.05f, 0.7f); break;
                case TrenchSfx.PuzzleTok: c = Tone("tok", 180f, 0.1f, 0.8f); break;
                case TrenchSfx.DoorExplode: c = Noise("door", 1.4f, 1f, 40f); break;
                case TrenchSfx.ChainBreak: c = Arp("chain", new[] { 1200f, 900f, 1500f, 700f }, 0.05f); break;
                case TrenchSfx.FishCatch: c = Arp("fish", new[] { 880f, 1175f }, 0.06f); break;
                case TrenchSfx.HullDestroyed: c = Noise("destroyed", 0.9f, 1f, 50f); break;
            }

            SynthCache[sfx] = c;
            return c;
        }

        private const int Rate = 22050;

        private static AudioClip Make(string name, float[] data)
        {
            AudioClip clip = AudioClip.Create("synth_" + name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip Tone(string name, float freq, float dur, float amp)
        {
            int n = Mathf.CeilToInt(dur * Rate);
            float[] d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float env = 1f - (float)i / n;
                d[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * env * amp;
            }
            return Make(name, d);
        }

        private static AudioClip Ping(string name, float freq, float dur)
        {
            int n = Mathf.CeilToInt(dur * Rate);
            float[] d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float env = Mathf.Exp(-t * 5f) * Mathf.Clamp01(t * 200f);
                d[i] = (Mathf.Sin(2f * Mathf.PI * freq * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * freq * 2.01f * t)) * env * 0.6f;
            }
            return Make(name, d);
        }

        private static AudioClip Sweep(string name, float from, float to, float dur, float amp)
        {
            int n = Mathf.CeilToInt(dur * Rate);
            float[] d = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float k = (float)i / n;
                phase += 2f * Mathf.PI * Mathf.Lerp(from, to, k) / Rate;
                d[i] = Mathf.Sin(phase) * (1f - k) * amp + (Random.value * 2f - 1f) * 0.1f * (1f - k);
            }
            return Make(name, d);
        }

        private static AudioClip Noise(string name, float dur, float amp, float lowpassHz)
        {
            int n = Mathf.CeilToInt(dur * Rate);
            float[] d = new float[n];
            float y = 0f;
            float a = Mathf.Clamp01(2f * Mathf.PI * lowpassHz * 8f / Rate);
            for (int i = 0; i < n; i++)
            {
                float env = Mathf.Pow(1f - (float)i / n, 2.2f);
                y += a * ((Random.value * 2f - 1f) - y);
                d[i] = Mathf.Clamp(y * 3f, -1f, 1f) * env * amp;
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
