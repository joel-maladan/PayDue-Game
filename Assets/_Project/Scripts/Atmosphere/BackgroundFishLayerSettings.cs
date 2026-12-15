using System;
using UnityEngine;

namespace PayDue.Atmosphere
{
    /// <summary>
    /// Setelan satu lapis ikan latar dekoratif (Fish Far / Fish Mid).
    /// Semua angka bisa diatur di Inspector. Ikan latar murni visual: tanpa collider,
    /// tanpa FishNPC, tanpa tag, jadi tidak bisa dibidik harpoon / kena jala.
    /// </summary>
    [CreateAssetMenu(menuName = "PayDue/Atmosphere/Background Fish Layer", fileName = "BGFishLayer")]
    public class BackgroundFishLayerSettings : ScriptableObject
    {
        [Serializable]
        public class SpriteEntry
        {
            public Sprite sprite;
            [Tooltip("Centang bila kepala ikan di sprite menghadap ke kanan.")]
            public bool headFacesRight = true;
            [Min(0f)] public float weight = 1f;
            [Tooltip("Pengali skala khusus sprite ini (mis. sprite PPU 64 perlu > 1 supaya seukuran).")]
            [Min(0.01f)] public float scaleMultiplier = 1f;
        }

        [Header("Tampilan")]
        public SpriteEntry[] sprites = Array.Empty<SpriteEntry>();
        [Tooltip("Material dengan shader PayDue/2D/BGFishTint (warna gradient map per lapis).")]
        public Material material;
        public string sortingLayerName = "Background";
        public int sortingOrder = -35;
        [Tooltip("Skala acak per ikan (lapis jauh lebih kecil).")]
        public Vector2 scaleRange = new Vector2(0.45f, 0.6f);
        [Tooltip("Snap posisi ikan ke grid piksel 1/PPU (0 = mati).")]
        [Min(0f)] public float pixelsPerUnit = 32f;

        [Header("Populasi")]
        [Tooltip("Batas maksimal ikan aktif di lapis ini (ukuran pool).")]
        [Min(1)] public int maxFish = 26;
        [Tooltip("Target jumlah ikan aktif di luar zona awal.")]
        [Min(0)] public int baseCount = 14;
        [Tooltip("Target jumlah ikan aktif di zona awal (lebih padat).")]
        [Min(0)] public int startZoneCount = 22;
        [Tooltip("Radius zona awal dari titik spawn Acep, dalam lebar layar.")]
        [Min(0f)] public float startZoneRadiusScreens = 1.5f;
        [Tooltip("Jeda acak antar-spawn (detik).")]
        public Vector2 spawnInterval = new Vector2(0.35f, 1.1f);
        [Tooltip("Jarak spawn di luar tepi layar (unit).")]
        [Min(0f)] public float spawnMargin = 1.5f;
        [Tooltip("Ikan di-recycle bila lebih jauh dari ini di luar tepi layar (unit).")]
        [Min(0.5f)] public float recycleMargin = 6f;
        [Tooltip("Isi sebagian populasi saat scene dimulai (fade-in) supaya layar tidak kosong.")]
        public bool prewarmOnStart = true;
        [Range(0f, 1f)] public float prewarmFraction = 0.6f;
        [Min(0.01f)] public float fadeInDuration = 1.2f;

        [Header("Batas Vertikal (koordinat dunia)")]
        [Tooltip("Ikan tidak naik melewati Y ini (di bawah permukaan air).")]
        public float maxWorldY = 8.5f;
        [Tooltip("Ikan tidak turun melewati Y ini.")]
        public float minWorldY = -60f;

        [Header("Gerak")]
        [Tooltip("Kecepatan meluncur (unit/detik di layar).")]
        public Vector2 cruiseSpeed = new Vector2(0.5f, 1.0f);
        [Tooltip("Pengali kecepatan saat melayang.")]
        [Range(0f, 1f)] public float hoverSpeedFactor = 0.2f;
        [Tooltip("Pengali kecepatan saat melesat.")]
        [Min(1f)] public float dartSpeedMultiplier = 3f;
        [Tooltip("Ketajaman perubahan kecepatan (makin besar makin cepat).")]
        [Min(0.1f)] public float acceleration = 2.2f;
        [Tooltip("Kemiringan arah naik-turun acak (unit vertikal per unit horizontal).")]
        public Vector2 verticalDrift = new Vector2(-0.12f, 0.12f);
        [Tooltip("Ayunan sinus naik-turun: amplitudo (unit).")]
        public Vector2 bobAmplitude = new Vector2(0.04f, 0.12f);
        [Tooltip("Ayunan sinus naik-turun: frekuensi (Hz).")]
        public Vector2 bobFrequency = new Vector2(0.25f, 0.6f);

        [Header("State (durasi acak, detik)")]
        public Vector2 glideDuration = new Vector2(2.5f, 6f);
        public Vector2 hoverDuration = new Vector2(1.2f, 3f);
        public Vector2 dartDuration = new Vector2(0.35f, 0.8f);
        [Tooltip("Lama melambat sebelum berbalik.")]
        [Min(0.05f)] public float turnSlowDuration = 0.6f;
        [Tooltip("Lama animasi berbalik badan (flip).")]
        [Min(0.05f)] public float turnFlipDuration = 0.25f;
        [Tooltip("Peluang state berikutnya setelah meluncur (sisanya = meluncur lagi).")]
        [Range(0f, 1f)] public float hoverChance = 0.3f;
        [Range(0f, 1f)] public float turnChance = 0.2f;
        [Range(0f, 1f)] public float dartChance = 0.06f;

        [Header("Animasi Renang (deform shader)")]
        [Tooltip("Amplitudo liuk (texel).")]
        public Vector2 waveAmplitude = new Vector2(0.8f, 1.4f);
        [Tooltip("Frekuensi liuk dasar (Hz) saat meluncur.")]
        public Vector2 waveFrequency = new Vector2(1.1f, 1.8f);
        [Min(0f)] public float waveCount = 1f;
        public bool wavePixelSnap = true;
        [Range(0f, 45f)] public float maxTiltDegrees = 18f;

        [Header("Gerombolan")]
        [Tooltip("Peluang spawn berupa gerombolan (bukan ikan tunggal).")]
        [Range(0f, 1f)] public float schoolChance = 0.45f;
        public Vector2Int schoolSize = new Vector2Int(5, 12);
        [Tooltip("Sebaran formasi gerombolan (unit, X dan Y).")]
        public Vector2 schoolSpread = new Vector2(1.6f, 0.7f);
        [Tooltip("Ketajaman anggota mengikuti posisi formasinya.")]
        [Min(0.1f)] public float memberFollowSharpness = 2.5f;
        [Tooltip("Gerak acak halus tiap anggota (unit).")]
        [Min(0f)] public float memberJitter = 0.15f;
        [Tooltip("Jeda acak maksimal anggota ikut berbalik setelah pemimpin.")]
        [Min(0f)] public float memberTurnDelay = 0.35f;

        [Header("Gerombolan Pembuka")]
        [Tooltip("Satu gerombolan besar lewat di awal scene.")]
        public bool introSchool = false;
        public Vector2 introDelay = new Vector2(2f, 3f);
        public Vector2Int introSchoolSize = new Vector2Int(10, 12);
        [Tooltip("Pengali kecepatan gerombolan pembuka.")]
        [Min(0.1f)] public float introSpeedMultiplier = 1.4f;
    }
}
