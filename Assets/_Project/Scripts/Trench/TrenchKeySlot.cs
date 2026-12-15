using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Slot bersiluet di panel puzzle pintu boss (pola KresekDropSlot Lapak: IDropHandler).
    /// Menyerahkan keputusan cocok/tidak ke TrenchKeyPuzzleUI → TrenchRun.TryPlaceKey.
    /// </summary>
    public class TrenchKeySlot : MonoBehaviour, IDropHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public TrenchBranch Branch { get; private set; }

        private TrenchKeyPuzzleUI owner;
        private Image silhouette;
        private Color baseColor;

        public void Init(TrenchBranch branch, TrenchKeyPuzzleUI puzzle, Image silhouetteImage)
        {
            Branch = branch;
            owner = puzzle;
            silhouette = silhouetteImage;
            baseColor = silhouette.color;
        }

        public void OnDrop(PointerEventData eventData)
        {
            if (eventData.pointerDrag == null) return;
            TrenchKeyDraggable key = eventData.pointerDrag.GetComponent<TrenchKeyDraggable>();
            if (key == null || key.IsPlaced) return;
            owner.TryPlace(key, this);
            SetHover(false);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (eventData.dragging) SetHover(true);
        }

        public void OnPointerExit(PointerEventData eventData) => SetHover(false);

        public void SetFilled(Color color)
        {
            baseColor = new Color(color.r, color.g, color.b, 0.35f);
            silhouette.color = baseColor;
        }

        private void SetHover(bool hover)
        {
            if (silhouette == null) return;
            silhouette.color = hover ? new Color(1f, 1f, 1f, 0.35f) : baseColor;
        }
    }
}
