using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace PayDue.Editor
{
    /// <summary>
    /// Setup animasi Acep di Hub (OutsideShop): slice sheet badan & rambut, buat clip Idle/Walk,
    /// AnimatorController, lalu pasang Animator + HeadAnchor + layer rambut (AcepHairSecondary) di PLAYER.
    /// Aman dijalankan berulang (idempotent). Sheet dibuat oleh Art/Hub/Acep/acep_hub_frames_generator.ps1.txt.
    /// </summary>
    public static class AcepHubAnimationSetupTool
    {
        private const string ArtFolder = "Assets/_Project/Art/Hub/Acep";
        private const string BodySheet = ArtFolder + "/spr_acep_hub_body_sheet.png";
        private const string HairSheet = ArtFolder + "/spr_acep_hub_hair_sheet.png";
        private const string AnimFolder = "Assets/_Project/Animations/Player/Hub";
        private const string IdleClipPath = AnimFolder + "/Acep_Hub_Idle.anim";
        private const string WalkClipPath = AnimFolder + "/Acep_Hub_Walk.anim";
        private const string ControllerPath = AnimFolder + "/AC_PlayerAcepHub.controller";

        private const int Cell = 64;
        private const float PPU = 32f;

        // Durasi tiap frame idle (napas lambat, tahan di puncak) dan jalan (8 frame x 0.08 s = 0.64 s per siklus).
        private static readonly float[] IdleDurations = { 0.5f, 0.25f, 0.55f, 0.25f };
        private const int WalkFrames = 8;
        private const float WalkFrameDuration = 0.08f;
        // Offset kepala per frame (px; y ke bawah, x ke depan); harus sama dengan bob+headDy / headDx di generator.
        private static readonly int[] IdleHeadPx = { 0, 0, 1, 1 };
        private static readonly int[] IdleHeadDxPx = { 0, 0, 0, 0 };
        private static readonly int[] WalkHeadPx = { 0, 1, 1, 0, 0, 1, 1, 0 };
        private static readonly int[] WalkHeadDxPx = { 1, 1, 1, 1, 1, 1, 1, 1 };

        [MenuItem("Tools/PayDue/Hub/Setup Acep Hub Animation (OutsideShop)")]
        public static void Setup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[AcepHubAnimationSetup] Hentikan Play Mode dulu: tool ini mengubah dan menyimpan scene.");
                return;
            }
            Sprite[] body = SliceSheet(BodySheet, i => i < 4 ? $"acep_hub_idle_{i}" : $"acep_hub_walk_{i - 4}", 4 + WalkFrames);
            Sprite[] hair = SliceSheet(HairSheet, i => $"acep_hub_hair_{i}", 6);
            if (body == null || hair == null) return;

            EnsureFolder(AnimFolder);
            AnimationClip idle = BuildClip(IdleClipPath, body.Take(4).ToArray(), IdleDurations, IdleHeadPx, IdleHeadDxPx);
            AnimationClip walk = BuildClip(WalkClipPath, body.Skip(4).ToArray(),
                Enumerable.Repeat(WalkFrameDuration, WalkFrames).ToArray(), WalkHeadPx, WalkHeadDxPx);
            AnimatorController controller = BuildController(idle, walk);
            AssetDatabase.SaveAssets();

            SetupPlayer(body[0], hair, controller);
        }

        // ───────────────────────── sprites ─────────────────────────
        private static Sprite[] SliceSheet(string path, System.Func<int, string> nameOf, int count)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                Debug.LogError($"[AcepHubAnimationSetup] Sheet tidak ditemukan: {path}");
                return null;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = PPU;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            ISpriteEditorDataProvider dp = factory.GetSpriteEditorDataProviderFromObject(importer);
            dp.InitSpriteEditorDataProvider();

            SpriteRect[] existing = dp.GetSpriteRects();
            var rects = new List<SpriteRect>();
            for (int i = 0; i < count; i++)
            {
                string n = nameOf(i);
                SpriteRect r = existing.FirstOrDefault(e => e.name == n) ?? new SpriteRect { name = n, spriteID = GUID.Generate() };
                r.rect = new Rect(i * Cell, 0, Cell, Cell);
                r.alignment = SpriteAlignment.Center;
                r.pivot = new Vector2(0.5f, 0.5f);
                r.border = Vector4.zero;
                rects.Add(r);
            }
            dp.SetSpriteRects(rects.ToArray());
            var ids = dp.GetDataProvider<ISpriteNameFileIdDataProvider>();
            ids?.SetNameFileIdPairs(rects.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)).ToList());
            dp.Apply();
            importer.SaveAndReimport();

            Dictionary<string, Sprite> byName = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToDictionary(s => s.name);
            var result = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                if (!byName.TryGetValue(nameOf(i), out result[i]))
                {
                    Debug.LogError($"[AcepHubAnimationSetup] Sprite {nameOf(i)} tidak ditemukan setelah slicing.");
                    return null;
                }
            }
            return result;
        }

        // ───────────────────────── clips ─────────────────────────
        private static AnimationClip BuildClip(string path, Sprite[] frames, float[] durations, int[] headPx, int[] headDxPx)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                clip = new AnimationClip();
                AssetDatabase.CreateAsset(clip, path);
            }
            clip.ClearCurves();
            clip.frameRate = 60f;

            var spriteKeys = new List<ObjectReferenceKeyframe>();
            var headCurve = new AnimationCurve();
            var headXCurve = new AnimationCurve();
            float t = 0f;
            for (int i = 0; i < frames.Length; i++)
            {
                spriteKeys.Add(new ObjectReferenceKeyframe { time = t, value = frames[i] });
                headCurve.AddKey(new Keyframe(t, -headPx[i] / PPU));
                headXCurve.AddKey(new Keyframe(t, headDxPx[i] / PPU));
                t += durations[i];
            }
            // Kunci penutup: Unity menambah 1 frame (1/frameRate) setelah kunci terakhir, jadi taruh 1 frame lebih awal.
            float endKey = t - 1f / clip.frameRate;
            int last = frames.Length - 1;
            spriteKeys.Add(new ObjectReferenceKeyframe { time = endKey, value = frames[last] });
            headCurve.AddKey(new Keyframe(endKey, -headPx[last] / PPU));
            headXCurve.AddKey(new Keyframe(endKey, headDxPx[last] / PPU));
            foreach (AnimationCurve curve in new[] { headCurve, headXCurve })
            {
                for (int i = 0; i < curve.length; i++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
                    AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
                }
            }

            AnimationUtility.SetObjectReferenceCurve(clip,
                EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), spriteKeys.ToArray());
            AnimationUtility.SetEditorCurve(clip,
                EditorCurveBinding.FloatCurve("HeadAnchor", typeof(Transform), "m_LocalPosition.x"), headXCurve);
            AnimationUtility.SetEditorCurve(clip,
                EditorCurveBinding.FloatCurve("HeadAnchor", typeof(Transform), "m_LocalPosition.y"), headCurve);
            AnimationUtility.SetEditorCurve(clip,
                EditorCurveBinding.FloatCurve("HeadAnchor", typeof(Transform), "m_LocalPosition.z"), AnimationCurve.Constant(0f, t, 0f));

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        private static AnimatorController BuildController(AnimationClip idle, AnimationClip walk)
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ctrl == null) ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

            foreach (AnimatorControllerParameter p in ctrl.parameters.ToArray()) ctrl.RemoveParameter(p);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);

            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            foreach (ChildAnimatorState s in sm.states.ToArray()) sm.RemoveState(s.state);
            foreach (AnimatorStateTransition tr in sm.anyStateTransitions.ToArray()) sm.RemoveAnyStateTransition(tr);

            AnimatorState idleState = sm.AddState("Idle", new Vector3(260, 60, 0));
            idleState.motion = idle;
            AnimatorState walkState = sm.AddState("Walk", new Vector3(260, 160, 0));
            walkState.motion = walk;
            sm.defaultState = idleState;

            AnimatorStateTransition toWalk = idleState.AddTransition(walkState);
            toWalk.hasExitTime = false; toWalk.duration = 0f;
            toWalk.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
            AnimatorStateTransition toIdle = walkState.AddTransition(idleState);
            toIdle.hasExitTime = false; toIdle.duration = 0f;
            toIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");

            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        // ───────────────────────── scene ─────────────────────────
        private static void SetupPlayer(Sprite bodyIdle0, Sprite[] hair, AnimatorController controller)
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.name != "OutsideShop")
            {
                Debug.LogWarning("[AcepHubAnimationSetup] Aset sudah dibuat. Buka scene OutsideShop lalu jalankan lagi untuk memasang di PLAYER.");
                return;
            }

            GameObject player = GameObject.Find("PLAYER");
            Transform visual = player != null ? player.transform.Find("VisualRoot") : null;
            if (visual == null)
            {
                Debug.LogError("[AcepHubAnimationSetup] PLAYER/VisualRoot tidak ditemukan di OutsideShop.");
                return;
            }

            var bodySr = visual.GetComponent<SpriteRenderer>();
            Undo.RecordObject(bodySr, "Acep Hub Body Sprite");
            bodySr.sprite = bodyIdle0;

            Animator animator = visual.GetComponent<Animator>();
            if (animator == null) animator = Undo.AddComponent<Animator>(visual.gameObject);
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;

            Transform headAnchor = visual.Find("HeadAnchor");
            if (headAnchor == null)
            {
                headAnchor = new GameObject("HeadAnchor").transform;
                Undo.RegisterCreatedObjectUndo(headAnchor.gameObject, "Create HeadAnchor");
                headAnchor.SetParent(visual, false);
            }
            headAnchor.localPosition = Vector3.zero;
            headAnchor.localRotation = Quaternion.identity;
            headAnchor.localScale = Vector3.one;

            Transform hairT = headAnchor.Find("Hair");
            if (hairT == null)
            {
                hairT = new GameObject("Hair").transform;
                Undo.RegisterCreatedObjectUndo(hairT.gameObject, "Create Hair");
                hairT.SetParent(headAnchor, false);
            }
            hairT.localPosition = Vector3.zero;
            hairT.localRotation = Quaternion.identity;
            hairT.localScale = Vector3.one;

            SpriteRenderer hairSr = hairT.GetComponent<SpriteRenderer>();
            if (hairSr == null) hairSr = hairT.gameObject.AddComponent<SpriteRenderer>();
            hairSr.sprite = hair[3];
            hairSr.sharedMaterial = bodySr.sharedMaterial;
            hairSr.sortingLayerID = bodySr.sortingLayerID;
            hairSr.sortingOrder = bodySr.sortingOrder + 1;
            hairSr.color = bodySr.color;

            var movement = player.GetComponent<PlayerHubMovement>();
            AcepHairSecondary hairFx = hairT.GetComponent<AcepHairSecondary>();
            if (hairFx == null) hairFx = hairT.gameObject.AddComponent<AcepHairSecondary>();
            var hairSo = new SerializedObject(hairFx);
            SerializedProperty arr = hairSo.FindProperty("leanSprites");
            arr.arraySize = hair.Length;
            for (int i = 0; i < hair.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = hair[i];
            hairSo.FindProperty("restIndex").intValue = 3;
            hairSo.FindProperty("movement").objectReferenceValue = movement;
            hairSo.FindProperty("pixelsPerUnit").floatValue = PPU;
            // kibasan rambut mengikuti langkah: 2 langkah per siklus jalan
            hairSo.FindProperty("walkFlutterFrequency").floatValue = 2f / (WalkFrames * WalkFrameDuration);
            hairSo.ApplyModifiedProperties();

            if (movement != null)
            {
                var mso = new SerializedObject(movement);
                mso.FindProperty("moveSpeed").floatValue = 4f;
                mso.FindProperty("animator").objectReferenceValue = animator;
                mso.FindProperty("speedParameterName").stringValue = "Speed";
                // Napas & langkah kini dari frame; squash/stretch tinggal bumbu halus.
                mso.FindProperty("idleBreathAmplitude").floatValue = 0.012f;
                mso.FindProperty("walkPulseAmplitude").floatValue = 0.02f;
                mso.FindProperty("startWalkStretch").floatValue = 0.07f;
                mso.FindProperty("stopWalkSquash").floatValue = 0.07f;
                mso.FindProperty("turnAroundSquash").floatValue = 0.08f;
                mso.ApplyModifiedProperties();
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[AcepHubAnimationSetup] Acep Hub: Animator Idle/Walk + layer rambut terpasang di PLAYER (OutsideShop).");
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
