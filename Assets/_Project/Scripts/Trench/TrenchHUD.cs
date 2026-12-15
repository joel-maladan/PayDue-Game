using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// HUD The Trench (menggantikan bar oksigen): 3 ikon hull, 3 ikon kunci, cooldown sonar & boost,
    /// prompt interaksi, pesan singkat, teks tutorial, dan pop-up saat kunci diambil.
    /// UI dibuat lewat kode (placeholder); sprite final dari Fais bisa diisi di Inspector.
    /// </summary>
    public class TrenchHUD : MonoBehaviour
    {
        public static TrenchHUD Instance { get; private set; }

        [Header("Sprite (opsional, kosong = placeholder)")]
        [SerializeField] private Sprite hullIntactSprite;
        [SerializeField] private Sprite hullBrokenSprite;

        [Header("Warna")]
        [SerializeField] private Color hullIntactColor = new Color(0.36f, 0.93f, 0.88f, 1f);
        [SerializeField] private Color hullBrokenColor = new Color(0.35f, 0.12f, 0.12f, 0.9f);
        [SerializeField] private Color panelColor = new Color(0.06f, 0.11f, 0.13f, 0.88f);

        private Font font;
        private Image[] hullIcons;
        private Image[] hullCracks;
        private Image[] keyIcons;
        private Image sonarFill;
        private Text sonarLabel;
        private Image boostFill;
        private GameObject promptRoot;
        private Text promptText;
        private object promptOwner;
        private GameObject messageRoot;
        private Text messageText;
        private float messageHideAt;
        private GameObject tutorialRoot;
        private Text tutorialText;
        private RectTransform popupRoot;
        private Image popupIcon;
        private Text popupText;
        private Coroutine popupRoutine;
        private int displayedHull = -1;

        private void Awake()
        {
            Instance = this;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            BuildUI();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            TrenchGame game = TrenchGame.Instance;
            if (game != null)
            {
                if (game.Run != null) game.Run.HullChanged -= OnHullChanged;
                game.StateChanged -= RefreshKeys;
                game.KeyPickedUp -= OnKeyPickedUp;
                game.MessageRequested -= OnMessage;
            }
        }

        private void Start()
        {
            TrenchGame game = TrenchGame.Instance;
            if (game == null) return;
            game.Run.HullChanged += OnHullChanged;
            game.StateChanged += RefreshKeys;
            game.KeyPickedUp += OnKeyPickedUp;
            game.MessageRequested += OnMessage;
            SetHull(game.Run.Hull, false);
            RefreshKeys();
        }

        private void Update()
        {
            TrenchGame game = TrenchGame.Instance;
            if (game == null) return;

            float sonarTotal = Mathf.Max(0.01f, game.Config.sonarCooldown);
            float sonarLeft = game.Run.SonarCooldownRemaining(Time.time);
            sonarFill.fillAmount = 1f - sonarLeft / sonarTotal;
            sonarFill.color = sonarLeft <= 0f ? new Color(0.45f, 0.95f, 1f, 1f) : new Color(0.25f, 0.45f, 0.5f, 1f);
            sonarLabel.text = sonarLeft <= 0f ? "Q" : Mathf.CeilToInt(sonarLeft).ToString();

            if (game.Submarine != null)
            {
                float boostTotal = Mathf.Max(0.01f, game.Submarine.BoostCooldownTotal);
                float boostLeft = game.Submarine.BoostCooldownRemaining;
                boostFill.fillAmount = 1f - boostLeft / boostTotal;
                boostFill.color = boostLeft <= 0f ? new Color(1f, 0.82f, 0.4f, 1f) : new Color(0.45f, 0.38f, 0.22f, 1f);
            }

            if (messageRoot.activeSelf && Time.unscaledTime >= messageHideAt) messageRoot.SetActive(false);
        }

        // ─────────────────────── API ───────────────────────

        public void ShowPrompt(object owner, string text)
        {
            promptOwner = owner;
            promptText.text = text;
            if (!promptRoot.activeSelf) promptRoot.SetActive(true);
        }

        public void HidePrompt(object owner)
        {
            if (promptOwner != owner) return;
            promptOwner = null;
            promptRoot.SetActive(false);
        }

        public void ShowMessage(string text, float duration = 2.6f)
        {
            messageText.text = text;
            messageRoot.SetActive(true);
            messageHideAt = Time.unscaledTime + duration;
        }

        /// <summary>Teks tutorial lorong. Null/kosong = sembunyikan.</summary>
        public void SetTutorial(string text)
        {
            bool show = !string.IsNullOrEmpty(text);
            tutorialRoot.SetActive(show);
            if (show) tutorialText.text = text;
        }

        /// <summary>Sembunyikan seluruh HUD (cutscene).</summary>
        public void SetVisible(bool visible)
        {
            Canvas canvas = GetComponent<Canvas>();
            if (canvas != null) canvas.enabled = visible;
        }

        // ─────────────────────── Event ───────────────────────

        private void OnHullChanged(int hull) => SetHull(hull, true);

        private void OnMessage(string text) => ShowMessage(text);

        private void OnKeyPickedUp(TrenchBranch branch)
        {
            RefreshKeys();
            if (popupRoutine != null) StopCoroutine(popupRoutine);
            popupRoutine = StartCoroutine(PopupRoutine(branch));
        }

        private void SetHull(int hull, bool animate)
        {
            for (int i = 0; i < hullIcons.Length; i++)
            {
                bool intact = i < hull;
                hullIcons[i].sprite = intact ? (hullIntactSprite != null ? hullIntactSprite : TrenchShapes.Get(TrenchShapes.Shape.Circle))
                                             : (hullBrokenSprite != null ? hullBrokenSprite : TrenchShapes.Get(TrenchShapes.Shape.Ring));
                hullIcons[i].color = intact ? hullIntactColor : hullBrokenColor;
                hullCracks[i].gameObject.SetActive(!intact && hullBrokenSprite == null);
            }

            if (animate && displayedHull > hull && hull >= 0 && hull < hullIcons.Length)
            {
                StartCoroutine(PunchRoutine(hullIcons[hull].rectTransform));
            }
            displayedHull = hull;
        }

        private void RefreshKeys()
        {
            TrenchGame game = TrenchGame.Instance;
            if (game == null) return;
            for (int i = 0; i < keyIcons.Length; i++)
            {
                TrenchBranch b = (TrenchBranch)i;
                Color c = TrenchShapes.BranchColor(b);
                keyIcons[i].color = game.Run.HasKey(b) ? c : new Color(0.2f, 0.25f, 0.28f, 0.9f);
            }
        }

        private IEnumerator PunchRoutine(RectTransform rt)
        {
            Vector2 basePos = rt.anchoredPosition;
            float t = 0f;
            while (t < 0.35f)
            {
                t += Time.unscaledDeltaTime;
                float k = t / 0.35f;
                rt.localScale = Vector3.one * (1f + Mathf.Sin(k * Mathf.PI) * 0.6f);
                rt.anchoredPosition = basePos + Random.insideUnitCircle * (1f - k) * 6f;
                yield return null;
            }
            rt.localScale = Vector3.one;
            rt.anchoredPosition = basePos;
        }

        private IEnumerator PopupRoutine(TrenchBranch branch)
        {
            popupRoot.gameObject.SetActive(true);
            popupIcon.sprite = TrenchShapes.Get(TrenchShapes.KeyShape(branch));
            popupIcon.color = TrenchShapes.BranchColor(branch);
            TrenchGame game = TrenchGame.Instance;
            int owned = game != null ? game.Run.PermanentKeyCount : 0;
            popupText.text = owned >= TrenchRun.TotalKeys
                ? $"Kunci {TrenchShapes.BranchName(branch)} didapat! ({owned}/{TrenchRun.TotalKeys})\nSemua kunci lengkap, cari Pintu Boss!"
                : $"Kunci {TrenchShapes.BranchName(branch)} didapat! ({owned}/{TrenchRun.TotalKeys})";

            float t = 0f;
            const float dur = 2.2f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float inK = Mathf.Clamp01(t / 0.25f);
                float outK = Mathf.Clamp01((t - (dur - 0.4f)) / 0.4f);
                popupRoot.localScale = Vector3.one * Mathf.Lerp(0.3f, 1f, 1f - (1f - inK) * (1f - inK));
                popupIcon.rectTransform.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(t * 4f) * 8f);
                SetAlpha(popupIcon, 1f - outK);
                SetAlpha(popupText, 1f - outK);
                yield return null;
            }
            popupRoot.gameObject.SetActive(false);
            popupRoutine = null;
        }

        private static void SetAlpha(Graphic g, float a)
        {
            Color c = g.color;
            c.a = a;
            g.color = c;
        }

        // ─────────────────────── Bangun UI ───────────────────────

        private void BuildUI()
        {
            Canvas canvas = gameObject.GetComponent<Canvas>();
            if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;
            CanvasScaler scaler = gameObject.GetComponent<CanvasScaler>();
            if (scaler == null) scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Panel kiri atas: HULL + sonar + boost
            RectTransform hullPanel = Panel("HullPanel", transform, new Vector2(0f, 1f), new Vector2(28f, -24f), new Vector2(330f, 92f), new Vector2(0f, 1f));
            Label("HullLabel", hullPanel, "HULL", 16, new Vector2(14f, -8f), new Vector2(120f, 22f), TextAnchor.UpperLeft, new Vector2(0f, 1f));
            hullIcons = new Image[TrenchRun.TotalKeys];
            hullCracks = new Image[TrenchRun.TotalKeys];
            for (int i = 0; i < hullIcons.Length; i++)
            {
                hullIcons[i] = Icon("Hull" + i, hullPanel, TrenchShapes.Get(TrenchShapes.Shape.Circle), new Vector2(18f + i * 50f, -34f), new Vector2(42f, 42f), new Vector2(0f, 1f));
                // Retakan placeholder: garis miring merah di atas ikon padam.
                hullCracks[i] = Icon("Crack", hullIcons[i].rectTransform, null, Vector2.zero, new Vector2(46f, 6f), new Vector2(0.5f, 0.5f));
                hullCracks[i].rectTransform.anchorMin = hullCracks[i].rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                hullCracks[i].rectTransform.pivot = new Vector2(0.5f, 0.5f);
                hullCracks[i].rectTransform.anchoredPosition = Vector2.zero;
                hullCracks[i].rectTransform.localEulerAngles = new Vector3(0f, 0f, 45f);
                hullCracks[i].color = new Color(1f, 0.3f, 0.25f, 1f);
                hullCracks[i].gameObject.SetActive(false);
            }

            Label("SonarLabelTitle", hullPanel, "SONAR", 13, new Vector2(176f, -8f), new Vector2(70f, 20f), TextAnchor.UpperCenter, new Vector2(0f, 1f));
            Image sonarBg = Icon("SonarBg", hullPanel, TrenchShapes.Get(TrenchShapes.Shape.Circle), new Vector2(190f, -32f), new Vector2(44f, 44f), new Vector2(0f, 1f));
            sonarBg.color = new Color(0.1f, 0.16f, 0.2f, 1f);
            sonarFill = Icon("SonarFill", sonarBg.rectTransform, TrenchShapes.Get(TrenchShapes.Shape.Circle), Vector2.zero, new Vector2(44f, 44f), new Vector2(0f, 1f));
            Stretch(sonarFill.rectTransform);
            sonarFill.type = Image.Type.Filled;
            sonarFill.fillMethod = Image.FillMethod.Radial360;
            sonarFill.fillOrigin = (int)Image.Origin360.Top;
            sonarLabel = Label("SonarKey", sonarBg.rectTransform, "Q", 20, Vector2.zero, new Vector2(44f, 44f), TextAnchor.MiddleCenter, new Vector2(0f, 1f));
            Stretch(sonarLabel.rectTransform);
            sonarLabel.color = new Color(0.05f, 0.1f, 0.12f, 1f);

            Label("BoostLabelTitle", hullPanel, "BOOST", 13, new Vector2(246f, -8f), new Vector2(70f, 20f), TextAnchor.UpperCenter, new Vector2(0f, 1f));
            Image boostBg = Icon("BoostBg", hullPanel, null, new Vector2(252f, -40f), new Vector2(60f, 16f), new Vector2(0f, 1f));
            boostBg.color = new Color(0.1f, 0.16f, 0.2f, 1f);
            boostFill = Icon("BoostFill", boostBg.rectTransform, null, Vector2.zero, new Vector2(60f, 16f), new Vector2(0f, 1f));
            Stretch(boostFill.rectTransform);
            boostFill.sprite = TrenchShapes.Get(TrenchShapes.Shape.Square);
            boostFill.type = Image.Type.Filled;
            boostFill.fillMethod = Image.FillMethod.Horizontal;
            Label("BoostKey", hullPanel, "Shift", 12, new Vector2(252f, -60f), new Vector2(60f, 18f), TextAnchor.UpperCenter, new Vector2(0f, 1f));

            // Panel kanan atas: KUNCI
            RectTransform keyPanel = Panel("KeyPanel", transform, new Vector2(1f, 1f), new Vector2(-28f, -24f), new Vector2(210f, 92f), new Vector2(1f, 1f));
            Label("KeyLabel", keyPanel, "KUNCI", 16, new Vector2(14f, -8f), new Vector2(120f, 22f), TextAnchor.UpperLeft, new Vector2(0f, 1f));
            keyIcons = new Image[TrenchRun.TotalKeys];
            for (int i = 0; i < keyIcons.Length; i++)
            {
                TrenchBranch b = (TrenchBranch)i;
                keyIcons[i] = Icon("Key" + b, keyPanel, TrenchShapes.Get(TrenchShapes.KeyShape(b)), new Vector2(18f + i * 62f, -34f), new Vector2(44f, 44f), new Vector2(0f, 1f));
            }

            // Prompt bawah tengah
            RectTransform prompt = Panel("Prompt", transform, new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(640f, 90f), new Vector2(0.5f, 0f));
            promptRoot = prompt.gameObject;
            promptText = Label("PromptText", prompt, "", 24, Vector2.zero, Vector2.zero, TextAnchor.MiddleCenter, new Vector2(0f, 1f));
            Stretch(promptText.rectTransform);
            promptText.color = new Color(1f, 0.82f, 0.4f, 1f);
            promptRoot.SetActive(false);

            // Pesan singkat atas tengah
            RectTransform msg = Panel("Message", transform, new Vector2(0.5f, 1f), new Vector2(0f, -130f), new Vector2(760f, 100f), new Vector2(0.5f, 1f));
            messageRoot = msg.gameObject;
            messageText = Label("MessageText", msg, "", 24, Vector2.zero, Vector2.zero, TextAnchor.MiddleCenter, new Vector2(0f, 1f));
            Stretch(messageText.rectTransform);
            messageRoot.SetActive(false);

            // Tutorial (bawah, di atas prompt)
            RectTransform tut = Panel("Tutorial", transform, new Vector2(0.5f, 0f), new Vector2(0f, 260f), new Vector2(820f, 84f), new Vector2(0.5f, 0f));
            tut.GetComponent<Image>().color = new Color(0.1f, 0.2f, 0.24f, 0.9f);
            tutorialRoot = tut.gameObject;
            tutorialText = Label("TutorialText", tut, "", 26, Vector2.zero, Vector2.zero, TextAnchor.MiddleCenter, new Vector2(0f, 1f));
            Stretch(tutorialText.rectTransform);
            tutorialRoot.SetActive(false);

            // Pop-up kunci (tengah)
            GameObject popup = new GameObject("KeyPopup", typeof(RectTransform));
            popup.transform.SetParent(transform, false);
            popupRoot = popup.GetComponent<RectTransform>();
            popupRoot.anchorMin = popupRoot.anchorMax = new Vector2(0.5f, 0.6f);
            popupRoot.sizeDelta = new Vector2(600f, 300f);
            popupIcon = Icon("Icon", popupRoot, null, Vector2.zero, new Vector2(150f, 150f), new Vector2(0.5f, 0.5f));
            popupIcon.rectTransform.anchorMin = popupIcon.rectTransform.anchorMax = new Vector2(0.5f, 0.65f);
            popupIcon.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            popupIcon.rectTransform.anchoredPosition = Vector2.zero;
            popupText = Label("Text", popupRoot, "", 30, Vector2.zero, new Vector2(600f, 90f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0f));
            popupText.rectTransform.anchorMin = popupText.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            popupText.rectTransform.anchoredPosition = new Vector2(0f, 10f);
            popupText.color = new Color(1f, 0.92f, 0.6f, 1f);
            popup.AddComponent<Outline>();
            popup.SetActive(false);
        }

        private RectTransform Panel(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Vector2 pivot)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            Image img = go.GetComponent<Image>();
            img.color = panelColor;
            img.raycastTarget = false;
            Outline o = go.AddComponent<Outline>();
            o.effectColor = new Color(0.424f, 0.635f, 0.635f, 1f);
            o.effectDistance = new Vector2(2f, -2f);
            return rt;
        }

        private Image Icon(string name, Transform parent, Sprite sprite, Vector2 pos, Vector2 size, Vector2 pivot)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            Image img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            return img;
        }

        private Text Label(string name, Transform parent, string text, int size, Vector2 pos, Vector2 boxSize, TextAnchor anchor, Vector2 pivot)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = boxSize;
            Text t = go.GetComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.fontStyle = FontStyle.Bold;
            t.alignment = anchor;
            t.color = Color.white;
            t.text = text;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
