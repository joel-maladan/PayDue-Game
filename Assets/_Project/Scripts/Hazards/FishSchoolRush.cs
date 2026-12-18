using System.Collections.Generic;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Konvoi gerombolan ikan yang melesat lurus menembus layar seperti kendaraan lewat,
    /// lalu menghilang otomatis setelah ekornya keluar di sisi seberang kamera.
    /// </summary>
    [RequireComponent(typeof(SeaHazard))]
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(BoxCollider2D))]
    public class FishSchoolRush : MonoBehaviour
    {
        /// <summary>Sorting layer untuk ikan konvoi dan gelembungnya. Tanpa ini renderer jatuh ke layer Default (paling belakang, di belakang latar laut).</summary>
        public string SortingLayerName = "Entities";

        private struct MemberVisual
        {
            public Transform transform;
            public Vector3 baseLocalPos;
            public float phase;
            public float amp;
            public float freq;
        }

        private Rigidbody2D rb;
        private BoxCollider2D boxCollider;
        private SeaHazard seaHazard;
        private ParticleSystem trailBubbles;

        private readonly List<MemberVisual> members = new List<MemberVisual>();
        private FishSwimVisual swimVisual;

        // Liuk badan: sprite gerombolan diberi fase berbeda per baris supaya ikan di dalamnya tidak sinkron
        private const float ClusterWaveRowPhase = 4.7f;
        private const float ClusterWaveAmpScale = 0.8f;

        private float directionX = 1f;
        private float rushSpeed = 14.5f;
        private float exitWorldX = 25f;
        private float convoyLength = 6.2f;
        private bool initialized;
        private bool isFinishing;

        public void Initialize(
            float dirX,
            float speed,
            float exitX,
            float laneHeight,
            float length,
            float oxygenDamage,
            float knockbackForce,
            float knockbackDuration,
            Sprite schoolSprite,
            Sprite singleFishSprite,
            Material spriteMaterial,
            Material bubbleMaterial,
            int sortingOrder = 4)
        {
            directionX = dirX >= 0f ? 1f : -1f;
            rushSpeed = Mathf.Max(2f, speed);
            exitWorldX = exitX;
            convoyLength = Mathf.Max(2f, length);

            rb = GetComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            boxCollider = GetComponent<BoxCollider2D>();
            boxCollider.isTrigger = true;
            boxCollider.size = new Vector2(convoyLength * 0.9f, Mathf.Max(0.75f, laneHeight * 0.85f));
            boxCollider.offset = Vector2.zero;

            seaHazard = GetComponent<SeaHazard>();
            seaHazard.Configure(oxygenDamage, knockbackForce, knockbackDuration);
            BuildConvoyVisuals(laneHeight, schoolSprite, singleFishSprite, spriteMaterial, sortingOrder);
            BuildBubbleTrail(laneHeight, bubbleMaterial, sortingOrder - 1);

            initialized = true;
        }

        private void FixedUpdate()
        {
            if (!initialized || isFinishing) return;

            Vector2 nextPos = rb.position + new Vector2(directionX * rushSpeed * Time.fixedDeltaTime, 0f);
            rb.MovePosition(nextPos);

            // Cek apakah ekor konvoi sudah melewati batas keluar di seberang layar
            float tailX = nextPos.x - (directionX * (convoyLength * 0.55f));
            bool exited = directionX > 0f ? (tailX > exitWorldX) : (tailX < exitWorldX);
            if (exited)
            {
                BeginFinishAndDestroy();
            }
        }

        private void Update()
        {
            if (!initialized) return;

            float t = Time.time;
            for (int i = 0; i < members.Count; i++)
            {
                MemberVisual m = members[i];
                if (m.transform == null) continue;
                float bobY = Mathf.Sin((t * m.freq) + m.phase) * m.amp;
                m.transform.localPosition = m.baseLocalPos + new Vector3(0f, bobY, 0f);
            }
        }

        private void BuildConvoyVisuals(
            float laneHeight,
            Sprite schoolSprite,
            Sprite singleFishSprite,
            Material spriteMaterial,
            int sortingOrder)
        {
            members.Clear();
            swimVisual = GetComponent<FishSwimVisual>();
            if (swimVisual == null) swimVisual = gameObject.AddComponent<FishSwimVisual>();
            swimVisual.SetMode(FishSwimVisual.SwimMode.Fast);

            bool flipX = directionX < 0f;
            float halfLen = convoyLength * 0.46f;
            float maxOffsetY = Mathf.Max(0.15f, (laneHeight * 0.32f));

            // 1. Susun 4-5 cluster gerombolan berderet sepanjang konvoi
            int clusterCount = Mathf.Clamp(Mathf.RoundToInt(convoyLength / 1.35f), 3, 6);
            for (int i = 0; i < clusterCount; i++)
            {
                float u = clusterCount > 1 ? (float)i / (clusterCount - 1) : 0.5f;
                float x = Mathf.Lerp(-halfLen, halfLen, u) + Random.Range(-0.22f, 0.22f);
                float y = ((i % 2 == 0) ? 1f : -1f) * Random.Range(0.06f, maxOffsetY * 0.72f);
                float scale = Random.Range(0.92f, 1.08f);

                Sprite chosen = schoolSprite != null ? schoolSprite : singleFishSprite;
                if (chosen != null)
                {
                    bool isCluster = chosen == schoolSprite;
                    CreateMember($"Cluster_{i}", chosen, new Vector3(x, y, 0f), scale, flipX, spriteMaterial, sortingOrder,
                        isCluster ? ClusterWaveRowPhase : 0f, isCluster ? ClusterWaveAmpScale : 1f);
                }
            }

            // 2. Tambahkan 5-6 ikan tunggal di sela-sela, ujung depan (pemimpin), dan ekor agar terlihat padat alami
            Sprite fillerSprite = singleFishSprite != null ? singleFishSprite : schoolSprite;
            if (fillerSprite != null)
            {
                // Pemimpin di ujung paling depan
                float leadX = directionX * (halfLen + 0.35f);
                CreateMember("LeadFish", fillerSprite, new Vector3(leadX, Random.Range(-0.15f, 0.15f), 0f), 0.78f, flipX, spriteMaterial, sortingOrder + 1);

                int extraCount = 5;
                for (int i = 0; i < extraCount; i++)
                {
                    float x = Random.Range(-halfLen * 1.05f, halfLen * 0.95f);
                    float y = Random.Range(-maxOffsetY, maxOffsetY);
                    float scale = Random.Range(0.58f, 0.78f);
                    CreateMember($"Fish_{i}", fillerSprite, new Vector3(x, y, 0f), scale, flipX, spriteMaterial, sortingOrder + 1);
                }
            }
        }

        private void CreateMember(
            string memberName,
            Sprite sprite,
            Vector3 localPos,
            float uniformScale,
            bool flipX,
            Material spriteMaterial,
            int sortingOrder,
            float waveRowPhase = 0f,
            float waveAmpScale = 1f)
        {
            GameObject go = new GameObject(memberName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = new Vector3(uniformScale, uniformScale, 1f);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.flipX = flipX;
            sr.sortingLayerName = SortingLayerName;
            sr.sortingOrder = sortingOrder;
            if (spriteMaterial != null)
            {
                sr.sharedMaterial = spriteMaterial;
            }

            // Sprite hazard menghadap kanan di tekstur (flipX dipakai saat bergerak ke kiri)
            if (swimVisual != null) swimVisual.AddRenderer(sr, true, waveRowPhase, waveAmpScale);

            members.Add(new MemberVisual
            {
                transform = go.transform,
                baseLocalPos = localPos,
                phase = Random.Range(0f, Mathf.PI * 2f),
                amp = Random.Range(0.05f, 0.13f),
                freq = Random.Range(7f, 11f)
            });
        }

        private void BuildBubbleTrail(float laneHeight, Material bubbleMaterial, int sortingOrder)
        {
            GameObject vfxObj = new GameObject("VFX_SchoolBubbles");
            vfxObj.transform.SetParent(transform, false);
            vfxObj.transform.localPosition = new Vector3(-directionX * (convoyLength * 0.25f), 0f, 0f);

            trailBubbles = vfxObj.AddComponent<ParticleSystem>();
            var main = trailBubbles.main;
            main.playOnAwake = true;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.2f);
            main.startColor = new Color(0.82f, 0.96f, 1f, 0.8f);
            main.gravityModifier = -0.15f;

            var emission = trailBubbles.emission;
            emission.enabled = true;
            emission.rateOverTime = 35f;

            var shape = trailBubbles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(convoyLength * 0.7f, laneHeight * 0.65f, 0.1f);

            var renderer = vfxObj.GetComponent<ParticleSystemRenderer>();
            renderer.sortingLayerName = SortingLayerName;
            renderer.sortingOrder = sortingOrder;
            if (bubbleMaterial != null)
            {
                renderer.sharedMaterial = bubbleMaterial;
            }
            else
            {
                Shader sh = Shader.Find("Sprites/Default");
                if (sh != null) renderer.material = new Material(sh);
            }

            trailBubbles.Play();
        }

        private void BeginFinishAndDestroy()
        {
            isFinishing = true;
            if (boxCollider != null) boxCollider.enabled = false;

            if (trailBubbles != null)
            {
                var emission = trailBubbles.emission;
                emission.enabled = false;
                trailBubbles.transform.SetParent(null, true);
                Destroy(trailBubbles.gameObject, 1.0f);
            }

            Destroy(gameObject);
        }
    }
}
