using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PayDue.Editor
{
    /// <summary>
    /// Tahap 2 OutsideShop: area diperlebar (dunia x -15..15), Pixel Perfect Camera 640x360 seperti Lapak,
    /// kamera follow ber-clamp, toko di x -10, pintu & dermaga dipindah, batas jalan Acep, Acep mulai di tengah.
    /// Setelah itu memanggil tool pencahayaan supaya langit/laut/greybox ikut layout baru. Aman dijalankan berulang.
    /// </summary>
    public static class OutsideShopAreaSetupTool
    {
        [MenuItem("Tools/PayDue/Hub/Setup OutsideShop Area & Kamera")]
        public static void Setup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[OutsideShopArea] Hentikan Play Mode dulu: tool ini mengubah dan menyimpan scene.");
                return;
            }
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.name != "OutsideShop")
            {
                Debug.LogError("[OutsideShopArea] Buka scene OutsideShop dulu.");
                return;
            }

            GameObject player = FindRoot("PLAYER");
            Camera cam = Camera.main;
            if (player == null || cam == null)
            {
                Debug.LogError("[OutsideShopArea] PLAYER atau Main Camera tidak ditemukan.");
                return;
            }

            // ── Acep: mulai di tengah, batas jalan
            Undo.RecordObject(player.transform, "Acep start");
            player.transform.position = new Vector3(OutsideShopLayout.PlayerStartX, player.transform.position.y, player.transform.position.z);
            var movement = player.GetComponent<PlayerHubMovement>();
            if (movement != null)
            {
                var mso = new SerializedObject(movement);
                mso.FindProperty("minX").floatValue = OutsideShopLayout.PlayerMinX;
                mso.FindProperty("maxX").floatValue = OutsideShopLayout.PlayerMaxX;
                mso.ApplyModifiedProperties();
            }

            // ── toko, pintu, dermaga
            MoveX("toko", OutsideShopLayout.ShopX);
            MoveX("ShopDoorZone", OutsideShopLayout.ShopDoorX);
            MoveX("DockZOne", OutsideShopLayout.DockTriggerX);

            // ── kamera: Pixel Perfect seperti Lapak + follow
            cam.orthographic = true;
            cam.orthographicSize = OutsideShopLayout.ViewHalfHeight;
            cam.transform.position = new Vector3(OutsideShopLayout.PlayerStartX, OutsideShopLayout.CameraFixedY, -10f);

            var ppc = cam.GetComponent<PixelPerfectCamera>();
            if (ppc == null) ppc = Undo.AddComponent<PixelPerfectCamera>(cam.gameObject);
            var pso = new SerializedObject(ppc);
            pso.FindProperty("m_AssetsPPU").intValue = (int)OutsideShopLayout.PPU;
            pso.FindProperty("m_RefResolutionX").intValue = OutsideShopLayout.RefResolutionX;
            pso.FindProperty("m_RefResolutionY").intValue = OutsideShopLayout.RefResolutionY;
            pso.FindProperty("m_CropFrame").intValue = 4;     // Stretch Fill (768x432 full screen 16:9)
            pso.FindProperty("m_GridSnapping").intValue = 1;  // Pixel Snapping (tajam native resolution + HDR Bloom)
            pso.FindProperty("m_FilterMode").intValue = 0;
            pso.ApplyModifiedProperties();

            var follow = cam.GetComponent<CameraFollow>();
            if (follow == null) follow = Undo.AddComponent<CameraFollow>(cam.gameObject);
            var fso = new SerializedObject(follow);
            fso.FindProperty("target").objectReferenceValue = player.transform;
            fso.FindProperty("smoothTime").floatValue = 0.25f;
            fso.FindProperty("offset").vector3Value = new Vector3(0f, 0f, -10f);
            fso.FindProperty("minCameraX").floatValue = OutsideShopLayout.CameraMinX;
            fso.FindProperty("maxCameraX").floatValue = OutsideShopLayout.CameraMaxX;
            fso.FindProperty("lockFixedY").boolValue = true;
            fso.FindProperty("fixedY").floatValue = OutsideShopLayout.CameraFixedY;
            fso.FindProperty("snapToPixelGrid").boolValue = true;
            fso.FindProperty("pixelsPerUnit").floatValue = OutsideShopLayout.PPU;
            fso.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(scene);

            // ── langit, laut, tanah, dermaga, cahaya mengikuti layout baru (tool ini juga menyimpan scene)
            OutsideShopLightingSetupTool.Setup();
            Debug.Log("[OutsideShopArea] Area x -15..15, Pixel Perfect 640x360, kamera follow x -5..5, toko x -10, dermaga x +11.");
        }

        private static void MoveX(string name, float x)
        {
            GameObject go = FindRoot(name);
            if (go == null)
            {
                Debug.LogWarning($"[OutsideShopArea] '{name}' tidak ditemukan, dilewati.");
                return;
            }
            Undo.RecordObject(go.transform, "Move " + name);
            Vector3 p = go.transform.position;
            go.transform.position = new Vector3(x, p.y, p.z);
        }

        private static GameObject FindRoot(string name)
        {
            return EditorSceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == name);
        }
    }
}
