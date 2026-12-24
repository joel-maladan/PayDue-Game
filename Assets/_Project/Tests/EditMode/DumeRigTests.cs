using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PayDue.Tests
{
    public class DumeRigTests
    {
        [Test]
        public void ArenaHasSixArticulatedTargetsAndMouthOrigin()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/BossArena_DarkAbyss.unity");
            try
            {
                var roots = scene.GetRootGameObjects();
                var boss = roots.Single(o => o.name == "Boss");
                var rig = new SerializedObject(boss.GetComponent("BossRig"));
                var arms = rig.FindProperty("arms");
                Assert.AreEqual(6, arms.arraySize);
                Assert.AreEqual(4, rig.FindProperty("nodeLights").arraySize);
                for (int i = 0; i < arms.arraySize; i++)
                {
                    var arm = arms.GetArrayElementAtIndex(i);
                    var joints = arm.FindPropertyRelative("joints");
                    Assert.AreEqual(5, joints.arraySize);
                    var target = (Component)arm.FindPropertyRelative("target").objectReferenceValue;
                    Assert.AreEqual(joints.GetArrayElementAtIndex(4).objectReferenceValue, target.transform.parent);
                    Assert.AreEqual(i + 1, new SerializedObject(target).FindProperty("weakness").intValue, target.name);
                    Assert.IsTrue(target.GetComponent<Collider2D>().isTrigger);
                }
                var throat = (Component)rig.FindProperty("throat").objectReferenceValue;
                Assert.AreEqual((int)BossWeakness.Throat, new SerializedObject(throat).FindProperty("weakness").intValue);
                Assert.IsNotNull(rig.FindProperty("tail").objectReferenceValue);
                Assert.IsNull(boss.transform.Find("Body/Jaw"));
                var controller = roots.Single(o => o.name == "BossAttacks").GetComponent("BossAttackController");
                var attacks = new SerializedObject(controller);
                Assert.AreEqual(boss.transform.Find("MouthPoint"), attacks.FindProperty("mouthPoint").objectReferenceValue);
                Assert.AreEqual(boss.transform.Find("Weak_Throat").position, boss.transform.Find("MouthPoint").position);
                Assert.IsNotNull(attacks.FindProperty("largeOrbSprite").objectReferenceValue);
                Assert.IsNotNull(attacks.FindProperty("smallOrbSprite").objectReferenceValue);
                Assert.IsNotNull(attacks.FindProperty("dartSprite").objectReferenceValue);
                Assert.IsNotNull(attacks.FindProperty("bulletMaterial").objectReferenceValue);
                Assert.GreaterOrEqual(attacks.FindProperty("poolSize").intValue, 120);
                foreach (var sr in boss.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    Assert.IsNotNull(sr.sprite, sr.name);
                    Assert.IsNotNull(sr.sharedMaterial, sr.name);
                    Assert.IsFalse(ShaderUtil.ShaderHasError(sr.sharedMaterial.shader), sr.name);
                }
                var weaknesses = boss.GetComponentsInChildren<MonoBehaviour>(true)
                    .Where(c => c != null && c.GetType().Name == "BossWeaknessPart")
                    .ToArray();
                Assert.AreEqual(7, weaknesses.Length);
                foreach (var w in weaknesses)
                {
                    var sr = w.GetComponent<SpriteRenderer>();
                    Assert.AreEqual("WeaknessReticle", sr.sprite.name, w.name);
                    Assert.AreEqual("DumeReticle", sr.sharedMaterial.name, w.name);
                    var anim = w.GetComponent<Animator>();
                    Assert.IsNotNull(anim, w.name);
                    Assert.IsNotNull(anim.runtimeAnimatorController, w.name);
                }
                Assert.IsNotNull(boss.transform.Find("Body").GetComponent<SpriteRenderer>().sharedMaterial.GetTexture("_MaskTex"));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
