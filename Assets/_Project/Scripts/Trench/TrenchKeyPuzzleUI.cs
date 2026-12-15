using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
#endif

namespace PayDue
{
    /// <summary>
    /// Panel puzzle pintu boss (Spec US-56..61): 3 kunci di bawah, 3 slot bersiluet di pintu.
    /// Seret kunci ke slot berbentuk sama. Salah = memantul kembali + "tok"; benar = terkunci + "klik".
    /// Tidak bisa gagal, tanpa waktu, bisa ditutup (Esc / X) selama belum selesai. Progres slot disimpan di TrenchRun.
    /// UI dibuat lewat kode (placeholder; panel final dari Fais).
    /// </summary>
    public class TrenchKeyPuzzleUI : MonoBehaviour
    {
        [Tooltip("Urutan kunci di baris bawah (sengaja diacak terhadap urutan slot).")]
        [SerializeField] private TrenchBranch[] keyOrder = { TrenchBranch.Gabungan, TrenchBranch.Arus, TrenchBranch.Ranjau };
        [SerializeField, Min(0f)] private float solvedCloseDelay = 0.8f;

        private bool built;
        private bool isOpen;
        private bool solving;
        private GameObject root;
        private RectTransform dragArea;
        private readonly TrenchKeySlot[] slots = new TrenchKeySlot[TrenchRun.TotalKeys];
        private readonly TrenchKeyDraggable[] keys = new TrenchKeyDraggable[TrenchRun.TotalKeys];
        private Text hintText;

        public bool IsOpen => isOpen;

        public void Open()
        {
            if (isOpen) return;
            TrenchGame game = TrenchGame.Instance;
            if (game == null || !game.Run.CanOpenBossDoor || game.Run.IsPuzzleSolved) return;

            EnsureEventSystem();
            if (!built) Build();
            root.SetActive(true);

            // Kembalikan kunci yang belum terpasang ke tempatnya; yang sudah benar tetap di slot.
            for (int i = 0; i < keys.Length; i++)
            {
                TrenchKeyDraggable key = keys[i];
                if (key == null) continue;
                if (game.Run.IsSlotFilled(key.Branch) && !key.IsPlaced) PlaceKey(key, slots[(int)key.Branch], false);
                else if (!key.IsPlaced) key.ReturnHome(false);
            }

            isOpen = true;
            game.PushInputLock();
            if (TrenchHUD.Instance != null) TrenchHUD.Instance.SetVisible(false);
        }

        public void Close()
        {
            if (!isOpen || solving) return;
            root.SetActive(false);
            isOpen = false;
            if (TrenchGame.Instance != null) TrenchGame.Instance.PopInputLock();
            if (TrenchHUD.Instance != null) TrenchHUD.Instance.SetVisible(true);
        }

        private void Update()
        {
            if (!isOpen || solving) return;
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Close();
#else
            if (Input.GetKeyDown(KeyCode.Escape)) Close();
#endif
        }

        /// <summary>Dipanggil slot saat kunci dilepas di atasnya.</summary>
        public void TryPlace(TrenchKeyDraggable key, TrenchKeySlot slot)
        {
            TrenchGame game = TrenchGame.Instance;
            if (game == null || solving) return;

            TrenchKeyPlacement result = game.Run.TryPlaceKey(key.Branch, slot.Branch);
            if (result == TrenchKeyPlacement.Correct)
            {
                PlaceKey(key, slot, true);
                TrenchAudio.Play(TrenchSfx.PuzzleClick);
                if (game.Run.IsPuzzleSolved) StartCoroutine(SolvedRoutine());
            }
            else
            {
                key.ReturnHome(true);
                StartCoroutine(ShakeRoutine(slot.GetComponent<RectTransform>()));
                hintText.text = "Bentuknya tidak cocok. Coba slot lain.";
            }
        }

        private void PlaceKey(TrenchKeyDraggable key, TrenchKeySlot slot, bool animate)
        {
            key.PlaceInto(slot.GetComponent<RectTransform>(), animate);
            slot.SetFilled(TrenchShapes.BranchColor(slot.Branch));
        }

        private IEnumerator SolvedRoutine()
        {
            solving = true;
            hintText.text = "Klik! Ketiga kunci terpasang...";
            yield return new WaitForSecondsRealtime(solvedCloseDelay);

            root.SetActive(false);
            isOpen = false;
            solving = false;
            TrenchGame game = TrenchGame.Instance;
            if (game != null)
            {
                game.PopInputLock();
                game.OnPuzzleSolved();
            }
        }

