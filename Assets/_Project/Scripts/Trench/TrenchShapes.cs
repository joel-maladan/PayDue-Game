using System.Collections.Generic;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Sprite placeholder yang dibuat lewat kode (graybox The Trench), supaya programmer tidak menunggu aset.
    /// Semua sprite putih; warnai lewat SpriteRenderer.color / Image.color.
    /// Bentuk kunci per cabang: Arus = lingkaran, Ranjau = segitiga, Gabungan = belah ketupat.
    /// </summary>
    public static class TrenchShapes
    {
        public enum Shape { Square, Circle, Ring, Triangle, Diamond }

        private const int Size = 64;
        private static readonly Dictionary<Shape, Sprite> Cache = new Dictionary<Shape, Sprite>();

        /// <summary>Sprite 1x1 unit dunia (pixelsPerUnit = 64).</summary>
        public static Sprite Get(Shape shape)
        {
            if (Cache.TryGetValue(shape, out Sprite cached) && cached != null) return cached;

            Texture2D tex = CreateTexture(shape);
            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), Size);
            sprite.name = tex.name;
            Cache[shape] = sprite;
            return sprite;
        }

        /// <summary>Tekstur 64x64 putih dengan alpha sesuai bentuk (dipakai juga oleh builder scene untuk aset PNG).</summary>
        public static Texture2D CreateTexture(Shape shape)
        {
            Texture2D tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "TrenchShape_" + shape
            };

            Color32[] pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size * 2f - 1f; // -1..1
                    float v = (y + 0.5f) / Size * 2f - 1f;
                    float a = Coverage(shape, u, v);
                    pixels[y * Size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>Bentuk kunci/slot untuk cabang tertentu.</summary>
        public static Shape KeyShape(TrenchBranch branch)
        {
            switch (branch)
            {
                case TrenchBranch.Arus: return Shape.Circle;
                case TrenchBranch.Ranjau: return Shape.Triangle;
                default: return Shape.Diamond;
            }
        }

        /// <summary>Warna tema cabang (placeholder, selaras dengan pintu cabang di hub).</summary>
        public static Color BranchColor(TrenchBranch branch)
        {
            switch (branch)
            {
                case TrenchBranch.Arus: return new Color(0.35f, 0.78f, 1f, 1f);
                case TrenchBranch.Ranjau: return new Color(1f, 0.45f, 0.35f, 1f);
                default: return new Color(0.78f, 0.55f, 1f, 1f);
            }
        }

        public static string BranchName(TrenchBranch branch)
        {
            switch (branch)
            {
                case TrenchBranch.Arus: return "Arus";
                case TrenchBranch.Ranjau: return "Ranjau";
                default: return "Gabungan";
            }
        }

        private static float Coverage(Shape shape, float u, float v)
        {
            const float aa = 2f / Size; // lebar anti-alias
            switch (shape)
            {
                case Shape.Circle:
                    return Mathf.Clamp01((0.96f - Mathf.Sqrt(u * u + v * v)) / aa);
                case Shape.Ring:
                {
                    float r = Mathf.Sqrt(u * u + v * v);
                    return Mathf.Clamp01((0.96f - r) / aa) * Mathf.Clamp01((r - 0.78f) / aa);
                }
                case Shape.Triangle:
                {
                    // Segitiga menghadap ke atas: alas di v = -0.85, puncak di v = 0.95.
                    float top = 0.95f, bottom = -0.85f;
                    if (v < bottom || v > top) return 0f;
                    float t = (top - v) / (top - bottom); // 0 di puncak, 1 di alas
                    float halfWidth = t * 0.95f;
                    return Mathf.Clamp01((halfWidth - Mathf.Abs(u)) / aa) * Mathf.Clamp01((v - bottom) / aa);
                }
                case Shape.Diamond:
                    return Mathf.Clamp01((0.96f - (Mathf.Abs(u) + Mathf.Abs(v))) / aa);
                default:
                    return 1f;
            }
        }
    }
}
