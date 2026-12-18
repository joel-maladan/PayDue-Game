using System.Collections.Generic;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Lapisan Canvas tempat semua bubble pesanan pelanggan. Berada di bawah overlay efek & item yang diseret,
    /// dan mengurutkan bubble: yang di-highlight paling depan, lalu yang kesabarannya paling tipis.
    /// </summary>
    public class OrderBubbleLayer : MonoBehaviour
    {
        private const string LayerName = "OrderBubbleLayer";
        private const string FxOverlayName = "BalatroFXOverlay";

        private static OrderBubbleLayer instance;
        private readonly List<OrderBubbleUI> bubbles = new List<OrderBubbleUI>();
        private readonly List<OrderBubbleUI> sortBuffer = new List<OrderBubbleUI>();

        public RectTransform Rect { get; private set; }
        public Canvas RootCanvas { get; private set; }

        public static OrderBubbleLayer Get()
        {
            if (instance != null) return instance;

            Canvas canvas = FindRootCanvas();
            if (canvas == null) return null;

            Transform existing = canvas.transform.Find(LayerName);
            GameObject obj = existing != null ? existing.gameObject : new GameObject(LayerName, typeof(RectTransform));
            if (existing == null)
            {
                obj.transform.SetParent(canvas.transform, false);
                RectTransform r = obj.GetComponent<RectTransform>();
                r.anchorMin = Vector2.zero;
                r.anchorMax = Vector2.one;
                r.offsetMin = Vector2.zero;
                r.offsetMax = Vector2.zero;

                // Tepat di bawah overlay efek (koin, kresek terbang) agar efek tetap di depan bubble
                Transform fx = canvas.transform.Find(FxOverlayName);
                if (fx != null) obj.transform.SetSiblingIndex(fx.GetSiblingIndex());
            }

            instance = obj.GetComponent<OrderBubbleLayer>();
            if (instance == null) instance = obj.AddComponent<OrderBubbleLayer>();
            instance.Rect = obj.GetComponent<RectTransform>();
            instance.RootCanvas = canvas;
            return instance;
        }

        private static Canvas FindRootCanvas()
        {
            Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            Canvas fallback = null;
            for (int i = 0; i < canvases.Length; i++)
            {
                Canvas c = canvases[i];
                if (!c.isRootCanvas) continue;
                if (c.renderMode == RenderMode.ScreenSpaceOverlay) return c;
                if (fallback == null) fallback = c;
            }
            return fallback;
        }

        public void Register(OrderBubbleUI bubble)
        {
            if (bubble != null && !bubbles.Contains(bubble)) bubbles.Add(bubble);
        }

        public void Unregister(OrderBubbleUI bubble)
        {
            bubbles.Remove(bubble);
        }

        private void LateUpdate()
        {
            if (bubbles.Count < 2) return;

            sortBuffer.Clear();
            sortBuffer.AddRange(bubbles);
            sortBuffer.RemoveAll(b => b == null);
            // Prioritas kecil = di belakang; sibling terakhir digambar paling depan
            sortBuffer.Sort((a, b) => a.DrawPriority.CompareTo(b.DrawPriority));

            for (int i = 0; i < sortBuffer.Count; i++)
            {
                Transform t = sortBuffer[i].transform;
                if (t.GetSiblingIndex() != i) t.SetSiblingIndex(i);
            }
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }
    }
}
