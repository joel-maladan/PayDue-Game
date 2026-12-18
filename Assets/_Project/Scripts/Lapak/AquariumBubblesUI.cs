using System.Collections.Generic;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Gelembung kecil yang naik di tangki akuarium Lapak. Tangki ada di Canvas Overlay, jadi pakai
    /// Image UI (bukan ParticleSystem). Sebagian besar keluar dari "aerator" di dasar, sisanya acak.
    /// Diletakkan di belakang ikan; terpotong RectMask2D tangki. Angka di LapakTuning.
    /// </summary>
    public class AquariumBubblesUI : MonoBehaviour
    {
        private class Bubble
        {
            public RectTransform rect;
            public UnityEngine.UI.Image image;
            public float speed;
            public float wobblePhase;
            public float baseX;
            public float size;
        }

        private LapakTuning tuning;
        private RectTransform area;
        private Sprite bubbleSprite;
        private readonly List<Bubble> active = new List<Bubble>();
        private readonly Stack<Bubble> pool = new Stack<Bubble>();
        private float spawnTimer;
        private bool ownsSprite;

        public void Initialize(LapakTuning lapakTuning, Sprite sprite)
        {
            tuning = lapakTuning;
            area = (RectTransform)transform;
            bubbleSprite = sprite;
            if (bubbleSprite == null)
            {
                bubbleSprite = BuildRingSprite();
                ownsSprite = true;
            }
        }

        private void Update()
        {
            if (tuning == null || area == null || tuning.tankBubbleMax <= 0) return;

            float dt = Time.unscaledDeltaTime;
            spawnTimer -= dt;
            if (spawnTimer <= 0f && active.Count < tuning.tankBubbleMax)
            {
                Spawn();
                spawnTimer = tuning.tankBubbleInterval * Random.Range(0.6f, 1.4f);
            }

            Rect r = area.rect;
            float topY = r.yMax;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                Bubble b = active[i];
                Vector2 p = b.rect.anchoredPosition;
                p.y += b.speed * dt;
                b.wobblePhase += dt * 3.2f;
                p.x = b.baseX + Mathf.Sin(b.wobblePhase) * tuning.tankBubbleWobble;
                b.rect.anchoredPosition = p;

                // Memudar saat mendekati permukaan
                float distToTop = topY - p.y;
                float fade = Mathf.Clamp01(distToTop / 60f);
                b.image.color = new Color(1f, 1f, 1f, tuning.tankBubbleAlpha * fade);

                if (distToTop <= 0f)
                {
                    b.rect.gameObject.SetActive(false);
                    active.RemoveAt(i);
                    pool.Push(b);
                }
            }
        }

        private void Spawn()
        {
            Bubble b = pool.Count > 0 ? pool.Pop() : Create();
            Rect r = area.rect;

            bool fromAerator = Random.value < tuning.tankBubbleAeratorChance;
            float x = fromAerator
                ? Mathf.Lerp(r.xMin, r.xMax, tuning.tankBubbleAeratorX) + Random.Range(-6f, 6f)
                : Random.Range(r.xMin + 20f, r.xMax - 20f);

            b.size = Random.Range(tuning.tankBubbleSize.x, tuning.tankBubbleSize.y);
            b.speed = Random.Range(tuning.tankBubbleSpeed.x, tuning.tankBubbleSpeed.y);
            b.wobblePhase = Random.Range(0f, Mathf.PI * 2f);
            b.baseX = x;
            b.rect.sizeDelta = new Vector2(b.size, b.size);
            b.rect.anchoredPosition = new Vector2(x, r.yMin + 10f);
            b.image.color = new Color(1f, 1f, 1f, tuning.tankBubbleAlpha);
            b.rect.gameObject.SetActive(true);
            active.Add(b);
        }

        private Bubble Create()
        {
            GameObject go = new GameObject("Bubble", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            go.transform.SetParent(transform, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            UnityEngine.UI.Image img = go.GetComponent<UnityEngine.UI.Image>();
            img.sprite = bubbleSprite;
            img.raycastTarget = false;
            return new Bubble { rect = rt, image = img };
        }

        private static Sprite BuildRingSprite()
        {
            string[] rows = { "..WW..", ".W..W.", "W...HW", "W....W", ".W..W.", "..WW.." };
            int n = rows.Length;
            Texture2D tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            Color32[] px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                string row = rows[n - 1 - y];
                for (int x = 0; x < n; x++)
                {
                    char ch = row[x];
                    px[y * n + x] = ch == 'W' ? new Color32(210, 240, 255, 255) : ch == 'H' ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        private void OnDestroy()
        {
            if (ownsSprite && bubbleSprite != null)
            {
                if (bubbleSprite.texture != null) Destroy(bubbleSprite.texture);
                Destroy(bubbleSprite);
            }
        }
    }
}
