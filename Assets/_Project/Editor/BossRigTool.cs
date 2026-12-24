using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PayDue.EditorTools
{
    /// <summary>
    /// Membangun rig placeholder boss Dark Abyss (Spec Bagian 2):
    /// 8 lengan bersegmen (4 per sisi) dengan collider kontak, bonggol kelemahan di ujung 2 lengan teratas,
    /// komponen BossRig (melayang + goyang), dan collider boss diubah jadi trigger
    /// (Acep bisa menembus badan boss tapi tetap terluka saat menyentuh).
    /// Aman dijalankan ulang: lengan lama dihapus lalu dibangun ulang.
    /// </summary>
    public static class BossRigTool
    {
        private const string ScenePath = "Assets/_Project/Scenes/BossArena_DarkAbyss.unity";

        private const int ArmsPerSide = 4;
        private const int JointsPerArm = 5;
        private const float SegmentLength = 0.95f;
        private const float ArmRootX = 2.3f;            // sedikit masuk ke dalam badan (lebar badan 5)

        // Per lengan (atas ke bawah): tinggi pangkal (lokal badan), sudut pangkal, lengkung per sendi.
        private static readonly float[] ArmRootY = { 2.6f, 0.7f, -1.1f, -2.7f };
        // Lengan teratas hampir mendatar supaya bonggol di ujungnya tidak masuk ke batu langit-langit.
        private static readonly float[] ArmRootAngle = { 6f, -8f, -26f, -46f };
        private static readonly float[] ArmCurl = { -1f, -5f, -6f, -7f };
        private static readonly float[] JointThickness = { 0.75f, 0.65f, 0.55f, 0.45f, 0.35f };

        private static readonly Color ArmColor = new Color(0.50f, 0.26f, 0.40f, 1f);

        // Tinggi pusat badan dari langit-langit arena (badan 6,75 tinggi = 60% layar).
        private const float BossBelowCeiling = 5f;
        private static readonly Vector2 PlayerSpawn = new Vector2(-13f, -6f);

        [MenuItem("Tools/PayDue/Boss Arena/Build Boss Rig")]
        public static void BuildBossRig()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            GameObject boss = GameObject.Find("Boss");
            Transform body = boss != null ? boss.transform.Find("Body") : null;
            var runner = Object.FindFirstObjectByType<BossBrainRunner>();
            var attacks = Object.FindFirstObjectByType<BossAttackController>();
            var layout = Object.FindFirstObjectByType<BossArenaLayout>();
            if (boss == null || body == null || runner == null || attacks == null || layout == null)
            {
                Debug.LogError("[BossRig] Boss/Body/BossBrainRunner/BossAttackController/BossArenaLayout tidak lengkap di scene.");
                return;
            }

            // The legacy builder replaces every limb with graybox geometry.
            if (boss.TryGetComponent<BossRig>(out var current) && current.HasArtwork)
            {
                Debug.LogWarning("[BossRig] Dume sudah memiliki rig sprite. Rig lama tidak diterapkan.");
                return;
            }

            // 1. Posisi awal boss: atas-tengah arena.
            Rect inner = layout.InnerRect;
            boss.transform.position = new Vector3(inner.center.x, inner.yMax - BossBelowCeiling, boss.transform.position.z);

            // 2. Semua collider boss jadi trigger (bisa ditembus, kontak tetap melukai lewat OnTriggerStay2D).
            foreach (Collider2D col in boss.GetComponentsInChildren<Collider2D>(true))
            {
                col.isTrigger = true;
                EditorUtility.SetDirty(col);
            }

            // 3. Bersihkan lengan lama (placeholder statis dan hasil tool sebelumnya).
            foreach (string oldName in new[] { "Arm_Left", "Arm_Right", "Arms" })
            {
                Transform old = boss.transform.Find(oldName);
                if (old == null) continue;
                // Selamatkan bonggol yang mungkin sudah menempel di ujung lengan lama.
                foreach (var weak in old.GetComponentsInChildren<BossWeaknessPart>(true))
                {
                    weak.transform.SetParent(boss.transform, true);
                }
                Object.DestroyImmediate(old.gameObject);
            }

            // 4. Bangun 8 lengan.
            var bodySr = body.GetComponent<SpriteRenderer>();
            var armsRoot = new GameObject("Arms").transform;
            armsRoot.SetParent(boss.transform, false);

            var rigArms = new BossRig.Arm[ArmsPerSide * 2];
            Transform tipLeftTop = null, tipRightTop = null;
            int armIndex = 0;
            foreach (float side in new[] { -1f, 1f })
            {
                for (int i = 0; i < ArmsPerSide; i++)
                {
                    string armName = (side < 0 ? "Arm_L" : "Arm_R") + (i + 1);
                    BossRig.Arm arm = BuildArm(armsRoot, armName, side, i, bodySr, runner, out Transform tip);
                    arm.phase = i * 1.3f + (side > 0 ? 0.7f : 0f);
                    rigArms[armIndex++] = arm;
                    if (i == 0)
                    {
                        if (side < 0) tipLeftTop = tip;
                        else tipRightTop = tip;
                    }
                }
            }

            // 5. Bonggol kelemahan fase 1 ikut ujung 2 lengan teratas.
            AttachKnob(boss.transform, BossWeakness.KnobLeft, tipLeftTop);
            AttachKnob(boss.transform, BossWeakness.KnobRight, tipRightTop);

            // 6. Komponen rig (melayang + goyang).
            BossRig rig = boss.GetComponent<BossRig>() ?? boss.AddComponent<BossRig>();
            var so = new SerializedObject(rig);
            so.FindProperty("runner").objectReferenceValue = runner;
            so.FindProperty("attacks").objectReferenceValue = attacks;
            so.FindProperty("arena").objectReferenceValue = layout;
            // Jarak badan ke dinding = setengah badan (2,5) + jangkauan lengan (~4,75) + sedikit ruang.
            so.FindProperty("wallMargin").floatValue = 7.5f;
            so.FindProperty("swayAmplitude").floatValue = 6f;
            so.ApplyModifiedPropertiesWithoutUndo();
            rig.EditorSetArms(rigArms);
            EditorUtility.SetDirty(rig);

            // 7. Titik muncul Acep: pojok kiri bawah, jauh dari boss.
            var player = Object.FindFirstObjectByType<PlayerMovement>();
            if (player != null)
            {
                player.transform.position = new Vector3(inner.center.x + PlayerSpawn.x, inner.center.y + PlayerSpawn.y, player.transform.position.z);
                EditorUtility.SetDirty(player.transform);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[BossRig] Rig boss (8 lengan, melayang) selesai dibangun dan scene disimpan.");
        }

        private static BossRig.Arm BuildArm(Transform parent, string name, float side, int index,
            SpriteRenderer bodySr, BossBrainRunner runner, out Transform tip)
        {
            var arm = new BossRig.Arm
            {
                side = side,
                joints = new Transform[JointsPerArm],
                restAngles = new float[JointsPerArm],
            };

            Transform prev = parent;
            for (int j = 0; j < JointsPerArm; j++)
            {
                var joint = new GameObject(j == 0 ? name : name + "_J" + j).transform;
                joint.SetParent(prev, false);
                joint.localPosition = j == 0
                    ? new Vector3(side * ArmRootX, ArmRootY[index], 0f)
                    : new Vector3(side * SegmentLength, 0f, 0f);
                arm.joints[j] = joint;
                arm.restAngles[j] = j == 0 ? ArmRootAngle[index] : ArmCurl[index];

                // Visual + collider kontak di child supaya sendi tetap tanpa scale.
                var visual = new GameObject("Visual", typeof(SpriteRenderer), typeof(BoxCollider2D));
                visual.transform.SetParent(joint, false);
                visual.transform.localPosition = new Vector3(side * SegmentLength * 0.5f, 0f, 0f);
                visual.transform.localScale = new Vector3(SegmentLength * 1.15f, JointThickness[j], 1f);

                var sr = visual.GetComponent<SpriteRenderer>();
                sr.sprite = bodySr.sprite;
                sr.sharedMaterial = bodySr.sharedMaterial;
                sr.sortingLayerID = bodySr.sortingLayerID;
                sr.sortingOrder = bodySr.sortingOrder - 1 - index; // lengan bawah di belakang lengan atas
                sr.color = Color.Lerp(ArmColor, bodySr.color, 0.25f * (1f - j / (float)JointsPerArm));

                visual.GetComponent<BoxCollider2D>().isTrigger = true;
                var part = visual.AddComponent<BossBodyPart>();
                var partSo = new SerializedObject(part);
                partSo.FindProperty("runner").objectReferenceValue = runner;
                partSo.ApplyModifiedPropertiesWithoutUndo();

                prev = joint;
            }

            tip = new GameObject(name + "_Tip").transform;
            tip.SetParent(prev, false);
            tip.localPosition = new Vector3(side * SegmentLength, 0f, 0f);
            return arm;
        }

        private static void AttachKnob(Transform bossRoot, BossWeakness kind, Transform tip)
        {
            if (tip == null) return;
            foreach (var weak in bossRoot.GetComponentsInChildren<BossWeaknessPart>(true))
            {
                if (weak.Weakness != kind) continue;
                weak.transform.SetParent(tip, false);
                weak.transform.localPosition = Vector3.zero;
                weak.transform.localRotation = Quaternion.identity;
                weak.transform.localScale = new Vector3(0.9f, 0.9f, 1f);
                EditorUtility.SetDirty(weak.transform);
                return;
            }
            Debug.LogWarning("[BossRig] Kelemahan " + kind + " tidak ditemukan.");
        }
    }
}
