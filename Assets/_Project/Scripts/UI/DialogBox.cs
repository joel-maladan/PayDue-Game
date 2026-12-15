using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
#endif

namespace PayDue
{
    /// <summary>Satu baris dialog: nama pembicara + isi teks. Diisi di Inspector komponen pemanggil.</summary>
    [Serializable]
    public class DialogLine
    {
        public string speaker = "Acep";
        [TextArea(2, 4)] public string text;

        public DialogLine() { }

        public DialogLine(string speaker, string text)
        {
            this.speaker = speaker;
            this.text = text;
        }
    }

    /// <summary>
    /// Kotak dialog sederhana: nama pembicara + teks + tombol Next dan Skip.
    /// Lanjut dengan Spasi / E / Enter / klik kotak; Skip menutup seluruh dialog.
    /// Selama dialog tampil, <see cref="IsAnyOpen"/> bernilai true sehingga gerak Acep dan harpoon dikunci.
    /// Dibuat otomatis per scene lewat <see cref="Show"/>; tidak perlu dipasang manual.
    /// </summary>
    public class DialogBox : MonoBehaviour
    {
        private static DialogBox sceneInstance;

        /// <summary>True selama ada DialogBox yang sedang menampilkan baris.</summary>
        public static bool IsAnyOpen => sceneInstance != null && sceneInstance.isOpen;

        private readonly List<DialogLine> lines = new List<DialogLine>();
        private int index;
        private bool isOpen;
        private int openedFrame = -1;
        private Action onFinished;

        private GameObject panelObj;
        private Text speakerText;
        private Text bodyText;
        private Text nextLabel;

        /// <summary>
        /// Menampilkan urutan baris dialog. <paramref name="onFinished"/> dipanggil setelah baris terakhir
        /// atau saat Skip ditekan. Jika daftar kosong, onFinished langsung dipanggil.
        /// </summary>
        public static void Show(IList<DialogLine> dialogLines, Action onFinished)
        {
            if (dialogLines == null || dialogLines.Count == 0)
            {
                onFinished?.Invoke();
                return;
            }

            if (sceneInstance == null)
            {
                GameObject go = new GameObject("DialogBox");
                sceneInstance = go.AddComponent<DialogBox>();
            }

            sceneInstance.Open(dialogLines, onFinished);
        }

        private void Awake()
        {
            if (sceneInstance != null && sceneInstance != this)
            {
                Destroy(gameObject);
                return;
            }
            sceneInstance = this;
            BuildUI();
            panelObj.SetActive(false);
        }

        private void OnDestroy()
        {
            if (sceneInstance == this) sceneInstance = null;
        }

        private void Open(IList<DialogLine> dialogLines, Action finished)
        {
            lines.Clear();
            for (int i = 0; i < dialogLines.Count; i++)
            {
                if (dialogLines[i] != null) lines.Add(dialogLines[i]);
            }

            onFinished = finished;
            index = 0;
            isOpen = true;
            openedFrame = Time.frameCount; // Tombol yang membuka dialog tidak ikut melewati baris pertama.
            EnsureEventSystem();
            panelObj.SetActive(true);
            ShowCurrentLine();
        }

        private void Update()
        {
            if (!isOpen || Time.frameCount == openedFrame) return;
            if (WasAdvancePressed()) Next();
        }

        /// <summary>Lanjut ke baris berikutnya, atau tutup jika sudah baris terakhir.</summary>
        public void Next()
        {
            if (!isOpen) return;
            ClearUISelection();
            index++;
            if (index >= lines.Count) Close();
            else ShowCurrentLine();
        }

        /// <summary>Lewati semua baris yang tersisa.</summary>
        public void Skip()
        {
            if (!isOpen) return;
            ClearUISelection();
            Close();
        }

        // Tombol yang baru diklik tetap "terpilih"; tanpa ini Spasi/Enter memicu Submit sekaligus Next (lompat 2 baris).
        private static void ClearUISelection()
        {
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        private void Close()
        {
            isOpen = false;
            panelObj.SetActive(false);
            Action callback = onFinished;
            onFinished = null;
            callback?.Invoke();
        }

        private void ShowCurrentLine()
        {
            DialogLine line = lines[index];
            bool hasSpeaker = !string.IsNullOrWhiteSpace(line.speaker);
            speakerText.gameObject.SetActive(hasSpeaker);
            speakerText.text = hasSpeaker ? line.speaker : string.Empty;
            bodyText.text = line.text;
            nextLabel.text = index >= lines.Count - 1 ? "Tutup" : "Lanjut";
        }

        private static bool WasAdvancePressed()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            return kb != null && (kb.spaceKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame
                || kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame);
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Return);
#else
            return false;
#endif
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;

