using System;
using System.Collections;
using UnityEngine;

namespace PayDue
{
    /// <summary>Kekuatan efek satu momen: getar (trauma 0-1), hit-stop (detik), kilat (alpha 0-1).</summary>
    [Serializable]
    public struct JuiceHit
    {
        [Range(0f, 1f)] public float trauma;
        [Min(0f)] public float hitStop;
        [Range(0f, 1f)] public float flash;

        public JuiceHit(float trauma, float hitStop, float flash)
        {
            this.trauma = trauma;
            this.hitStop = hitStop;
            this.flash = flash;
        }
    }

    /// <summary>
    /// Pusat "juice" Lapak: getar berbasis trauma untuk UI Overlay (yang tidak ikut kamera) dan kamera dunia,
    /// hit-stop memakai <see cref="HitStop"/> bersama (Lapak tidak punya HarpoonSystem, jadi komponen ini yang
    /// menerapkan Time.timeScale-nya), kilat layar dengan batas aman fotosensitif, serta opsi Kurangi Getar / Kilat.
    /// Semua waktu efek memakai waktu nyata supaya tidak ikut beku saat hit-stop.
    /// </summary>
    public class LapakJuice : MonoBehaviour
    {
        public const string ReduceShakePrefKey = "PayDue.ReduceShake";
        public const string ReduceFlashPrefKey = "PayDue.ReduceFlash";

        public static LapakJuice Instance { get; private set; }

