using UnityEngine;

namespace PayDue
{
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class Clothesline : MonoBehaviour
    {
        [SerializeField] private Sprite[] frames;
        [SerializeField] private float phase;
        [SerializeField] private float speed = 2f;
        private SpriteRenderer line;

        private void Awake() => line = GetComponent<SpriteRenderer>();

        private void Update()
        {
            if (frames == null || frames.Length == 0) return;

            float sway = 0.5f + 0.5f * Mathf.Sin(Time.time * speed + phase);
            Sprite frame = frames[Mathf.RoundToInt(sway * (frames.Length - 1))];
            if (line.sprite != frame) line.sprite = frame;
        }
    }
}
