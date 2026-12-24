#if UNITY_EDITOR
using GravityPuzzle.Presentation.Views;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>Wires the circle transition material into the LoadingScreen prefab. Safe to run again.</summary>
    internal static class CircleTransitionAuthoring
    {
        private const string PrefabPath = "Assets/MainPrefabs/LoadingScreen.prefab";
        private const string MaterialPath = "Assets/Materials/UIScreenIris.mat";
        private const string LogPrefix = "[Circle Transition]";

        [MenuItem("Gravity Puzzle/UI/Setup Circle Transition")]
        private static void Setup()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            SplashScreenController controller = prefab != null ? prefab.GetComponent<SplashScreenController>() : null;
            if (material == null || controller == null)
            {
                Debug.LogError($"{LogPrefix} Needs {MaterialPath} and a SplashScreenController on {PrefabPath}.");
                return;
            }

            SerializedObject serialized = new SerializedObject(controller);
            serialized.FindProperty("irisMaterial").objectReferenceValue = material;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SavePrefabAsset(prefab);
            Debug.Log($"{LogPrefix} Wired into {PrefabPath}.", prefab);
        }
    }
}
#endif