        public static bool ReduceShake
        {
            get => PlayerPrefs.GetInt(ReduceShakePrefKey, 0) == 1;
            set { PlayerPrefs.SetInt(ReduceShakePrefKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static bool ReduceFlash
        {
            get => PlayerPrefs.GetInt(ReduceFlashPrefKey, 0) == 1;
            set { PlayerPrefs.SetInt(ReduceFlashPrefKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        private LapakTuning tuning;
        private RectTransform uiShakeRoot;
        private UnityEngine.UI.Image flashImage;
        private Transform worldCamera;

        private float trauma;
        private float noiseTime;
        private Vector3 lastCameraOffset;
        private bool ownsFreeze;

        private float lastFlashTime = -10f;
        private Coroutine flashRoutine;

        private RectTransform fxRoot;
        private Sprite coinSprite;
        private Sprite dropSprite;

        public void Initialize(LapakTuning lapakTuning, RectTransform shakeRoot, RectTransform flashParent)
        {
            Instance = this;
            tuning = lapakTuning;
            uiShakeRoot = shakeRoot;
            fxRoot = flashParent;

            if (Camera.main != null)
            {
                worldCamera = Camera.main.transform;
            }

            if (flashParent != null)
            {
                GameObject flashObj = new GameObject("ScreenFlash", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                flashObj.transform.SetParent(flashParent, false);
                RectTransform r = flashObj.GetComponent<RectTransform>();
                r.anchorMin = Vector2.zero;
                r.anchorMax = Vector2.one;
                r.offsetMin = Vector2.zero;
                r.offsetMax = Vector2.zero;
                r.SetAsFirstSibling();
                flashImage = flashObj.GetComponent<UnityEngine.UI.Image>();
                flashImage.raycastTarget = false;
                flashImage.color = new Color(1f, 1f, 1f, 0f);
                flashImage.enabled = false;
            }
        }

        /// <summary>Mainkan satu momen juice. flashColor dipakai kalau hit.flash > 0.</summary>
        public void Play(JuiceHit hit, Color flashColor)
        {
            AddTrauma(hit.trauma);
            if (hit.hitStop > 0f) HitStop.Trigger(hit.hitStop);
            if (hit.flash > 0f) Flash(flashColor, hit.flash);
        }

        public void Play(JuiceHit hit)
        {
            Play(hit, Color.white);
        }

        public void AddTrauma(float amount)
        {
            if (amount <= 0f) return;
            trauma = Mathf.Min(1f, trauma + amount);
        }

        public void Flash(Color color, float alpha)
        {
            if (flashImage == null || alpha <= 0f || tuning == null) return;

            // Batas aman: maksimal ~3 kilat per detik (WCAG 2.3.1)
            float now = Time.unscaledTime;
            if (now - lastFlashTime < tuning.flashMinInterval) return;
            lastFlashTime = now;

            bool reduced = ReduceFlash;
            float peak = alpha * (reduced ? tuning.reducedFlashMultiplier : 1f);
            float duration = tuning.flashDuration * (reduced ? 2.5f : 1f);

            if (flashRoutine != null) StopCoroutine(flashRoutine);
            flashRoutine = StartCoroutine(FlashRoutine(color, peak, duration));
        }

        private IEnumerator FlashRoutine(Color color, float peak, float duration)
        {
            flashImage.enabled = true;
            float t = 0f;
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / duration);
                float a = peak * (1f - k) * (1f - k);
                flashImage.color = new Color(color.r, color.g, color.b, a);
                yield return null;
            }
            flashImage.color = new Color(color.r, color.g, color.b, 0f);
            flashImage.enabled = false;
            flashRoutine = null;
        }

        private void Update()
        {
            // Lapak tidak punya HarpoonSystem: komponen ini yang membekukan waktu selama hit-stop
            if (HitStop.IsActive)
            {
                ownsFreeze = true;
                Time.timeScale = 0f;
            }
            else if (ownsFreeze)
            {
                ownsFreeze = false;
                Time.timeScale = 1f;
            }
        }

        private void LateUpdate()
        {
            if (tuning == null) return;

            float dt = Time.unscaledDeltaTime;
            trauma = Mathf.Max(0f, trauma - tuning.traumaDecay * dt);
            noiseTime += dt * tuning.shakeFrequency;

            float mult = ReduceShake ? tuning.reducedShakeMultiplier : 1f;
            float shake = trauma * trauma * mult;

            float nx = Mathf.PerlinNoise(noiseTime, 0.31f) * 2f - 1f;
            float ny = Mathf.PerlinNoise(0.77f, noiseTime) * 2f - 1f;
            float nr = Mathf.PerlinNoise(noiseTime * 0.6f, 5.2f) * 2f - 1f;

            if (uiShakeRoot != null)
            {
                uiShakeRoot.anchoredPosition = new Vector2(nx * tuning.uiShakeMaxOffset.x, ny * tuning.uiShakeMaxOffset.y) * shake;
                uiShakeRoot.localRotation = Quaternion.Euler(0f, 0f, nr * tuning.uiShakeMaxRoll * shake);
            }

            ApplyCameraShake(new Vector3(nx * tuning.worldShakeMaxOffset.x, ny * tuning.worldShakeMaxOffset.y, 0f) * shake);
        }

        private void ApplyCameraShake(Vector3 offset)
        {
            if (worldCamera == null) return;

            // Kamera Lapak diam; hapus offset lama lalu pasang yang baru (aman kalau ada skrip lain yang menggeser)
            worldCamera.position += offset - lastCameraOffset;
            lastCameraOffset = offset;
        }

        private void OnDisable()
        {
            if (uiShakeRoot != null)
            {
                uiShakeRoot.anchoredPosition = Vector2.zero;
                uiShakeRoot.localRotation = Quaternion.identity;
            }

            if (worldCamera != null)
            {
                worldCamera.position -= lastCameraOffset;
            }
            lastCameraOffset = Vector3.zero;
            trauma = 0f;

            if (ownsFreeze)
            {
                ownsFreeze = false;
                Time.timeScale = 1f;
            }

            if (flashImage != null)
            {
                flashImage.enabled = false;
            }
        }

        // ─────────────────────── Koin terbang ke penghitung uang ───────────────────────

        /// <summary>Jumlah koin untuk bayaran tertentu (dibatasi coinMin..coinMax).</summary>
        public int CoinCountFor(int amount)
        {
            if (tuning == null) return 8;
            int n = Mathf.RoundToInt(amount / 100f * tuning.coinsPer100);
            return Mathf.Clamp(n, tuning.coinMin, tuning.coinMax);
        }

        /// <summary>
        /// Koin meledak dari titik (koordinat lokal fxRoot) lalu terbang ke target.
        /// onArrive(index, total) dipanggil tiap koin sampai (untuk bunyi & pop penghitung).
        /// </summary>
        public void CoinBurst(Vector2 fromLocal, RectTransform target, int count, float delay, Action<int, int> onArrive)
        {
            if (fxRoot == null || target == null || count <= 0) return;
            StartCoroutine(CoinBurstRoutine(fromLocal, target, count, delay, onArrive));
        }

        private IEnumerator CoinBurstRoutine(Vector2 fromLocal, RectTransform target, int count, float delay, Action<int, int> onArrive)
        {
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);

            int arrived = 0;
            for (int i = 0; i < count; i++)
            {
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float radius = UnityEngine.Random.Range(0.35f, 1f) * tuning.coinBurstRadius;
                Vector2 burst = fromLocal + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.7f + 0.35f) * radius;
                StartCoroutine(SingleCoinRoutine(fromLocal, burst, target, i * tuning.coinStagger, () =>
                {
                    arrived++;
                    onArrive?.Invoke(arrived, count);
                }));
            }
        }

        private IEnumerator SingleCoinRoutine(Vector2 from, Vector2 burst, RectTransform target, float delay, Action onDone)
        {
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);

            GameObject coin = new GameObject("Coin", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            coin.transform.SetParent(fxRoot, false);
            RectTransform r = coin.GetComponent<RectTransform>();
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(tuning.coinSize, tuning.coinSize);
            UnityEngine.UI.Image img = coin.GetComponent<UnityEngine.UI.Image>();
            img.sprite = GetCoinSprite();
            img.raycastTarget = false;

            // Fase 1: meletup keluar (ease-out)
            float burstDur = 0.16f;
            float t = 0f;
            while (t < burstDur)
            {
                t += Time.unscaledDeltaTime;
                float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / burstDur), 3f);
                r.anchoredPosition = Vector2.LerpUnclamped(from, burst, k);
                r.localScale = Vector3.one * Mathf.Lerp(0.4f, 1.15f, k);
                yield return null;
            }

            // Fase 2: tersedot ke target (ease-in), berputar seperti koin
            float flyDur = tuning.coinFlightDuration * UnityEngine.Random.Range(0.85f, 1.15f);
            t = 0f;
            Vector2 start = r.anchoredPosition;
            while (t < flyDur)
            {
                if (target == null) break;
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / flyDur);
                float e = k * k * k;
                Vector2 end = ToFxLocal(target);
                Vector2 ctrl = Vector2.Lerp(start, end, 0.5f) + new Vector2(0f, 120f);
                Vector2 p = Vector2.Lerp(Vector2.Lerp(start, ctrl, e), Vector2.Lerp(ctrl, end, e), e);
                r.anchoredPosition = p;
                float spin = Mathf.Abs(Mathf.Cos((t * 14f)));
                r.localScale = new Vector3(Mathf.Lerp(1.15f, 0.7f, e) * Mathf.Max(0.25f, spin), Mathf.Lerp(1.15f, 0.7f, e), 1f);
                yield return null;
            }

            Destroy(coin);
            onDone?.Invoke();
        }

