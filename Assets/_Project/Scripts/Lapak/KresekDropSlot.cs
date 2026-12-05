using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Slot kresek yang menerima drop satu ikan dari DraggableFishIcon.
    /// </summary>
    public class KresekDropSlot : MonoBehaviour, IDropHandler
    {
        [Header("Komponen Visual")]
        [SerializeField] private Image fishIconImage;
        [SerializeField] private Text slotLabelText;
        [SerializeField] private string emptyLabel = "Kresek (Kosong)";

        public event Action<DraggableFishIcon> OnFishDropped;

        /// <summary>
        /// Menerima ikan yang dilepas di atas area kresek.
        /// </summary>
        public void OnDrop(PointerEventData eventData)
        {
            if (eventData.pointerDrag == null) return;

            DraggableFishIcon draggedIcon = eventData.pointerDrag.GetComponent<DraggableFishIcon>();
            if (draggedIcon == null || string.IsNullOrEmpty(draggedIcon.FishId)) return;

            draggedIcon.MarkDropped();
            OnFishDropped?.Invoke(draggedIcon);
        }

        /// <summary>
        /// Menampilkan ikon ikan yang sedang berada di dalam kresek.
        /// </summary>
        public void SetFish(string displayName, Sprite sprite)
        {
            if (fishIconImage != null)
            {
                fishIconImage.sprite = sprite;
                fishIconImage.enabled = sprite != null;
            }

            if (slotLabelText != null)
            {
                slotLabelText.text = displayName;
            }
        }

        /// <summary>
        /// Mengosongkan tampilan kresek.
        /// </summary>
        public void ClearVisual()
        {
            if (fishIconImage != null)
            {
                fishIconImage.sprite = null;
                fishIconImage.enabled = false;
            }

            if (slotLabelText != null)
            {
                slotLabelText.text = emptyLabel;
            }
        }
    }
}
