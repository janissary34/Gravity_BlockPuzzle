#if UNITY_EDITOR
using GravityPuzzle.Config;
using GravityPuzzle.Presentation.Views;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Builds the "ShredderComboCounter" HUD object (CanvasGroup + TMP label +
    /// ShredderComboCounterView) under the scene's screen-space Canvas and wires
    /// its references. Safe to run again; position it by hand afterwards.
    /// </summary>
    internal static class ShredderComboCounterAuthoring
    {
        private const string ObjectName = "ShredderComboCounter";
        private const string ConfigPath = "Assets/ShredderConfig.asset";
        private const string LogPrefix = "[Shredder Combo Counter]";

        [MenuItem("Gravity Puzzle/Art/Setup Shredder Combo Counter")]
        private static void Setup()
        {
            ShredderConfig config = AssetDatabase.LoadAssetAtPath<ShredderConfig>(ConfigPath);
            Canvas canvas = FindScreenCanvas();
            if (config == null || canvas == null)
            {
                Debug.LogError($"{LogPrefix} Needs {ConfigPath} and a screen-space Canvas in the open scene.");
                return;
            }

            Transform root = canvas.transform.Find(ObjectName);
            if (root == null)
            {
                GameObject created = new GameObject(ObjectName, typeof(RectTransform), typeof(CanvasGroup));
                Undo.RegisterCreatedObjectUndo(created, "Create " + ObjectName);
                created.layer = canvas.gameObject.layer;
                root = created.transform;
                root.SetParent(canvas.transform, false);
                RectTransform rect = (RectTransform)root;
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, .3f);
                rect.pivot = new Vector2(.5f, .5f);
                rect.anchoredPosition = Vector2.zero;
                rect.sizeDelta = new Vector2(400f, 160f);
            }

            CanvasGroup group = root.GetComponent<CanvasGroup>();
            if (group == null)
                group = Undo.AddComponent<CanvasGroup>(root.gameObject);
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            TMP_Text label = root.GetComponentInChildren<TMP_Text>(true);
            if (label == null)
            {
                GameObject text = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                Undo.RegisterCreatedObjectUndo(text, "Create combo label");
                text.layer = root.gameObject.layer;
                text.transform.SetParent(root, false);
                RectTransform rect = (RectTransform)text.transform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                label = text.GetComponent<TextMeshProUGUI>();
                label.text = "x2";
                label.fontSize = 100f;
                label.fontStyle = FontStyles.Bold;
                label.alignment = TextAlignmentOptions.Center;
                label.raycastTarget = false;
            }

            ShredderComboCounterView view = root.GetComponent<ShredderComboCounterView>();
            if (view == null)
                view = Undo.AddComponent<ShredderComboCounterView>(root.gameObject);

            SerializedObject so = new SerializedObject(view);
            so.FindProperty("config").objectReferenceValue = config;
            so.FindProperty("label").objectReferenceValue = label;
            so.FindProperty("canvasGroup").objectReferenceValue = group;
            so.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
            Selection.activeGameObject = root.gameObject;
            Debug.Log($"{LogPrefix} Wired under '{canvas.name}'. Adjust position, then save the scene (Cmd+S).", root.gameObject);
        }

        private static Canvas FindScreenCanvas()
        {
            foreach (Canvas c in Object.FindObjectsOfType<Canvas>())
            {
                if (c.isRootCanvas && c.renderMode != RenderMode.WorldSpace)
                    return c;
            }
            return null;
        }
    }
}
#endif
