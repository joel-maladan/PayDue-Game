using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Scene Pantai (Spec US-69/70, Tahap 7): Acep terdampar, 1–3 baris dialog (Next/Skip), lalu kembali ke OutsideShop.
    /// SENGAJA tidak memanggil DayManager.StartDay / StartNextDay: itu mengosongkan Bag+Chest sebelum Lapak
    /// menyedotnya ke akuarium. Hari berganti seperti biasa setelah shift Lapak.
    /// </summary>
    public class PantaiSequence : MonoBehaviour
    {
        [SerializeField] private List<DialogLine> lines = new List<DialogLine>
        {
            new DialogLine("Acep", "Uhuk... uhuk! Aku... di pantai?"),
            new DialogLine("Acep", "Pintu itu meledak, dan ada mata besar menyala di baliknya. Untung aku masih hidup."),
            new DialogLine("Acep", "Ikan-ikanku masih aman di tas. Lebih baik aku pulang dan buka lapak dulu."),
        };
        [SerializeField, Min(0f)] private float startDelay = 1.0f;
        [SerializeField] private string nextSceneName = "OutsideShop";
        [SerializeField, Min(0f)] private float fadeOutDuration = 0.8f;
        [SerializeField, Min(0f)] private float fadeInDuration = 0.6f;
        [Tooltip("Sprite Acep terdampar (opsional): bergoyang pelan seperti baru sadar.")]
        [SerializeField] private Transform acep;

        private bool leaving;

        private void Awake()
        {
            // Jaga-jaga kalau datang dari slow-mo ledakan.
            Time.timeScale = 1f;
        }

        private IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(startDelay);
            if (lines != null && lines.Count > 0) DialogBox.Show(lines, Leave);
            else Leave();
        }

        private void Update()
        {
            if (acep == null) return;
            acep.localRotation = Quaternion.Euler(0f, 0f, 88f + Mathf.Sin(Time.time * 1.5f) * 2f);
        }

        private void Leave()
        {
            if (leaving) return;
            leaving = true;
            Time.timeScale = 1f;
            if (!ScreenFader.Instance.FadeOutAndLoad(nextSceneName, fadeOutDuration, fadeInDuration))
            {
                Debug.LogError($"[PantaiSequence] Scene '{nextSceneName}' tidak bisa dimuat (cek Build Settings).");
                leaving = false;
            }
        }

#if UNITY_EDITOR
        public void EditorSetup(Transform acepTransform) => acep = acepTransform;
#endif
    }
}
