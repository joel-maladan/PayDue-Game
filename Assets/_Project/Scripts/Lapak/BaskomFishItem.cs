using UnityEngine;
using UnityEngine.EventSystems;

namespace PayDue
{
    /// <summary>
    /// Satu ikan di tumpukan baskom. Bisa diseret: dilepas di luar baskom = kembali ke akuarium,
    /// dilepas di atas baskom lagi = batal (tetap di tumpukan).
    /// </summary>
    public class BaskomFishItem : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private BaskomStation owner;
        private int pileIndex;
        private Canvas rootCanvas;
        private RectTransform rectTransform;
        private CanvasGroup canvasGroup;

        private Transform originalParent;
        private int originalSibling;
        private Vector2 originalAnchoredPos;
        private Quaternion originalRotation;
        private bool draggable = true;
        private bool isDragging;

        public void Initialize(BaskomStation station, int index, Canvas canvas)
        {
            owner = station;
            pileIndex = index;
            rootCanvas = canvas;
            rectTransform = GetComponent<RectTransform>();
            canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup == null) canvasGroup = gameObject.AddComponent<CanvasGroup>();
        }

        public void SetDraggable(bool value)
        {
            draggable = value;
            if (canvasGroup != null) canvasGroup.blocksRaycasts = value;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!draggable || owner == null) return;

            isDragging = true;
            originalParent = transform.parent;
            originalSibling = transform.GetSiblingIndex();
            originalAnchoredPos = rectTransform.anchoredPosition;
            originalRotation = rectTransform.localRotation;

            if (rootCanvas != null)
            {
                transform.SetParent(rootCanvas.transform, true);
                transform.SetAsLastSibling();
            }

            canvasGroup.blocksRaycasts = false;
            canvasGroup.alpha = 0.94f;
            rectTransform.localScale = new Vector3(1.12f, 1.12f, 1f);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!isDragging || rootCanvas == null) return;

            RectTransform canvasRect = rootCanvas.transform as RectTransform;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(canvasRect, eventData.position, eventData.pressEventCamera, out Vector3 world))
            {
                rectTransform.position = world;
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!isDragging) return;
            isDragging = false;

            bool backInBaskom = owner != null && owner.ContainsScreenPoint(eventData.position, eventData.pressEventCamera);
            if (backInBaskom || owner == null)
            {
                // Batal: kembali ke posisi di tumpukan
                transform.SetParent(originalParent, false);
                transform.SetSiblingIndex(originalSibling);
                rectTransform.anchoredPosition = originalAnchoredPos;
                rectTransform.localRotation = originalRotation;
                rectTransform.localScale = Vector3.one;
                canvasGroup.blocksRaycasts = draggable;
                canvasGroup.alpha = 1f;
                return;
            }

            // Dilepas di luar baskom: kembalikan ke akuarium (OrderPopupUI akan membangun ulang tumpukan)
            owner.NotifyPileFishDraggedOut(pileIndex);
            Destroy(gameObject);
        }
    }
}
