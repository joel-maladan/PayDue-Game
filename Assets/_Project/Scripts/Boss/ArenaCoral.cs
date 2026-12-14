using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;

namespace PayDue
{
    /// <summary>
    /// Karang pelindung di arena boss (Spec Bagian 5): menahan bola, laser, dan ledakan boss
    /// sampai hancur setelah sejumlah hit (BossConfig.coralHitPoints). Tidak pulih antar fase.
    /// Visual memakai tilemap batu yang sama dengan bingkai arena supaya menyatu dengan lingkungan.
    /// </summary>
    public class ArenaCoral : MonoBehaviour
    {
        private static readonly List<ArenaCoral> active = new List<ArenaCoral>();

        /// <summary>Karang yang masih utuh di scene.</summary>
        public static IReadOnlyList<ArenaCoral> Active => active;

        [Header("Referensi")]
        [Tooltip("Sumber BossConfig.coralHitPoints. Kosong = pakai hitPointsOverride atau 4.")]
        [SerializeField] private BossBrainRunner runner;
        [Tooltip("Tilemap badan karang dan aksennya (diwarnai makin gelap tiap hit).")]
        [SerializeField] private Tilemap[] tilemaps;
        [Tooltip("Collider karang (padat, menghalangi Acep). Dipakai juga untuk cek tabrakan serangan.")]
        [SerializeField] private Collider2D[] colliders;
        [Tooltip("Cahaya kecil penanda karang (opsional), padam saat karang hancur.")]
        [SerializeField] private Light2D glow;

        [Header("Ketahanan")]
        [Tooltip("0 = ambil dari BossConfig.coralHitPoints.")]
        [SerializeField] private int hitPointsOverride = 0;

        [Header("Feedback")]
        [SerializeField] private Color damagedTint = new Color(0.42f, 0.48f, 0.52f, 1f);
        [SerializeField] private float shakeDuration = 0.12f;
        [SerializeField] private float shakeMagnitude = 0.08f;

        [Header("Puing saat hancur")]
        [SerializeField] private Sprite debrisSprite;
        [SerializeField] private Material debrisMaterial;
        [SerializeField] private int debrisCount = 10;
        [SerializeField] private float debrisLifetime = 1.4f;

        private int maxHitPoints;
        private int hitPoints;
        private bool destroyed;
        private Vector3 restLocalPosition;
        private Coroutine shakeRoutine;
        private float glowBaseIntensity;

        public bool IsIntact => !destroyed;
        public int HitPoints => hitPoints;

        private void OnEnable()
        {
            if (!destroyed && !active.Contains(this)) active.Add(this);
        }

        private void OnDisable()
        {
            active.Remove(this);
        }

        private void Start()
        {
            restLocalPosition = transform.localPosition;
            if (hitPointsOverride > 0) maxHitPoints = hitPointsOverride;
            else if (runner != null && runner.Config != null) maxHitPoints = Mathf.Max(1, runner.Config.coralHitPoints);
            else maxHitPoints = 4;

            hitPoints = maxHitPoints;
            if (glow != null) glowBaseIntensity = glow.intensity;
            ApplyDamageTint();
        }

        /// <summary>True jika lingkaran (pusat, radius) menyentuh karang yang masih utuh.</summary>
        public bool Overlaps(Vector2 center, float radius)
        {
            if (destroyed || colliders == null) return false;
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider2D col = colliders[i];
                if (col == null || !col.isActiveAndEnabled) continue;
                Vector2 closest = col.ClosestPoint(center);
                if ((closest - center).sqrMagnitude <= radius * radius) return true;
            }
            return false;
        }

        /// <summary>Karang utuh pertama yang menyentuh lingkaran, atau null.</summary>
        public static ArenaCoral FindOverlapping(Vector2 center, float radius)
        {
            for (int i = 0; i < active.Count; i++)
            {
                if (active[i] != null && active[i].Overlaps(center, radius)) return active[i];
            }
            return null;
        }

