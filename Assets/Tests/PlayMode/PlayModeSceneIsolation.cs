#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GravityPuzzle.Tests.PlayMode
{
    /// <summary>
    /// Tests that load the real Scene1 leave its objects bound to the game's
    /// static pools and runtimes, which are otherwise reset only when the
    /// domain loads. Unloading the scene and rerunning those
    /// SubsystemRegistration resets gives the next test a fresh process state.
    /// </summary>
    internal static class PlayModeSceneIsolation
    {
        private static readonly Assembly GameAssembly =
            Type.GetType("GravityPuzzle.PrototypeBoard, Assembly-CSharp")?.Assembly;

        public static IEnumerator UnloadScenesAndResetStatics()
        {
            Scene isolation = SceneManager.CreateScene("PlayModeIsolation_" + Time.frameCount);
            SceneManager.SetActiveScene(isolation);
            for (int index = SceneManager.sceneCount - 1; index >= 0; index--)
            {
                Scene scene = SceneManager.GetSceneAt(index);
                if (scene != isolation && scene.isLoaded)
                    yield return SceneManager.UnloadSceneAsync(scene);
            }

            yield return null;
            // Scene1 caps the frame rate for the whole process.
            Application.targetFrameRate = -1;
            ResetSubsystemStatics();
        }

        private static void ResetSubsystemStatics()
        {
            if (GameAssembly == null)
                return;

            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            foreach (Type type in GameAssembly.GetTypes())
            {
                foreach (MethodInfo method in type.GetMethods(flags))
                {
                    var attribute = method.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>();
                    if (attribute != null &&
                        attribute.loadType == RuntimeInitializeLoadType.SubsystemRegistration &&
                        method.GetParameters().Length == 0 &&
                        !method.ContainsGenericParameters)
                        method.Invoke(null, null);
                }
            }
        }
    }
}
#endif
