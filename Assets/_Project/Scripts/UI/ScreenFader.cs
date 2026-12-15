using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Fade layar penuh (hitam/putih) yang persisten antar scene dan berjalan dengan waktu nyata (unscaled),
    /// jadi tetap jalan walau Time.timeScale sedang diperlambat.
    /// Dibuat otomatis saat pertama dipakai lewat <see cref="Instance"/>; tidak perlu dipasang di scene.
    /// Dipakai: masuk kapal selam, pindah ruangan, respawn, flash ledakan, Pantai.
    /// </summary>
    public class ScreenFader : MonoBehaviour
    {
        private const int CanvasSortingOrder = 1000;

        [Header("Durasi Default (detik, waktu nyata)")]
        [SerializeField, Min(0f)] private float defaultFadeOutDuration = 0.6f;
        [SerializeField, Min(0f)] private float defaultFadeInDuration = 0.6f;

        private static ScreenFader instance;

        private Image overlay;
        private Coroutine activeRoutine;

        /// <summary>True selama fade sedang berjalan atau layar masih tertutup.</summary>
        public bool IsBusy => activeRoutine != null;

        /// <summary>Alpha overlay saat ini (0 = layar terlihat, 1 = layar tertutup).</summary>
        public float CurrentAlpha => overlay != null ? overlay.color.a : 0f;

        public static ScreenFader Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = FindAnyObjectByType<ScreenFader>();
                    if (instance == null)
                    {
                        GameObject go = new GameObject("ScreenFader");
                        instance = go.AddComponent<ScreenFader>();
                    }
                }
                return instance;
            }
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            DontDestroyOnLoad(gameObject);
            EnsureOverlay();
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        /// <summary>Menutup layar dengan warna tertentu.</summary>
        public void FadeOut(float duration = -1f, Color? color = null, Action onComplete = null)
        {
            StartFade(1f, duration < 0f ? defaultFadeOutDuration : duration, color, onComplete);
        }

        /// <summary>Membuka layar kembali (warna overlay dipertahankan).</summary>
        public void FadeIn(float duration = -1f, Action onComplete = null)
        {
            StartFade(0f, duration < 0f ? defaultFadeInDuration : duration, null, onComplete);
        }

        /// <summary>
        /// Fade keluar → muat scene → fade masuk di scene baru.
        /// Mengembalikan false (tanpa fade) jika scene tidak ada di Build Settings.
        /// </summary>
        public bool FadeOutAndLoad(string sceneName, float fadeOutDuration = -1f, float fadeInDuration = -1f, Color? color = null)
        {
            if (string.IsNullOrWhiteSpace(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogWarning($"[ScreenFader] Scene '{sceneName}' belum terdaftar di Build Settings.");
                return false;
            }

            EnsureOverlay();
            if (activeRoutine != null) StopCoroutine(activeRoutine);
            activeRoutine = StartCoroutine(FadeAndLoadRoutine(
                sceneName,
                fadeOutDuration < 0f ? defaultFadeOutDuration : fadeOutDuration,
                fadeInDuration < 0f ? defaultFadeInDuration : fadeInDuration,
                color ?? Color.black));
            return true;
        }

        private void StartFade(float targetAlpha, float duration, Color? color, Action onComplete)
        {
            EnsureOverlay();
            if (activeRoutine != null) StopCoroutine(activeRoutine);
            if (color.HasValue) SetOverlayColor(color.Value, overlay.color.a);
            activeRoutine = StartCoroutine(FadeRoutine(targetAlpha, duration, onComplete));
        }

        private IEnumerator FadeRoutine(float targetAlpha, float duration, Action onComplete)
        {
            yield return FadeTo(targetAlpha, duration);
            activeRoutine = null;
            onComplete?.Invoke();
        }

        private IEnumerator FadeAndLoadRoutine(string sceneName, float outDuration, float inDuration, Color color)
        {
            SetOverlayColor(color, overlay.color.a);
            yield return FadeTo(1f, outDuration);

            AsyncOperation op = SceneManager.LoadSceneAsync(sceneName);
            while (op != null && !op.isDone) yield return null;

            // Satu frame agar scene baru sempat menjalankan Start() sebelum layar terbuka.
            yield return null;
            yield return FadeTo(0f, inDuration);
            activeRoutine = null;
        }

        private IEnumerator FadeTo(float targetAlpha, float duration)
        {
            float startAlpha = overlay.color.a;
            overlay.raycastTarget = true; // Blok klik UI selama transisi.

            if (duration <= 0f)
            {
                SetAlpha(targetAlpha);
            }
            else
            {
                float elapsed = 0f;
                while (elapsed < duration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    SetAlpha(Mathf.Lerp(startAlpha, targetAlpha, Mathf.Clamp01(elapsed / duration)));
                    yield return null;
                }
                SetAlpha(targetAlpha);
            }

            overlay.raycastTarget = targetAlpha > 0.001f;
        }

        private void SetAlpha(float alpha)
        {
            Color c = overlay.color;
            c.a = alpha;
            overlay.color = c;
            overlay.enabled = alpha > 0.001f;
        }

        private void SetOverlayColor(Color color, float alpha)
        {
            color.a = alpha;
            overlay.color = color;
        }

        private void EnsureOverlay()
        {
            if (overlay != null) return;

            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = CanvasSortingOrder;
            gameObject.AddComponent<CanvasScaler>();
            gameObject.AddComponent<GraphicRaycaster>();

            GameObject overlayObj = new GameObject("FadeOverlay", typeof(RectTransform), typeof(Image));
            overlayObj.transform.SetParent(transform, false);
            RectTransform rt = overlayObj.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            overlay = overlayObj.GetComponent<Image>();
            overlay.color = new Color(0f, 0f, 0f, 0f);
            overlay.raycastTarget = false;
            overlay.enabled = false;
        }
    }
}
