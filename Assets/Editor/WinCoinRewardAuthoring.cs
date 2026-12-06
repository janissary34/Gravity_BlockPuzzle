#if UNITY_EDITOR
using GravityPuzzle.Config;
using GravityPuzzle.Presentation.Views;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Builds and wires the win coin reward presentation in the open scene:
    /// a Canvas on the HUD coin (raised above the win overlay at runtime), an
    /// always-active "Coin Flight Layer" above the win panel with coin and
    /// sparkle templates, and the PrototypeBoard reference. Safe to run again.
    /// </summary>
    internal static class WinCoinRewardAuthoring
    {
        private const string ConfigPath = "Assets/Config/Presentation/CoinRewardPresentationConfig.asset";
        private const string LayerName = "Coin Flight Layer";
        private const string CoinTemplateName = "Reward Coin";
        private const string SparkleTemplateName = "Reward Sparkle";
        private const string LogPrefix = "[Win Coin Reward]";
        private const int FlightLayerSortingOffset = 10;
        private const float CoinSizeOfHudIcon = .8f;
        private const float SparkleSizeOfHudIcon = 1.6f;

        [MenuItem("Gravity Puzzle/UI/Setup Win Coin Reward")]
        private static void Setup()
        {
            CoinRewardPresentationConfig config = AssetDatabase.LoadAssetAtPath<CoinRewardPresentationConfig>(ConfigPath);
            PrototypeBoard board = FindInActiveScene<PrototypeBoard>(null);
            if (config == null || board == null)
            {
                Debug.LogError($"{LogPrefix} Needs {ConfigPath} and a PrototypeBoard in the open scene.");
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
            Transform hudCoin = FindDeep(uiRoot, "UI_Coin");
            Transform hudIcon = hudCoin != null ? hudCoin.Find("gold_img") : null;
            TMP_Text hudText = hudCoin != null ? FindComponent<TMP_Text>(hudCoin, "gold_txt") : null;
            Image panelIcon = FindComponent<Image>(winPanel.transform, "CoinIcon");
            if (hudIcon == null || hudText == null || panelIcon == null)
            {
                Debug.LogError($"{LogPrefix} Could not find UI_Coin/gold_img, UI_Coin/gold_txt or the win panel CoinIcon.", winPanel);
                return;
            }

            // The shine next to the panel coin icon, not the one in the inactive shop item.
            Image panelShine = panelIcon.transform.parent != null
                ? FindComponent<Image>(panelIcon.transform.parent, "Shine")
                : null;

            Canvas hudCanvas = EnsureComponent<Canvas>(hudCoin.gameObject);
            hudCanvas.overrideSorting = false;
            EnsureComponent<GraphicRaycaster>(hudCoin.gameObject);

            WinCoinRewardPresentation presentation = FindInActiveScene<WinCoinRewardPresentation>(null);
            GameObject layer = presentation != null ? presentation.gameObject : CreateLayer(uiRoot);
            layer.SetActive(true);
            layer.transform.SetAsLastSibling();
            Canvas layerCanvas = EnsureComponent<Canvas>(layer);
            layerCanvas.overrideSorting = true;
            layerCanvas.sortingOrder = config.HudCoinSortingOrder + FlightLayerSortingOffset;
            if (presentation == null)
                presentation = Undo.AddComponent<WinCoinRewardPresentation>(layer);

            Vector2 hudIconSize = ((RectTransform)hudIcon).rect.size;
            Image coin = EnsureTemplate(layer.transform, CoinTemplateName, panelIcon.sprite, Color.white,
                hudIconSize * CoinSizeOfHudIcon);
            Image sparkle = EnsureTemplate(layer.transform, SparkleTemplateName,
                panelShine != null ? panelShine.sprite : panelIcon.sprite,
                panelShine != null ? panelShine.color : Color.white,
                hudIconSize * SparkleSizeOfHudIcon);

            SerializedObject presentationObject = new SerializedObject(presentation);
            presentationObject.FindProperty("config").objectReferenceValue = config;
            presentationObject.FindProperty("flightSource").objectReferenceValue = panelIcon.rectTransform;
            presentationObject.FindProperty("hudTarget").objectReferenceValue = hudIcon;
            presentationObject.FindProperty("hudAmountText").objectReferenceValue = hudText;
            presentationObject.FindProperty("hudCoinCanvas").objectReferenceValue = hudCanvas;
            presentationObject.FindProperty("coinTemplate").objectReferenceValue = coin;
            presentationObject.FindProperty("sparkleTemplate").objectReferenceValue = sparkle;
            presentationObject.ApplyModifiedProperties();

            boardObject.FindProperty("winCoinRewardPresentation").objectReferenceValue = presentation;
            boardObject.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(layer.scene);
            Selection.activeGameObject = layer;
            Debug.Log($"{LogPrefix} Wired. Save the scene (Ctrl/Cmd+S).", layer);
        }

        private static GameObject CreateLayer(Transform parent)
        {
            GameObject layer = new GameObject(LayerName, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(layer, "Create " + LayerName);
            layer.layer = parent.gameObject.layer;
            RectTransform rect = (RectTransform)layer.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return layer;
        }

        private static Image EnsureTemplate(Transform layer, string templateName, Sprite sprite, Color color, Vector2 size)
        {
            Transform existing = layer.Find(templateName);
            Image image = existing != null ? existing.GetComponent<Image>() : null;
            if (image == null)
            {
                GameObject template = new GameObject(templateName, typeof(RectTransform), typeof(Image));
                Undo.RegisterCreatedObjectUndo(template, "Create " + templateName);
                template.layer = layer.gameObject.layer;
                template.transform.SetParent(layer, false);
                image = template.GetComponent<Image>();
                image.sprite = sprite;
                image.color = color;
                image.preserveAspect = true;
                image.rectTransform.sizeDelta = size;
            }

            image.raycastTarget = false;
            image.gameObject.SetActive(false);
            return image;
        }

        private static T EnsureComponent<T>(GameObject target) where T : Component
        {
            T component = target.GetComponent<T>();
            return component != null ? component : Undo.AddComponent<T>(target);
        }

        private static T FindComponent<T>(Transform root, string objectName) where T : Component
        {
            Transform found = FindDeep(root, objectName);
            return found != null ? found.GetComponent<T>() : null;
        }

        private static Transform FindDeep(Transform root, string objectName)
        {
            if (root.name == objectName)
                return root;

            for (int index = 0; index < root.childCount; index++)
            {
                Transform found = FindDeep(root.GetChild(index), objectName);
                if (found != null)
                    return found;
            }

            return null;
        }

        private static T FindInActiveScene<T>(string objectName) where T : Component
        {
            Scene activeScene = SceneManager.GetActiveScene();
            GameObject[] rootObjects = activeScene.GetRootGameObjects();
            for (int rootIndex = 0; rootIndex < rootObjects.Length; rootIndex++)
            {
                T[] components = rootObjects[rootIndex].GetComponentsInChildren<T>(true);
                for (int index = 0; index < components.Length; index++)
                {
                    if (objectName == null || components[index].name == objectName)
                        return components[index];
                }
            }

            return null;
        }
    }
}
#endif
