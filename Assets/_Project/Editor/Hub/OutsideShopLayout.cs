using UnityEngine;

namespace PayDue.Editor
{
    /// <summary>
    /// Satu sumber angka tata letak OutsideShop (world unit, 32 PPU), dipakai tool area & tool pencahayaan.
    /// Dunia x -15..15 (1,5 layar). Kamera Pixel Perfect 640x360 -> lebar pandang 20 unit, jadi kamera x -5..5.
    /// Toko di x -10 (kiri), dermaga di kanan mulai ujung daratan x 5 sampai lewat tepi kanan, Acep mulai di tengah.
    /// Semua tepi kelipatan 1/32 supaya greybox & shader jatuh di grid piksel.
    /// </summary>
    public static class OutsideShopLayout
    {
        public const float PPU = 32f;
        public const int RefResolutionX = 640;
        public const int RefResolutionY = 360;

        public const float WorldMinX = -15f;
        public const float WorldMaxX = 15f;
        public const float ViewHalfWidth = RefResolutionX / PPU * 0.5f;   // 10
        public const float ViewHalfHeight = RefResolutionY / PPU * 0.5f;  // 5.625
        public const float CameraMinX = WorldMinX + ViewHalfWidth;        // -5
        public const float CameraMaxX = WorldMaxX - ViewHalfWidth;        // 5
        public const float CameraFixedY = 1f;                             // horizon sedikit di bawah tengah layar

        public const float GroundTopY = -1f;
        public const float PlayerStartX = 0f;
        public const float PlayerMinX = -14f;
        public const float PlayerMaxX = 14f;

        public const float ShopX = -10f;
        public const float ShopDoorX = -10f;
        public const float DockTriggerX = 11f;
        public const float LandEndX = 5f;

        public const float HorizonY = 0.75f;
        public static readonly Vector2 ParallaxReference = new Vector2(0f, CameraFixedY);

        // Persegi (x, y, lebar, tinggi) saat kamera di ParallaxReference.
        public static readonly Rect SkyRect = new Rect(-13f, HorizonY, 26f, 6.75f);
        public static readonly Rect SeaBackRect = new Rect(-15f, -2f, 30f, HorizonY + 2f);
        public static readonly Rect GroundRect = new Rect(-16f, -6f, LandEndX + 16f, GroundTopY + 6f);
        public static readonly Rect SeaFrontRect = new Rect(LandEndX, -6f, 11f, 4.375f);   // permukaan di y -1.625
        public static readonly Rect DockRect = new Rect(4f, -1.25f, 12f, 0.25f);           // papan sejajar tanah, lewat tepi kanan
        public static readonly float[] DockPostX = { 6f, 8.75f, 11.5f, 14.25f };
        public const float DockPostHalfWidth = 0.125f;
        public const float DockPostBottomY = -6f;   // tiang menembus air sampai dasar layar

        // Laut belakang dipecah jadi pita parallax (atas ke bawah). Makin dekat, faktor makin besar (makin ikut dunia),
        // jadi saat Acep berjalan pita bawah bergeser lebih cepat dari horizon -> terasa berlapis/dalam.
        public struct SeaStrip
        {
            public string Name; public float TopY; public float BottomY; public float FactorX; public int Order;
            public SeaStrip(string name, float top, float bottom, float fx, int order)
            { Name = name; TopY = top; BottomY = bottom; FactorX = fx; Order = order; }
        }
        public static readonly SeaStrip[] SeaStrips =
        {
            new SeaStrip("Laut_Horizon", HorizonY, 0f, 0.10f, 10),
            new SeaStrip("Laut_Tengah", 0f, -0.75f, 0.28f, 11),
            new SeaStrip("Laut_Dekat", -0.75f, -2f, 0.50f, 12),
        };

        public static readonly Vector2 SunWorld = new Vector2(5.5f, HorizonY + 0.94f);
        public static readonly Vector2 PlanetWorld = new Vector2(-6f, 3.6f);
        public static readonly Vector2 SeaBounceLight = new Vector2(11f, -2.2f);
    }
}
