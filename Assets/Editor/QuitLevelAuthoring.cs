using System.Linq;
using GravityPuzzle.Bootstrap;
using GravityPuzzle.Presentation.Views;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static GravityPuzzle.Editor.UiAuthoringKit;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Adds the quit button to Settings_Panel, builds the popup that asks once more around the
    /// project's Retry_Panel, and wires both in Scene1.
    /// </summary>
    internal static class QuitLevelAuthoring
    {
        private const string SettingsPath = "Assets/MainPrefabs/UI/Settings_Panel.prefab";
        private const string PanelPath = "Assets/MainPrefabs/UI/Retry_Panel.prefab";
        private const string PopupPath = "Assets/MainPrefabs/UI/QuitLevelPopup.prefab";
        private const string ScenePath = "Assets/Scenes/Scene1.unity";
        // Button_Green_Large of the UI atlas with a red face.
        private const string RedButtonPath = "Assets/Art/UI/Generated/button_red_large.png";
        private const string ButtonName = "QuitButton";
        private const float ButtonGap = 60f;

        // Same place as the out of lives popup, which never shows at the same time.
        private const int PopupSortingOrder = 700;

        private static readonly Vector2 ButtonSize = new Vector2(490f, 261f);
        private static readonly Vector2 TitleSize = new Vector2(580f, 200f);

        [MenuItem("Gravity Puzzle/UI Flow/Build Quit Level")]
        private static void BuildFromMenu()
        {
            if (EditorUtility.DisplayDialog(
                    "Build Quit Level",
                    "This rebuilds QuitLevelPopup.prefab and the quit button of Settings_Panel.prefab and discards manual changes to them. Scene1 will be saved.",
                    "Rebuild", "Cancel") &&
                EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Build();
            }
        }

        /// <summary>Batch-mode entry point.</summary>
        public static void Build()
        {
            ImportSingleSprite(RedButtonPath);
            BuildButton();
            BuildPopup();
            WireLevelScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[Quit Level] Built " + PopupPath + " and wired it in " + ScenePath);
        }

        private static void BuildButton()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(SettingsPath);
            try
            {
                Transform previous = root.transform.Find(ButtonName);
                if (previous != null)
                    Object.DestroyImmediate(previous.gameObject);

                var toggles = (RectTransform)root.transform.Find("ButtonBG");
                Image face = AddImage(
                    Child(ButtonName, root.transform), AssetDatabase.LoadAssetAtPath<Sprite>(RedButtonPath), Color.white);
                float togglesBottom = toggles.anchoredPosition.y - toggles.sizeDelta.y * toggles.pivot.y;
                Place(face.rectTransform, toggles.anchorMin, 0f,
                    togglesBottom - ButtonGap - ButtonSize.y * .5f, ButtonSize.x, ButtonSize.y);
                Button button = AddButton(face);
                TMP_Text label = AddText(Child("Label", face.transform), "Quit", "Orange", 96f);
                Place(label.rectTransform, Center, 0f, 12f, 380f, 120f);

                Image heart = AddImage(Child("LifeCost", face.transform), LoadSprites(AtlasPath)["Icon_Heart"], Color.white);
                Place(heart.rectTransform, Vector2.one, -34f, -34f, 150f, 134f);
                TMP_Text cost = AddText(Child("Amount", heart.transform), "-1", "Orange", 66f);
                Place(cost.rectTransform, Center, -4f, 6f, 110f, 80f);

                var data = new SerializedObject(root.GetComponent<SettingsPopupView>());
                Assign(data, "quitButton", button);
                data.ApplyModifiedPropertiesWithoutUndo();
                // Shown by SettingsPopupView.OfferQuit.
                face.gameObject.SetActive(false);
                PrefabUtility.SaveAsPrefabAsset(root, SettingsPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void BuildPopup()
        {
            var root = new GameObject(
                "QuitLevelPopup", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)) { layer = UiLayer };
            try
            {
                Stretch((RectTransform)root.transform);
                // The property setters ignore a canvas that is not on screen.
                var canvasData = new SerializedObject(root.GetComponent<Canvas>());
                canvasData.FindProperty("m_OverrideSorting").boolValue = true;
                canvasData.FindProperty("m_SortingOrder").intValue = PopupSortingOrder;
                canvasData.ApplyModifiedPropertiesWithoutUndo();

                var panel = (GameObject)PrefabUtility.InstantiatePrefab(
                    AssetDatabase.LoadAssetAtPath<GameObject>(PanelPath), root.transform);
                Transform content = panel.transform;
                panel.SetActive(false);
                // The panel was drawn to the right of its middle.
                var contentRect = (RectTransform)content;
                contentRect.anchoredPosition = new Vector2(
                    -((RectTransform)content.Find("Retry_bg")).anchoredPosition.x, contentRect.anchoredPosition.y);
                AddTitle(content);
                content.Find("Revive_btn").gameObject.SetActive(false);

                Transform quit = content.Find("retry_btn");
                quit.gameObject.SetActive(true);
                quit.GetComponent<Image>().sprite = AssetDatabase.LoadAssetAtPath<Sprite>(RedButtonPath);
                TMP_Text label = quit.Find("Text (TMP)").GetComponent<TMP_Text>();
                label.text = "Quit";
                label.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath + "Orange.asset");

                var data = new SerializedObject(root.AddComponent<QuitLevelPopup>());
                Assign(data, "panel", panel.GetComponent<PanelEntrancePresentation>());
                Assign(data, "closeButton", content.Find("Retry_Panel_CloseButton").GetComponent<Button>());
                Assign(data, "quitButton", quit.GetComponent<Button>());
                data.ApplyModifiedPropertiesWithoutUndo();
                root.SetActive(false);
                PrefabUtility.SaveAsPrefabAsset(root, PopupPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>The panel's own header is a scene sprite, which a canvas on top of the screen hides.</summary>
        private static void AddTitle(Transform content)
        {
            Transform sceneHeader = content.Find("Header_Yellow");
            sceneHeader.gameObject.SetActive(false);
            Image header = AddImage(Child("Header", content), LoadSprites(AtlasPath)["Header_Yellow"], Color.white);
            Place(header.rectTransform, Center, 0f, 0f, TitleSize.x, TitleSize.y);
            header.transform.localPosition = new Vector3(
                ((RectTransform)content.Find("Retry_bg")).anchoredPosition.x, sceneHeader.localPosition.y, 0f);
            TMP_Text title = AddText(Child("Title", header.transform), "Quit Level?", "Orange", 84f);
            Place(title.rectTransform, Center, 0f, 14f, 520f, 110f);
        }

        private static void WireLevelScene()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            QuitLevelPopup popup = FindInScene<QuitLevelPopup>(scene);
            if (popup == null)
            {
                popup = ((GameObject)PrefabUtility.InstantiatePrefab(
                    AssetDatabase.LoadAssetAtPath<GameObject>(PopupPath),
                    FindInScene<OutOfLivesPopup>(scene).transform.parent)).GetComponent<QuitLevelPopup>();
            }

            var bootstrapData = new SerializedObject(FindInScene<RuntimePieceFactoryBootstrap>(scene));
            Assign(bootstrapData, "settingsPopup", FindOpenedSettings(scene));
            Assign(bootstrapData, "quitLevelPopup", popup);
            bootstrapData.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        /// <summary>The scene holds a second settings panel that no button opens.</summary>
        private static SettingsPopupView FindOpenedSettings(Scene scene)
        {
            return scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<SettingsPanelButton>(true))
                .Select(button => (GameObject)new SerializedObject(button).FindProperty("settingsPanel").objectReferenceValue)
                .Where(panel => panel != null)
                .Select(panel => panel.GetComponent<SettingsPopupView>())
                .FirstOrDefault(view => view != null);
        }
    }
}
