using System.Collections;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Layar ending (happy/sad) setelah boss fight. Membaca hasil dari BossSession:
    /// teks cerita, ringkasan uang terhadap target sewa, tombol Main Lagi (Day 1) dan Keluar.
    /// UI dibangun dari kode supaya scene Ending cukup berisi kamera + komponen ini.
    /// Ilustrasi ending dari tim art nanti tinggal diisi ke field illustrationHappy/Sad.
    /// </summary>
    public class EndingScreen : MonoBehaviour
    {
        private enum EndingKind { Happy, SadShort, SadDefeated }

        [Header("Ilustrasi (opsional, dari tim art)")]
        [SerializeField] private Sprite illustrationHappy;
        [SerializeField] private Sprite illustrationSad;

        [Header("Tempo")]
        [SerializeField] private float charsPerSecond = 55f;
        [SerializeField] private float fadeDuration = 0.6f;

        [Header("Debug (scene Ending dibuka langsung)")]
        [Tooltip("Dipakai hanya jika belum ada hasil boss (scene dibuka langsung di Editor).")]
        [SerializeField] private BossOutcome previewOutcome = BossOutcome.Captured;
        [SerializeField] private int previewMoneyBeforeBoss = 300;

        private static readonly CultureInfo Id = CultureInfo.GetCultureInfo("id-ID");

        private TMP_Text storyText;
        private CanvasGroup titleGroup, storyGroup, summaryGroup, buttonsGroup;
        private bool skipRequested;
        private Button firstButton;

        // ─────────────────────── TEKS ───────────────────────
        private static string Title(EndingKind k)
        {
            switch (k)
            {
                case EndingKind.Happy: return "Sewa Lunas!";
                case EndingKind.SadShort: return "Kurang Sedikit Lagi...";
                default: return "Diusir Juragan";
            }
        }

        private static string Story(EndingKind k)
        {
            switch (k)
            {
                case EndingKind.Happy:
                    return "Pagi itu seisi pasar heboh. Acep pulang dari Dark Abyss membawa ikan langka yang bahkan belum " +
                           "tercatat di buku oseanografinya sendiri. Ikan itu laku dalam hitungan menit.\n\n" +
                           "Acep menghitung uangnya tiga kali, dan hasilnya tetap sama: cukup. Juragan menerima uang sewa " +
                           "sambil melongo. Kontrakan aman, lapak tetap buka, dan untuk pertama kalinya minggu ini Acep " +
                           "bisa tidur tanpa mimpi ditagih.";
                case EndingKind.SadShort:
                    return "Ikan langka itu berhasil dibawa pulang dan langsung laku. Tapi saat uangnya dihitung, " +
                           "jumlahnya masih kurang.\n\n" +
                           "Juragan datang tepat waktu, seperti biasa, dan tidak menerima cicilan, juga seperti biasa. " +
                           "Siang itu Acep mengangkut barang-barangnya keluar dari kontrakan. Dari dermaga ia menatap laut " +
                           "dan berjanji: lain kali, lapaknya harus lebih laris.";
                default:
                    return "Oksigen habis dan Acep terpaksa naik ke permukaan dengan tangan kosong. Penghuni Dark Abyss " +
                           "kembali menghilang ke dalam gelap, membawa harapan terakhir Acep bersamanya.\n\n" +
                           "Uang sewa tidak terkumpul, dan juragan tidak mau menunggu sehari pun. Malam itu Acep tidur " +
                           "di lapaknya sendiri, ditemani bau ikan dan tekad untuk mencoba lagi.";
            }
        }

        private static string Rp(int value) => "Rp" + value.ToString("N0", Id);

        // ─────────────────────── ALUR ───────────────────────
        private void Start()
        {
            Time.timeScale = 1f;

            BossOutcome outcome = BossSession.Outcome;
            int before = BossSession.MoneyBeforeBoss;
            int fish = BossSession.RareFishValue;
            int target = BossSession.RentTarget;

            if (outcome == BossOutcome.None)
            {
                // Scene dibuka langsung: pakai pratinjau.
                outcome = previewOutcome == BossOutcome.None ? BossOutcome.Captured : previewOutcome;
                before = previewMoneyBeforeBoss;
                fish = outcome == BossOutcome.Captured ? 250 : 0;
                target = 500;
            }

            int total = before + fish;
            EndingKind kind = outcome == BossOutcome.OutOfChances
                ? EndingKind.SadDefeated
                : (total >= target ? EndingKind.Happy : EndingKind.SadShort);

            EnsureEventSystem();
            BuildUi(kind, outcome, before, fish, total, target);
            StartCoroutine(Sequence());
            Debug.Log($"[Ending] {kind}: {Rp(before)} + {Rp(fish)} = {Rp(total)} / {Rp(target)}");
        }

        private void Update()
        {
            if ((Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) ||
                (Keyboard.current != null && (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame)))
            {
                skipRequested = true;
            }
        }

        private IEnumerator Sequence()
        {
            yield return Fade(titleGroup, fadeDuration);

            // Cerita: efek mesin ketik, klik/Spasi untuk langsung tampil penuh.
            storyGroup.alpha = 1f;
            skipRequested = false;
            storyText.ForceMeshUpdate();
            int total = storyText.textInfo.characterCount;
            float shown = 0f;
            while (shown < total && !skipRequested)
            {
                shown += charsPerSecond * Time.unscaledDeltaTime;
                storyText.maxVisibleCharacters = Mathf.FloorToInt(shown);
                yield return null;
            }
            storyText.maxVisibleCharacters = int.MaxValue;
            skipRequested = false;

            yield return new WaitForSecondsRealtime(0.3f);
            yield return Fade(summaryGroup, fadeDuration);
            yield return new WaitForSecondsRealtime(0.2f);
            yield return Fade(buttonsGroup, fadeDuration * 0.6f);
            buttonsGroup.interactable = true;
            buttonsGroup.blocksRaycasts = true;
            if (firstButton != null) EventSystem.current?.SetSelectedGameObject(firstButton.gameObject);
        }

        private static IEnumerator Fade(CanvasGroup group, float duration)
        {
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                group.alpha = t / duration;
                yield return null;
            }
            group.alpha = 1f;
        }

        // ─────────────────────── UI ───────────────────────
        private void BuildUi(EndingKind kind, BossOutcome outcome, int before, int fish, int total, int target)
        {
            bool happy = kind == EndingKind.Happy;
            Color top = happy ? new Color(0.10f, 0.32f, 0.40f) : new Color(0.03f, 0.05f, 0.10f);
            Color bottom = happy ? new Color(0.95f, 0.62f, 0.38f) : new Color(0.10f, 0.14f, 0.24f);
            Color accent = happy ? new Color(1f, 0.85f, 0.45f) : new Color(0.95f, 0.52f, 0.48f);
            Color body = new Color(0.92f, 0.95f, 0.97f);

            var canvasGo = new GameObject("EndingCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            RectTransform root = (RectTransform)canvasGo.transform;

            // Latar gradien (fajar untuk happy, malam untuk sad).
            var bg = NewRect("Background", root);
            Stretch(bg);
            var raw = bg.gameObject.AddComponent<RawImage>();
            raw.texture = MakeGradient(top, bottom);

            // Ilustrasi (jika ada) di belakang teks, diredupkan.
            Sprite art = happy ? illustrationHappy : illustrationSad;
            if (art != null)
            {
                var artRect = NewRect("Illustration", root);
                Stretch(artRect);
                var img = artRect.gameObject.AddComponent<Image>();
                img.sprite = art;
                img.preserveAspect = true;
                img.color = new Color(1f, 1f, 1f, 0.35f);
            }

            // Judul.
            titleGroup = NewGroup("Title", root, new Vector2(0f, 270f), new Vector2(1100f, 90f));
            NewText(titleGroup.transform, Title(kind), 64, accent, FontStyles.Bold, TextAlignmentOptions.Center);

            // Cerita.
            storyGroup = NewGroup("Story", root, new Vector2(0f, 95f), new Vector2(900f, 240f));
            storyText = NewText(storyGroup.transform, Story(kind), 24, body, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            storyText.lineSpacing = 8f;
            storyText.maxVisibleCharacters = 0;

            // Ringkasan uang.
            summaryGroup = NewGroup("Summary", root, new Vector2(0f, -135f), new Vector2(520f, 170f));
            var panel = summaryGroup.gameObject.AddComponent<Image>();
            panel.color = new Color(0f, 0f, 0f, 0.35f);
            string fishLine = outcome == BossOutcome.Captured ? "+ " + Rp(fish) : "lolos";
            string verdict = total >= target ? "LUNAS" : "KURANG " + Rp(target - total);
            string summary =
                $"Uang dari Lapak<pos=62%>{Rp(before)}\n" +
                $"Ikan langka Dark Abyss<pos=62%>{fishLine}\n" +
                $"<color=#{ColorUtility.ToHtmlStringRGB(accent)}>Total<pos=62%>{Rp(total)} / {Rp(target)}</color>\n" +
                $"<b><color=#{ColorUtility.ToHtmlStringRGB(accent)}>{verdict}</color></b>";
            var summaryText = NewText(summaryGroup.transform, summary, 24, body, FontStyles.Normal, TextAlignmentOptions.Left);
            summaryText.lineSpacing = 6f;
            var st = (RectTransform)summaryText.transform;
            st.offsetMin = new Vector2(28f, 14f);
            st.offsetMax = new Vector2(-28f, -14f);

            // Tombol.
            buttonsGroup = NewGroup("Buttons", root, new Vector2(0f, -285f), new Vector2(520f, 60f));
            buttonsGroup.interactable = false;
            buttonsGroup.blocksRaycasts = false;
            firstButton = NewButton(buttonsGroup.transform, "Main Lagi", new Vector2(-135f, 0f), accent, GameSessionReset.ResetAndStartDayOne);
            NewButton(buttonsGroup.transform, "Keluar", new Vector2(135f, 0f), new Color(0.75f, 0.8f, 0.85f), GameSessionReset.QuitGame);
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static CanvasGroup NewGroup(string name, RectTransform parent, Vector2 pos, Vector2 size)
        {
            var rt = NewRect(name, parent);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var group = rt.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            return group;
        }

        private static TMP_Text NewText(Transform parent, string text, float size, Color color, FontStyles style, TextAlignmentOptions align)
        {
            var rt = NewRect("Text", parent);
            Stretch(rt);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static Button NewButton(Transform parent, string label, Vector2 pos, Color color, UnityEngine.Events.UnityAction onClick)
        {
            var rt = NewRect("Button_" + label, parent);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(230f, 56f);
            var img = rt.gameObject.AddComponent<Image>();
            // Latar tombol gelap; saat disorot/dipilih hanya sedikit lebih terang supaya label tetap terbaca.
            img.color = Color.white;
            var button = rt.gameObject.AddComponent<Button>();
            var colors = button.colors;
            Color baseColor = new Color(color.r * 0.22f, color.g * 0.22f, color.b * 0.22f, 0.92f);
            colors.normalColor = baseColor;
            colors.highlightedColor = new Color(color.r * 0.38f, color.g * 0.38f, color.b * 0.38f, 1f);
            colors.selectedColor = new Color(color.r * 0.32f, color.g * 0.32f, color.b * 0.32f, 1f);
            colors.pressedColor = new Color(color.r * 0.15f, color.g * 0.15f, color.b * 0.15f, 1f);
            colors.colorMultiplier = 1f;
            button.colors = colors;
            var outline = rt.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(color.r, color.g, color.b, 0.6f);
            outline.effectDistance = new Vector2(2f, -2f);
            button.onClick.AddListener(onClick);
            var text = NewText(rt, label, 26, color, FontStyles.Bold, TextAlignmentOptions.Center);
            text.raycastTarget = false;
            return button;
        }

        private static Texture2D MakeGradient(Color top, Color bottom)
        {
            const int h = 64;
            var tex = new Texture2D(1, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            for (int y = 0; y < h; y++)
            {
                float t = y / (h - 1f);
                tex.SetPixel(0, y, Color.Lerp(bottom, top, Mathf.SmoothStep(0f, 1f, t)));
            }
            tex.Apply();
            return tex;
        }

        /// <summary>EventSystem milik scene Ending (ikut hilang saat scene berganti).</summary>
        private void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            go.transform.SetParent(transform, false);
        }
    }
}