        /// <summary>
        /// Jarak dari origin ke karang utuh terdekat sepanjang arah dir (maksimal maxDistance).
        /// Mengembalikan karang yang menghalangi, atau null jika tidak ada.
        /// </summary>
        public static ArenaCoral Raycast(Vector2 origin, Vector2 dir, float maxDistance, out float distance)
        {
            distance = maxDistance;
            ArenaCoral blocker = null;
            if (active.Count == 0 || maxDistance <= 0f) return null;

            RaycastHit2D[] hits = Physics2D.RaycastAll(origin, dir, maxDistance);
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null) continue;
                ArenaCoral coral = hits[i].collider.GetComponentInParent<ArenaCoral>();
                if (coral == null || !coral.IsIntact) continue;
                if (hits[i].distance < distance)
                {
                    distance = hits[i].distance;
                    blocker = coral;
                }
            }
            return blocker;
        }

        /// <summary>Satu hit dari serangan boss. Karang hancur saat hit point habis.</summary>
        public void TakeHit(Vector2 hitPoint)
        {
            if (destroyed) return;

            hitPoints--;
            if (hitPoints <= 0)
            {
                Break(hitPoint);
                return;
            }

            ApplyDamageTint();
            if (shakeRoutine != null) StopCoroutine(shakeRoutine);
            shakeRoutine = StartCoroutine(Shake());
        }

        private void ApplyDamageTint()
        {
            float lost = maxHitPoints > 0 ? 1f - (hitPoints / (float)maxHitPoints) : 0f;
            Color tint = Color.Lerp(Color.white, damagedTint, lost);
            if (tilemaps != null)
            {
                foreach (Tilemap tm in tilemaps)
                {
                    if (tm != null) tm.color = new Color(tint.r, tint.g, tint.b, tm.color.a);
                }
            }
            if (glow != null) glow.intensity = glowBaseIntensity * Mathf.Lerp(1f, 0.35f, lost);
        }

        private IEnumerator Shake()
        {
            for (float t = 0f; t < shakeDuration; t += Time.deltaTime)
            {
                float k = 1f - t / Mathf.Max(0.01f, shakeDuration);
                transform.localPosition = restLocalPosition + (Vector3)(Random.insideUnitCircle * shakeMagnitude * k);
                yield return null;
            }
            transform.localPosition = restLocalPosition;
            shakeRoutine = null;
        }

        private void Break(Vector2 hitPoint)
        {
            destroyed = true;
            active.Remove(this);
            if (shakeRoutine != null) StopCoroutine(shakeRoutine);
            transform.localPosition = restLocalPosition;

            Bounds b = ComputeBounds();

            // CompositeCollider2D tidak bisa dimatikan lewat 'enabled', jadi objek collider dan tilemap
            // dinonaktifkan seluruhnya (sekaligus menyembunyikan renderer-nya).
            if (colliders != null)
            {
                foreach (Collider2D col in colliders)
                {
                    if (col != null) col.gameObject.SetActive(false);
                }
            }
            if (tilemaps != null)
            {
                foreach (Tilemap tm in tilemaps)
                {
                    if (tm != null) tm.gameObject.SetActive(false);
                }
            }
            if (glow != null) glow.enabled = false;

            CameraShake.ShakeCamera(0.3f, 0.22f);
            StartCoroutine(SpawnDebris(b));
        }

        private Bounds ComputeBounds()
        {
            bool has = false;
            Bounds b = new Bounds(transform.position, Vector3.one);
            if (colliders != null)
            {
                foreach (Collider2D col in colliders)
                {
                    if (col == null) continue;
                    if (!has) { b = col.bounds; has = true; }
                    else b.Encapsulate(col.bounds);
                }
            }
            return b;
        }

        private IEnumerator SpawnDebris(Bounds area)
        {
            if (debrisSprite == null || debrisCount <= 0) yield break;

            var pieces = new List<(Transform t, SpriteRenderer sr, Vector2 vel, float spin)>();
            int sortingLayerId = SortingLayer.NameToID("Props");
            for (int i = 0; i < debrisCount; i++)
            {
                var go = new GameObject("CoralDebris_" + i, typeof(SpriteRenderer));
                go.transform.SetParent(transform, true);
                Vector3 pos = new Vector3(
                    Random.Range(area.min.x, area.max.x),
                    Random.Range(area.min.y, area.max.y),
                    0f);
                go.transform.position = pos;
                go.transform.localScale = Vector3.one * Random.Range(0.3f, 0.55f);
                go.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));

                var sr = go.GetComponent<SpriteRenderer>();
                sr.sprite = debrisSprite;
                if (debrisMaterial != null) sr.sharedMaterial = debrisMaterial;
                sr.sortingLayerID = sortingLayerId;
                sr.sortingOrder = 5;

                Vector2 dir = ((Vector2)(pos - area.center)).normalized;
                if (dir.sqrMagnitude < 0.01f) dir = Random.insideUnitCircle.normalized;
                Vector2 vel = (dir + Vector2.up * 0.6f).normalized * Random.Range(2.5f, 4.5f);
                pieces.Add((go.transform, sr, vel, Random.Range(-360f, 360f)));
            }

            for (float t = 0f; t < debrisLifetime; t += Time.deltaTime)
            {
                float k = t / debrisLifetime;
                for (int i = 0; i < pieces.Count; i++)
                {
                    var p = pieces[i];
                    // Di air: melambat cepat lalu tenggelam pelan.
                    p.vel = Vector2.Lerp(p.vel, new Vector2(0f, -0.8f), Time.deltaTime * 3f);
                    pieces[i] = p;
                    p.t.position += (Vector3)(p.vel * Time.deltaTime);
                    p.t.Rotate(0f, 0f, p.spin * Time.deltaTime);
                    Color c = p.sr.color;
                    c.a = 1f - k * k;
                    p.sr.color = c;
                }
                yield return null;
            }

            foreach (var p in pieces)
            {
                if (p.t != null) Destroy(p.t.gameObject);
            }
        }
    }
}
