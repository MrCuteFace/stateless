using System.Collections;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Stateless.Tests
{
    /// <summary>
    /// Fixtures that load a real scene (Wing_A) call RestoreEmpty from a [UnityTearDown] so the next fixture starts in a clean,
    /// empty active scene regardless of execution order (T35; replaces the old "name the fixture so it sorts last" hack).
    /// </summary>
    public static class SceneIsolation
    {
        private static int _counter;

        public static IEnumerator LoadWingA()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Wing_A.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return new WaitForSeconds(1f);
        }

        public static IEnumerator RestoreEmpty()
        {
            Time.timeScale = 1f;
            var empty = SceneManager.CreateScene("TestEmpty" + (++_counter));
            SceneManager.SetActiveScene(empty);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s == empty || !s.isLoaded) continue;
                var op = SceneManager.UnloadSceneAsync(s);
                if (op != null) yield return op;
            }
            yield return null;
        }
    }
}
