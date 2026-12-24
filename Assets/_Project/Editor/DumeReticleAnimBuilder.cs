using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PayDue.Editor
{
    /// <summary>
    /// Membangun AnimatorController dan clip animasi untuk target pixel kelemahan Dume,
    /// lalu memasangnya ke semua BossWeaknessPart di scene BossArena_DarkAbyss.
    /// </summary>
    public static class DumeReticleAnimBuilder
    {
        private const string Folder = "Assets/_Project/Art/Boss";
        private const string ControllerPath = Folder + "/DumeReticle.controller";
        private const string SpritePath = Folder + "/WeaknessReticle.png";
        private const string MaterialPath = Folder + "/DumeReticle.mat";
        private const string LargeOrbPath = Folder + "/BulletOrbLarge.png";
        private const string SmallOrbPath = Folder + "/BulletOrbSmall.png";
        private const string DartPath = Folder + "/BulletDart.png";
        private const string BulletMatPath = Folder + "/DumeBullet.mat";
        private const string ConfigPath = "Assets/_Project/DaTA/BossConfig_DarkAbyss.asset";

        [MenuItem("Tools/PayDue/Boss Arena/Apply 4-Phase Combat Setup")]
        public static void ApplyFourPhaseSetup()
        {
            ApplyToScene();

            var config = AssetDatabase.LoadAssetAtPath<BossConfig>(ConfigPath);
            if (config != null)
            {
                config.phases = BossConfig.CreateDefaultPhases();
                config.transitionDuration = 2.2f;
                config.vulnerableClickerGainMultiplier = 1.25f;
                config.vulnerableClickerDecayMultiplier = 0.55f;
                config.vulnerableClickerBonusTime = 0.6f;
                config.counterAttackTelegraph = 0.45f;
                EditorUtility.SetDirty(config);
            }
            else
            {
                Debug.LogWarning("[DumeCombat] BossConfig asset not found at " + ConfigPath);
            }

            var boss = GameObject.Find("Boss");
            if (boss != null)
            {
                SetWeakness(boss, "Weak_L1", BossWeakness.KnobLeft);
                SetWeakness(boss, "Weak_R1", BossWeakness.KnobRight);
                SetWeakness(boss, "Weak_L2", BossWeakness.MidLeft);
                SetWeakness(boss, "Weak_R2", BossWeakness.MidRight);
                SetWeakness(boss, "Weak_L3", BossWeakness.LowLeft);
                SetWeakness(boss, "Weak_R3", BossWeakness.LowRight);
                SetWeakness(boss, "Weak_Throat", BossWeakness.Throat);
                EditorSceneManager.MarkSceneDirty(boss.scene);
            }

            var attacksObj = GameObject.Find("BossAttacks");
            if (attacksObj != null)
            {
                var attacks = attacksObj.GetComponent<BossAttackController>();
                if (attacks != null)
                {
                    var so = new SerializedObject(attacks);
                    so.FindProperty("largeOrbSprite").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(LargeOrbPath);
                    so.FindProperty("smallOrbSprite").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(SmallOrbPath);
                    so.FindProperty("dartSprite").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(DartPath);
                    so.FindProperty("bulletMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(BulletMatPath);
                    so.FindProperty("poolSize").intValue = 180;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(attacks);
                    EditorSceneManager.MarkSceneDirty(attacksObj.scene);
                }
            }

            AssetDatabase.SaveAssets();
            if (boss != null) EditorSceneManager.SaveScene(boss.scene);
            Debug.Log("[DumeCombat] Applied 4-phase weaknesses, pixel-perfect bullets, and BossConfig_DarkAbyss.");
        }

        private static void SetWeakness(GameObject boss, string childName, BossWeakness kind)
        {
            foreach (var part in boss.GetComponentsInChildren<BossWeaknessPart>(true))
            {
                if (part.name != childName) continue;
                var so = new SerializedObject(part);
                so.FindProperty("weakness").enumValueIndex = (int)kind;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(part);
                return;
            }
            Debug.LogWarning("[DumeCombat] Weakness child not found: " + childName);
        }

        [MenuItem("Tools/PayDue/Boss Arena/Apply Pixel Reticle To Scene")]
        public static void ApplyToScene()
        {
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            if (controller == null)
            {
                Build();
                controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            }

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(SpritePath);
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (sprite == null || material == null || controller == null)
            {
                Debug.LogError("[DumeReticle] Missing sprite, material, or controller asset.");
                return;
            }

            var boss = GameObject.Find("Boss");
            if (boss == null)
            {
                Debug.LogError("[DumeReticle] Boss GameObject not found in active scene.");
                return;
            }

            int count = 0;
            foreach (var part in boss.GetComponentsInChildren<BossWeaknessPart>(true))
            {
                var sr = part.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    sr.sprite = sprite;
                    sr.sharedMaterial = material;
                    EditorUtility.SetDirty(sr);
                }

                var anim = part.GetComponent<Animator>();
                if (anim == null) anim = part.gameObject.AddComponent<Animator>();
                anim.runtimeAnimatorController = controller;
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                EditorUtility.SetDirty(anim);

                var so = new SerializedObject(part);
                so.FindProperty("litColor").colorValue = new Color(1f, 0.25f, 0.52f, 1f);
                so.FindProperty("pulseSpeed").floatValue = 7f;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(part);
                count++;
            }

            EditorSceneManager.MarkSceneDirty(boss.scene);
            EditorSceneManager.SaveScene(boss.scene);
            Debug.Log($"[DumeReticle] Applied pixel reticle & Animator to {count} weakness targets.");
        }

        [MenuItem("Tools/PayDue/Boss Arena/Build Reticle Animator")]
        public static void Build()
        {
            AnimationClip hidden = CreateScaleClip(Folder + "/DumeReticle_Hidden.anim", false,
                new Keyframe(0f, 1f));

            AnimationClip lockOn = CreateScaleClip(Folder + "/DumeReticle_LockOn.anim", false,
                new Keyframe(0f, 1.48f),
                new Keyframe(0.11f, 0.92f),
                new Keyframe(0.18f, 1f));

            AnimationClip active = CreateScaleClip(Folder + "/DumeReticle_Active.anim", true,
                new Keyframe(0f, 0.96f),
                new Keyframe(0.32f, 1.14f),
                new Keyframe(0.64f, 0.96f));

            AnimationClip hit = CreateScaleClip(Folder + "/DumeReticle_Hit.anim", false,
                new Keyframe(0f, 1.38f),
                new Keyframe(0.09f, 0.88f),
                new Keyframe(0.18f, 1f));

            var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            controller.AddParameter("Active", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState stHidden = sm.AddState("Hidden");
            AnimatorState stLockOn = sm.AddState("LockOn");
            AnimatorState stActive = sm.AddState("Active");
            AnimatorState stHit = sm.AddState("Hit");

            stHidden.motion = hidden;
            stLockOn.motion = lockOn;
            stActive.motion = active;
            stHit.motion = hit;
            sm.defaultState = stHidden;

            var hiddenToLock = stHidden.AddTransition(stLockOn);
            hiddenToLock.hasExitTime = false;
            hiddenToLock.duration = 0f;
            hiddenToLock.AddCondition(AnimatorConditionMode.If, 0f, "Active");

            var lockToActive = stLockOn.AddTransition(stActive);
            lockToActive.hasExitTime = true;
            lockToActive.exitTime = 0.95f;
            lockToActive.duration = 0.04f;

            var lockToHidden = stLockOn.AddTransition(stHidden);
            lockToHidden.hasExitTime = false;
            lockToHidden.duration = 0f;
            lockToHidden.AddCondition(AnimatorConditionMode.IfNot, 0f, "Active");

            var activeToHidden = stActive.AddTransition(stHidden);
            activeToHidden.hasExitTime = false;
            activeToHidden.duration = 0.04f;
            activeToHidden.AddCondition(AnimatorConditionMode.IfNot, 0f, "Active");

            var activeToHit = stActive.AddTransition(stHit);
            activeToHit.hasExitTime = false;
            activeToHit.duration = 0f;
            activeToHit.AddCondition(AnimatorConditionMode.If, 0f, "Hit");

            var lockToHit = stLockOn.AddTransition(stHit);
            lockToHit.hasExitTime = false;
            lockToHit.duration = 0f;
            lockToHit.AddCondition(AnimatorConditionMode.If, 0f, "Hit");

            var hitToActive = stHit.AddTransition(stActive);
            hitToActive.hasExitTime = true;
            hitToActive.exitTime = 0.95f;
            hitToActive.duration = 0.04f;

            var hitToHidden = stHit.AddTransition(stHidden);
            hitToHidden.hasExitTime = false;
            hitToHidden.duration = 0f;
            hitToHidden.AddCondition(AnimatorConditionMode.IfNot, 0f, "Active");

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
        }

        private static AnimationClip CreateScaleClip(string path, bool loop, params Keyframe[] keys)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                clip = new AnimationClip();
                AssetDatabase.CreateAsset(clip, path);
            }
            else
            {
                clip.ClearCurves();
            }

            clip.frameRate = 60f;
            var curve = new AnimationCurve(keys);
            clip.SetCurve(string.Empty, typeof(Transform), "m_LocalScale.x", curve);
            clip.SetCurve(string.Empty, typeof(Transform), "m_LocalScale.y", curve);
            clip.SetCurve(string.Empty, typeof(Transform), "m_LocalScale.z", AnimationCurve.Constant(0f, keys[keys.Length - 1].time, 1f));

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            return clip;
        }
    }
}
