using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Rintangan Bulu Babi (Sea Urchin): statis di terumbu/batu dengan denyut halus pada durinya.
    /// Memakai komponen SeaHazard untuk pengurangan oksigen & knockback.
    /// </summary>
    [RequireComponent(typeof(SeaHazard))]
    public class SeaUrchinHazard : MonoBehaviour
    {
        [Header("Animasi Prosedural Duri")]
        [Tooltip("Amplitudo skala denyut bulu babi agar terlihat hidup dan berbahaya")]
        [SerializeField, Range(0f, 0.25f)] private float pulseAmplitude = 0.06f;

        [Tooltip("Kecepatan denyut bulu babi")]
        [SerializeField, Min(0.1f)] private float pulseSpeed = 2.6f;

        [Tooltip("Kecepatan putaran pelan (derajat/detik). Isi 0 jika tidak ingin berputar.")]
        [SerializeField] private float slowSpinDegreesPerSecond = 8f;

        [Tooltip("Transform visual yang dianimasikan (kosongkan untuk memakai transform sendiri)")]
        [SerializeField] private Transform visualTarget;

        private Vector3 baseScale = Vector3.one;
        private float phaseOffset;

        private void Awake()
        {
            if (visualTarget == null) visualTarget = transform;
            baseScale = visualTarget.localScale;
            phaseOffset = Random.Range(0f, Mathf.PI * 2f);
        }

        private void Update()
        {
            if (visualTarget == null) return;

            float wave = Mathf.Sin((Time.time * pulseSpeed) + phaseOffset);
            float scaleMul = 1f + (wave * pulseAmplitude);
            visualTarget.localScale = new Vector3(
                baseScale.x * scaleMul,
                baseScale.y * (1f - (wave * pulseAmplitude * 0.5f)),
                baseScale.z
            );

            if (Mathf.Abs(slowSpinDegreesPerSecond) > 0.01f)
            {
                visualTarget.Rotate(0f, 0f, slowSpinDegreesPerSecond * Time.deltaTime);
            }
        }
    }
}