        private Vector2 ToFxLocal(RectTransform target)
        {
            Vector3 world = target.TransformPoint(target.rect.center);
            return (Vector2)fxRoot.InverseTransformPoint(world);
        }

        /// <summary>Titik tengah sebuah RectTransform dalam koordinat lokal fxRoot.</summary>
        public Vector2 CenterInFx(RectTransform rect)
        {
            if (fxRoot == null || rect == null) return Vector2.zero;
            return ToFxLocal(rect);
        }

        // ─────────────────────── Cipratan air (ikan masuk baskom) ───────────────────────

        public void Splash(Vector2 fromLocal, Color color)
        {
            if (fxRoot == null || tuning == null) return;
            for (int i = 0; i < tuning.splashDropCount; i++)
            {
                float angle = UnityEngine.Random.Range(35f, 145f) * Mathf.Deg2Rad;
                float speed = tuning.splashSpeed * UnityEngine.Random.Range(0.55f, 1f);
                Vector2 v = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed;
                StartCoroutine(DropRoutine(fromLocal, v, color, UnityEngine.Random.Range(8f, 14f)));
            }
        }

        private IEnumerator DropRoutine(Vector2 pos, Vector2 vel, Color color, float size)
        {
            GameObject drop = new GameObject("Drop", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            drop.transform.SetParent(fxRoot, false);
            RectTransform r = drop.GetComponent<RectTransform>();
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(size, size);
            UnityEngine.UI.Image img = drop.GetComponent<UnityEngine.UI.Image>();
            img.sprite = GetDropSprite();
            img.raycastTarget = false;

            float life = 0.42f;
            float t = 0f;
            while (t < life)
            {
                float dt = Time.unscaledDeltaTime;
                t += dt;
                vel.y -= 1500f * dt;
                pos += vel * dt;
                r.anchoredPosition = pos;
                float k = t / life;
                img.color = new Color(color.r, color.g, color.b, color.a * (1f - k * k));
                yield return null;
            }
            Destroy(drop);
        }

        // ─────────────────────── Sprite runtime (placeholder pixel) ───────────────────────

        private Sprite GetCoinSprite()
        {
            // Koin desain Radja (sama dengan Recap Penjualan); aset, jadi jangan disimpan ke coinSprite yang di-Destroy
            Sprite designCoin = LapakUISkin.Instance.coin;
            if (designCoin != null) return designCoin;

            if (coinSprite != null) return coinSprite;
            // Koin 10x10: tepi emas gelap, isi emas, kilap putih (placeholder sampai ada aset koin)
            string[] rows =
            {
                "...DDDD...",
                "..DGGGGD..",
                ".DGWGGGGD.",
                "DGWGGGGGGD",
                "DGGGDDGGGD",
                "DGGGDDGGGD",
                "DGGGGGGGGD",
                ".DGGGGGGD.",
                "..DGGGGD..",
                "...DDDD..."
            };
            coinSprite = BuildPixelSprite("RuntimeCoin", rows, c =>
                c == 'D' ? new Color32(176, 112, 24, 255) :
                c == 'G' ? new Color32(255, 204, 64, 255) :
                c == 'W' ? new Color32(255, 250, 220, 255) : new Color32(0, 0, 0, 0));
            return coinSprite;
        }

        private Sprite GetDropSprite()
        {
            if (dropSprite != null) return dropSprite;
            string[] rows = { ".WW.", "WWWW", "WWWW", ".WW." };
            dropSprite = BuildPixelSprite("RuntimeDrop", rows, c => c == 'W' ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0));
            return dropSprite;
        }

        private static Sprite BuildPixelSprite(string name, string[] rows, Func<char, Color32> palette)
        {
            int h = rows.Length;
            int w = rows[0].Length;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.name = name;
            Color32[] px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                string row = rows[h - 1 - y];
                for (int x = 0; x < w; x++) px[y * w + x] = palette(row[x]);
            }
            tex.SetPixels32(px);
            tex.Apply();
            Sprite s = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            s.name = name;
            return s;
        }

        private static void DestroySprite(Sprite s)
        {
            if (s == null) return;
            if (s.texture != null) Destroy(s.texture);
            Destroy(s);
        }

        private void OnDestroy()
        {
            DestroySprite(coinSprite);
            DestroySprite(dropSprite);
            if (Instance == this) Instance = null;
        }
    }
}
