using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Kunci yang bisa diseret di panel puzzle pintu boss. Memakai ulang pola drag and release Lapak
    /// (DraggableFishIcon): IBeginDrag/IDrag/IEndDrag + CanvasGroup.blocksRaycasts, lalu animasi kembali
    /// ke tempat asal kalau tidak terpasang di slot.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class TrenchKeyDraggable : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public TrenchBranch Branch { get; private set; }
        public bool IsPlaced { get; private set; }

        private RectTransform rect;
        private RectTransform dragSpace;
        private CanvasGroup group;
        private Vector2 homePosition;
        private Transform homeParent;
        private Coroutine moveRoutine;

        public void Init(TrenchBranch branch, RectTransform dragArea)
        {
            Branch = branch;
            dragSpace = dragArea;
            rect = GetComponent<RectTransform>();
            group = GetComponent<CanvasGroup>();
            homeParent = rect.parent;
            homePosition = rect.anchoredPosition;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (IsPlaced) return;
            if (moveRoutine != null) StopCoroutine(moveRoutine);
            group.blocksRaycasts = false; // Supaya slot di bawah kursor bisa menerima OnDrop.
            rect.SetAsLastSibling();
            rect.localScale = Vector3.one * 1.12f;
            FollowPointer(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (IsPlaced) return;
            FollowPointer(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            group.blocksRaycasts = true;
            if (IsPlaced) return;
            rect.localScale = Vector3.one;
            // Tidak dijatuhkan di slot mana pun: kembali tanpa SFX tok (tok hanya untuk slot salah).
            ReturnHome(false);
        }

        /// <summary>Animasi kembali ke posisi awal (slot salah atau dilepas di luar slot).</summary>
        public void ReturnHome(bool wrongSlot)
        {
            if (IsPlaced) return;
            if (wrongSlot) TrenchAudio.Play(TrenchSfx.PuzzleTok);
            rect.localScale = Vector3.one;
            if (moveRoutine != null) StopCoroutine(moveRoutine);
            moveRoutine = StartCoroutine(MoveTo(homeParent, homePosition, wrongSlot));
        }

        /// <summary>Terkunci di slot yang benar.</summary>
        public void PlaceInto(RectTransform slot, bool animate)
        {
            IsPlaced = true;
            group.blocksRaycasts = false;
            rect.localScale = Vector3.one;
            if (moveRoutine != null) StopCoroutine(moveRoutine);
            if (animate)
            {
                moveRoutine = StartCoroutine(MoveTo(slot, Vector2.zero, false));
            }
            else
            {
                rect.SetParent(slot, false);
                rect.anchoredPosition = Vector2.zero;
            }
        }

        private void FollowPointer(PointerEventData eventData)
        {
            if (rect.parent != dragSpace) rect.SetParent(dragSpace, true);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(dragSpace, eventData.position, eventData.pressEventCamera, out Vector2 local))
            {
                rect.anchoredPosition = local;
            }
        }

        private IEnumerator MoveTo(Transform parent, Vector2 target, bool wobble)
        {
            // Pindah ke parent tujuan dengan tetap di posisi layar yang sama, lalu meluncur.
            Vector3 world = rect.position;
            rect.SetParent(parent, false);
            rect.position = world;
            Vector2 start = rect.anchoredPosition;

            float t = 0f;
            const float dur = 0.22f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / dur);
                float ease = 1f - (1f - k) * (1f - k);
                rect.anchoredPosition = Vector2.LerpUnclamped(start, target, ease);
                if (wobble) rect.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(k * Mathf.PI * 4f) * 12f * (1f - k));
                yield return null;
            }
            rect.anchoredPosition = target;
            rect.localEulerAngles = Vector3.zero;
            moveRoutine = null;
        }
    }
}
