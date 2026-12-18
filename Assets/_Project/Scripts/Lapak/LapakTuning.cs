using System.Collections.Generic;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Satu tempat untuk semua angka tuning scene Lapak (kesulitan per hari, ekonomi,
    /// antrean, akuarium, animasi). Aset default ada di Resources/Lapak/LapakTuning.
    /// Komponen Lapak membaca dari sini; field angka lama di komponen sudah tidak dipakai.
    /// </summary>
    [CreateAssetMenu(menuName = "PayDue/Lapak/Lapak Tuning", fileName = "LapakTuning")]
    public class LapakTuning : ScriptableObject
    {
        public const string ResourcesPath = "Lapak/LapakTuning";

        [Header("Kesulitan per Hari (kosong = pakai default bawaan kode)")]
        [SerializeField] private List<DayWaveSettings> days = new List<DayWaveSettings>();

        [Header("Ekonomi (denda kabur & salah ada di pengaturan per hari)")]
        [Tooltip("Rasio kesabaran minimum untuk Bonus Tip Cepat (0.5 = sisa >50%)")]
        [Range(0.1f, 0.9f)] public float quickServePatienceThreshold = 0.5f;
        [Tooltip("Persentase Bonus Tip Cepat dari total harga pesanan")]
        [Range(0f, 1f)] public float quickServeTipRatio = 0.25f;
        [Tooltip("Bonus Tip Cepat paling kecil (Rp)")]
        [Min(0)] public int quickServeTipMinimum = 10;
        [Tooltip("Bonus tambahan per streak (mulai streak >= 2)")]
        [Min(0)] public int streakBonusPerStep = 10;
        [Tooltip("Uang yang tetap dibayar saat pesanan salah")]
        [Min(0)] public int wrongFishPayment = 0;
        [Tooltip("Harga ikan kalau FishData tidak ditemukan")]
        [Min(0)] public int fallbackFishPrice = 100;

        [Header("Pelanggan & Antrean")]
        [Min(0.5f)] public float customerWalkSpeed = 3.5f;
        [Tooltip("Jarak horizontal antar pelanggan dalam antrean di belakang konter")]
        [Min(0.8f)] public float queueSpacing = 1.95f;
        [Tooltip("Jarak horizontal antar tempat di konter")]
        [Min(0.8f)] public float counterSlotSpacing = 2.2f;
        [Tooltip("Jarak tambahan antara tempat konter terakhir dan awal antrean")]
        [Min(0f)] public float queueGap = 0.4f;

        [Header("Akuarium: Ukuran & Jumlah")]
        [Tooltip("Ukuran ikan di tangki (px UI). Besar = ikan bisa saling tumpuk")]
        public Vector2 swimmingFishSize = new Vector2(160f, 160f);
        [Tooltip("Jumlah ikan maksimal yang tampil berenang (semua jenis). Sisanya ditulis +N di strip stok")]
        [Min(1)] public int maxVisibleFish = 10;
        [Tooltip("Area klik ikan berbentuk elips, relatif ke kotak ikon (x = lebar, y = tinggi)")]
        public Vector2 fishHitEllipse = new Vector2(0.82f, 0.5f);

        [Header("Akuarium: Liuk Renang UV (sama dengan ikan laut)")]
        [Tooltip("Material berbasis shader PayDue/UI/SwimFish. Kosong = Shader.Find (tidak ikut build)")]
        public Material uiSwimFishMaterial;
        [Tooltip("Preset sama dengan FishSwimVisual: amplitudo (texel), frekuensi (Hz), tilt")]
        public FishSwimVisual.WavePreset swimIdle = new FishSwimVisual.WavePreset(0.8f, 0.7f, 2.5f);
        public FishSwimVisual.WavePreset swimNormal = new FishSwimVisual.WavePreset(1.5f, 1.6f, 6f);
        public FishSwimVisual.WavePreset swimFast = new FishSwimVisual.WavePreset(2.2f, 3.2f, 8f);
        public FishSwimVisual.WavePreset swimStruggle = new FishSwimVisual.WavePreset(2.6f, 4.8f, 14f);
        [Min(0f)] public float swimWaveCount = 1f;
        [Min(0f)] public float swimAmplitudeMultiplier = 1f;
        [Min(0.1f)] public float swimModeBlendSpeed = 4f;
        [Tooltip("Ikan dianggap 'kabur cepat' (preset Fast) saat kecepatannya melebihi rasio ini x kecepatan normal")]
        [Min(1f)] public float fastSwimSpeedRatio = 1.3f;
        [Tooltip("Warna outline saat ikan di-hover / diseret")]
        public Color hoverOutlineColor = new Color(1f, 0.96f, 0.78f, 1f);
        [Min(0.5f)] public float hoverOutlineWidth = 1f;

        [Header("Akuarium: Gerak Renang Ikan")]
        [Min(10f)] public float minSwimSpeed = 56f;
        [Min(10f)] public float maxSwimSpeed = 110f;
        [Min(0.5f)] public float minTurnInterval = 1.4f;
        [Min(0.5f)] public float maxTurnInterval = 3.2f;
        [Min(0f)] public float bobAmplitude = 15f;
        [Min(0f)] public float bobFrequency = 2.8f;
        [Min(0f)] public float wobbleAngle = 7f;
        [Min(0f)] public float wobbleFrequency = 5.5f;
        [Min(0f)] public float edgePadding = 64f;
        [Tooltip("1 = hover hanya outline")]
        [Min(1f)] public float hoverScale = 1f;
        [Min(1f)] public float dragScale = 1.18f;

        [Header("Akuarium: Ikan Menghindar Kursor")]
        public bool evadeCursor = true;
        [Min(20f)] public float evadeRadius = 150f;
        [Min(0f)] public float evadeAcceleration = 180f;
        [Min(30f)] public float maxEvadeSpeed = 148f;

        [Header("Baskom & Kresek")]
        [Tooltip("Jumlah ikan maksimal di baskom (= pesanan terbesar)")]
        [Range(1, 5)] public int baskomCapacity = 3;
        [Tooltip("Kemiringan acak ikan di tumpukan baskom (derajat, +/-)")]
        [Range(0f, 45f)] public float pileTiltRange = 22f;
        [Tooltip("Ukuran kresek di baskom (px UI)")]
        public Vector2 kresekSize = new Vector2(120f, 132f);
        [Tooltip("Durasi kresek kembali ke baskom kalau dilepas bukan di pelanggan")]
        [Min(0.01f)] public float kresekReturnDuration = 0.18f;

        [Header("Animasi Serah Kresek (ala Balatro)")]
        [Tooltip("Durasi pop squash kresek saat IKAT")]
        [Min(0.05f)] public float tiePopDuration = 0.13f;
        [Min(0.10f)] public float flyArcDuration = 0.26f;
        [Min(20f)] public float flyArcHeight = 165f;

        [Header("Juice: Kekuatan per Momen (trauma 0-1, hit-stop detik, flash alpha 0-1)")]
        public JuiceHit juiceGrab = new JuiceHit(0.06f, 0f, 0f);
        public JuiceHit juiceBaskom = new JuiceHit(0.22f, 0.03f, 0f);
        public JuiceHit juiceTie = new JuiceHit(0.28f, 0.035f, 0f);
        public JuiceHit juiceRelease = new JuiceHit(0.15f, 0f, 0f);
        public JuiceHit juiceCorrect = new JuiceHit(0.7f, 0.08f, 0.22f);
        public JuiceHit juiceWrong = new JuiceHit(0.55f, 0.06f, 0.28f);
        public JuiceHit juiceExpired = new JuiceHit(0.4f, 0f, 0.16f);
        public JuiceHit juiceRush = new JuiceHit(0.3f, 0f, 0f);

        [Header("Juice: Getar (trauma, decay waktu nyata)")]
        [Tooltip("Pergeseran maksimum UI Lapak saat trauma 1 (px UI)")]
        public Vector2 uiShakeMaxOffset = new Vector2(16f, 11f);
        [Tooltip("Putaran maksimum UI saat trauma 1 (derajat)")]
        [Min(0f)] public float uiShakeMaxRoll = 1.1f;
        [Tooltip("Pergeseran maksimum kamera dunia saat trauma 1 (unit)")]
        public Vector2 worldShakeMaxOffset = new Vector2(0.16f, 0.11f);
        [Tooltip("Trauma berkurang per detik")]
        [Min(0.1f)] public float traumaDecay = 1.7f;
        [Min(1f)] public float shakeFrequency = 28f;
        [Tooltip("Pengali getar saat opsi 'Kurangi Getar' aktif")]
        [Range(0f, 1f)] public float reducedShakeMultiplier = 0.25f;

        [Header("Juice: Kilat Layar")]
        [Min(0.02f)] public float flashDuration = 0.18f;
        [Tooltip("Jeda minimum antar kilat (batas aman fotosensitif: maks 3 per detik)")]
        [Min(0.34f)] public float flashMinInterval = 0.34f;
        [Tooltip("Saat 'Kurangi Kilat' aktif, kilat diganti rona tipis yang memudar pelan")]
        [Range(0f, 1f)] public float reducedFlashMultiplier = 0.3f;
        public Color correctFlashColor = new Color(0.45f, 1f, 0.70f, 1f);
        public Color wrongFlashColor = new Color(1f, 0.30f, 0.30f, 1f);

        [Header("Juice: Koin & Cipratan")]
        [Tooltip("Jumlah koin per Rp100 bayaran (dibatasi min/max)")]
        [Min(0f)] public float coinsPer100 = 4f;
        [Min(1)] public int coinMin = 6;
        [Min(1)] public int coinMax = 18;
        [Min(8f)] public float coinSize = 30f;
        [Min(0.1f)] public float coinFlightDuration = 0.55f;
        [Min(0f)] public float coinBurstRadius = 110f;
        [Min(0f)] public float coinStagger = 0.03f;
        [Min(0)] public int splashDropCount = 9;
        [Min(0f)] public float splashSpeed = 420f;

        [Header("Suasana: Cahaya Pagi (Light2D)")]
        [Tooltip("Cahaya ruangan dasar. Jaga >= 0,8 supaya pelanggan & ikan tetap terbaca")]
        public Color morningAmbientColor = new Color(1f, 0.93f, 0.84f, 1f);
        [Range(0f, 2f)] public float morningAmbientIntensity = 0.88f;
        [Tooltip("Sinar matahari dari jendela & pintu")]
        public Color sunBeamColor = new Color(1f, 0.84f, 0.58f, 1f);
        [Range(0f, 3f)] public float windowBeamIntensity = 0.62f;
        [Range(0f, 3f)] public float doorBeamIntensity = 0.65f;
        [Tooltip("Ayunan pelan intensitas sinar (awan lewat). 0 = diam")]
        [Range(0f, 0.5f)] public float sunBeamSway = 0.08f;
        [Tooltip("Detik per satu ayunan")]
        [Min(1f)] public float sunBeamSwayPeriod = 9f;

        [Header("Suasana: Debu di Sinar Matahari")]
        [Tooltip("Partikel per detik per sinar. 0 = matikan")]
        [Min(0f)] public float dustRate = 3.5f;
        [Min(0f)] public float dustLifetime = 7f;
        [Tooltip("Ukuran butir (unit dunia; 1 px = 0,03125)")]
        public Vector2 dustSize = new Vector2(0.03125f, 0.0625f);
        public Color dustColor = new Color(1f, 0.94f, 0.78f, 0.55f);
        [Min(0f)] public float dustDriftSpeed = 0.08f;

        [Header("Suasana: Gelembung Akuarium")]
        [Tooltip("Sprite gelembung (kosong = cincin pixel runtime). Bisa pakai spr_px_bubble dari laut")]
        public Sprite tankBubbleSprite;
        [Tooltip("0 = matikan gelembung")]
        [Min(0)] public int tankBubbleMax = 14;
        [Min(0.05f)] public float tankBubbleInterval = 0.32f;
        [Tooltip("Kecepatan naik min/max (px UI per detik)")]
        public Vector2 tankBubbleSpeed = new Vector2(45f, 90f);
        [Tooltip("Ukuran min/max (px UI)")]
        public Vector2 tankBubbleSize = new Vector2(10f, 18f);
        [Min(0f)] public float tankBubbleWobble = 6f;
        [Range(0f, 1f)] public float tankBubbleAlpha = 0.55f;
        [Tooltip("Peluang gelembung keluar dari aerator (sisanya acak)")]
        [Range(0f, 1f)] public float tankBubbleAeratorChance = 0.7f;
        [Tooltip("Posisi aerator di lebar tangki (0 = kiri, 1 = kanan)")]
        [Range(0f, 1f)] public float tankBubbleAeratorX = 0.12f;

        [Header("Acep di Konter (animasi)")]
        [Min(0.5f)] public float acepIdleFps = 2.5f;
        [Tooltip("Packing 4 frame sekali jalan saat IKAT")]
        [Min(1f)] public float acepPackFps = 16f;
        [Tooltip("FPS struggle per intensitas: 0 = santai, 1 = sedang, 2 = kewalahan")]
        public Vector3 acepStruggleFps = new Vector3(12f, 16f, 20f);
        [Tooltip("Lama struggle setelah packing (detik). Packing + struggle dijaga <= 0,5 detik")]
        [Min(0f)] public float acepStruggleDuration = 0.25f;
        [Min(1f)] public float acepLegaFps = 8f;
        [Min(1f)] public float acepNgomelFps = 10f;
        [Tooltip("Berapa kali 3 frame ngomel diputar")]
        [Min(1)] public int acepNgomelLoops = 2;
        [Tooltip("Kekuatan squash & stretch Acep saat ganti aksi")]
        [Range(0f, 0.4f)] public float acepSquashAmount = 0.14f;

        [Header("Audio")]
        [Range(0f, 1f)] public float sfxVolume = 0.8f;
        [Tooltip("Pakai bunyi sintetis untuk SFX yang belum ada klipnya")]
        public bool synthFallback = true;

        private static LapakTuning cachedDefault;

        /// <summary>
        /// Pengaturan hari tertentu; kalau tidak ada di daftar, pakai default bawaan kode.
        /// </summary>
        public DayWaveSettings GetDay(int dayNumber)
        {
            for (int i = 0; i < days.Count; i++)
            {
                if (days[i] != null && days[i].day == dayNumber)
                {
                    return days[i];
                }
            }
            return DayWaveSettings.CreateDefaultForDay(dayNumber);
        }

        /// <summary>
        /// Ambil aset tuning dari Resources; kalau belum ada, buat instance default di memori.
        /// </summary>
        public static LapakTuning LoadDefault()
        {
            if (cachedDefault != null) return cachedDefault;

            cachedDefault = Resources.Load<LapakTuning>(ResourcesPath);
            if (cachedDefault == null)
            {
                Debug.LogWarning($"[LapakTuning] Aset Resources/{ResourcesPath} tidak ditemukan, memakai nilai default.");
                cachedDefault = CreateInstance<LapakTuning>();
                cachedDefault.FillDefaultDays();
            }
            return cachedDefault;
        }

        /// <summary>
        /// Resolusi tuning untuk komponen: pakai referensi Inspector kalau ada, kalau tidak ambil default.
        /// </summary>
        public static LapakTuning Resolve(LapakTuning assigned)
        {
            return assigned != null ? assigned : LoadDefault();
        }

        private void Reset()
        {
            FillDefaultDays();
        }

        [ContextMenu("Isi Ulang Hari 1-3 dengan Default")]
        private void FillDefaultDays()
        {
            days.Clear();
            for (int d = 1; d <= 3; d++)
            {
                days.Add(DayWaveSettings.CreateDefaultForDay(d));
            }
        }
    }
}
