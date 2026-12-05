using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Menampilkan isi AquariumManager di UI sebagai ikon ikan per jenis.
    /// Memakai sprite dari FishData yang ada, atau placeholder jika sprite belum tersedia.
    /// </summary>
    public class AquariumUI : MonoBehaviour
    {
        [Header("Referensi UI")]
        [SerializeField] private Transform fishContainer;
        [SerializeField] private AquariumFishItemUI itemPrefab;

        [Header("Database & Placeholder Visual")]
        [Tooltip("Daftar FishData untuk mengambil sprite ikan sesuai idIkan")]
        [SerializeField] private List<FishData> fishDatabase = new List<FishData>();
        [Tooltip("Sprite cadangan jika FishData tidak ditemukan atau icon belum diisi")]
        [SerializeField] private Sprite placeholderSprite;

        private readonly List<AquariumFishItemUI> spawnedItems = new List<AquariumFishItemUI>();
        private readonly Dictionary<string, FishData> fishLookup = new Dictionary<string, FishData>();
        private Sprite runtimeFallbackSprite;

        private void Awake()
        {
            BuildFishLookup();
        }

        private void Start()
        {
            if (AquariumManager.Instance != null)
            {
                AquariumManager.Instance.OnAquariumChanged += RefreshUI;
            }

            RefreshUI();
        }

        private void OnDestroy()
        {
            if (AquariumManager.Instance != null)
            {
                AquariumManager.Instance.OnAquariumChanged -= RefreshUI;
            }

            if (runtimeFallbackSprite != null)
            {
                Destroy(runtimeFallbackSprite.texture);
                Destroy(runtimeFallbackSprite);
            }
        }

        /// <summary>
        /// Memperbarui daftar ikon ikan di UI berdasarkan isi AquariumManager.
        /// </summary>
        public void RefreshUI()
        {
            ClearSpawnedItems();

            if (AquariumManager.Instance == null || fishContainer == null) return;

            IReadOnlyList<FishStack> items = AquariumManager.Instance.Items;
            Sprite fallback = GetPlaceholderSprite();

            for (int i = 0; i < items.Count; i++)
            {
                FishStack stack = items[i];
                if (stack == null || stack.jumlah <= 0) continue;

                AquariumFishItemUI itemUI = CreateItemUI();
                itemUI.Setup(stack.idIkan, stack.jumlah, GetFishData(stack.idIkan), fallback);
                spawnedItems.Add(itemUI);
            }
        }

        private AquariumFishItemUI CreateItemUI()
        {
            if (itemPrefab != null)
            {
                return Instantiate(itemPrefab, fishContainer);
            }

            // Fallback sederhana jika itemPrefab belum dipasang di Inspector
            GameObject root = new GameObject("AquariumFishItem", typeof(RectTransform));
            root.transform.SetParent(fishContainer, false);

            GameObject iconObj = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconObj.transform.SetParent(root.transform, false);
            RectTransform iconRect = iconObj.GetComponent<RectTransform>();
            iconRect.anchorMin = Vector2.zero;
            iconRect.anchorMax = Vector2.one;
            iconRect.offsetMin = new Vector2(8f, 20f);
            iconRect.offsetMax = new Vector2(-8f, -8f);
            Image iconImage = iconObj.GetComponent<Image>();
            iconImage.preserveAspect = true;

            GameObject countObj = new GameObject("Count", typeof(RectTransform), typeof(Text));
            countObj.transform.SetParent(root.transform, false);
            RectTransform countRect = countObj.GetComponent<RectTransform>();
            countRect.anchorMin = new Vector2(0f, 0f);
            countRect.anchorMax = new Vector2(1f, 0f);
            countRect.pivot = new Vector2(0.5f, 0f);
            countRect.sizeDelta = new Vector2(0f, 22f);
            Text countText = countObj.GetComponent<Text>();
            countText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            countText.fontSize = 16;
            countText.alignment = TextAnchor.MiddleCenter;
            countText.color = Color.white;

            AquariumFishItemUI itemUI = root.AddComponent<AquariumFishItemUI>();
            itemUI.InitializeComponents(iconImage, countText);
            return itemUI;
        }

        private void BuildFishLookup()
        {
            fishLookup.Clear();
            for (int i = 0; i < fishDatabase.Count; i++)
            {
                FishData data = fishDatabase[i];
                if (data == null) continue;

                string key = !string.IsNullOrWhiteSpace(data.fishId) ? data.fishId : data.name;
                if (!fishLookup.ContainsKey(key))
                {
                    fishLookup.Add(key, data);
                }
            }
        }

        private FishData GetFishData(string fishType)
        {
            if (string.IsNullOrEmpty(fishType)) return null;
            fishLookup.TryGetValue(fishType, out FishData data);
            return data;
        }

        private Sprite GetPlaceholderSprite()
        {
            if (placeholderSprite != null) return placeholderSprite;

            if (runtimeFallbackSprite == null)
            {
                Texture2D tex = new Texture2D(16, 16, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point
                };
                Color[] pixels = new Color[16 * 16];
                Color fill = new Color(0.55f, 0.85f, 0.95f, 1f);
                for (int i = 0; i < pixels.Length; i++) pixels[i] = fill;
                tex.SetPixels(pixels);
                tex.Apply();

                runtimeFallbackSprite = Sprite.Create(
                    tex,
                    new Rect(0, 0, 16, 16),
                    new Vector2(0.5f, 0.5f),
                    16f
                );
            }

            return runtimeFallbackSprite;
        }

        private void ClearSpawnedItems()
        {
            for (int i = 0; i < spawnedItems.Count; i++)
            {
                if (spawnedItems[i] != null)
                {
                    Destroy(spawnedItems[i].gameObject);
                }
            }
            spawnedItems.Clear();
        }
    }
}
