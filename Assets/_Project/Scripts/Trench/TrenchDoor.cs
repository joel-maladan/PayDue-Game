using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PayDue
{
    /// <summary>
    /// Pintu boss di ruang boss (ruang terjauh dungeon). Tekan E di depannya: kalau 3 kunci sudah terkumpul,
    /// puzzle slot kunci terbuka; kalau belum, pesan berapa kunci yang masih kurang.
    /// Slot kunci di pintu menyala sesuai kunci yang sudah didapat. Status selalu dibaca dari TrenchRun.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class TrenchDoor : MonoBehaviour
    {
        [Header("Visual")]
        [Tooltip("Segel pintu; hilang setelah puzzle selesai.")]
        [SerializeField] private GameObject sealVisual;
        [Tooltip("Slot kunci di pintu (urut Arus, Ranjau, Gabungan), menyala sesuai kunci yang dimiliki.")]
        [SerializeField] private SpriteRenderer[] bossSlots;

        [Header("Cutscene Ledakan")]
        [Tooltip("Badan pintu yang bergetar lalu hancur.")]
        [SerializeField] private Transform doorVisual;
        [Tooltip("Mata boss di balik celah pintu (alpha 0 di awal).")]
        [SerializeField] private SpriteRenderer[] bossEyes;

        [Header("Teks Prompt")]
        [SerializeField] private string bossPrompt = "[E] Pintu Boss";

        private bool playerInside;
        private bool subscribed;

        public Transform DoorVisual => doorVisual;
        public SpriteRenderer[] BossEyes => bossEyes;

        private void Awake()
        {
            GetComponent<Collider2D>().isTrigger = true;
        }

        private void OnEnable()
        {
            TrenchGame game = TrenchGame.Instance;
            if (game != null && !subscribed)
            {
                game.StateChanged += Refresh;
                subscribed = true;
            }
            Refresh();
        }

        private void OnDisable()
        {
            TrenchGame game = TrenchGame.Instance;
            if (game != null && subscribed) game.StateChanged -= Refresh;
            subscribed = false;
            if (playerInside) HidePrompt();
            playerInside = false;
        }

        private void Update()
        {
            if (!playerInside) return;
            TrenchGame game = TrenchGame.Instance;
            if (game == null) return;

            UpdatePrompt(game);
            if (!game.InputLocked && WasInteractPressed())
            {
                HidePrompt();
                game.RequestBossDoor();
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!IsSubmarine(other)) return;
            playerInside = true;
            if (TrenchGame.Instance != null) UpdatePrompt(TrenchGame.Instance);
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (!IsSubmarine(other)) return;
            playerInside = false;
            HidePrompt();
        }

        private void UpdatePrompt(TrenchGame game)
        {
            if (game.InputLocked || game.Run.IsPuzzleSolved)
            {
                HidePrompt();
                return;
            }

            string text = game.Run.CanOpenBossDoor
                ? bossPrompt
                : $"Pintu Boss tersegel\nMasih kurang {game.Run.MissingKeyCount} kunci";
            if (TrenchHUD.Instance != null) TrenchHUD.Instance.ShowPrompt(this, text);
        }

        private void HidePrompt()
        {
            if (TrenchHUD.Instance != null) TrenchHUD.Instance.HidePrompt(this);
        }

        /// <summary>Sinkronkan visual dengan TrenchRun.</summary>
        public void Refresh()
        {
            TrenchGame game = TrenchGame.Instance;
            if (game == null || game.Run == null) return;
            TrenchRun run = game.Run;

            if (bossSlots != null)
            {
                for (int i = 0; i < bossSlots.Length && i < TrenchRun.TotalKeys; i++)
                {
                    if (bossSlots[i] == null) continue;
                    TrenchBranch slotBranch = (TrenchBranch)i;
                    bossSlots[i].color = run.HasKey(slotBranch) ? TrenchShapes.BranchColor(slotBranch) : new Color(0.08f, 0.1f, 0.12f, 1f);
                }
            }
            if (sealVisual != null && sealVisual.activeSelf == run.IsPuzzleSolved) sealVisual.SetActive(!run.IsPuzzleSolved);
        }

        private static bool IsSubmarine(Collider2D other) => other.GetComponentInParent<SubmarineController>() != null;

        private static bool WasInteractPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.E);
#endif
        }

#if UNITY_EDITOR
        public void EditorSetup(GameObject seal, SpriteRenderer[] slots, Transform visual, SpriteRenderer[] eyes)
        {
            sealVisual = seal;
            bossSlots = slots;
            doorVisual = visual;
            bossEyes = eyes;
        }
#endif
    }
}
