using System;
using System.Collections.Generic;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Animasi renang prosedural untuk sprite ikan yang tidak punya sprite-sheet.
    /// Semua deformasi dikerjakan di shader "PayDue/2D/PixelLitSprite2D" (lihat PayDueSwimDeform.hlsl);
    /// script ini hanya mengirim parameter per renderer lewat MaterialPropertyBlock.
    ///
    /// - Liuk badan (UV wave): gelombang S merambat kepala -> ekor, pixel-perfect per kolom texel.
    ///   Kecepatan & besar liuk mengikuti SwimMode, transisinya di-smooth.
    /// - Tilt (khusus renderer utama): mendongak/menunduk mengikuti arah renang, berputar di titik kepala.
    /// - Berbalik: lebar sprite menyempit ke 0 lalu melebar lagi ke arah baru.
    ///
    /// Hanya transform visual di GPU yang berubah: collider, shadow, light, dan transform object tetap diam.
    /// </summary>
    [DisallowMultipleComponent]
    public class FishSwimVisual : MonoBehaviour
    {
        public enum SwimMode
        {
            Idle,
            Swim,
            Fast,
            Struggle,
            Pulled
        }

        [Serializable]
        public struct WavePreset
        {
            [Tooltip("Tinggi gelombang dalam texel sprite (1 = geser 1 piksel art)")]
            public float amplitude;
            [Tooltip("Jumlah kibasan per detik")]
            public float frequency;
            [Tooltip("Seberapa cepat tilt mengejar sudut target (makin besar makin responsif)")]
            public float tiltSharpness;

            public WavePreset(float amplitude, float frequency, float tiltSharpness)
            {
                this.amplitude = amplitude;
                this.frequency = frequency;
                this.tiltSharpness = tiltSharpness;
            }
        }

        private const string SwimShaderName = "PayDue/2D/PixelLitSprite2D";

        private static readonly int WaveAmpId = Shader.PropertyToID("_SwimWaveAmp");
        private static readonly int WavePhaseId = Shader.PropertyToID("_SwimWavePhase");
        private static readonly int WaveCountId = Shader.PropertyToID("_SwimWaveCount");
        private static readonly int WaveDirId = Shader.PropertyToID("_SwimWaveDir");
        private static readonly int WaveRowPhaseId = Shader.PropertyToID("_SwimWaveRowPhase");
        private static readonly int PixelSnapId = Shader.PropertyToID("_SwimPixelSnap");
        private static readonly int TiltId = Shader.PropertyToID("_SwimTilt");
        private static readonly int TurnScaleId = Shader.PropertyToID("_SwimTurnScale");
        private static readonly int PivotId = Shader.PropertyToID("_SwimPivotWS");

        // ─────────────────────── INSPECTOR ───────────────────────
        [Header("Liuk Badan (UV Wave)")]
        [Tooltip("Jumlah lekukan sepanjang lebar sprite. 1 = bentuk S.")]
        [SerializeField, Min(0f)] private float waveCount = 1f;
        [Tooltip("Geser tiap kolom per texel utuh (pixel-perfect). Matikan untuk kurva lebih halus (muncul mixel).")]
        [SerializeField] private bool pixelSnap = true;
        [Tooltip("Pengali amplitudo global untuk ikan ini")]
        [SerializeField, Min(0f)] private float amplitudeMultiplier = 1f;
        [Tooltip("Kecepatan transisi liuk saat ganti state (makin besar makin cepat)")]
        [SerializeField, Min(0.1f)] private float modeBlendSpeed = 4f;
        [SerializeField] private SwimMode startMode = SwimMode.Swim;

        [Header("Preset per State (amplitude texel, frequency Hz, tilt sharpness)")]
        [SerializeField] private WavePreset idle = new WavePreset(0.8f, 0.7f, 2.5f);
        [SerializeField] private WavePreset swim = new WavePreset(1.5f, 1.6f, 6f);
        [SerializeField] private WavePreset fast = new WavePreset(2.2f, 3.2f, 8f);
        [SerializeField] private WavePreset struggle = new WavePreset(2.6f, 4.8f, 14f);
        [SerializeField] private WavePreset pulled = new WavePreset(2.0f, 4.0f, 10f);

        [Header("Tilt (hanya renderer utama / FishNPC)")]
        [SerializeField] private bool enableTilt = true;
        [SerializeField, Range(0f, 80f)] private float maxTiltAngle = 35f;
        [Tooltip("Posisi titik putar kepala, diukur dari pusat sprite ke arah kepala, sebagai proporsi lebar sprite")]
        [SerializeField, Range(0f, 0.5f)] private float headPivotFraction = 0.3f;

        [Header("Berbalik Arah")]
        [Tooltip("Animasi berbalik (sprite menipis lalu dicerminkan). Dimatikan: ikan berbalik dengan mirror instan.")]
        [SerializeField] private bool animateTurn = false;
        [SerializeField, Min(0.01f)] private float turnDuration = 0.15f;

        // ─────────────────────── RUNTIME ───────────────────────
        private class Entry
        {
            public SpriteRenderer renderer;
            public float phaseOffset;
            public float rowPhase;
            public float ampScale;
            public bool headFacesRight;
            public bool isMain;
        }

        private readonly List<Entry> entries = new List<Entry>();
        private MaterialPropertyBlock mpb;
        private Entry mainEntry;

        private SwimMode mode;
        private float curAmp;
        private float curFreq;
        private float curTiltSharpness;
        private float basePhase;

        private Vector2 heading = Vector2.right;
        private float pitchDeg;           // + = kepala naik (dalam frame ikan)
        private bool targetFlipX;
        private bool hasTargetFlip;
        private bool turning;
        private float turnT;

        public SwimMode Mode => mode;

        private void Awake()
        {
            mpb = new MaterialPropertyBlock();
            mode = startMode;
            WavePreset p = GetPreset(mode);
            curAmp = p.amplitude;
            curFreq = p.frequency;
            curTiltSharpness = p.tiltSharpness;
            basePhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
        }

        private void Start()
        {
            // Fallback: kalau tidak ada script yang mendaftarkan renderer, ambil semua sprite ikan di bawah object ini.
            if (entries.Count > 0) return;

            SpriteRenderer[] found = GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < found.Length; i++)
            {
                AddRenderer(found[i], true);
            }
        }

        private void OnDisable()
        {
            for (int i = 0; i < entries.Count; i++)
            {
                ResetRenderer(entries[i].renderer);
            }
        }

        // ─────────────────────── PUBLIC API ───────────────────────
        /// <summary>Renderer utama: dapat liuk + tilt + animasi berbalik.</summary>
        public void SetMainRenderer(SpriteRenderer sr, bool spriteHeadFacesRight)
        {
            if (sr == null) return;

            Entry e = FindEntry(sr) ?? AddEntry(sr, spriteHeadFacesRight, 0f, 1f);
            if (e == null) return;

            if (mainEntry != null) mainEntry.isMain = false;
            e.isMain = true;
            e.headFacesRight = spriteHeadFacesRight;
            mainEntry = e;

            targetFlipX = sr.flipX;
            hasTargetFlip = true;
        }

        /// <summary>Daftarkan sprite yang ikut meliuk. rowPhase (radian) > 0 untuk sprite gerombolan.</summary>
        public void AddRenderer(SpriteRenderer sr, bool spriteHeadFacesRight, float rowPhase = 0f, float ampScale = 1f)
        {
            AddEntry(sr, spriteHeadFacesRight, rowPhase, ampScale);
        }

        private Entry AddEntry(SpriteRenderer sr, bool spriteHeadFacesRight, float rowPhase, float ampScale)
        {
            if (sr == null || !UsesSwimShader(sr)) return null;
            Entry existing = FindEntry(sr);
            if (existing != null) return existing;

            Entry e = new Entry
            {
                renderer = sr,
                phaseOffset = entries.Count == 0 ? 0f : UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                rowPhase = rowPhase,
                ampScale = ampScale,
                headFacesRight = spriteHeadFacesRight
            };
            entries.Add(e);
            return e;
        }

        public void SetMode(SwimMode newMode)
        {
            mode = newMode;
        }

        /// <summary>Arah renang (world) untuk tilt. Tidak perlu dinormalisasi.</summary>
        public void SetHeading(Vector2 dir)
        {
            if (dir.sqrMagnitude > 0.0001f) heading = dir;
        }

        /// <summary>flipX tujuan renderer utama; perubahannya dianimasikan (berbalik).</summary>
        public void SetTargetFlipX(bool flipX)
        {
            targetFlipX = flipX;
            hasTargetFlip = true;

            if (mainEntry == null || mainEntry.renderer == null)
            {
                return;
            }

            if (!animateTurn || !isActiveAndEnabled)
            {
                mainEntry.renderer.flipX = flipX;
            }
        }

        // ─────────────────────── UPDATE ───────────────────────
        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            WavePreset target = GetPreset(mode);
            float k = 1f - Mathf.Exp(-modeBlendSpeed * dt);
            curAmp = Mathf.Lerp(curAmp, target.amplitude, k);
            curFreq = Mathf.Lerp(curFreq, target.frequency, k);
            curTiltSharpness = Mathf.Lerp(curTiltSharpness, target.tiltSharpness, k);

            // Fase di-integrasi (bukan time * freq) supaya ganti frekuensi tidak bikin liuk melompat.
            basePhase = Mathf.Repeat(basePhase + (Mathf.PI * 2f * curFreq * dt), Mathf.PI * 2f * 64f);

            float turnScale = UpdateTurn(dt);
            UpdatePitch(dt);

            for (int i = entries.Count - 1; i >= 0; i--)
            {
                Entry e = entries[i];
                if (e.renderer == null)
                {
                    entries.RemoveAt(i);
                    if (e == mainEntry) mainEntry = null;
                    continue;
                }

                ApplyToRenderer(e, turnScale);
            }
        }

        private float UpdateTurn(float dt)
        {
            if (mainEntry == null || mainEntry.renderer == null || !hasTargetFlip) return 1f;

            SpriteRenderer sr = mainEntry.renderer;

            if (!animateTurn)
            {
                sr.flipX = targetFlipX;
                turning = false;
                return 1f;
            }

            if (!turning && sr.flipX != targetFlipX)
            {
                turning = true;
                turnT = 0f;
            }

            if (!turning) return 1f;

            turnT += dt / turnDuration;
            if (turnT >= 0.5f && sr.flipX != targetFlipX)
            {
                sr.flipX = targetFlipX; // ganti arah tepat saat lebar sprite = 0
            }

            if (turnT >= 1f)
            {
                turning = false;
                turnT = 0f;
                return 1f;
            }

            // 1 -> 0 -> 1, dengan easing (smoothstep) di tiap paruh
            float half = turnT < 0.5f ? 1f - (turnT * 2f) : (turnT - 0.5f) * 2f;
            return half * half * (3f - 2f * half);
        }

        private void UpdatePitch(float dt)
        {
            float targetPitch = 0f;
            if (enableTilt && mode != SwimMode.Idle)
            {
                targetPitch = Mathf.Atan2(heading.y, Mathf.Abs(heading.x)) * Mathf.Rad2Deg;
                targetPitch = Mathf.Clamp(targetPitch, -maxTiltAngle, maxTiltAngle);
            }

            float k = 1f - Mathf.Exp(-curTiltSharpness * dt);
            pitchDeg = Mathf.Lerp(pitchDeg, targetPitch, k);
        }

        private void ApplyToRenderer(Entry e, float turnScale)
        {
            SpriteRenderer sr = e.renderer;
            sr.GetPropertyBlock(mpb);

            mpb.SetFloat(WaveAmpId, curAmp * amplitudeMultiplier * e.ampScale);
            mpb.SetFloat(WavePhaseId, basePhase + e.phaseOffset);
            mpb.SetFloat(WaveCountId, waveCount);
            mpb.SetFloat(WaveDirId, e.headFacesRight ? 1f : -1f);
            mpb.SetFloat(WaveRowPhaseId, e.rowPhase);
            mpb.SetFloat(PixelSnapId, pixelSnap ? 1f : 0f);

            if (e.isMain && sr.sprite != null)
            {
                bool facingRightOnScreen = e.headFacesRight != sr.flipX;
                Bounds b = sr.sprite.bounds;
                float headSign = facingRightOnScreen ? 1f : -1f;

                Vector3 centerWS = sr.transform.TransformPoint(b.center);
                Vector3 headWS = sr.transform.TransformPoint(b.center + new Vector3(headSign * b.size.x * headPivotFraction, 0f, 0f));

                float tiltRad = (enableTilt ? pitchDeg * headSign : 0f) * Mathf.Deg2Rad;
                mpb.SetFloat(TiltId, tiltRad);
                mpb.SetFloat(TurnScaleId, turnScale);
                mpb.SetVector(PivotId, new Vector4(headWS.x, headWS.y, centerWS.x, centerWS.y));
            }
            else
            {
                mpb.SetFloat(TiltId, 0f);
                mpb.SetFloat(TurnScaleId, 1f);
                mpb.SetVector(PivotId, Vector4.zero);
            }

            sr.SetPropertyBlock(mpb);
        }

        private void ResetRenderer(SpriteRenderer sr)
        {
            if (sr == null || mpb == null) return;
            sr.GetPropertyBlock(mpb);
            mpb.SetFloat(WaveAmpId, 0f);
            mpb.SetFloat(TiltId, 0f);
            mpb.SetFloat(TurnScaleId, 1f);
            sr.SetPropertyBlock(mpb);
        }

        // ─────────────────────── HELPERS ───────────────────────
        private WavePreset GetPreset(SwimMode m)
        {
            switch (m)
            {
                case SwimMode.Idle: return idle;
                case SwimMode.Fast: return fast;
                case SwimMode.Struggle: return struggle;
                case SwimMode.Pulled: return pulled;
                default: return swim;
            }
        }

        private Entry FindEntry(SpriteRenderer sr)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].renderer == sr) return entries[i];
            }
            return null;
        }

        private static bool UsesSwimShader(SpriteRenderer sr)
        {
            Material m = sr.sharedMaterial;
            return m != null && m.shader != null && m.shader.name == SwimShaderName;
        }
    }
}
