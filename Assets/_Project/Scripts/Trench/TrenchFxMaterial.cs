using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Material partikel/sprite tanpa cahaya untuk efek The Trench (ledakan, gelembung arus, gelombang sonar).
    /// Pasang sekali di scene dan isi material dari aset (supaya shader ikut ter-build). Tanpa itu,
    /// dibuat dari Shader.Find sebagai cadangan (bisa hilang di build kalau shader tidak terpakai di tempat lain).
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class TrenchFxMaterial : MonoBehaviour
    {
        [SerializeField] private Material particleMaterial;

        private static Material sceneMaterial;
        private static Material fallback;

        private void Awake()
        {
            if (particleMaterial != null) sceneMaterial = particleMaterial;
        }

        private void OnDestroy()
        {
            if (sceneMaterial == particleMaterial) sceneMaterial = null;
        }

        public static Material Get()
        {
            if (sceneMaterial != null) return sceneMaterial;
            if (fallback == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default")
                    ?? Shader.Find("Sprites/Default");
                fallback = new Material(shader) { name = "TrenchFx_Fallback" };
                fallback.mainTexture = TrenchShapes.Get(TrenchShapes.Shape.Circle).texture;
            }
            return fallback;
        }

#if UNITY_EDITOR
        public void EditorSetup(Material material) => particleMaterial = material;
#endif
    }
}
