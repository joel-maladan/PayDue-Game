using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PayDue
{
    /// <summary>
    /// Zona trigger 2D untuk berpindah scene dengan pop-up prompt tombol Spasi.
    /// Mendukung pindah langsung saat tekan Spasi, tahan Spasi dengan bar waktu,
    /// atau tekan sekali lalu bar waktu berjalan otomatis.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class SceneTransitionTrigger : MonoBehaviour
    {
        public enum TransitionMode
        {
            PressInstant,
            HoldWithBar,
            PressWithTimedBar
        }

        [Header("Konfigurasi Scene")]
        [Tooltip("Nama scene tujuan yang sudah terdaftar di Build Settings")]
        [SerializeField] private string targetSceneName = "OutsideShop";
        [SerializeField] private TransitionMode transitionMode = TransitionMode.PressInstant;
        [Tooltip("Durasi bar waktu (detik) untuk mode HoldWithBar atau PressWithTimedBar")]
        [SerializeField, Min(0.2f)] private float barDuration = 1.5f;

        [Header("Teks & UI Pop-up (Opsional - otomatis dibuat jika kosong)")]
        [SerializeField] private string promptMessage = "Tekan [Spasi]";
        [SerializeField] private GameObject promptRoot;
        [SerializeField] private Text promptText;
        [SerializeField] private RectTransform progressBarFill;

        [Header("Filter Player")]
        [SerializeField] private string playerTag = "Player";

        private bool isPlayerInside;
        private bool isTimedBarRunning;
        private bool isLoadingScene;
        private float currentProgress;
        private GameObject generatedCanvasObj;
        private BagChestUI bagChestUI;

        private void Awake()
        {
            Collider2D col = GetComponent<Collider2D>();
            if (col != null)
            {
                col.isTrigger = true;
            }

            if (promptRoot != null)
            {
                promptRoot.SetActive(false);
            }
        }

        private void Start()
        {
            bagChestUI = FindAnyObjectByType<BagChestUI>();
            EnsurePromptUI();
            SetPromptVisible(false);
            UpdateProgressVisual(0f);
        }

        private void OnDestroy()
        {
            if (generatedCanvasObj != null)
            {
                Destroy(generatedCanvasObj);
            }
        }

        private void Update()
        {
            if (!isPlayerInside || isLoadingScene) return;
            if (bagChestUI != null && bagChestUI.IsOpen) return;

            switch (transitionMode)
            {
                case TransitionMode.PressInstant:
                    if (WasSpacePressed())
                    {
                        LoadTargetScene();
                    }
                    break;

                case TransitionMode.HoldWithBar:
                    UpdateHoldMode();
                    break;

                case TransitionMode.PressWithTimedBar:
                    UpdateTimedBarMode();
                    break;
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!IsPlayer(other)) return;

            isPlayerInside = true;
            ResetProgress();
            SetPromptVisible(true);
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (!IsPlayer(other)) return;

            isPlayerInside = false;
            ResetProgress();
            SetPromptVisible(false);
        }

        private void UpdateHoldMode()
        {
            if (IsSpaceHeld())
            {
                currentProgress += Time.deltaTime / barDuration;
                UpdateProgressVisual(Mathf.Clamp01(currentProgress));

                if (currentProgress >= 1f)
                {
                    LoadTargetScene();
                }
            }
            else if (currentProgress > 0f)
            {
                currentProgress = Mathf.Max(0f, currentProgress - (Time.deltaTime * 2f) / barDuration);
                UpdateProgressVisual(currentProgress);
            }
        }

        private void UpdateTimedBarMode()
        {
            if (!isTimedBarRunning && WasSpacePressed())
            {
                isTimedBarRunning = true;
            }

            if (!isTimedBarRunning) return;

            currentProgress += Time.deltaTime / barDuration;
            UpdateProgressVisual(Mathf.Clamp01(currentProgress));

            if (currentProgress >= 1f)
            {
                LoadTargetScene();
            }
        }

        private void ResetProgress()
        {
            isTimedBarRunning = false;
            currentProgress = 0f;
            UpdateProgressVisual(0f);
        }

        private void LoadTargetScene()
        {
            if (isLoadingScene) return;
            if (string.IsNullOrWhiteSpace(targetSceneName))
            {
                Debug.LogError("[SceneTransitionTrigger] targetSceneName belum diisi di Inspector!");
                return;
            }

            isLoadingScene = true;
            SceneManager.LoadScene(targetSceneName);
        }

        private bool IsPlayer(Collider2D other)
        {
            return other.CompareTag(playerTag)
                || other.GetComponent<PlayerHubMovement>() != null
                || other.GetComponent<PlayerMovement>() != null;
        }

        private static bool WasSpacePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(KeyCode.Space);
#else
            return false;
#endif
        }

        private static bool IsSpaceHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.spaceKey.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(KeyCode.Space);
#else
            return false;
#endif
        }

        private void SetPromptVisible(bool visible)
        {
            if (promptRoot != null)
            {
                promptRoot.SetActive(visible);
            }
        }

        private void UpdateProgressVisual(float ratio)
        {
            if (progressBarFill == null) return;

            Vector2 anchorMax = progressBarFill.anchorMax;
            anchorMax.x = Mathf.Clamp01(ratio);
            progressBarFill.anchorMax = anchorMax;
        }

        private void EnsurePromptUI()
        {
            if (promptRoot != null)
            {
                if (promptText != null) promptText.text = promptMessage;
                return;
            }

            generatedCanvasObj = new GameObject($"TransitionPromptCanvas_{name}", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = generatedCanvasObj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            CanvasScaler scaler = generatedCanvasObj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            bool useBar = transitionMode != TransitionMode.PressInstant;

            // Panel pop-up di bagian bawah tengah layar
            promptRoot = new GameObject("PromptPopup", typeof(RectTransform), typeof(Image));
            promptRoot.transform.SetParent(generatedCanvasObj.transform, false);
            RectTransform panelRect = promptRoot.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0.14f);
            panelRect.anchorMax = new Vector2(0.5f, 0.14f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.sizeDelta = new Vector2(460f, useBar ? 105f : 72f);

            Image panelBg = promptRoot.GetComponent<Image>();
            panelBg.color = new Color(0.08f, 0.11f, 0.16f, 0.9f);
            panelBg.raycastTarget = false;

            // Teks prompt
            GameObject textObj = new GameObject("PromptText", typeof(RectTransform), typeof(Text));
            textObj.transform.SetParent(promptRoot.transform, false);
            RectTransform textRect = textObj.GetComponent<RectTransform>();
            textRect.anchorMin = new Vector2(0f, useBar ? 0.4f : 0f);
            textRect.anchorMax = new Vector2(1f, 1f);
            textRect.offsetMin = new Vector2(16f, 4f);
            textRect.offsetMax = new Vector2(-16f, -4f);

            promptText = textObj.GetComponent<Text>();
            promptText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            promptText.fontSize = 28;
            promptText.fontStyle = FontStyle.Bold;
            promptText.alignment = TextAnchor.MiddleCenter;
            promptText.color = Color.white;
            promptText.text = promptMessage;
            promptText.raycastTarget = false;

            // Bar waktu (hanya muncul jika mode memakai bar)
            if (useBar)
            {
                GameObject barBgObj = new GameObject("ProgressBarBg", typeof(RectTransform), typeof(Image));
                barBgObj.transform.SetParent(promptRoot.transform, false);
                RectTransform bgRect = barBgObj.GetComponent<RectTransform>();
                bgRect.anchorMin = new Vector2(0.08f, 0.14f);
                bgRect.anchorMax = new Vector2(0.92f, 0.34f);
                bgRect.offsetMin = Vector2.zero;
                bgRect.offsetMax = Vector2.zero;

                Image bgImg = barBgObj.GetComponent<Image>();
                bgImg.color = new Color(0.2f, 0.25f, 0.3f, 1f);
                bgImg.raycastTarget = false;

                GameObject fillObj = new GameObject("ProgressBarFill", typeof(RectTransform), typeof(Image));
                fillObj.transform.SetParent(barBgObj.transform, false);
                progressBarFill = fillObj.GetComponent<RectTransform>();
                progressBarFill.anchorMin = new Vector2(0f, 0f);
                progressBarFill.anchorMax = new Vector2(0f, 1f);
                progressBarFill.offsetMin = Vector2.zero;
                progressBarFill.offsetMax = Vector2.zero;

                Image fillImg = fillObj.GetComponent<Image>();
                fillImg.color = new Color(0.25f, 0.85f, 0.45f, 1f);
                fillImg.raycastTarget = false;
            }
        }

        private void OnDrawGizmos()
        {
            Collider2D col = GetComponent<Collider2D>();
            if (col == null) return;

            Gizmos.color = transitionMode == TransitionMode.PressInstant
                ? new Color(0f, 0.75f, 1f, 0.35f)
                : new Color(0.2f, 0.9f, 0.4f, 0.35f);
            Gizmos.DrawCube(col.bounds.center, col.bounds.size);
        }
    }
}
