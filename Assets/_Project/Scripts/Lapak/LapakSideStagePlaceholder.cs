using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Membuat visual placeholder 2D side-view sederhana (lantai, meja kasir, dan Acep di belakang kasir)
    /// untuk scene Lapak sebelum aset pixel art akhir dipasang.
    /// </summary>
    public class LapakSideStagePlaceholder : MonoBehaviour
    {
        [Header("Posisi Placeholder 2D Side-View")]
        [SerializeField] private float floorY = -0.65f;
        [SerializeField] private Vector2 counterPosition = new Vector2(3.0f, 0.1f);
        [SerializeField] private Vector2 cashierPosition = new Vector2(4.4f, 0.45f);
        [Tooltip("Sprite karakter Acep di belakang kasir (jika kosong, pakai kotak placeholder)")]
        [SerializeField] private Sprite customCashierSprite;

        private Sprite floorSprite;
        private Sprite counterSprite;
        private Sprite runtimeCashierSprite;

        private void Start()
        {
            floorSprite = CreatePart("PlaceholderFloor", new Vector3(0f, floorY, 0f), new Vector3(20f, 0.4f, 1f), new Color(0.28f, 0.21f, 0.15f, 1f), -5);
            counterSprite = CreatePart("PlaceholderCounter", new Vector3(counterPosition.x, counterPosition.y, 0f), new Vector3(1.6f, 1.15f, 1f), new Color(0.45f, 0.3f, 0.18f, 1f), -1);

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
