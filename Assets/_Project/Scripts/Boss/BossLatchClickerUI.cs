using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// UI & input mekanik Clicker (spam klik) sebelum Fishing Gauge dimulai.
    /// Menampilkan bar progress pixel-styled tepat di atas harpoon yang menempel,
    /// makin berat di tiap fase, lengkap dengan squash-stretch pop, trauma jitter,
    /// dan percikan partikel (menghormati LapakJuice.ReduceShake / ReduceFlash).
    /// </summary>
    public class BossLatchClickerUI : MonoBehaviour
    {
        public static bool IsActive { get; private set; }

        private BossBrainRunner runner;
        private HarpoonProjectile latchedHarpoon;
        private Canvas canvas;
        private GameObject canvasRoot;
        private RectTransform panelRoot;
        private RectTransform visualPivot;
        private RectTransform fillRect;
        private Image fillImage;
        private RectTransform timerRect;
        private Text promptText;

        private float popTimer;
        private float popDuration = 0.14f;
        private float trauma;
        private float jitterPhase;
        private float flashTimer;

        private static readonly Color BarNormal = new Color(1f, 0.22f, 0.62f, 1f);
        private static readonly Color BarHot = new Color(1f, 0.88f, 0.42f, 1f);
        private static readonly Color BarFlash = Color.white;

        public void Init(BossBrainRunner owner)
        {
            runner = owner;
            BuildOverlay();
            HideImmediate();
        }

        public void BeginLatch(HarpoonProjectile harpoon)
        {
            latchedHarpoon = harpoon;
            IsActive = true;
            popTimer = 0f;
            trauma = 0.25f;
            flashTimer = 0f;

            if (canvasRoot != null) canvasRoot.SetActive(true);
            if (visualPivot != null)
            {
                visualPivot.localScale = Vector3.one;
                visualPivot.anchoredPosition = Vector2.zero;
            }

            UpdatePromptLabel();
            UpdateVisuals(0f);
        }

        public void EndLatch()
        {
            IsActive = false;
            latchedHarpoon = null;
            popTimer = 0f;
            trauma = 0f;
            flashTimer = 0f;
            HideImmediate();
        }

        private void OnDisable()
        {
            IsActive = false;
            if (visualPivot != null)
            {
                visualPivot.localScale = Vector3.one;
                visualPivot.anchoredPosition = Vector2.zero;
            }
        }

        private void OnDestroy()
        {
            IsActive = false;
        }

        private void Update()
        {
            if (!IsActive || runner == null || runner.Brain == null) return;
            BossBrain brain = runner.Brain;

            if (brain.State != BossState.LatchClicker)
            {
                EndLatch();
                return;
            }

            float dt = Time.unscaledDeltaTime;

            if (WasClickPressed())
            {
                bool completed = brain.RegisterLatchClick();
                TriggerClickJuice();
                if (completed) return;
            }

            brain.TickClicker(dt);
            if (brain.State != BossState.LatchClicker) return;

            UpdateVisuals(dt);
        }

        private void TriggerClickJuice()
        {
            popTimer = popDuration;
            trauma = Mathf.Min(1f, trauma + 0.38f);
            flashTimer = 0.06f;

            if (latchedHarpoon != null)
            {
                var spark = BossVfx.Spark;
                spark.color = new Color(1f, 0.55f, 0.85f, 1f);
                spark.count = 6;
                BossVfx.Burst(latchedHarpoon.transform.position, spark);
            }

            if (!LapakJuice.ReduceShake)
            {
                CameraShake.ShakeCamera(0.06f, 0.055f);
            }
        }

        private void UpdateVisuals(float dt)
        {
            BossBrain brain = runner.Brain;
            float progress = Mathf.Clamp01(brain.ClickerProgress);
            float timeRatio = brain.ClickerDuration > 0.001f
                ? Mathf.Clamp01(brain.ClickerTimeRemaining / brain.ClickerDuration)
                : 0f;

            if (fillRect != null)
                fillRect.anchorMax = new Vector2(progress, 1f);
            if (timerRect != null)
                timerRect.anchorMax = new Vector2(timeRatio, 1f);

            if (fillImage != null)
            {
                if (flashTimer > 0f)
                {
                    flashTimer = Mathf.Max(0f, flashTimer - dt);
                    fillImage.color = LapakJuice.ReduceFlash
                        ? Color.Lerp(BarNormal, BarHot, 0.65f)
                        : BarFlash;
                }
                else
                {
                    fillImage.color = Color.Lerp(BarNormal, BarHot, progress * progress);
                }
            }

            // Unscaled-time squash & stretch pop + trauma jitter (visual child only)
            if (visualPivot != null)
            {
                if (popTimer > 0f)
                {
                    popTimer = Mathf.Max(0f, popTimer - dt);
                    float u = 1f - (popTimer / popDuration);
                    // Ease-out back overshoot
                    float c1 = 1.70158f;
                    float c3 = c1 + 1f;
                    float eased = 1f + c3 * Mathf.Pow(u - 1f, 3f) + c1 * Mathf.Pow(u - 1f, 2f);
                    float sx = Mathf.Lerp(1.22f, 1f, eased);
                    float sy = Mathf.Lerp(0.84f, 1f, eased);
                    visualPivot.localScale = new Vector3(sx, sy, 1f);
                }
                else
                {
                    visualPivot.localScale = Vector3.one;
                }

                if (trauma > 0f)
                {
                    trauma = Mathf.Max(0f, trauma - dt * 3.2f);
                    jitterPhase += dt * 42f;
                    float shake = trauma * trauma * (LapakJuice.ReduceShake ? 2f : 9f);
                    visualPivot.anchoredPosition = new Vector2(
                        Mathf.Sin(jitterPhase * 1.7f) * shake,
                        Mathf.Sin(jitterPhase * 2.3f) * shake * 0.6f);
                }
                else
                {
                    visualPivot.anchoredPosition = Vector2.zero;
                }
            }

            UpdateWorldPosition();
        }

        private void UpdateWorldPosition()
        {
            if (panelRoot == null) return;
            Camera cam = Camera.main;
            Vector2 screenPos = new Vector2(Screen.width * 0.5f, Screen.height * 0.62f);
            if (cam != null && latchedHarpoon != null)
            {
                Vector3 wp = latchedHarpoon.transform.position + Vector3.up * 0.95f;
                Vector3 sp = cam.WorldToScreenPoint(wp);
                if (sp.z > 0f) screenPos = new Vector2(sp.x, sp.y);
            }

            float padX = 120f;
            float padY = 64f;
            screenPos.x = Mathf.Clamp(screenPos.x, padX, Mathf.Max(padX, Screen.width - padX));
            screenPos.y = Mathf.Clamp(screenPos.y, padY, Mathf.Max(padY, Screen.height - padY));
            panelRoot.position = screenPos;
        }

        private void UpdatePromptLabel()
        {
            if (promptText == null || runner == null || runner.Brain == null) return;
            BossBrain b = runner.Brain;
            if (b.LatchedDuringVulnerable)
            {
                promptText.text = "SPAM KLIK! [LMB] (LENGAH!)";
                promptText.color = new Color(1f, 0.92f, 0.45f, 1f);
            }
            else
            {
                string weight = b.Phase >= 4 ? "BERAT!" : (b.Phase == 3 ? "KERAS!" : "");
                promptText.text = string.IsNullOrEmpty(weight)
                    ? "SPAM KLIK! [LMB]"
                    : $"SPAM KLIK! [LMB] · {weight}";
                promptText.color = Color.white;
            }
        }

        private static bool WasClickPressed()
        {
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) return true;
            if (Keyboard.current != null &&
                (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.eKey.wasPressedThisFrame))
                return true;
            if (Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame) return true;
            return false;
        }

        private void HideImmediate()
        {
            // GameObject dinonaktifkan penuh supaya tidak ikut ditemukan FindAnyObjectByType<Canvas>() oleh UI lain.
            if (canvasRoot != null) canvasRoot.SetActive(false);
        }

        private void BuildOverlay()
        {
            var canvasGo = new GameObject("BossLatchClickerCanvas", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            canvasRoot = canvasGo;
            canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 140;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;

            var rootGo = new GameObject("PanelRoot", typeof(RectTransform));
            rootGo.transform.SetParent(canvasGo.transform, false);
            panelRoot = rootGo.GetComponent<RectTransform>();
            panelRoot.sizeDelta = new Vector2(220f, 54f);

            var pivotGo = new GameObject("VisualPivot", typeof(RectTransform));
            pivotGo.transform.SetParent(rootGo.transform, false);
            visualPivot = pivotGo.GetComponent<RectTransform>();
            visualPivot.anchorMin = Vector2.zero;
            visualPivot.anchorMax = Vector2.one;
            visualPivot.offsetMin = Vector2.zero;
            visualPivot.offsetMax = Vector2.zero;

            // Prompt label
            var labelGo = new GameObject("Prompt", typeof(RectTransform), typeof(Text), typeof(Outline));
            labelGo.transform.SetParent(pivotGo.transform, false);
            var labelRect = labelGo.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0f, 0.56f);
            labelRect.anchorMax = new Vector2(1f, 1.15f);
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;

            promptText = labelGo.GetComponent<Text>();
            promptText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            promptText.fontSize = 16;
            promptText.fontStyle = FontStyle.Bold;
            promptText.alignment = TextAnchor.MiddleCenter;
            promptText.text = "SPAM KLIK! [LMB]";
            var outline = labelGo.GetComponent<Outline>();
            outline.effectColor = new Color(0.08f, 0.02f, 0.1f, 0.95f);
            outline.effectDistance = new Vector2(2f, -2f);

            // Outer pixel frame for progress bar
            var frameGo = new GameObject("BarFrame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(pivotGo.transform, false);
            var frameRect = frameGo.GetComponent<RectTransform>();
            frameRect.anchorMin = new Vector2(0f, 0.16f);
            frameRect.anchorMax = new Vector2(1f, 0.54f);
            frameRect.offsetMin = Vector2.zero;
            frameRect.offsetMax = Vector2.zero;
            frameGo.GetComponent<Image>().color = new Color(0.06f, 0.03f, 0.1f, 0.95f);

            // Inner track
            var trackGo = new GameObject("Track", typeof(RectTransform), typeof(Image));
            trackGo.transform.SetParent(frameGo.transform, false);
            var trackRect = trackGo.GetComponent<RectTransform>();
            trackRect.anchorMin = Vector2.zero;
            trackRect.anchorMax = Vector2.one;
            trackRect.offsetMin = new Vector2(3f, 3f);
            trackRect.offsetMax = new Vector2(-3f, -3f);
            trackGo.GetComponent<Image>().color = new Color(0.18f, 0.08f, 0.22f, 1f);

            // Progress fill
            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(trackGo.transform, false);
            fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = new Vector2(0.15f, 1f);
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            fillImage = fillGo.GetComponent<Image>();
            fillImage.color = BarNormal;

            // Timer bar underneath
            var timerBgGo = new GameObject("TimerBg", typeof(RectTransform), typeof(Image));
            timerBgGo.transform.SetParent(pivotGo.transform, false);
            var timerBgRect = timerBgGo.GetComponent<RectTransform>();
            timerBgRect.anchorMin = new Vector2(0.06f, 0f);
            timerBgRect.anchorMax = new Vector2(0.94f, 0.11f);
            timerBgRect.offsetMin = Vector2.zero;
            timerBgRect.offsetMax = Vector2.zero;
            timerBgGo.GetComponent<Image>().color = new Color(0.05f, 0.03f, 0.09f, 0.85f);

            var timerFillGo = new GameObject("TimerFill", typeof(RectTransform), typeof(Image));
            timerFillGo.transform.SetParent(timerBgGo.transform, false);
            timerRect = timerFillGo.GetComponent<RectTransform>();
            timerRect.anchorMin = Vector2.zero;
            timerRect.anchorMax = Vector2.one;
            timerRect.offsetMin = new Vector2(1f, 1f);
            timerRect.offsetMax = new Vector2(-1f, -1f);
            timerFillGo.GetComponent<Image>().color = new Color(0.55f, 0.92f, 1f, 0.95f);
        }
    }
}
