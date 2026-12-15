using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Cutscene setelah puzzle pintu boss selesai (Spec US-62..68, Tahap 7):
    /// pintu bergetar → mata boss menyala → ledakan (shake + flash) → slow-mo: ikan receh rank C beterbangan,
    /// klik = TryCatchFish (maks 6, jendela 4 detik waktu nyata), ikan masuk Chest → flash putih → scene Pantai.
    /// Time.timeScale selalu dikembalikan ke 1 sebelum pindah scene.
    /// </summary>
    public class TrenchExplosionSequence : MonoBehaviour
    {
        [Header("Referensi")]
        [Tooltip("Visual pintu boss yang bergetar lalu hancur.")]
        [SerializeField] private Transform doorVisual;
        [Tooltip("Mata boss di balik celah pintu (alpha 0 di awal).")]
        [SerializeField] private SpriteRenderer[] bossEyes;
        [Tooltip("Ikan receh: diambil acak dari daftar ini (rank C dengan fishId terisi).")]
        [SerializeField] private List<FishData> bonusFishPool = new List<FishData>();

        [Header("Waktu (detik, waktu nyata)")]
        [SerializeField, Min(0f)] private float doorShakeDuration = 1.4f;
        [SerializeField, Min(0f)] private float eyesGlowDuration = 1.0f;
        [SerializeField, Min(0f)] private float eyesHoldDuration = 0.6f;
        [SerializeField, Min(0f)] private float afterCatchPause = 0.8f;

        [Header("Ikan Receh")]
        [SerializeField] private Vector2 fishSpeedRange = new Vector2(140f, 260f);
        [SerializeField] private float fishSize = 110f;

        [Header("Scene Berikutnya")]
        [SerializeField] private string beachSceneName = "Pantai";

        private bool playing;
        private Canvas catchCanvas;
        private Text counterText;
        private readonly List<RectTransform> flyingFish = new List<RectTransform>();

        /// <summary>Pasang pintu boss & mata boss (ruang boss dibuat saat main, jadi referensinya diisi TrenchGame).</summary>
        public void Bind(Transform door, SpriteRenderer[] eyes)
        {
            doorVisual = door;
            bossEyes = eyes;
        }

        public void Play()
        {
            if (playing) return;
            playing = true;
            StartCoroutine(Sequence());
        }

        private IEnumerator Sequence()
        {
            TrenchGame game = TrenchGame.Instance;
            TrenchConfig cfg = game.Config;
            game.PushInputLock();
            if (TrenchHUD.Instance != null) TrenchHUD.Instance.SetVisible(false);

            // 1) Pintu bergetar
            Vector3 doorBase = doorVisual != null ? doorVisual.localPosition : Vector3.zero;
            float t = 0f;
            while (t < doorShakeDuration + eyesGlowDuration + eyesHoldDuration)
            {
                t += Time.unscaledDeltaTime;
                float intensity = Mathf.Clamp01(t / doorShakeDuration);
                if (doorVisual != null) doorVisual.localPosition = doorBase + (Vector3)(Random.insideUnitCircle * 0.12f * intensity);
                if (Random.value < 0.08f) CameraShake.ShakeCamera(0.15f, 0.05f + 0.08f * intensity);

                // 2) Mata boss menyala setelah getaran mulai
                float eyesK = Mathf.Clamp01((t - doorShakeDuration) / Mathf.Max(0.01f, eyesGlowDuration));
                SetEyes(eyesK);
                yield return null;
            }
            if (doorVisual != null) doorVisual.localPosition = doorBase;

            // 3) Ledakan
            TrenchAudio.Play(TrenchSfx.DoorExplode);
            CameraShake.ShakeCamera(0.8f, 0.6f);
            Vector3 blastPos = doorVisual != null ? doorVisual.position : transform.position;
            SubmarineController.SpawnExplosion(blastPos, 4f, new Color(1f, 0.55f, 0.2f, 1f));
            SubmarineController.SpawnExplosion(blastPos + Vector3.left * 1.5f, 2.5f, new Color(0.9f, 0.3f, 0.2f, 1f));
            SubmarineController.SpawnExplosion(blastPos + Vector3.right * 1.5f, 2.5f, new Color(1f, 0.8f, 0.3f, 1f));
            if (doorVisual != null) doorVisual.gameObject.SetActive(false);
            yield return Flash(0.06f, 0.35f);

            // 4) Slow-mo tangkap ikan receh
            Time.timeScale = cfg.slowMoTimeScale;
            game.Run.OpenCatchWindow(Time.unscaledTime);
            BuildCatchUI(cfg.catchFishMax);
            SpawnFish(cfg.catchFishSpawnCount, blastPos);
            UpdateCounter(game, cfg.catchFishMax);

            while (game.Run.IsCatchWindowOpen(Time.unscaledTime))
            {
                MoveFish();
                yield return null;
            }

            game.Run.CloseCatchWindow();
            Time.timeScale = 1f;
            for (int i = 0; i < flyingFish.Count; i++)
            {
                if (flyingFish[i] != null) flyingFish[i].GetComponent<Button>().interactable = false;
            }

            int caught = game.Run.FishCaught;
            counterText.text = caught > 0 ? $"{caught} ikan masuk Chest!" : "Ikannya lolos semua...";
            yield return new WaitForSecondsRealtime(afterCatchPause);

            // 5) Flash putih → Pantai
            Time.timeScale = 1f;
            if (!ScreenFader.Instance.FadeOutAndLoad(beachSceneName, 0.9f, 1.2f, Color.white))
            {
                Debug.LogError($"[TrenchExplosionSequence] Scene '{beachSceneName}' belum ada di Build Settings.");
                game.PopInputLock();
            }
        }

        private void SetEyes(float k)
        {
            if (bossEyes == null) return;
            for (int i = 0; i < bossEyes.Length; i++)
            {
                if (bossEyes[i] == null) continue;
                Color c = bossEyes[i].color;
                c.a = k * (0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 18f + i));
                bossEyes[i].color = c;
            }
        }

        private static IEnumerator Flash(float inDur, float outDur)
        {
            bool done = false;
            ScreenFader.Instance.FadeOut(inDur, Color.white, () => done = true);
            while (!done) yield return null;
            done = false;
            ScreenFader.Instance.FadeIn(outDur, () => done = true);
            while (!done) yield return null;
        }

        // ─────────────────────── Ikan receh ───────────────────────

        private class FishMotion : MonoBehaviour
        {
            public Vector2 velocity;
            public float spin;
            public string fishId;
            public bool caught;
        }

        private void SpawnFish(int count, Vector3 worldOrigin)
        {
            List<FishData> pool = BuildPool();
            Camera cam = Camera.main;
            RectTransform canvasRt = catchCanvas.GetComponent<RectTransform>();
            Vector2 origin = Vector2.zero;
            if (cam != null)
            {
                Vector2 screen = cam.WorldToScreenPoint(worldOrigin);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, screen, null, out origin);
            }

            for (int i = 0; i < count; i++)
            {
                FishData data = pool.Count > 0 ? pool[Random.Range(0, pool.Count)] : null;
                GameObject go = new GameObject("BonusFish_" + i, typeof(RectTransform), typeof(Image), typeof(Button));
                go.transform.SetParent(catchCanvas.transform, false);
                RectTransform rt = go.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(fishSize, fishSize * 0.7f);
                rt.anchoredPosition = origin + Random.insideUnitCircle * 40f;

                Image img = go.GetComponent<Image>();
                img.sprite = data != null && data.icon != null ? data.icon : TrenchShapes.Get(TrenchShapes.Shape.Circle);
                img.preserveAspect = true;
                img.color = data != null && data.icon != null ? Color.white : new Color(1f, 0.6f, 0.3f, 1f);

                // Menyebar ke atas/samping dari pintu.
                float angle = Mathf.Lerp(20f, 160f, (i + Random.value) / count) * Mathf.Deg2Rad;
                FishMotion motion = go.AddComponent<FishMotion>();
                motion.velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.6f - 0.25f) * Random.Range(fishSpeedRange.x, fishSpeedRange.y);
                motion.spin = Random.Range(-90f, 90f);
                motion.fishId = data != null ? data.fishId : null;

                Button button = go.GetComponent<Button>();
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(() => OnFishClicked(motion));
                flyingFish.Add(rt);
            }
        }

        private void MoveFish()
        {
            RectTransform canvasRt = catchCanvas.GetComponent<RectTransform>();
            Vector2 half = canvasRt.rect.size * 0.5f;
            float dt = Time.unscaledDeltaTime;
            for (int i = 0; i < flyingFish.Count; i++)
            {
                RectTransform rt = flyingFish[i];
                if (rt == null) continue;
                FishMotion m = rt.GetComponent<FishMotion>();
                if (m.caught) continue;

                m.velocity += Vector2.down * 25f * dt; // Sedikit jatuh melengkung.
                Vector2 p = rt.anchoredPosition + m.velocity * dt;
                // Memantul di tepi layar supaya tetap bisa diklik selama jendela terbuka.
                if (Mathf.Abs(p.x) > half.x - 60f) m.velocity.x = -m.velocity.x;
                if (Mathf.Abs(p.y) > half.y - 60f) m.velocity.y = -m.velocity.y;
                rt.anchoredPosition = p;
                rt.localEulerAngles = new Vector3(0f, 0f, rt.localEulerAngles.z + m.spin * dt);
                rt.localScale = new Vector3(m.velocity.x < 0f ? -1f : 1f, 1f, 1f);
            }
        }

        private void OnFishClicked(FishMotion fish)
        {
            TrenchGame game = TrenchGame.Instance;
            if (game == null || fish.caught) return;
            if (!game.Run.TryCatchFish(Time.unscaledTime)) return; // Batas 6 atau jendela tertutup: tidak berpengaruh.

            fish.caught = true;
            TrenchAudio.Play(TrenchSfx.FishCatch);
            if (!string.IsNullOrEmpty(fish.fishId) && PlayerInventoryManager.Instance != null)
            {
                if (!PlayerInventoryManager.Instance.Chest.Add(fish.fishId, 1))
                    Debug.LogWarning("[TrenchExplosionSequence] Chest penuh, ikan bonus tidak tersimpan.");
            }
            StartCoroutine(CatchPop(fish.GetComponent<RectTransform>()));
            UpdateCounter(game, game.Config.catchFishMax);
        }

        private IEnumerator CatchPop(RectTransform rt)
        {
            Image img = rt.GetComponent<Image>();
            Vector2 start = rt.anchoredPosition;
            Vector2 target = counterText.rectTransform.anchoredPosition + new Vector2(0f, -40f);
            float t = 0f;
            while (t < 0.35f && rt != null)
            {
                t += Time.unscaledDeltaTime;
                float k = t / 0.35f;
                rt.anchoredPosition = Vector2.Lerp(start, target, k * k);
                rt.localScale = Vector3.one * Mathf.Lerp(1.3f, 0.3f, k);
                Color c = img.color;
                c.a = 1f - k;
                img.color = c;
                yield return null;
            }
            if (rt != null) rt.gameObject.SetActive(false);
        }

        private void UpdateCounter(TrenchGame game, int max)
        {
            counterText.text = $"Klik ikannya!  {game.Run.FishCaught}/{max}";
        }

        private List<FishData> BuildPool()
        {
            List<FishData> pool = new List<FishData>();
            for (int i = 0; i < bonusFishPool.Count; i++)
            {
                FishData f = bonusFishPool[i];
                if (f != null && f.rank == FishRank.C && !string.IsNullOrEmpty(f.fishId)) pool.Add(f);
            }
            if (pool.Count == 0) Debug.LogWarning("[TrenchExplosionSequence] Tidak ada FishData rank C dengan fishId di bonusFishPool.");
            return pool;
        }

        private void BuildCatchUI(int max)
        {
            if (EventSystem.current == null && FindAnyObjectByType<EventSystem>() == null)
            {
                GameObject es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
                es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
                es.AddComponent<StandaloneInputModule>();
#endif
            }

            GameObject root = new GameObject("CatchCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            catchCanvas = root.GetComponent<Canvas>();
            catchCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            catchCanvas.sortingOrder = 700;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            GameObject counter = new GameObject("Counter", typeof(RectTransform), typeof(Text), typeof(Outline));
            counter.transform.SetParent(root.transform, false);
            RectTransform crt = counter.GetComponent<RectTransform>();
            crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 1f);
            crt.pivot = new Vector2(0.5f, 1f);
            crt.anchoredPosition = new Vector2(0f, -40f);
            crt.sizeDelta = new Vector2(900f, 80f);
            counterText = counter.GetComponent<Text>();
            counterText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            counterText.fontSize = 46;
            counterText.fontStyle = FontStyle.Bold;
            counterText.alignment = TextAnchor.MiddleCenter;
            counterText.color = new Color(1f, 0.85f, 0.4f, 1f);
            counterText.raycastTarget = false;
        }

        private void OnDisable()
        {
            if (playing) Time.timeScale = 1f;
        }

#if UNITY_EDITOR
        public void EditorSetup(Transform door, SpriteRenderer[] eyes, List<FishData> pool)
        {
            doorVisual = door;
            bossEyes = eyes;
            bonusFishPool = pool;
        }
#endif
    }
}
