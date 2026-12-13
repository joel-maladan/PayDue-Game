using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Membuat visual placeholder 2D side-view (dinding hangat, lantai, meja kasir, dan Acep di belakang kasir)
    /// yang diposisikan rapi pada 55% bagian atas layar di atas workstation akuarium.
    /// </summary>
    public class LapakSideStagePlaceholder : MonoBehaviour
    {
        [Header("Posisi Placeholder 2D Side-View (Area Atas 55%)")]
        [SerializeField] private float floorY = 0.28f;
        [SerializeField] private Vector2 counterPosition = new Vector2(3.15f, 1.02f);
        [SerializeField] private Vector2 cashierPosition = new Vector2(4.55f, 1.38f);
        [Tooltip("Sprite karakter Acep di belakang kasir (jika kosong, pakai kotak placeholder)")]
        [SerializeField] private Sprite customCashierSprite;

        private Sprite wallSprite;
        private Sprite floorSprite;
        private Sprite counterSprite;
        private Sprite runtimeCashierSprite;

        private void Start()
        {
            wallSprite = CreatePart("PlaceholderWall", new Vector3(0f, 2.75f, 0f), new Vector3(22f, 5.2f, 1f), new Color(0.18f, 0.25f, 0.34f, 1f), -10);
            floorSprite = CreatePart("PlaceholderFloor", new Vector3(0f, floorY, 0f), new Vector3(22f, 0.45f, 1f), new Color(0.32f, 0.23f, 0.16f, 1f), -5);
            counterSprite = CreatePart("PlaceholderCounter", new Vector3(counterPosition.x, counterPosition.y, 0f), new Vector3(1.7f, 1.25f, 1f), new Color(0.50f, 0.33f, 0.20f, 1f), -1);

            if (customCashierSprite != null)
            {
                GameObject acepObj = new GameObject("AcepCashier");
                acepObj.transform.SetParent(transform, false);
                acepObj.transform.position = new Vector3(cashierPosition.x, cashierPosition.y, 0f);
                SpriteRenderer sr = acepObj.AddComponent<SpriteRenderer>();
                sr.sprite = customCashierSprite;
                sr.sortingOrder = -2;
            }
            else
            {
                runtimeCashierSprite = CreatePart("PlaceholderAcep", new Vector3(cashierPosition.x, cashierPosition.y, 0f), new Vector3(1.0f, 1.45f, 1f), new Color(0.25f, 0.55f, 0.8f, 1f), -2);
            }
        }

        private void OnDestroy()
        {
            DestroySprite(wallSprite);
            DestroySprite(floorSprite);
            DestroySprite(counterSprite);
            DestroySprite(runtimeCashierSprite);
        }

        private Sprite CreatePart(string partName, Vector3 pos, Vector3 scale, Color color, int sortingOrder)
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
