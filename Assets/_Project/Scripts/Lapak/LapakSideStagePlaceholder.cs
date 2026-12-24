using System.Collections.Generic;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Membuat visual placeholder 2D side-view (dinding, lantai, meja kasir, jendela, pintu, dan Acep di belakang kasir)
    /// yang diposisikan rapi pada 55% bagian atas layar di atas workstation akuarium.
    /// [ASET ART DIBUTUHKAN] Semua bagian ini placeholder warna polos sampai background toko final tersedia.
    /// Jendela & pintu berada di posisi yang sama dengan sumber sinar Light2D pagi di scene.
    /// </summary>
    public class LapakSideStagePlaceholder : MonoBehaviour
    {
        [Header("Posisi Placeholder 2D Side-View (Area Atas 55%)")]
        [SerializeField] private float floorY = 0.28f;
        [SerializeField] private Vector2 counterPosition = new Vector2(3.15f, 1.02f);
        [Tooltip("Ukuran meja kasir placeholder (unit)")]
        [SerializeField] private Vector2 counterSize = new Vector2(1.7f, 1.25f);
        [Tooltip("Matikan kalau Acep sudah ada di scene (AcepCounterAnimator)")]
        [SerializeField] private bool spawnCashier = true;
        [SerializeField] private Vector2 cashierPosition = new Vector2(4.55f, 1.38f);
        [Tooltip("Sprite karakter Acep di belakang kasir (jika kosong, pakai kotak placeholder)")]
        [SerializeField] private Sprite customCashierSprite;

        [Header("Warna (suasana pagi hangat)")]
        [SerializeField] private Color wallColor = new Color(0.56f, 0.47f, 0.39f, 1f);
        [SerializeField] private Color floorColor = new Color(0.36f, 0.26f, 0.18f, 1f);
        [SerializeField] private Color counterColor = new Color(0.50f, 0.33f, 0.20f, 1f);
        [SerializeField] private Color woodFrameColor = new Color(0.34f, 0.22f, 0.14f, 1f);

        [Header("Jendela & Pintu (sumber sinar pagi)")]
        [SerializeField] private bool spawnWindowAndDoor = true;
        [SerializeField] private Vector2 windowCenter = new Vector2(-3.2f, 3.0f);
        [SerializeField] private Vector2 windowSize = new Vector2(2.4f, 1.5f);
        [SerializeField] private Vector2 doorCenter = new Vector2(-8.6f, 1.905f);
        [SerializeField] private Vector2 doorSize = new Vector2(1.5f, 2.8f);
        [Tooltip("Warna langit/luar yang terlihat lewat jendela & pintu (tidak terkena lighting)")]
        [SerializeField] private Color outsideColor = new Color(1f, 0.95f, 0.82f, 1f);
        [SerializeField] private Color outsideGroundColor = new Color(0.86f, 0.78f, 0.60f, 1f);
        [Tooltip("Material Sprite-Unlit-Default supaya bagian luar tetap terang (kosong = ikut lighting)")]
        [SerializeField] private Material glowMaterial;

        private readonly List<Sprite> runtimeSprites = new List<Sprite>();

        private void Start()
        {
            // Kamera Pixel Perfect 768x432 @32 PPU = ortho 6.75 (y -6.75..6.75, x -12..12).
            // Dinding sampai atas layar; lantai diperpanjang ke bawah sampai tertutup UI meja kerja.
            const float floorTopOffset = 0.225f;
            const float floorHeight = 1.45f;
            float floorTop = floorY + floorTopOffset;
            // Dinding y -0.4..7.2 (lewat atas layar), lebar 26 (lewat tepi kiri/kanan).
            CreatePart("PlaceholderWall", new Vector3(0f, 3.4f, 0f), new Vector3(26f, 7.6f, 1f), wallColor, -10);
            CreatePart("PlaceholderFloor", new Vector3(0f, floorTop - floorHeight * 0.5f, 0f), new Vector3(26f, floorHeight, 1f), floorColor, -5);
            CreatePart("PlaceholderCounter", new Vector3(counterPosition.x, counterPosition.y, 0f), new Vector3(counterSize.x, counterSize.y, 1f), counterColor, -1);

            if (spawnWindowAndDoor)
            {
                BuildWindow();
                BuildDoor();
            }

            if (!spawnCashier)
            {
                return;
            }

            if (customCashierSprite != null)
            {
                GameObject acepObj = new GameObject("AcepCashier");
                acepObj.transform.SetParent(transform, false);
                acepObj.transform.position = new Vector3(cashierPosition.x, cashierPosition.y, 0f);
                SpriteRenderer sr = acepObj.AddComponent<SpriteRenderer>();
                PixelLight2DManager.ApplyToSprite(sr);
                sr.sprite = customCashierSprite;
                sr.sortingOrder = -2;
            }
            else
            {
                CreatePart("PlaceholderAcep", new Vector3(cashierPosition.x, cashierPosition.y, 0f), new Vector3(1.0f, 1.45f, 1f), new Color(0.25f, 0.55f, 0.8f, 1f), -2);
            }
        }

        private void BuildWindow()
        {
            const float frame = 0.16f;
            Vector3 c = windowCenter;
            CreatePart("PlaceholderWindowFrame", c, new Vector3(windowSize.x + frame * 2f, windowSize.y + frame * 2f, 1f), woodFrameColor, -9);
            CreatePart("PlaceholderWindowSky", c, new Vector3(windowSize.x, windowSize.y, 1f), outsideColor, -8, true);
            // Kusen silang
            CreatePart("PlaceholderWindowMullionV", c, new Vector3(frame * 0.8f, windowSize.y, 1f), woodFrameColor, -7);
            CreatePart("PlaceholderWindowMullionH", c, new Vector3(windowSize.x, frame * 0.8f, 1f), woodFrameColor, -7);
            // Ambang bawah
            CreatePart("PlaceholderWindowSill", c + new Vector3(0f, -windowSize.y * 0.5f - frame - 0.06f, 0f), new Vector3(windowSize.x + frame * 3f, 0.14f, 1f), woodFrameColor, -7);
        }

        private void BuildDoor()
        {
            const float frame = 0.16f;
            Vector3 c = doorCenter;
            CreatePart("PlaceholderDoorFrame", c + new Vector3(0f, frame * 0.5f, 0f), new Vector3(doorSize.x + frame * 2f, doorSize.y + frame, 1f), woodFrameColor, -9);
            CreatePart("PlaceholderDoorOutside", c, new Vector3(doorSize.x, doorSize.y, 1f), outsideColor, -8, true);
            // Jalan di luar pintu (sepertiga bawah bukaan)
            float groundH = doorSize.y * 0.28f;
            CreatePart("PlaceholderDoorStreet", c + new Vector3(0f, -doorSize.y * 0.5f + groundH * 0.5f, 0f), new Vector3(doorSize.x, groundH, 1f), outsideGroundColor, -7, true);
        }

        private void OnDestroy()
        {
            for (int i = 0; i < runtimeSprites.Count; i++)
            {
                DestroySprite(runtimeSprites[i]);
            }
            runtimeSprites.Clear();
        }

        private Sprite CreatePart(string partName, Vector3 pos, Vector3 scale, Color color, int sortingOrder, bool unlit = false)
        {
            GameObject obj = new GameObject(partName);
            obj.transform.SetParent(transform, false);
            obj.transform.position = pos;
            obj.transform.localScale = scale;

            Texture2D tex = new Texture2D(16, 16, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };
            Color[] pixels = new Color[16 * 16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = color;
            tex.SetPixels(pixels);
            tex.Apply();

            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
            SpriteRenderer sr = obj.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = sortingOrder;
            if (unlit && glowMaterial != null)
            {
                sr.sharedMaterial = glowMaterial;
            }
            else PixelLight2DManager.ApplyToSprite(sr);
            runtimeSprites.Add(sprite);
            return sprite;
        }

        private static void DestroySprite(Sprite sprite)
        {
            if (sprite == null) return;
            if (sprite.texture != null) Destroy(sprite.texture);
            Destroy(sprite);
        }
    }
}
