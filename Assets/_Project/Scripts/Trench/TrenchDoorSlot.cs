using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Satu slot pintu di tengah sisi ruangan. Tergantung denah, slot ini tampil sebagai:
    /// - dinding biasa (<see cref="wallPlug"/>, padat),
    /// - pintu terbuka (<see cref="openDoor"/>, trigger <see cref="TrenchPassage"/> → pindah ruangan),
    /// - dinding retak (<see cref="crackedWall"/>, padat, <see cref="TrenchCrackedWall"/>) yang berubah jadi pintu
    ///   setelah ditabrak dengan boost.
    /// Status selalu dibaca dari TrenchRun.
    /// </summary>
    public class TrenchDoorSlot : MonoBehaviour
    {
        [SerializeField] private TrenchDir direction;
        [Tooltip("Penutup padat saat tidak ada pintu.")]
        [SerializeField] private GameObject wallPlug;
        [Tooltip("Dinding retak padat (pintu rahasia yang belum dihancurkan).")]
        [SerializeField] private GameObject crackedWall;
        [Tooltip("Pintu terbuka: trigger pindah ruangan + visual.")]
        [SerializeField] private GameObject openDoor;
        [Tooltip("Titik kapal muncul saat masuk ruangan ini lewat pintu ini.")]
        [SerializeField] private Transform arrivalPoint;

        private TrenchCell cell;
        private TrenchLinkKind link = TrenchLinkKind.None;
        private bool subscribed;

        public TrenchDir Direction => direction;
        public TrenchLinkKind Link => link;
        public Vector3 ArrivalPosition => arrivalPoint != null ? arrivalPoint.position : transform.position;

        /// <summary>Posisi dinding retak (untuk efek ledakan).</summary>
        public Vector3 CrackedWallPosition => crackedWall != null ? crackedWall.transform.position : transform.position;

        public void Configure(TrenchCell roomCell, TrenchLinkKind roomLink)
        {
            cell = roomCell;
            link = roomLink;
            Refresh();
        }

        private void OnEnable()
        {
            TrenchGame game = TrenchGame.Instance;
            if (game != null && !subscribed)
            {
                game.StateChanged += Refresh;
                subscribed = true;
            }
            Refresh();
        }

        private void OnDisable()
        {
            TrenchGame game = TrenchGame.Instance;
            if (game != null && subscribed) game.StateChanged -= Refresh;
            subscribed = false;
        }

        public void Refresh()
        {
            TrenchGame game = TrenchGame.Instance;
            bool broken = link == TrenchLinkKind.Hidden && game != null && game.Run != null && game.Run.IsWallBroken(cell, direction);
            bool open = link == TrenchLinkKind.Open || broken;
            SetActive(wallPlug, link == TrenchLinkKind.None);
            SetActive(crackedWall, link == TrenchLinkKind.Hidden && !broken);
            SetActive(openDoor, open);
        }

        /// <summary>Kapal masuk trigger pintu terbuka.</summary>
        public void OnPassageTouched()
        {
            if (TrenchGame.Instance != null) TrenchGame.Instance.RequestMove(direction);
        }

        /// <summary>Kapal menabrak dinding retak saat boost.</summary>
        public void OnCrackedWallRammed()
        {
            if (TrenchGame.Instance != null) TrenchGame.Instance.RequestBreakWall(this);
        }

        private static void SetActive(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active) go.SetActive(active);
        }

#if UNITY_EDITOR
        public void EditorSetup(TrenchDir dir, GameObject plug, GameObject cracked, GameObject door, Transform arrival)
        {
            direction = dir;
            wallPlug = plug;
            crackedWall = cracked;
            openDoor = door;
            arrivalPoint = arrival;
        }
#endif
    }
}
