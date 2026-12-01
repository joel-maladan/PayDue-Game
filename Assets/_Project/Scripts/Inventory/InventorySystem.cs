using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PayDue
{
    /// <summary>
    /// Sistem Inventory Bar ala Hotbar Minecraft.
    /// Aturan: 1 ikan memakan tepat 1 slot (NON-STACKABLE).
    /// </summary>
    public class InventorySystem : MonoBehaviour
    {
        public static InventorySystem Instance { get; private set; }

        [Header("Pengaturan Slot")]
        [Tooltip("Jumlah slot di hotbar (Minecraft memakai 9 slot)")]
        [SerializeField] private int slotCount = 9;

        [Header("Daftar Slot Inventory")]
        [SerializeField] private List<FishData> slots = new List<FishData>();

        [Header("Slot Aktif (Selected)")]
        [SerializeField] private int selectedSlotIndex = 0;

        // Events
        public event Action OnInventoryChanged;
        public event Action<int> OnSelectedSlotChanged;
        public event Action<FishData> OnFishAdded;
        public event Action OnInventoryFull;

        public int SlotCount => slotCount;
        public int SelectedSlotIndex => selectedSlotIndex;
        public IReadOnlyList<FishData> Slots => slots;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else
            {
                Destroy(gameObject);
                return;
            }

            InitializeSlots();
        }

        private void Update()
        {
            HandleHotbarInput();
        }

        private void InitializeSlots()
        {
            slots.Clear();
            for (int i = 0; i < slotCount; i++)
            {
                slots.Add(null); // null = slot kosong
            }
        }

        /// <summary>
        /// Input memilih slot 1-9 dengan keyboard atau scroll wheel (ala Minecraft).
        /// </summary>
        private void HandleHotbarInput()
        {
            if (Keyboard.current == null) return;

            // Tombol 1-9
            if (Keyboard.current.digit1Key.wasPressedThisFrame) SelectSlot(0);
            else if (Keyboard.current.digit2Key.wasPressedThisFrame) SelectSlot(1);
            else if (Keyboard.current.digit3Key.wasPressedThisFrame) SelectSlot(2);
            else if (Keyboard.current.digit4Key.wasPressedThisFrame) SelectSlot(3);
            else if (Keyboard.current.digit5Key.wasPressedThisFrame) SelectSlot(4);
            else if (Keyboard.current.digit6Key.wasPressedThisFrame) SelectSlot(5);
            else if (Keyboard.current.digit7Key.wasPressedThisFrame) SelectSlot(6);
            else if (Keyboard.current.digit8Key.wasPressedThisFrame) SelectSlot(7);
            else if (Keyboard.current.digit9Key.wasPressedThisFrame) SelectSlot(8);

            // Scroll wheel mouse
            if (Mouse.current != null)
            {
                float scroll = Mouse.current.scroll.ReadValue().y;
                if (scroll > 0f)
                {
                    SelectSlot((selectedSlotIndex - 1 + slotCount) % slotCount);
                }
                else if (scroll < 0f)
                {
                    SelectSlot((selectedSlotIndex + 1) % slotCount);
                }
            }
        }

        public void SelectSlot(int index)
        {
            if (index < 0 || index >= slotCount) return;
            if (selectedSlotIndex == index) return;

            selectedSlotIndex = index;
            OnSelectedSlotChanged?.Invoke(selectedSlotIndex);
        }

        /// <summary>
        /// Memasukkan ikan ke slot kosong pertama.
        /// Mengembalikan true jika berhasil, false jika inventory penuh.
        /// </summary>
        public bool AddFish(FishData fish)
        {
            if (fish == null) return false;

            // Cari slot kosong pertama (index terdepan)
            for (int i = 0; i < slotCount; i++)
            {
                if (slots[i] == null)
                {
                    slots[i] = fish;
                    OnInventoryChanged?.Invoke();
                    OnFishAdded?.Invoke(fish);
                    Debug.Log($"[Inventory] Berhasil menyimpan '{fish.fishName}' (Rank {fish.rank}) di Slot #{i + 1}");
                    return true;
                }
            }

            // Semua slot sudah terisi
            Debug.LogWarning($"[Inventory] Gagal menyimpan '{fish.fishName}': Inventory Penuh!");
            OnInventoryFull?.Invoke();
            return false;
        }

        /// <summary>
        /// Mengecek apakah inventory masih memiliki slot kosong.
        /// </summary>
        public bool HasFreeSlot()
        {
            for (int i = 0; i < slotCount; i++)
            {
                if (slots[i] == null) return true;
            }
            return false;
        }

        /// <summary>
        /// Mengambil data ikan di slot tertentu (null jika kosong).
        /// </summary>
        public FishData GetFishAt(int index)
        {
            if (index < 0 || index >= slotCount) return null;
            return slots[index];
        }

        /// <summary>
        /// Menukar isi antara dua slot (seperti memindahkan item di inventory Minecraft).
        /// </summary>
        public bool SwapSlots(int indexA, int indexB)
        {
            if (indexA < 0 || indexA >= slotCount || indexB < 0 || indexB >= slotCount) return false;
            if (indexA == indexB) return false;

            FishData temp = slots[indexA];
            slots[indexA] = slots[indexB];
            slots[indexB] = temp;

            OnInventoryChanged?.Invoke();
            Debug.Log($"[Inventory] Menukar Slot #{indexA + 1} dengan Slot #{indexB + 1}");
            return true;
        }

        /// <summary>
        /// Menghapus ikan dari slot tertentu (misalnya untuk dijual, dimasak, atau dibuang).
        /// </summary>
        public FishData RemoveFishAt(int index)
        {
            if (index < 0 || index >= slotCount) return null;

            FishData removed = slots[index];
            slots[index] = null;

            if (removed != null)
            {
                OnInventoryChanged?.Invoke();
            }

            return removed;
        }

        /// <summary>
        /// Buang ikan dari slot yang sedang aktif (tekan Q seperti Minecraft jika ingin ditambahkan nanti).
        /// </summary>
        public FishData RemoveSelectedFish()
        {
            return RemoveFishAt(selectedSlotIndex);
        }
    }
}
