using UnityEngine;

namespace PayDue
{
    /// <summary>Trigger pintu terbuka di sebuah <see cref="TrenchDoorSlot"/>: kapal masuk = pindah ke ruangan sebelah.</summary>
    [RequireComponent(typeof(Collider2D))]
    public class TrenchPassage : MonoBehaviour
    {
        [SerializeField] private TrenchDoorSlot slot;

        private void Awake()
        {
            GetComponent<Collider2D>().isTrigger = true;
            if (slot == null) slot = GetComponentInParent<TrenchDoorSlot>();
        }

        private void OnTriggerEnter2D(Collider2D other) => Touch(other);

        // Kalau saat masuk sedang transisi (ditolak), coba lagi selama kapal masih di dalam trigger.
        private void OnTriggerStay2D(Collider2D other) => Touch(other);

        private void Touch(Collider2D other)
        {
            if (slot == null || other.GetComponentInParent<SubmarineController>() == null) return;
            TrenchGame game = TrenchGame.Instance;
            if (game == null || game.IsTransitioning) return;
            slot.OnPassageTouched();
        }

#if UNITY_EDITOR
        public void EditorSetup(TrenchDoorSlot owner) => slot = owner;
#endif
    }
}
