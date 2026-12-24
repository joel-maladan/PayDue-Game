using UnityEngine;
using UnityEngine.Tilemaps;

namespace PayDue
{
    // Fully opaque atlas cells cannot encode a silhouette. Bake exposed neighbours
    // once for each static, axis-aligned rock formation instead.
    [ExecuteAlways, RequireComponent(typeof(Tilemap), typeof(TilemapRenderer))]
    public sealed class SolidTileEdges : MonoBehaviour
    {
        private Texture2D sides;
        private Tilemap map;
        private TilemapRenderer target;
        private MaterialPropertyBlock block;

        private void OnEnable()
        {
            map = GetComponent<Tilemap>();
            target = GetComponent<TilemapRenderer>();
            block = new MaterialPropertyBlock();
            var bounds = map.cellBounds;
            int w = bounds.size.x, h = bounds.size.y;
            if (w == 0 || h == 0) return;
            sides = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
            {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[w * h];
            byte Open(Vector3Int cell) => map.HasTile(cell) ? (byte)0 : (byte)255;
            foreach (var p in bounds.allPositionsWithin)
            {
                if (!map.HasTile(p)) continue;
                pixels[p.x - bounds.xMin + (p.y - bounds.yMin) * w] = new Color32(
                    Open(p + Vector3Int.right), Open(p + Vector3Int.up),
                    Open(p + Vector3Int.left), Open(p + Vector3Int.down));
            }
            sides.SetPixels32(pixels);
            sides.Apply(false, true);
            Bind();
        }

        private void Bind()
        {
            var origin = map.CellToWorld(map.cellBounds.min);
            var size = map.CellToWorld(map.cellBounds.min + Vector3Int.one) - origin;
            target.GetPropertyBlock(block);
            block.SetTexture("_CellSides", sides);
            block.SetVector("_CellGrid", new Vector4(origin.x, origin.y, 1f / size.x, 1f / size.y));
            target.SetPropertyBlock(block);
        }

        private void OnDisable()
        {
            if (!sides) return;
            if (target)
            {
                target.GetPropertyBlock(block);
                block.SetVector("_CellGrid", Vector4.zero);
                block.SetTexture("_CellSides", Texture2D.blackTexture);
                target.SetPropertyBlock(block);
            }
            if (Application.IsPlaying(gameObject)) Destroy(sides);
            else DestroyImmediate(sides);
        }
    }
}
