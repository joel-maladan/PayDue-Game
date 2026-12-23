using UnityEngine;
using UnityEngine.Tilemaps;

namespace PayDue
{
    /// <summary>
    /// RuleTile khusus terrain laut PayDue yang dapat menyambung mulus lintas tier kedalaman
    /// (mis. Tier 1 Coral bertemu Tier 2 Twilight/GreyDraft) tanpa memunculkan garis batas kaku.
    /// </summary>
    [CreateAssetMenu(fileName = "SeabedRuleTile", menuName = "PayDue/Tiles/Seabed Rule Tile")]
    public class SeabedRuleTile : RuleTile
    {
        [Header("Koneksi Lintas Tier")]
        [Tooltip("Jika aktif, semua tile non-null di Tilemap yang sama dianggap tetangga tersambung (This).")]
        public bool connectToAnySolidTile = true;

        public override bool RuleMatch(int neighbor, TileBase other)
        {
            if (connectToAnySolidTile)
            {
                if (neighbor == TilingRuleOutput.Neighbor.This)
                {
                    return other != null;
                }
                if (neighbor == TilingRuleOutput.Neighbor.NotThis)
                {
                    return other == null;
                }
            }

            return base.RuleMatch(neighbor, other);
        }
    }
}
