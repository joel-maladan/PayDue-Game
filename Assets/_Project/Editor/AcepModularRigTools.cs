using UnityEditor;
using UnityEngine;

namespace PayDue.Editor
{
    /// <summary>
    /// Utilitas Editor untuk membangun preview, menguji pose 2.5D Hamburger Rig, atau membersihkan preview di Scene View.
    /// </summary>
    public static class AcepModularRigTools
    {
        [MenuItem("Tools/PayDue/Acep 2.5D Rig/Build & Preview Layered 2.5D Rig (Idle 3-4)")]
        public static void BuildLayeredRigIdle() => BuildAndPreviewLayered(AcepLayeredRigAnimator.PreviewPose.IdleFront34);

        [MenuItem("Tools/PayDue/Acep 2.5D Rig/Preview Pose - Front (0 deg)")]
        public static void PreviewFrontZero() => BuildAndPreviewLayered(AcepLayeredRigAnimator.PreviewPose.FrontZero);

        [MenuItem("Tools/PayDue/Acep 2.5D Rig/Preview Pose - Swim Right")]
        public static void PreviewSwimRight() => BuildAndPreviewLayered(AcepLayeredRigAnimator.PreviewPose.SwimRight);

        [MenuItem("Tools/PayDue/Acep 2.5D Rig/Preview Pose - Swim Left")]
        public static void PreviewSwimLeft() => BuildAndPreviewLayered(AcepLayeredRigAnimator.PreviewPose.SwimLeft);

        [MenuItem("Tools/PayDue/Acep 2.5D Rig/Preview Pose - Dive Down-Right")]
        public static void PreviewDiveDown() => BuildAndPreviewLayered(AcepLayeredRigAnimator.PreviewPose.DiveDownRight);

        [MenuItem("Tools/PayDue/Acep 2.5D Rig/Preview Pose - Climb Up-Right")]
        public static void PreviewClimbUp() => BuildAndPreviewLayered(AcepLayeredRigAnimator.PreviewPose.ClimbUpRight);

        [MenuItem("Tools/PayDue/Acep 2.5D Rig/Preview Pose - Aim Right")]
        public static void PreviewAimRight() => BuildAndPreviewLayered(AcepLayeredRigAnimator.PreviewPose.AimRight);

        [MenuItem("Tools/PayDue/Acep 2.5D Rig/Preview Pose - Reel Struggle")]
        public static void PreviewReel() => BuildAndPreviewLayered(AcepLayeredRigAnimator.PreviewPose.ReelStruggle);

        [MenuItem("Tools/PayDue/Acep 2.5D Rig/Preview Pose - Catch Success")]
        public static void PreviewSuccess() => BuildAndPreviewLayered(AcepLayeredRigAnimator.PreviewPose.CatchSuccess);

        [MenuItem("Tools/PayDue/Acep 2.5D Rig/Preview Pose - Catch Fail")]
        public static void PreviewFail() => BuildAndPreviewLayered(AcepLayeredRigAnimator.PreviewPose.CatchFail);

        [MenuItem("Tools/PayDue/Acep 2.5D Rig/Remove All Rig Previews")]
        public static void RemoveRigPreview()
        {
            AcepLayeredRigAnimator[] layeredRigs = Object.FindObjectsByType<AcepLayeredRigAnimator>(FindObjectsSortMode.None);
            for (int i = 0; i < layeredRigs.Length; i++)
            {
                layeredRigs[i].RemoveRigChildren();
            }

            AcepModularRigAnimator[] legacyRigs = Object.FindObjectsByType<AcepModularRigAnimator>(FindObjectsSortMode.None);
            for (int i = 0; i < legacyRigs.Length; i++)
            {
                legacyRigs[i].RemoveRigChildren();
            }

            Debug.Log("[AcepModularRigTools] Semua preview rig dibersihkan (saat Play tetap otomatis dibangun).");
        }

        [MenuItem("Tools/PayDue/Rebuild Acep Legacy Modular Rig Preview")]
        public static void RebuildRigPreview()
        {
            PlayerDiveAnimator diveAnim = Object.FindAnyObjectByType<PlayerDiveAnimator>();
            if (diveAnim == null)
            {
                Debug.LogWarning("[AcepModularRigTools] Tidak menemukan PlayerDiveAnimator di scene aktif.");
                return;
            }

            Transform visualRoot = diveAnim.transform.Find("VisualRoot");
            if (visualRoot == null)
            {
                Debug.LogWarning("[AcepModularRigTools] Child 'VisualRoot' tidak ditemukan di bawah Player.");
                return;
            }

            AcepLayeredRigAnimator existingLayered = visualRoot.GetComponent<AcepLayeredRigAnimator>();
            if (existingLayered != null) existingLayered.RemoveRigChildren();

            AcepModularRigAnimator rig = visualRoot.GetComponent<AcepModularRigAnimator>();
            if (rig == null)
            {
                rig = Undo.AddComponent<AcepModularRigAnimator>(visualRoot.gameObject);
            }

            SpriteRenderer sr = visualRoot.GetComponent<SpriteRenderer>();
            if (rig.InitializeRig(sr, true))
            {
                Selection.activeGameObject = visualRoot.gameObject;
                Debug.Log("[AcepModularRigTools] Preview Legacy 7-Part Modular Rig Acep dibangun di VisualRoot.");
            }
        }

        public static void BuildAndPreviewLayered(AcepLayeredRigAnimator.PreviewPose pose)
        {
            PlayerDiveAnimator diveAnim = Object.FindAnyObjectByType<PlayerDiveAnimator>();
            if (diveAnim == null)
            {
                Debug.LogWarning("[AcepModularRigTools] Tidak menemukan PlayerDiveAnimator di scene aktif.");
                return;
            }

            Transform visualRoot = diveAnim.transform.Find("VisualRoot");
            if (visualRoot == null)
            {
                Debug.LogWarning("[AcepModularRigTools] Child 'VisualRoot' tidak ditemukan di bawah Player.");
                return;
            }

            // Pastikan import & mask map sudah terkonfigurasi
            SpriteMaskMapGenerator.ConfigureAndMaskAcepLayeredRig();

            AcepModularRigAnimator legacy = visualRoot.GetComponent<AcepModularRigAnimator>();
            if (legacy != null) legacy.RemoveRigChildren();

            AcepLayeredRigAnimator rig = visualRoot.GetComponent<AcepLayeredRigAnimator>();
            if (rig == null)
            {
                rig = Undo.AddComponent<AcepLayeredRigAnimator>(visualRoot.gameObject);
            }

            SpriteRenderer sr = visualRoot.GetComponent<SpriteRenderer>();
            if (rig.InitializeRig(sr, true))
            {
                rig.ApplyPreviewPose(pose);
                Selection.activeGameObject = visualRoot.gameObject;
                SceneView.RepaintAll();
                Debug.Log($"[AcepModularRigTools] Preview Acep Layered 2.5D Rig aktif dengan pose '{pose}'.");
            }
        }
    }
}
