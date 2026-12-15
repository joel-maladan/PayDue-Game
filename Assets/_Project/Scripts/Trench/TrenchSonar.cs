using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PayDue
{
    /// <summary>
    /// Sonar kapal selam (Spec US-49..53). Q → TrenchRun.TriggerSonar. Kalau diterima: gelombang melebar + ping,
    /// lalu panah di tepi kapal menunjuk target dari TrenchRun.GetSonarTarget selama sonarArrowDuration.
    /// Cooldown ditampilkan TrenchHUD. Pasang di objek kapal selam.
    /// </summary>
    public class TrenchSonar : MonoBehaviour
    {
        [SerializeField] private Transform arrow;
        [SerializeField] private SpriteRenderer arrowRenderer;
        [Tooltip("Jarak panah dari pusat kapal.")]
        [SerializeField] private float arrowRadius = 1.7f;
        [SerializeField] private SpriteRenderer wave;
        [SerializeField] private float waveMaxScale = 14f;
        [SerializeField] private float waveDuration = 0.9f;
        [SerializeField] private Color arrowColor = new Color(0.45f, 1f, 0.95f, 1f);

        private float waveStart = float.NegativeInfinity;
        private Transform currentTarget;

        private void Start()
        {
            if (arrow != null) arrow.gameObject.SetActive(false);
            if (wave != null) wave.gameObject.SetActive(false);
        }

        private void Update()
        {
            TrenchGame game = TrenchGame.Instance;
            if (game == null) return;

            if (!game.InputLocked && WasSonarPressed() && game.Run.TriggerSonar(Time.time))
            {
                waveStart = Time.time;
                TrenchAudio.Play(TrenchSfx.SonarPing);
            }

            UpdateWave();
            UpdateArrow(game);
        }

        private void UpdateWave()
        {
            if (wave == null) return;
            float k = (Time.time - waveStart) / waveDuration;
            bool show = k >= 0f && k < 1f;
            if (wave.gameObject.activeSelf != show) wave.gameObject.SetActive(show);
            if (!show) return;

            wave.transform.position = transform.position;
            wave.transform.rotation = Quaternion.identity;
            wave.transform.localScale = Vector3.one * Mathf.Lerp(0.5f, waveMaxScale, 1f - (1f - k) * (1f - k));
            Color c = arrowColor;
            c.a = (1f - k) * 0.7f;
            wave.color = c;
        }

        private void UpdateArrow(TrenchGame game)
        {
            if (arrow == null) return;
            bool visible = game.Run.IsSonarArrowVisible(Time.time) && !game.Run.IsDestroyed;
            if (visible)
            {
                // Target dihitung ulang tiap frame: bisa berubah (mis. kunci diambil saat panah tampil).
                currentTarget = game.ResolveSonarTarget(game.Run.GetSonarTarget());
                visible = currentTarget != null;
            }

            if (arrow.gameObject.activeSelf != visible) arrow.gameObject.SetActive(visible);
            if (!visible) return;

            Vector2 dir = currentTarget.position - transform.position;
            if (dir.sqrMagnitude < 0.01f) dir = Vector2.up;
            dir.Normalize();
            float pulse = 1f + 0.12f * Mathf.Sin(Time.time * 10f);
            arrow.position = transform.position + (Vector3)(dir * arrowRadius * pulse);
            arrow.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
            if (arrowRenderer != null)
            {
                float remaining = Mathf.Clamp01(game.Run.SonarCooldownRemaining(Time.time) - (game.Config.sonarCooldown - game.Config.sonarArrowDuration));
                Color c = arrowColor;
                c.a = Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(remaining * 3f));
                arrowRenderer.color = c;
            }
        }

        private static bool WasSonarPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Q);
#endif
        }

#if UNITY_EDITOR
        public void EditorSetup(Transform arrowTransform, SpriteRenderer arrowSprite, SpriteRenderer waveSprite)
        {
            arrow = arrowTransform;
            arrowRenderer = arrowSprite;
            wave = waveSprite;
        }
#endif
    }
}
