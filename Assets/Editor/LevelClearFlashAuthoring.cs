#if UNITY_EDITOR
using GravityPuzzle.Config;
using GravityPuzzle.Presentation.Views;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Creates the full-screen "final blow" flash image under the win panel's
    /// UI root, just below the win panel, and wires it to PrototypeBoard.
    /// Safe to run again.
    /// </summary>
    internal static class LevelClearFlashAuthoring
    {
        private const string TweenConfigPath = "Assets/TweenConfig.asset";
        private const string FlashName = "Level Clear Flash";
        private const string LogPrefix = "[Level Clear Flash]";

        [MenuItem("Gravity Puzzle/UI/Setup Level Clear Flash")]
        private static void Setup()
        {
            TweenConfig config = AssetDatabase.LoadAssetAtPath<TweenConfig>(TweenConfigPath);
            PrototypeBoard board = FindInActiveScene<PrototypeBoard>();
            if (config == null || board == null)
            {
                Debug.LogError($"{LogPrefix} Needs {TweenConfigPath} and a PrototypeBoard in the open scene.");
                return;
            }

            SerializedObject boardObject = new SerializedObject(board);
            GameObject winPanel = boardObject.FindProperty("winPanel").objectReferenceValue as GameObject;
            if (winPanel == null || winPanel.transform.parent == null)
            {
                Debug.LogError($"{LogPrefix} PrototypeBoard.winPanel is not assigned.", board);
                return;
            }

            Transform uiRoot = winPanel.transform.parent;
            LevelClearFlashPresentation flash = FindInActiveScene<LevelClearFlashPresentation>();
            GameObject flashObject = flash != null ? flash.gameObject : CreateFlash(uiRoot);
            flashObject.SetActive(true);
            // Last first, so inserting at the panel's index always lands just below the panel.
            flashObject.transform.SetAsLastSibling();
            flashObject.transform.SetSiblingIndex(winPanel.transform.GetSiblingIndex());

            Image image = flashObject.GetComponent<Image>();
            image.color = new Color(1f, 1f, 1f, 0f);
            image.raycastTarget = false;
            if (flash == null)
                flash = Undo.AddComponent<LevelClearFlashPresentation>(flashObject);

            SerializedObject flashSerialized = new SerializedObject(flash);
            flashSerialized.FindProperty("config").objectReferenceValue = config;
            flashSerialized.ApplyModifiedProperties();

            boardObject.FindProperty("levelClearFlash").objectReferenceValue = flash;
            boardObject.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(flashObject.scene);
            Selection.activeGameObject = flashObject;
            Debug.Log($"{LogPrefix} Wired. Save the scene (Ctrl/Cmd+S).", flashObject);
        }

        private static GameObject CreateFlash(Transform parent)
        {
            GameObject flashObject = new GameObject(FlashName, typeof(RectTransform), typeof(Image));
            Undo.RegisterCreatedObjectUndo(flashObject, "Create " + FlashName);
            flashObject.layer = parent.gameObject.layer;
            RectTransform rect = (RectTransform)flashObject.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return flashObject;
        }

        private static T FindInActiveScene<T>() where T : Component
        {
            GameObject[] rootObjects = SceneManager.GetActiveScene().GetRootGameObjects();
            for (int index = 0; index < rootObjects.Length; index++)
            {
                T component = rootObjects[index].GetComponentInChildren<T>(true);
                if (component != null)
                    return component;
            }

            return null;
        }
    }
}
#endif
