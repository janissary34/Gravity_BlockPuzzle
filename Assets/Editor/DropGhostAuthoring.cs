#if UNITY_EDITOR
using GravityPuzzle.Config;
using GravityPuzzle.Presentation.Views;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Builds the drop ghost in the open scene: a root "Drop Ghost" object at
    /// the world origin with a disabled template SpriteRenderer, wired to its
    /// config and to the PuzzleDragController. Safe to run again.
    /// </summary>
    internal static class DropGhostAuthoring
    {
        private const string ConfigPath = "Assets/Config/Presentation/DropGhostPresentationConfig.asset";
        private const string RootName = "Drop Ghost";
        private const string TemplateName = "Ghost Sprite";
        private const string LogPrefix = "[Drop Ghost]";

        [MenuItem("Gravity Puzzle/Presentation/Setup Drop Ghost")]
        private static void Setup()
        {
            DropGhostPresentationConfig config = AssetDatabase.LoadAssetAtPath<DropGhostPresentationConfig>(ConfigPath);
            PuzzleDragController controller = FindInActiveScene<PuzzleDragController>();
            if (config == null || controller == null)
            {
                Debug.LogError($"{LogPrefix} Needs {ConfigPath} and a PuzzleDragController in the open scene.");
                return;
            }

            DropGhostView view = FindInActiveScene<DropGhostView>();
            GameObject root = view != null ? view.gameObject : CreateRoot(controller.gameObject.scene);
            root.SetActive(true);
            // Ghost sprites are placed in world space, so the root must not transform them.
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.transform.localScale = Vector3.one;
            if (view == null)
                view = Undo.AddComponent<DropGhostView>(root);

            SpriteRenderer template = EnsureTemplate(root.transform);

            SerializedObject viewObject = new SerializedObject(view);
            viewObject.FindProperty("config").objectReferenceValue = config;
            viewObject.FindProperty("template").objectReferenceValue = template;
            viewObject.ApplyModifiedProperties();

            SerializedObject controllerObject = new SerializedObject(controller);
            controllerObject.FindProperty("dropGhostView").objectReferenceValue = view;
            controllerObject.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(root.scene);
            Selection.activeGameObject = root;
            Debug.Log($"{LogPrefix} Wired. Save the scene (Ctrl/Cmd+S).", root);
        }

        private static GameObject CreateRoot(Scene scene)
        {
            GameObject root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Create " + RootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            return root;
        }

        private static SpriteRenderer EnsureTemplate(Transform root)
        {
            Transform existing = root.Find(TemplateName);
            SpriteRenderer renderer = existing != null ? existing.GetComponent<SpriteRenderer>() : null;
            if (renderer == null)
            {
                GameObject template = new GameObject(TemplateName, typeof(SpriteRenderer));
                Undo.RegisterCreatedObjectUndo(template, "Create " + TemplateName);
                template.transform.SetParent(root, false);
                renderer = template.GetComponent<SpriteRenderer>();
            }

            renderer.enabled = false;
            return renderer;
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
