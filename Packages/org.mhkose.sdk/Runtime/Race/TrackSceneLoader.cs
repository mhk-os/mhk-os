using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MHK.Race
{
    /// <summary>Loads track and overlay scenes on top of the Race scene. In the editor, tracks don't need to be in the build list.</summary>
    public static class TrackSceneLoader
    {
        /// <summary>Unity reports at most this progress until the scene is activated.</summary>
        const float ActivationProgress = 0.9f;

        /// <summary>
        /// Loads a scene additively. The callback gets an invalid scene when loading fails. An active scene also brings its
        /// lighting settings.
        /// </summary>
        public static IEnumerator Load(string path, System.Action<Scene> done, System.Action<float> progress = null, bool activate = true)
        {
            var prepare = MHK.Assets.GameAssets.PrepareSceneAsync(path, default);
            while (!prepare.IsCompleted) yield return null;
            try
            {
                prepare.GetAwaiter().GetResult();
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
            }
            AsyncOperation op;
            try
            {
#if UNITY_EDITOR
                op = MHK.Modding.ModLoader.IsBundleScene(path)
                    ? SceneManager.LoadSceneAsync(path, LoadSceneMode.Additive)
                    : UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Additive));
#else
                op = SceneManager.LoadSceneAsync(path, LoadSceneMode.Additive);
#endif
            }
            catch (System.Exception e) when (e is System.ArgumentException or System.InvalidOperationException or UnityException)
            {
                Debug.LogException(e);
                done(default);
                yield break;
            }
            if (op == null)
            {
                Debug.LogError($"[Race] Track scene '{path}' cannot be loaded (not in the build or a loaded mod).");
                done(default);
                yield break;
            }
            while (!op.isDone)
            {
                progress?.Invoke(Mathf.Clamp01(op.progress / ActivationProgress));
                yield return null;
            }
            progress?.Invoke(1f);
            var scene = SceneManager.GetSceneByPath(path);
            if (activate && scene.IsValid()) SceneManager.SetActiveScene(scene);
            done(scene);
        }

        /// <summary>Returns null when the scene has no track root.</summary>
        public static TrackRuntime Find(Scene scene)
        {
            if (!scene.IsValid()) return null;
            foreach (var root in scene.GetRootGameObjects())
            {
                var runtime = root.GetComponentInChildren<TrackRuntime>(true);
                if (runtime != null) return runtime;
            }
            return null;
        }
    }
}
