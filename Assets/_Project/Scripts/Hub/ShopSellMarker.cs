using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Penanda "jual dulu" di OutsideShop (revisi 18 Des, Tahap 7): panah pixel mengambang di atas pintu toko,
    /// panah di tepi layar saat pintu di luar layar, dan teks objektif "Jual ikanmu di Lapak".
    /// Tampil hanya kalau tas + peti berisi ikan dan belum jualan hari ini. Dermaga tidak dikunci.
    /// </summary>
    public class ShopSellMarker : MonoBehaviour
    {
        [Header("Target")]
        [Tooltip("Pintu toko (ShopDoorZone). Panah mengambang di atasnya.")]
        [SerializeField] private Transform shopDoor;
        [SerializeField] private Vector2 arrowOffset = new Vector2(0f, 3f);

        [Header("Panah")]
        [SerializeField] private Sprite arrowSprite;
        [SerializeField] private string sortingLayer = "ForegroundVFX";
        [SerializeField] private int sortingOrder = 20;
        [Tooltip("Ayunan naik-turun dalam piksel (dibulatkan ke grid 32 PPU).")]
        [SerializeField] private float bobPixels = 2f;
        [SerializeField] private float bobPeriod = 1.1f;
        [SerializeField] private float pixelsPerUnit = 32f;
        [Tooltip("Jarak panah tepi dari tepi layar (unit dunia).")]
        [SerializeField] private float edgeMargin = 0.75f;

        [Header("Teks Objektif")]
        [SerializeField] private string objectiveText = "Jual ikanmu di Lapak";
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private float fontSize = 22f;
        [SerializeField] private Color textColor = new Color(1f, 0.93f, 0.7f, 1f);
        [SerializeField] private Color panelColor = new Color(0.08f, 0.06f, 0.1f, 0.78f);

        private SpriteRenderer doorArrow;
        private SpriteRenderer edgeArrow;
        private GameObject hudRoot;
        private Camera cam;
        private bool visible;
        private InventoryData bag;
        private InventoryData chest;

        private void Start()
        {
            cam = Camera.main;
            doorArrow = CreateArrow("SellArrow_Door");
            edgeArrow = CreateArrow("SellArrow_Edge");
            hudRoot = CreateHud();

            PlayerInventoryManager inv = PlayerInventoryManager.Instance;
            if (inv != null)
            {
                bag = inv.Bag;
                chest = inv.Chest;
                if (bag != null) bag.OnChanged += Refresh;
                if (chest != null) chest.OnChanged += Refresh;
            }
            Refresh();
        }

        private void OnDestroy()
        {
            if (bag != null) bag.OnChanged -= Refresh;
            if (chest != null) chest.OnChanged -= Refresh;
        }

        /// <summary>Penanda perlu tampil: ada ikan di tas/peti dan belum jualan hari ini.</summary>
        public static bool ShouldShow(int fishCount, bool hasSoldToday) => fishCount > 0 && !hasSoldToday;

        private void Refresh()
        {
            int fish = PlayerInventoryManager.Instance != null ? PlayerInventoryManager.Instance.TotalFishCount : 0;
            bool sold = DayManager.Instance != null && DayManager.Instance.HasSoldToday;
            visible = ShouldShow(fish, sold) && shopDoor != null;
            if (hudRoot != null) hudRoot.SetActive(visible);
            if (!visible)
            {
                if (doorArrow != null) doorArrow.enabled = false;
                if (edgeArrow != null) edgeArrow.enabled = false;
            }
        }

        private void LateUpdate()
        {
            if (!visible || cam == null || doorArrow == null) return;

            float bob = Mathf.Round(Mathf.Sin(Time.time * Mathf.PI * 2f / Mathf.Max(0.1f, bobPeriod)) * bobPixels) / pixelsPerUnit;
            Vector3 target = shopDoor.position + (Vector3)arrowOffset;
            doorArrow.transform.position = Snap(new Vector3(target.x, target.y + bob, 0f));

            float halfW = cam.orthographicSize * cam.aspect;
            float camX = cam.transform.position.x;
            bool offLeft = target.x < camX - halfW;
            bool offRight = target.x > camX + halfW;
            doorArrow.enabled = !offLeft && !offRight;
            edgeArrow.enabled = offLeft || offRight;
            if (edgeArrow.enabled)
            {
                float side = offLeft ? -1f : 1f;
                float x = camX + side * (halfW - edgeMargin) + side * bob;
                edgeArrow.transform.position = Snap(new Vector3(x, shopDoor.position.y + 1f, 0f));
                // Sprite menunjuk ke bawah; putar supaya menunjuk ke arah pintu.
                edgeArrow.transform.rotation = Quaternion.Euler(0f, 0f, offLeft ? -90f : 90f);
            }
        }

        private Vector3 Snap(Vector3 p)
        {
            if (pixelsPerUnit <= 0f) return p;
            p.x = Mathf.Round(p.x * pixelsPerUnit) / pixelsPerUnit;
            p.y = Mathf.Round(p.y * pixelsPerUnit) / pixelsPerUnit;
            return p;
        }

        private SpriteRenderer CreateArrow(string objName)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = arrowSprite;
            sr.sortingLayerName = sortingLayer;
            sr.sortingOrder = sortingOrder;
            sr.enabled = false;
            return sr;
        }

        private GameObject CreateHud()
        {
            var canvasGo = new GameObject("SellObjectiveHUD", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(canvasGo.transform, false);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 1f);
            prt.pivot = new Vector2(0.5f, 1f);
            prt.anchoredPosition = new Vector2(0f, -24f);
            prt.sizeDelta = new Vector2(360f, 44f);
            var img = panel.GetComponent<Image>();
            img.color = panelColor;
            img.raycastTarget = false;

            var textGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(panel.transform, false);
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = trt.offsetMax = Vector2.zero;
            var tmp = textGo.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = objectiveText;
            tmp.fontSize = fontSize;
            tmp.color = textColor;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;

            canvasGo.SetActive(false);
            return canvasGo;
        }
    }
}