            GameObject es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
            es.AddComponent<InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }

        // ─────────────────────── UI (placeholder, aset final dari Fais) ───────────────────────
        private void BuildUI()
        {
            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 900; // Di bawah ScreenFader (1000), di atas HUD lain.

            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Color frame = new Color(0.424f, 0.635f, 0.635f, 1f); // #6CA2A2
            Color amber = new Color(1.0f, 0.820f, 0.400f, 1f);   // #FFD166

            // Kotak utama di bawah layar; klik di mana saja pada kotak = Lanjut.
            panelObj = new GameObject("DialogPanel", typeof(RectTransform), typeof(Image), typeof(Button));
            panelObj.transform.SetParent(transform, false);
            RectTransform panelRt = panelObj.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(0.5f, 0f);
            panelRt.anchorMax = new Vector2(0.5f, 0f);
            panelRt.pivot = new Vector2(0.5f, 0f);
            panelRt.anchoredPosition = new Vector2(0f, 40f);
            panelRt.sizeDelta = new Vector2(1200f, 230f);

            Image panelImg = panelObj.GetComponent<Image>();
            panelImg.color = new Color(0.06f, 0.11f, 0.13f, 0.95f);
            Outline outline = panelObj.AddComponent<Outline>();
            outline.effectColor = frame;
            outline.effectDistance = new Vector2(3f, -3f);

            Button panelButton = panelObj.GetComponent<Button>();
            panelButton.transition = Selectable.Transition.None;
            panelButton.onClick.AddListener(Next);

            speakerText = CreateText("Speaker", panelObj.transform, font, 30, FontStyle.Bold, amber, TextAnchor.UpperLeft);
            RectTransform spRt = speakerText.rectTransform;
            spRt.anchorMin = new Vector2(0f, 1f);
            spRt.anchorMax = new Vector2(1f, 1f);
            spRt.pivot = new Vector2(0f, 1f);
            spRt.offsetMin = new Vector2(36f, -62f);
            spRt.offsetMax = new Vector2(-36f, -18f);

            bodyText = CreateText("Body", panelObj.transform, font, 28, FontStyle.Normal, new Color(0.92f, 0.96f, 0.97f, 1f), TextAnchor.UpperLeft);
            RectTransform bodyRt = bodyText.rectTransform;
            bodyRt.anchorMin = Vector2.zero;
            bodyRt.anchorMax = Vector2.one;
            bodyRt.offsetMin = new Vector2(36f, 70f);
            bodyRt.offsetMax = new Vector2(-36f, -68f);
            bodyText.lineSpacing = 1.15f;

            CreateButton("SkipButton", "Skip", panelObj.transform, font, new Vector2(-220f, 18f), new Color(0.18f, 0.27f, 0.31f, 1f), Skip);
            nextLabel = CreateButton("NextButton", "Lanjut", panelObj.transform, font, new Vector2(-30f, 18f), frame, Next);

            Text hint = CreateText("Hint", panelObj.transform, font, 18, FontStyle.Italic, new Color(0.7f, 0.8f, 0.82f, 0.8f), TextAnchor.LowerLeft);
            RectTransform hintRt = hint.rectTransform;
            hintRt.anchorMin = Vector2.zero;
            hintRt.anchorMax = new Vector2(0.6f, 0f);
            hintRt.pivot = new Vector2(0f, 0f);
            hintRt.offsetMin = new Vector2(36f, 20f);
            hintRt.offsetMax = new Vector2(0f, 50f);
            hint.text = "[Spasi] / [E] / klik untuk lanjut";
        }

        private static Text CreateText(string name, Transform parent, Font font, int size, FontStyle style, Color color, TextAnchor anchor)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Text));
            obj.transform.SetParent(parent, false);
            Text t = obj.GetComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = anchor;
            t.raycastTarget = false;
            return t;
        }

        private static Text CreateButton(string name, string label, Transform parent, Font font, Vector2 anchoredPos, Color bg, UnityEngine.Events.UnityAction onClick)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            obj.transform.SetParent(parent, false);
            RectTransform rt = obj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(170f, 52f);
            obj.GetComponent<Image>().color = bg;
            obj.GetComponent<Button>().onClick.AddListener(onClick);

            Text t = CreateText("Label", obj.transform, font, 24, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            RectTransform trt = t.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
            t.text = label;
            return t;
        }
    }
}
