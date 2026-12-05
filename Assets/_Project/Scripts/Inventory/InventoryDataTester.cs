using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PayDue
{
    /// <summary>
    /// Script tes sederhana untuk mencetak isi Bag dan Chest di Console,
    /// serta menguji Add, Remove, Count, dan Transfer via tombol atau ContextMenu.
    /// </summary>
    public class InventoryDataTester : MonoBehaviour
    {
        [Header("Parameter Tes")]
        [SerializeField] private string testFishId = "buntal";
        [SerializeField] private int testAddAmount = 3;
        [SerializeField] private int testTransferAmount = 2;
        [SerializeField] private int testRemoveAmount = 1;

        [Header("Shortcut Keyboard")]
        [SerializeField] private Key printKey = Key.I;
        [SerializeField] private Key addToBagKey = Key.F1;
        [SerializeField] private Key transferToChestKey = Key.F2;
        [SerializeField] private Key removeFromBagKey = Key.F3;
        [SerializeField] private Key startDay2Key = Key.F4;
        [SerializeField] private Key startDay3Key = Key.F5;

        private void Update()
        {
            if (Keyboard.current == null) return;

            if (Keyboard.current[printKey].wasPressedThisFrame)
            {
                PrintInventories();
            }
            else if (Keyboard.current[addToBagKey].wasPressedThisFrame)
            {
                TestAddToBag();
            }
            else if (Keyboard.current[transferToChestKey].wasPressedThisFrame)
            {
                TestTransferBagToChest();
            }
            else if (Keyboard.current[removeFromBagKey].wasPressedThisFrame)
            {
                TestRemoveFromBag();
            }
            else if (Keyboard.current[startDay2Key].wasPressedThisFrame)
            {
                TestStartDay2();
            }
            else if (Keyboard.current[startDay3Key].wasPressedThisFrame)
            {
                TestStartDay3();
            }
        }

        [ContextMenu("Print Bag & Chest")]
        public void PrintInventories()
        {
            if (PlayerInventoryManager.Instance == null)
            {
                Debug.LogWarning("[InventoryDataTester] PlayerInventoryManager.Instance tidak ditemukan di scene!");
                return;
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== STATUS INVENTORY (DATA) ===");
            AppendInventory(sb, "BAG", PlayerInventoryManager.Instance.Bag);
            AppendInventory(sb, "CHEST", PlayerInventoryManager.Instance.Chest);
            Debug.Log(sb.ToString());
        }

        [ContextMenu("Test Add to Bag")]
        public void TestAddToBag()
        {
            if (PlayerInventoryManager.Instance == null) return;

            bool success = PlayerInventoryManager.Instance.Bag.Add(testFishId, testAddAmount);
            int currentCount = PlayerInventoryManager.Instance.Bag.Count(testFishId);
            Debug.Log($"[InventoryDataTester] Add '{testFishId}' x{testAddAmount} ke Bag -> Berhasil: {success}. Total '{testFishId}' di Bag: {currentCount}");
            PrintInventories();
        }

        [ContextMenu("Test Transfer Bag -> Chest")]
        public void TestTransferBagToChest()
        {
            if (PlayerInventoryManager.Instance == null) return;

            int moved = InventoryData.Transfer(
                PlayerInventoryManager.Instance.Bag,
                PlayerInventoryManager.Instance.Chest,
                testFishId,
                testTransferAmount
            );
            Debug.Log($"[InventoryDataTester] Transfer '{testFishId}' x{testTransferAmount} (Bag -> Chest) -> Berhasil dipindah: {moved}");
            PrintInventories();
        }

        [ContextMenu("Test Remove from Bag")]
        public void TestRemoveFromBag()
        {
            if (PlayerInventoryManager.Instance == null) return;

            bool success = PlayerInventoryManager.Instance.Bag.Remove(testFishId, testRemoveAmount);
            Debug.Log($"[InventoryDataTester] Remove '{testFishId}' x{testRemoveAmount} dari Bag -> Berhasil: {success}");
            PrintInventories();
        }

        [ContextMenu("Test Start Day 2")]
        public void TestStartDay2()
        {
            if (DayManager.Instance != null)
            {
                DayManager.Instance.StartDay(2);
            }
            else
            {
                PlayerInventoryManager.Instance?.ResetForNewDay();
            }
            PrintInventories();
        }

        [ContextMenu("Test Start Day 3")]
        public void TestStartDay3()
        {
            if (DayManager.Instance != null)
            {
                DayManager.Instance.StartDay(3);
            }
            else
            {
                PlayerInventoryManager.Instance?.ResetForNewDay();
            }
            PrintInventories();
        }

        private static void AppendInventory(StringBuilder sb, string label, InventoryData inv)
        {
            if (inv == null)
            {
                sb.AppendLine($"{label}: (null)");
                return;
            }

            sb.AppendLine($"{label} [{inv.TotalCount}/{inv.MaxCapacity}]:");
            if (inv.Items.Count == 0)
            {
                sb.AppendLine("  - (Kosong)");
                return;
            }

            for (int i = 0; i < inv.Items.Count; i++)
            {
                FishStack stack = inv.Items[i];
                if (stack != null)
                {
                    sb.AppendLine($"  - {stack.idIkan} : {stack.jumlah}");
                }
            }
        }
    }
}
