using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PayDue.EditorTools
{
    /// <summary>
    /// Membuat scene Ending (kamera + EndingScreen) dan memastikan scene boss serta Ending ada di Build Settings,
    /// supaya alur kalah/menang boss juga jalan di build (bukan hanya di Editor).
    /// </summary>
    public static class EndingSceneTool
    {
        private const string EndingPath = "Assets/_Project/Scenes/Ending.unity";
        private const string BossPath = "Assets/_Project/Scenes/BossArena_DarkAbyss.unity";

        [MenuItem("Tools/PayDue/Ending/Build Ending Scene")]
        public static void BuildEndingScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string previous = SceneManager.GetActiveScene().path;

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera", typeof(Camera));
            camGo.tag = "MainCamera";
            var cam = camGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            camGo.transform.position = new Vector3(0f, 0f, -10f);

            new GameObject("EndingScreen", typeof(EndingScreen));

            EditorSceneManager.SaveScene(scene, EndingPath);
            EnsureInBuildSettings(BossPath);
            EnsureInBuildSettings(EndingPath);
            Debug.Log("[EndingSceneTool] Scene Ending dibuat di " + EndingPath + " dan Build Settings diperbarui.");

            if (!string.IsNullOrEmpty(previous) && previous != EndingPath)
            {
                EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
            }
        }

        private static void EnsureInBuildSettings(string path)
        {
            List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
            int index = scenes.FindIndex(s => s.path == path);
            if (index >= 0)
            {
                if (!scenes[index].enabled) scenes[index] = new EditorBuildSettingsScene(path, true);
            }
            else
            {
                scenes.Add(new EditorBuildSettingsScene(path, true));
            }
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