        private static IEnumerator ShakeRoutine(RectTransform rt)
        {
            Vector2 basePos = rt.anchoredPosition;
            float t = 0f;
            while (t < 0.25f)
            {
                t += Time.unscaledDeltaTime;
                rt.anchoredPosition = basePos + new Vector2(Mathf.Sin(t * 70f) * 8f * (1f - t / 0.25f), 0f);
                yield return null;
            }
            rt.anchoredPosition = basePos;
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

        // ─────────────────────── Bangun UI ───────────────────────

        private void Build()
        {
            built = true;
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            root = new GameObject("KeyPuzzleCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 800;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Latar gelap layar penuh (juga menahan klik ke dunia).
            Image dim = NewImage("Dim", root.transform, null, new Color(0f, 0f, 0f, 0.72f));
            Stretch(dim.rectTransform);

            // Panel utama
            Image panel = NewImage("Panel", root.transform, null, new Color(0.07f, 0.12f, 0.15f, 0.97f));
            RectTransform panelRt = panel.rectTransform;
            panelRt.anchorMin = panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.sizeDelta = new Vector2(1100f, 800f);
            Outline o = panel.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0.424f, 0.635f, 0.635f, 1f);
            o.effectDistance = new Vector2(3f, -3f);
            dragArea = panelRt;

            Text title = NewText("Title", panelRt, font, "PINTU BOSS", 40, new Color(1f, 0.82f, 0.4f, 1f));
            Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(900f, 60f));

            hintText = NewText("Hint", panelRt, font, "Seret setiap kunci ke slot yang bentuknya sama.", 24, new Color(0.85f, 0.93f, 0.95f, 1f));
            Place(hintText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -105f), new Vector2(900f, 40f));

            // Daun pintu dengan 3 slot bersiluet
            Image door = NewImage("Door", panelRt, null, new Color(0.16f, 0.2f, 0.22f, 1f));
            Place(door.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -320f), new Vector2(820f, 300f));
            for (int i = 0; i < slots.Length; i++)
            {
                TrenchBranch b = (TrenchBranch)i;
                Image frame = NewImage("SlotFrame_" + b, door.rectTransform, TrenchShapes.Get(TrenchShapes.Shape.Square), new Color(0.05f, 0.07f, 0.08f, 1f));
                Place(frame.rectTransform, new Vector2(0.5f, 0.5f), new Vector2((i - 1) * 250f, 0f), new Vector2(190f, 190f));

                Image silhouette = NewImage("Silhouette", frame.rectTransform, TrenchShapes.Get(TrenchShapes.KeyShape(b)), new Color(0.32f, 0.36f, 0.38f, 1f));
                Place(silhouette.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(140f, 140f));
                silhouette.raycastTarget = true;

                TrenchKeySlot slot = silhouette.gameObject.AddComponent<TrenchKeySlot>();
                slot.Init(b, this, silhouette);
                slots[i] = slot;
            }

            // Baris kunci di bawah
            Image tray = NewImage("KeyTray", panelRt, null, new Color(0.1f, 0.15f, 0.17f, 1f));
            Place(tray.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(820f, 190f));
            for (int i = 0; i < keyOrder.Length && i < keys.Length; i++)
            {
                TrenchBranch b = keyOrder[i];
                GameObject keyObj = new GameObject("Key_" + b, typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
                keyObj.transform.SetParent(tray.rectTransform, false);
                RectTransform rt = keyObj.GetComponent<RectTransform>();
                Place(rt, new Vector2(0.5f, 0.5f), new Vector2((i - 1) * 250f, 0f), new Vector2(130f, 130f));
                Image img = keyObj.GetComponent<Image>();
                img.sprite = TrenchShapes.Get(TrenchShapes.KeyShape(b));
                img.color = TrenchShapes.BranchColor(b);

                Text label = NewText("Label", rt, font, TrenchShapes.BranchName(b), 20, Color.white);
                Place(label.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, -22f), new Vector2(200f, 30f));
                label.raycastTarget = false;

                TrenchKeyDraggable key = keyObj.AddComponent<TrenchKeyDraggable>();
                key.Init(b, dragArea);
                keys[i] = key;
            }

            // Tombol tutup (X)
            GameObject closeObj = new GameObject("CloseButton", typeof(RectTransform), typeof(Image), typeof(Button));
            closeObj.transform.SetParent(panelRt, false);
            RectTransform closeRt = closeObj.GetComponent<RectTransform>();
            closeRt.anchorMin = closeRt.anchorMax = new Vector2(1f, 1f);
            closeRt.pivot = new Vector2(1f, 1f);
            closeRt.anchoredPosition = new Vector2(-20f, -20f);
            closeRt.sizeDelta = new Vector2(64f, 64f);
            closeObj.GetComponent<Image>().color = new Color(0.45f, 0.18f, 0.18f, 1f);
            closeObj.GetComponent<Button>().onClick.AddListener(Close);
            Text x = NewText("X", closeRt, font, "X", 34, Color.white);
            Stretch(x.rectTransform);

            Text escHint = NewText("EscHint", panelRt, font, "[Esc] tutup", 18, new Color(0.7f, 0.78f, 0.8f, 0.8f));
            Place(escHint.rectTransform, new Vector2(1f, 1f), new Vector2(-120f, -95f), new Vector2(200f, 30f));

            root.SetActive(false);
        }

        private static Image NewImage(string name, Transform parent, Sprite sprite, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = sprite == null; // Panel menahan klik; ikon bentuk tidak.
            return img;
        }

        private static Text NewText(string name, Transform parent, Font font, string text, int size, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            Text t = go.GetComponent<Text>();
            t.font = font;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = color;
            t.raycastTarget = false;
            return t;
        }

        private static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
