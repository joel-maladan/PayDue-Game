using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Menangani tampilan Inventory Bar (Hotbar) ala Minecraft di bawah layar.
    /// Secara otomatis mensinkronkan data dari InventorySystem ke kumpulan slot UI.
    /// Jika prefab atau slot belum di-assign di Inspector, script ini bisa membuat UI dasar secara otomatis!
    /// </summary>
    public class InventoryBarUI : MonoBehaviour
    {
        [Header("Referensi Slot UI")]
        [Tooltip("Transform parent penampung slot (disarankan HorizontalLayoutGroup)")]
        [SerializeField] private Transform slotsContainer;

        [Tooltip("Prefab untuk 1 slot InventorySlotUI. Jika kosong, script akan membuat UI sederhana otomatis.")]
        [SerializeField] private GameObject slotPrefab;

        [Header("Teks Notifikasi (Opsional)")]
        [Tooltip("Teks notifikasi saat mendapat ikan atau saat tas penuh")]
        [SerializeField] private Text notificationText;

        [Header("Suara / Efek (Opsional)")]
        [SerializeField] private AudioClip catchSound;
        [SerializeField] private AudioClip fullSound;

        private readonly List<InventorySlotUI> slotUIList = new List<InventorySlotUI>();
        private AudioSource audioSource;
        private Coroutine notificationCoroutine;

        private void Awake()
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
            }
        }

        private void Start()
        {
            SetupSlotContainers();
            RegisterEvents();
            RefreshAllSlots();
        }

        private void OnDestroy()
        {
            UnregisterEvents();
        }

        private void RegisterEvents()
        {
            if (InventorySystem.Instance != null)
            {
                InventorySystem.Instance.OnInventoryChanged += RefreshAllSlots;
                InventorySystem.Instance.OnSelectedSlotChanged += OnSelectedSlotChanged;
                InventorySystem.Instance.OnFishAdded += OnFishAdded;
                InventorySystem.Instance.OnInventoryFull += OnInventoryFull;
            }

            if (PlayerInventoryManager.Instance != null)
            {
                PlayerInventoryManager.Instance.OnBagFull += OnBagFull;
            }
        }

        private void UnregisterEvents()
        {
            if (InventorySystem.Instance != null)
            {
                InventorySystem.Instance.OnInventoryChanged -= RefreshAllSlots;
                InventorySystem.Instance.OnSelectedSlotChanged -= OnSelectedSlotChanged;
                InventorySystem.Instance.OnFishAdded -= OnFishAdded;
                InventorySystem.Instance.OnInventoryFull -= OnInventoryFull;
            }

            if (PlayerInventoryManager.Instance != null)
            {
                PlayerInventoryManager.Instance.OnBagFull -= OnBagFull;
            }
        }

        private void SetupSlotContainers()
        {
            // Pastikan Canvas tidak terskala 0
            Canvas canvas = GetComponentInParent<Canvas>() ?? FindAnyObjectByType<Canvas>();
            if (canvas != null && canvas.transform.localScale.sqrMagnitude < 0.001f)
            {
                canvas.transform.localScale = Vector3.one;
            }

            // Jika container belum di-assign atau menempel langsung di Canvas, buat panel khusus Hotbar
            if (slotsContainer == null || slotsContainer == transform || slotsContainer == (canvas != null ? canvas.transform : null))
            {
                Transform parentTransform = canvas != null ? canvas.transform : transform;
                Transform found = parentTransform.Find("Hotbar_Container");
                if (found != null)
                {
                    slotsContainer = found;
                }
                else
                {
                    GameObject hotbarObj = new GameObject("Hotbar_Container", typeof(RectTransform));
                    hotbarObj.transform.SetParent(parentTransform, false);
                    RectTransform rt = hotbarObj.GetComponent<RectTransform>();
                    rt.anchorMin = new Vector2(0.5f, 0f);
                    rt.anchorMax = new Vector2(0.5f, 0f);
                    rt.pivot = new Vector2(0.5f, 0f);
                    rt.anchoredPosition = new Vector2(0f, 25f); // 25px dari bawah layar
                    rt.sizeDelta = new Vector2(620f, 65f);
                    slotsContainer = hotbarObj.transform;
                }
            }

            // Cari komponen InventorySlotUI yang mungkin sudah ditaruh manual
            InventorySlotUI[] existing = slotsContainer.GetComponentsInChildren<InventorySlotUI>();
            if (existing != null && existing.Length > 0)
            {
                slotUIList.AddRange(existing);
                return;
            }

            int count = InventorySystem.Instance != null ? InventorySystem.Instance.SlotCount : 9;

            // Jika prefab sudah ada, instantiate prefab tersebut
            if (slotPrefab != null)
            {
                for (int i = 0; i < count; i++)
                {
                    GameObject obj = Instantiate(slotPrefab, slotsContainer);
                    obj.name = $"Slot_{i + 1}";
                    InventorySlotUI slotUI = obj.GetComponent<InventorySlotUI>();
                    if (slotUI != null) slotUIList.Add(slotUI);
                }
            }
            else
            {
                // Auto-generate UI slot jika prefab belum dibuat
                CreateDefaultSlots(count);
            }

            // Setup teks notifikasi otomatis jika belum ada
            SetupNotificationTextIfMissing(canvas);
        }

        private void SetupNotificationTextIfMissing(Canvas canvas)
        {
            if (notificationText != null) return;

            Transform parent = canvas != null ? canvas.transform : transform;
            Transform found = parent.Find("Inventory_NotificationText");
            if (found != null)
            {
                notificationText = found.GetComponent<Text>();
                return;
            }

            GameObject notifObj = new GameObject("Inventory_NotificationText", typeof(RectTransform), typeof(Text));
            notifObj.transform.SetParent(parent, false);

            RectTransform rt = notifObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 140f); // Tepat di atas bar oksigen
            rt.sizeDelta = new Vector2(600f, 30f);

            notificationText = notifObj.GetComponent<Text>();
            notificationText.alignment = TextAnchor.MiddleCenter;
            notificationText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            notificationText.fontSize = 18;
            notificationText.fontStyle = FontStyle.Bold;
            notificationText.color = Color.yellow;
            notificationText.gameObject.SetActive(false);
        }

        /// <summary>
        /// Membuat slot visual otomatis jika belum ada prefab yang di-assign.
        /// </summary>
        private void CreateDefaultSlots(int count)
        {
            // Pastikan ada layout group
            HorizontalLayoutGroup layout = slotsContainer.GetComponent<HorizontalLayoutGroup>();
            if (layout == null)
            {
                layout = slotsContainer.gameObject.AddComponent<HorizontalLayoutGroup>();
                layout.spacing = 8f;
                layout.childAlignment = TextAnchor.MiddleCenter;
                layout.childControlWidth = false;
                layout.childControlHeight = false;
            }

            for (int i = 0; i < count; i++)
            {
                int slotIndex = i;

                // Root Slot
                GameObject slotObj = new GameObject($"Slot_{i + 1}", typeof(RectTransform), typeof(Image), typeof(Button));
                slotObj.transform.SetParent(slotsContainer, false);
                RectTransform rt = slotObj.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(60f, 60f);

                Image bgImage = slotObj.GetComponent<Image>();
                bgImage.color = new Color(0.18f, 0.18f, 0.18f, 0.85f); // Warna abu-abu gelap Minecraft

                Button btn = slotObj.GetComponent<Button>();
                btn.targetGraphic = bgImage;
                btn.onClick.AddListener(() => OnSlotClicked(slotIndex));

                // Icon Image
                GameObject iconObj = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconObj.transform.SetParent(slotObj.transform, false);
                RectTransform iconRt = iconObj.GetComponent<RectTransform>();
                iconRt.anchorMin = Vector2.zero;
                iconRt.anchorMax = Vector2.one;
                iconRt.offsetMin = new Vector2(6f, 6f);
                iconRt.offsetMax = new Vector2(-6f, -6f);

                Image iconImg = iconObj.GetComponent<Image>();
                iconImg.preserveAspect = true;
                iconImg.enabled = false;

                // Selection Border (Garis seleksi aktif)
                GameObject borderObj = new GameObject("SelectionBorder", typeof(RectTransform), typeof(Outline));
                borderObj.transform.SetParent(slotObj.transform, false);
                RectTransform borderRt = borderObj.GetComponent<RectTransform>();
                borderRt.anchorMin = Vector2.zero;
                borderRt.anchorMax = Vector2.one;
                borderRt.offsetMin = Vector2.zero;
                borderRt.offsetMax = Vector2.zero;

                Outline outline = borderObj.GetComponent<Outline>();
                outline.effectColor = Color.white;
                outline.effectDistance = new Vector2(3f, -3f);
                borderObj.SetActive(false);

                // Rank Badge Text
                GameObject rankObj = new GameObject("RankText", typeof(RectTransform), typeof(Text));
                rankObj.transform.SetParent(slotObj.transform, false);
                RectTransform rankRt = rankObj.GetComponent<RectTransform>();
                rankRt.anchorMin = new Vector2(0f, 1f);
                rankRt.anchorMax = new Vector2(0f, 1f);
                rankRt.pivot = new Vector2(0f, 1f);
                rankRt.sizeDelta = new Vector2(25f, 20f);
                rankRt.anchoredPosition = new Vector2(4f, -2f);

                Text rankText = rankObj.GetComponent<Text>();
                rankText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
                rankText.fontSize = 14;
                rankText.fontStyle = FontStyle.Bold;
                rankText.alignment = TextAnchor.UpperLeft;
                rankText.text = "";

                // Pasang script InventorySlotUI
                InventorySlotUI slotUI = slotObj.AddComponent<InventorySlotUI>();
                // Set fields via reflection/internal setup
                var type = typeof(InventorySlotUI);
                type.GetField("iconImage", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(slotUI, iconImg);
                type.GetField("selectionBorder", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(slotUI, borderObj);
                type.GetField("slotBackground", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(slotUI, bgImage);
                type.GetField("rankText", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(slotUI, rankText);

                slotUIList.Add(slotUI);
            }
        }

        private void OnSlotClicked(int index)
        {
            if (InventorySystem.Instance == null) return;

            // Jika klik slot yang berbeda dari yang terpilih, pilih slot tersebut
            if (InventorySystem.Instance.SelectedSlotIndex != index)
            {
                InventorySystem.Instance.SelectSlot(index);
            }
        }

        public void RefreshAllSlots()
        {
            if (InventorySystem.Instance == null) return;

            int selected = InventorySystem.Instance.SelectedSlotIndex;
            var slots = InventorySystem.Instance.Slots;

            for (int i = 0; i < slotUIList.Count; i++)
            {
                FishData fish = i < slots.Count ? slots[i] : null;
                bool isSelected = (i == selected);
                slotUIList[i].UpdateSlotVisual(fish, isSelected);
            }
        }

        private void OnSelectedSlotChanged(int newIndex)
        {
            RefreshAllSlots();
        }

        private void OnFishAdded(FishData fish)
        {
            ShowNotification($"+ {fish.fishName} [Rank {fish.rank}]", fish.GetRankColor());
            if (catchSound != null && audioSource != null)
            {
                audioSource.PlayOneShot(catchSound);
            }
        }

        private void OnInventoryFull()
        {
            ShowNotification("Tas penuh", new Color(1f, 0.3f, 0.3f, 1f));
            if (fullSound != null && audioSource != null)
            {
                audioSource.PlayOneShot(fullSound);
            }
        }

        private void OnBagFull()
        {
            OnInventoryFull();
        }

        private void ShowNotification(string message, Color color)
        {
            if (notificationText == null) return;

            if (notificationCoroutine != null)
            {
                StopCoroutine(notificationCoroutine);
            }
            notificationCoroutine = StartCoroutine(NotificationRoutine(message, color));
        }

        private IEnumerator NotificationRoutine(string message, Color color)
        {
            notificationText.text = message;
            notificationText.color = color;
            notificationText.gameObject.SetActive(true);

            yield return new WaitForSeconds(2.5f);

            notificationText.gameObject.SetActive(false);
            notificationCoroutine = null;
        }
    }
}
