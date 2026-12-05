using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PayDue
{
    /// <summary>
    /// Landmark Spot Kapal Selam di ceruk gelap Tier 3 (~110m):
    /// - Day 1 (Foreshadowing): lampu kuning-amber (#FFD166) berkedip redup; saat didekati menampilkan pesan terkunci.
    /// - Day 2+ (Quest Aktif): lampu menyala lebih terang & interaksi [E]/[Spasi] membuka transisi menuju The Trench.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class SubmarineSpot : MonoBehaviour
    {
        [Header("Pengaturan Hari & Transisi")]
        [Tooltip("Hari minimum agar Kapal Selam bisa dimasuki (default: Day 2)")]
        [SerializeField, Min(1)] private int unlockDay = 2;

        [Tooltip("Nama scene Dungeon The Trench untuk Day 2 (kosongkan jika belum dibuat di Build Settings)")]
        [SerializeField] private string trenchSceneName = "TheTrench";

        [Header("Pesan Prompt")]
        [SerializeField] private string lockedPromptMessage = "Bangkai Kapal Selam Tua... Terkunci.\nMungkin ada petunjuk di Lapak besok.";
        [SerializeField] private string unlockedPromptMessage = "KAPAL SELAM DITEMUKAN!\nTekan [E] atau [Spasi] untuk masuk ke The Trench";

        [Header("Lampu Beacon (#FFD166)")]
        [SerializeField] private Light2D beaconLight;
        [SerializeField] private Color beaconColor = new Color(1.0f, 0.820f, 0.400f, 1f); // #FFD166
        [SerializeField] private float lockedMinIntensity = 0.35f;
        [SerializeField] private float lockedMaxIntensity = 0.85f;
        [SerializeField] private float unlockedMinIntensity = 0.95f;
        [SerializeField] private float unlockedMaxIntensity = 1.95f;

        [Header("Events")]
        public UnityEvent onLockedInspect;
        public UnityEvent onEnterTrench;

        private bool isPlayerInside;
        private bool isTransitioning;

        private GameObject promptCanvasObj;
        private GameObject promptPanelObj;
        private Text promptText;

        public bool IsUnlocked => GetCurrentDay() >= unlockDay;

        private void Awake()
        {
            Collider2D col = GetComponent<Collider2D>();
            if (col != null) col.isTrigger = true;

            if (beaconLight == null) beaconLight = GetComponentInChildren<Light2D>();
            if (beaconLight != null) beaconLight.color = beaconColor;
        }

        private void Start()
        {
            EnsurePromptUI();
            SetPromptVisible(false);
        }

        private void OnDestroy()
        {
            if (promptCanvasObj != null) Destroy(promptCanvasObj);
        }

        private void Update()
        {
            UpdateBeaconPulse();

            if (!isPlayerInside || isTransitioning) return;

            RefreshPromptText();

            if (IsUnlocked && WasInteractPressed())
            {
                EnterTrench();
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!IsPlayer(other)) return;

            isPlayerInside = true;
            RefreshPromptText();
            SetPromptVisible(true);

            if (!IsUnlocked)
            {
                onLockedInspect?.Invoke();
            }
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (!IsPlayer(other)) return;

            isPlayerInside = false;
            SetPromptVisible(false);
        }

        public void EnterTrench()
        {
            if (isTransitioning || !IsUnlocked) return;
            isTransitioning = true;
            onEnterTrench?.Invoke();

            if (!string.IsNullOrWhiteSpace(trenchSceneName) && Application.CanStreamedLevelBeLoaded(trenchSceneName))
            {
                SceneManager.LoadScene(trenchSceneName);
            }
            else
            {
                Debug.Log($"[SubmarineSpot] Interaksi masuk The Trench terpicu! (Scene '{trenchSceneName}' belum terdaftar di Build Settings).");
                isTransitioning = false;
            }
        }

        private int GetCurrentDay()
        {
            return DayManager.Instance != null ? DayManager.Instance.CurrentDay : 1;
        }

        private void UpdateBeaconPulse()
        {
            if (beaconLight == null) return;

            bool unlocked = IsUnlocked;
            float speed = unlocked ? 3.8f : 1.7f;
            float pulse = 0.5f + (0.5f * Mathf.Sin(Time.time * speed));
            beaconLight.intensity = unlocked
                ? Mathf.Lerp(unlockedMinIntensity, unlockedMaxIntensity, pulse)
                : Mathf.Lerp(lockedMinIntensity, lockedMaxIntensity, pulse);
        }

        private void RefreshPromptText()
        {
            if (promptText == null) return;
            promptText.text = IsUnlocked ? unlockedPromptMessage : lockedPromptMessage;
            promptText.color = IsUnlocked ? beaconColor : new Color(0.84f, 0.93f, 0.94f, 1f);
        }

        private void SetPromptVisible(bool visible)
        {
            if (promptPanelObj != null) promptPanelObj.SetActive(visible);
        }

        private static bool IsPlayer(Collider2D other)
        {
            return other.GetComponentInParent<PlayerMovement>() != null || other.CompareTag("Player");
        }

        private static bool WasInteractPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                return Keyboard.current.eKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Space);
#endif
            return false;
        }

        private void EnsurePromptUI()
        {
            if (promptPanelObj != null) return;

            promptCanvasObj = new GameObject("SubmarinePromptCanvas", typeof(Canvas), typeof(CanvasScaler));
            Canvas canvas = promptCanvasObj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 55;

            CanvasScaler scaler = promptCanvasObj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            Sprite whiteSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), Vector2.one * 0.5f);
            Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");

            promptPanelObj = new GameObject("PromptBox", typeof(RectTransform), typeof(Image));
            promptPanelObj.transform.SetParent(promptCanvasObj.transform, false);
            RectTransform panelRt = promptPanelObj.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(0.5f, 0.16f);
            panelRt.anchorMax = new Vector2(0.5f, 0.16f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.sizeDelta = new Vector2(640f, 96f);

            Image bg = promptPanelObj.GetComponent<Image>();
            bg.sprite = whiteSprite;
            bg.color = new Color(0.06f, 0.11f, 0.13f, 0.92f);
            bg.raycastTarget = false;

            Outline border = promptPanelObj.AddComponent<Outline>();
            border.effectColor = new Color(0.424f, 0.635f, 0.635f, 1f); // #6CA2A2
            border.effectDistance = new Vector2(2f, -2f);

            GameObject txtObj = new GameObject("PromptText", typeof(RectTransform), typeof(Text));
            txtObj.transform.SetParent(promptPanelObj.transform, false);
            RectTransform txtRt = txtObj.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(18f, 10f);
            txtRt.offsetMax = new Vector2(-18f, -10f);

            promptText = txtObj.GetComponent<Text>();
            promptText.font = uiFont;
            promptText.fontSize = 21;
            promptText.fontStyle = FontStyle.Bold;
            promptText.alignment = TextAnchor.MiddleCenter;
            promptText.lineSpacing = 1.18f;
            promptText.raycastTarget = false;
        }
    }
}
