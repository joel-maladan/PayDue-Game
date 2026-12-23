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
    [ExecuteAlways]
    [DefaultExecutionOrder(-100)]
    public class OceanMapGenerator : MonoBehaviour
    {
        [Header("Referensi Tilemap & Swap Tile Final")]
        [SerializeField] private Tilemap terrainTilemap;
        [SerializeField] private Tilemap bgSilhouetteTilemap;
        [SerializeField] private Tilemap bgNearTilemap;
        [SerializeField] private Tilemap bgMidTilemap;
        [SerializeField] private Tilemap bgFarTilemap;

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
        [SerializeField] private int tier1BaseBoundaryY = -16;
        [SerializeField] private int tier2BaseBoundaryY = -50;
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
        [SerializeField, Range(0f, 1f)] private float slopeChance = 0.65f;
        [SerializeField] private bool allowShallow21Slopes = false;
        [SerializeField, Min(0.1f)] private float interiorDepthMaxTiles = 4.0f;
        [SerializeField] private CoralSlopeTileSet terrainSlopes;
        [SerializeField] private CoralSlopeTileSet bgSilhouetteSlopes;

        [SerializeField] private bool generateBackgroundSilhouettes = true;

        [Header("Dekorasi Tanaman Sunpetall (Auto-Spawn)")]
        [SerializeField] private bool spawnSunpetallProps = true;
        [SerializeField] private GameObject[] floorSunpetallPrefabs;
        [SerializeField] private GameObject[] ceilingSunpetallPrefabs;
        [SerializeField, Range(0f, 1f)] private float floorPropDensity = 0.28f;
        [SerializeField, Range(0f, 1f)] private float ceilingPropDensity = 0.22f;

        [Header("Seed & Mode Generate (1 Seed per Hari)")]
        [SerializeField] private bool generateOnStart = true;
        [SerializeField] private bool useFixedSeed = false;
        [SerializeField] private int fixedSeed = 1042;
        [SerializeField] private int lastGeneratedSeed;

        [Header("Ukuran Map & Bentuk Gua Organik")]
        [SerializeField] private int minX = -42;
        [SerializeField] private int maxX = 41;
        [SerializeField] private int minY = -84;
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
        [SerializeField] private Unity.Cinemachine.CinemachineConfiner2D confiner;
        [SerializeField] private Transform[] shallowFish;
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
            if (Application.isPlaying && generateOnStart && terrainTilemap != null && HasAnyTerrainTile())
            {
                GenerateMap(ResolveSeedForCurrentDay());
            }
        }

        private void OnEnable()
        {
            if (!Application.isPlaying && terrainTilemap != null)
            {
                PublishDepthFromCurrentTilemap();
            }
        }

        [ContextMenu("Refresh Shader Depth Preview")]
        public void PublishDepthFromCurrentTilemap()
        {
            if (terrainTilemap == null) return;
            int w = Width, h = Height;
            if (w <= 0 || h <= 0) return;
            bool[,] solid = new bool[w, h];
            SlopeKind[,] slopes = new SlopeKind[w, h];
            var tiles = terrainTilemap.GetTilesBlock(new BoundsInt(minX, minY, 0, w, h, 1));
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                TileBase t = tiles[x + y * w];
                if (t == null) continue;
                bool isSlope = t.name.Contains("Slope") || t.name.Contains("45_") || t.name.Contains("21_");
                if (isSlope) slopes[x, y] = SlopeKind.Slope45_TL;
                else solid[x, y] = true;
            }
            PublishDepth(solid, slopes);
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

            if (confiner && confiner.BoundingShape2D is PolygonCollider2D bounds)
            {
                Vector2 Corner(float x, float y) => bounds.transform.InverseTransformPoint(new Vector3(x, y)) - (Vector3)bounds.offset;
                bounds.points = new[] { Corner(minX, minY), Corner(maxX + 1, minY),
                    Corner(maxX + 1, maxY + 1), Corner(minX, maxY + 1) };
                confiner.InvalidateBoundingShapeCache();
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

                    float threshold = wy >= tier1BaseBoundaryY ? tier1FillThreshold
                                    : (wy >= tier2BaseBoundaryY ? tier2FillThreshold : tier3FillThreshold);

                    // Reinforce the two ridges separating the three swim lanes.
                    float u = (ix + .5f) / w;
                    if (wy < tier1BaseBoundaryY && wy > tier2BaseBoundaryY &&
                        Mathf.Abs(Mathf.Abs(u - .5f) - .15f) < .045f)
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

            // Connect each lane at the actual crossing depth, including the shelf approach.
            int X(float u) => Mathf.RoundToInt(Mathf.Lerp(minX, maxX, u));
            int subShelfY = minY + Mathf.Max(4, Mathf.RoundToInt(h * .06f));
            bool subOnRight = rng.NextDouble() >= .35;
            int subCenterX = X(subOnRight ? .78f : .22f);
            int bottom = subShelfY + 5;
            int entrance = Mathf.RoundToInt(Mathf.Lerp(0, tier1BaseBoundaryY, .25f));
            int spacing = Mathf.Max(10, Mathf.RoundToInt((entrance - bottom) / 5f));
            float[] lanes = { .2f, .5f, .8f };
            for (int y = entrance; y >= bottom; y--)
            {
                for (int i = 0; i < lanes.Length; i++)
                {
                    float center = .2f + i * .3f;
                    lanes[i] = Mathf.Clamp(lanes[i] + (float)(rng.NextDouble() - .5) * 2.5f / w,
                        center - .075f, center + .075f);
                    int x = X(lanes[i]);
                    CarveEllipse(solid, carvedMask, x, y, rng.Next(3, 5), 3);
                    if ((entrance - y + 4 * i) % spacing == spacing / 2)
                        CarveEllipse(solid, carvedMask, x + rng.Next(-1, 2) * 4, y, rng.Next(5, 8), 4);
                }
                if ((y - bottom) % spacing == 0)
                    for (int x = X(lanes[0]); x <= X(lanes[2]); x += 2)
                        CarveEllipse(solid, carvedMask, x, y, 3, 3);
            }
            CarveEllipse(solid, carvedMask, subCenterX, subShelfY + 4, 7, 5);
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
            terrainTilemap.RefreshAllTiles();
            terrainTilemap.CompressBounds();

            TilemapCollider2D tmCol = terrainTilemap.GetComponent<TilemapCollider2D>();
            CompositeCollider2D compCol = terrainTilemap.GetComponent<CompositeCollider2D>();
            if (tmCol != null) tmCol.ProcessTilemapChanges();
            if (compCol != null) compCol.GenerateGeometry();
            Physics2D.SyncTransforms();

            // 7. Lukis Layer Siluet Batu Latar Belakang (Depth Illusion) termasuk tile miring parallax
            PaintBackgroundSilhouettes(offX, offY, rng);

            // 8. Auto-Place seluruh objek gameplay di titik yang terbukti aman & datar (tidak di atas tile miring)
            PublishDepth(solid, terrainSlopeGrid);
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
            for (int iy = 2; allowShallow21Slopes && iy < h - 2; iy++)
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

        private void PaintBackgroundSilhouettes(float offX, float offY, System.Random rng)
        {
            bool hasAnyBgTile = bgSilhouetteTile != null || tier1BgSilhouetteTile != null || tier2BgSilhouetteTile != null || tier3BgSilhouetteTile != null;
            if (!generateBackgroundSilhouettes || !hasAnyBgTile)
            {
                if (bgSilhouetteTilemap != null) bgSilhouetteTilemap.ClearAllTiles();
                if (bgNearTilemap != null) bgNearTilemap.ClearAllTiles();
                if (bgMidTilemap != null) bgMidTilemap.ClearAllTiles();
                if (bgFarTilemap != null) bgFarTilemap.ClearAllTiles();
                return;
            }

            // Layer 1 (terdekat, factorY=1.00): permukaan atas bersih terbuka, goa mulai muncul pelan saat masuk lebih dalam
            PaintSingleBackgroundLayer(bgSilhouetteTilemap, offX, offY, rng,
                91.4f, 47.2f, 0.062f, 0.088f, 0.57f, -8, 18f);

            // Layer 2-4 (parallax goa makin jauh): zona atas lapang/sedikit siluet rendah, lalu penuh saat masuk Twilight & Deep
            PaintSingleBackgroundLayer(bgNearTilemap, offX, offY, new System.Random(lastGeneratedSeed + 101),
                173.2f, 83.6f, 0.050f, 0.068f, 0.54f, -4, 12f);
            PaintSingleBackgroundLayer(bgMidTilemap, offX, offY, new System.Random(lastGeneratedSeed + 202),
                261.7f, 139.1f, 0.038f, 0.052f, 0.50f, -2, 8f);
            PaintSingleBackgroundLayer(bgFarTilemap, offX, offY, new System.Random(lastGeneratedSeed + 303),
                349.3f, 211.8f, 0.026f, 0.036f, 0.45f, -1, 5f);
        }

        private void PaintSingleBackgroundLayer(
            Tilemap target,
            float offX,
            float offY,
            System.Random rng,
            float seedOffX,
            float seedOffY,
            float scaleX,
            float scaleY,
            float threshold,
            int maxSurfaceY,
            float shallowTransitionDepth)
        {
            if (target == null) return;

            target.ClearAllTiles();

            int w = Width;
            int h = Height;
            bool[,] bgSolid = new bool[w, h];
            float fadeDepth = Mathf.Max(1f, shallowTransitionDepth);
            for (int iy = 0; iy < h; iy++)
            {
                int wy = minY + iy;
                if (wy > maxSurfaceY) continue;

                // Di bagian atas yang dangkal, naikkan threshold secara halus agar air tetap lapang
                // dan hanya sedikit siluet rendah; makin turun ke zona dalam, goa makin penuh.
                float depthBelowTop = maxSurfaceY - wy;
                float shallowEase = 1f - Mathf.Clamp01(depthBelowTop / fadeDepth);
                float localThreshold = threshold + (shallowEase * shallowEase) * 0.34f;

                for (int ix = 0; ix < w; ix++)
                {
                    float nx = offX + seedOffX + (ix * scaleX);
                    float ny = offY + seedOffY + (iy * scaleY);
                    float n = Mathf.PerlinNoise(nx, ny);
                    if (n > localThreshold)
                    {
                        bgSolid[ix, iy] = true;
                    }
                }
            }

            // 1 pass cellular smoothing agar kontur goa lebih mulus dan tidak pecah jadi gumpalan kecil.
            bool[,] smoothed = new bool[w, h];
            for (int iy = 1; iy < h - 1; iy++)
            {
                for (int ix = 1; ix < w - 1; ix++)
                {
                    int neighbors = 0;
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (bgSolid[ix + dx, iy + dy]) neighbors++;
                    smoothed[ix, iy] = neighbors >= 5;
                }
            }
            bgSolid = smoothed;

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
                if (wy > maxSurfaceY) continue;
                for (int ix = 0; ix < w; ix++)
                {
                    SlopeKind sk = bgSlopes[ix, iy];
                    if (sk != SlopeKind.None)
                    {
                        TileBase sTile = bgSilhouetteSlopes.GetTile(sk);
                        if (sTile != null)
                        {
                            target.SetTile(new Vector3Int(minX + ix, wy, 0), sTile);
                            continue;
                        }
                    }

                    if (bgSolid[ix, iy])
                    {
                        int tier = ResolveTierForCell(ix, wy, offX, offY);
                        TileBase bgTile = GetBgSilhouetteTileForTier(tier);
                        if (bgTile != null)
                        {
                            target.SetTile(new Vector3Int(minX + ix, wy, 0), bgTile);
                        }
                    }
                }
            }
            target.RefreshAllTiles();
            target.CompressBounds();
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
            int t1 = tier1BaseBoundaryY, t2 = tier2BaseBoundaryY;
            var tier1Ledges = FindFloorLedges(solid, slopes, t1, -3, 2, 1);
            var tier2Ledges = FindFloorLedges(solid, slopes, t2, t1 - 1, 2, 1);
            var tier3Ledges = FindFloorLedges(solid, slopes, minY + 2, t2 - 1, 2, 1);
            var tier2Water = FindOpenWater(solid, slopes, t2, t1 - 1, 2);
            var tier3Water = FindOpenWater(solid, slopes, minY + 3, t2 - 1, 2);
            var tier1Water = FindOpenWater(solid, slopes, t1, -2, 2).FindAll(v => v.magnitude > 7);
            // Exclude sealed pockets from every gameplay pool, especially oxygen refills.
            var reachable = new bool[Width, Height];
            var queue = new Queue<Vector2Int>();
            void Visit(int x, int y)
            {
                if (x < 0 || y < 0 || x >= Width || y >= Height || reachable[x, y] ||
                    solid[x, y] || slopes[x, y] != SlopeKind.None) return;
                reachable[x, y] = true;
                queue.Enqueue(new Vector2Int(x, y));
            }
            Visit(-minX, -minY);
            while (queue.Count > 0)
            {
                var cell = queue.Dequeue();
                Visit(cell.x - 1, cell.y);
                Visit(cell.x + 1, cell.y);
                Visit(cell.x, cell.y - 1);
                Visit(cell.x, cell.y + 1);
            }
            foreach (var pool in new[] { tier1Ledges, tier2Ledges, tier3Ledges, tier1Water, tier2Water, tier3Water })
                pool.RemoveAll(v => !reachable[Mathf.FloorToInt(v.x) - minX, Mathf.FloorToInt(v.y) - minY]);

            Vector2 Route(int i, int count) => new Vector2((minX + maxX + 1) * .5f,
                Mathf.Lerp(t1, subShelfY + 5, (i + .5f) / count));

            if (shallowFish != null)
                for (int i = 0; i < shallowFish.Length; i++)
                {
                    if (!shallowFish[i]) continue;
                    var p = PickFarPoint(rng, tier1Water, occupiedSpots, 5, new Vector2(Width * .25f, -2));
                    shallowFish[i].position = p;
                    occupiedSpots.Add(p);
                }

            // Split oxygen between depths and opposite sides of the route.
            if (oxygenVents != null)
                for (int i = 0; i < oxygenVents.Length; i++)
                {
                    if (!oxygenVents[i]) continue;
                    bool deep = 2 * i >= oxygenVents.Length;
                    bool right = (i % 2 == 0) != subOnRight;
                    var ledges = deep ? tier3Ledges : tier2Ledges;
                    var pool = ledges.FindAll(v => (v.x > 0) == right);
                    if (pool.Count == 0) pool = ledges.Count > 0 ? ledges : (deep ? tier3Water : tier2Water);
                    var p = PickFarPoint(rng, pool, occupiedSpots, 7, Route(i, oxygenVents.Length));
                    oxygenVents[i].position = p + Vector2.up * .55f;
                    occupiedSpots.Add(p);
                }

            // C. Jejak Puing Besi progresif menuju Spot Kapal Selam
            if (wreckageProps != null && wreckageProps.Length > 0)
            {
                for (int i = 0; i < wreckageProps.Length; i++)
                {
                    if (wreckageProps[i] == null) continue;
                    List<Vector2> pool;
                    if (i * 7 < wreckageProps.Length) pool = tier1Ledges.Count > 0 ? tier1Ledges : tier2Ledges;
                    else if (i * 7 < 4 * wreckageProps.Length) pool = FilterNearSide(tier2Ledges, subPos.x, Width * .4f);
                    else pool = FilterNearSide(tier3Ledges, subPos.x, Width * .2f);

                    Vector2 fallback = Vector2.Lerp(new Vector2(subPos.x * 0.4f, t1 * .8f), subPos, (float)i / Mathf.Max(1, wreckageProps.Length - 1));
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
                    Vector2 p = PickFarPoint(rng, pool, occupiedSpots, 4.5f, Route(i, biolumFlora.Length));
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
                    List<Vector2> pool = 3 * i < urchinHazards.Length ? safeT1 : (3 * i < 2 * urchinHazards.Length ? tier2Ledges : tier3Ledges);
                    if (pool.Count == 0) pool = tier2Ledges.Count > 0 ? tier2Ledges : tier3Ledges;
                    Vector2 p = PickFarPoint(rng, pool, occupiedSpots, 4.2f, Route(i, urchinHazards.Length));
                    urchinHazards[i].position = new Vector3(p.x, p.y + 0.38f, 0f);
                    occupiedSpots.Add(p);
                }
            }

            // F. Ubur-ubur di ruang air terbuka per tier
            if (jellyfishHazards != null)
            {

                for (int i = 0; i < jellyfishHazards.Length; i++)
                {
                    if (jellyfishHazards[i] == null) continue;
                    List<Vector2> pool = 3 * i < jellyfishHazards.Length ? tier1Water : (3 * i < 2 * jellyfishHazards.Length ? tier2Water : tier3Water);
                    if (pool.Count == 0) pool = tier2Water.Count > 0 ? tier2Water : tier3Water;
                    Vector2 p = PickFarPoint(rng, pool, occupiedSpots, 4.5f, Route(i, jellyfishHazards.Length));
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
                    Vector2 p = PickFarPoint(rng, tier2Water, occupiedSpots, 4.5f, Route(i, midTierFish.Length));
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
                    Vector2 p = PickFarPoint(rng, tier3Water, occupiedSpots, 5.5f, Route(i, deepPredators.Length));
                    deepPredators[i].position = new Vector3(p.x, p.y, 0f);
                    occupiedSpots.Add(p);
                }
            }

            PlaceDecorations(solid, slopes, occupiedSpots, subCenterX, subShelfY);
        }

        public Texture2D InteriorDepthTexture { get; private set; }

        private void OnDestroy() => ReleaseDepth();

        private void ReleaseDepth()
        {
            if (!InteriorDepthTexture) return;
            if (Shader.GetGlobalTexture("_PayDueTerrainDepthTex") == InteriorDepthTexture)
            {
                Shader.SetGlobalVector("_PayDueTerrainDepthBounds", Vector4.zero);
                Shader.SetGlobalTexture("_PayDueTerrainDepthTex", null);
            }
            if (Application.isPlaying) Destroy(InteriorDepthTexture);
            else DestroyImmediate(InteriorDepthTexture);
            InteriorDepthTexture = null;
        }

        private void PublishDepth(bool[,] solid, SlopeKind[,] slopes)
        {
            int w = Width, h = Height;
            if (!InteriorDepthTexture || InteriorDepthTexture.width != w || InteriorDepthTexture.height != h)
            {
                ReleaseDepth();
                InteriorDepthTexture = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
                {
                    name = "Sunpetall rock depth",
                    hideFlags = HideFlags.DontSave,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
            }

            // Exact truncated Euclidean transform. First measure horizontal distance
            // to air in each row, then minimize squared distance over nearby rows.
            float limit = Mathf.Max(0.1f, interiorDepthMaxTiles);
            int radius = Mathf.Min(h, Mathf.CeilToInt(limit));
            var horizontal = new float[w, h];
            for (int y = 0; y < h; y++)
            {
                float distance = limit;
                for (int x = 0; x < w; x++)
                {
                    bool air = !solid[x, y] || slopes[x, y] != SlopeKind.None;
                    distance = air ? 0 : Mathf.Min(limit, distance + 1);
                    horizontal[x, y] = distance;
                }
                for (int x = w - 2; x >= 0; x--)
                    horizontal[x, y] = Mathf.Min(horizontal[x, y], horizontal[x + 1, y] + 1);
            }
            var pixels = InteriorDepthTexture.GetPixelData<Color32>(0);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float best = horizontal[x, y] * horizontal[x, y];
                for (int row = Mathf.Max(0, y - radius); row <= Mathf.Min(h - 1, y + radius); row++)
                {
                    float dx = horizontal[x, row], dy = row - y;
                    best = Mathf.Min(best, dx * dx + dy * dy);
                }
                pixels[x + y * w] = new Color32((byte)Mathf.RoundToInt(255 * Mathf.Sqrt(best) / limit), 0, 0, 255);
            }
            InteriorDepthTexture.Apply(false, false);
            Shader.SetGlobalTexture("_PayDueTerrainDepthTex", InteriorDepthTexture);
            Shader.SetGlobalVector("_PayDueTerrainDepthBounds", new Vector4(minX, minY, 1f / w, 1f / h));
        }

        private void PlaceDecorations(bool[,] solid, SlopeKind[,] slopes, List<Vector2> occupied, int subX, int shelfY)
        {
            const string rootName = "Generated_SunpetallProps";
            Transform root = transform.Find(rootName);
            if (root)
            {
                for (int i = root.childCount - 1; i >= 0; i--)
                {
                    GameObject old = root.GetChild(i).gameObject;
                    if (!Application.isPlaying) DestroyImmediate(old);
                    else
                    {
                        old.SetActive(false);
                        old.transform.SetParent(null);
                        Destroy(old);
                    }
                }
            }
            if (!spawnSunpetallProps) return;
            if (!root)
            {
                root = new GameObject(rootName).transform;
                root.SetParent(transform, false);
            }
            var random = new System.Random(lastGeneratedSeed ^ 0x5317);
            var reserved = new bool[Width, Height];
            for (int x = 0; x < Width; x++)
            for (int y = 1; y < Height - 1; y++)
            {
                if (!solid[x, y] || slopes[x, y] != SlopeKind.None) continue;
                TryPlace(x, y, 1, floorSunpetallPrefabs, floorPropDensity);
                TryPlace(x, y, -1, ceilingSunpetallPrefabs, ceilingPropDensity);
            }

            void TryPlace(int x, int y, int dir, GameObject[] choices, float density)
            {
                if (choices == null || choices.Length == 0 || solid[x, y + dir] || random.NextDouble() >= density) return;
                GameObject prefab = choices[random.Next(choices.Length)];
                if (!prefab || !prefab.TryGetComponent(out SpriteRenderer sr) || !sr.sprite) return;
                int width = Mathf.CeilToInt(sr.sprite.bounds.size.x);
                int height = Mathf.CeilToInt(sr.sprite.bounds.size.y);
                int end = y + dir * height;
                if (x + width > Width || end < 0 || end >= Height) return;
                for (int i = x; i < x + width; i++)
                {
                    if (!solid[i, y] || slopes[i, y] != SlopeKind.None) return;
                    for (int n = 1; n <= height; n++)
                    {
                        int j = y + n * dir;
                        if (solid[i, j] || reserved[i, j] || slopes[i, j] != SlopeKind.None) return;
                        if (Mathf.Abs(minX + i - subX) <= 7 && Mathf.Abs(minY + j - shelfY) <= 5) return;
                        if (!IsFarFromAll(new Vector2(minX + i + 0.5f, minY + j + 0.5f), occupied, 1.6f)) return;
                    }
                }
                for (int i = x; i < x + width; i++)
                for (int n = 1; n <= height; n++)
                    reserved[i, y + n * dir] = true;
                // Embed roots just beneath the chipped silhouette.
                var pos = new Vector3(minX + x + width * 0.5f, minY + y + (dir > 0 ? 0.9375f : 0.15625f), 0);
                Instantiate(prefab, pos, Quaternion.identity, root);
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
