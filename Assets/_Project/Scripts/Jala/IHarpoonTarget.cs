using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Target khusus yang memutuskan sendiri apakah harpoon menancap atau memantul
    /// (dipakai bagian tubuh boss). Ikan Hari 1 tetap memakai FishNPC seperti biasa.
    /// </summary>
    public interface IHarpoonTarget
    {
        /// <summary>
        /// Dipanggil saat harpoon yang sedang terbang mengenai collider target.
        /// Return true = harpoon menancap di target; false = harpoon memantul dan ditarik kembali.
        /// </summary>
        bool OnHarpoonHit(HarpoonProjectile harpoon, Vector2 hitPoint);
    }
}
