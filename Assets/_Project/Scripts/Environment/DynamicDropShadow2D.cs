using UnityEngine;
using UnityEngine.Tilemaps;

namespace PayDue
{
    /// <summary>
    /// Casts a pixel-locked directional drop shadow beneath swimming entities and props
    /// along the inverted underwater sun direction, snapping onto Terrain ledges when nearby
    /// and softening into a subtle hover shadow in open water.
    /// </summary>
    [DisallowMultipleComponent]
    public class DynamicDropShadow2D : MonoBehaviour
    {
        private static readonly RaycastHit2D[] HitBuffer = new RaycastHit2D[12];
        private static readonly ContactFilter2D TerrainRaycastFilter = new ContactFilter2D { useTriggers = false };
        private static Sprite s_FallbackShadowSprite;
        private static Material s_UnlitShadowMaterial;

        [Header("Shadow Visual")]
        [SerializeField] private Sprite shadowSprite;
        [SerializeField] private Color shadowTint = Color.white;
        [SerializeField] private Vector2 baseScale = new Vector2(1.1f, 0.42f);
        [SerializeField, Range(0f, 1f)] private float groundedAlpha = 0.85f;
        [SerializeField, Range(0f, 1f)] private float openWaterAlpha = 0.36f;

        [Header("Cast & Placement")]
        [SerializeField, Min(0.2f)] private float maxCastDistance = 4.8f;
        [SerializeField, Min(0.1f)] private float bodyHoverOffset = 0.72f;
        [SerializeField] private float surfaceOffsetY = 0.06f;
        [SerializeField] private bool hideWhenNoFloor = false;

        [Header("Pixel Grid & Sorting")]
        [SerializeField] private bool snapToPixelGrid = true;
        [SerializeField, Min(1f)] private float pixelsPerUnit = 32f;
        [SerializeField] private string shadowSortingLayer = "Props";
        [SerializeField] private int shadowSortingOrder = -8;

        private Transform shadowTransform;
        private SpriteRenderer shadowRenderer;
        private float currentAlpha;

        private void Awake()
        {
            EnsureShadowObject();
            currentAlpha = openWaterAlpha;
        }

        private void OnEnable()
        {
            EnsureShadowObject();
            if (shadowRenderer != null)
            {
                shadowRenderer.enabled = true;
            }
        }

        private void OnDisable()
        {
            if (shadowRenderer != null)
            {
                shadowRenderer.enabled = false;
            }
        }

        private void LateUpdate()
        {
            if (shadowTransform == null || shadowRenderer == null)
            {
                EnsureShadowObject();
                if (shadowTransform == null || shadowRenderer == null) return;
            }

            Vector2 sunDir = DepthAtmosphereController.CurrentSunDirection;
            if (sunDir.sqrMagnitude < 0.0001f)
            {
                sunDir = new Vector2(0.20791f, 0.97815f);
            }
            sunDir.Normalize();

            Vector2 castDir = -sunDir;
            Vector2 origin = transform.position;

            int hitCount = Physics2D.Raycast(origin, castDir, TerrainRaycastFilter, HitBuffer, maxCastDistance);
            bool foundFloor = false;
            RaycastHit2D bestHit = default;
            float bestDist = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit2D hit = HitBuffer[i];
                Collider2D col = hit.collider;
                if (col == null || col.isTrigger) continue;
                if (hit.distance <= 0.02f) continue;

                // Only cast drop shadows onto solid cave terrain
                if (!(col is CompositeCollider2D) && !(col is TilemapCollider2D)) continue;

                // Ensure surface actually faces upward-ish
                if (hit.normal.y < 0.25f) continue;

                if (hit.distance < bestDist)
                {
                    bestDist = hit.distance;
                    bestHit = hit;
                    foundFloor = true;
                }
            }

            if (!foundFloor && hideWhenNoFloor)
            {
                shadowRenderer.enabled = false;
                return;
            }

            shadowRenderer.enabled = true;

            Vector2 targetWorldPos;
            float targetScaleFactor;
            float targetAlpha;

            if (foundFloor)
            {
                float closeness = 1f - Mathf.Clamp01(bestDist / maxCastDistance);
                float eased = closeness * closeness;
                targetWorldPos = bestHit.point + Vector2.up * surfaceOffsetY;
                targetScaleFactor = Mathf.Lerp(0.58f, 1.15f, eased);
                targetAlpha = Mathf.Lerp(openWaterAlpha, groundedAlpha, eased);
            }
            else
            {
                targetWorldPos = origin + castDir * bodyHoverOffset;
                targetScaleFactor = 0.85f;
                targetAlpha = openWaterAlpha;
            }

