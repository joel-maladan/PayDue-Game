using UnityEngine;

namespace PayDue
{
    /// <summary>Jenis template ruangan.</summary>
    public enum TrenchTemplateKind
    {
        Normal, // Ruang biasa / ruang kunci / buntu berhadiah
        Start,  // Ruang aman + tutorial (titik respawn)
        Boss    // Ruang aman berisi pintu boss
    }

    /// <summary>Tema hazard template. Ruang kunci memakai tema sesuai kuncinya.</summary>
    public enum TrenchRoomTheme
    {
        Aman,       // Tanpa hazard (hanya batu)
        Arus,       // Arus biasa / kencang  → kunci Arus
        Ranjau,     // Ranjau melayang / sensor → kunci Ranjau
        Campuran    // Arus + ranjau → kunci Gabungan
    }

    /// <summary>
    /// Template satu ruangan dungeon The Trench (prefab di Prefabs/Trench/Rooms). Ukuran semua template sama, dan
    /// punya 4 slot pintu di tengah tiap sisi (<see cref="TrenchDoorSlot"/>). Saat main, TrenchGame membuat satu
    /// salinan per sel grid, lalu <see cref="Configure"/> membuka/menutup slot sesuai denah. Hanya ruangan aktif
    /// yang menyala.
    ///
    /// Aturan merancang template: keempat pintu dan RewardPoint harus bisa dicapai satu sama lain
    /// (boleh lewat hazard), karena pintu mana yang terbuka ditentukan acak.
    /// </summary>
    public class TrenchRoom : MonoBehaviour
    {
        [Header("Template")]
        [SerializeField] private TrenchTemplateKind kind = TrenchTemplateKind.Normal;
        [SerializeField] private TrenchRoomTheme theme = TrenchRoomTheme.Aman;
        [Tooltip("Kesulitan 1..3. Ruang dekat start memakai tier 1, ruang terjauh tier 3. Start/Boss = 0.")]
        [SerializeField, Range(0, 3)] private int tier = 1;

        [Header("Kamera")]
        [Tooltip("Batas kamera ruangan ini (PolygonCollider2D trigger, dipakai CinemachineConfiner2D).")]
        [SerializeField] private PolygonCollider2D cameraBounds;
        [SerializeField, Min(1f)] private float orthographicSize = 5.625f;

        [Header("Titik")]
        [Tooltip("Titik muncul saat respawn (ruang start) atau cadangan kalau slot pintu tidak ada.")]
        [SerializeField] private Transform spawnPoint;
        [Tooltip("Tempat kunci / perbaikan hull / gerombolan ikan muncul kalau ruangan ini jadi ruang buntu.")]
        [SerializeField] private Transform rewardPoint;

        [Header("Pintu")]
        [Tooltip("Empat slot pintu (Atas, Kanan, Bawah, Kiri).")]
        [SerializeField] private TrenchDoorSlot[] slots = new TrenchDoorSlot[4];
        [Tooltip("Hanya untuk template Boss.")]
        [SerializeField] private TrenchDoor bossDoor;

        public TrenchTemplateKind Kind => kind;
        public TrenchRoomTheme Theme => theme;
        public int Tier => tier;
        public PolygonCollider2D CameraBounds => cameraBounds;
        public float OrthographicSize => orthographicSize;
        public Transform SpawnPoint => spawnPoint != null ? spawnPoint : transform;
        public Transform RewardPoint => rewardPoint != null ? rewardPoint : SpawnPoint;
        public TrenchDoor BossDoor => bossDoor;

        /// <summary>Sel grid salinan ini (diisi saat main).</summary>
        public TrenchCell Cell { get; private set; }

        /// <summary>Kunci yang dimunculkan di ruangan ini (untuk sonar), atau null.</summary>
        public TrenchKeyPickup SpawnedKey { get; set; }

        /// <summary>Pasang salinan ini ke sel grid: buka/tutup slot pintu sesuai denah.</summary>
        public void Configure(TrenchCell cell, TrenchDungeonLayout layout)
        {
            Cell = cell;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null) slots[i].Configure(cell, layout.GetLink(cell, slots[i].Direction));
            }
        }

        public TrenchDoorSlot GetSlot(TrenchDir dir)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null && slots[i].Direction == dir) return slots[i];
            }
            return null;
        }

        /// <summary>Titik muncul saat masuk lewat pintu di sisi <paramref name="side"/> ruangan ini.</summary>
        public Vector3 ArrivalPosition(TrenchDir side)
        {
            TrenchDoorSlot slot = GetSlot(side);
            return slot != null ? slot.ArrivalPosition : SpawnPoint.position;
        }

        /// <summary>Kembalikan semua rintangan di ruangan ini ke kondisi awal.</summary>
        public void ResetHazards()
        {
            MonoBehaviour[] behaviours = GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++)
            {
                if (behaviours[i] is ITrenchResettable resettable) resettable.ResetHazard();
            }
        }

        public void SetActiveRoom(bool active)
        {
            if (gameObject.activeSelf != active) gameObject.SetActive(active);
        }

#if UNITY_EDITOR
        /// <summary>Dipakai builder template untuk mengisi referensi.</summary>
        public void EditorSetup(TrenchTemplateKind templateKind, TrenchRoomTheme roomTheme, int roomTier, PolygonCollider2D bounds,
            float ortho, Transform spawn, Transform reward, TrenchDoorSlot[] doorSlots, TrenchDoor boss)
        {
            kind = templateKind;
            theme = roomTheme;
            tier = roomTier;
            cameraBounds = bounds;
            orthographicSize = ortho;
            spawnPoint = spawn;
            rewardPoint = reward;
            slots = doorSlots;
            bossDoor = boss;
        }
#endif

        private void OnDrawGizmos()
        {
            if (spawnPoint != null)
            {
                Gizmos.color = Color.green;
                Gizmos.DrawWireSphere(spawnPoint.position, 0.5f);
            }
            if (rewardPoint != null)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(rewardPoint.position, 0.7f);
            }
        }
    }
}
