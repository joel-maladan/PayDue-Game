using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PayDue
{
    /// <summary>
    /// Landmark Spot Kapal Selam di ceruk gelap Tier 3 (~110m):
    /// - Day 1 (Foreshadowing): lampu kuning-amber (#FFD166) berkedip redup; saat didekati menampilkan pesan terkunci.
    /// - Day 2 (Quest Aktif): terkunci sampai total ikan Bag + Chest mencapai target Day 2 (diatur di DayManager).
    ///   Setelah tercapai: beacon terang + ikon "!" di atas kapal; [E]/[Spasi] → dialog → fade → The Trench.
    /// - Day 3+ (mode portal): kapal selam sudah meledak menjadi pusaran. Langsung aktif tanpa target ikan,
    ///   [E]/[Spasi] → fade → arena boss (BossArena_DarkAbyss).
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class SubmarineSpot : MonoBehaviour
    {
        [Header("Pengaturan Hari & Transisi")]
        [Tooltip("Hari minimum agar Kapal Selam bisa dimasuki (default: Day 2)")]
        [SerializeField, Min(1)] private int unlockDay = 2;

        [Tooltip("Hari di mana Kapal Selam baru terbuka setelah target ikan hari itu tercapai (target diatur di DayManager)")]
        [SerializeField, Min(1)] private int fishGateDay = 2;

        [Tooltip("Nama scene Dungeon The Trench untuk Day 2 (kosongkan jika belum dibuat di Build Settings)")]
        [SerializeField] private string trenchSceneName = "TheTrench";

        [Header("Mode Portal (Day 3)")]
        [Tooltip("Mulai hari ini, spot berubah menjadi portal pusaran menuju arena boss (tanpa target ikan).")]
        [SerializeField, Min(1)] private int portalDay = 3;
        [SerializeField] private string bossSceneName = "BossArena_DarkAbyss";
        [SerializeField] private string portalPromptMessage = "PUSARAN BEKAS LEDAKAN!\nTekan [E] atau [Spasi] untuk turun ke Dark Abyss";
        [Tooltip("Visual pusaran (aset Reva/May). Jika kosong, dibuat placeholder cincin berputar.")]
        [SerializeField] private GameObject portalVisual;
        [Tooltip("Sembunyikan sprite kapal selam saat mode portal (kapalnya sudah hancur di The Trench).")]
        [SerializeField] private bool hideSubmarineInPortalMode = true;
        [SerializeField] private Color portalColor = new Color(0.62f, 0.4f, 1f, 1f);

        [Header("Pesan Prompt")]
        [SerializeField] private string lockedPromptMessage = "Bangkai Kapal Selam Tua... Terkunci.\nMungkin ada petunjuk di Lapak besok.";
        [Tooltip("Pesan terkunci pada hari gerbang ikan sebelum target tercapai. {0} = tangkapan, {1} = target")]
        [SerializeField] private string fishGateLockedPromptFormat = "Kapal selam masih terkunci.\nTangkap ikan dulu ({0}/{1})";
        [SerializeField] private string unlockedPromptMessage = "KAPAL SELAM DITEMUKAN!\nTekan [E] atau [Spasi] untuk masuk ke The Trench";

        [Header("Dialog Naik Kapal Selam (hari gerbang ikan)")]
        [Tooltip("Draf sementara — naskah final dari May")]
        [SerializeField] private List<DialogLine> boardingDialog = new List<DialogLine>
        {
            new DialogLine("Acep", "Kapal selam tua yang kemarin... lampunya sekarang menyala terang."),
            new DialogLine("Acep", "Petunjuk di Lapak ternyata benar. Ikan-ikanku aman di tas. Ayo turun ke palung!")
        };

        [Header("Transisi Layar")]
        [SerializeField, Min(0f)] private float fadeOutDuration = 0.8f;
        [SerializeField, Min(0f)] private float fadeInDuration = 0.6f;

        [Header("Ikon Quest \"!\" (muncul saat terbuka di hari gerbang ikan)")]
        [Tooltip("Objek ikon ! (sprite dari Fais). Jika kosong, dibuat placeholder otomatis.")]
        [SerializeField] private GameObject questMarker;
        [Tooltip("Jarak ikon di atas sprite kapal selam (world unit)")]
        [SerializeField] private float questMarkerPadding = 0.5f;
        [SerializeField] private float questMarkerBobAmplitude = 0.15f;
        [SerializeField] private float questMarkerBobSpeed = 3f;

        [Header("Lampu Beacon (#FFD166)")]
        [SerializeField] private Light2D beaconLight;
        private PixelDynamicLight2D pixelBeacon;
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
        private float questMarkerHeight = 1.5f; // Tinggi ikon di atas pivot kapal (world unit).

        private GameObject promptCanvasObj;
        private GameObject promptPanelObj;
        private Text promptText;
        private bool portalMode;
        private Transform[] portalRings;

        /// <summary>Hari ini spot berperan sebagai portal ke arena boss.</summary>
        public bool IsPortalMode => GetCurrentDay() >= portalDay;

        public bool IsUnlocked
        {
            get
            {
                int day = GetCurrentDay();
                if (day < unlockDay) return false;
                if (day == fishGateDay) return GetCaughtFishCount() >= GetFishTarget(day);
                return true;
            }
        }

        private void Awake()
        {
            Collider2D col = GetComponent<Collider2D>();
            if (col != null) col.isTrigger = true;

            pixelBeacon = GetComponentInChildren<PixelDynamicLight2D>();
            if (pixelBeacon) pixelBeacon.color = beaconColor;
            if (beaconLight == null) beaconLight = GetComponentInChildren<Light2D>();
            if (beaconLight != null) beaconLight.color = beaconColor;
        }

        private void Start()
        {
            EnsurePromptUI();
            SetPromptVisible(false);
            EnsureQuestMarker();
            if (IsPortalMode) SetupPortalMode();
        }

        private void OnDestroy()
        {
            if (promptCanvasObj != null) Destroy(promptCanvasObj);
        }

        private void Update()
        {
            bool unlocked = IsUnlocked;
            UpdateBeaconPulse(unlocked);
            UpdateQuestMarker(unlocked);
            UpdatePortalVisual();

            if (!isPlayerInside || isTransitioning) return;

            RefreshPromptText(unlocked);

            if (unlocked && WasInteractPressed())
            {
                EnterTrench();
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!IsPlayer(other)) return;

            isPlayerInside = true;
            if (isTransitioning) return;

            bool unlocked = IsUnlocked;
            RefreshPromptText(unlocked);
            SetPromptVisible(true);

            if (!unlocked)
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
            SetPromptVisible(false);

            if (portalMode)
            {
                LoadSceneWithFade(bossSceneName);
                return;
            }

            if (GetCurrentDay() == fishGateDay)
            {
                DialogBox.Show(boardingDialog, LoadTrenchWithFade);
            }
            else
            {
                LoadTrenchWithFade();
            }
        }

        private void LoadTrenchWithFade() => LoadSceneWithFade(trenchSceneName);

        private void LoadSceneWithFade(string sceneName)
        {
            onEnterTrench?.Invoke();

            // Bag & Chest ikut terbawa otomatis karena PlayerInventoryManager persisten (DontDestroyOnLoad).
            if (!ScreenFader.Instance.FadeOutAndLoad(sceneName, fadeOutDuration, fadeInDuration))
            {
                Debug.Log($"[SubmarineSpot] Scene '{sceneName}' belum terdaftar di Build Settings.");
                isTransitioning = false;
                if (isPlayerInside) SetPromptVisible(true);
            }
        }

        // ─────────────────────── MODE PORTAL (DAY 3) ───────────────────────
        private void SetupPortalMode()
        {
            portalMode = true;
            if (pixelBeacon) pixelBeacon.color = portalColor;
            if (beaconLight != null) beaconLight.color = portalColor;

            if (hideSubmarineInPortalMode)
            {
                SpriteRenderer[] renderers = GetComponentsInChildren<SpriteRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (questMarker != null && renderers[i].transform.IsChildOf(questMarker.transform)) continue;
                    renderers[i].enabled = false;
                }
            }

            if (portalVisual == null) portalVisual = CreatePlaceholderVortex();
            portalVisual.SetActive(true);
        }

        private void UpdatePortalVisual()
        {
            if (!portalMode || portalVisual == null) return;
            portalVisual.transform.position = transform.position;
            if (portalRings == null) return;
            for (int i = 0; i < portalRings.Length; i++)
            {
                float dir = i % 2 == 0 ? 1f : -1f;
                portalRings[i].Rotate(0f, 0f, dir * (90f + i * 60f) * Time.deltaTime);
                float pulse = 1f + 0.06f * Mathf.Sin(Time.time * 3f + i);
                float baseScale = 2.6f - i * 0.6f;
                portalRings[i].localScale = new Vector3(baseScale * pulse, baseScale * 0.75f * pulse, 1f);
            }
        }

        /// <summary>Pusaran sementara: beberapa cincin elips berputar berlawanan + inti gelap (diganti aset final).</summary>
        private GameObject CreatePlaceholderVortex()
        {
            GameObject root = new GameObject("SubmarinePortal_Placeholder");
            root.transform.position = transform.position;
            Shader unlit = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            Material mat = unlit != null ? new Material(unlit) : null;

            SpriteRenderer subRenderer = GetComponentInChildren<SpriteRenderer>(true);
            int layer = subRenderer != null ? subRenderer.sortingLayerID : SortingLayer.NameToID("Props");
            int order = subRenderer != null ? subRenderer.sortingOrder : 0;

            GameObject core = new GameObject("Core", typeof(SpriteRenderer));
            core.transform.SetParent(root.transform, false);
            core.transform.localScale = new Vector3(1.4f, 1.05f, 1f);
            SpriteRenderer coreSr = core.GetComponent<SpriteRenderer>();
            coreSr.sprite = TrenchShapes.Get(TrenchShapes.Shape.Circle);
            coreSr.color = new Color(0.04f, 0.02f, 0.08f, 1f);
            coreSr.sortingLayerID = layer;
            coreSr.sortingOrder = order;
            if (mat != null) coreSr.sharedMaterial = mat;

            portalRings = new Transform[3];
            for (int i = 0; i < portalRings.Length; i++)
            {
                GameObject ring = new GameObject("Ring" + i, typeof(SpriteRenderer));
                ring.transform.SetParent(root.transform, false);
                SpriteRenderer sr = ring.GetComponent<SpriteRenderer>();
                sr.sprite = TrenchShapes.Get(TrenchShapes.Shape.Ring);
                Color c = Color.Lerp(portalColor, Color.white, i * 0.25f);
                c.a = 0.85f - i * 0.15f;
                sr.color = c;
                sr.sortingLayerID = layer;
                sr.sortingOrder = order + 1 + i;
                if (mat != null) sr.sharedMaterial = mat;
                portalRings[i] = ring.transform;
            }
            return root;
        }

        private int GetCurrentDay()
        {
            return DayManager.Instance != null ? DayManager.Instance.CurrentDay : 1;
        }

        private static int GetFishTarget(int day)
        {
            if (DayManager.Instance != null && DayManager.Instance.TryGetCatchTarget(day, out int target)) return target;
            return 1;
        }

        private static int GetCaughtFishCount()
        {
            return PlayerInventoryManager.Instance != null ? PlayerInventoryManager.Instance.TotalFishCount : 0;
        }

        // ─────────────────────── IKON QUEST "!" ───────────────────────
        private void EnsureQuestMarker()
        {
            if (questMarker == null) questMarker = CreatePlaceholderQuestMarker();

            // Tinggi ikon: tepat di atas sprite kapal selam. Disimpan relatif terhadap pivot kapal karena
            // peta prosedural bisa memindahkan kapal setelah Start (posisi berbeda per hari).
            float topY = transform.position.y + 1f;
            bool found = false;
            SpriteRenderer[] renderers = GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer sr = renderers[i];
                if (sr == null || sr.sprite == null || sr.transform.IsChildOf(questMarker.transform)) continue;
                topY = found ? Mathf.Max(topY, sr.bounds.max.y) : sr.bounds.max.y;
                found = true;
            }

            questMarkerHeight = topY + questMarkerPadding - transform.position.y;
            questMarker.SetActive(false);
        }

        private void UpdateQuestMarker(bool unlocked)
        {
            if (questMarker == null) return;

            bool show = unlocked && GetCurrentDay() == fishGateDay && !isTransitioning;
            if (questMarker.activeSelf != show) questMarker.SetActive(show);
            if (!show) return;

            float bob = Mathf.Sin(Time.time * questMarkerBobSpeed) * questMarkerBobAmplitude;
            questMarker.transform.SetPositionAndRotation(transform.position + Vector3.up * (questMarkerHeight + bob), Quaternion.identity);
        }

        /// <summary>Ikon "!" sementara dari dua kotak sprite amber (diganti aset Fais).</summary>
        private GameObject CreatePlaceholderQuestMarker()
        {
            // Tidak di-parent ke kapal selam agar tidak ikut skala/rotasi prefab; dihancurkan bersama scene.
            GameObject root = new GameObject("SubmarineQuestMarker_Placeholder");

            Sprite white = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), Vector2.one * 0.5f, 4f);
            Shader unlit = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            Material mat = unlit != null ? new Material(unlit) : null;

            CreateMarkerPart(root.transform, "Bar", white, mat, new Vector3(0f, 0.22f, 0f), new Vector3(0.18f, 0.5f, 1f));
            CreateMarkerPart(root.transform, "Dot", white, mat, new Vector3(0f, -0.2f, 0f), new Vector3(0.18f, 0.18f, 1f));
            return root;
        }

        private void CreateMarkerPart(Transform parent, string partName, Sprite sprite, Material mat, Vector3 localPos, Vector3 scale)
        {
            GameObject part = new GameObject(partName, typeof(SpriteRenderer));
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localScale = scale;
            SpriteRenderer sr = part.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = beaconColor;
            // Layer "Default" ada paling belakang di proyek ini (di bawah Background), jadi pakai layer depan.
            int fgLayer = SortingLayer.NameToID("ForegroundVFX");
            if (SortingLayer.IsValid(fgLayer))
            {
                sr.sortingLayerID = fgLayer;
            }
            else
            {
                SpriteRenderer subRenderer = GetComponentInChildren<SpriteRenderer>();
                if (subRenderer != null) sr.sortingLayerID = subRenderer.sortingLayerID;
            }
            sr.sortingOrder = 500;
            if (mat != null) sr.sharedMaterial = mat;
        }

        // ─────────────────────── BEACON & PROMPT ───────────────────────
        private void UpdateBeaconPulse(bool unlocked)
        {
            if (!beaconLight && !pixelBeacon) return;

            float speed = unlocked ? 3.8f : 1.7f;
            float pulse = 0.5f + (0.5f * Mathf.Sin(Time.time * speed));
            float intensity = unlocked
                ? Mathf.Lerp(unlockedMinIntensity, unlockedMaxIntensity, pulse)
                : Mathf.Lerp(lockedMinIntensity, lockedMaxIntensity, pulse);
            if (pixelBeacon) pixelBeacon.intensity = intensity;
            if (beaconLight) beaconLight.intensity = intensity;
        }

        private void RefreshPromptText(bool unlocked)
        {
            if (promptText == null) return;

            int day = GetCurrentDay();
            if (portalMode)
                promptText.text = portalPromptMessage;
            else if (unlocked)
                promptText.text = unlockedPromptMessage;
            else if (day == fishGateDay)
                promptText.text = string.Format(fishGateLockedPromptFormat, GetCaughtFishCount(), GetFishTarget(day));
            else
                promptText.text = lockedPromptMessage;

            promptText.color = portalMode ? portalColor : unlocked ? beaconColor : new Color(0.84f, 0.93f, 0.94f, 1f);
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