            if (snapToPixelGrid && pixelsPerUnit > 0.5f)
            {
                float step = 1f / pixelsPerUnit;
                targetWorldPos.x = Mathf.Round(targetWorldPos.x / step) * step;
                targetWorldPos.y = Mathf.Round(targetWorldPos.y / step) * step;
            }

            float depth01 = DepthAtmosphereController.Instance != null ? DepthAtmosphereController.Instance.DepthNormalized : 0f;
            targetAlpha *= Mathf.Lerp(1.0f, 0.35f, depth01);
            currentAlpha = Mathf.Lerp(currentAlpha, targetAlpha, 1f - Mathf.Exp(-14f * Time.deltaTime));

            shadowTransform.position = new Vector3(targetWorldPos.x, targetWorldPos.y, transform.position.z);
            shadowTransform.rotation = Quaternion.identity;

            // baseScale represents desired world-space width & height in units
            Vector2 spriteUnits = shadowRenderer.sprite != null ? (Vector2)shadowRenderer.sprite.bounds.size : new Vector2(0.5f, 0.25f);
            float rawScaleX = (baseScale.x * targetScaleFactor) / Mathf.Max(0.05f, spriteUnits.x);
            float rawScaleY = (baseScale.y * targetScaleFactor) / Mathf.Max(0.05f, spriteUnits.y);

            Vector3 parentLossy = transform.lossyScale;
            float invParentX = Mathf.Abs(parentLossy.x) > 0.001f ? (1f / parentLossy.x) : 1f;
            float invParentY = Mathf.Abs(parentLossy.y) > 0.001f ? (1f / parentLossy.y) : 1f;

            shadowTransform.localScale = new Vector3(rawScaleX * invParentX, rawScaleY * invParentY, 1f);

            Color c = shadowTint;
            c.a = Mathf.Clamp01(currentAlpha);
            shadowRenderer.color = c;
        }

        private void EnsureShadowObject()
        {
            if (shadowTransform == null)
            {
                Transform existing = transform.Find("Shadow_Under") ?? transform.Find("Shadow_Drop");
                if (existing != null)
                {
                    shadowTransform = existing;
                    shadowRenderer = existing.GetComponent<SpriteRenderer>();
                    if (shadowRenderer == null)
                    {
                        shadowRenderer = existing.gameObject.AddComponent<SpriteRenderer>();
                    }
                }
                else
                {
                    GameObject go = new GameObject("Shadow_Drop");
                    go.transform.SetParent(transform, false);
                    go.transform.localPosition = new Vector3(0f, -bodyHoverOffset, 0f);
                    shadowTransform = go.transform;
                    shadowRenderer = go.AddComponent<SpriteRenderer>();
                }
            }

            if (shadowRenderer == null) return;

            if (shadowSprite != null)
            {
                shadowRenderer.sprite = shadowSprite;
            }
            else if (shadowRenderer.sprite == null)
            {
                shadowRenderer.sprite = GetFallbackShadowSprite();
            }

            if (s_UnlitShadowMaterial == null)
            {
                Shader unlitShader = Shader.Find("Sprites/Default");
                if (unlitShader != null)
                {
                    s_UnlitShadowMaterial = new Material(unlitShader)
                    {
                        name = "Mat_RuntimeDropShadow",
                        hideFlags = HideFlags.HideAndDontSave
                    };
                }
            }
            if (s_UnlitShadowMaterial != null)
            {
                shadowRenderer.sharedMaterial = s_UnlitShadowMaterial;
            }

            int layerId = SortingLayer.NameToID(shadowSortingLayer);
            if (layerId != 0 || shadowSortingLayer == "Default")
            {
                shadowRenderer.sortingLayerID = layerId;
            }
            shadowRenderer.sortingOrder = shadowSortingOrder;
        }

        private static Sprite GetFallbackShadowSprite()
        {
            if (s_FallbackShadowSprite != null) return s_FallbackShadowSprite;

            const int w = 16;
            const int h = 8;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            Color32 shadowCol = new Color32(4, 14, 34, 150);
            Color32 clear = new Color32(0, 0, 0, 0);
            for (int y = 0; y < h; y++)
            {
                float ny = ((y + 0.5f) / h) * 2f - 1f;
                for (int x = 0; x < w; x++)
                {
                    float nx = ((x + 0.5f) / w) * 2f - 1f;
                    tex.SetPixel(x, y, (nx * nx + ny * ny) <= 1f ? shadowCol : clear);
                }
            }
            tex.Apply();

            s_FallbackShadowSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 32f);
            s_FallbackShadowSprite.hideFlags = HideFlags.HideAndDontSave;
            return s_FallbackShadowSprite;
        }
    }
}
