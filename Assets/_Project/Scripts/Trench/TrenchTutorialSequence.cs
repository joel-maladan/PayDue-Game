using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Tutorial bertahap di ruang start. Langkah maju saat pemain melakukan aksinya:
    /// gerak → boost → sonar → (petunjuk dinding retak, beberapa detik) → tujuan level.
    /// Berhenti begitu pemain keluar dari ruang start (TrenchRun.HasSeenTutorial), jadi tidak muncul lagi saat respawn.
    /// </summary>
    public class TrenchTutorialSequence : MonoBehaviour
    {
        [SerializeField, TextArea(1, 3)] private string moveText = "[W][A][S][D] Gerakkan kapal selam";
        [SerializeField, TextArea(1, 3)] private string boostText = "[Shift] Boost: melesat sebentar.\nMenabrak dinding saat boost merusak hull!";
        [SerializeField, TextArea(1, 3)] private string sonarText = "[Q] Sonar: panah menunjuk pintu menuju kunci terdekat";
        [SerializeField, TextArea(1, 3)] private string crackText = "Ada dinding RETAK? Tabrak dengan boost untuk membuka jalan rahasia.";
        [SerializeField, TextArea(1, 3)] private string goalText = "Cari 3 kunci di ruang-ruang buntu.\nPintu Boss ada di ruang terdalam.";
        [SerializeField, Min(0f)] private float moveDistance = 2.5f;
        [SerializeField, Min(0f)] private float crackDuration = 6f;

        private int step = -1;
        private Vector3 startPos;
        private float stepStartedAt;

        private void OnEnable()
        {
            step = -1;
        }

        private void Update()
        {
            TrenchGame game = TrenchGame.Instance;
            if (game == null || game.Run == null || game.Submarine == null) return;

            if (game.Run.HasSeenTutorial)
            {
                SetText(null);
                enabled = false;
                return;
            }
            if (game.IsTransitioning) return;

            switch (step)
            {
                case -1:
                    startPos = game.Submarine.transform.position;
                    Advance(moveText);
                    break;
                case 0:
                    if ((game.Submarine.transform.position - startPos).sqrMagnitude >= moveDistance * moveDistance) Advance(boostText);
                    break;
                case 1:
                    if (game.Submarine.IsBoosting) Advance(sonarText);
                    break;
                case 2:
                    if (!game.Run.IsSonarReady(Time.time)) Advance(crackText);
                    break;
                case 3:
                    if (Time.time - stepStartedAt >= crackDuration) Advance(goalText);
                    break;
            }
        }

        private void Advance(string text)
        {
            step++;
            stepStartedAt = Time.time;
            SetText(text);
        }

        private void OnDisable()
        {
            SetText(null);
        }

        private static void SetText(string text)
        {
            if (TrenchHUD.Instance != null) TrenchHUD.Instance.SetTutorial(text);
        }
    }
}
