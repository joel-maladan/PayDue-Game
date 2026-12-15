using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Dinding retak (pintu rahasia) di sebuah <see cref="TrenchDoorSlot"/>. Padat. Ditabrak saat boost = hancur dan
    /// menjadi pintu (kapal tidak kena damage). Disentuh pelan = petunjuk singkat di HUD.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class TrenchCrackedWall : MonoBehaviour
    {
        [SerializeField] private TrenchDoorSlot slot;
        [SerializeField] private string softBumpHint = "Dindingnya retak...\nCoba tabrak dengan boost [Shift]!";

        private static float nextHintTime;

        private void Awake()
        {
            if (slot == null) slot = GetComponentInParent<TrenchDoorSlot>();
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            SubmarineController sub = collision.collider.GetComponentInParent<SubmarineController>();
            if (sub == null || slot == null) return;
            TrenchGame game = TrenchGame.Instance;
            if (game == null || game.InputLocked) return;

            if (sub.IsBoosting)
            {
                slot.OnCrackedWallRammed();
            }
            else if (Time.time >= nextHintTime)
            {
                nextHintTime = Time.time + 4f;
                game.ShowMessage(softBumpHint);
            }
        }

#if UNITY_EDITOR
        public void EditorSetup(TrenchDoorSlot owner) => slot = owner;
#endif
    }
}
