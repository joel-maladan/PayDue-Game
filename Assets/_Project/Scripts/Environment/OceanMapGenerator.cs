using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace PayDue
{
    /// <summary>
    /// Generator map laut prosedural organik ala Dave the Diver (Blue Hole):
    /// - Membentuk tebing bertingkat, pulau karang melayang, dan dua jalur bercabang tanpa pola kotak kaku.
    /// - Memakai 1 seed per hari (berubah antar hari, tetap sama saat respawn O2 di hari yang sama).
    /// - Menjamin zona atas selalu terbuka dan seluruh objek (Spot Kapal Selam, Oxygen Vent,
    ///   Puing Besi, Flora, Rintangan, dan Ikan/Predator) ditempatkan otomatis di titik aman yang valid.
    /// - Untuk mengganti tampilan draft abu-abu ke art final, cukup swap slot 'terrainTile' di Inspector.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class OceanMapGenerator : MonoBehaviour
    {
        [Header("Referensi Tilemap & Swap Tile Final")]
        [SerializeField] private Tilemap terrainTilemap;
        [SerializeField] private Tilemap bgSilhouetteTilemap;

        [Tooltip("Tile fallback untuk dinding/karang jika slot tier kosong")]
        [SerializeField] private TileBase terrainTile;

        [Tooltip("Tile siluet kabut fallback di latar belakang (opsional)")]
        [SerializeField] private TileBase bgSilhouetteTile;

        [Header("Tile Per Kedalaman (Tier 1 / 2 / 3)")]
        [Tooltip("Tile terrain khusus Tier 1 Shallows. Jika kosong, fallback ke terrainTile.")]
        [SerializeField] private TileBase tier1TerrainTile;
        [Tooltip("Tile terrain khusus Tier 2 Twilight. Jika kosong, fallback ke terrainTile.")]
        [SerializeField] private TileBase tier2TerrainTile;
        [Tooltip("Tile terrain khusus Tier 3 Deep Trench. Jika kosong, fallback ke terrainTile.")]
        [SerializeField] private TileBase tier3TerrainTile;

        [Tooltip("Tile siluet parallax khusus Tier 1 Shallows. Jika kosong, fallback ke bgSilhouetteTile.")]
        [SerializeField] private TileBase tier1BgSilhouetteTile;
        [Tooltip("Tile siluet parallax khusus Tier 2 Twilight. Jika kosong, fallback ke bgSilhouetteTile.")]
        [SerializeField] private TileBase tier2BgSilhouetteTile;
        [Tooltip("Tile siluet parallax khusus Tier 3 Deep Trench. Jika kosong, fallback ke bgSilhouetteTile.")]
        [SerializeField] private TileBase tier3BgSilhouetteTile;

        [Header("Transisi Perbatasan Tier")]
        [SerializeField] private int tier1BaseBoundaryY = -12;
        [SerializeField] private int tier2BaseBoundaryY = -36;
        [SerializeField, Range(0, 5)] private int tierBoundaryWaveAmplitude = 2;
        [SerializeField, Range(0.02f, 0.4f)] private float tierBoundaryWaveScale = 0.14f;

        [System.Serializable]
        public struct CoralSlopeTileSet
        {
            public TileBase slope45_TL;
            public TileBase slope45_TR;
            public TileBase slope45_BL;
            public TileBase slope45_BR;
            public TileBase slope21_TL_low;
            public TileBase slope21_TL_high;
            public TileBase slope21_TR_high;
            public TileBase slope21_TR_low;
            public TileBase slope21_BL_low;
            public TileBase slope21_BL_high;
            public TileBase slope21_BR_high;
            public TileBase slope21_BR_low;

            public bool HasAny => slope45_TL != null || slope45_TR != null || slope45_BL != null || slope45_BR != null
                               || slope21_TL_low != null || slope21_TL_high != null;

            public TileBase GetTile(SlopeKind kind)
            {
                switch (kind)
                {
                    case SlopeKind.Slope45_TL: return slope45_TL;
                    case SlopeKind.Slope45_TR: return slope45_TR;
                    case SlopeKind.Slope45_BL: return slope45_BL;
                    case SlopeKind.Slope45_BR: return slope45_BR;
                    case SlopeKind.Slope21_TL_Low: return slope21_TL_low;
                    case SlopeKind.Slope21_TL_High: return slope21_TL_high;
                    case SlopeKind.Slope21_TR_High: return slope21_TR_high;
                    case SlopeKind.Slope21_TR_Low: return slope21_TR_low;
                    case SlopeKind.Slope21_BL_Low: return slope21_BL_low;
                    case SlopeKind.Slope21_BL_High: return slope21_BL_high;
                    case SlopeKind.Slope21_BR_High: return slope21_BR_high;
                    case SlopeKind.Slope21_BR_Low: return slope21_BR_low;
                    default: return null;
                }
            }
        }

        public enum SlopeKind : byte
        {
            None = 0,
            Slope45_TL = 1,
            Slope45_TR = 2,
            Slope45_BL = 3,
            Slope45_BR = 4,
            Slope21_TL_Low = 5,
            Slope21_TL_High = 6,
            Slope21_TR_High = 7,
            Slope21_TR_Low = 8,
            Slope21_BL_Low = 9,
            Slope21_BL_High = 10,
            Slope21_BR_High = 11,
            Slope21_BR_Low = 12
        }

        [Header("Tile Miring / Diagonal Organik (45° & 2:1)")]
        [SerializeField] private bool enableDiagonalSlopes = true;
        [SerializeField, Range(0f, 1f)] private float slopeChance = 0.90f;
        [SerializeField] private CoralSlopeTileSet terrainSlopes;
        [SerializeField] private CoralSlopeTileSet bgSilhouetteSlopes;

        [SerializeField] private bool generateBackgroundSilhouettes = true;

        [Header("Seed & Mode Generate (1 Seed per Hari)")]
        [SerializeField] private bool generateOnStart = true;
        [SerializeField] private bool useFixedSeed = false;
        [SerializeField] private int fixedSeed = 1042;
        [SerializeField] private int lastGeneratedSeed;

        [Header("Ukuran Map & Bentuk Gua Organik")]
        [SerializeField] private int minX = -26;
        [SerializeField] private int maxX = 25;
        [SerializeField] private int minY = -60;
        [SerializeField] private int maxY = 12;

        [SerializeField] private float noiseScaleX = 0.085f;
        [SerializeField] private float noiseScaleY = 0.135f;
        [SerializeField, Range(0.2f, 0.9f)] private float tier1FillThreshold = 0.64f;
        [SerializeField, Range(0.2f, 0.9f)] private float tier2FillThreshold = 0.49f;
        [SerializeField, Range(0.2f, 0.9f)] private float tier3FillThreshold = 0.51f;
        [SerializeField, Range(0, 5)] private int smoothingPasses = 2;
        [Tooltip("Hilangkan seluruh batu/tonjolan/strip setebal 1 blok agar semua formasi karang minimal 2x2 solid.")]
        [SerializeField] private bool removeOneBlockThinFeatures = true;
        [Tooltip("Ukuran minimal pulau karang terpisah (dalam jumlah blok) agar potongan kecil melayang dibersihkan.")]
        [SerializeField, Range(0, 16)] private int minFloatingIslandBlocks = 6;

        [Header("Referensi Objek Auto-Place")]
        [SerializeField] private Transform submarineSpot;
        [SerializeField] private Transform[] oxygenVents;
        [SerializeField] private Transform[] wreckageProps;
        [SerializeField] private Transform[] biolumFlora;
        [SerializeField] private Transform[] urchinHazards;
        [SerializeField] private Transform[] jellyfishHazards;
        [SerializeField] private Transform[] midTierFish;
        [SerializeField] private Transform[] deepPredators;

        private static bool hasSessionSeed;
        private static int sessionBaseSeed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticSeed()
        {
            hasSessionSeed = false;
            sessionBaseSeed = 0;
        }

        public int LastGeneratedSeed => lastGeneratedSeed;

        private int Width => (maxX - minX) + 1;
        private int Height => (maxY - minY) + 1;

        private void Awake()
        {
            if (generateOnStart && terrainTilemap != null && HasAnyTerrainTile())
            {
                GenerateMap(ResolveSeedForCurrentDay());
            }
        }

        private bool HasAnyTerrainTile()
        {
            return terrainTile != null || tier1TerrainTile != null || tier2TerrainTile != null || tier3TerrainTile != null;
        }

        private int ResolveTierForCell(int ix, int wy, float offX, float offY)
        {
            int wave1 = 0;
            int wave2 = 0;
            if (tierBoundaryWaveAmplitude > 0)
            {
                float n1 = Mathf.PerlinNoise(offX + 37.1f + (ix * tierBoundaryWaveScale), offY + 11.7f);
                float n2 = Mathf.PerlinNoise(offX + 73.5f + (ix * tierBoundaryWaveScale), offY + 53.3f);
                wave1 = Mathf.RoundToInt((n1 * 2f - 1f) * tierBoundaryWaveAmplitude);
                wave2 = Mathf.RoundToInt((n2 * 2f - 1f) * tierBoundaryWaveAmplitude);
            }

            if (wy >= tier1BaseBoundaryY + wave1) return 1;
            if (wy >= tier2BaseBoundaryY + wave2) return 2;
            return 3;
        }

        private TileBase GetTerrainTileForTier(int tier)
        {
            TileBase chosen = tier == 1 ? tier1TerrainTile : (tier == 2 ? tier2TerrainTile : tier3TerrainTile);
            return chosen != null ? chosen : terrainTile;
        }

        private TileBase GetBgSilhouetteTileForTier(int tier)
        {
            TileBase chosen = tier == 1 ? tier1BgSilhouetteTile : (tier == 2 ? tier2BgSilhouetteTile : tier3BgSilhouetteTile);
            return chosen != null ? chosen : bgSilhouetteTile;
        }

        [ContextMenu("Regenerate Map Now")]
        public void RegenerateMapNow()
        {
            int seed = useFixedSeed ? fixedSeed : (lastGeneratedSeed != 0 ? lastGeneratedSeed : 1042);
            GenerateMap(seed);
        }

        [ContextMenu("Generate With New Random Seed")]
        public void GenerateWithNewRandomSeed()
        {
            int seed = Random.Range(1000, 999999);
            GenerateMap(seed);
        }

        public int ResolveSeedForCurrentDay()
        {
            if (useFixedSeed) return fixedSeed;

            if (!hasSessionSeed)
            {
                sessionBaseSeed = Random.Range(1000, 999999);
                hasSessionSeed = true;
            }

            int day = DayManager.Instance != null ? DayManager.Instance.CurrentDay : 1;
            return sessionBaseSeed + (day * 7919);
        }

        /// <summary>
        /// Membentuk map gua organik secara deterministik dari seed dan menempatkan seluruh objek secara aman.
        /// </summary>
        public void GenerateMap(int seed)
        {
            if (terrainTilemap == null || !HasAnyTerrainTile())
            {
                Debug.LogWarning("[OceanMapGenerator] terrainTilemap atau terrainTile belum di-assign.", this);
                return;
            }

            lastGeneratedSeed = seed;
            System.Random rng = new System.Random(seed);
            int w = Width;
            int h = Height;

            bool[,] solid = new bool[w, h];
            bool[,] carvedMask = new bool[w, h];
            bool[,] lockedSolid = new bool[w, h];

            float offX = (float)(rng.NextDouble() * 500.0);
            float offY = (float)(rng.NextDouble() * 500.0);

            // 1. Bentuk tebing pinggir & massa batu Perlin 2-oktav (lebih mendatar untuk efek ledge bertingkat)
            for (int iy = 0; iy < h; iy++)
            {
                int wy = minY + iy;
                float edgeNoiseL = Mathf.PerlinNoise(offX + 1.3f, offY + iy * 0.17f);
                float edgeNoiseR = Mathf.PerlinNoise(offX + 9.7f, offY + iy * 0.17f);
                int leftThickness = 2 + Mathf.RoundToInt(edgeNoiseL * 2.2f);
                int rightThickness = 2 + Mathf.RoundToInt(edgeNoiseR * 2.2f);

                for (int ix = 0; ix < w; ix++)
                {
                    int wx = minX + ix;
                    float floorNoise = Mathf.PerlinNoise(offX + ix * 0.16f, offY + 4.1f);
                    int floorThickness = 2 + Mathf.RoundToInt(floorNoise * 2.0f);

                    bool isBorder = ix < leftThickness || ix >= w - rightThickness || iy < floorThickness;
                    if (isBorder)
                    {
                        solid[ix, iy] = true;
                        lockedSolid[ix, iy] = true;
                        continue;
                    }

                    if (wy > -3)
                    {
                        solid[ix, iy] = false;
                        continue;
                    }

                    // 2-octave horizontal-stretched Perlin noise
                    float nx = offX + (ix * noiseScaleX);
                    float ny = offY + (iy * noiseScaleY);
                    float n = (Mathf.PerlinNoise(nx, ny) * 0.68f) + (Mathf.PerlinNoise(nx * 2.1f + 17.3f, ny * 2.1f + 31.7f) * 0.32f);

                    float threshold = wy >= -12 ? tier1FillThreshold
                                    : (wy >= -36 ? tier2FillThreshold : tier3FillThreshold);

                    // Beri sedikit penguat kolom tengah di Tier 2 supaya alami terbagi 2 cabang
                    if (wy <= -14 && wy >= -34 && Mathf.Abs(wx) <= 5)
                    {
                        n += 0.14f;
                    }

                    solid[ix, iy] = n > threshold;
                }
            }

            // 2. Zona Aman Atas: area sekitar Acep, Chest Laut, & SurfaceExitZone selalu lega terbuka
            for (int wy = -7; wy <= maxY; wy++)
            {
                for (int wx = -11; wx <= 11; wx++)
                {
                    CarvePoint(solid, carvedMask, wx, wy, 0);
                }
            }

            // 3. Pahat 2 jalur vertikal berkelok (Cabang Kiri & Cabang Kanan) menuju kedalaman
            float leftX = -9f;
            float rightX = 9f;
            for (int wy = -5; wy >= -51; wy -= 2)
            {
                float driftL = (float)(rng.NextDouble() * 3.6 - 1.8);
                float driftR = (float)(rng.NextDouble() * 3.6 - 1.8);
                leftX = Mathf.Clamp(leftX + driftL, -18f, -5.5f);
                rightX = Mathf.Clamp(rightX + driftR, 5.5f, 18f);

                int radL = rng.NextDouble() < 0.35 ? 4 : 3;
                int radR = rng.NextDouble() < 0.35 ? 4 : 3;
                CarveEllipse(solid, carvedMask, Mathf.RoundToInt(leftX), wy, radL, 3);
                CarveEllipse(solid, carvedMask, Mathf.RoundToInt(rightX), wy, radR, 3);
            }

            // Pahat 2 terowongan penghubung horizontal (Tier 2 & Tier 3) agar pemain bisa berputar antar cabang
            int bridgeY2 = rng.Next(-28, -22);
            int bridgeY3 = rng.Next(-48, -42);
            for (int wx = -13; wx <= 13; wx += 2)
            {
                CarveEllipse(solid, carvedMask, wx, bridgeY2, 3, 3);
                CarveEllipse(solid, carvedMask, wx, bridgeY3, 3, 3);
            }

            // 4. Pahat Ceruk Spot Kapal Selam + Rak Batu Datar di Tier 3 (~110m)
            bool subOnRight = rng.NextDouble() >= 0.35;
            int subCenterX = subOnRight ? rng.Next(10, 15) : rng.Next(-15, -10);
            int subShelfY = -56;

            CarveEllipse(solid, carvedMask, subCenterX, subShelfY + 4, 7, 5);
            // Sambungkan ceruk kapal selam dengan cabang terdekat
            int connectX = subOnRight ? Mathf.RoundToInt(rightX) : Mathf.RoundToInt(leftX);
            int stepDir = connectX <= subCenterX ? 1 : -1;
            for (int wx = connectX; wx != subCenterX + stepDir; wx += stepDir)
            {
                CarveEllipse(solid, carvedMask, wx, subShelfY + 5, 3, 3);
            }

            // Pastikan rak batu rata 7 tile tepat di bawah Kapal Selam tetap solid
            for (int sx = subCenterX - 3; sx <= subCenterX + 3; sx++)
            {
                for (int sy = minY; sy <= subShelfY; sy++)
                {
                    SetLockedSolid(solid, carvedMask, lockedSolid, sx, sy);
                }
            }

            // 5. Cellular Automata Smoothing (haluskan tonjolan noise 1-tile, pertahankan jalur terukir & rak)
            for (int pass = 0; pass < smoothingPasses; pass++)
            {
                bool[,] next = (bool[,])solid.Clone();
                for (int iy = 1; iy < h - 1; iy++)
                {
                    for (int ix = 1; ix < w - 1; ix++)
                    {
                        if (lockedSolid[ix, iy])
                        {
                            next[ix, iy] = true;
                            continue;
                        }
                        if (carvedMask[ix, iy])
                        {
                            next[ix, iy] = false;
                            continue;
                        }

                        int neighbors = CountSolidNeighbors(solid, ix, iy);
                        if (neighbors >= 5) next[ix, iy] = true;
                        else if (neighbors <= 2) next[ix, iy] = false;
                    }
                }
                solid = next;
            }

            // 5a. Bersihkan seluruh fitur setebal 1-blok (pulau 1x1, tonjolan 1 blok, strip/pilar tipis 1 blok)
            // serta potongan pulau kecil melayang agar semua karang tebal, natural, dan rapi dengan slope diagonal.
            if (removeOneBlockThinFeatures)
            {
                PruneOneBlockFeatures(solid, lockedSolid, minFloatingIslandBlocks);
            }
            else
            {
                // Fallback minimal: bersihkan 1-tile pulau kecil terisolasi yang melayang sendirian
                for (int iy = 1; iy < h - 1; iy++)
                {
                    for (int ix = 1; ix < w - 1; ix++)
                    {
                        if (solid[ix, iy] && !lockedSolid[ix, iy])
                        {
                            int card = (solid[ix - 1, iy] ? 1 : 0) + (solid[ix + 1, iy] ? 1 : 0) +
                                       (solid[ix, iy - 1] ? 1 : 0) + (solid[ix, iy + 1] ? 1 : 0);
                            if (card == 0) solid[ix, iy] = false;
                        }
                    }
                }
            }

            // 5b. Pass Kemiringan Organik (2:1 landai lalu 45°): seimbang antara celah sudut cekung & ujung tangga luar
            // Rak kapal selam (lockedSolid) dan zona permukaan atas tetap dilindungi datar.
            SlopeKind[,] terrainSlopeGrid = (enableDiagonalSlopes && terrainSlopes.HasAny)
                ? ComputeDiagonalSlopes(solid, lockedSolid, rng, protectUpperZone: true)
                : new SlopeKind[w, h];

            // 6. Lukis Terrain Tilemap per kedalaman & Refresh CompositeCollider2D
            terrainTilemap.ClearAllTiles();
            for (int iy = 0; iy < h; iy++)
            {
                int wy = minY + iy;
                for (int ix = 0; ix < w; ix++)
                {
                    SlopeKind sk = terrainSlopeGrid[ix, iy];
                    if (sk != SlopeKind.None)
                    {
                        TileBase slopeTile = terrainSlopes.GetTile(sk);
                        if (slopeTile != null)
                        {
                            terrainTilemap.SetTile(new Vector3Int(minX + ix, wy, 0), slopeTile);
                            continue;
                        }
                    }

                    if (solid[ix, iy])
                    {
                        int tier = ResolveTierForCell(ix, wy, offX, offY);
                        TileBase tileToPaint = GetTerrainTileForTier(tier);
                        if (tileToPaint != null)
                        {
                            terrainTilemap.SetTile(new Vector3Int(minX + ix, wy, 0), tileToPaint);
                        }
                    }
                }
            }
            terrainTilemap.CompressBounds();

            TilemapCollider2D tmCol = terrainTilemap.GetComponent<TilemapCollider2D>();
            CompositeCollider2D compCol = terrainTilemap.GetComponent<CompositeCollider2D>();
            if (tmCol != null) tmCol.ProcessTilemapChanges();
            if (compCol != null) compCol.GenerateGeometry();
            Physics2D.SyncTransforms();

            // 7. Lukis Layer Siluet Batu Latar Belakang (Depth Illusion) termasuk tile miring parallax
            PaintBackgroundSilhouettes(offX, offY, solid, rng);

            // 8. Auto-Place seluruh objek gameplay di titik yang terbukti aman & datar (tidak di atas tile miring)
            PlaceGameplayObjects(rng, solid, terrainSlopeGrid, subCenterX, subShelfY, subOnRight);
        }

        private SlopeKind[,] ComputeDiagonalSlopes(bool[,] solid, bool[,] protectedCells, System.Random rng, bool protectUpperZone)
        {
            int w = Width;
            int h = Height;
            SlopeKind[,] slopes = new SlopeKind[w, h];
            bool[,] supportLocked = new bool[w, h];

            if (protectedCells != null)
            {
                for (int iy = 0; iy < h; iy++)
                    for (int ix = 0; ix < w; ix++)
                        if (protectedCells[ix, iy]) supportLocked[ix, iy] = true;
            }

            // Helper: sebuah sel dianggap "solid penuh pendukung" hanya jika solid dan belum diubah jadi slope
            bool IsFullSolid(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && solid[x, y] && slopes[x, y] == SlopeKind.None;
            bool IsEmptyAir(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && !solid[x, y] && slopes[x, y] == SlopeKind.None;
            bool CanBeSloped(int x, int y)
            {
                if (x < 2 || x >= w - 2 || y < 2 || y >= h - 2) return false;
                if (slopes[x, y] != SlopeKind.None) return false;
                if (solid[x, y] && supportLocked[x, y]) return false;
                if (protectUpperZone && (minY + y) > -4) return false;
                return true;
            }

            // PASS 1: Lereng landai 2:1 (2 tile lebar) — prioritas utama supaya gua melengkung panjang dan organik
            for (int iy = 2; iy < h - 2; iy++)
            {
                for (int ix = 2; ix < w - 3; ix++)
                {
                    if (!CanBeSloped(ix, iy) || !CanBeSloped(ix + 1, iy)) continue;

                    // 1a. 2:1 TL Floor (Low @ ix, High @ ix+1; naik ke kanan, bersandar ke S & E)
                    bool tlBase = IsFullSolid(ix, iy - 1) && IsFullSolid(ix + 1, iy - 1) && IsFullSolid(ix + 2, iy)
                               && IsEmptyAir(ix, iy + 1) && IsEmptyAir(ix + 1, iy + 1) && IsEmptyAir(ix - 1, iy)
                               && IsEmptyAir(ix - 1, iy + 1)
                               && !solid[ix, iy]; // ix air, ix+1 boleh air (concave fill) atau solid step (bevel)
                    if (tlBase && rng.NextDouble() <= slopeChance)
                    {
                        slopes[ix, iy] = SlopeKind.Slope21_TL_Low;
                        slopes[ix + 1, iy] = SlopeKind.Slope21_TL_High;
                        supportLocked[ix, iy - 1] = true;
                        supportLocked[ix + 1, iy - 1] = true;
                        supportLocked[ix + 2, iy] = true;
                        continue;
                    }

                    // 1b. 2:1 TR Floor (High @ ix, Low @ ix+1; naik ke kiri, bersandar ke S & W)
                    bool trBase = IsFullSolid(ix, iy - 1) && IsFullSolid(ix + 1, iy - 1) && IsFullSolid(ix - 1, iy)
                               && IsEmptyAir(ix, iy + 1) && IsEmptyAir(ix + 1, iy + 1) && IsEmptyAir(ix + 2, iy)
                               && IsEmptyAir(ix + 2, iy + 1)
                               && !solid[ix + 1, iy];
                    if (trBase && rng.NextDouble() <= slopeChance)
                    {
                        slopes[ix, iy] = SlopeKind.Slope21_TR_High;
                        slopes[ix + 1, iy] = SlopeKind.Slope21_TR_Low;
                        supportLocked[ix, iy - 1] = true;
                        supportLocked[ix + 1, iy - 1] = true;
                        supportLocked[ix - 1, iy] = true;
                        continue;
                    }

                    // 1c. 2:1 BL Ceiling (Low @ ix, High @ ix+1; langit-langit miring, bersandar ke N & E)
                    bool blBase = IsFullSolid(ix, iy + 1) && IsFullSolid(ix + 1, iy + 1) && IsFullSolid(ix + 2, iy)
                               && IsEmptyAir(ix, iy - 1) && IsEmptyAir(ix + 1, iy - 1) && IsEmptyAir(ix - 1, iy)
                               && IsEmptyAir(ix - 1, iy - 1)
                               && !solid[ix, iy];
                    if (blBase && rng.NextDouble() <= slopeChance)
                    {
                        slopes[ix, iy] = SlopeKind.Slope21_BL_Low;
                        slopes[ix + 1, iy] = SlopeKind.Slope21_BL_High;
                        supportLocked[ix, iy + 1] = true;
                        supportLocked[ix + 1, iy + 1] = true;
                        supportLocked[ix + 2, iy] = true;
                        continue;
                    }

                    // 1d. 2:1 BR Ceiling (High @ ix, Low @ ix+1; langit-langit miring, bersandar ke N & W)
                    bool brBase = IsFullSolid(ix, iy + 1) && IsFullSolid(ix + 1, iy + 1) && IsFullSolid(ix - 1, iy)
                               && IsEmptyAir(ix, iy - 1) && IsEmptyAir(ix + 1, iy - 1) && IsEmptyAir(ix + 2, iy)
                               && IsEmptyAir(ix + 2, iy - 1)
                               && !solid[ix + 1, iy];
                    if (brBase && rng.NextDouble() <= slopeChance)
                    {
                        slopes[ix, iy] = SlopeKind.Slope21_BR_High;
                        slopes[ix + 1, iy] = SlopeKind.Slope21_BR_Low;
                        supportLocked[ix, iy + 1] = true;
                        supportLocked[ix + 1, iy + 1] = true;
                        supportLocked[ix - 1, iy] = true;
                    }
                }
            }

            // PASS 2: Miring 45° (1:1) — mengisi sisa sudut cekung & memotong ujung tangga kotak yang tersisa
            for (int iy = 2; iy < h - 2; iy++)
            {
                for (int ix = 2; ix < w - 2; ix++)
                {
                    if (!CanBeSloped(ix, iy)) continue;

                    bool n = IsFullSolid(ix, iy + 1);
                    bool s = IsFullSolid(ix, iy - 1);
                    bool e = IsFullSolid(ix + 1, iy);
                    bool wSide = IsFullSolid(ix - 1, iy);

                    bool nAir = IsEmptyAir(ix, iy + 1);
                    bool sAir = IsEmptyAir(ix, iy - 1);
                    bool eAir = IsEmptyAir(ix + 1, iy);
                    bool wAir = IsEmptyAir(ix - 1, iy);

                    // 45° TL (bersandar S & E, terbuka N & W)
                    if (s && e && nAir && wAir && IsFullSolid(ix + 1, iy - 1) && IsEmptyAir(ix - 1, iy + 1))
                    {
                        if (rng.NextDouble() <= slopeChance)
                        {
                            slopes[ix, iy] = SlopeKind.Slope45_TL;
                            supportLocked[ix, iy - 1] = true;
                            supportLocked[ix + 1, iy] = true;
                            supportLocked[ix + 1, iy - 1] = true;
                            continue;
                        }
                    }

                    // 45° TR (bersandar S & W, terbuka N & E)
                    if (s && wSide && nAir && eAir && IsFullSolid(ix - 1, iy - 1) && IsEmptyAir(ix + 1, iy + 1))
                    {
                        if (rng.NextDouble() <= slopeChance)
                        {
                            slopes[ix, iy] = SlopeKind.Slope45_TR;
                            supportLocked[ix, iy - 1] = true;
                            supportLocked[ix - 1, iy] = true;
                            supportLocked[ix - 1, iy - 1] = true;
                            continue;
                        }
                    }

                    // 45° BL (langit-langit: bersandar N & E, terbuka S & W)
                    if (n && e && sAir && wAir && IsFullSolid(ix + 1, iy + 1) && IsEmptyAir(ix - 1, iy - 1))
                    {
                        if (rng.NextDouble() <= slopeChance)
                        {
                            slopes[ix, iy] = SlopeKind.Slope45_BL;
                            supportLocked[ix, iy + 1] = true;
                            supportLocked[ix + 1, iy] = true;
                            supportLocked[ix + 1, iy + 1] = true;
                            continue;
                        }
                    }

                    // 45° BR (langit-langit: bersandar N & W, terbuka S & E)
                    if (n && wSide && sAir && eAir && IsFullSolid(ix - 1, iy + 1) && IsEmptyAir(ix + 1, iy - 1))
                    {
                        if (rng.NextDouble() <= slopeChance)
                        {
                            slopes[ix, iy] = SlopeKind.Slope45_BR;
                            supportLocked[ix, iy + 1] = true;
                            supportLocked[ix - 1, iy] = true;
                            supportLocked[ix - 1, iy + 1] = true;
                        }
                    }
                }
            }

            return slopes;
        }

        private void PaintBackgroundSilhouettes(float offX, float offY, bool[,] solid, System.Random rng)
        {
            if (bgSilhouetteTilemap == null) return;

            bgSilhouetteTilemap.ClearAllTiles();
            bool hasAnyBgTile = bgSilhouetteTile != null || tier1BgSilhouetteTile != null || tier2BgSilhouetteTile != null || tier3BgSilhouetteTile != null;
            if (!generateBackgroundSilhouettes || !hasAnyBgTile) return;

            int w = Width;
            int h = Height;
            bool[,] bgSolid = new bool[w, h];
            for (int iy = 0; iy < h; iy++)
            {
                int wy = minY + iy;
                if (wy > -1) continue;

                for (int ix = 0; ix < w; ix++)
                {
                    if (solid[ix, iy]) continue;

                    float nx = offX + 91.4f + (ix * 0.068f);
                    float ny = offY + 47.2f + (iy * 0.105f);
                    float n = Mathf.PerlinNoise(nx, ny);
                    if (n > 0.48f)
                    {
                        bgSolid[ix, iy] = true;
                    }
                }
            }

            if (removeOneBlockThinFeatures)
            {
                PruneOneBlockFeatures(bgSolid, null, minFloatingIslandBlocks);
            }

            SlopeKind[,] bgSlopes = (enableDiagonalSlopes && bgSilhouetteSlopes.HasAny)
                ? ComputeDiagonalSlopes(bgSolid, null, rng, protectUpperZone: false)
                : new SlopeKind[w, h];

            for (int iy = 0; iy < h; iy++)
            {
                int wy = minY + iy;
                if (wy > -1) continue;
                for (int ix = 0; ix < w; ix++)
                {
                    SlopeKind sk = bgSlopes[ix, iy];
                    if (sk != SlopeKind.None)
                    {
                        TileBase sTile = bgSilhouetteSlopes.GetTile(sk);
                        if (sTile != null)
                        {
                            bgSilhouetteTilemap.SetTile(new Vector3Int(minX + ix, wy, 0), sTile);
                            continue;
                        }
                    }

                    if (bgSolid[ix, iy])
                    {
                        int tier = ResolveTierForCell(ix, wy, offX, offY);
                        TileBase bgTile = GetBgSilhouetteTileForTier(tier);
                        if (bgTile != null)
                        {
                            bgSilhouetteTilemap.SetTile(new Vector3Int(minX + ix, wy, 0), bgTile);
                        }
                    }
                }
            }
            bgSilhouetteTilemap.CompressBounds();
        }

        private void PlaceGameplayObjects(System.Random rng, bool[,] solid, SlopeKind[,] slopes, int subCenterX, int subShelfY, bool subOnRight)
        {
            List<Vector2> occupiedSpots = new List<Vector2>();

            // A. Spot Kapal Selam duduk tepat di rak Tier 3
            Vector2 subPos = new Vector2(subCenterX + 0.5f, subShelfY + 2.25f);
            if (submarineSpot != null)
            {
                submarineSpot.position = new Vector3(subPos.x, subPos.y, submarineSpot.position.z);
            }
            occupiedSpots.Add(subPos);

            // Kumpulkan kandidat rak batu DATAR (bukan tile miring) & ruang air terbuka per tier
            List<Vector2> tier1Ledges = FindFloorLedges(solid, slopes, -13, -3, 2, 1);
            List<Vector2> tier2Ledges = FindFloorLedges(solid, slopes, -35, -14, 2, 1);
            List<Vector2> tier3Ledges = FindFloorLedges(solid, slopes, -57, -36, 2, 1);

            List<Vector2> tier2Water = FindOpenWater(solid, slopes, -35, -14, 2);
            List<Vector2> tier3Water = FindOpenWater(solid, slopes, -56, -37, 2);

            // B. Oxygen Vents (1 di Tier 2, 1 di Tier 3 sisi berlawanan dari Kapal Selam)
            if (oxygenVents != null && oxygenVents.Length > 0)
            {
                if (oxygenVents[0] != null)
                {
                    Vector2 p = PickFarPoint(rng, tier2Ledges, occupiedSpots, 4.5f, new Vector2(14f, -28f));
                    oxygenVents[0].position = new Vector3(p.x, p.y + 0.55f, 0f);
                    occupiedSpots.Add(p);
                }

                for (int i = 1; i < oxygenVents.Length; i++)
                {
                    if (oxygenVents[i] == null) continue;
                    // Prioritaskan sisi berlawanan dari Spot Kapal Selam di Tier 3
                    List<Vector2> oppLedges = tier3Ledges.FindAll(v => subOnRight ? v.x < -1f : v.x > 1f);
                    List<Vector2> pool = oppLedges.Count > 0 ? oppLedges : tier3Ledges;
                    Vector2 p = PickFarPoint(rng, pool, occupiedSpots, 5.5f, new Vector2(subOnRight ? -12f : 12f, -54f));
                    oxygenVents[i].position = new Vector3(p.x, p.y + 0.55f, 0f);
                    occupiedSpots.Add(p);
                }
            }

            // C. Jejak Puing Besi progresif menuju Spot Kapal Selam
            if (wreckageProps != null && wreckageProps.Length > 0)
            {
                for (int i = 0; i < wreckageProps.Length; i++)
                {
                    if (wreckageProps[i] == null) continue;
                    List<Vector2> pool;
                    if (i == 0) pool = tier1Ledges.Count > 0 ? tier1Ledges : tier2Ledges;
                    else if (i < 4) pool = FilterNearSide(tier2Ledges, subPos.x, 20f);
                    else pool = FilterNearSide(tier3Ledges, subPos.x, 10f);

                    Vector2 fallback = Vector2.Lerp(new Vector2(subPos.x * 0.4f, -10f), subPos, (float)i / Mathf.Max(1, wreckageProps.Length - 1));
                    Vector2 p = PickFarPoint(rng, pool, occupiedSpots, 3.0f, fallback);
                    wreckageProps[i].position = new Vector3(p.x, p.y + 0.35f, 0f);
                    occupiedSpots.Add(p);
                }
            }

            // D. Flora Bioluminesensi penunjuk jalur turun di Tier 2 & Tier 3
            if (biolumFlora != null)
            {
                List<Vector2> deepLedges = new List<Vector2>(tier2Ledges);
                deepLedges.AddRange(tier3Ledges);
                for (int i = 0; i < biolumFlora.Length; i++)
                {
                    if (biolumFlora[i] == null) continue;
                    List<Vector2> pool = (i % 2 == 0) ? tier2Ledges : tier3Ledges;
                    if (pool.Count == 0) pool = deepLedges;
                    Vector2 p = PickFarPoint(rng, pool, occupiedSpots, 4.5f, new Vector2(0f, -25f - i * 5f));
                    biolumFlora[i].position = new Vector3(p.x, p.y + 0.25f, 0f);
                    occupiedSpots.Add(p);
                }
            }

            // E. Bulu Babi menempel di atas permukaan batu (jauh dari spawn Acep & fasilitas)
            if (urchinHazards != null)
            {
                List<Vector2> safeT1 = tier1Ledges.FindAll(v => Vector2.Distance(v, new Vector2(0f, 0.15f)) > 7.0f);
                for (int i = 0; i < urchinHazards.Length; i++)
                {
                    if (urchinHazards[i] == null) continue;
                    List<Vector2> pool = i < 2 ? safeT1 : (i < 4 ? tier2Ledges : tier3Ledges);
                    if (pool.Count == 0) pool = tier2Ledges.Count > 0 ? tier2Ledges : tier3Ledges;
                    Vector2 p = PickFarPoint(rng, pool, occupiedSpots, 4.2f, new Vector2((i % 2 == 0 ? -8f : 8f), -18f - i * 6f));
                    urchinHazards[i].position = new Vector3(p.x, p.y + 0.38f, 0f);
                    occupiedSpots.Add(p);
                }
            }

            // F. Ubur-ubur di ruang air terbuka per tier
            if (jellyfishHazards != null)
            {
                List<Vector2> tier1Water = FindOpenWater(solid, slopes, -12, -2, 2).FindAll(v => Vector2.Distance(v, new Vector2(0f, 0.15f)) > 6.5f);
                for (int i = 0; i < jellyfishHazards.Length; i++)
                {
                    if (jellyfishHazards[i] == null) continue;
                    List<Vector2> pool = i < 2 ? tier1Water : (i < 4 ? tier2Water : tier3Water);
                    if (pool.Count == 0) pool = tier2Water.Count > 0 ? tier2Water : tier3Water;
                    Vector2 p = PickFarPoint(rng, pool, occupiedSpots, 4.5f, new Vector2((i % 2 == 0 ? -7f : 7f), -12f - i * 8f));
                    jellyfishHazards[i].position = new Vector3(p.x, p.y, 0f);
                    occupiedSpots.Add(p);
                }
            }

            // G. Ikan Tier 2 (pasif) di ruang air terbuka Tier 2
            if (midTierFish != null)
            {
                for (int i = 0; i < midTierFish.Length; i++)
                {
                    if (midTierFish[i] == null) continue;
                    Vector2 p = PickFarPoint(rng, tier2Water, occupiedSpots, 4.5f, new Vector2((i % 2 == 0 ? -9f : 9f), -25f));
                    midTierFish[i].position = new Vector3(p.x, p.y, 0f);
                    occupiedSpots.Add(p);
                }
            }

            // H. Ikan Predator Tier 3 di ruang air terbuka Tier 3 (tidak menumpuk di atas spot kapal selam)
            if (deepPredators != null)
            {
                for (int i = 0; i < deepPredators.Length; i++)
                {
                    if (deepPredators[i] == null) continue;
                    Vector2 p = PickFarPoint(rng, tier3Water, occupiedSpots, 5.5f, new Vector2(subOnRight ? -10f : 10f, -47f));
                    deepPredators[i].position = new Vector3(p.x, p.y, 0f);
                    occupiedSpots.Add(p);
                }
            }
        }

        // ─────────────────────── CARVING & QUERY HELPERS ───────────────
        private void CarvePoint(bool[,] solid, bool[,] carvedMask, int wx, int wy, int radius)
        {
            if (radius <= 0)
            {
                int ix = wx - minX;
                int iy = wy - minY;
                if (IsInterior(ix, iy))
                {
                    solid[ix, iy] = false;
                    carvedMask[ix, iy] = true;
                }
                return;
            }
            CarveEllipse(solid, carvedMask, wx, wy, radius, radius);
        }

        private void CarveEllipse(bool[,] solid, bool[,] carvedMask, int cx, int cy, int rx, int ry)
        {
            for (int dy = -ry; dy <= ry; dy++)
            {
                for (int dx = -rx; dx <= rx; dx++)
                {
                    float norm = ((dx * dx) / (float)(rx * rx)) + ((dy * dy) / (float)(ry * ry));
                    if (norm <= 1.0f)
                    {
                        int ix = (cx + dx) - minX;
                        int iy = (cy + dy) - minY;
                        if (IsInterior(ix, iy))
                        {
                            solid[ix, iy] = false;
                            carvedMask[ix, iy] = true;
                        }
                    }
                }
            }
        }

        private void SetLockedSolid(bool[,] solid, bool[,] carvedMask, bool[,] lockedSolid, int wx, int wy)
        {
            int ix = wx - minX;
            int iy = wy - minY;
            if (ix >= 0 && ix < Width && iy >= 0 && iy < Height)
            {
                solid[ix, iy] = true;
                lockedSolid[ix, iy] = true;
                carvedMask[ix, iy] = false;
            }
        }

        private bool IsInterior(int ix, int iy)
        {
            return ix >= 2 && ix < Width - 2 && iy >= 2 && iy < Height - 1;
        }

        private void PruneOneBlockFeatures(bool[,] grid, bool[,] lockedSolid, int minIslandBlocks)
        {
            int w = Width;
            int h = Height;

            // 1. Iteratively remove any solid cell that is NOT part of at least one 2x2 solid block.
            //    Eliminates 1x1 dots, 1-block spikes/nubs, 1-block horizontal strips, and 1-block vertical pillars.
            for (int iter = 0; iter < 12; iter++)
            {
                bool changed = false;
                bool[,] toRemove = new bool[w, h];

                for (int iy = 1; iy < h - 1; iy++)
                {
                    for (int ix = 1; ix < w - 1; ix++)
                    {
                        if (!grid[ix, iy]) continue;
                        if (lockedSolid != null && lockedSolid[ix, iy]) continue;

                        bool hasNE = grid[ix + 1, iy] && grid[ix, iy + 1] && grid[ix + 1, iy + 1];
                        bool hasNW = grid[ix - 1, iy] && grid[ix, iy + 1] && grid[ix - 1, iy + 1];
                        bool hasSE = grid[ix + 1, iy] && grid[ix, iy - 1] && grid[ix + 1, iy - 1];
                        bool hasSW = grid[ix - 1, iy] && grid[ix, iy - 1] && grid[ix - 1, iy - 1];

                        if (!hasNE && !hasNW && !hasSE && !hasSW)
                        {
                            toRemove[ix, iy] = true;
                            changed = true;
                        }
                    }
                }

                if (!changed) break;

                for (int iy = 1; iy < h - 1; iy++)
                    for (int ix = 1; ix < w - 1; ix++)
                        if (toRemove[ix, iy]) grid[ix, iy] = false;
            }

            // 2. Remove tiny isolated floating islands smaller than minIslandBlocks (preserving locked cells)
            if (minIslandBlocks > 1)
            {
                bool[,] visited = new bool[w, h];
                List<Vector2Int> comp = new List<Vector2Int>();
                Queue<Vector2Int> queue = new Queue<Vector2Int>();

                for (int iy = 1; iy < h - 1; iy++)
                {
                    for (int ix = 1; ix < w - 1; ix++)
                    {
                        if (!grid[ix, iy] || visited[ix, iy]) continue;

                        comp.Clear();
                        queue.Clear();
                        bool touchesLockedOrEdge = false;
                        visited[ix, iy] = true;
                        queue.Enqueue(new Vector2Int(ix, iy));

                        while (queue.Count > 0)
                        {
                            Vector2Int cur = queue.Dequeue();
                            comp.Add(cur);
                            if (cur.x == 0 || cur.x == w - 1 || cur.y == 0 || cur.y == h - 1 ||
                                (lockedSolid != null && lockedSolid[cur.x, cur.y]))
                            {
                                touchesLockedOrEdge = true;
                            }

                            int[] dxs = { -1, 1, 0, 0 };
                            int[] dys = { 0, 0, -1, 1 };
                            for (int d = 0; d < 4; d++)
                            {
                                int nx = cur.x + dxs[d];
                                int ny = cur.y + dys[d];
                                if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                                if (grid[nx, ny] && !visited[nx, ny])
                                {
                                    visited[nx, ny] = true;
                                    queue.Enqueue(new Vector2Int(nx, ny));
                                }
                            }
                        }

                        if (!touchesLockedOrEdge && comp.Count < minIslandBlocks)
                        {
                            for (int i = 0; i < comp.Count; i++)
                            {
                                grid[comp[i].x, comp[i].y] = false;
                            }
                        }
                    }
                }
            }
        }

        private int CountSolidNeighbors(bool[,] solid, int cx, int cy)
        {
            int count = 0;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    if (solid[cx + dx, cy + dy]) count++;
                }
            }
            return count;
        }

        private List<Vector2> FindFloorLedges(bool[,] solid, SlopeKind[,] slopes, int wyMin, int wyMax, int minClearAbove, int minClearSides)
        {
            List<Vector2> results = new List<Vector2>();
            int w = Width;
            int h = Height;

            for (int wy = wyMin; wy <= wyMax; wy++)
            {
                int iy = wy - minY;
                if (iy <= 1 || iy >= h - minClearAbove - 1) continue;

                for (int ix = 3; ix < w - 3; ix++)
                {
                    // Harus tepat di atas batu solid DATAR (bukan slope) & ruang atasnya kosong (bukan slope fill)
                    bool occupiedHere = solid[ix, iy] || (slopes != null && slopes[ix, iy] != SlopeKind.None);
                    bool flatFloorBelow = solid[ix, iy - 1] && (slopes == null || slopes[ix, iy - 1] == SlopeKind.None);
                    if (occupiedHere || !flatFloorBelow) continue;

                    bool clear = true;
                    for (int dy = 0; dy < minClearAbove && clear; dy++)
                    {
                        for (int dx = -minClearSides; dx <= minClearSides; dx++)
                        {
                            if (solid[ix + dx, iy + dy] || (slopes != null && slopes[ix + dx, iy + dy] != SlopeKind.None))
                            {
                                clear = false;
                                break;
                            }
                        }
                    }

                    if (clear)
                    {
                        results.Add(new Vector2(minX + ix + 0.5f, wy));
                    }
                }
            }
            return results;
        }

        private List<Vector2> FindOpenWater(bool[,] solid, SlopeKind[,] slopes, int wyMin, int wyMax, int clearanceRadius)
        {
            List<Vector2> results = new List<Vector2>();
            int w = Width;
            int h = Height;

            for (int wy = wyMin; wy <= wyMax; wy++)
            {
                int iy = wy - minY;
                if (iy < clearanceRadius + 1 || iy >= h - clearanceRadius - 1) continue;

                for (int ix = clearanceRadius + 2; ix < w - clearanceRadius - 2; ix++)
                {
                    if (solid[ix, iy] || (slopes != null && slopes[ix, iy] != SlopeKind.None)) continue;

                    bool clear = true;
                    for (int dy = -clearanceRadius; dy <= clearanceRadius && clear; dy++)
                    {
                        for (int dx = -clearanceRadius; dx <= clearanceRadius; dx++)
                        {
                            if (solid[ix + dx, iy + dy] || (slopes != null && slopes[ix + dx, iy + dy] != SlopeKind.None))
                            {
                                clear = false;
                                break;
                            }
                        }
                    }

                    if (clear)
                    {
                        results.Add(new Vector2(minX + ix + 0.5f, wy + 0.5f));
                    }
                }
            }
            return results;
        }

        private static List<Vector2> FilterNearSide(List<Vector2> list, float targetX, float maxAbsDx)
        {
            List<Vector2> filtered = list.FindAll(v => Mathf.Abs(v.x - targetX) <= maxAbsDx);
            return filtered.Count > 0 ? filtered : list;
        }

        private static Vector2 PickFarPoint(
            System.Random rng,
            List<Vector2> candidates,
            List<Vector2> occupied,
            float minSpacing,
            Vector2 fallback)
        {
            if (candidates == null || candidates.Count == 0) return fallback;

            // Coba cari kandidat yang berjarak >= minSpacing dari semua titik terpakai
            int attempts = Mathf.Min(35, candidates.Count);
            for (int a = 0; a < attempts; a++)
            {
                Vector2 pick = candidates[rng.Next(candidates.Count)];
                if (IsFarFromAll(pick, occupied, minSpacing))
                {
                    return pick;
                }
            }

            // Fallback: cari kandidat dengan jarak terdekat paling besar
            Vector2 best = candidates[rng.Next(candidates.Count)];
            float bestMinDist = -1f;
            for (int i = 0; i < Mathf.Min(40, candidates.Count); i++)
            {
                Vector2 c = candidates[rng.Next(candidates.Count)];
                float minDist = float.MaxValue;
                for (int j = 0; j < occupied.Count; j++)
                {
                    float d = Vector2.Distance(c, occupied[j]);
                    if (d < minDist) minDist = d;
                }
                if (minDist > bestMinDist)
                {
                    bestMinDist = minDist;
                    best = c;
                }
            }
            return best;
        }

        private static bool IsFarFromAll(Vector2 p, List<Vector2> occupied, float minSpacing)
        {
            float sqMin = minSpacing * minSpacing;
            for (int i = 0; i < occupied.Count; i++)
            {
                if ((p - occupied[i]).sqrMagnitude < sqMin) return false;
            }
            return true;
        }
    }
}
